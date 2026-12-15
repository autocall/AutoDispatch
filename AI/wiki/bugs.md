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

- **Статус:** исправлено повторно 2026-12-09 14:49 UTC — пользователь поправил конфиг на хосте и перезапустил контейнер (см. «Повтор
  2026-12-09» ниже). Впервые исправлено 2026-12-02 — пользователь добавил `3.147.173.23` в IP-ограничения ключа; запрос с хоста — `"status" : "OK"`.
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
- **Повтор 2026-12-09.** 39 ошибок с 13:03:54 до 14:40:33 UTC (на момент разбора), по три на действие (повторы Polly) — 13 действий; текст
  `error_message` тот же, что 2026-12-02: «not authorized to use this API key. Request received from IP address 3.147.173.23, with empty referer»
  (`GeocodeService.cs:359`). Ошибка `8d511f7f` из жалобы — 14:23:31, lukasz.

  | Пользователь | Сессия | Ошибок |
  |---|---|---|
  | lukasz@gta-network.com | 20261209-130051-6fe9b7 | 24 (13:47–14:40) |
  | lukasz@gta-network.com | 20261209-130232-9d8bda | 3 (13:07) |
  | info@agkexpress.com | 20261209-130202-12088f | 12 (13:03–14:30) |

  До этого Distance работал: новые грузы с расстоянием (`autodispatch.dbo.Load`, `Distance > 0`) — 2026-12-03…12-08 все (48, 28, 25, 33),
  последний 2026-12-08 22:03 UTC; 2026-12-09 — 1 из 13 (03:20 UTC). Ключ сломался между 03:20 и 13:03 UTC 2026-12-09 — в этот промежуток
  пользователь правил `appsettings.Production.json` на хосте по B13/B14 (`Map:Key`, ключ OpenAI, `GoogleMap:JsKey` → ключ V3 `AIzaSyCM…TUu8`).
  **Причина — не подтверждена** (на хост с сервера разработки нет доступа), две версии:
  1. В `GoogleMap:Api` тоже попал ключ V3 `AIzaSyCM…TUu8` (например, скопирован весь блок `GoogleMap` из `appsettings.Development.json`, где
     `JsKey` и `Api` — этот ключ). Он рассчитан на браузер; с сервера Distance Matrix с ним и локально давал `REQUEST_DENIED`
     ([[app-testing]] 2.4). Боевой серверный ключ — ключ V1 `AIzaSyAN…O7vg` (`AutoCall/Sources/Web/Web/AppSettings.cs:15`, Release).
  2. В Google Cloud Console у ключа `GoogleMap:Api` поменяли ограничения (например, при правке referrer по B13 у ключа сменили тип
     Application restrictions с IP addresses на HTTP referrers — список IP при этом пропадает).

  Проверка: на хосте `sudo grep -A3 '"GoogleMap"' /home/autodispatch/config/appsettings.Production.json` — если `Api` начинается с
  `AIzaSyCM`, это версия 1: вернуть `AIzaSyAN…O7vg` и `docker restart autodispatch.web` (`JsKey` оставить V3). Если `Api` = `AIzaSyAN…O7vg` —
  версия 2: Console → Credentials → этот ключ → Application restrictions = IP addresses, `3.147.173.23` в списке (перезапуск не нужен).
  Итог проверить тем же `curl` Distance Matrix с хоста (`"status" : "OK"`). Пока не исправлено, в окне груза нет расстояния (текст ошибки
  под полем), груз сохраняется без Distance.

  **Исправлено 2026-12-09:** пользователь перезапустил контейнер (остановка 14:49:37, старт 14:49:55 UTC, ~18 с простоя). Последняя ошибка
  Distance — 14:46:49, всего 42; после старта ошибок нет. Первый новый груз после перезапуска (14:50:31, Marysville, OH → Chicago, IL) —
  Distance 297, тот же маршрут в 14:47 сохранился без расстояния. **Причина подтверждена пользователем — версия 1:** в `GoogleMap:Api` был
  ключ V3 `AIzaSyCM…`, возвращён серверный ключ V1 `AIzaSyAN…O7vg`. 12 грузов 2026-12-09 13:03–14:47 UTC остались без Distance (пересчёт —
  только сменой точки в карточке). Чтобы не повторилось: `JsKey` и `Api` — разные ключи, блок `GoogleMap` из `appsettings.Development.json`
  на прод не копировать — [[deploy]] «Секреты», `Deploy/AutoDispatch.Web/appsettings.Production.json.example`.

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

- **Статус:** **исправлено в коде 2026-12-09 (вариант 1, `ConfirmationKeep`), проверено руками локально 2026-12-09, опубликовано 2026-12-09 09:19 UTC** (сервер `fcfdfc3`). Логирование сбросов подписи —
  2026-12-08 ([[logging]] п. 2, сервер `38495a0`, App 1.0.0.4); 2026-12-08 воспроизведено руками в App — источник: открытая до подписи карточка
  груза. (Решение 2026-12-08 «пока не исправлять» пересмотрено 2026-12-09 после повтора в бою.)
- **После публикации следить:** Warning `Confirmation kept: load N (…), SaveLoad(s)` — сервер вернул то, что стёрла бы старая копия (в Details:
  `kept` — `signature` / `sent date` / `confirmation file`, `signedAt`, `sentAt`, `appCopyOlderSeconds`); `Confirmation reset` с
  `appCopyIsOlder: true` больше не должен встречаться, кроме смены карриера или файла confirmation в карточке.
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
- **Повтор в бою 2026-12-08** (первый день с логированием сбросов): 37 подписей, 12 записей `Confirmation reset` по 9 грузам, из них B9 —
  **одна**: груз 56434, lukasz@gta-network.com, сессия `20261208-121154-ab6fa1`. Лента: `ConfirmationSend` 18:49:46 → карточка груза
  открыта 18:50:05 (`ClientTime`) → карриер подписал 18:50:13 → в карточке OK, `SaveLoads` 18:50:40 — `reset: signature`, `appCopyIsOlder: true`
  (копия старше на 27,6 с) → получатель открыл ссылку в 18:51:41 — «not signed», Download в 18:55:28 — `Load '89bc0e1a-…' is not confirmed`.
  Повторной подписи до 2026-12-09 04:46 нет. Точно тот же сценарий, что при ручном воспроизведении. Остальные 11 записей — законные:
  снятие карриера (56417, 21787, 56420 — `Status` Assigned → None), смена ставки (21782, `LineHaul` 1950 → 2000, сессия старого App с 2026-12-05),
  повторная отправка confirmation (56418, 56408, 56433 — пара `SaveLoad` со сбросом даты отправки, затем `ConfirmationSend` со сбросом подписи,
  через 3–29 ч после подписи), сброс даты отправки без подписи перед повторной отправкой (56426).
  Почему так быстро: диспетчер отправляет confirmation, пока карриер на связи и ждёт письма, — открыл ссылку через 21 с, подписал через 6 с.
  Диспетчер в это время уже открыл карточку того же груза (за 8 с до подписи) и закрыл её OK через 27 с после. Задержки в прежних случаях — 13–35 с.
  Карриер может подписать ещё раз по той же ссылке (страница снова показывает форму, 56358 подписан дважды), но не знает, что нужно: письмо с
  подписанным PDF он уже получил, а Download даёт Error. Восстанавливать 56434 — решено 2026-12-09 не нужно.
- **Варианты (пересмотрены 2026-12-09 по данным логирования):**
  1. **Сервер: копия, взятая до подписи, подпись не стирает.** В `SaveWithHistoryAsync` для `Load`: в БД `ConfirmedDate` есть, в пришедшем
     грузе — NULL, и `LastModifiedDate` пришедшей копии **раньше** `ConfirmedDate` в БД (копия снята до подписи, допуск ~1 с) — оставить
     `ConfirmedDate`/`ConfirmedFile` из БД; так же `EmailConfirmationSent`/`EmailConfirmationSentDate`, если копия старше отправки.
     Писать Warning `Confirmation kept: load N …` вместо `Confirmation reset`. Прежняя трудность варианта 1 (законные сбросы не отличить
     по полям) снимается: законный сброс делает пользователь, который подпись видел, — его копия не старше подписи. 2026-12-08 у всех
     11 законных сбросов `appCopyOlderSeconds` = 0, у B9 — 27,6 с. Только сервер, без публикации App, действует и на старые App. Отступление от V1.
  2. App: при событии об изменении груза обновлять поля подписи в открытой карточке. Нужна публикация App; не покрывает старые копии App
     и сохранение раньше события.
  3. Сервер отклоняет сохранение устаревшей копии («груз изменён, откройте заново»). Защищает и остальные поля, но пользователь теряет
     правки в карточке, а позиции CarrierView меняют груз каждые ~5 мин — отказов будет много. Не рекомендуется.
  4. Оставить как в V1 (сейчас: 8 потерянных подписей за 5 рабочих дней, все — lukasz).
- **Решение:** 2026-12-07 (пользователь) — сначала логировать каждый сброс подписи и разобрать результаты: старая копия или законное действие,
  из какого окна. Задача — [[logging]] п. 2 (вместе с лентой действий пользователей, п. 1), делается в ближайшее время. Вариант исправления (1, 2
  или 3) — после разбора. Восстановление 6 грузов — не решено.
  **2026-12-09 (пользователь): вариант 1.** 56434 не восстанавливать. На вопрос «а если в открытой карточке что-то меняли, пока карриер
  подписывал» — правки карточки сохраняются, подпись остаётся: так же, как если бы карточку открыли сразу после подписи (карточка сама подпись
  не сбрасывает и при смене ставки, дат, адресов — сбрасывают только окно Line Haul, удаление файла подписи, снятие карриера, Delete
  Confirmation, повторная отправка; если изменились условия — диспетчер отправляет confirmation заново, как сейчас).
- **Как сделано (2026-12-09):** `ConfirmationKeep.Apply` в `SaveWithHistoryAsync` перед `ConfirmationResetLog.Write`, только для `Load` и только
  когда есть копия App (`LastModifiedDate` пришедшего груза; Undo — нет). Правило — по времени: копия не стирает то, что сервер записал после
  неё (все три даты ставит сервер): подпись (`ConfirmedDate`/`ConfirmedFile`) — если копия старше подписи; отправку (`EmailConfirmationSent`,
  `EmailConfirmationSentDate`) — если старше отправки; файл confirmation (`ConfirmationFile`/`ConfirmationDate`) — если в копии его нет и копия
  старше отправки (карточка открыта до создания confirmation — случаи 56352, 56358, 56379, где стёрт весь блок). Не возвращается ничего, если в
  копии другой карриер (`DatCompanyId`) или другой файл confirmation, чем в БД после возврата: пользователь сменил карриера, заменил или удалил
  виденный файл — подпись сбрасывается, как сейчас (`Confirmation reset`). Возвращённые поля попадают в сущность — ответ App и событие другим
  App показывают груз подписанным. Остальные изменения, сделанные на сервере, пока карточка была открыта (поля CarrierView, статус от
  задачи Waiting, правки другого диспетчера), старая карточка по-прежнему перезаписывает — как в V1, вне B9. Отступление от V1 — [[plan]].
  Тест `25_ConfirmationKeep` — сценарии 2026-12-08 (56434, карточка до confirmation, снятие карриера, окно Line Haul, повторная отправка,
  Undo, удаление/замена файла в карточке); 10 из 10 вместе с `23_ActionLog` и `24_AppVersion` (без сервера). Против сервера не проверялось:
  локальный сервер был занят сессией пользователя.
- **Как проверить руками** (локальный сервер с новым кодом, App Debug, груз с карриером на Carrier Dispatch; ссылка подписи —
  `https://localhost:7092/Confirmation/?LoadId={EntityId}`, Id — из `Action …: load N ({Id})` на `/Admin/Logs`; письма в Debug уходят только
  на `DebugEmailRecipient`). Смотреть: `autodispatch_local` — `SELECT ConfirmationFile, EmailConfirmationSentDate, ConfirmedDate, ConfirmedFile,
  Comments FROM Load WHERE [Index] = N`; `autodispatch_log_local` — `SELECT TimeStamp, Message, Details FROM Log WHERE Message LIKE
  'Confirmation %' ORDER BY Id DESC`.

  | # | Шаги | Ожидается |
  |---|---|---|
  | 1 | Create Confirmation + Send → открыть карточку груза → подписать в браузере → в карточке изменить Comments → OK | подпись и Comments на месте; `Confirmation kept … SaveLoads`, `kept: signature`; `reset` нет |
  | 2 | открыть карточку груза без confirmation → не закрывая, на доске Create Confirmation + Send → подписать → в карточке изменить Comments → OK | файл, отправка, подпись на месте; `kept: confirmation file, sent date, signature` |
  | 3 | Send → открыть карточку → подписать → в карточке удалить файл `confirmation_…_tmp.pdf` → OK | подпись снята; `Confirmation reset … SaveLoads`, в `changed` — `confirmationFile`; `kept` нет |
  | 4 | открыть карточку подписанного груза → изменить Comments → OK | подпись на месте; записей `Confirmation …` нет |
  | 5 | подписанный груз: окно Line Haul; другой — Unassign | подпись снята; `Confirmation reset`, `kept` нет |

