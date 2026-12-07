# logging

Доработка логирования AutoDispatch — открытая задача (решено 2026-12-02, дополнено 2026-12-07), делается в ближайшее время: действия
пользователей App, каждый сброс подписи confirmation (для [[bugs]] B9), пользователь и сессия в ошибках сервера ([[bugs]] B5).

**Статус:** не сделано. Меняется только логирование — поведение App и сервера то же. Эталон устройства логов — AutoCall V3 `AI/wiki/logging.md`.

## 1. Действия пользователей (решено 2026-12-02)

Полное описание — [[plan]] «Действия пользователей App в логе». Кратко:

- **Сервер:** Information на каждый успешный изменяющий запрос `Api/Dispatch/Request` — имя метода, номер и Id объекта (`SaveLoad: load 56329 ({Id}),
  updated`, `DeleteLoad`, `FileSave`, `UndoApply` …); `Location*Changed` — тоже. Чтение (`Load*`, `Get*`) не пишется.
- **App (scope `ui`):** все `MessageBoxEx`, открытие и закрытие окон `BaseDispatchDialog` (`Dialog {тип} opened` / `closed: OK|Cancel`), переключения
  главного окна.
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

## Решено в других задачах

- App теряет текст ошибки в `_l.e("Filter_TextChanged", result.ErrorMessage)` (`CensusOfCompaniesDialog`, `EditBaseLoadControl`,
  `DispatchCarrierHistoryBoard`): текст передан аргументом шаблона без места подстановки — в логе только имя обработчика. Так же в V1.
  Решено 2026-12-07 в составе [[bugs]] B11: при ошибке поиска компаний писать текст ошибки в лог App.
