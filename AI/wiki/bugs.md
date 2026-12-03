# Баги в работе

Ошибки, найденные в боевых логах и по жалобам после запуска (с 2026-12-01): симптом, причина, у каких пользователей воспроизводится,
варианты и принятое решение. Ошибки ручной проверки до запуска — [[app-testing]], аудит кода — [[audit]].

Формат записи: заголовок `## B<номер>. <кратко>` и поля **Статус** (открыт / решено, не сделано / исправлено <дата> / не исправляем),
**Замечено**, **Пользователи**, **Симптом в логах**, **Что видит пользователь**, **Причина**, **Варианты**, **Решение**. Новые пользователи
и даты повторов дописываются в существующую запись.

## B1. Long-polling: общий логин на нескольких ПК — «A task was canceled»

- **Статус:** исправлено в коде 2026-12-03 (вариант 1), сервер не опубликован. 2026-12-02 было решено оставить как в V1; пересмотрено
  2026-12-03 из-за объёма шума в логе.
- **Замечено:** 2026-12-02, `/Admin/Logs`.
- **Пользователи:**

  | Пользователь | Компьютеры (сессия App, по `AutoDispatch started`) | Записей ошибки 2026-12-02 |
  |---|---|---|
  | info@agkexpress.com (Svetlana) | GENNADIY/okriv (adce2f, 649c0c — перезапуск), EUROZ/vladi (af5b19), SAMS/samco (ab5f80) | 255 (11:48–14:17 UTC) |
  | lukasz@gta-network.com | DESKTOP-PA51SUV/PC (b6a5d6), DESKTOP2/Office6 (715c26), LAPTOP-CJUQ1T73/Kritika Basant (0c783d), DESKTOP-FPDPNG9/Gamemax (5e4198) | 572 (13:04–14:17 UTC) |

  На 2026-12-02 14:17 UTC других пользователей с этой ошибкой нет. На 2026-12-03 05:46 UTC — те же двое: info@agkexpress.com 3994 записи
  (7 сессий, до 23:37 UTC), lukasz@gta-network.com 5432 (6 сессий, до 04:48 UTC; добавились ПК OFFICE23/Acc, DESKTOP-DS71H3V/USER,
  PC/PCCC). Число записей — нижняя граница: `ServerLogSink` пропускает 5 одинаковых
  в минуту и сворачивает остальные в итоговую строку. Общий логин на несколько диспетчеров (3–4 ПК) — обычная практика клиентов,
  ошибка будет у каждой такой компании. Запрос: `autodispatch_log.dbo.Log where Message like '_engine_EventReceived:%A task was canceled%'`.
- **Симптом в логах:** `Error app.web … /Api/Logs  _engine_EventReceived: A task was canceled.` — по 3–4 записи на отмену, у каждой сессии
  каждые несколько секунд (повторы сворачивает `ServerLogSink`: «repeated N more times in the last minute»).
- **Что видит пользователь:** ничего — окон с ошибкой нет, индикатор связи зелёный (`DispatchBoardBase._engine_EventReceived` ставит
  Connected на любой ответ), свои сохранения (`Api/Dispatch/Request`) работают, события не теряются (`EventId` после отмены прежний).
  Чужие изменения приходят с задержкой до ~5 с.
- **Причина:** `DispatchPollRegistry` держит одно ожидание `Api/Dispatch/Response` на `userId` (V1 `CurrentTasks` по userName) — опрос
  второго ПК отменяет опрос первого, тот получает `Failed` с текстом отмены, App пишет ошибку (`DispatchService._engine_EventReceivedAsync`),
  ждёт 5 с (`EngineManager.StartResponse`), опрашивает снова и отменяет второй — по кругу. Старый сервер V1 не влияет: реестр — в памяти
  процесса нового сервера. Обрыв сети или таймаут дали бы в логе App не это, а `Connection lost: …` (warning). В V1 было так же,
  но ошибки клиента на сервер не попадали.