- **Проверено руками 2026-12-09, сценарий 1** (локальный сервер с новым кодом, App Debug, груз 13131 UNITED GLOBAL): Resend Confirmation
  (письмо 07:03:06) → карточка груза открыта → подпись на `/Confirmation` в 07:04:15 → в карточке OK → `Confirmation kept: load 13131 (…),
  SaveLoads`, `kept: signature`, копия старше на 71,8 с (`appLastModified` 07:03:06.2 — после отправки, до подписи) → `SaveLoads`. В БД подпись
  и файл подписи на месте, `Confirmation reset` и `is not confirmed` после этого нет; карриер скачивает подписанный документ (проверено
  пользователем). Сценарии 2–5 руками не проходились (покрыты тестом `25_ConfirmationKeep`). По ходу: письмо сначала не уходило — при проверке
  [[logging]] п. 4.7 (2026-12-08 10:57) в локальной компании затёрт `SMTP_Password`, Gmail закрывал соединение; пароль введён заново.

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

- **Статус:** сделано в коде 2026-12-10, опубликовано 2026-12-10 в App 1.0.0.5 (обязательная, вместе с B15). Решено 2026-12-07.
- **Замечено:** 2026-12-04 14:23:48 UTC, один раз.
- **Пользователи:**

  | Пользователь | Сессия | Время UTC |
  |---|---|---|
  | szymon@ddmlogistics.com (DDM) | 20261204-140351-ce42b2, App 1.0.0.2 | 2026-12-04 14:23:48 |
  | lukasz@gta-network.com | 20261209-122831-62a202, App 1.0.0.4 | 2026-12-09 14:19:10, 14:19:17 |
  | lukasz@gta-network.com | 20261209-163520-08c79f, App 1.0.0.4 | 2026-12-09 16:52:32 |

  2026-12-09 — каждый раз сразу после `Dialog CensusOfCompaniesDialog opened`, в App — `Filter_TextChanged` без текста.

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
- **Тот же поиск в других местах** — 2026-12-07 (пользователь): так же — сообщение пользователю, текст ошибки в лог App. Изменено
  2026-12-10: в автоподборах и поиске по MC# — только лог (см. «Как сделано»). Сейчас:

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
- **Как сделано (2026-12-10):**

  | Место | Что видит пользователь | Лог App (Error) |
  |---|---|---|
  | окно Census, все доступные поля пусты (`IsSearchEmpty`: DOT#, MC#, Name, Street, City, State, Phone) | запрос не уходит, список пуст, по центру серым «Enter DOT#, MC#, name, address or phone to search» (в том числе сразу при открытии окна) | — |
  | окно Census, ошибка поиска | список пуст, по центру «Company search failed. Try again later.» (`CensusOfCompaniesViewModel.Message`) | `Census search failed: <текст ошибки>` |
  | автоподбор брокера в карточке груза | ничего (подсказок нет, как в V1) | `Broker search failed: <текст ошибки>` |
  | поиск по MC# в карточке груза | ничего (имя брокера не подставляется, как в V1) | `Broker search by MC# failed: <текст ошибки>` |
  | автоподбор брокера на Carrier History | ничего (подсказок нет, как в V1) | `Broker search failed: <текст ошибки>` |
  | Create Invoice | `MessageBoxEx.Alert` «Company details from FMCSA were not received. The invoice will be created without them.», инвойс строится дальше | `Create Invoice: company search by MC# failed: <текст ошибки>` |

  Пустой результат — как было: список пуст, без сообщения. Проверено: сборка App; вручную (пользователь, 2026-12-10, локально) — окно Census, автоподборы брокера, MC#, Create Invoice; текст ошибки в логе App есть (после правки `{0}`).
  **Create Invoice ищет FMCSA, только если у копии груза в App есть MC#** (`clone.McNumber`; без MC# — сразу редактор). В V3 у грузов на
  доске MC# брокера нет никогда — см. B17 ниже; поэтому ветка «поиск не удался → Alert» вручную не проверена (2026-12-10, груз 9088:
  поиск не уходил ни до, ни после перезапуска App). После исправления B17 проверено вручную (пользователь, 2026-12-10, локально, неверный токен Brokersnapshot): окно Alert на 9088 показалось, в логе App — `Create Invoice: company search by MC# failed: {"Success":false,"Error":{"Message":"Invalid API Token. …"}}`.
  **2026-12-10 (пользователь), отступление от решения 2026-12-07:** в автоподборах брокера и поиске по MC# пользователю ничего не показывать,
  только текст ошибки в лог. Причина: красное «Search failed» у поля пугает и выглядит как ошибка ввода, хотя поля свободные и груз
  сохраняется; сбоев этих поисков с 2026-12-01 не было (все ошибки Census — пустой фильтр в окне Census). Автоподбор **клиента**
  (`customerRadAutoCompleteBox_SearchTextChanged`, `Helpers/SearchCustomers` — не Census) не трогался: там по-прежнему
  `_l.e("Filter_TextChanged", result.ErrorMessage)` без текста ошибки.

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

## B13. Карта выбора места: `Secrets:Map:Key` на проде не base64 — 500 на `Api/Maps/SelectLocationLink`

- **Статус:** исправлено 2026-12-09, карта на проде работает (подложка Google с ключом V3, проверено пользователем в App). Пользователь задал новый ключ на хосте, контейнер `autodispatch.web:a0620eb` перезапущен; ключ
  читается: `/Map?r=…` с поддельным токеном — 403 и `Map link invalid` (`MapService` создаётся), а не 500. Открытие карты из App — проверить
  по первому использованию.
- **Замечено:** 2026-12-08 20:20:41–20:24:42 UTC, 9 ошибок.
- **Пользователи:**

  | Пользователь | Сессия | Время UTC |
  |---|---|---|
  | info@agkexpress.com | 20261208-115418-5844b3 (6 ошибок), после перезапуска App — 20261208-202053-f7e1a8 (3) | 2026-12-08 20:20–20:24 |

- **Симптом в логах:** сервер — `ExceptionHandler: error …` на `/Api/Maps/SelectLocationLink`: `FormatException: The input is not a valid
  Base-64 string` в конструкторе `MapService` (`MapService.cs:36`, `Convert.FromBase64String(AppSettings.MapKey)`); App — по 3 попытки
  (повторы Polly), затем Error `Select location map failed` (`EditLocationDialog.Initialize`) и `UI error: Server error …`.
- **Что видит пользователь:** окно выбора места (`EditLocationDialog`) не открывает карту — «Server error …». Пользователь перезапустил App —
  то же.
- **Причина:** значение `Secrets:Map:Key` в `appsettings.Production.json` на хосте не base64 (ключ должен быть 32 случайных байта в base64,
  `AppSettings.Secrets.cs:38`). Конструктор `MapService` разбирает ключ при каждом создании сервиса, поэтому падает **любой** вызов `MapService`:
  `/Map` (кнопка Map, Show Trip), `Map/SelectLocation`, `Map/OrderStops`, `Api/Maps/*`. Раньше ошибок не было — удачные запросы к картам
  не логируются, и до 2026-12-08 картами в бою, видимо, не пользовались (с выкладки логирования `Map opened from main window` нет ни одной).
  Версия, не проверена: ключ вставлен с кавычками или префиксом, как ключ OpenAI (B14), или остался заглушкой из шаблона.
- **Варианты:** (1) проверить на хосте `Secrets:Map:Key` и задать новый ключ (`openssl rand -base64 32`), перезапустить контейнер — правка только
  конфига, выданных ссылок нет; (2) дополнительно — проверять ключ при старте сервера, а не в каждом вызове (отступление от V3, не обязательно).
- **Решение:** 2026-12-09 — новый ключ в конфиге (вариант 1).
- **Вторая причина (2026-12-09, после замены ключа):** страница `/Map` из App открывается (токен `r` разобран, панель Route есть), но
  подложка Google — «Oops! Something went wrong. This page didn't load Google Maps correctly». В `Secrets:GoogleMap:JsKey` на проде —
  ключ V1 `AIzaSyD5…mg0w` (`AutoCall/Sources/Web/Web/AppSettings.cs:16`, ограничен по HTTP referrer доменом сайта V1). Локально тот же
  ключ давал `RefererNotAllowedMapError` ([[app-testing]] 1.2), локальная проверка прошла с ключом V3 `AIzaSyCM…TUu8` из
  `appsettings.Development.json` — на прод его не переносили. Затронуты все карты: `/Map` (Map, Show Trip), `Map/SelectLocation`,
  `Map/OrderStops`. Варианты: (1) в Google Cloud Console добавить в ограничения ключа V1 referrer `https://dispatch.myautocall.net/*`;
  (2) поставить в `JsKey` ключ V3, если его ограничения допускают `dispatch.myautocall.net` (например, `*.myautocall.net/*`), и
  перезапустить контейнер. Правка — в консоли Google / конфиге на хосте, у пользователя.
  **2026-12-09:** пользователь поставил в `JsKey` ключ V3 `AIzaSyCM…TUu8` (вариант 2), контейнер перезапущен, сервер поднялся без ошибок.
  Проверка запросом без браузера невозможна (Google отвечает `NotLoadingAPIFromGoogleMapsError` любому ключу) — проверить открытием карты в App.

## B14. Разбор PDF rate confirmation: OpenAI отклоняет ключ (401)

- **Статус:** открыт, ждёт действующего ключа OpenAI; 2026-12-09 пользователь убрал `@"` из значения в конфиге на хосте (синтаксис),
  контейнер перезапущен. Известно с 2026-11-27 ([[deploy]] «OpenAI») — в бою впервые 2026-12-08.
- **Замечено:** 2026-12-08 21:42:46–21:42:49 UTC, 3 попытки подряд.
- **Пользователи:** lukasz@gta-network.com, сессия 20261208-121154-ab6fa1.
- **Симптом в логах:** `OpenAI [401]: Incorrect API key provided: @"sk-oaR…MYO"` и `ExceptionHandler: error …` на
  `/Api/Dispatch/Helpers/ExtractLoadFromPdf` (`OpenAIService.cs:98`); App — `UI error: Server error c024a0fd`.
- **Что видит пользователь:** загрузка груза из PDF rate confirmation не работает — «Server error …».
- **Причина:** ключ из исходников V1 (`sk-oaRqV…IMYO`) OpenAI отклонял и в V1 (2026-11-20/22). Кроме того, в маскированном ключе в ответе
  OpenAI видны `@"` в начале — значение в `Secrets:OpenAI:ApiKey` на хосте, судя по всему, скопировано вместе с C#-литералом `@"…"`.
  Убрать кавычки мало — нужен действующий ключ.
- **Варианты:** новый ключ OpenAI в `Secrets:OpenAI:ApiKey` на хосте (без `@"` и кавычек), перезапуск контейнера; проверка — разбор PDF на проде
  (OpenAI забирает страницы по `{Website}/Temp/…`).
- **Решение:** 2026-12-09 — ждать действующий ключ (у пользователя пока нет).

## B15. Старые копии App работают днями — без ленты действий и исправлений

- **Статус:** дыра (см. «Проверено на проде 2026-12-09») закрыта 2026-12-10 — варианты 1 + 2, **опубликовано 2026-12-10: сервер `666956f` 09:48 UTC, App 1.0.0.5 (обязательная 1.0.0.5) ~09:50 UTC. Проверено на проде:** открытый с 2026-12-09 App 1.0.0.4 lukasz@gta-network.com (сессия 626768) — 09:51:05 `Request rejected, outdated App: no User-Agent, required 1.0.0.5` на `Api/Dispatch/Response`, 09:51:33 окно «Your session has expired». Было: действует после выкладки
  сервера **и** публикации App 1.0.0.5 с обязательным обновлением (порядок не важен). Первая правка — сделано в коде 2026-12-09, опубликовано
  2026-12-09 09:19 UTC (сервер `fcfdfc3`; минимальная версия в манифесте — 1.0.0.4) —
  [[plan]] «Принудительное обновление App». На момент публикации в логе с 2026-12-08 запусков старше 1.0.0.4 нет; закрыться могли только копии 1.0.0.3,
  не закрывавшиеся с 2026-12-07.
- **Замечено:** 2026-12-08 — после публикации App 1.0.0.4 (обязательное обновление) работали сессии, запущенные до неё: lukasz@gta-network.com
  `20261202-130421`, `20261202-130545`, info@agkexpress.com `20261205-141903`, `20261207-141637`. ClickOnce проверяет обновление только при
  запуске из «Пуска»; App, не закрытый днями (или запущенный со значка на панели задач мимо ClickOnce, как в AutoCall V3), остаётся старым.
- **Что теряем:** у таких сессий нет ленты `app.ui` (сброс подписи груза 21782 2026-12-08 — из сессии `20261205-141903`, без ленты окон),
  не действуют исправления App (B7, B8, сжатие B10).
- **Решение:** 2026-12-09 (пользователь) — закрывать старый App принудительно и показывать сообщение сервера. Сделано: вход старой версии — 426
  с текстом (как V3); запущенный старый App — 401 на `Api/*` → его окно входа → 426 с текстом → отмена закрывает App. Текст:
  «Your AutoDispatch version is outdated. Start AutoDispatch from the Start menu, it updates automatically, or download it at
  https://dispatch.myautocall.net/Download. If you start AutoDispatch from a taskbar icon, unpin it and pin AutoDispatch from the Start menu.»
  Пользователь старого App сначала видит «Your session has expired. Please sign in again.» — другого текста старый App показать не может.
