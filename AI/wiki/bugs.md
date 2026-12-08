# Баги в работе

Ошибки, найденные в боевых логах и по жалобам после запуска (с 2026-12-01): симптом, причина, у каких пользователей воспроизводится,
варианты и принятое решение. Ошибки ручной проверки до запуска — [[app-testing]], аудит кода — [[audit]].

Формат записи: заголовок `## B<номер>. <кратко>` и поля **Статус** (открыт / решено, не сделано / исправлено <дата> / не исправляем),
**Замечено**, **Пользователи**, **Симптом в логах**, **Что видит пользователь**, **Причина**, **Варианты**, **Решение**. Новые пользователи
и даты повторов дописываются в существующую запись.

## B1. Long-polling: общий логин на нескольких ПК — «A task was canceled»

- **Статус:** исправлено 2026-12-03 (вариант 1), сервер опубликован 2026-12-03 10:56 UTC. 2026-12-02 было решено оставить как в V1; пересмотрено
  2026-12-03 из-за объёма шума в логе. **Проверено по логу за 2026-12-03:** до выкладки — 63 записи (сессии lukasz@gta-network.com 715c26 и 0c4795),
  после 10:56 UTC циклов отмены нет. Остались 2 одиночные записи (13:42 и 20:35 UTC), обе у сессий lukasz со старым App 1.0.0.0, запущенных
  2026-12-02, и обе в момент обрыва сети: рядом `Connection lost: No such host is known` / `An error occurred while sending the request`. Это не B1.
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
- **Решение:** вариант 1 (IP в ограничения ключа), 2026-12-02. Вариант 2 (`error_message` в лог) — решено 2026-12-07, сделано в коде 2026-12-08
  (опубликовано 2026-12-08, сервер `38495a0`) в задаче доработки логирования ([[logging]] п. 4.5). Всего 33 ошибки, последняя
  2026-12-02 15:04 UTC; после неё до 2026-12-03 05:46 UTC ошибок Distance нет.

## B3. history-cleanup: ошибка восстановления CommandTimeout скрывает настоящую ошибку

- **Статус:** исправлено 2026-12-03. Удаление снимков выключено (`AppSettings.HistoryCleanupSnapshots = false`) и **решено 2026-12-07 не
  включать** — снимки не удаляются, как V1 фактически (см. «Решение»).
  **Проверено на проде 2026-12-04:** первый прогон после выкладки в 07:01 UTC — `HistoryCleanupService.DoAsync Successed: deleted Event 0,
  HistoryLocationLoad 0, HistoryObject 0; last 24 h — Event +4308, HistoryObject +2636; total — Event 10547091, HistoryObject 3957368`, ошибок нет.
  Удалено 0 — как и ожидалось (подсчёт ниже). Прогон занял 1 мин 19 с (warning `history-cleanup iteration took 1m 19s`).
  2026-12-05 и 2026-12-06 в 07:01 — так же `Successed`, удалено 0, 1 мин 16–19 с.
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
  **Удалять ли снимки дальше — решено 2026-12-07 (пользователь: «чистку не делаем, оставляем как есть»): не удалять**, флаг остаётся `false`;
  [[plan]] «Чистка снимков истории». Почему вопрос возник: в V1 удаление `d_HistoryObject` не срабатывало никогда — в `NOT IN (SELECT HistoryWarehouseId …)`
  не было `IS NOT NULL`, а NULL в колонке есть (на проде V1 6,54 млн снимков, есть не текущие снимки оплаченных грузов 2018 года). V3 условие
  поправил, и после выкладки очистка начнёт удалять то, что V1 фактически хранил: не текущие снимки старше 30 дней у оплаченных и удалённых
  грузов (история груза) и у водителей, траков, трейлеров, складов, компаний (Undo изменения, если прошлый снимок старше 30 дней). Варианты —
  [[plan]] «Решить» — «Чистка снимков истории».

## B4. CarrierView UpdateLocation: NullReferenceException на webhook без load

- **Статус:** решено 2026-12-07, сделано в коде 2026-12-08 (опубликовано 2026-12-08, сервер `38495a0`) — в задаче доработки логирования ([[logging]] п. 4.4).
- **Замечено:** 2026-12-02 11:24 UTC, один раз.
- **Пользователи:** нет (webhook CarrierView, `CarrierViewController.UpdateLocation`).
- **Симптом в логах:** `UpdateLocation` — `NullReferenceException` в `DispatchService.CarrierViewUpdateLocationAsync` (`DispatchService.Trackers.cs:203`).
- **Что видит пользователь:** ничего — это уведомление без груза, позицию применять не к чему.
- **Причина:** строка 203 — `_l.i($"TrackerId:{model.load.id}, …")`: CarrierView прислал запрос без `load` (вероятно, событие другого типа
  или трекер уже удалён). Проверяется только `model == null`; так же в V1. Тело запроса не логируется — тип события неизвестен.
- **Варианты:** (1) при `model.load == null` писать warning с телом запроса и выходить; (2) оставить — единичный случай.
- **Решение:** 2026-12-07 (пользователь) — вариант 1: при запросе без `load` — Warning `UpdateLocation: request without load` с сырым телом запроса
  в Details вместо `NullReferenceException`, ответ CarrierView прежний (`Success = false`). По записям станет виден тип события — [[logging]] п. 4.4.

## B5. Ошибки ExceptionHandler без пользователя и сессии

- **Статус:** решено 2026-12-07, сделано в коде 2026-12-08 (опубликовано 2026-12-08, сервер `38495a0`) — в задаче доработки логирования ([[logging]] п. 3);
  проверено тестом `23_ActionLog` и на локальном сервере.
- **Замечено:** 2026-12-02 при разборе B2.
- **Пользователи:** все запросы, упавшие с 500 «Server error …» (`Api/Dispatch/Helpers/*`, страницы сайта и т.п.).
- **Симптом в логах:** у записей `ExceptionHandler: error {номер}` пустые UserName и Session — не видно, у кого ошибка, и не собрать ленту
  сессии на `/Admin/Logs`.
- **Причина:** `app.UseExceptionHandler` (`Program.cs:164`) стоит раньше `RequestContextMiddleware` (`Program.cs:178`); обработчик пишет лог
  после выхода из `using LogContext.PushProperty(...)` middleware — свойства UserName и Session уже сняты.
