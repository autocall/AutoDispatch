# logging

Доработка логирования AutoDispatch (решено 2026-12-02, дополнено 2026-12-07, сделано в коде 2026-12-08): действия
пользователей App, каждый сброс подписи confirmation (для [[bugs]] B9), пользователь и сессия в ошибках сервера ([[bugs]] B5) и семь
дополнительных записей (п. 4): номер объекта в окнах, время старта App, размер ответа, webhook CarrierView, причина отказа Google, перевод
в Waiting, изменения Dispatch Companies.

**Статус:** сделано в коде 2026-12-08, **опубликовано 2026-12-08: сервер `38495a0`, App 1.0.0.4 (обязательное обновление)**. Меняется только логирование — поведение App и сервера то же
(кроме webhook CarrierView без `load`: вместо исключения — Warning, ответ прежний). Эталон устройства логов — AutoCall V3 `AI/wiki/logging.md`.

**Как сделано (2026-12-08):**

| Пункт | Где в коде | Запись |
|---|---|---|
| 1, сервер | `ApiDispatchController.InvokeAsync` + `DispatchRequestDescriber` (switch по типу данных запроса, у груза номер — из ответа) | Information `SaveLoad: load 56329 ({Id}), created\|updated[, invoice]`, `SaveLoads: loads N: …`, `FileSave: {имя} of {Id}, N bytes`, `LocationTrailerChanged: trailer {Id}, lat, lng` …; методы без описания — только имя |
| 1, App | `MessageBoxEx` (как V3), `BaseDispatchDialog.OnSourceInitialized/OnClosed`, `CensusOfCompaniesDialog`, `MainWindow` — scope `ui` | `UI info\|alert\|warning\|error: …`, `UI question: … — Yes\|No`; `Dialog X opened` / `closed: OK\|Cancel\|closed`; ошибка сохранения в самом окне — Warning `Dialog X error shown: …`; `Board X opened` (вкладки RadDocking), `Map opened from main window`, `Settings opened/saved`, `Scan scheme/bill opened`, `Broker/Carrier company selected`, `Reset columns` |
| 2 | `ConfirmationResetLog.Write` — из `SaveWithHistoryAsync` (после `_saveWithHistory_SpecialUpdate`) и двух мест Undo; имя метода — `ServicesHost.DispatchRequestName` (ставит `ApiDispatchController`), нет — `server` | Warning `Confirmation reset: load N ({Id}), {метод}`, Details: `reset`, `signedAt`, `sinceSigned`, `sentAt`, `dbLastModified`, `appLastModified`, `appCopyOlderSeconds`, `appCopyIsOlder` (допуск 1 с), `changed` |
| 3 | `ExceptionHandler` — UserName, Session, RequestPath, ClientRequestId через `LogContext` | у `ExceptionHandler: error …` заполнены колонки |
| 4.1 | `LogObject` в `EditLoadDialog`, `EditCarrierDialog`, `EditBrokerDialog` | `Dialog EditLoadDialog opened: load 56329 ({Id})` / `load new` |
| 4.2 | `StartupLog` (App, `AutoDispatch.Logic/Managers`): `Begin` в `MainWindow_Loaded`, запросы из `EngineManager` и `Api/ActualCompany`, `Complete` в `CheckLoadCompleted` | Information (scope `dispatch`) `Startup: boards ready in N s`, Details — `[{name, seconds, size}]`. Запись `Accounting loads ready` — когда доски ACCOUNTING станут грузиться в фоне |
| 4.3 | `EngineDataService.PostEventAsync` → `EventResponseWrapper.Size` | размер после распаковки в `Slow request` и в записи старта |
| 4.4 | `CarrierViewController` (`[EnableBodyBuffering]` — resource filter до привязки модели), `CarrierViewUpdateLocationAsync` | Warning `UpdateLocation: request without load` с сырым телом в Details; Warning `UpdateLocation: load N ({Id}) has no carrier, tracker {id} is still active` — **с 2026-12-09 (в коде, [[bugs]] B16) заменён:** сервер выключает трекер сам, Warning `Tracker disabled automatically: load N ({Id}), tracker T, no carrier; last load change {UTC} by {пользователь}` (Details: телефон водителя, позиция, последнее изменение), отказ — `Tracker auto-disable failed: …` |
| 4.5 | `GeocodeService.GeDistanceAsync` | `Request distance: REQUEST_DENIED — {error_message}` |
| 4.6 | `LoadSetWaitingStatusAsync` | Information `LoadWaiting: N loads → Waiting: 56301: AtPickUp → Waiting1, …` |
| 4.7 | `AdminDispatchCompaniesController.Save` — `Changes` по JSON до и после формы | Details `{поле: "старое -> новое"}`; пароли, токены, `BnsfCookies` — `changed`; логотипы и RTF — `changed, N -> M chars`; Customizes — число элементов |