- **Проверено 2026-12-09:** тест `24_AppVersion` против локального сервера с временным манифестом `minimumRequiredVersion="1.0.0.4"`: токен
  обычного входа с `AutoDispatch/1.0.0.3` — 401 с текстом; 1.0.0.4, мастер-вход, браузер — 200; `Api/Logs` от старой версии — не 401; вход
  мастер-паролем со старой версией — проходит. В UI старого App не проверялось (нужен пароль обычного пользователя).
- **После публикации:** `SELECT TimeStamp, Message, UserName FROM Log WHERE Message LIKE 'SignIn rejected, outdated App%' OR Message LIKE
  'Request rejected, outdated App%' ORDER BY Id DESC` — кого остановило; при каждой следующей публикации App с обязательным обновлением
  все старые копии закроются в течение минуты после выкладки манифеста.
- **Проверено на проде 2026-12-09 — не закрывает.** Две старые копии lukasz@gta-network.com, обе после сна ПК:

  | Сессия | Версия | Что было |
  |---|---|---|
  | 20261204-190321-ad7ee4 | 1.0.0.2 | связь вернулась в 14:42 после 4,6 дня (`Connection restored after 398691 s`); 14:42–16:04 — 10 отказов на `Helpers/SearchCustomers`, `SearchLoads`, `Settings/*`, в App 7 `Filter_TextChanged` (автоподбор брокера молча не работал); окна входа не было; 16:04:35 `AutoDispatch exited: closed` — закрыл сам пользователь (отказы `Settings/BoardsSettings2` — сохранение раскладки при выходе) |
  | 20261202-130545-0c783d (LAPTOP-CJUQ1T73) | 1.0.0.0 | связь вернулась в 20:34 после 18,8 ч; 21:22–21:43 — **16 успешных `Api/Dispatch/Request`** (SaveLoad, FileSave BOL); 21:46–21:47 — 5 отказов `SearchLoads`, `PlaceAutocomplete`; окна входа не было, последняя запись 22:04 — App работает дальше |

  **Причина:** у HTTP-клиента основного канала `EngineDataService` нет заголовка User-Agent (`App.xaml.cs:163` — в отличие от `AddApi<>`,
  строка 246; так же у `LogsApi` и `MetricsApi`). `AppVersionHelper.GetOutdatedMessage` без `AutoDispatch/x.y.z` в User-Agent возвращает
  null — `Request` и `Response` проходят. Отказ получают только запросы через `AddApi<>` (поиск, автоподбор, настройки, карты), а на их 401
  App окно входа не показывает — его показывает только `EngineManager` (401 на `Request`/`Response`), до которого отказ не доходит.
  В тесте `24_AppVersion` User-Agent задавался явно, поэтому дыра не видна. Так у всех вышедших версий, включая 1.0.0.4.
  Сон ПК — не причина, а то, почему копия дожила: во сне App заморожен (ни запросов, ни логов — у ad7ee4 последняя запись 2026-12-04 23:56:59
  `Connection lost`, следующая 2026-12-09 14:41), после пробуждения продолжает работать без перезапуска, ClickOnce не участвует; сам App версию
  во время работы не проверяет. Сервер видит старую версию сразу — первый отказ (`SearchCustomers`) через 1 с после `Connection restored`.
- **Варианты (2026-12-10):**
  1. App: User-Agent `AutoDispatch/x.y.z` и у `EngineDataService` (заодно `LogsApi`, `MetricsApi`) — действует для версий после правки;
     уже установленные 1.0.0.0–1.0.0.4 основной канал так и проходят.
  2. Сервер, вместе с 1: запрос на `/Api/*` с токеном App и **пустым** User-Agent — считать версией ≤ 1.0.0.4 и отклонять, когда минимальная
     версия в манифесте выше 1.0.0.4 (то есть со следующей обязательной публикацией App, в которой уже есть п. 1). Браузер User-Agent шлёт
     всегда, мастер-вход не проверяется. Тогда `Response` старого App получит 401 → окно входа → 426 с текстом → App закроется, как задумано.
  3. Сервер: запоминать версию сессии App (`X-Request-Id`) по любому запросу с User-Agent и отклонять по ней `Request`/`Response` — работает
     и для уже установленных копий, но сессия, не сделавшая ни одного такого запроса после перезапуска сервера, проходит; сложнее 2.
  Рекомендация — 1 + 2. Пока не исправлено, старые копии работают через основной канал, а поиск и автоподбор у них молча не работают.
- **Решение:** 2026-12-10 (пользователь) — 1 + 2; текст для пользователя оставить как есть (сначала «Your session has expired», текст сервера
  — в окне входа), доработку «показывать текст сервера на 401» не делать.
- **Как сделано (2026-12-10):** App — `App.xaml.cs`: `SetUserAgent` (`AutoDispatch/x.y.z`) у всех HTTP-клиентов сервера: `AddApi<>`,
  `EngineDataService`, `MetricsApi`, `LogsApi`. Сервер — `AppVersionHelper.LastVersionWithoutUserAgent = "1.0.0.4"`: пустой User-Agent считается
  этой версией (и в `AppVersionMiddleware`, и при входе); в логе — `Request rejected, outdated App: no User-Agent, required …`. Пока обязательная
  версия 1.0.0.4, ничего не меняется. Следующая публикация App — 1.0.0.5 (`ApplicationRevision` 5).
- **Проверено 2026-12-10:** сборка App; тест `24_AppVersion` против локального сервера с манифестом `minimumRequiredVersion="1.0.0.5"`:
  `AutoDispatch/1.0.0.4` и запрос без User-Agent — 401 с текстом; 1.0.0.5, мастер-вход (и без User-Agent), браузер — 200; `Api/Logs` с 1.0.0.4
  и без User-Agent — не 401; весь набор — 115 из 115. В UI старого App не проверялось.
- **После публикации 1.0.0.5:** в логе `Request rejected, outdated App: no User-Agent` — остановленные старые копии; у lukasz на
  LAPTOP-CJUQ1T73 (1.0.0.0, сессия `0c783d`) — первым.
- **Как это видит пользователь (по коду, 2026-12-10):** `MainWindow.OnSessionExpired` — сообщение «Your session has expired. Please sign
  in again.» → окно входа (email заполнен) → после **верного** пароля красным текст 426 (сервер проверяет сначала пароль, потом версию;
  неверный пароль — «Invalid email or password») → App сам не закрывается, только по Cancel или крестику → запуск из «Пуска», ClickOnce
  ставит обязательное обновление без кнопки «пропустить». Со значка на панели задач — снова старая версия и сразу 426 при входе.
  Когда: спящий ПК — через ~1 с после пробуждения; работающий App — в течение ~1,5 мин после выкладки манифеста (кэш 1 мин + `Response`
  ≤ 30 с), то есть посреди работы: несохранённое в открытой карточке груза при закрытии App пропадёт (в UI не проверялось) — обязательную
  версию выкладывать в нерабочее время клиентов. Доработка App «на 401 показывать текст сервера (`error` в ответе) вместо «session expired»»
  — не делать (пользователь, 2026-12-10).

## B16. Трекер CarrierView не выключается при снятии карриера

- **Статус:** сделано в коде 2026-12-09 (вариант 1, сервер), опубликовано 2026-12-09 09:19 UTC (сервер `fcfdfc3`). Раньше — в «Наблюдениях» (56392).
- **Замечено:** 56392 (2026-12-04, 28 ч позиций, 189 снимков груза), 56420 (снят 2026-12-08 20:47:59, позиции идут дальше — 83 Warning к 04:45).
- **Пользователи:** lukasz@gta-network.com — единственная компания с CarrierView (20 активных трекеров на 2026-12-09).
- **Симптом в логах:** Warning `UpdateLocation: load N (…) has no carrier, tracker … is still active` раз в ~5 мин ([[logging]] п. 4.4).
- **Что видит пользователь:** груз без карриера продолжает «ехать» по позициям водителя снятого карриера; каждая позиция — событие всем App и снимок
  истории груза. CarrierView продолжает трекать водителя (и, вероятно, считать трекер платным/активным).
- **Чем грозит (разбор 2026-12-09, 56420 — 10 ч после снятия):** статус груза позиции не меняют (webhook пишет только положение и поля
  CarrierView*), в Waiting груз не переводится. Последствия: (1) на доске у груза без карриера — положение, статус CarrierView (`drive`) и
  признак опоздания чужого водителя; если груз отдали другому карриеру **без** нового трекера — это выглядит как положение нового карриера
  (с новым трекером `TrackerId` заменяется, позиции старого перестают находить груз); (2) история положений и Show Trip груза засоряются чужим
  маршрутом (как у 9884, [[public-site]]); (3) рост БД — у 56420 за 10 ч 153 строки `HistoryLocationLoad` и 91 снимок `HistoryObject`;
  снимки, на которые ссылается история положений, `history-cleanup` не удаляет; (4) водителя снятого карриера продолжают отслеживать —
  его согласие было на этот рейс; (5) событие всем открытым App раз в ~5 мин и Warning в логе — мелочь. Не бесконечно: у 56392 позиции
  кончились через 28 ч (CarrierView сам завершает отслеживание). Стоимость в CarrierView от длительности — неизвестна.
- **Причина:** снятие карриера (`DispatchActions.UnassignAction`) трекер не трогает, выключает его отдельное действие `DisableCarrierViewTracker`
  (CarrierView `DeleteLoad`, поля CarrierView* груза — NULL). Как в V1.
- **Данные:** у 10 643 грузов `TrackerId` заполнен при пустом `DatCompanyId`, но позиции за 3 дня шлёт только один (56420) — это старые трекеры,
  у которых `TrackerId` не чистился; трекинга грузов без карриера нет. Значит, позиция по грузу без карриера — всегда трекер снятого карриера.
- **Варианты:**
  1. Сервер, webhook `CarrierViewUpdateLocationAsync`: позиция по грузу без карриера — выключить трекер (`DisableCarrierViewTracker` от
     системного пользователя) и не писать позицию. Трекер выключается через ≤ 5 мин после снятия; работает для всех версий App. Отступление от V1.
  2. Сервер, сохранение груза: `DatCompanyId` X → NULL при `TrackerId` — выключить трекер сразу (внешний вызов CarrierView внутри `SaveLoad`).
     Сложнее: сохранение ждёт CarrierView, при его ошибке — решать, отменять ли сохранение.
  3. App, `UnassignAction`: при активном трекере вызывать `DisableCarrierViewTracker` (или спрашивать). Нужна публикация App; другие пути снятия
     карриера (карточка груза) не покрывает.
  4. Оставить: Warning — сигнал, диспетчер выключает трекер сам.
- **Сейчас:** у 56420 трекер выключает диспетчер в App (действие Disable tracker на грузе) — запись в CarrierView, только по решению пользователя.
- **Как это устроено в App (2026-12-09):** карриера снимают правым кликом по грузу — **Unassign** (Carrier Dispatch) / **Unassign Carrier**
  (Broker Dispatch), `DispatchActions.UnassignAction`: чистит карриера, водителя, трейлер, место, `Status` → None, `TrackerId` не трогает.
  Трекер включают **вручную** — кнопка **Enable Tracker** (панель над доской или правый клик), окно `EnableTrackerDialog` спрашивает телефон
  водителя; при назначении карриера (`AssignCarrier`) он сам не включается (56434 — через 2 мин после назначения, 56420 — через 3 ч, 56417 — после
  смены карриера). **Disable Tracker** — там же, доступна, пока у груза есть `TrackerId`, в том числе после Unassign.
- **Как используют Unassign (2026-12-08):** не только смена карриера. 56417 — Unassign, через 11 мин другой карриер и новый трекер; 21787
  (agkexpress) — Unassign и сразу тот же карриер, новое confirmation; 56420 — Unassign 20:48, в 21:46 тот же карриер снова, в 21:50 опять
  Unassign. То есть Unassign применяют и чтобы «переоформить» того же карриера — тогда трекер того же водителя выключать не нужно (повторное
  включение — снова телефон и новое приглашение водителю от CarrierView).
- **Предложение 2026-12-09 (по вопросу пользователя «спрашивать или сообщать и сразу выключать»):** спрашивать — вопрос `MessageBoxEx`
  «Load 56420 has an active CarrierView tracker. Disable the tracker?» Yes/No (для нескольких грузов — один вопрос со списком), Yes — после
  успешного сохранения Unassign вызвать `DisableCarrierViewTracker` по каждому такому грузу (не до: копия груза в App ещё с `TrackerId` и
  вернула бы его); ошибка CarrierView — сообщение, что карриер снят, а трекер нет (можно нажать Disable Tracker). Только App, нужна публикация
  App; с B15 до всех дойдёт. Не выбран — пользователь выбрал вариант 1 (сервер).
- **Сравнение с вариантом 1 (сервер) на тех же случаях (2026-12-09):** 56417 — трекера при Unassign не было (позиций до Enable 13:56 нет) —
  оба варианта ничего не делают; 21787 — у agkexpress нет CarrierView; как образец «сразу тот же карриер» сервер трекер не тронет (позиция
  без карриера не успевает прийти), App задаст лишний вопрос; 56420 — сервер выключил бы трекер на первой позиции после Unassign
  (20:49:14, через ~1 мин), к повторному назначению того же карриера в 21:46 трекера бы не было — нужен Enable Tracker с телефоном; App —
  то же, если диспетчер ответил Yes, трекер остаётся только при No. После второго Unassign (21:50) первая позиция пришла в 21:51:13.
  Вывод: сервер покрывает все три; разница только в «тот же карриер через час» — и там исход зависит от ответа диспетчера, а не от варианта.