- **Варианты:** в `ExceptionHandler` при записи ошибки добавлять UserName (claim Email) и Session (`RequestContextMiddleware.SessionOf`
  от `X-Request-Id`) через `LogContext`/`ForContext`.
- **Решение:** делать, 2026-12-07 (пользователь: «в лог писать пользователя и сессию, это тоже отнеси к задаче доработки логирования») — [[logging]] п. 3.

## B6. App: «App Error» при закрытии — Close() внутри Closing

- **Статус:** исправлено 2026-12-03, App 1.0.0.1 опубликован 2026-12-03. По логу за 2026-12-03 — 8 выходов `exited: closed`, ни одного
  `Environment.Exit` или `while a Window is closing`.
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

## B7. App: «App Error» при Send SMS — пустой адрес или получатель в грузе

- **Статус:** исправлено 2026-12-04, опубликовано в App 1.0.0.2 (`minimumRequiredVersion` 1.0.0.2) 2026-12-04.
- **Замечено:** 2026-12-03 16:22:18 UTC, один раз.
- **Пользователи:**

  | Пользователь | ПК (сессия) | Время UTC |
  |---|---|---|
  | szymon@ddmlogistics.com (DDM, `DF578A7C-…`) | C:\Users\darek (29e5ff), App 1.0.0.1, Windows NT 10.0.19045 | 2026-12-03 16:22:18 |

- **Симптом в логах:** `Unhandled Exception … NullReferenceException at AutoDispatch.Logic.Helpers.DispatchHelper.GetMessage at
  AutoCall.WPF.Dialogs.Dispatch.SendSmsDialog..ctor at …EditContainerLoadControl.btnSendSmsDelivery_OnClick`.
- **Что видит пользователь:** кнопка SMS по доставке в карточке груза — окно «App Error: Object reference not set to an instance of an object»,
  диалог SMS не открывается; App продолжает работать (`OnDispatcherUnhandledException` — `e.Handled = true`). Отправить SMS по этому грузу
  нельзя, пока не заполнены адрес и получатель.
- **Причина:** `DispatchHelper.GetMessage` (`AutoDispatch.Logic.Contracts/Helpers/DispatchHelper.cs:172`) вызывает `.ToUpper()` у
  `ReceiverCompany`, `DestinationAddress`, `DestinationCity` (доставка) и `ShipperCompany`, `OriginAddress`, `OriginCity` (погрузка) без проверки
  на null. Код один в один как в V1 — ошибка была и там. Какой груз открыл szymon, по логу не определить (груз не сохранялся); у DDM
  ~80 неудалённых грузов не в статусе Completed с пустым `DestinationAddress` или `ReceiverId`, в основном 2023 года.
- **Варианты:** (1) **рекомендация** — `?.ToUpper()` у этих шести полей: диалог открывается, в тексте пустая строка вместо адреса, текст
  можно поправить перед отправкой (поле редактируемое); правка в одном методе, нужна публикация App; (2) не открывать диалог, а писать
  «Fill in the delivery address» — меняет поведение V1; (3) оставить.
- **Решение:** вариант 1, 2026-12-03 — окно открывается, пустое поле даёт пустую строку в тексте SMS. Делается со следующей доработкой App.
  **Сделано 2026-12-04:** в `DispatchHelper.GetMessage` — `?.ToUpper()` у этих шести полей во всех четырёх шаблонах (Broker и Carrier, погрузка и
  доставка) — 12 вызовов. Сборка MSBuild прошла; в UI не проверено — после публикации открыть Send SMS у груза с пустым адресом доставки.

## B8. App: `row.DataContext == null #err` с уровнем Fatal при правом клике по строке доски

- **Статус:** исправлено 2026-12-04, опубликовано в App 1.0.0.2 (`minimumRequiredVersion` 1.0.0.2) 2026-12-04.
- **Замечено:** 2026-12-03 16:50:44 UTC, один раз.
- **Пользователи:** info@agkexpress.com (сессия 4fc08e).
- **Симптом в логах:** `row.DataContext == null #err`, уровень Fatal, без Details.
- **Что видит пользователь:** ничего — App не падает: проверка V1 в `DispatchBoardBase.gridRow_MouseRightButtonUp`
  (`DispatchBoardBase.cs:973`) пишет запись и выходит, строка этим кликом не выделяется.
- **Причина:** правый клик по строке таблицы грузов, у которой в этот момент нет данных (вероятно, строка пересоздаётся при обновлении
  доски). Уровень Fatal и пометка `#err` — как в V1.
- **Варианты:** (1) понизить до Error; (2) понизить до Warning; (3) оставить.
- **Решение:** вариант 1, 2026-12-03 — пока Error, раз App от этого не падает (`_l.f` → `_l.e` только у этой проверки; соседние
  `SelectedPatterns == null` и `SelectedLoads == null` не затронуты). Делается со следующей доработкой App.
  **Сделано 2026-12-04:** `DispatchBoardBase.cs:975` — `_l.e`, с комментарием про B8. Сборка MSBuild прошла.

## B9. Подпись confirmation затирается следующим сохранением груза из App

- **Статус:** открыт; логирование сбросов подписи сделано в коде 2026-12-08 ([[logging]] п. 2, опубликовано 2026-12-08 — сервер `38495a0`, App 1.0.0.4); 2026-12-08 воспроизведено руками в App — источник: открытая до подписи карточка груза. **Решено 2026-12-08: пока не исправлять** —
  после публикации следить по логу; исправлять (вариант выбрать тогда), только если сбросы окажутся массовыми.