**Проверено 2026-12-08:** сервер — `dotnet build` без ошибок; тест `23_ActionLog` (описатель запросов, UserName/Session в ExceptionHandler, запись
сброса подписи) и весь набор — 104 из 104 против локального сервера на копии БД; в `autodispatch_log_local` после прогона — `SaveLoads: loads 2: Z…`,
`SaveYard`, `LocationTrailerChanged`, у `ExceptionHandler: error …` заполнен UserName. App — MSBuild без ошибок; в UI не проверялось — после
публикации посмотреть ленту одной сессии на `/Admin/Logs` (фильтр Session).

**Проверено вживую 2026-12-08** (сервер в Debug на копии БД, запросы — временной консольной программой):
- **П. 2:** груз 9083 подписан через SQL (как подпись на сайте), затем `SaveLoad` его старой копией из снимка истории — подпись стёрта (B9
  воспроизведён), Warning `Confirmation reset: load 9083 (…), SaveLoad`, в деталях `reset: signature, sent date`, `appCopyIsOlder: true`,
  `changed` — три поля. Снова подпись и `UndoApply` — `Confirmation reset: …, UndoApply`, `appCopyIsOlder: false`. Груз вернулся в исходное состояние.
- **П. 3:** `ExtractLoadFromPdf` с испорченным PDF → `ExceptionHandler: error …` с UserName, Session (из `X-Request-Id`) и RequestPath.
- **П. 4.4:** `/Dispatch/UpdateLocation` с телами `{}`, без `load` и не-JSON → три Warning `UpdateLocation: request without load` с телом в Details,
  ответ `{"success":false,"error":"Request without load"}`.
- **П. 4.2:** запуск App на копии DDM — `Startup: boards ready in 15.7 s`; в деталях время и размер каждого запроса (`LoadLoads` 1.9 с, 25 МБ).
- **App (ручной прогон, сессия `20261208-092703-b3a2fd`):** старт, переключения досок, `Dialog EditLoadDialog opened: load 9087 (…)`,
  `DetailsCarrierDialog`, `UI error: pick-up date must less than delivery date …`, Settings, карта, выход — одной сессией и вперемешку с
  серверными `SaveLoads`/`DeleteLoads`. Записи App приходят пачками раз в ~30 с: `TimeStamp` — время пачки, порядок действий — по `ClientTime`
  (в `LogEvent.Properties`). Найдено и исправлено: окно груза немодальное, `DialogResult` нет — всегда писалось `closed`; теперь `OK`/`Cancel`
  по `Ok` окна (`LogResult`), и в `closed` — номер груза (у нового он есть только после сохранения). **Не писались:** вопросы Delete Load,
  Delete Confirmation, Delete BOL и ещё ~90 мест — прямой `MessageBox.Show`, а не `MessageBoxEx`; сами команды меню доски (отменённая
  команда не оставляла следа) — **сделано 2026-12-08**, см. п. 1 «Дополнено».