- **Решение:** 2026-12-09 (пользователь) — вариант 1 на сервере; каждое автоматическое выключение — в лог, чтобы по жалобе «трекер
  остановился» восстановить последовательность. Пользователь предполагает, что трекер не выключают, чтобы не включать его заново на новом
  карриере; но трекер привязан к телефону водителя снятого карриера — новому карриеру он показывал бы чужого водителя, а Enable Tracker
  недоступен, пока у груза есть трекер. Сохранить трекер имеет смысл только при возврате того же карриера.
- **Как сделано (2026-12-09):** `DispatchService.CarrierViewUpdateLocationAsync` — позиция по грузу без карриера (`DatCompanyId` пуст) →
  `DisableTrackerWithoutCarrierAsync`: `DisableCarrierViewTracker` от системного пользователя (CarrierView `PATCH /api/loads/{id}/disable`,
  поля CarrierView* груза — NULL, событие всем App — колонка Tracker пустеет, Enable Tracker снова доступен), позиция в груз **не пишется**.
  Прежний Warning `… has no carrier, tracker … is still active` заменён. Записи:
  - Warning `Tracker disabled automatically: load N ({Id}), tracker T, no carrier; last load change {UTC} by {пользователь}`; в Details —
    `trackerId`, `driverPhone`, `position` (координаты, адрес, тип), `lastChange`, `lastChangeBy`, `lastPosition`. «Последнее изменение
    груза» — обычно сам Unassign: позиции без карриера до выключения не сохраняются. Дальше — лента сессии этого пользователя на `/Admin/Logs`
    (`Action Unassign: load N`).
  - Отказ CarrierView (или нет токена) — Warning `Tracker auto-disable failed: load N ({Id}), tracker T: {текст}`, прочее — Error с тем же
    началом; позиция не пишется, следующая позиция пробует снова, кнопка Disable Tracker в App остаётся.
  - Как искать: `SELECT TimeStamp, Message, Details FROM Log WHERE Message LIKE 'Tracker disabled automatically%' OR Message LIKE 'Tracker
    auto-disable failed%' ORDER BY Id DESC`.
  Попутно: `_l.e(message, ex)` не пишет `InfoException` (бизнес-ошибки) — отказ CarrierView логируется явно через `_l.w` с текстом.
- **Проверено 2026-12-09:** тест `26_TrackerWithoutCarrier` против локального сервера (Debug — запись в CarrierView не уходит,
  `IsBlockedInDebug`): webhook по грузу 13079 (старый трекер 101787 без карриера) → ответ `success: true`, позиция не записана, трекер у груза
  на месте, в логе `Tracker auto-disable failed: … Debug: CarrierView PATCH /api/loads/101787/disable is not sent`. Весь набор — 113 из 113.
  Успешное выключение (настоящий CarrierView) проверится на проде на первом снятии карриера с трекером.
- **Проверено на проде 2026-12-09** (сервер `fcfdfc3` выложен в 09:19 UTC): первая позиция по 56420 после выкладки, 09:23:13 —
  `Tracker disabled automatically: load 56420 (d6cb75dd-…), tracker 109860, no carrier; last load change 2026-12-09 09:17:14 UTC by System`,
  в Details — телефон водителя и позиция (Spring Hill, TN). У груза `TrackerId` = NULL. Новая позиция в груз не записана; строка
  `HistoryLocationLoad` в 09:23:13 — снимок самого сохранения груза при выключении (старые координаты груза, как при кнопке Disable Tracker).
  «Last load change … by System» здесь — последняя позиция, записанная прежней версией до выкладки; в следующих случаях это будет сам Unassign
  с именем пользователя.
- **Как трекинг виден в App** (кроме кнопок): на досках Broker Dispatch и Broker Accounting — группа колонок **Tracker**: «Tracker» (значок
  положения — едет/стоит/опаздывает, телефон водителя, время последней позиции; пусто — трекера нет), «Tracker Status1» (статусы CarrierView
  `tracking_*` — состояние отслеживания) и «Tracker Status2» (остальные статусы CarrierView) — значками. Колонки могут быть скрыты в раскладке пользователя. В окне истории изменений груза
  — колонки `Tracker#` и `CarrierView Phone`.

## B17. Груз на доске без MC# и контактов брокера (и контактов клиента)

- **Статус:** сделано в коде 2026-12-10 (вариант 1), опубликовано 2026-12-10 09:48 UTC (сервер `666956f`), App не нужен. Найдено
  2026-12-10 при ручной проверке B11 (Create Invoice).
- **Пользователи:** сейчас никто — с 2026-12-01 сохранено 339 грузов, ни одного с брокером (`DatBrokerId`); 170 с клиентом, но ни у одного
  клиента (`CustomerCompany`) нет контактов. Брокеры (`DatCompany.EntityType = 1`, 17 514, MC# у 915) не менялись с 2026-07-22, клиенты — с
  2026-12-01 ни один. Затронет клиента, который начнёт вести брокеров на Carrier-доске или заполнять контакты клиента.
- **Симптом:** в карточке существующего груза Carrier-доски пустое поле MC# (и Contacts) при брокере с MC# в базе; Create Invoice не ищет
  данные компании в FMCSA и строит инвойс без них.
- **Причина:** LinqToDB навигации не грузит, поэтому `LoadConverter.ToDto` (MC# и контакты — из `source.DatBroker` / `source.Customer`)
  их не заполняет, а `LoadCompanyNames.IncludeCompaniesAsync` дописывает только имя брокера и клиента — MC# и контакты лежат в его кэше
  (`CompanyInfo`), но в груз не пишутся. App дописывает MC# и контакты из списка брокеров (`SetDatCompaniesAsync` → `RefreshCompanies`)
  только грузам, уже загруженным к этому моменту, а при запуске `LoadDatCompanies` стоит в очереди раньше `LoadLoads` — не дописывает
  никогда; после любого сохранения событие снова приносит груз без MC#, и `RefreshCompanies(loads)` копирует пустые MC# и контакты в другие
  грузы того же брокера. Как было в V1 — по коду не однозначно: `Load_ModelToDto` брал MC# из навигации EF6 `DatBroker` (не virtual, без
  `Include` в `LoadLoads`), заполнялась ли она — не проверено.
- **Чем грозит:** сохранение такого груза из карточки — `SaveCompaniesAsync` сравнивает MC# и контакты брокера с грузом и при расхождении
  **перезаписывает брокеру MC# и контакты пустыми** (так же контакты клиента). Сейчас на проде не случалось (см. «Пользователи»).
- **Варианты:**
  1. Сервер: `LoadCompanyNames.IncludeCompaniesAsync` дописывает в груз и MC#, и контакты брокера, и контакты клиента из своего кэша — как
     EF-ветка `LoadConverter` (строки про `DatBroker`/`Customer`). Кэш уже сбрасывается при сохранении брокера и клиента. Действует для всех
     версий App, без публикации App.
  2. Оставить — сейчас никто не затронут.
- **Решение (пользователь, 2026-12-10):** вариант 1.
- **Как сделано:** `LoadCompanyNames.IncludeCompaniesAsync` пишет в груз `McNumber` и `Contacts` брокера, затем `Contacts` клиента (тот же
  порядок, что в `LoadConverter.ToDto`: поле `Contacts` у груза одно; грузов и с брокером, и с клиентом в локальной БД нет). Кэш брокеров
  сбрасывают оба пути сохранения брокера (`SaveDatCompany`, `SaveCompaniesAsync`), кэш клиентов — `SaveCompaniesAsync` (другого пути
  сохранения клиента на сервере нет). Письма (инвойс, confirmation) `McNumber`/`Contacts` груза не используют — на них правка не влияет.
  App получает MC# с грузом при загрузке доски и в событиях после сохранения — для всех версий App.
- **Проверено:** тест `27_LoadCompanyNames.cs` (существующие брокер и клиент локальной БД, MC# и контакты меняются в транзакции и
  откатываются; из БД и из кэша); весь набор тестов сервера — 116 из 116. Вручную (пользователь, 2026-12-10, локально): у груза 9088 в карточке появился MC# 273.

## B18. App: Create Confirmation падает с `ToFewBraces` — `\` в конце имени шиппера

- **Статус:** **реализовано и проверено (2026-12-11), в коде закомментировано до решения о публикации** — App работает как V1:
  Create Confirmation / BOL с `\`, `{`, `}` в данных падает. Вариант 1 сделан в коде, проверен консольной программой и в App локально
  ([[app-testing]] сессия 10), затем по решению пользователя закомментирован (ниже «Решение»).
- **Замечено:** 2026-12-10 15:44–16:01 UTC, 9 падений на одном грузе — 21811 (`963fb7d0-8454-4da5-b553-65a1cab574fa`).
- **Пользователи:**

  | Пользователь | ПК (сессия) | Время UTC |
  |---|---|---|
  | info@agkexpress.com | vipex (73d72e ×2, 32f1ad, 6c23b2, fb3bd4 ×2) | 15:44, 15:45, 15:53, 16:01 ×2 |
  | info@agkexpress.com | okriv (af6760 ×3) | 15:57, 16:00 ×2 |

- **Симптом в логах:** `Action CreateConfirmation: load 21811 (…)` → `UI question: Create Confirmation: Show pickup address? — Yes` →
  Error `Unhandled Exception … RtfBraceNestingException: ToFewBraces at ReportService.GenerateConfirmation at
  DispatchActions.CreateConfirmationAction` и `UI error: App Error: ToFewBraces`.
- **Что видит пользователь:** окно «App Error: ToFewBraces», confirmation не создаётся. Не помогли ни повторы на двух ПК, ни три перезапуска
  App (vipex — 15:45, 15:52, 15:56). В 16:01 пользователь снял карриера с груза, удалил груз и завёл его заново (21813) с шиппером
  `GULFSTREAM 100` — confirmation создан и отправлен в 16:03.
- **Причина:** шиппер груза 21811 — новая запись справочника `GULFSTREAM 100\` с `\` на конце (опечатка; создана при сохранении груза в
  15:44, рядом в справочнике есть `GULFSTREAM 100` с 2026-06-04). `ReportService.GenerateConfirmation` подставляет данные в RTF-шаблон
  компании простой заменой текста (`[shipper]`, `[receiver]`, `[company_name]`, адреса, номера, контакты) без экранирования. `\` в конце
  имени и `}` шаблона после `[shipper]` дают `\}` — в RTF это символ скобки, а не конец группы, и Telerik `RtfFormatProvider.Import` падает
  с `ToFewBraces`. Код тот же, что в V1 (`ReportService.cs`), — ошибка перенесена как есть. Если `\` стоит в середине имени
  (`TNG\TRIPLE TRADING`), App не падает, но RTF читает `\TRIPLE` как неизвестную команду и выбрасывает её: в документе пропадает часть
  имени. `GenerateBOL` и `GenerateInvoice` подставляют данные так же: проверка 2026-12-11 — BOL с тем же шиппером падает с
  `UnclosedGroups`, invoice не падает, но теряет текст полей со спецсимволами. В шаблонах по умолчанию (`Web/…/Resources/Documents`)
  после `[shipper]` и `[receiver]` стоит `}`, после `[company_name]` — `\cell`.
- **Справочник сейчас** (`ShipperReceiverCompany`): имена с `\` в конце, на которых падение повторится, — у agkexpress
  (`Baltic - AGK EXPRESS CORP`) `GULFSTREAM 100\` (2026-12-10) и `WILEY METAL FABRICATING\` (2025-06, грузов нет); у TORPEDO EXPEDITED INC —
  `ICE CUBE "INNOVATION WAY\` и `CONTINENTAL SALES "LOTS 4 LESS\` (2025-06, по одному грузу, confirmation у них — загруженные PDF). Ещё
  10 имён с `\` в середине (2019, `C\O`, `PAK\CORNI` …). В именах карриеров (`DatCompany`) и в адресах и номерах грузов 2026 года `\`, `{`,
  `}` нет. Исправить или удалить шиппера в App нельзя: Edit и Delete в `ShipperReceiverCompaniesDialog` закомментированы (так же в V1).
- **Варианты:**
  1. **Рекомендация.** App: в `ReportService` экранировать `\`, `{`, `}` в подставляемых данных (имена, адреса, номера, контакты), но не в
     полях, где RTF собирает сам код (`[payment_instructions]`, `[accessorial_label]`/`[accessorial_value]`, `[equipment]` с `\'b0`).
     Исправляет и падение, и пропажу части имени. Нужна публикация App; отличие от V1 — записать в [[plan]].
  2. Данные: SQL (делает пользователь) — переименовать `GULFSTREAM 100\` и `WILEY METAL FABRICATING\` (убрать `\`). Кода не нужно, но
     следующая такая опечатка даст ту же ошибку. Можно сделать сразу, до варианта 1.
  3. Оставить как в V1 — обход: выбрать в грузе шиппера без `\`.
- **Решение (пользователь, 2026-12-11):** вариант 1 — сделан и проверен. **Затем (пользователь, 2026-12-11): не включать до решения о
  публикации.** `\`, `{`, `}` в данных пока считаются некорректными: пусть Create Confirmation падает, иначе confirmation формируется с
  некорректными значениями. Экранирование в коде закомментировано, поведение — как V1. Учесть при решении: `\` в **середине** имени
  (`TNG\TRIPLE`) и сейчас не роняет App, а молча выбрасывает часть текста из документа (см. «Причина»). [[plan]] «Данные в RTF-шаблонах App».
- **Как включить:** в `ReportService.cs` App раскомментировать блок `// B18 (AI/wiki/bugs.md)` после `ToFileName` (`RtfText`,
  `RtfFields`, `RtfValue`) и все строки `// B18:` (18 строк в `GenerateConfirmation`, `GenerateBOL`, `GenerateInvoice`), удалив строки
  над ними — исходный код стоит прямо над строками `// B18:`. Затем сборка, проверка ([[app-testing]] сессия 10) и
  публикация App.