- **Варианты:**
  1. **Рекомендация** — ключ реестра `userId` + сессия App из `X-Request-Id` (`RequestContextMiddleware.SessionOf`): новый опрос отменяет
     только предыдущий опрос того же запуска App, ПК не мешают друг другу, нет ни ошибок, ни задержки. Отступление от V1, нужен тест.
     Нагрузка — как у компании, где у каждого диспетчера свой логин (у разных пользователей ожидания и так отдельные); `X-Request-Id`
     с сессией приходит и на `Api/Dispatch/Response` (проверено по логу 2026-12-03); нет сессии — ключ как сейчас (только `userId`).
     Метрика `DispatchPollRegistry.Count` станет числом запусков App в long-polling, а не пользователей.
  2. App не пишет в лог `Failed` от отмены — шум уходит, задержка до 5 с остаётся.
  3. Оставить как в V1.
- **Решение:** вариант 1, 2026-12-03. `DispatchPollRegistry` — ключ `(userId, сессия)`, сессия — `ApiBaseController.GetAppSession`; вместе с этим
  метрики Online и Active на `/Admin/Metrics` — «логины · App» (`OnlineSessions`, `ActiveSessions`), Polling и AbtoPhone без регистрации —
  по запуску App. Тесты `04_Metrics.Test10`, `09_DispatchApi.Test05` проходят; HTTP-тест `09_DispatchApi.Test03` (без `X-Request-Id`, поведение V1)
  не запускался — нужен поднятый сервер. Проверка после выкладки: новых записей `_engine_EventReceived: A task was canceled` у info@agkexpress.com
  и lukasz@gta-network.com нет, колонка Online — «1 · N» у таких логинов. См. [[plan]] «Решить» — «Long-polling с двух ПК», [[protocol]].

## B2. Distance: Google отвечает REQUEST_DENIED

- **Статус:** исправлено 2026-12-02 — пользователь добавил `3.147.173.23` в IP-ограничения ключа; запрос с хоста — `"status" : "OK"`.
- **Замечено:** 2026-12-02, 21 ошибка `ExceptionHandler: error …` на `/Api/Dispatch/Helpers/Distance` с 13:16 до 14:29 UTC, по три за раз
  (7 действий). Успешных вызовов Distance с запуска не видно — успех не логируется, но ошибок до 13:16 не было, т.е. раньше не вызывали.
- **Пользователи:** неизвестны — у записей `ExceptionHandler` пустые UserName и Session (см. B5).
- **Симптом в логах:** `Exception: Request distance: REQUEST_DENIED` в `GeocodeService.GeDistanceAsync` (`GeocodeService.cs:357`).
- **Что видит пользователь:** не считается расстояние/время пути в App (ответ 500 «Server error …»).
- **Причина (подтверждено 2026-12-02 запросом с хоста):** ключ `GoogleMap:Api` ограничен по IP, нового хоста в списке нет — `error_message`:
  «This IP, site or mobile application is not authorized to use this API key. Request received from IP address 3.147.173.23, with empty referer».
  Исходное предположение: ключ ограничен по IP (старый
  сервер V1 в списке, новый хост `3.147.173.23` — нет) или для ключа не включён Distance Matrix API. Точную причину Google пишет в
  `error_message` ответа, но код её отбрасывает — в исключение идёт только `status`.
- **Варианты:** (1) Google Cloud Console → APIs & Services → Credentials → ключ → Application restrictions → IP addresses — добавить `3.147.173.23`
  (IP старого сервера оставить, пока работает V1; перезапуск контейнера не нужен); проверка — тот же `curl` с хоста даёт `"status" : "OK"`;
  (2) дописывать `error_message` в текст исключения, чтобы причина была видна в логе.
- **Решение:** вариант 1 (IP в ограничения ключа), 2026-12-02. Вариант 2 (`error_message` в лог) не делали. Всего 33 ошибки, последняя
  2026-12-02 15:04 UTC; после неё до 2026-12-03 05:46 UTC ошибок Distance нет.

## B3. history-cleanup: ошибка восстановления CommandTimeout скрывает настоящую ошибку

- **Статус:** исправлено 2026-12-03, удаление снимков выключено до решения (`AppSettings.HistoryCleanupSnapshots`) — см. «Решение».
- **Замечено:** 2026-12-02 07:03 UTC — `history-cleanup iteration failed after 3m 11s`; повтор 2026-12-03 07:02 UTC (`after 2m 44s`) — очистка
  не прошла ни разу с запуска (`HistoryCleanupService.DoAsync Successed` в логе нет).
- **Пользователи:** нет (фоновая задача).
- **Симптом в логах:** `ArgumentOutOfRangeException: Timeout value cannot be negative. To reset command timeout use ResetCommandTimeout…`
  в `HistoryCleanupService.DoAsync` (`HistoryCleanupService.cs:61`).