- **App, второй прогон (после пересборки):** окна карриера и брокера (`EditCarrierDialog opened: carrier CUBA TRANS INC MC# 960317 (…)`,
  `closed: OK` после `SaveDatCompany`), Census, `Settings saved`. Команды меню и вопросы: `Action DeleteConfirmation: load 13167 (…)` →
  `UI question: Delete confirmation: Are you sure you want to delete confirmation? — No`; так же `DeleteBOL` (13164) и `DeleteLoad` (13177).
  Ответ в записи был в кавычках (`"No"`) — исправлено (`{Answer:l}`). В выводе `sqlcmd` в консоль «—» и «→» выглядят как «-» и пропуск, в БД
  символы на месте (nvarchar).
- **П. 4.6:** груз 22 (доска Carrier) переведён через SQL в AtPickUp три часа назад → задача в 10:53:20 — `LoadWaiting: 1 loads → Waiting:
  22: AtPickUp → Waiting1`; груз возвращён в исходное состояние (снимок истории Waiting у него остался).
- Не проверялось: п. 4.5 (Google локально не отказывает), 4.7 (форма — вручную), сообщения App только с кнопкой OK (`UI message`).
- **Артефакт теста:** `22_HistoryCleanup` вставляет событие типа BookedLoad со снимком `0x00` в компанию DDM; открытый под DDM App получает его,
  сервер падает в `EventNotificationAsync` (NRE в `LoadCompanyNames.cs:23`), App пишет `_engine_EventReceived: Object reference…`. В бою не бывает
  (такой ошибки в `autodispatch_log` нет); при прогоне тестов App под DDM не держать открытым.

## 1. Действия пользователей (решено 2026-12-02)

Полное описание — [[plan]] «Действия пользователей App в логе». Кратко:

- **Сервер:** Information на каждый успешный изменяющий запрос `Api/Dispatch/Request` — имя метода, номер и Id объекта (`SaveLoad: load 56329 ({Id}),
  updated`, `DeleteLoad`, `FileSave`, `UndoApply` …); `Location*Changed` — тоже. Чтение (`Load*`, `Get*`) не пишется.
- **App (scope `ui`):** все `MessageBoxEx`, открытие и закрытие окон `BaseDispatchDialog` (`Dialog {тип} opened` / `closed: OK|Cancel`), переключения
  главного окна. Окна груза, карриера и брокера — с номером объекта (п. 4.1).
- Итог — лента одной сессии на `/Admin/Logs` (фильтр Session). Для B9 она показывает, из какого окна ушло сохранение, стёршее подпись.
- **Лента неполная (найдено 2026-12-16, [[bugs]] B21):** защита App от спама (`ServerLogSink`, не больше 5 записей одного шаблона в минуту)
  схлопывает разные команды и вопросы в строку `… — repeated N more times` с текстом первой записи — с 2026-12-08 скрыто ~10 % `Action` и
  ~20 % `UI question`. **Исправлено 2026-12-16 (вариант 1), опубликовано 2026-12-17 в App 1.0.0.7:** повтором считается запись с тем же готовым текстом,
  а не шаблоном — отступление от V3 ([[plan]]).
- **Дополнено 2026-12-08 (опубликовано 2026-12-08, App 1.0.0.4):**
  - `MessageBoxEx.Show` — замена `MessageBox.Show` с теми же параметрами; все 92 прямых вызова в `AutoCall.WPF` заменены (закомментированные
    и WinForms-софтфон `AutoPhoneV2` — нет). Только OK — `UI message|warning|error: {Caption}: {Text}` до показа; с выбором —
    `UI question: {Caption}: {Text} — {Answer}` после ответа.
  - Команды меню и панели доски (`Command.Execute`, 82 команды `DispatchCommands`, имя — `nameof` без reflection): `Action {Команда}: load {номер}
    ({Id})` или `loads N: …` (до 20) — до вопросов и запросов команды, поэтому видна и отменённая (`Action DeleteConfirmation: load 13131 (…)`,
    следом `UI question: Delete confirmation: Are you sure… — No`). Двойной щелчок по ячейке доски идёт мимо `Command` — его видно по
    открытому окну.