- **Как сделано (2026-12-11, сейчас закомментировано):** `ReportService` App — `RtfText` (`\` → `\\`, `{` → `\{`, `}` → `\}`) и `RtfValue`: при каждой подстановке
  в шаблон (confirmation — блоки pickup/delivery и поля компании, BOL, invoice) значение экранируется, кроме полей, которые код собирает в
  RTF сам (`RtfFields`: `[equipment]` с `\'b0`, `[payment_instructions]` с `\bullet`/`\par`, `[accessorial_label]`/`[accessorial_value]` с
  `\par`) — в них экранируются составные части: строки Payment Instructions, подписи доплат (у Other — комментарий пользователя) и суммы.
  Словари полей хранят исходные значения — сравнение точек pickup/delivery по городу и дате не меняется. Поля, которые заполняются через
  `ReplaceText` (контакты карриера, адрес из FMCSA, размеры) и комментарии (XAML), идут в документ текстом — их не трогали.
- **Проверено (2026-12-11):** MSBuild `AutoDispatch.sln` — 0 ошибок. Временная консольная программа вызывала `GenerateConfirmation`,
  `GenerateBOL` и `GenerateInvoice` с шаблонами по умолчанию: **до правки** на данных с `GULFSTREAM 100\`, `GAC {TULSA}`,
  `TNG\TRIPLE TRADING`, доплатой Other `Fee {x}\`, Payment Instructions `Pay \ {fast}` — confirmation `ToFewBraces` (как в бою), BOL
  `UnclosedGroups`, invoice без этих строк; **после** — все три документа собираются, строки в тексте документа как есть; на обычных данных
  (Reefer +34°F, две доплаты, две строки Payment Instructions) текст всех трёх документов совпадает с текстом до правки символ в символ.
  **В App (2026-12-11, локально, UI Automation, [[app-testing]] сессия 10):** груз 13177 с шиппером `B18 TEST\`, получателем
  `B18 {TULSA}`, адресом `TNG\TRIPLE 1`, Pro# `B18{1}\`, доплатой Other `Fee {x}\` — Create Confirmation и Create BOL открываются, значения
  в документах как введены (`Fee {x}\: $25.00`); Create Invoice у груза 41 с Pro# `b235d3\` — Load# `b235d3\`. В логе Error нет. Не
  сделано: доплата Other в invoice через UI и сравнение обычного груза с прежним PDF (шаг 5).
- **Как проверить** (план 2026-12-11; шаги 1–4 и 6 выполнены — выше):
  1. **До публикации — локально**, как в [[app-testing]]: Debug App против локального Web `https://localhost:7092`, копия DDM
     Logistics, пользователь Anton Gmail. Взять тестовый груз (9086 или «--TEST--») с карриером и без confirmation; в карточке груза
     ввести новые значения: шиппер `B18 TEST\` (`\` на конце, как `GULFSTREAM 100\`), получатель `B18 {TULSA}`, Pro# `B18{1}\`,
     адрес погрузки `TNG\TRIPLE 1` (`\` в середине), доплата Other с комментарием `Fee {x}\`. Сохранить груз.
  2. **Create Confirmation** → «Show pickup address?» Yes. Ожидание: открывается редактор документа, шиппер, получатель, адрес и строка
     доплаты `Fee {x}\` — как введены. На сборке без правки здесь «App Error: ToFewBraces». Нажать Save (нужно для BOL), письмо
     карриеру в окне отправки — отменить.
  3. **Create BOL** (появляется после confirmation): шиппер `B18 TEST\`, получатель и адрес как введены. Без правки — `UnclosedGroups`.
  4. **Create Invoice**: Pro# `B18{1}\` и строка `Fee {x}\:` в документе. Без правки App не падает, но этих строк нет.
  5. **Обычный груз** без спецсимволов: confirmation, BOL и invoice выглядят как раньше (сравнить с прежним PDF того же груза).
  6. В `/Admin/Logs` нет `RtfBraceNestingException`.
     В шагах 3–4 закрыть редактор через Cancel — он ничего не сохраняет и не отправляет. Тестовый шиппер останется в справочнике
     копии: в App его не удалить. Шаблоны DDM могут отличаться от шаблонов по умолчанию: если поля нет в шаблоне, его нет и в документе.
  7. **После публикации — бой**: свои грузы и справочник у клиентов не заводим, смотрим лог. Первые Create Confirmation, BOL и Invoice на
     новой версии проходят без Error, и нет записей:
     ```sql
     SELECT TimeStamp, UserName, Session, LEFT(Message, 300) FROM autodispatch_log.dbo.Log
     WHERE TimeStamp >= '<дата публикации>' AND Level IN ('Error', 'Fatal')
       AND (Message LIKE '%RtfBraceNesting%' OR Details LIKE '%RtfBraceNesting%'
            OR Message LIKE '%ToFewBraces%' OR Message LIKE '%UnclosedGroups%')
     ```
     Шиппер `GULFSTREAM 100\` у agkexpress остался в справочнике: если его снова выберут в грузе, confirmation создастся.
- **То же на сервере (не входит в B18):** `ReportService.FillRtfTemplate` (Web — setup packet, Insurance Instructions) подставляет поля в
  RTF так же, через `WebUtility.HtmlDecode`, без экранирования; данные туда вводит карриер в форме setup packet. Ошибок в логе нет — не
  разбиралось.

## B19. App: окно фильтров — Cancel → «Save changes? Yes» роняет App (`DialogResult` после закрытия)

- **Статус:** **исправлено 2026-12-15 (вариант 1), проверено в UI локально, опубликовано 2026-12-15 10:09 UTC в App 1.0.0.6 (обязательная,
  вместе с B20; коммит `7c67440`).**
  Разобрано и решено 2026-12-14.
  Ошибка V1, перенесена как есть.
- **Замечено:** 2026-12-14 09:06 UTC, один раз — тестовый логин pilipenko.anton@gmail.com (App на машине разработки, сессия `de0b34`,
  доска Broker Accounting), пользователь создавал фильтр. «App Error» у клиентов в логе V3 не встречалось; у V1 лог App в БД не пишется —
  частота в V1 неизвестна. **Вторая ветка у клиента (найдено 2026-12-15):** lukasz@gta-network.com, сессия `626768`, 2026-12-09 18:29:37 —
  Cancel → «Save changes? Yes» → `UI error: Please enter 'name'` → `FiltersDialog closed: Cancel` через 1 с: правки потеряны без «App Error»;
  через 2 с окно открыто снова и закрыто Cancel. Использование окна в бою с 2026-12-09 по 2026-12-14: открыто 14 раз (lukasz и тестовый
  логин), «Save changes? Yes» — 2 раза (оба случая выше), «No» — 2.
- **Симптом в логах:** `Dialog FiltersDialog opened` → `UI error: Please enter column name and value` (нажат «+» без колонки и значения —
  проверка формы) → `UI question: Saving: Do you want to save changes? — Yes` → `Dialog FiltersDialog closed: Cancel` → Error
  `Unhandled Exception … InvalidOperationException: DialogResult can be set only after Window is created and shown as dialog. at
  FiltersDialog.btnOk_OnClick` и `UI error: App Error: …`. Запись `closed: Cancel` — раньше исключения: окно уже закрыто.
- **Что видит пользователь:** окно «App Error». Фильтр сохранён в настройки на сервере (`SaveSettings` завершился до исключения), но
  `ShowDialog` вернул false — доска фильтр не применяет до перезапуска App; при следующем открытии окна — старый список фильтров.
- **Причина:** у кнопки Cancel `IsCancel=True` (стиль `CancelButtonStyle` в `App.xaml`). WPF после обработчиков Click такой кнопки сам
  закрывает диалог с `DialogResult = false` (`Window.DialogCancelCommand`), `e.Handled` на это не влияет. `btnClose_OnClick` на «Yes» вызывает
  `async void btnOk_OnClick`, тот уходит в `await` сохранения настроек — обработчик возвращается, и окно закрывается как Cancel. Когда
  сохранение заканчивается, `DialogResult = true` у закрытого окна бросает исключение. Тот же путь при ошибке проверки на «Yes» (`Please
  enter 'name'`, `Please press '+' or clear 'value'`): сообщение показывается, затем окно всё равно закрывается как Cancel — правки теряются
  без ошибки. Код и стиль те же, что в V1 (`FiltersDialog.xaml.cs`, `App.xaml`).
- **Как воспроизвести:** любая доска → окно фильтров (Patterns или Records) → добавить фильтр с именем и колонкой → Cancel → «Do you want
  to save changes?» Yes → App Error; новый фильтр в доске не появился, после перезапуска App — появился.
- **Варианты:**
  1. **Рекомендация.** `FiltersDialog.btnClose_OnClick`, путь «Yes»: на время этого щелчка снять `IsCancel` у кнопки Cancel и вернуть его
     через `Dispatcher.BeginInvoke` после вызова `btnOk_OnClick`. Окно закроет сам `btnOk_OnClick` — с OK, доска применит фильтр; при
     ошибке проверки окно останется открытым с правками. Escape и Cancel → «No» — как сейчас. Нужна публикация App; отличие от V1 — в [[plan]].
  2. Только не падать: в `btnOk_OnClick` не ставить `DialogResult`, если окно уже закрыто. App Error уйдёт, но фильтр по-прежнему не
     появится в доске до перезапуска, а правки при ошибке проверки теряются.
  3. Оставить как V1.
- **Решение:** 2026-12-14 пользователь выбрал вариант 1, сделать позже. Отличие от V1 — [[plan]] «Окно фильтров App: Cancel → Yes».
  2026-12-15 (пользователь) — делать сейчас, выпустить вместе с B20.
- **Как сделано (2026-12-15):** `FiltersDialog.btnClose_OnClick`, ветка «Yes»: `btnClose.IsCancel = false` → `btnOk_OnClick` →
  `Dispatcher.BeginInvoke(ClearValue(IsCancelProperty))` — возврат к значению стиля. Возврат ставится в очередь **после** вызова
  `btnOk_OnClick`: при ошибке проверки его `MessageBoxEx.Error` крутит очередь Dispatcher, и поставленный раньше возврат сработал бы до
  выхода из Click — окно снова закрылось бы как Cancel. Сборка `AutoCall.WPF.csproj` (Debug, в отдельный каталог) — без ошибок.
- **Как проверить руками** (локально, Debug App против `https://localhost:7092`, как [[app-testing]]; кнопка — «Open Filters» на панели доски:
  Carrier/Broker Dispatch — фильтры шаблонов и записей, Accounting — записей):

  | # | Действие | Было (V1) | Ожидается |
  |---|---|---|---|
  | 1 | Open Filters → добавить фильтр, имя `B19 test`, колонка Origin, значение `Chicago` → «+» → Cancel → «Do you want to save changes?» Yes | «App Error: DialogResult can be set only…», фильтра на доске нет до перезапуска | окно закрывается без ошибки, `B19 test` сразу в списке фильтров доски; при повторном открытии окна — есть |
  | 2 | Open Filters → добавить фильтр без имени → Cancel → Yes | «Please enter 'name'», окно закрывается, правки потеряны | «Please enter 'name'», окно **остаётся** открытым с правками; ввести имя → OK — сохранено |
  | 3 | в фильтре ввести значение колонки без «+» → Cancel → Yes | «Please press '+' or clear 'value'», окно закрывается | сообщение, окно остаётся открытым |
  | 4 | сразу после шага 2 или 3 (окно открыто) — Esc, затем Cancel | — | оба раза тот же вопрос «Save changes?»; No — окно закрывается, изменения не сохранены (`IsCancel` вернулся) |
  | 5 | Cancel → No; кнопка OK | как сейчас | как сейчас |
  | 6 | уборка: Open Filters → удалить `B19 test` → OK | — | — |

  Лог (`autodispatch_log_local`): на шаге 1 — `UI question: Saving: Do you want to save changes? — Yes` → `Dialog FiltersDialog closed: OK`;
  на шагах 2–3 — `UI error: Please …` без `closed` сразу за ним; записей `DialogResult can be set only` нет.