- **Как следить на проде** (после публикации сервера и App): признак B9 — `Confirmation reset` с `appLastModified` раньше `signedAt` (копия App
  взята до подписи; `appCopyIsOlder: true`). Порядок по сессии из записи сброса: `Dialog EditLoadDialog opened: load N` (время — `ClientTime`
  в LogEvent, часы ПК пользователя) → `Confirmation signed: load N` (сервер) → `Confirmation reset: load N, SaveLoad(s)` → `Dialog EditLoadDialog
  closed: OK, load N`. Законные сбросы видны по ленте: перед ними `Action DeleteConfirmation` / `EditLineHaul` / `Unassign`… и
  `UI question … — Yes`. Счёт по дням (`autodispatch_log`):
  ```sql
  SELECT CAST(TimeStamp AS date) d,
         SUM(CASE WHEN Message LIKE 'Confirmation signed%' THEN 1 ELSE 0 END) signed,
         SUM(CASE WHEN Message LIKE 'Confirmation reset%' THEN 1 ELSE 0 END) resets,
         SUM(CASE WHEN Message LIKE 'Confirmation reset%' AND Details LIKE '%"appCopyIsOlder":true%' THEN 1 ELSE 0 END) stale
  FROM Log WHERE Message LIKE 'Confirmation signed%' OR Message LIKE 'Confirmation reset%'
  GROUP BY CAST(TimeStamp AS date) ORDER BY d
  ```
- **Замечено:** 2026-12-03 21:21:37 UTC — `Load '007fd074-…' is not confirmed` на `/Confirmation/Download/…` через 33 с после
  `Confirmation signed: load 56387` того же груза. Поиск по логу с 2026-12-02 нашёл ещё 5 таких грузов.
- **Пользователи:** все случаи — грузы lukasz@gta-network.com (номера 56xxx, письма от info@lastpointinc.com). Подписей за период — 85,
  потеряно 7 (6 грузов). У других компаний потерь нет.

  | Груз | Подписан (UTC) | Сохранение из App после подписи |
  |---|---|---|
  | 56352 | 2026-12-02 15:23:44 | через 196 с |
  | 56358 | 2026-12-02 19:26:34, повторно 2026-12-03 14:36:51 | после второй подписи — через 51 с и 74 с |
  | 56379 | 2026-12-03 15:51:12 | через 35 мин |
  | 56384 | 2026-12-03 21:13:21 | через 13 с |
  | 56387 | 2026-12-03 21:21:04 | через 25 с |
  | 56388 | 2026-12-03 21:23:21 | через 31 с |

  Запрос: в логе есть `Confirmation signed: load N (guid)`, а в `autodispatch.dbo.Load` у этого груза `ConfirmedDate IS NULL`.
- **Симптом в логах:** ошибки нет. Видно только, если карриер нажмёт Download: `Load '…' is not confirmed`. В `HistoryObject` груза после подписи
  есть снимок с непустым `GroupId`, то есть `SaveLoad`/`SaveLoads` из App (`ConfirmationSend` и `ConfirmedSend` пишут снимок без `GroupId`).
- **Что видит пользователь:** карриер подписал и получил письмо с подписанным PDF (письмо уходит в момент подписи), но Download на странице
  даёт Error. Повторное открытие ссылки снова показывает форму подписи — 56358 подписали дважды. Диспетчер в App отметки Confirmed не видит.
  PDF лежит на диске (`/files/{loadId}/confirmation_…pdf`), но груз на него не ссылается. У 56352, 56358 и 56379 стёрта и дата отправки
  (`EmailConfirmationSentDate` = NULL) — копия груза в App была старше самой отправки confirmation.
- **Причина:** `DispatchService.SaveLoad`/`SaveLoads` (`DispatchService.Save.cs:184`) пишут груз из App целиком (`BaseSaveAsync` →
  `LoadConverter.ToModel`, в т.ч. `ConfirmedDate`, `ConfirmedFile`, `EmailConfirmationSent*`) и не проверяют, менялся ли груз на сервере после
  того, как App его получил. `ConfirmedSend` (подпись карриера) ставит эти поля на сервере. Если в App в это время груз открыт со старой
  копией (вероятно, карточка груза, из которой только что отправили confirmation), следующее сохранение возвращает в поля NULL. В V1 —
  так же: `Load_DtoToModel` копирует эти поля (`AutoCall.Logic.BLL/Converters/Dispatch/Load/Load_DtoToModel.cs:137`). Это не регрессия переноса.
  Какая форма App сохранила груз, по логу не определить — успешные сохранения не логируются.
- **Воспроизведено локально 2026-12-08:** `SaveLoad` копией груза, снятой до подписи, на сервере стирает `ConfirmedDate`, `ConfirmedFile` и
  `EmailConfirmationSentDate`; новая запись `Confirmation reset` это показывает ([[logging]] «Проверено вживую»).
- **Воспроизведено руками в App 2026-12-08** (локальный сервер, груз 13131 DDM, сессия `20261208-100031-a80424`): карточка груза
  (`EditLoadDialog`) открыта в 10:03:12 → карриер подписал на `/Confirmation` в 10:03:43 → в той же карточке изменена заметка и Save в 10:04:30 →
  `Confirmation reset: load 13131 (…), SaveLoads` (`reset: signature`, `appCopyIsOlder: true`, копия старше на 769 с) → `SaveLoads: loads 1: 13131`
  → `Dialog EditLoadDialog closed: OK, load 13131`. На доске дата Confirmed пропала. **Источник подтверждён: карточка груза, открытая до подписи,
  сохраняет груз целиком через `SaveLoads`.** Событие о подписи App получил (доска показала Confirmed), но открытая карточка его не учла.
  **Контрольный прогон 2026-12-08:** подпись в 10:08:45 → карточка открыта после неё (10:11:29) → Save (`SaveLoads` 10:11:32) — записи
  `Confirmation reset` нет, `ConfirmedDate` в БД остался. Подпись теряется только при карточке, открытой до подписи. Груз 13131 после проверок
  возвращён без подписи.
