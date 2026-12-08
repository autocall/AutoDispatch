# logging

Доработка логирования AutoDispatch — открытая задача (решено 2026-12-02, дополнено 2026-12-07), делается в ближайшее время: действия
пользователей App, каждый сброс подписи confirmation (для [[bugs]] B9), пользователь и сессия в ошибках сервера ([[bugs]] B5) и семь
дополнительных записей (п. 4): номер объекта в окнах, время старта App, размер ответа, webhook CarrierView, причина отказа Google, перевод
в Waiting, изменения Dispatch Companies.

**Статус:** не сделано. Меняется только логирование — поведение App и сервера то же. Эталон устройства логов — AutoCall V3 `AI/wiki/logging.md`.

## 1. Действия пользователей (решено 2026-12-02)

Полное описание — [[plan]] «Действия пользователей App в логе». Кратко:

- **Сервер:** Information на каждый успешный изменяющий запрос `Api/Dispatch/Request` — имя метода, номер и Id объекта (`SaveLoad: load 56329 ({Id}),
  updated`, `DeleteLoad`, `FileSave`, `UndoApply` …); `Location*Changed` — тоже. Чтение (`Load*`, `Get*`) не пишется.
- **App (scope `ui`):** все `MessageBoxEx`, открытие и закрытие окон `BaseDispatchDialog` (`Dialog {тип} opened` / `closed: OK|Cancel`), переключения
  главного окна. Окна груза, карриера и брокера — с номером объекта (п. 4.1).
- Итог — лента одной сессии на `/Admin/Logs` (фильтр Session). Для B9 она показывает, из какого окна ушло сохранение, стёршее подпись.

## 2. Сбросы подписи confirmation — для B9 (решено 2026-12-07)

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

## Решено в других задачах

- App теряет текст ошибки в `_l.e("Filter_TextChanged", result.ErrorMessage)` (`CensusOfCompaniesDialog`, `EditBaseLoadControl`,
  `DispatchCarrierHistoryBoard`): текст передан аргументом шаблона без места подстановки — в логе только имя обработчика. Так же в V1.
  Решено 2026-12-07 в составе [[bugs]] B11: при ошибке поиска компаний писать текст ошибки в лог App.