- **Что видит пользователь:** ничего; не чистятся старые `HistoryObject`/`Event` — растёт БД.
- **Причина:** строка 61 — `finally { Db.CommandTimeout = timeout; }`. Исходный `Db.CommandTimeout` не задан и равен −1, LinqToDB не даёт
  присвоить отрицательное значение. Записи `Successed` нет, значит, сначала упал сам запрос в `try` (через 3 мин 11 с), а исключение из
  `finally` его заменило — настоящая причина потеряна.
  **Вероятная настоящая причина (2026-12-03, по схеме БД):** в `autodispatch` на `HistoryObject` ссылаются внешние ключи с `NO_ACTION`, в том числе
  `FK_Event_HistoryObject_HistoryId` и `FK_Yard_HistoryObject_HistoryId`. Запрос V1 удаляет `HistoryObject`, а события на них — после
  (`DELETE Event … NOT IN HistoryObject`): в V1 ключа не было, здесь первый же такой снимок даёт нарушение ключа. Есть события на снимки
  2018 года (`Event` 1 → `HistoryObject` 16207). `Yard` в списке исключений запроса нет — снимки площадок тоже упрутся в ключ.
  **Подтверждено 2026-12-03.** Локально старый запрос в транзакции с откатом: ошибка 547 `FK_Event_HistoryObject_HistoryId`. На проде (чтение
  по диапазонам Id) под правило попадают только 5 текущих снимков `Yard` (2019–2023, у каждого одно событие) — их держат ключи `Yard` и `Event`;
  без ключей (как в V1) очистка удалила бы текущие снимки площадок.
- **Варианты:** (1) в `finally` — `if (timeout < 0) Db.ResetCommandTimeout(); else Db.CommandTimeout = timeout;`; после этого следующий запуск
  покажет настоящую ошибку очистки; (2) **рекомендация** — (1) и порядок под ключи: сначала удалять `Event`, ссылающиеся на удаляемые снимки,
  потом `HistoryObject`; добавить `[Id] NOT IN (SELECT HistoryId FROM dbo.Yard)`. Результат тот же, что в V1. Проверить на локальной БД до выкладки.
- **Решение:** вариант 2, 2026-12-03 (`HistoryCleanupService`): `finally` — `ResetCommandTimeout` при −1; снимки к удалению отбираются один раз
  во временную `#history`, события на них и сами снимки удаляются в одной транзакции (`XACT_ABORT`) — события раньше снимков; исключение `Yard`;
  последний `DELETE Event … NOT IN HistoryObject` V1 убран — при доверенном ключе висячих событий нет; в лог — сколько удалено по таблицам.
  Первая строка V1 (`Event.HistoryId IN HistoryLocationLoad.Id` — сравнение Id разных таблиц, вероятно, задумано `EventId`) оставлена как
  в V1: на проде строк истории позиций у удалённых грузов 0, события после доставки App не читаются.
  **Проверка на локальной БД (копия до проверки — `MSSQL\Backup\autodispatch_local_before_b3.bak`):** ожидаемый набор по правилу — 9 снимков и
  5 событий на них; после прогона удалены ровно они, лишних удалений 0, контрольные суммы остальных 35 таблиц не изменились, снимки `Yard` на
  месте, ключи — без новых нарушений (единственное — старое `HistoryLocationLoad` → `HistoryLocationTrailer` 3857391 в локальных данных при
  недоверенном ключе; на проде ключ доверенный). Тест `22_HistoryCleanup` — свои снимки: старый без ссылок и старый с событием удаляются,
  старый снимок активного груза, свежий и снимки `Yard` остаются, второй прогон подряд без ошибки; прогон ~15 с. На проде первый прогон
  удалит 0 снимков (подсчёт выше). Локально один прогон ждал памяти (`RESOURCE_SEMAPHORE`): на машине было свободно 1,4 ГБ из 32, SQLEXPRESS
  сжал память запросов до 15 МБ — среда, не код.
  **Не решено — удалять ли снимки дальше:** в V1 удаление `d_HistoryObject` не срабатывало никогда — в `NOT IN (SELECT HistoryWarehouseId …)`
  не было `IS NOT NULL`, а NULL в колонке есть (на проде V1 6,54 млн снимков, есть не текущие снимки оплаченных грузов 2018 года). V3 условие
  поправил, и после выкладки очистка начнёт удалять то, что V1 фактически хранил: не текущие снимки старше 30 дней у оплаченных и удалённых
  грузов (история груза) и у водителей, траков, трейлеров, складов, компаний (Undo изменения, если прошлый снимок старше 30 дней). Варианты —
  [[plan]] «Решить» — «Чистка снимков истории».