- **Варианты:**
  1. Сервер в `SaveLoad`/`SaveLoads` не затирает подпись: если в БД `ConfirmedDate` не NULL, а в пришедшем грузе NULL, оставлять значения
     из БД. Исключение — законные сбросы из App (уточнено 2026-12-07, их пять): смена ставки (`EditLineHaulDialog`), удаление файла подписи
     в карточке (`EditContainerLoadControl`), действие Delete Confirmation (`DispatchActions.DeleteConfirmationAction`), снятие карриера
     (`DispatchActions.UnassignAction`: `DatCompanyId` → NULL, `Status` → None — случай 56392) и Undo (возврат прошлого снимка). Серверу нужно их
     отличать по изменившимся полям (`LineHaul`, `ConfirmationFile`, `DatCompanyId`), но удаление файла подписи в карточке по полям не отличить
     от старой копии — в обоих случаях приходит `ConfirmedFile` = NULL при прочих равных. Сложнее, чем казалось; отступление от V1, тест на каждый сброс.
  2. App: при событии об изменении груза обновлять в открытой карточке поля подписи и отправки confirmation. Правка App; не поможет, если
     сохранение уйдёт раньше события (события приходят за секунды, задержки в найденных случаях — от 13 с) или старая копия живёт не в
     карточке — какая форма сохраняет, по логу не видно.
  3. Оставить как в V1.

  Отдельно — восстановить 6 грузов: поля из снимка `HistoryObject` на момент подписи (у 56387 — Id 6597355), файл уже на диске. Это запись
  в боевую БД, только по решению пользователя.
- **Повторы:** 2026-12-04 10:00 – 2026-12-07 05:00 UTC — 34 подписи (все 2026-12-04), потерь нет. У 56392 (подписан 2026-12-04 13:29) подписи
  сейчас нет, но это не B9: снимки после подписи её хранят до 18:00:51, а в 18:00:58 из App груз снят с карриера — `Status` 17 → 0,
  `DatCompanyId`, `ConfirmationFile`, `ConfirmedDate`, `EmailConfirmationSentDate` пусты — законный сброс. Проверка: `DECOMPRESS(HistoryObject.Data)`
  как `nvarchar` — JSON груза.
- **Решение:** 2026-12-07 (пользователь) — сначала логировать каждый сброс подписи и разобрать результаты: старая копия или законное действие,
  из какого окна. Задача — [[logging]] п. 2 (вместе с лентой действий пользователей, п. 1), делается в ближайшее время. Вариант исправления (1, 2
  или 3) — после разбора. Восстановление 6 грузов — не решено.

## B10. Медленный старт App: ответы API идут без сжатия (~34 МБ на запуск)

- **Статус:** сделано и выложено 2026-12-07 (nginx на хосте + App 1.0.0.3); сжатие проверено 2026-12-07 на запуске pilipenko — трафик
  запуска в ~10,7 раза меньше; время загрузки у lukasz (медленная сеть) — проверить по его следующим запускам.
- **Замечено:** 2026-12-02 (одна медленная загрузка, тогда — в «Наблюдениях»), повтор 2026-12-03; причина найдена по nginx `access.log` 2026-12-04.
- **Пользователи:**

  | Пользователь | ПК (IP) | Запуски 2026-12-03 UTC | `LoadLoads` | `LoadDatCompanies` |
  |---|---|---|---|---|
  | lukasz@gta-network.com | DESKTOP-PA51SUV, user PC (46.173.100.37) | 12:44, 14:06, 14:12, 16:09 | 95,4 / 63,2 / 97,5 / 121,8 с | 45,9 / 21,5 / 48,3 / 47,8 с |
  | lukasz@gta-network.com | DESKTOP-PA51SUV, user PC (46.173.100.37) | 2026-12-04 12:26 | 113,2 с | 45,4 с |
  | lukasz@gta-network.com | PC, user PCCC, Windows 8.1 (91.215.27.1) | 2026-12-04 19:03 | 266,6 с (21,9 МБ, ≈ 82 КБ/с) | 41,9 с |

  Остальные ПК lukasz — `LoadLoads` 5,6–28,8 с; у других компаний `Slow request LoadLoads` нет, хотя данные у них больше: у info@agkexpress.com
  `LoadLoads` — 33 МБ. У трёх из четырёх сессий PA51SUV нет записи `exited` — App, похоже, закрывали или перезапускали, не дождавшись загрузки.
- **Симптом в логах:** у App — `Slow request LoadLoads: N s, 0 bytes` и `Slow request LoadDatCompanies` (`0 bytes` — размер App не знает); на сервере
  `Slow request` для этих запросов нет. В nginx `access.log` на запуск PA51SUV: `GET /Api/ActualCompany` 3 690 857 байт, `POST /Api/Dispatch/Request`
  8 873 164 (`LoadDatCompanies`) и ~21 600 000 (`LoadLoads`) — около 34 МБ. Скорость у этого ПК ≈ 200–230 КБ/с (3,7 МБ ≈ 30 с); те же 3,7 МБ
  другой ПК lukasz (93.170.129.241) получил за ~3 с.
- **Что видит пользователь:** при запуске App 1,5–2 мин без доски грузов. На медленной сети `LoadLoads` упирается в таймаут 100 с (2026-12-02:
  `LoadLoads: 100.3 s` и повтор запроса).
- **Причина:** сжатия нет ни на одной стороне. В nginx хоста `gzip on`, но `gzip_types` закомментирован (`/etc/nginx/nginx.conf:54`) — сжимается
  только `text/html`, JSON API — нет. App не просит сжатие: `AddHttpClient` в `App.xaml.cs` без `AutomaticDecompression`, заголовка
  `Accept-Encoding` нет. В V1 App и в AutoCall V3 так же (`AutomaticDecompression` в коде клиента нет) — не регрессия переноса. Сеть ПК
  PA51SUV медленная, но без сжатия App передаёт в несколько раз больше, чем нужно.
- **Варианты:**
  1. **Рекомендация** — включить gzip с обеих сторон. nginx: `gzip_types application/json` (и при желании `gzip_comp_level 5`) в блоке
     `server` файла сайта `Deploy/nginx/dispatch.myautocall.net.conf`; общий `/etc/nginx/nginx.conf` не трогать — на хосте рядом Safer.
     `gzip on` уже включён глобально. Старым App это не мешает: они не шлют `Accept-Encoding` и получают ответ как раньше, но и не ускоряются.
     App: в `App.xaml.cs` у `AddHttpClient` — `ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression =
     DecompressionMethods.GZip | DecompressionMethods.Deflate })`. Код сервера не меняется. JSON с `$type` обычно сжимается в 5–10 раз — это
     оценка, проверить на реальном ответе (`curl --compressed -w '%{size_download}'`). Нужна публикация App (B7 и B8 ушли в 1.0.0.2 без неё).
     Половина без другой не работает: только nginx — текущие App сжатие не запрашивают; только App — nginx JSON не сжимает.
     Отступление от V1/V3 — записать в [[plan]].
  2. Сжатие в самом сервере: `AddResponseCompression` + `UseResponseCompression` в `Program.cs` вместо nginx, App — как в варианте 1.
     Работает при любом nginx, но это правка кода сервера и отступление от V3 в `Program.cs`; сжатие в nginx проще и не нагружает приложение.
  3. Оставить — проблема только у ПК с медленной сетью (на 2026-12-04 — два ПК lukasz).