- **Проверено в UI 2026-12-15** (пользователь, локально, Debug App с правкой, сессия `34c4b9`, Broker Dispatch, pilipenko.anton@gmail.com):
  шаг 1 — 09:42:40 `Saving … — Yes` → `Dialog FiltersDialog closed: OK`; шаг 2 — 09:42:57 `Yes` → `UI error: Please enter 'name'`, окно
  осталось открытым, закрыто только в 09:43:55 по `No`; шаг 3 — 09:45:09 `Yes` → `Please press '+' or clear 'value'`, окно открыто до
  `No` в 09:45:30; шаг 5 — `No` → `closed: Cancel`. Уборка — последнее сохранение `FiltersColumns` в 09:46:00, `B19 test` в нём нет.
  «App Error» и `DialogResult can be set only` нет. Нажатие после ошибки проверки (шаг 4) по логу не отличить: Esc или Cancel дают ту же
  запись `Saving … — No`.

## B20. App: «App Error» при уходе из поля города в карточке груза — Safer не находит место по place_id

- **Статус:** **исправлено 2026-12-15 (вариант 1), проверено в UI локально (оба пути), опубликовано 2026-12-15 10:09 UTC в App 1.0.0.6
  (обязательная, вместе с B19; коммит `7c67440`).** Разобрано 2026-12-14. После выкладки: в боевом логе вместо «App Error» — Warning
  `Place details not found: …`; `RadAutoCompleteBox_LostFocusAsync` / `SearchAddressSelectionChanged` в Error больше не должно быть.
- **Замечено:** 2026-12-14 13:44:23–13:45:41 UTC (`ClientTime`; в `/Admin/Logs` — 13:44:16–13:45:17), 7 раз за 80 с. Других случаев за всё
  время нет (`Details LIKE '%RadAutoCompleteBox_LostFocus%'`). **Повтор 2026-12-14 16:40 UTC у agkexpress** — вторая ветка, выбор подсказки
  из списка (`RadAutoCompleteBox_SearchAddressSelectionChanged`), см. ниже.
- **Пользователи:**

  | Пользователь | ПК (сессия) | Время UTC |
  |---|---|---|
  | lukasz@gta-network.com | Gamemax, Windows NT 10.0.26300, App 1.0.0.5 (`20261214-123616-63202b`) | 2026-12-14 13:44–13:45, 7 раз |
  | info@agkexpress.com | vladi, Windows NT 10.0.26300, App 1.0.0.5 (`4ca3f6`) | 2026-12-14 16:40:18, 1 раз (выбор из списка) |

- **Симптом в логах:** `Action CreateLoad` → `Dialog EditLoadDialog opened: load new` → 7 пар Error `Unhandled Exception … NullReferenceException
  at EditBaseLoadControl.RadAutoCompleteBox_LostFocusAsync at …RadAutoCompleteBox_LostFocus` и `UI error: App Error: Object reference not set
  to an instance of an object.` → `Dialog EditLoadDialog closed: Cancel` (13:45:40). Ошибок сервера рядом нет — `PlaceAutocomplete` и
  `PlaceDetails` ответили 200.
- **Что видит пользователь:** в новом грузе при уходе из поля города погрузки или доставки — окно «App Error»; координаты точки не ставятся,
  Distance не считается. Каждый следующий уход из этого поля — снова «App Error» (сервер кэширует ответ). Пользователь закрыл карточку
  Cancel (введённое пропало), в 13:46:07 завёл груз заново — 56491 (Avenel, NJ 07001 → Chicago, IL) сохранён в 13:47:59 с координатами.
- **Причина:** `EditBaseLoadControl.RadAutoCompleteBox_LostFocusAsync` (`EditBaseLoadControl.cs:177`): если в поле город вида «City, ST [ZIP]»,
  а координат нет, App ищет `PlaceAutocomplete` («адрес, город» или только город, если адреса нет), берёт первую подсказку и запрашивает
  `PlaceDetails`. `PlaceAutocompleteJsonParser.GetCityAndAddress` при любой ошибке разбора возвращает null, а код сразу берёт
  `location.Location` (строки 204 и 240) — NullReferenceException. `PlaceDetails` пустой, когда сервер отвечает `{"result": null, "status":
  "NOT_FOUND"}`: Safer `placeid` вернул `found: false` (`GeocodeService.GetPlaceDetailsAsync`); ответ кэшируется в `_placeCache` до
  перезапуска сервера.
  **Проверено 2026-12-14 запросами к Safer:** «Avenel, NJ 07001» — первая подсказка `postal_code` (`ChIJQzTD_WO0w4kRyDQN8RuKzLo`), `placeid` по
  ней — `found: false`; «433 Blair Road, Avenel, NJ 07001» и «Avenel, NJ» — находятся; другие города с ZIP (Mebane, NC 27302; Chicago, IL
  60632; Edison, NJ 08837; Dallas, TX 75201) — `found: true`. Avenel — не город, а часть Woodbridge Township.
  **Почему Safer не находит (2026-12-15, ответ и код Safer `D:\Develop\Safer\Source`):** подсказки (`geo/google/autocomplete`) — только текст и
  place_id, координат в них нет by design; координаты даёт второй запрос `geo/google/placeid` (`GeoService.GetByPlaceIdAsync`). На этот
  place_id Safer отвечает `{"found": false, "location_type": "APPROXIMATE"}`: Google ответил с координатами (центр индекса 07001), но
  `ConverterGeoResponse.Apply` берёт город только из компонента `locality`, а улицу — из `street_number`/`route`; у индекса 07001 нет ни того,
  ни другого (Avenel у Google не `locality`), `ConverterGeo.HasComponents` = false — ответ забракован как «админ. граница вместо адреса», без
  координат. Отказ закэширован в Safer навсегда (алиас place_id с `LocationType`), поэтому повторяется каждый раз. У Edison 08837 `locality`
  есть — проходит.
  Как подсказки выглядят в окне: в поле Address строка = `main_text` (совпавшая с вводом часть жирным) + `secondary_text` серым; для «Avenel,
  NJ 07001» — «07001 Avenel, NJ, USA», «NJ Tpke Avenel, NJ 07001, USA», «Avenel Street Avenel, NJ 07001, USA». Ломается первая (почтовый индекс),
  остальные две находятся. Что именно было введено, в логе
  нет; «Avenel, NJ 07001» без адреса — версия по грузу 56491, заведённому сразу после (погрузка Avenel, NJ 07001).
  Код App как в V1 (отличие — `LocationConverter.ToVm` вместо `_mapper.Map`). В V1 `PlaceDetails` шёл в Google Places напрямую; Google на
  place_id из своей подсказки обычно отвечает OK — вероятно, поэтому в V1 этого не было видно (лог App V1 в БД не пишется, не проверено).
  Тот же null без проверки — в `RadAutoCompleteBox_SearchAddressSelectionChanged` (строки 314–328, выбор подсказки из выпадающего списка):
  выбор «Avenel, NJ 07001, USA» из списка тоже даёт «App Error» (проверено локально 2026-12-15, строка 319). **Подтверждено в бою 2026-12-14 16:40 (agkexpress):**
  `Action CreateLoad` 16:38:48 → `Dialog EditLoadDialog error shown: Invalid Destination: ''` 16:39:18 → Error `NullReferenceException at
  EditBaseLoadControl.RadAutoCompleteBox_SearchAddressSelectionChanged at EditContainerLoadControl.RadAutoCompleteBox_SearchAddressSelectionChanged`
  и `UI error: App Error: Object reference…` → груз сохранён в 16:41:17 — 21845 (168 Regal Row, Dallas, TX 75247 → Plainview, NY), с
  координатами и Distance 1597: пользователь выбрал другую подсказку. Какую подсказку выбрал до ошибки, в логе нет; подсказки для итоговых
  точек 21845 (Plainview, NY; Dallas, TX 75247; 168 Regal Row) Safer `placeid` сейчас находит. Avenel (`ChIJQzTD_WO0w4kRyDQN8RuKzLo`) при
  повторной проверке 2026-12-14 — по-прежнему `found: false`: сбой Safer на этом place_id постоянный, не разовый.
- **Варианты:**
  1. **Рекомендация.** App: в `RadAutoCompleteBox_LostFocusAsync` и `RadAutoCompleteBox_SearchAddressSelectionChanged` при пустом ответе
     `PlaceDetails` точку не менять и писать Warning с place_id и строкой поиска. Поле остаётся без координат — как сейчас, когда подсказок
     нет; пользователь выбирает место из списка или на карте. Можно добавить: в LostFocus пробовать следующую подсказку. Нужна публикация
     App; отличие от V1 — записать в [[plan]].
  2. Safer (свой сервис на том же хосте): в `placeid` не браковать ответ Google без города и улицы (индекс) — отдавать координаты,
     и удалить отрицательный алиас этого place_id. Вне этого репозитория; NullReferenceException в App не закрывает (другой пустой ответ —
     та же ошибка). Учесть: при выборе такой подсказки в Address App подставит в Origin пустой город (`GetCityAndAddress` собирает город только
     из `locality`) — координаты будут, город сотрётся.
  3. Оставить: два случая за всё время (lukasz и agkexpress, 2026-12-14). Обход — ввести город без ZIP или адрес до города, выбрать
     другую подсказку.
- **Решение:** 2026-12-15 (пользователь) — вариант 1, проверка пустого ответа в App. Отличие от V1 — [[plan]] «Пустой ответ PlaceDetails в
  карточке груза». Вариант 2 (Safer) не выбран.
- **Как сделано (2026-12-15):** `EditBaseLoadControl.cs` App, три места — уход из поля точки погрузки и доставки
  (`RadAutoCompleteBox_LostFocusAsync`) и выбор подсказки адреса (`RadAutoCompleteBox_SearchAddressSelectionChanged`): если
  `GetCityAndAddress` вернул null — точка (город, адрес, координаты) не меняется, Distance не пересчитывается, Warning
  `Place details not found: place_id {placeId}, search '{строка поиска}'` (при выборе — `selected '{текст подсказки}'`); строки помечены
  `// B20`. Следующую подсказку не пробуем. На Carrier History (`DispatchCarrierHistoryBoard.LoadPlaceAsync`) проверка уже была.
  Сборка `AutoCall.WPF.csproj` (Debug, в отдельный каталог — запущенный App держит `bin`) — без ошибок. Проверка — таблица ниже, колонка
  «После варианта 1»; при выборе подсказки в поле Address, вероятно, останется её текст «Avenel, NJ 07001, USA» (`DisplayMemberPath` =
  `description`, не проверено), город и координаты — прежние.
- **Проверено в UI 2026-12-15** (пользователь, локально, Debug App с правкой, сессия `5a1595`, pilipenko.anton@gmail.com): «App Error» нет.
  В логе: 09:24:05 Warning `Place details not found: place_id ChIJQzTD_WO0w4kRyDQN8RuKzLo, selected 'Avenel, NJ 07001, USA'` (шаг 5); затем
  карта выбора места (`Select location link`) открылась на центре по умолчанию 40.208977, -101.428185 — точки у груза нет, как задумано; в
  09:25 — на 40.57253, -74.25073 (подсказка «NJ Tpke, Avenel, NJ 07001» — Safer её находит). `NullReferenceException` после перезапуска App нет.
  Шаги 1–2 (новая карточка, Address пустой, Origin `Avenel, NJ 07001`, уход из поля и повтор) — 09:30:21, 09:30:26, 09:30:30 три Warning
  `Place details not found: place_id ChIJQzTD_WO0w4kRyDQN8RuKzLo, search 'Avenel, NJ 07001'`, «App Error» нет; в 09:31:26 шаг 5 повторён в
  новой карточке — снова Warning `selected …`. **Оба пути проверены.** Осталось: публикация App. Попутно в 09:28–09:29 — минута ошибок
  локального SQL Express (`Execution Timeout`, `Connection Timeout`, `server was not found`; App — `Connection lost`, через 69 с
  `Connection restored`), так же в 08:54 при входе — среда разработки, к B20 не относится.
- **Как проверить руками** (2026-12-15). Локальный Web ходит в тот же Safer (ключ из `appsettings.Development.json` 2026-12-14 дал для
  этого place_id `found: false`) — воспроизводится локально: Debug App против `https://localhost:7092`, копия DDM, Anton Gmail, как в
  [[app-testing]]; можно и на проде под тестовым логином pilipenko.anton@gmail.com (Cancel ничего не сохраняет, в логе останутся Error).
  Поиск координат запускается при уходе из любого поля точки — Shipper, Address, Origin (у всех `Tag` = Origin; так же для доставки);
  ошибка — только при пустом Address (иначе ищется «адрес, город» и находится).

  | # | Действие | Сейчас | После варианта 1 |
  |---|---|---|---|
  | 1 | New Load, Address погрузки пустой, Origin `Avenel, NJ 07001` (из списка прошлых грузов не выбирать, Esc) → щелчок в другое поле | «App Error: Object reference not set…», рамка Origin красная, галочки нет | без App Error, рамка красная, Warning в логе |
  | 2 | снова войти в Origin (или Shipper) и выйти | ещё «App Error» | так же без ошибки |
  | 3 | Origin `Avenel, NJ` → выйти | галочка | галочка |
  | 4 | Address `433 Blair Road`, Origin `Avenel, NJ 07001` → выйти | галочка | галочка |
  | 5 | Address погрузки: набрать `Avenel, NJ 07001`, выбрать подсказку «Avenel, NJ 07001, USA» | «App Error» (`SearchAddressSelectionChanged`, строка 319) | без App Error, точка не меняется, Warning |
  | 6 | Cancel | — | — |

  Смотреть: окно App Error; `/Admin/Logs` (локально `autodispatch_log_local`) — Error `Unhandled Exception … NullReferenceException at
  EditBaseLoadControl.RadAutoCompleteBox_LostFocusAsync` и `UI error: App Error …`; файл лога App `%AppData%\AutoDispatch\logs`. Если на шаге 1
  ошибки нет — сначала проверить, что Safer по-прежнему отвечает `found: false` на `placeid` `ChIJQzTD_WO0w4kRyDQN8RuKzLo`.
  Подсказки в полях: в **Shipper** и **Origin** — только прошлые грузы своей компании (`SearchLoads`), не Google; в локальной копии грузов
  с Avenel нет — список не появляется, так и должно быть. Подсказки Google (Safer) — только в поле **Address**: через ~1 с после ввода
  (на «Avenel» Safer отдаёт 5, на «Avenel, NJ 07001» — 3, проверено 2026-12-15).
  **Воспроизведено локально 2026-12-15** (пользователь, сессия `9d6e07`, App Debug против `https://localhost:7092`): шаги 1–2 — 4 «App Error»
  в 08:56–08:59 UTC с тем же стеком (подсказок на «Avenel» в поле Origin не было — прошлых грузов с Avenel нет, см. выше). Шаг 5: в поле
  Address подсказки Google есть, выбор «Avenel, NJ 07001, USA» — «App Error» в 09:02:42, `NullReferenceException at
  EditBaseLoadControl.RadAutoCompleteBox_SearchAddressSelectionChanged in EditBaseLoadControl.cs:319` (`Model.Load.OriginCity = location.City`).
  Оба пути подтверждены.