## 2. Сбросы подписи confirmation — для B9 (решено 2026-12-07)

**С исправлением B9 (2026-12-09, в коде):** когда старая копия App стёрла бы подпись, отправку или файл confirmation, сервер их возвращает и
пишет Warning `Confirmation kept: load N ({Id}), {метод}` (Details: `kept`, `signedAt`, `sentAt`, `dbLastModified`, `appLastModified`,
`appCopyOlderSeconds`); `Confirmation reset` остаётся для законных сбросов — [[bugs]] B9 «Как сделано».

**Цель:** записывать каждый сброс подписи, через 1–2 недели разобрать записи — старая копия груза в App (B9) или законное действие, из какого
окна — и по результату выбрать исправление B9.

**Где:** сервер, сохранение груза — `SaveWithHistoryAsync` / `SaveWithHistoriesAsync` (`DispatchService.Save.cs`), только для `Load`: там груз
из БД уже прочитан, лишнего запроса нет. Сохранения из App приходят через `SaveLoad` и `SaveLoads`; `UndoApply` (`DispatchService.Undo.cs`) идёт
другим путём — записать и там. Имя метода — в тексте записи.

**Условие:** в БД `ConfirmedDate` не NULL, в сохраняемом грузе — NULL. Тем же форматом — сброс `EmailConfirmationSentDate` (в 3 из 6 случаев B9
стёрта и дата отправки).

**Запись:** Warning `Confirmation reset: load {номер} ({EntityId}), {метод}`, в Details (JSON):

- когда подписан — `ConfirmedDate` из БД и сколько прошло до сброса;
- возраст копии App — `LastModifiedDate` пришедшего груза против `LastModifiedDate` в БД. Пришедшая старше — App сохранял копию, взятую до
  последнего изменения на сервере (подпись `ConfirmedSend` ставит `LastModifiedDate`). App возит это поле туда и обратно с переводом в местное
  время (`BaseConverter.ConvertToLocal`/`ConvertToUtc`) — сравнивать с допуском ~1 с; до выкладки проверить, что свежая копия даёт равенство;
- какие поля изменились: `LineHaul`, `ConfirmationFile`, `DatCompanyId`, `Status`, `EmailConfirmationSent`, `EmailConfirmationSentDate`, `ConfirmedFile`;
- UserName и Session — колонки записи (контекст запроса), `ClientRequestId` — в LogEvent.

**Как разбирать** (SQL `Message LIKE 'Confirmation reset%'` или `/Admin/Logs`):

| Признак в записи | Что это |
|---|---|
| изменился `LineHaul` | смена ставки — `EditLineHaulDialog` |
| `DatCompanyId` → NULL, `Status` → None | снятие карриера — `DispatchActions.UnassignAction` (случай 56392) |
| `ConfirmationFile` → NULL | Delete Confirmation — `DispatchActions.DeleteConfirmationAction` |
| метод `UndoApply` | Undo |
| копия App старше БД, остальное не менялось | B9 — старая копия; либо удаление файла подписи в карточке (`EditContainerLoadControl`) — различит лента окон из п. 1 |

## 3. Пользователь и сессия в ошибках сервера — B5 (решено 2026-12-07)

У записей `ExceptionHandler: error {номер}` (ответ 500 «Server error …») пустые UserName и Session: `app.UseExceptionHandler` (`Program.cs:164`)
стоит раньше `RequestContextMiddleware` (`Program.cs:178`), и к записи ошибки свойства запроса уже сняты. Добавить при записи ошибки UserName
(claim Email) и Session (`RequestContextMiddleware.SessionOf` от `X-Request-Id`) через `LogContext`/`ForContext`. Подробно — [[bugs]] B5.