- **Решение:** вариант 1, 2026-12-07 (пользователь: «будем сжимать») — gzip в nginx (файл сайта) и распаковка в App; отступление записано в
  [[plan]] «Сжатие ответов API».
- **Сделано 2026-12-07:**
  - nginx — в `server` сайта (`Deploy/nginx/dispatch.myautocall.net.conf` и файл на хосте) `gzip_types application/json`, `gzip_proxied any`
    (сжимать и клиентам за прокси с заголовком `Via`), `gzip_comp_level 5`, `gzip_vary on`. На хосте: копия прежнего файла —
    `/home/ubuntu/dispatch.myautocall.net.conf.bak-20261207`, `nginx -t` без ошибок, `systemctl reload nginx` в 09:3x UTC; сайт, AutoCall V3
    и Safer отвечают, в `error.log` после перезагрузки записей нет.
  - App — `CreateCompressedHandler` в `App.xaml.cs` (`HttpClientHandler`, `AutomaticDecompression = GZip | Deflate`) для всех клиентов
    `AddApi` (вход, ActualCompany, DatCompany, Helpers, Settings, Maps) и `EngineDataService` (`Api/Dispatch/Request|Response`); метрики и логи
    App — без него (ответы маленькие). Опубликовано 1.0.0.3, `minimumRequiredVersion` 1.0.0.3 — App обновится при запуске.
  - nginx сжимает только ответы 200, 403 и 404 (так устроен модуль gzip) — ошибки 400/500 с `{ error }` идут как раньше, они маленькие.
    Проверить сжатие `curl` без входа не вышло: открытые JSON-ответы — 400.
- **Как проверить:** после запуска App 1.0.0.3 в `/var/log/nginx/access.log` хоста размер ответа (`$body_bytes_sent`, после сжатия) у
  `GET /Api/ActualCompany` и `POST /Api/Dispatch/Request` — было 3,7 МБ, ~8,9 МБ (`LoadDatCompanies`) и ~21,6 МБ (`LoadLoads`); в логе App —
  время `LoadLoads`/`LoadDatCompanies` у lukasz (PA51SUV, PCCC) против таблицы выше. После доработки логирования — одна запись App
  `Startup: boards ready in N s` с временем и размером каждого запроса старта и настоящий размер в `Slow request` (сейчас «0 bytes») — [[logging]] п. 4.2, 4.3.
- **Проверка 2026-12-07:** pilipenko.anton@gmail.com, App 1.0.0.3 (сессия 20261207-094628-b6beec, IP 3.69.38.43), против его запуска
  1.0.0.2 2026-12-04 10:13 с того же IP — ответы по `access.log`, в порядке запроса:

  | Запрос | 1.0.0.2, без сжатия | 1.0.0.3, gzip | Меньше в |
  |---|---|---|---|
  | `GET /Api/Settings` | 180 955 | 16 678 | 10,8 |
  | `GET /Api/ActualCompany` | 627 457 | 171 268 | 3,7 (логотипы — картинки, жмутся плохо) |
  | `Request` 4-й | 236 049 | 21 967 | 10,7 |
  | `Request` 7-й | 6 047 000 | 319 896 | 18,9 |
  | `Request` 9-й | 5 498 636 | 717 479 | 7,7 |
  | `Request` 10-й (самый большой, `LoadLoads`) | 25 303 013 | 2 290 756 | 11,0 |
  | **весь запуск** | **≈ 38,1 МБ** | **≈ 3,56 МБ** | **10,7** |

  Данные за три дня немного изменились, но порядок ответов и их состав те же. Ошибок в сессии нет (только предупреждение MicroSIP — на этом
  ПК софтфона нет). У pilipenko быстрая сеть, время запуска почти не изменилось (~10 с); выигрыш по времени ждём на медленной сети lukasz:
  те же 21,9 МБ `LoadLoads` при ≈ 82 КБ/с шли 266 с, сжатые ~2 МБ — порядка 25 с (оценка).
- **Проверка 2026-12-07 (рабочий день lukasz, App 1.0.0.3):** PA51SUV — три запуска, `LoadLoads` 9,9 / 15,5 / 6,5 с, `LoadDatCompanies` ≤ 6 с
  (до сжатия — 63–122 с и 21–51 с, старт 2–3 мин); ещё три ПК (DS71H3V, FPDPNG9, OFFICE23) — без `Slow request Load*`. PCCC (Windows 8.1, был
  максимум ≈ 5 мин) 2026-12-07 не запускался. Сессия 1.0.0.0 (0c783d, с 2026-12-02) всё ещё открыта — 24 `Connection lost`, не обновлена.
  Попутно: `latlng` Brokersnapshot на точке 40.76709, -80.7282 — разовый сбой 17:26 UTC, не при каждом старте (см. «Наблюдения» 2026-12-07).
- **БД и сервер — не узкое место (разбор 2026-12-07):** сервер меряет каждый `Request` (БД + обработка, без отправки) и пишет `Slow request` от 5 с —
  для `LoadLoads`/`LoadDatCompanies` таких записей нет ни разу (есть только `SaveLoads`, `SaveDatCompany`, `ConfirmationSend` и т. п.). На
  быстрой сети весь `LoadLoads` с передачей 25 МБ — 2–3 с (pilipenko), у быстрого ПК lukasz — 5,6–9 с. Время уходит на передачу.
- **Открытый постоянно App под lukasz** (2026-12-07): одна сессия 20261202-130545-0c783d — App 1.0.0.0, запущен 2026-12-02, Windows-пользователь
  Kritika Basant, IP 174.183.109.78 (опрашивает `Response` весь день). На этом ПК старт был быстрым (`Slow request Load*` нет) — держат открытым
  не из-за загрузки. Сжатия и исправлений B6–B8 у него нет до перезапуска. Медленные ПК (PA51SUV, PCCC) с 2026-12-04 не запускались — получат
  1.0.0.3 при следующем запуске.