## Наблюдения (не баги)

- **2026-12-14 00:00 – 2026-12-15 04:43 UTC (разбор 2026-12-14; понедельник; контейнер `666956f` вручную перезапущен в 08:28, сервер
  `4c5b2b0` с 10:06; App 1.0.0.5 — все 14 запусков, записей `outdated App` нет).** Error 22, Fatal нет, Warning 52. Работали
  lukasz@gta-network.com (6 сессий App), info@agkexpress.com (5), szymon@ddmlogistics.com (1), тестовый pilipenko.anton@gmail.com (4);
  482 сохранения грузов, 45 отправок confirmation (90 записей `ConfirmationSend`, делить на 2), 43 подписи. Ошибки: B19 (3 записи, тест),
  B20 — lukasz 7 раз (14 записей) и повтор у agkexpress через выбор подсказки из списка (2 записи, см. B20). B18 не повторился: 41 Create
  Confirmation и 32 Create BOL без ошибок. Остальное:
  - Обе прочие Error — разовые: `latlng` Brokersnapshot 500 в 17:12 (точка 33.52047, -86.87836) и следом `LoadNameOfLocation[3]`;
    `UI error: Pro# 'IE006409' already exists Load#: 56498` (lukasz, 21:51) — проверка формы V1.
  - **Страница `/Confirmation` после доставки (`4c5b2b0`) работает в бою:** подписанные доставленные грузы открылись карриерам со
    страницей «was signed» вместо Error — 12922 (11:17), 56442 (13:21), 21785 (13:24 и 17:20); 21785 и 12922 до правки давали Error.
    Неподписанный доставленный — Error, как решено (как V1), 2 груза:
    - 56444 (lukasz): confirmation отправлен 2026-12-10, не подписан, доставлен 2026-12-14 14:19; карриер открыл ссылку в 17:52 дважды —
      Error. Реакции диспетчера в логе нет.
    - 56418 (lukasz): доставлен 2026-12-10 19:19 без подписи; карриер открыл ссылку 22:59 дважды — Error. В 23:04 lukasz сделал Undo
      (`UndoApply: BookedLoad` — вернулся снимок 2026-12-10 19:19:02: Picked Up, карриер в `DatCompanyId`) и Resend Confirmation, в
      23:11 карриер подписал. Груз сейчас снова Picked Up на Broker Dispatch — доставку нужно отметить заново. То есть случай «карриер
      хочет подписать после доставки» в первый же день; обход — Undo доставки. Расширять ли правку на неподписанные — решает пользователь
      ([[plan]] «Страница confirmation после доставки»).
  - B9 не повторился: 9 `Confirmation reset`, `Confirmation kept` нет, у всех `appCopyIsOlder: false`. Законные: снятие карриера 21835,
    56496, 56498, 21850; смена ставки 21824 (agkexpress, LineHaul 2600 → 2750, подписан заново в 16:53); повторная отправка 56503, 56507
    (пара SaveLoad и ConfirmationSend), 56495.
    **56495 — подпись потеряна гонкой с повторной отправкой.** lukasz отправил confirmation на emma@northsf.net в 14:58:51; карриер
    подписал в 14:59:39 (сервер); `Action ResendConfirmation` в App — в 14:59:39.96 (`ClientTime`), то есть в ту же секунду; в 14:59:47
    ушла повторная отправка на dispatch@northsf.net и emma@northsf.net и сбросила подпись (`reset: signature`, через 12 с после подписи).
    До 04:43 следующего дня карриер повторно не подписал; диспетчер работал с грузом дальше (трекер, BOL). Сброс подписи при повторной
    отправке — логика V1 (новая отправка = новый документ на подпись), это не B9 (копия не старше). Похоже, диспетчер хотел только
    добавить адрес и подписи ещё не видел. Если повторится — решать, считать ли это багом.
  - B16: автоматических выключений трекера нет (снятий карриера с активным трекером не было).
  - B10, старт App: agkexpress 9,2–13,7 с, szymon 18,2 с, lukasz 13,1–24,9 с (PC, Gamemax, ноутбук Kritika Basant — 22–25 с). `LoadLoads`:
    lukasz 22,8–23,0 МБ, agkexpress 33,1 МБ.
  - Серверный `Slow request SaveLoads: 5.6 s` (lukasz, 56500, 15:12) — одновременно с 56501 с другого ПК, один раз.
  - Обрывы связи: agkexpress `4ca3f6` (ПК vladi, App оставлен на ночь) — 15 `Connection lost: Response: The operation was canceled`
    14:09–04:34; `An error occurred while sending the request` — 6 (agkexpress и lukasz); 502 у agkexpress в 10:06 — перезапуск при выкладке.
  - Прочее: софтфон не настроен (agkexpress `SipLogin is empty` ×3, szymon `MicroSIP is not running`); `history-cleanup` 1 мин 19 с — норма
    (B3); `SignIn failed: pilipenko.anton@gmail.com` — тестовый вход. `LoadWaiting`, `Dispatch company saved`, `UpdateLocation: request
    without load`, `Request distance` — записей нет.

- **2026-12-11 00:00 – 2026-12-14 05:05 UTC (разбор 2026-12-14; пятница и выходные, сервер `666956f` без перезапусков, App 1.0.0.5).**
  Error 2, Fatal нет, Warning 185 (около 100 из них — ночь на 2026-12-11 у lukasz OFFICE23 `71b56f`, уже разобрана в записи ниже).
  2026-12-11 работали lukasz@gta-network.com (9 сессий App), info@agkexpress.com (5), szymon@ddmlogistics.com (2): 342 сохранения грузов,
  28 отправок confirmation (56 записей `ConfirmationSend`, делить на 2), 26 подписей; 2026-12-12 — 7 сохранений (agkexpress), 2026-12-13 —
  действий нет. Новых багов нет. B18 не повторился: 28 Create Confirmation и 36 Create BOL без ошибок. Записей `outdated App` нет: старые
  копии App больше не запускались. Остальное:
  - Обе Error — `latlng` Brokersnapshot: таймаут 5 с на webhook `/Dispatch/UpdateLocation` (2026-12-11 14:34, точка 36.08018, -87.11061)
    и следом `LoadNameOfLocation[3]`. Разовый сбой внешнего сервиса, как 2026-12-07.
  - B9 не повторился: 8 `Confirmation reset`, `Confirmation kept` нет, у всех `appCopyIsOlder: false`. Все сбросы законные: снятие карриера
    56477, 56447 (подписан за 52 ч до этого), 56469 (lukasz), 13203, 13202 ×2 (szymon: PYH Express → Dignity Logistics, в 18:14 снят и в ту
    же минуту назначен снова, подписан в 18:16); повторная отправка 56481 (две записи: SaveLoad и ConfirmationSend).
  - B16 работает: трекер 56477 выключен в 16:35 (снятие карриера в 14:23, выключение — по первой позиции после него), 56469 — в 20:24 (снятие
    в 20:00).
  - `/Confirmation` → `DatCompanyId is NULL` 4 раза: 21765 (2026-12-11), 21822 ×2 и 12922 (2026-12-13). **Причина уточнена:** на доске
    Broker Dispatch действия Delivered, Move to Accounting и Move to Accounting as Delivered (`DispatchActions`) переносят карриера из
    `DatCompanyId` в `HistoryDatCompanyId` (`LoadViewModel.SaveHistory`), груз уходит на Broker ACCOUNTING (`Board = 3`). А
    `ConfirmationController` проверяет только `DatCompanyId` — в V1 так же (`Web/Controllers/ConfirmationController.cs:59`). Поэтому любая
    ссылка на confirmation, открытая после доставки, даёт страницу Error. Прямая ссылка на подписанный PDF `/Confirmation/Download/{Id}`
    карриера не проверяет и работает. **Воспроизведено локально 2026-12-14** (копия DDM, груз 13178, карриер Jasko Enterprises): Create
    Confirmation → подпись → Create BOL → At The Pick Up → Picked Up → Delivered. После этого `/Confirmation/?LoadId=…` показывает «Something
    went wrong...», в логе — `Load 13178:… DatCompanyId is NULL`; `/Confirmation/Download/…` — 200, PDF 437 708 байт.
    **Решено 2026-12-14 (пользователь), сделано в коде, опубликовано 2026-12-14 (сервер `4c5b2b0`):** у подписанного груза страница берёт карриера из
    `HistoryDatCompanyId`, если `DatCompanyId` пуст; неподписанный доставленный — Error, как V1 ([[plan]] «Страница confirmation после
    доставки»). Тест `29_ConfirmationDelivered` против старого сервера: подписанный 13178 — Error (воспроизведено), неподписанный — Error.
    После перезапуска сервера с правкой: `29_ConfirmationDelivered` и `10_PublicSite` — 5 из 5; пользователь проверил вручную — страница
    13178 открывается, PDF скачивается; в логе `Confirmation opened: load 13178 …, signed`, у неподписанного 13177 — `DatCompanyId is NULL`. Пример — 21822 (agkexpress): подписан 2026-12-10 Zuza Logistics, доставлен 2026-12-11, ссылку открыли
    2026-12-13. Этим же объясняются прежние повторы (12922, 21702, 21785). Это поведение V1; если ссылка должна работать и после
    доставки, нужно брать `HistoryDatCompanyId`, а это изменение логики — решает пользователь.
  - B10, старт App: agkexpress 7,6–14,0 с, szymon 14,9–20,1 с, lukasz 15,5–35,1 с. Один раз 57,3 с — lukasz, DESKTOP-DS71H3V (`4e9572`,
    13:08): `Api/ActualCompany` 16,5 с (обычно 0,4–3 с) и `LoadLoads` 11,5 с (22,7 МБ). Серверного `Slow request` нет, то есть время ушло на
    сеть этого ПК (у него же медленные `FileLoad` 2026-12-02). У DESKTOP-PA51SUV `LoadLoads` 9,3–13,8 с — тот же медленный ПК. Размер
    `LoadLoads`: lukasz 22,7–22,8 МБ, agkexpress 33,0 МБ, DDM 25,3 МБ.
  - Обрывы связи — только у отдельных ПК, сервер не перезапускался:
    - lukasz, ноутбук LAPTOP-CJUQ1T73 (`467b45`, `1bcb0d`): 2026-12-11 днём 15 обрывов по 36–126 с и один на 36 мин (18:08–18:44), ошибки
      `No such host is known` и `An established connection was aborted by the software in your host machine`. В 21:20–21:26 у него
      таймауты метрик и `Slow request SaveLoads: 16.1 s`, а DESKTOP-PA51SUV в эти же минуты сохранял грузы за обычное время. Потом
      ноутбук ~27,8 ч спал (`Connection restored after 100022 s`, 2026-12-13 02:37), перед этим `An attempt was made to access a socket in
      a way forbidden by its access permissions` — файрвол или VPN на ноутбуке.
    - agkexpress, ПК OKSANA (`77ec97`, App оставлен с пятницы 15:07): обрывы в 21:07, 23:07, 03:07, 05:07 (2026-12-12/13) — в одну и ту же
      минуту часа, связь возвращается через 35 с. ПК GENNADIY (`e5a9e8`, `0306cd`) — 3 обрыва, в том числе `The SSL connection could not be
      established` (2026-12-13 14:49). У других ПК в это время обрывов не было — сеть этих ПК или офиса.
  - Позиции CarrierView закончились 2026-12-12 в 21:59. У всех грузов с трекером окно доставки — 2026-12-12 08:00–15:00, грузов с окном
    позже нет; трекеры 56481, 56483 и 56488 (`active_late`) замолчали в 21:56–21:59, видимо, CarrierView прекращает слежение после окна.
    Тишина 2026-12-13 ожидаема.
  - Вход: al@mtrexpressinc.com — 6 `LogIn failed` и `ForgotPassword: unknown email` на сайте (2026-12-11 16:49–16:51). Это пользователь V1
    компании MTR EXPRESS INC — клиент AutoCall: в V1 у компании 0 грузов и 0 dispatch-компаний, поэтому не перенесена, как случаи
    2026-12-02.
  - Прочее: `SaveDatCompany` 10,5 с ×2 у szymon (серверный — письма карриеру через SMTP компании, как 2026-12-04); софтфон не настроен
    (agkexpress `SipLogin is empty` ×5, szymon `MicroSIP is not running` ×2); `history-cleanup` 1 мин 16–19 с — норма (B3). `UI error` нет,
    только `UI message: Please confirm that your company is listed as certificate holder…` (szymon, 2). `LoadWaiting`, `Dispatch company
    saved`, `UpdateLocation: request without load`, `Request distance` — записей нет.

