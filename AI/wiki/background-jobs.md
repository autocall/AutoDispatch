# background-jobs

Фоновые задачи сервера AutoDispatch Web: задачи dispatch из Quartz V1 и служебные. Здесь: что каждая делает, что пишет в лог, а также почему
выключены опрос BNSF (`bnsf-refresh`) и SMS складу (`load-send-sms`) и как их включить обратно.

Состояние ниже — с сервера `79c395a` (опубликован 2026-12-18 07:36 UTC).
Код — `Sources/Web/AutoDispatch.Web.Server/BackgroundServices`, регистрация — `Program.cs`, флаги и интервалы — `AppSettings.General.cs`.
Перенос джобов V1 — [[web-logic]] «Джобы», решение — [[plan]] «Quartz-джобы dispatch», логирование — [[logging]] п. 6.

## Список

| Scope в логе | Класс | V1 | Когда | Состояние | Что пишет в лог |
|---|---|---|---|---|---|
| `history-cleanup` | `HistoryCleanupBackgroundService` | QuartzJob 01:00 | раз в сутки в 07:00 UTC | работает; снимки истории не удаляются (`HistoryCleanupSnapshots = false`, [[bugs]] B3) | `started`, итерация, `HistoryCleanupService.DoAsync Successed`; идёт ~1 мин 20 с — каждый день Warning `iteration took` |
| `load-waiting` | `LoadWaitingBackgroundService` | LoadWaitingJob | раз в 5 мин | работает | только `LoadWaiting: N loads → Waiting`, сбой, долгая итерация |
| `load-send-sms` | `LoadSendSmsBackgroundService` | LoadSendSmsJob | раз в 5 мин | **выключена** `LoadSendSmsEnabled = false` (2026-12-18) | — (включённая: только SMS и ошибки) |
| `bnsf-refresh` | `BnsfRefreshBackgroundService` | BnsfRailwayJob | раз в 30 мин | **выключена** `BnsfRefreshEnabled = false` (2026-11-13) | — (включённая: `started` и каждая итерация) |
| `metrics` | `MetricBackgroundService` | — (как Safer) | раз в 20 с | работает | только сбой и долгая итерация |
| `activity` | `ActivityFlushService` | — (скелет V3, [[web]]) | раз в 5 мин | работает: пишет в `UserActivity`, кто делал запросы | только сбой и долгая итерация (до 2026-12-18 — `started` и каждая итерация, ~290 строк в сутки) |
| `retention` | `RetentionService` | — (скелет V3) | 00/06/12/18 UTC | работает: удаляет старые строки БД логов и `Metric` | `started`, итерация, `Retention: … rows` |

Общее (`BaseBackgroundService`):
- каждая итерация — свой scope DI и `ServicesHost`; исключение — Error `{scope} iteration failed after …`, цикл продолжается;
  итерация дольше `BackgroundSlowIteration` (1 мин) — Warning;
- `LogIterations = false` (`load-waiting`, `load-send-sms`, `metrics`, `activity`) — нет ни `started`, ни `iteration done`: в лог только то, что пишет
  сама задача, сбой и долгая итерация;
- выключенная флагом задача не регистрируется в `Program.cs` (`if (AppSettings.…Enabled) services.AddHostedService<…>()`) — она не
  крутится вхолостую и не пишет в лог. Флаги — `static readonly`, а не `const`: иначе компилятор предупреждает о недостижимом коде;
- теги scope в `/Admin/Logs` — scope записей за 7 дней: тег задачи, которая ничего не пишет, пропадает сам и возвращается с первой записью;
- два контейнера на одной БД не запускать — задачи выполнились бы дважды ([[deploy]]).

## Опрос BNSF — `bnsf-refresh`

**Что делает.** Для каждой `DispatchCompany` с `BnsfLogin` (`DispatchService.BnsfRefreshes`) берёт отчёт BNSF Rail Central
(`BnsfRailwayWebService`: логин, пароль и cookies сессии компании — поля BNSF в [[dispatch-companies]]). По трейлерам компании, у которых номер
совпал с `Unit` отчёта: заполняет колонки `Bnsf*` (группа BNSF в справочнике Equipments), двигает место трейлера, при смене Pick-Up Number
ставит штамп на PDF-схему. Трейлеры не из отчёта задача не читает (ветка очистки в ней не срабатывает) — колонки им очищает только кнопка.
Пишет `DispatchCompany.BnsfLastDone` (только задача) и `BnsfLastMessage` («Trailer(s) … was not found», «… in yard», «Zero trailers») —
его App показывает в Equipments.