## 4. Дополнительные записи (решено 2026-12-07)

Чего не хватало при разборе багов. Пользователь добавил все семь пунктов в задачу.

1. **Номер объекта в `Dialog … opened`** — App, `EditLoadDialog`, `EditCarrierDialog`, `EditBrokerDialog`: `Dialog EditLoadDialog opened: load 56329
   ({EntityId})`, у нового объекта — `new`. Остальные окна — без номера, как решено в п. 1. Причина: [[bugs]] B7 — груз не сохранялся, и по логу
   не определить, какой груз открыл пользователь (серверной строки `SaveLoad` нет).
2. **Время старта App одной записью** — App, Information `Startup: boards ready in {N} s` при первом завершении загрузки досок (`CheckLoadCompleted`
   в `DispatchBoardBase`); в Details — время и размер каждого запроса старта (`Api/ActualCompany`, `LoadDatCompanies`, `LoadLoads` и др.). Сейчас
   время видно только у запросов дольше 5 с (`Slow request`) — для [[bugs]] B10 приходилось сопоставлять с nginx `access.log`. Когда доски ACCOUNTING
   станут грузиться в фоне ([[plan]] «Доски ACCOUNTING грузятся в фоне») — вторая запись `Accounting loads ready in {N} s`.
3. **Размер ответа в `Slow request`** — App. Сейчас всегда «0 bytes»: `EventResponseWrapper.Size` объявлен, но нигде не заполняется
   (`EngineManager.cs:184`). Заполнять длиной ответа, прочитанного в `EngineDataService.cs:86`, — размер после распаковки (JSON — латиница,
   символы ≈ байты); размер по сети — в nginx `access.log`. То же значение получает статус доски V1 (`EngineRequestEnd`).
4. **Webhook CarrierView** — сервер, `DispatchService.CarrierViewUpdateLocationAsync` (`DispatchService.Trackers.cs`):
   - запрос без `load` ([[bugs]] B4) — Warning `UpdateLocation: request without load` с сырым телом запроса в Details вместо
     `NullReferenceException` (в десериализованной модели неизвестные поля теряются, а по ним видно тип события — тело читать с буферизацией);
     ответ CarrierView — как сейчас при ошибке (`Success = false`);
   - позиция по грузу без карриера (`DatCompanyId` пуст) — Warning `UpdateLocation: load {номер} has no carrier, tracker {id} is still active`:
     трекер не выключили (`DisableCarrierViewTracker`), как у 56392 — 28 ч позиций после снятия карриера ([[bugs]] B9 «Повторы»). Пишется на каждую
     такую позицию (CarrierView шлёт их раз в несколько минут) — это сигнал выключить трекер.
5. **Причина отказа Google в Distance** — сервер, `GeocodeService.GeDistanceAsync` (`GeocodeService.cs:357`, `:361`): к `Request distance: {status}`
   дописывать `error_message` ответа — [[bugs]] B2, вариант 2.
6. **Перевод грузов в Waiting фоновой задачей** — сервер, `LoadSetWaitingStatusAsync` (`DispatchService.Trackers.cs:249`): если статус сменился хоть
   у одного груза — одна Information за итерацию `LoadWaiting: {N} loads → Waiting` со списком `номер: At Pick Up → Waiting1 | At Delivery → Waiting2`.
   Сейчас в логе только `iteration done` — не видно, что статус сменила задача, а не пользователь.
7. **Изменения Dispatch Companies** — сервер, `AdminDispatchCompaniesController` (Save): к `Dispatch company saved` в Details — изменённые поля
   `Поле: старое -> новое`. Пароли и токены (`SMTP_Password`, `SMTP_SchemePassword`, `BnsfPassword`, `CarrierViewToken`) — только «changed», без
   значений; шаблоны RTF и логотипы — «changed» с размером; Customizes — добавлены / удалены / изменены. Нужно, чтобы при сбое писем компании было
   видно, кто и когда менял SMTP или шаблон.