- **Что ещё грузится при старте (Torpedo, компания lukasz, 2026-12-07):**
  - `LoadLoads` — 1 892 груза, из них на досках ASSIGNED LOADS только ~131; остальное — ACCOUNTING. На Carrier Accounting лежат 1 035 грузов
    `Billed` и 204 `Canceled1` — все старше года (самый старый — 2005 г.): 65 % грузов запуска. Груз уходит с ACCOUNTING в историю
    после `paid` (`Completed`) или `canceled2`; пока статус не сменят, App грузит его при каждом старте (логика V1). У DDM так же:
    3 036 `Canceled1` на Broker Accounting, 2 758 из них старше года, — ~85 % грузов запуска.
  - Половина объёма груза — `Comments` и `Comments2` (XAML Telerik, ~2,8 КБ каждое даже почти пустое): 10,5 МБ из 21,6 МБ; XAML жмётся хорошо.
  - `LoadDatCompanies` — 9 541 брокер и карриер; жмётся хорошо.
  - `GET /Api/ActualCompany` — 3,7 МБ, из них логотипы 22 компаний ~1,9 МБ (`LogoBig` в среднем 82 КБ). Картинки gzip почти не сжимает —
    после сжатия логотипы будут самой большой частью старта Torpedo (оценка ~1,5 МБ из ~4–5 МБ).
  - Оценка старта Torpedo с 1.0.0.3: ~4–5 МБ — около 1 мин при 82 КБ/с (PCCC) и ~20–25 с при ~215 КБ/с (PA51SUV) вместо 2–5 мин.
- **Варианты дальнейшего ускорения (не решено):**
  1. Убрать старые грузы с ACCOUNTING — перевести в `paid`/`canceled2` (клиенты сами или разовой правкой данных с их согласия). Без кода,
     самый большой выигрыш: Torpedo −65 % грузов запуска, DDM −85 %.
  2. Уменьшить логотипы Torpedo — перезалить в `/Admin/DispatchCompanies` меньшего размера (проверить качество в документах). Без кода.
  3. App: сначала грузить ASSIGNED LOADS (`Types` = Carrier, Broker — поле уже есть в `LoadLoadsRequestData`), потом ACCOUNTING в фоне — доска
     через секунды. Только App, контракт не меняется; отступление от V1. **Решено 2026-12-07 (пользователь), не сделано** — подробно в [[plan]]
     «Доски ACCOUNTING грузятся в фоне»: пока грузы ACCOUNTING не пришли, на этих досках — тот же индикатор, что при входе в App, с текстом
     «Loading accounting loads…»; там же — что учесть при реализации.
  4. Не стоит: ускорять БД (она не узкое место), параллельные запросы (один канал), gzip 9 или brotli (+10–20 %), кэш грузов в App с
     догрузкой изменений (новый метод сервера — меняет контракт `AutoDispatch.Dtos`).

## B11. Census: поиск с пустым фильтром — Brokersnapshot 500 «Missing required parameters»

- **Статус:** решено 2026-12-07, не сделано.
- **Замечено:** 2026-12-04 14:23:48 UTC, один раз.
- **Пользователи:**

  | Пользователь | Сессия | Время UTC |
  |---|---|---|
  | szymon@ddmlogistics.com (DDM) | 20261204-140351-ce42b2, App 1.0.0.2 | 2026-12-04 14:23:48 |

- **Симптом в логах:** сервер — `Brokersnapshot [500] /api/v3/companies?Limit=20&include=3: {"Success":false,"Error":{"Message":"Missing required
  parameters"}}` (`/Api/Census/Search`); App сразу за ним — Error `Filter_TextChanged` без текста.
- **Что видит пользователь:** в окне Census of Companies (`CensusOfCompaniesDialog`) остаётся список последнего удачного поиска — при неудаче
  `Filter_TextChanged` только пишет ошибку в лог, `Model.Companies` не трогает; сообщения нет. Так же при любой другой ошибке поиска
  (например, Brokersnapshot недоступен).
- **Причина:** окно ищет через 1 с после каждого изменения фильтра. Когда все поля фильтра пустые (например, текст стёрли), `CensusService.Convert`
  отдаёт только `Limit`, и Brokersnapshot отказывает. В V1 так же (`AutoCall.Logic.BLL/Services/CensusService.cs`). Текст ошибки в логе App теряется:
  `_l.e("Filter_TextChanged", result.ErrorMessage)` передаёт его аргументом шаблона без места подстановки (тоже как в V1).
- **Варианты:** (1) сервер: при пустом фильтре (только `Limit`) не звать Brokersnapshot и вернуть пустой список; (2) оставить — единичная запись,
  пользователь ничего не теряет.