## B4. CarrierView UpdateLocation: NullReferenceException на webhook без load

- **Статус:** открыт.
- **Замечено:** 2026-12-02 11:24 UTC, один раз.
- **Пользователи:** нет (webhook CarrierView, `CarrierViewController.UpdateLocation`).
- **Симптом в логах:** `UpdateLocation` — `NullReferenceException` в `DispatchService.CarrierViewUpdateLocationAsync` (`DispatchService.Trackers.cs:203`).
- **Что видит пользователь:** ничего — это уведомление без груза, позицию применять не к чему.
- **Причина:** строка 203 — `_l.i($"TrackerId:{model.load.id}, …")`: CarrierView прислал запрос без `load` (вероятно, событие другого типа
  или трекер уже удалён). Проверяется только `model == null`; так же в V1. Тело запроса не логируется — тип события неизвестен.
- **Варианты:** (1) при `model.load == null` писать warning с телом запроса и выходить; (2) оставить — единичный случай.
- **Решение:** не принято.

## B5. Ошибки ExceptionHandler без пользователя и сессии

- **Статус:** открыт.
- **Замечено:** 2026-12-02 при разборе B2.
- **Пользователи:** все запросы, упавшие с 500 «Server error …» (`Api/Dispatch/Helpers/*`, страницы сайта и т.п.).
- **Симптом в логах:** у записей `ExceptionHandler: error {номер}` пустые UserName и Session — не видно, у кого ошибка, и не собрать ленту
  сессии на `/Admin/Logs`.
- **Причина:** `app.UseExceptionHandler` (`Program.cs:164`) стоит раньше `RequestContextMiddleware` (`Program.cs:178`); обработчик пишет лог
  после выхода из `using LogContext.PushProperty(...)` middleware — свойства UserName и Session уже сняты.
- **Варианты:** в `ExceptionHandler` при записи ошибки добавлять UserName (claim Email) и Session (`RequestContextMiddleware.SessionOf`
  от `X-Request-Id`) через `LogContext`/`ForContext`.
- **Решение:** не принято.

## B6. App: «App Error» при закрытии — Close() внутри Closing

- **Статус:** исправлено в коде 2026-12-03, App не опубликован.
- **Замечено:** 2026-12-02 19:52 и 19:54 UTC (`Unhandled Exception`); из 12 выходов App с запуска 10 обычных (`exited: closed`), 2 — эти.
- **Пользователи:**

  | Пользователь | ПК (сессия) | Время UTC |
  |---|---|---|
  | lukasz@gta-network.com | DESKTOP-FPDPNG9/Gamemax (5e4198), Windows NT 10.0.26300 | 2026-12-02 19:52:44 |
  | lukasz@gta-network.com | DESKTOP-DS71H3V/USER (2fcf08), Windows NT 10.0.19045 | 2026-12-02 19:54:50 |

- **Симптом в логах:** `Unhandled Exception … InvalidOperationException: Cannot set Visibility to Visible or call Show, ShowDialog, Close,
  or WindowInteropHelper.EnsureHandle while a Window is closing. at AutoCall.WPF.MainWindow.OnWindowClosing`, сразу за ним
  `AutoDispatch exited: Environment.Exit` (а не `closed`).
- **Что видит пользователь:** при закрытии — окно «App Error» с этим текстом, главное окно не закрывается, через 10 с App пропадает
  (таймер `Environment.Exit` в `OnWindowClosing`). Настройки к этому моменту уже сохранены — данные не теряются.
- **Причина:** `MainWindow.OnWindowClosing` (`MainWindow.xaml.cs:356`) отменяет закрытие, сохраняет настройки и вызывает `Close()` после
  `await _settings.SaveSettingsAsync()`. Если изменённых секций нет (`SettingsService.SaveChangesAsync` — `_dirty` пуст: колонки и выбранные
  компании не менялись, или повторный клик по крестику, пока первый ждёт запись), `await` завершается синхронно и `Close()` вызывается
  внутри того же события Closing — WPF это запрещает. В V1 перед `Close()` всегда был настоящий асинхронный вызов (`LogoutAsync` в API),
  поэтому ошибки не было; в V3 logout убран (JWT).