## 5. Ответы CarrierView (решено 2026-12-18)

**Статус:** сделано в коде и проверено локально 2026-12-18, **опубликовано 2026-12-18 07:36 UTC — сервер `79c395a`**. Меняется только логирование.

Зачем: отказ CarrierView на Enable Tracker приходит с HTTP 200 и `success: false`; сервер превращал его в `InfoException` (не логируется) —
в логе был только `UI error: locations.0.address: …` от App, без `error_code` и ответа ([[bugs]] B24: 17-12 — 22 отказа, HTTP-ошибок
`CarrierView [код]` — 0). Ответы на изменение и выключение трекера не писались вовсе, тело webhook — тоже (3 862 за 17-12, из них 259 с изменением).

| Что | Где в коде | Запись |
|---|---|---|
| Ответ на создание, изменение, выключение трекера | `CarrierViewWebService.SendCoreAsync` (параметр `what`; `DescribeResponse`); общий `BaseResponse` у `Response`/`Response2` | успех — Information `CarrierView CreateLoad: load 56578 — OK`, отказ — **Error** (решение пользователя: вместе с `UI error` App — две Error на отказ) `CarrierView CreateLoad: load 56578 — rejected (error_code): поле: текст; …`; Details — ответ целиком. Также `EditLoad: tracker N`, `DisableLoad: tracker N`. Чтение (`GetLoad`, `last-position`) — как было, их пишет `SyncCarrierViewTracker` |
| Запрос на выключение трекера | `CarrierViewWebService.DeleteLoadAsync` | Information `CarrierView DisableLoad: tracker N` (как у создания и изменения) |
| Тело webhook при изменении | `DispatchService.CarrierViewUpdateLocationAsync` | Details у строки `UpdateLocation: {телефон} {груз} {тип} ({статусы})` — модель webhook (решение пользователя: только при изменении, ~260 в день; каждое — ~3,9 тыс. по 1–2 КБ) |
| Ошибка обработки webhook | `CarrierViewController.UpdateLocation` | Error `UpdateLocation: {тип}: {текст}`, Details — исключение (`ExceptionFormatter`) и сырое тело; исключение записи не передаётся — `DetailsEnricher` перекрыл бы им Details |
| **Тег CarrierView на `/Admin/Logs`** (решено 2026-12-18, пользователь: «отдельный тег для ответов CarrierView») | `CarrierViewWebService.LogScope = "carrierview"` — `_l.Scope` вокруг всего `SendAsync` (строка запроса перенесена туда же, текст прежний); `SyncCarrierViewTracker` — строка с ответами и две Error; подпись — `LogsIndexViewModel.ScopeLabels` | Scope `carrierview`, тег «CarrierView» в строке Source (теги — Scope за 7 дней, появится после первой записи): запросы создания, изменения, выключения трекера, ответы на них, HTTP-ошибки и ошибки разбора, `Debug: not sent`, Sync. **Webhook (позиции, `UpdateLocation`, `Tracker disabled automatically`) — без тега:** ~3,9 тыс. в день завалили бы ответы |

HTTP-ошибки (не 2xx) — как было: Error `CarrierView [код] {метод} {url}: {ответ}`. Проверено 2026-12-18: тест `32_CarrierViewLog` (строка
отказа, несколько полей, без `errors`, успех), `26_TrackerWithoutCarrier` — строка `CarrierView DisableLoad` и `Debug: not sent` со Scope
`carrierview`, ошибка webhook без `position` (Details с `NullReferenceException` и телом, груз не меняется), Test03 — тег «CarrierView» на
`/Admin/Logs` и по нему строка выключения трекера, строк webhook нет; весь набор — 129 из 129 (до Test03), затем тесты CarrierView 7 из 7.
В Debug запись в CarrierView не уходит (`IsBlockedInDebug`), поэтому строки ответа на отказ и успех локально не видны — проверятся в бою на
первом Enable Tracker (решение пользователя 2026-12-18: локально заглушку не делать, проверить на продакшене).