- **Решение:** 2026-12-07 (пользователь) — вывести пояснение: при пустом фильтре ничего не найдётся. Правка App в `CensusOfCompaniesDialog`:
  если пусты все доступные поля фильтра (DOT#, MC#, Name, Street, City, State, Phone) — запрос не отправлять, список очистить и показать в
  окне текст вроде «Enter DOT#, MC#, name, address or phone to search». Отступление от V1 (там запрос уходил и падал). Нужна публикация App.
  2026-12-07 (пользователь) — сообщение показывать и при других ошибках поиска.
- **Какие ещё ошибки возможны** (цепочка App → `Api/Census/Search` → Brokersnapshot `api/v3/companies`; сервер превращает любой отказ
  Brokersnapshot в `InfoException` → 400 с текстом; у App на `Api/*` два повтора Polly при сбое сети и 5xx; лог с 2026-12-01):

  | # | Ошибка | Откуда | Что получает App | Было |
  |---|---|---|---|---|
  | 1 | пустой фильтр | Brokersnapshot 500 «Missing required parameters» | 400, JSON Brokersnapshot | 1 раз (этот баг) |
  | 2 | Brokersnapshot не отвечает | таймаут сервера 60 с (`ExternalTimeout`) | через 60 с — 400 «The request was canceled due to the configured HttpClient.Timeout of 60 seconds elapsing.» | поиск — нет; карточка по DOT — 1 раз в сбой 2026-12-03 |
  | 3 | Brokersnapshot отвечает ошибкой (500, 502, 503) | сбой у них | 400, первые 200 символов ответа — JSON или HTML-страница | поиск — нет; геокодинг — 500/502 в сбои 2026-12-03 и 04 |
  | 4 | Brokersnapshot не принял ключ (401) или ключа нет в конфиге | `Brokersnapshot:ApiToken` | 400, текст Brokersnapshot или «Brokersnapshot is not configured» | нет |
  | 5 | нет связи с сервером AutoDispatch | сеть пользователя, перезапуск контейнера при выкладке | после 2 повторов — «An error occurred while sending the request» и т. п. | — |
  | 6 | непредвиденная ошибка сервера | исключение в коде | после 2 повторов — 500 «Server error {номер}» | нет |
  | 7 | вход истёк (JWT 30 дней) или пользователь удалён | [[audit]] A3, A5 | 401 — «Server responded 401» или «Unauthorized»; перелогин запускает `EngineManager` | — |

  Пустой результат — не ошибка: список очищается, сообщения нет (как в V1).
- **Решение по ошибкам 2–7:** 2026-12-07 (пользователь, как предложено) — очистить список и показать в окне одно общее «Company search failed.
  Try again later.»; сырой текст (JSON, HTML) пользователю не показывать, а писать в лог App с текстом ошибки — закрывает кандидата [[logging]]
  о потерянном тексте `Filter_TextChanged`.
- **Тот же поиск в других местах** — 2026-12-07 (пользователь): так же — сообщение пользователю, текст ошибки в лог App. Сейчас:

  | Место | Что делает при ошибке сейчас |
  |---|---|
  | автоподбор брокера по имени в карточке груза (`EditBaseLoadControl`) | подсказки не показывает, в лог — `Filter_TextChanged` без текста |
  | автоподбор брокера по имени на Carrier History (`DispatchCarrierHistoryBoard`) | так же |
  | поиск по MC# в карточке груза (`EditBaseLoadControl.tbMcNumber_LostFocus`) | ничего не показывает, в лог — без текста |
  | данные брокера груза по MC# для инвойса (`DispatchActions.CreateInvoiceAction`) | в лог не пишет, строит инвойс без данных компании из FMCSA |

  При реализации: в автоподборах и при уходе с поля MC# — не модальное окно (оно прервёт ввод), а текст у поля или в выпадающем списке;
  в Create Invoice — `MessageBoxEx.Alert` о том, что данные компании из FMCSA не получены.
- **Объём правки:** только App (`CensusOfCompaniesDialog`, `EditBaseLoadControl`, `DispatchCarrierHistoryBoard`, `DispatchActions`), сервер не
  меняется. Отступление от V1 — там ошибки поиска так же молча уходили в лог. Нужна публикация App.

## B12. App: карточка груза зависает при Ctrl+C / Ctrl+V в комментарии

- **Статус:** не разобран; нужен стек UI-потока в момент зависания.
- **Замечено:** 2026-12-08, ручная проверка на локальном сервере (Windows Server, вход по RDP): копирование и вставка текста в комментарий
  карточки груза (`EditLoadDialog`, поле — Telerik `RadRichTextBox` с `XamlDataProvider`, `EditContainerLoadControl.xaml:782`) — App
  перестаёт отвечать, пришлось завершать процесс. Дважды подряд (сессии `20261208-100031-a80424`, `20261208-101001-05d7a5`).
- **Симптом в логах:** ничего — после `Dialog EditLoadDialog opened` записей нет, нет и `AutoDispatch exited`. Последние записи сессии до сервера
  не доходят (пачка не отправлена) — они только в локальном файле App.
- **Пользователи:** только при проверке; жалоб из боя нет. В V1 тот же контрол.
- **Версии причины (не проверены):** буфер обмена через RDP (`rdpclip`) — вызов буфера обмена в WPF блокируется; вставка форматированного
  текста в `RadRichTextBox` и цикл через двустороннюю привязку `XamlDataProvider`.
- **Как разобрать:** воспроизвести и не закрывать App; снять стек процесса (`dotnet-stack report -p <pid>` или дамп `dotnet-dump collect`).

## Наблюдения (не баги)

- **Сбой сервиса часовых поясов `keeppingin.com` не даёт сохранить груз.** При сохранении груза сервер берёт часовой пояс точек отправления и
  доставки (`DispatchService.SetTimeZoneOffsetAsync` → `GeocodeService.GetTypedTimeZoneAsync`); при ошибке — `InfoException`, груз не
  сохраняется, App показывает в окне груза текст ошибки. 2026-12-08 11:00 UTC локально — два раза подряд 502 (Bad Gateway) на новом грузе
  (`GetTypedTimeZone` + `Dialog EditLoadDialog error shown: Response status code does not indicate success: 502`); через несколько минут
  тот же запрос — 200. В бою за 2026-12-01…08: 2026-12-03 11:00 — 502, 2026-12-04 17:08–17:09 — два таймаута 10 с. Кратковременные сбои
  внешнего сервиса; пользователь повторяет Save. Пока редко — правка не нужна; если участится — кэш часовых поясов по точке/дате или
  повтор запроса.

- **2026-12-07 05:00 — 2026-12-08 05:20 UTC (разбор 2026-12-08).** Ошибок App нет; у сервера — одна вспышка:
  - **17:26:11–21 — `latlng` Brokersnapshot на точке 40.76709, -80.7282** (OH-154, Lisbon, OH). Webhook CarrierView `/Dispatch/UpdateLocation`
    передал новое положение трака → событие ушло всем открытым App lukasz → каждый запуск в своём `Api/Dispatch/Response` сам запросил адрес
    точки (`DispatchService.LoadNameOfLocationAsync(BaseDispatchDto)` → `GeocodeService.GetFormattedPlaceNameAsync`): 5 запусков + webhook —
    6 параллельных запросов одной точки. Brokersnapshot в эти 10 с ответил один раз 500 (HTML их nginx), остальные — таймаут 5 с. В 17:33
    следующее обновление получило адрес, точка в `GeocodeAddress` с 17:33:34. Точка не «плохая» — кратковременный сбой Brokersnapshot;
    в 18:44 — так же одна точка 34.43685, -84.91998 (webhook). Пользователь видит положение без адреса до следующего обновления, событие
    до него доходит позже на ~5 с. **Ранее (2026-12-07) ошибочно записано как «при каждом старте» — нет, один раз.**
    Кандидат (не решено): одиночный путь `GetFormattedPlaceNameAsync` не объединяет одинаковые параллельные запросы, а пакетный
    (`RequestAddressOnceAsync`) объединяет — перевести одиночный на тот же `_addressRequests`: в Brokersnapshot уйдёт 1 запрос вместо N.
  - Предупреждения: `Connection lost` / `Metrics report failed` — в основном старая сессия lukasz 1.0.0.0 (0c783d, 37 записей — сеть того ПК),
    4 — сессия lukasz 1.0.0.3 (OFFICE23, ночью), 2 — info@agkexpress.com (1.0.0.2, одна минута). `LogIn failed: ukasz@gta-network.com` —
    опечатка в логине. `history-cleanup iteration took 1m 15s` — норма для прогона (B3).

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
  **2026-12-03 — повторилось на том же ПК, причина найдена — см. B10.**
- **2026-12-02 12:31–12:33 — разрыв связи на 35 с у info@agkexpress.com (EUROZ).** `Metrics report failed` (connection reset) и
  `Connection lost` → `Connection restored after 35 s`; сервер в это время не перезапускался — сбой сети у клиента.
- **2026-12-03 14:28:16 UTC — `Load 'fabcbd8e-823a-7fd3-cf9d-78611bda8ec7' was not found` на `/Confirmation/` — сканер ссылок Microsoft.**
  Такого груза нет ни в `autodispatch`, ни в V1 `d_Load`; у всех 89 832 грузов Guid версии 4, у этого — 7. Guid получен из настоящего
  груза #56373 `efabac5d-590f-4ec0-be6c-45388acf5db4` заменой символов: буквы a–f +1 по кругу, цифры +3 по модулю 10. Запрос пришёл
  через 10 с после `ConfirmationSend` lukasz@gta-network.com на ryan.morgan@sultantrans.com (14:28:06), с 72.152.84.131 (ARIN: Microsoft):
  одиночный GET без app.js/css. С 72.152.84.9 позже (14:49) скачан подписанный PDF, `HEAD` с 104.47.57/58.254 (Microsoft, почта) — 405.
  Получатель открыл правильную ссылку в 14:28:58, подписал в 14:29:17 и скачал PDF — ничего не потеряно. По всей видимости, защита почты
  получателя проверяет, отвечает ли сайт на подменённую ссылку. Правка не нужна; при повторах — та же картина: Guid не версии 4, IP Microsoft,
  рядом `ConfirmationSend` того же груза. Проверка: `zgrep '<Guid>' /var/log/nginx/access.log*` на хосте.
- **2026-12-03 — единичные записи, правка не нужна.** `GetTypedTimeZone` (11:00 UTC): keeppingin.com `TimeZone_Get` ответил 502, один раз
  (webhook `/Dispatch/UpdateLocation`). `GeocodeAddress: … Violation of PRIMARY KEY 'PK_GeocodeAddress'` (14:02, warning): два запроса
  одновременно сохраняли один адрес, второй не записался — адрес в кэше есть. `Load 12922 … DatCompanyId is NULL` на `/Confirmation/` (20:16):
  открыта старая ссылка (груз июня 2026, подписан тогда же), у груза больше нет карриера — страница Error, как в V1. `SignIn failed: info@agkexpress.com`
  (12:58) — со следующей попытки вход прошёл. `Metrics report was not accepted` (10:57) — у старой сессии App во время перезапуска сервера.
- **2026-12-04 00:00–09:20 UTC — ошибок нет.** Только warning: 41 у одной сессии lukasz@gta-network.com — App 1.0.0.0, запущен 2026-12-02 19:03
  (`C:\Users\accou`, сессия 0c4795), с тех пор не перезапускался: `Metrics report failed` 23 и `Connection lost: Response: The operation was
  canceled` 18 с 01:31 до 08:29 — обрывы сети ПК, App переподключается. Ещё одна запись `Connection lost` у другой его сессии и warning
  длительности history-cleanup (B3).
- **2026-12-04 10:00 – 2026-12-07 05:00 UTC — разбор лога.** Error 118, все 2026-12-04, Fatal нет; 12-05 и 12-06 (выходные) — только warning.
  Почти все ошибки — сбой Brokersnapshot `geo/google/latlng` 17:02–17:40 UTC (таймауты 5 с, 500, 502) и его следствие `LoadNameOfLocation`
  на webhook `/Dispatch/UpdateLocation`. В то же окно keeppingin.com `TimeZone_Get` дважды не ответил за 10 с (`GetTypedTimeZone`, 17:08 и 17:09) —
  у info@agkexpress.com три `SaveLoads` по 10 с (сохранение прошло, ждало часовой пояс). Остальное:
  `SaveDatCompany` 19,8 с у szymon@ddmlogistics.com — внутри запроса уходят два письма карриеру (Insurance Instructions, Carrier Registration
  Confirmation) через SMTP компании, как в V1; `ConfirmationSend` 7,3 с у lukasz — тоже SMTP. Трекер CarrierView у 56392 после снятия карриера
  (2026-12-04 18:00, см. B9) слал позиции ещё 28 ч — 189 снимков груза: при снятии карриера App трекер не выключает, для этого отдельное действие
  `DisableCarrierViewTracker`, как в V1. `Load 21702 … DatCompanyId is NULL` на `/Confirmation/` (2026-12-07 04:57) — старая ссылка, как 12922.
  `LogIn failed: dispatch@oldjamesfreight.com` на сайте (14:23, один раз, повторного входа нет). `AutoPhoneV2: SipLogin is empty` у agkexpress и
  `MicroSIP is not running` у szymon — софтфон не настроен или не запущен. `Connection lost` / `Metrics report failed` — обрывы сети у lukasz и
  agkexpress. Все запуски App с 2026-12-04 10:00 — 1.0.0.2; B7 и B8 не повторялись.