**Почему выключен.** В V1 джоб выключен системным флагом `BNSFRailwayFlag`. Боевая БД V1 (проверено 2026-12-18): логин BNSF у трёх компаний,
у двух последний прогон 2025-03-13 с результатом «Zero trailers» и «Trailer(s) … was not found», у третьей прогонов не было. В V3 перенесена
одна — TORPEDO EXPEDITED INC (3 пользователя, последний груз 2025-09-29), `BnsfLastDone` пуст. Решено 2026-11-13 перенести выключенным;
2026-12-18 пользователь решил оставить на выключенном флаге, код не удалять. До 2026-12-18 выключенная задача всё равно регистрировалась и
писала пустую итерацию раз в 30 мин (835 строк `bnsf-refresh iteration done` + 23 `started` с 30.11).

**Что работает без неё.** Кнопка **BNSF Refresh** в Equipments (`Api/Dispatch` метод `BnsfRefresh`) — от флага не зависит: тот же отчёт
по всем трейлерам компании, у отсутствующих в отчёте колонки BNSF очищаются, `BnsfLastDone` не пишется. Кнопка и колонки
BNSF видны, если у компании пользователя есть `BnsfLogin` (`SessionDto.HasBnsfRailway`), то есть только у TORPEDO. В логе V3 вызовов нет
(метод изменяющий — попал бы в ленту действий `BnsfRefresh`).

**Как включить.**
1. Проверить, что логин BNSF компании действует: пользователь TORPEDO нажимает BNSF Refresh — без ошибки, колонки заполнились.
2. `AppSettings.BnsfRefreshEnabled = true`, публикация сервера ([[deploy]]).
3. Проверить в `/Admin/Logs` scope `bnsf-refresh`: `started, next run in 30m`, через 30 мин — `iteration done`; у компании — свежий
   `BnsfLastDone`. Ошибки BNSF: Error `Bnsf report failed`, Warning `Bnsf MapView` / `Bnsf ePay`; при неудачном отчёте компания пропускается
   до следующего прогона.

## SMS складу — `load-send-sms`

**Что делает.** При создании груза (`SaveWithHistoryAsync` → `SetSms`) ставит `Load.SendSms`, если одновременно: груз без родителя, pickup
сегодня (по часам сервера — US Central, `ENV TZ` в Dockerfile, как V1), в `OriginCity` есть «WA», `CompanyId` = `LoadSendSmsCompanyId`
(BEST AMERICAN, в V1 захардкожено). Задача раз в 5 мин (`DispatchService.LoadSendSms_Process`) берёт такие грузы, снимает флаг и отправляет
через Bandwidth SMS «Pick {дата время} {откуда} to {куда} check AutoCall for more details» с `SMS_Phone` dispatch-компании груза на
`LoadSendSmsPhone` (203) 500-6917 — склад TORPEDO.

**Почему выключен.** Последний груз BEST AMERICAN создан 2025-08-27 (в V3 перенесено 51 349 его грузов, после запуска 30.11 — ни одного).
С 30.11 до выключения — ~5 060 пустых итераций и ни одного SMS складу. Выключено 2026-12-18 по решению пользователя.

**Что при выключенном флаге.** Задача не регистрируется, и `SetSms` не помечает новые грузы — иначе пометки копились бы и после включения
ушли бы SMS по старым грузам.

**Ручная SMS из App — отдельная функция, флаг её не касается.** В окне груза у Pickup и Delivery кнопка SMS (видна, если у dispatch-компании
груза задан `SMS_Phone`) → окно `SendSmsDialog`: текст подставлен по остановке (`DispatchHelper.GetMessage`), номер — водителя из списка
или вручную → `Api/Dispatch` метод `SendSms` → `SmsWebService` с `SMS_Phone` компании на указанный номер. Общее с задачей — только Bandwidth
и номер отправителя. В V3 — одна отправка, 04.12 (`SMS sent to 6567565195`, без scope).

**Как включить.**
1. Уточнить у пользователя, что BEST AMERICAN снова работает, а номер склада и компания в `AppSettings` (`LoadSendSmsPhone`,
   `LoadSendSmsCompanyId`) актуальны.
2. Проверить отправку: Bandwidth настроен (`Sms:Bandwidth:*` в секретах; ручные SMS из App уходят), у dispatch-компаний BEST AMERICAN есть
   `SMS_Phone` (на 2026-12-18 — у всех 13).
3. `AppSettings.LoadSendSmsEnabled = true`, публикация сервера.
4. В лог (scope `load-send-sms`) — только `SMS sent to (203) 500-6917` с ответом Bandwidth в Details, Error `Bandwidth [код] …` /
   `Bandwidth to … failed`, Warning `… Bandwidth is not configured`. Номера груза в записи нет. Как в V1 ([[audit]] D7), флаг снимается до
   отправки и неудачное SMS не повторяется — но теперь его ошибка видна в логе.

## Наблюдения

- `load-waiting`, как в V1, смотрит только доску Carrier (`Board == 0`), а все компании V3 работают на Broker (`Board == 1`): с запуска V3
  ни одного перевода в Waiting. Логика не менялась.
- `history-cleanup` каждый день идёт дольше минуты — ежедневный Warning `history-cleanup iteration took 1m 1x s` ожидаем.