- **2026-12-10 16:20 – 2026-12-11 07:34 UTC (разбор 2026-12-11; конец рабочего дня 2026-12-10, сервер `666956f` без перезапусков).**
  Error 1, Fatal нет, Warning 137. Работали info@agkexpress.com (6 сессий App), lukasz@gta-network.com (6), szymon@ddmlogistics.com (1);
  478 сохранений грузов, 28 писем confirmation, 30 подписей. B18 не повторился (`ToFewBraces` нет). Остальное:
  - Единственная Error — `UI error: Your file is already open!` (szymon, 19:02): `OpenBOL` груза 13199, у которого BOL с тем же именем
    (`bill_of_lading_pyh_express_inc.pdf`, что и у 13200) уже открыт в просмотрщике PDF. Проверка V1, как 2026-12-09.
  - B15 работает: старая копия lukasz `20261202-130545-0c783d` (App 1.0.0.0, ноутбук Kritika Basant) проснулась в 20:44 — `no User-Agent`,
    после входа `outdated App: AutoDispatch/1.0.0.0`, закрыта в 20:52; в 20:52 запущен 1.0.0.5 (467b45). Так же agkexpress `12088f` (1.0.0.4,
    с 2026-12-09) — 17:13. Старт 467b45 — 29,3 с: запросы ~15 с (`LoadLoads` 6,6 с, 22,7 МБ; `LoadDatCompanies` 3,3 с), остальное — сам
    ноутбук (B10, тот же медленный ПК).
  - B9 не повторился: 5 `Confirmation reset`, `Confirmation kept` нет, у всех `appCopyIsOlder: false`. Сбросы законные: снятие карриера
    56468 (19:37) и 56469 (21:12), повторная отправка 56468 (22:55, SaveLoad и ConfirmationSend), смена ставки 21807 (agkexpress, LineHaul
    1900 → 150) — второй раз у agkexpress ставка меняется на 150 после подписи (2026-12-09 — 21796); возможно, плата за отмену рейса.
  - B16 работает: 56469 — `Tracker disabled automatically … tracker 110199` через 25 с после снятия карриера.
  - lukasz OFFICE23 (`71b56f`, App оставлен на ночь): 02:41–07:19 — 59 `Metrics report failed` и `Connection lost` с `No such host is known
    (dispatch.myautocall.net)` — DNS на ПК или в сети офиса; другие App в это время работали, сервер не перезапускался.
  - `Failed to determine the https port for redirect.` (сервер, 21:42, `/Download`) — запрос пришёл по http без известного https-порта,
    `UseHttpsRedirection` его не перенаправил. ASP.NET пишет это один раз после старта; раньше — один раз 2026-12-01 (`/Test`). Правка не нужна.
  - Вход: `LogIn failed` и `ForgotPassword: unknown email` с `umu.ka.t.ef.o8.5@gmail.com` (05:30) — та же схема, что `j.o.n.a.thanb…@gmail.com`
    2026-12-09 (gmail с точками, следом сброс пароля): перебор, логина в `autodispatch` нет.
  - Медленные `EnableCarrierViewTracker` 5,6 и 6,0 с (lukasz, 18:12) — ответ CarrierView.

- **2026-12-10 04:38 – 16:20 UTC (разбор 2026-12-10; сервер `666956f` с 09:48, App 1.0.0.5 обязательная с ~09:50).** Error 23, Fatal нет,
  Warning 92. Работали info@agkexpress.com (13 сессий App), lukasz@gta-network.com (11), szymon@ddmlogistics.com (1); 152 сохранения
  грузов, 17 подписей. Ошибки: B18 (Create Confirmation `ToFewBraces`, 18 записей — 9 падений и 9 окон App Error). Остальное:
  - `NullReferenceException at DispatchBoard.GetSettings at MainWindow.OnWindowClosing` — lukasz, ПК Gamemax (сессия 5b2c06, App 1.0.0.5):
    App закрыт через ~15 с после старта, пока доски ещё грузились (`Startup: boards ready` нет). У недогруженной доски нет настроек
    сетки, `GetSettings` падает. Пользователь видит App Error, через 10 с App закрывается (`exited: Environment.Exit`); настройки колонок
    не сохраняются, но и изменить их за 15 с было нельзя. Код тот же, что в V1. Один раз за всё время.
  - `InvalidProgramException: Common Language Runtime detected an invalid program at DispatchBoardBase.LoadLoads_Completed` — agkexpress,
    ПК okriv (сессия e3d481, 16:01), `EngineManager.Request`. Это ошибка JIT в простом методе: грузы не загрузились, `Startup: boards ready`
    не было, через 7 мин пользователь закрыл App, и после перезапуска (ba30f1) доски загрузились за 9,5 с. Тот же App 1.0.0.5 на этом же ПК
    стартовал нормально и до (8aa02e, af6760), и после. Разовый сбой среды выполнения на ПК (net10.0-windows); если повторится — смотреть
    ПК (антивирус, повреждённая установка ClickOnce).
  - B15 работает: старые App 1.0.0.4 и без User-Agent остановлены (`Request rejected, outdated App` 8, `SignIn rejected, outdated App` 7 —
    agkexpress, lukasz, pilipenko.anton@gmail.com), окно «Your session has expired» 4 раза.
  - B9 не повторился: 5 `Confirmation reset`, `Confirmation kept` нет, у всех `appCopyIsOlder: false`. Сбросы законные: повторная отправка
    56452 и 56444 (по две записи — SaveLoad и ConfirmationSend), снятие карриера 21808 (agkexpress).
  - `ConfirmationSend: load … to …` пишется дважды на один запрос: `DispatchService.ConfirmationSend` до отправки (Details — запрос) и
    `DispatchRequestDescriber` после успеха. RequestId один, письмо одно (`Email 'Confirmation #21812' sent` — одна запись). Счёт отправок
    по этой строке — делить на 2.
  - B10: `Slow request LoadLoads` 10,7–12,1 с (22,5 МБ) и `LoadDatCompanies` 5,6–6,0 с (8,9 МБ) — только lukasz; у agkexpress старт 7,0–9,5 с.
  - `Connection lost: Response: The operation was canceled.` (70 за сутки, 3 сессии, в основном ночью) — оставленные на ночь App
    agkexpress 12088f и lukasz; `Slow request GetStatistics:
    19.6 s` у agkexpress 14:53 — обрыв сети ПК.
  - `UI error`: `Email is not valid` (lukasz), `pick-up date must less than delivery date` (agkexpress: pick-up 11/12, delivery 10/12) —
    проверки формы.

- **2026-12-09 04:46 – 2026-12-10 04:38 UTC (разбор 2026-12-10; сервер `fcfdfc3` с 09:19, перезапуски 05:26 и 14:49 — B13, B2).** Error 79,
  Fatal нет, Warning 187. Работали lukasz@gta-network.com (11 сессий App), info@agkexpress.com (7), szymon@ddmlogistics.com (3); 407 сохранений
  грузов, 83 `ConfirmationSend`, 40 подписей. Ошибки: B2 (Distance, 42 — исправлено в 14:49), дыра в B15 (старые App 1.0.0.2 и 1.0.0.0 работают
  через основной канал, 7 `Filter_TextChanged`), B11 (Census, 3 + 3), B13 до замены ключа (05:06, 10 — проверка пользователя). Остальное:
  - B9 не повторился: 11 `Confirmation reset`, `Confirmation kept` нет, у всех `appCopyIsOlder: false`. Сбросы законные: снятие карриера
    (13187, 56438, 56446 ×2, 56445), повторная отправка (56453, 56439 — по две записи: SaveLoad и ConfirmationSend), смена ставки 21796
    (agkexpress, LineHaul 1540 → 150, так и осталось), 21787 — файл confirmation удалён.
  - B16: одно автоматическое выключение (56420, 09:23); до выкладки — 39 прежних Warning по 56420.
  - Обрывы связи — у отдельных ПК, не сервер: вечером 20:53–21:06 четыре ПК lukasz одновременно (Slow request SaveLoad/FileSave 22–25 с,
    FilesLoad 73 с, `Connection lost`) — у agkexpress в это время чисто, т.е. сеть офиса; ночью `Connection lost: Response: The operation was
    canceled.` (45, таймаут long-polling 100 с) у двух оставленных на ночь App — agkexpress 12088f (19) и lukasz 626768 (25), время у ПК не
    совпадает, связь возвращается за 5–36 с.
  - B10: старт App — `LoadLoads` 6–9 с, у PC и PCCC 25–26 с (те же медленные ПК), `LoadLoads` 22,3–22,5 МБ.
  - `UI error: Pro# ' ' already exists Load#: 55933` (lukasz, 56450) — проверка V1 по `String.IsNullOrEmpty`: Pro# из одного пробела совпал
    с Pro# старого груза 55933 (тоже пробел). Пользователь дописал номер (`" HE003597"` — с ведущим пробелом) и сохранил. Как в V1.
  - `Unobserved task exception: Collection was modified` в `DispatchBoardViewModel.RefreshWrappersAsync` — единственный раз за всё время, у
    App 1.0.0.2 сразу после восстановления связи после 4,6 дня сна ПК. Не разбиралось.
  - Брокерснапшот `latlng` 502 на `/Dispatch/UpdateLocation` (3: 10:32, 02:16 ×2) — сбой внешнего сервиса, как 2026-12-07.
  - Вход: `dj@pakilogisticsllc.com` — 4 неудачных входа на сайт 14:46–14:49. Пользователь V1 (allowed) компании PAKI Logistics — клиент
    AutoCall; dispatch пользовались 2 дня в 2025-08 (96 событий `d_Event`), в перенос не попала (нет событий с 2026-05-18), в `autodispatch`
    логина нет. Как Speed Freight ([[data-migration]]): переносить ли — решает пользователь. Остальные: опечатка `szymon@ddmlogsitics.com`,
    `admin@myautocall.net` (06:12), перебор с `j.o.n.a.thanb…@gmail.com` + ForgotPassword.
  - `UI error`: `Please enter 'name'` (3), `Email is not valid`, `Your file is already open!` (szymon) — проверки формы и файл, открытый в
    другой программе. `Load 21785 … DatCompanyId is NULL` на `/Confirmation/` (2) — старая ссылка.

- **2026-12-08 00:00 – 2026-12-09 04:46 UTC (разбор 2026-12-09; первый день с новым логированием, сервер `38495a0` выложен в 11:10 и
  перезапущен в 11:26).** Error 27, Fatal нет, Warning 147. Работали lukasz@gta-network.com (6 сессий), info@agkexpress.com (5),
  szymon@ddmlogistics.com, pilipenko.anton@gmail.com; 328 сохранений грузов, 80 `ConfirmationSend`, 37 подписей. Ошибки сервера — B13 (карта,
  9) и B14 (OpenAI, 3); повтор B9 — груз 56434. Остальное:
  - B10 — старт App после сжатия: 8–16 с, у lukasz один раз 25,7 с (`LoadLoads` 10,1 с, `LoadDatCompanies` 5,4 с); раньше 63–266 с.
    Ответы запуска: `LoadLoads` 22–33 МБ после распаковки (agkexpress 33,1 МБ).
  - Трекер CarrierView у 56420 после снятия карриера (20:47:59) — 83 Warning `UpdateLocation: load 56420 … has no carrier, tracker … is still
    active` до конца лога (раз в ~5 мин): трекер не выключили, как у 56392. Запись работает как задумано ([[logging]] п. 4.4).
  - `UI error: driver_phone: Driver phone: Invalid phone number` (4, lukasz 14:02–14:37) и `UI alert: Please enter a Origin` — проверки
    формы, не ошибки.
  - `Load 12922 … DatCompanyId is NULL` на `/Confirmation/` (22:56) — та же старая ссылка, что 2026-12-02 и 12-03 (4 раза с запуска).
  - Старые сессии App не перезапускались и живут на версиях до 1.0.0.4 (обязательное обновление — только при запуске): lukasz `20261202-130421`,
    `20261202-130545`, agkexpress `20261205-141903`, `20261207-141637` — у их действий нет ленты `app.ui`. `Connection lost` (31) и `Metrics
    report failed` (5) — обрывы сети, ночью, у этих и ночных сессий (`20261207-230726` lukasz — 12, `20261208-202053` agkexpress — 11); 4 записи 502 и 2
    `Metrics report was not accepted` — перезапуски сервера при выкладке. `No such host is known` у lukasz 20:21 — DNS ПК.
  - `history-cleanup iteration took 1m 19s` — норма (B3). `LoadWaiting`, изменения Dispatch Companies, `UpdateLocation: request without load`,
    `Request distance` — записей не было.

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