- **Варианты:** (1) **рекомендация** — вместо `Close()` в `OnWindowClosing` вызывать `Dispatcher.BeginInvoke(new Action(Close))`: закрытие
  уходит после выхода из события, одна строка; (2) оставить — данные не теряются, но пользователь видит ошибку.
- **Решение:** вариант 1, 2026-12-03: `_ = Dispatcher.InvokeAsync(Close)` (как остальные вызовы `Dispatcher` в `MainWindow`) и флаг `_closing` —
  повторный крестик, пока идёт сохранение, только отменяет закрытие (иначе отложенный `Close()` второго вызова закрыл бы окно до конца
  записи настроек первым). Сборка MSBuild прошла; в UI не проверено — проверить закрытием App без изменения колонок после публикации.

## Наблюдения (не баги)

- **2026-12-02 — неудачные входы пользователей AutoCall.** `SignIn failed` / `LogIn failed`: mike@madduckinc.com (4 + 1), mick@ljminternational.com,
  viktor@ljminternational.com (+ `ForgotPassword: unknown email`). В `autodispatch` их нет: в V1 их компании ни разу не работали с dispatch
  (0 грузов, 0 dispatch-компаний) — по правилу «не переносить неактивные компании» не перенесены. При этом в V1 они заходили 2026-12-01 —
  это пользователи AutoCall, которые, видимо, по ошибке ставят AutoDispatch App или заходят на dispatch.myautocall.net.
  2026-12-02 15:17 UTC — то же у olivia@prolinetransport.com (`SignIn failed`, в V1 0 грузов). Опечатки в логине, после которых вход
  прошёл: `dispatch@agkexpress` (без `.com`), `szymon@ddmlogistocs.com`.
- **2026-12-03 00:00–02:00 UTC — сбой Brokersnapshot (Safer) на их стороне.** `api/v2/geo/google/latlng` отвечал по таймауту 5 с или 500 от
  их nginx: ~300 ошибок `Brokersnapshot … failed` + `LoadNameOfLocation[1]`/`[3]` (по точке на ошибку) в webhook `/Dispatch/UpdateLocation`
  и в long-polling lukasz@gta-network.com (одна точка — на каждом его ПК); единичные сбои до 03:35 UTC. В это же время `/Confirmation/` —
  `GetFields: … HttpClient.Timeout of 60 seconds` (`api/v3/company?dot=2285949`). Пользователь видит координаты без названия места;
  неудачный адрес не кэшируется (`GeocodeService.GetFormattedPlaceNameAsync`) и запрашивается снова. С 02:00 UTC адреса снова пишутся в
  `GeocodeAddress` — восстановилось само, правка не нужна.
- **2026-12-02/03 — сеть у ПК lukasz@gta-network.com.** `Connection lost: No such host is known (dispatch.myautocall.net)` (DNS ПК, 20:28 UTC),
  `An error occurred while sending the request` (21:12), `Response: The operation was canceled` (03:16, 04:47 — ночью, вероятно сон ПК);
  `Slow request FileLoad` 5–13 с, `FileSave` 7.4 с у DESKTOP-DS71H3V. На сервере в это время сбоев нет.
- **2026-12-02 — долгая загрузка при старте у lukasz@gta-network.com (DESKTOP-PA51SUV, сессия b6a5d6).** `Slow request LoadDatCompanies: 50.9 s`,
  `LoadLoads: 100.3 s, 0 bytes` — 100 с = таймаут HttpClient, запрос не дошёл и повторился. На сервере `Slow request` для них нет — обработчик
  быстрый, время ушло на передачу ответа. У других ПК этого пользователя `LoadLoads` 10.2 с. Вероятно, медленная сеть на этом ПК; если повторится
  на нескольких ПК — смотреть размер ответа `LoadLoads`.
- **2026-12-02 12:31–12:33 — разрыв связи на 35 с у info@agkexpress.com (EUROZ).** `Metrics report failed` (connection reset) и
  `Connection lost` → `Connection restored after 35 s`; сервер в это время не перезапускался — сбой сети у клиента.