## 6. Фоновые задачи (решено 2026-12-18)

**Статус:** сделано в коде 2026-12-18, **опубликовано 2026-12-18 07:36 UTC — сервер `79c395a`**: при старте `started` только у
`history-cleanup` и `retention`, первый 5-минутный прогон в 07:41 строк не оставил, метрики пишутся. Зачем: в `/Admin/Logs` с 30.11 ~5 000 строк `load-send-sms iteration done` и
~5 000 `load-waiting iteration done` (по 288 в сутки) и строки `started` на каждый старт, а полезного за это время — 0 SMS складу и 0 переводов в
Waiting. `BaseBackgroundService.LogIterations = false` теперь убирает и строку `started`: остаются сбой (Error), итерация дольше
`BackgroundSlowIteration` (Warning) и то, что пишет сама задача. Все задачи, выключенные BNSF и SMS складу и как их включить — [[background-jobs]].

| Задача | Было | Стало |
|---|---|---|
| `load-send-sms` | `started` + итерация раз в 5 мин | выключена `AppSettings.LoadSendSmsEnabled = false` (решение пользователя): не регистрируется, грузы не помечаются `SendSms`. Включённая — без строк итераций, только `SMS sent to …` / ошибки Bandwidth (`SmsWebService`) |
| `load-waiting` | `started` + итерация раз в 5 мин | без строк итераций, только `LoadWaiting: N loads → Waiting` (п. 4.6) |
| `metrics` (сервер) | `started` (итерации уже не писались) | только сбой и долгая итерация |
| `bnsf-refresh` | `started` + итерация раз в 30 мин при выключенном флаге | выключенный не регистрируется |
| `activity` | `started` + итерация раз в 5 мин (~2 100 строк за 7 дней) | только сбой и долгая итерация |
| `history-cleanup` | `started` + итерация раз в сутки | без изменений — раз в сутки, видно время следующего запуска |

`Metrics report failed` / `was not accepted by the server` — это App (`MetricsReporter`, scope `app`), не сервер: одна Warning на обрыв связи,
до восстановления. Оставлены: 160 + 14 за 02–18.12, в Details причина — у lukasz 113 раз `No such host is known` (DNS), у других обрывы
соединения и таймауты 15 с; по ним видно, когда App терял сервер.

Теги scope в `/Admin/Logs` (`LogService.GetScopesAsync`) — scope записей за последние 7 дней, поэтому `bnsf-refresh` и `load-send-sms`
пропадут из списка сами через 7 дней после публикации; `load-waiting`, `metrics` и `activity` — тоже, пока задача ничего не пишет, и вернутся с первой записью.

## Решено в других задачах

- App теряет текст ошибки в `_l.e("Filter_TextChanged", result.ErrorMessage)` (`CensusOfCompaniesDialog`, `EditBaseLoadControl`,
  `DispatchCarrierHistoryBoard`): текст передан аргументом шаблона без места подстановки — в логе только имя обработчика. Так же в V1.
  Решено 2026-12-07 в составе [[bugs]] B11: при ошибке поиска компаний писать текст ошибки в лог App. Сделано в коде 2026-12-10
  (`Census search failed: <текст ошибки>`, `Broker search failed: <текст ошибки>`, `Broker search by MC# failed: <текст ошибки>`); остался автоподбор клиента
  (`EditBaseLoadControl.customerRadAutoCompleteBox_SearchTextChanged`, не Census) — там текст по-прежнему теряется. Помнить: `_l.e/w/i`
  форматирует через `String.Format` (`{0}`), а не шаблон Serilog — `{Error}` остаётся в тексте как есть, аргумент теряется.
