# Перенос данных из `autocall`

Скрипт `DataBase/migrate from autocall dispatch.sql` по образцу `AutoCallV3/Repo/DataBase/migrate from autocall.sql`:
разовый T-SQL на `db.myautocall.net` под sa, `autocall.dbo.*` → новая БД, блоками, перезапуск перезаливает блок целиком.
Отличие от V3: ключи Guid сохраняются, в том числе `Users.Id` и `Company.EntityId` — Identity в [[web]] на Guid (решено 2026-11-13),
маппинга нет вообще: `CompanyId`, `CreatedById`, `LastModifiedById` в `d_*` копируются как есть. Замеры сняты 2026-11-11 на боевой `autocall`.

## Что переносим — решено 2026-11-11

Только компании с событиями за последние 6 месяцев, их пользователи, данные и документы:

```sql
select distinct CompanyId from autocall.dbo.d_Event where CreatedDate >= dateadd(month, -6, getdate())  -- 7 компаний
```

Не переносим: `d_Message` и `ChatService`, `RecyclePath`, данные неактивных компаний — остаются в V1 как архив.

В скрипте окно зафиксировано датой **2026-05-18** (6 месяцев до первого переноса 2026-11-18), чтобы догон не менял набор компаний — см. «Догон».

## Замеры

| Объект | Всего | Активные 7 компаний |
|---|---|---|
| `d_Load` | 164 178 | 89 384 |
| `d_Event` | 17 552 275 строк, 1.5 ГБ с индексами (~45 байт/строка) | 10 607 986, все с `HistoryId`, с 2018-11-27 |
| `d_HistoryObject` | 6 510 818 строк, 16 ГБ данных (~2.5 КБ/снимок) | 4 849 812 строк, 7.9 ГБ после отбора по ссылкам |
| Файлы `E:\Files` | 570 222 файла, 255.2 ГБ | 323 479 файлов, 147.5 ГБ (75 353 каталога из 115 731 сущности) |

Выводы: БД переносится за час, тяжёлое — только документы; место на хосте есть (проверено 2026-11-11).

## Блоки скрипта

| Блок | Что | Способ |
|---|---|---|
| 0 | 7 компаний, их пользователи только с ролями AutoDispatch (Agent, Warehouse, Dispatcher, Sales, Accounting, Owner, Admin) и статусом allowed, другие роли V1 не переносятся; шаг 0.5 — настройки App по секциям `UserSetting`, только dispatch ([[user-settings]]) | **написан 2026-11-12, переписан под Guid 2026-11-13**, шаг 0.5 — 2026-11-17 (см. ниже) |
| 1 | 19 таблиц объектов и справочников компаний (`DispatchCompany*`, `DatCompany`, `DatDriver`, `Driver`, `Truck`, `Trailer`, `Warehouse`, `Yard`, `SetupPacket*`, `Customer/ShipperReceiverCompany`, `CompanyCustomStatus`, `Defect*`) | **написан 2026-11-13**: одна транзакция, `delete` + `insert … select … where CompanyId in (#active)`; setup-packet контакты/агентства/рекомендации — по `#sp` активных компаний; **2026-11-23** — после вставки `DatCompany` чистка дублей `Contacts` (см. «Дубли контактов карриеров») |
| 2 | `Load`, `HistoryLocationLoad/Truck/Trailer/Driver/DatDriver` | **написан 2026-11-13**: одна транзакция, `identity_insert` + reseed, история положений — по объектам активных компаний |
| 3 | `HistoryObject` | **написан 2026-11-13**: отбор в постоянную `dbo._MigrateHistoryKeep` (с 2026-11-18 дополняется при каждом запуске — догон), пакеты по 100 000 `Id` без общей транзакции, возобновляемо с `max(Id)`, затем докачка пропущенных ниже `max(Id)`, reseed |
| 4 | `Event` активных компаний с `HistoryId` среди перенесённых снимков (или null) | **написан 2026-11-13**: пакеты по 500 000 `Id`, возобновляемо, reseed |
| 5 | файлы | **написан 2026-11-13, исправлен 2026-11-18**: список каталогов, нужных App, по перенесённым строкам `autodispatch` (все сущности с файлами, Guid в нижнем регистре) — для проверки; сами файлы — весь `E:\Files` FileZilla (2026-11-19), см. «Файлы» |
| 6 | FK | на время блоков 1–5 `nocheck constraint all` (блоки идут не в порядке зависимостей: `HistoryId` → блок 3), в конце `dbcc checkconstraints` + `with check check constraint all` |
| 7 | адреса обратного геокодинга `Cache` → `GeocodeAddress` | **написан 2026-11-20, не прогонялся** (нужна миграция пользователя): см. «Блок 7» |

Новая колонка **`SetupPacket.W9ForeignPartnersHas`** (2026-11-23, форма W-9 2024) в V1 отсутствует: `insert SetupPacket` перечисляет колонки явно — онаполучает `default 0` из EF-миграции. Миграция пользователя должна быть применена до прогона переноса ([[plan]] «Форма W-9 2024»).
### Дубли контактов карриеров (решено 2026-11-23)

V1 при каждом открытии Edit Carrier добавлял телефон из FMCSA: «(323) 399-6890» сравнивался с цифрами в контактах, OK сохранял дубль
([[app-testing]] 6.17; в App V3 исправлено — номер сравнивается после того же конвертера). В блоке 1 после `insert DatCompany`: разбор
`Contacts.$values` (`OPENJSON`) во временную `#contacts`, из каждого списка убираются **точные** повторы (тот же `$type`, `Phone`, `Ext`,
`Email`, `Contact`) — остаётся первый, порядок сохраняется, `STRING_AGG … WITHIN GROUP`. Тот же номер с другим `Contact` остаётся — ручные
записи не теряются. Нужен compatibility level ≥ 140 (у `autodispatch` 150; у `autocall` 120 — поэтому не на источнике). Локальная копия
2026-11-23: 868 карриеров из 1406, контактов 8281 → 4368 (−3899 телефонов, −13 email, −1 факс), JSON валиден, 0,4 с. Снимки `HistoryObject`
не трогаются. Первый вариант (CTE в подзапросе `update`) пересчитывал `OPENJSON` всей таблицы на каждую строку — минуты, отменён.

### Блок 7 — адреса геокодинга (2026-11-20)

`Cache` V1 — общая таблица кэша: ключи MD5 (16 байт) — часовые пояса, места, расстояния, IP, ставки DAT — не переносятся.
Адрес — ключ 32 байта: байты 1–8 нули, 9–12 — вариант (0 — `formatted_address`, его читает `GeocodeService`; 1 — короткий для карты
WebV1, не нужен), 17–20 и 25–28 — int32 little-endian `round(lat / 0.0005)`, `round(lng / 0.0005)` (проверено на данных 2026-11-20:
`BE 6C 01 00` / `68 51 FC FF` → 46.687, −120.652 = Yakima, WA). `Data` — UTF-16 (`BinaryHelper.GetBytes`), читается `cast(Data as nvarchar(max))`.
Перевод в `varchar` UTF-8 — с `collate Latin1_General_100_CI_AI_SC_UTF8` **до** `cast(… as varchar)`: иначе (через переменную или
в базе не в UTF-8) не-ASCII символы превращаются в `?` (проверено локально). Ограничение `varchar(400)` считается в байтах UTF-8 —
строки длиннее и `Data` нечётной длины не обрезаются, а пропускаются, итог печатает их число и максимальную длину. Только `Expires > сейчас`.
Повторный запуск добавляет новые ключи и не трогает записанные сервером. Число строк `Cache` не измерено: `count(*)` через MCP не уложился в 15 с.
Отдельный сервис для преобразования не нужен: ключ и текст разбираются в SQL без потерь.

`Id` в блоках 3–4 сохраняются: на `d_HistoryObject.Id` ссылаются `HistoryId` в `d_Load`, `d_HistoryLocation*`, справочниках;
`d_Event.Id` — точка отсчёта `lastEventId` клиента и `max(Id)` сервера.

Схема приёмника — [[data-model]] (2026-11-13): таблицы без `d_` (`autocall.dbo.d_Load` → `autodispatch.dbo.Load`), `d_ActualCompany` →
`DispatchCompany`, `d_ActualCompanyCustom` → `DispatchCompanyCustom`, колонки `ActualCompanyId` → `DispatchCompanyId` (`Load`, `DatCompany`,
`DispatchCompanyCustom`); `geography` → пары: `OriginLocation.Lat / .Long` → `OriginLatitude/OriginLongitude`, так же `DestinationLocation`,
`Location` (`Warehouse`, `Yard`, `HistoryLocation*` → `Latitude/Longitude`), `CurrentLocation` → `CurrentLatitude/CurrentLongitude`.
Поля `*StateId/*CountryId` и `CreatedById/LastModifiedById/UserId` копируются как есть (FK нет). Остальные колонки — один в один.

### Блок 0 — компании и пользователи (написан 2026-11-12, переписан 2026-11-13, прогнан на хосте 2026-11-18 — см. «Пробный перенос на хосте»)

Отбор: компании с `d_Event` за 6 месяцев → их пользователи `IsDeleted = 0`, `VerifyId = 2` (allowed; waiting и blocked не нужны — в V3
статус один, `IsDeleted`, см. [[plan]]) с хотя бы одной ролью AutoDispatch (имена ролей
`Roles.Name` без пробелов = `RoleName` V1) **и входом за 6 месяцев** (`autocall_reference.dbo.Session.LastActivity`, как в V3 —
бывшие сотрудники без входа не нужны). Email, уже имеющийся в `IdentityUsers`, пропускается; компания с тем же `Name` переиспользуется.

Отличия от V3-скрипта: роли переносятся **все**, какие есть у пользователя (в V1 `RoleName` — флаги, клиент считает сумму `roles`,
[[protocol]]), `Admin` V1 остаётся `Admin` (в V3 Admin давался по списку email, остальные → Owner) — в [[web]] `GetRoleAsync`
берёт первую роль, форма `/Admin/Users` при сохранении оставит одну; это принять или поправить на этапах 3–6. Ключи сохраняются:
`Users.Id` → `IdentityUsers.Id`, `Company.EntityId` → `Company.Id`, Id ролей = `RoleEnum.ToRoleId()` (`00000000-0000-0000-0000-00000000000N`);
`Users.Signature` → `IdentityUsers.Signature` (подпись агента в confirmed-письме, `varchar(64)`, миграция `Alter_Dispatch` 2026-11-17; в `autocall`
nvarchar(max), заполнено у 10 пользователей, максимум 13 символов — `left(…, 64)`); `Users.MicroSIPLogin/MicroSIPPassword` → `IdentityUsers.SipLogin varchar(10)/SipPassword varchar(50)`
(учётка софтфона, как в V3; заполнено у 11 из 17; колонки — миграция пользователя, решено 2026-11-19, [[plan]] «Софтфоны в App»);
повторный запуск удаляет из `autodispatch` всех, чьи Id есть в `autocall`, и заливает заново. `UserName` = `Users.Name` (отображаемое имя,
пусто → email); `NormalizedUserName` уникален, поэтому к повторяющимся именам добавляется email. `TimeZoneId = 'UTC'`, как в V3.
В конце скрипт выводит итоги и список пользователей активных компаний с ролью AutoDispatch, которые **не** попали в перенос — для контроля.
`Company` — **все** компании `#active`, в том числе без переносимых пользователей (решено 2026-11-18): блоки 1–4 копируют данные по `#active`,
и раньше, когда `Company` брались только по `#user`, у UA LOGISTICS (0 пользователей allowed) в блоке 6 падал `FK_Truck_Company_CompanyId`.
Пользователей такой компании можно завести руками. При догоне `Company` не удаляется (на неё ссылаются FK данных) — добавляются только новые.

### Отбор `d_HistoryObject` — правило QuartzService наоборот

Берём снимки, на которые ссылается перенесённый объект, плюс все снимки грузов активных компаний не в статусе Paid (`Status <> 6`).
Запрос, которым получены 4 849 812 / 7 932 МБ:

```sql
declare @from datetime = dateadd(month, -6, getdate());
with c as (select distinct CompanyId from autocall.dbo.d_Event where CreatedDate >= @from),
     refs as (
       select HistoryId as Id from autocall.dbo.d_Load l join c on c.CompanyId = l.CompanyId where HistoryId is not null
       union select hl.HistoryId from autocall.dbo.d_HistoryLocationLoad hl join autocall.dbo.d_Load l on l.EntityId = hl.LoadId join c on c.CompanyId = l.CompanyId
       union select hl.HistoryWarehouseId from autocall.dbo.d_HistoryLocationLoad hl join autocall.dbo.d_Load l on l.EntityId = hl.LoadId join c on c.CompanyId = l.CompanyId
       union select hl.HistoryDatCompanyId from autocall.dbo.d_HistoryLocationLoad hl join autocall.dbo.d_Load l on l.EntityId = hl.LoadId join c on c.CompanyId = l.CompanyId where hl.HistoryDatCompanyId is not null
       union select HistoryId from autocall.dbo.d_Driver d join c on c.CompanyId = d.CompanyId
       union select HistoryId from autocall.dbo.d_Truck d join c on c.CompanyId = d.CompanyId
       union select HistoryId from autocall.dbo.d_Trailer d join c on c.CompanyId = d.CompanyId
       union select HistoryId from autocall.dbo.d_Warehouse d join c on c.CompanyId = d.CompanyId
       union select HistoryId from autocall.dbo.d_DatCompany d join c on c.CompanyId = d.CompanyId
       union select HistoryId from autocall.dbo.d_DatDriver d join c on c.CompanyId = d.CompanyId
       union select HistoryId from autocall.dbo.d_SetupPacket d join c on c.CompanyId = d.CompanyId
       union select HistoryId from autocall.dbo.d_HistoryLocationTruck
       union select HistoryId from autocall.dbo.d_HistoryLocationTrailer
       union select HistoryId from autocall.dbo.d_HistoryLocationDriver
       union select HistoryId from autocall.dbo.d_HistoryLocationDatDriver),
     keep as (
       select Id from autocall.dbo.d_HistoryObject where Id in (select Id from refs)
       union
       select h.Id from autocall.dbo.d_HistoryObject h
         join autocall.dbo.d_Load l on l.EntityId = h.ReferenceId
         join c on c.CompanyId = l.CompanyId
        where l.IsDeleted = 0 and l.Status <> 6)
select count(*) as rows_keep, sum(datalength(h.Data)) / 1024 / 1024 as mb_keep
  from autocall.dbo.d_HistoryObject h join keep k on k.Id = h.Id;
```

Для старых Paid-грузов история теряется — её и сейчас чистит Quartz через 30 дней, для пользователей это не изменение.
**Поправка 2026-12-03:** посылка неверна — в V1 удаление `d_HistoryObject` не срабатывало никогда (NULL в `HistoryWarehouseId` под `NOT IN`),
не текущие снимки оплаченных грузов в V1 хранились с 2018 года. При переносе их история изменений, кроме текущего снимка и снимков истории
позиций, не перенесена — это отличие от V1 для пользователей. Чистка дальше — [[plan]] «Решить» — «Чистка снимков истории», [[bugs]] B3.

## Догон (решено 2026-11-18)

Перед сверкой этапа 7 и в окно переключения этапа 8 перенос догоняется до текущего состояния V1 тем же скриптом — **целиком, в одной сессии под sa**
(правки скрипта под догон от 2026-11-18 на боевой ещё не выполнялись — первый догон их и проверит):

1. Шапка — `#active` по `d_Event` с **2026-05-18**: дата зафиксирована, со скользящим окном UA LOGISTICS (последнее событие 2026-06-08)
   выпала бы 2026-12-08, а её снимки и события остались бы без `Company`.
2. Блок 0 — пользователи, роли, настройки удаляются по Id из `autocall` и заливаются заново; `Company` — только новые.
3. Шаг «записи нового сервера» — только если в `autodispatch` уже писал новый сервер (ниже).
4. Блоки 1–2 перезаливаются целиком.
5. Блок 3 — `_MigrateHistoryKeep` дополняется ссылками, появившимися после прошлого прогона; снимки копируются после `max(Id)`, затем докачиваются
   пропущенные ниже `max(Id)` (Undo, груз вышел из Paid).
6. Блок 4 — события после `max(Id)`. Старые события, чей снимок попал в отбор только сейчас, не докачиваются: полный проход по `d_Event`
   слишком дорог, теряется только их история.
7. Досинк файлов: `robocopy /MAXAGE` на V1 → FileZilla → регистр каталогов («Файлы», шаг 4).
8. Блок 6 — FK с проверкой.
9. Записать в таблицу прогонов `maxId` из итогов блоков 3 и 4.

**Записи нового сервера.** Сервер нумерует `Event` и `HistoryObject` после `max(Id)` переноса — из того же диапазона, что новые записи V1.
Если после догона App этапа 7 работал с `autodispatch`, перед следующим догоном его записи удаляются: в скрипте после `nocheck` раскомментировать
`delete from dbo.Event where Id > …` и `delete from dbo.HistoryObject where Id > …` с `maxId` прошлого прогона. Всё остальное, что он записал
(грузы, объекты, пользователи, настройки), перезальют блоки 0–2; его файлы в `/files` остаются (мелочь; при желании — каталоги, изменённые после начала проверки).
Альтернатива — перенос заново в пустую БД (дольше: 7.9 ГБ снимков).

**Порядок для этапа 7:** файлы FileZilla (можно заранее) → догон БД → досинк файлов → записать `maxId` → сразу сверка бордов V1 и App
под одним пользователем (V1 продолжает работать, данные расходятся с каждым часом) → проверка цикла груз → … → история в App.

| Прогон | Снимок V1 | `HistoryObject` maxId | `Event` maxId |
|---|---|---|---|
| 2026-11-18, первый перенос | последнее событие 10:13 UTC | 6 578 853 | 17 587 102 |
| 2026-11-30, перенос заново в пустую БД (решение пользователя: в `autodispatch` делались тестовые правки) | последнее событие 12:06 UTC | 6 591 108 | 17 606 691 |
| **2026-12-02, финальный — перенос заново в пустую БД при закрытии V1** (догон не поместился на диск, см. ниже) | последнее событие 09:38:57 UTC | 6 593 422 | 17 610 450 |

**Финальный перенос 2026-12-02** (V1 закрывается в этот день: App и сайт блокируются, на `myautocall.net` — страница о переходе).
До снимка: `QuartzScheduler` = `false` в `Web.config` сайта V1 (все задачи Quartz V1 выключены — иначе SMS складу и BNSF шли бы с двух
серверов; по БД задачи V1 за сутки ничего не меняли, все правки `Support` — webhook CarrierView). `drop database` → `create autodispatch.sql` +
`ClaudeReadonly` → контейнер ~20 с (5 миграций, Seed) и стоп → весь скрипт под sa ~09:29–10:25 UTC (~55 мин: блоки 0–2 ~14 мин, 3 ~22 мин,
4 ~9 мин, 6–7 ~10 мин; журнал 14.9 ГБ, данные 13.2 ГБ). Проверено: 89 FK включены и доверенные; 8 компаний, 19 пользователей (у всех роли,
у 17 настройки, 197 строк), `GeocodeAddress` 250 283, `HistoryObject` 3 952 582, `Event` 10 538 915; `Load` 89 785, `DatCompany` 24 514,
`SetupPacket` 4 536, `ShipperReceiverCompany` 36 180, `CustomerCompany` 5 943, `Trailer` 4 706, `Truck` 149, `Driver` 147, `DatDriver` 1 332,
`Warehouse` 17, `Yard` 5, `DispatchCompany` 52 — все совпадают с `autocall` по компаниям `autodispatch`. После снимка в V1 — только webhook
CarrierView (2 груза, `Support`), людей, карриеров и setup packet нет. Контейнер запущен 10:28 UTC, `/Test` 200.
Осталось: адрес webhook в CarrierView → `https://dispatch.myautocall.net/Dispatch/UpdateLocation`; `_MigrateHistoryKeep` удалить после проверки.
Досинк файлов `-Since 2026-12-01` — ✅ 2026-12-02 (досинк №2, новых файлов нет, [[aws-host]]).

**Первый догон 2026-12-02 — упал на блоке 2: кончился диск сервера БД.** Контейнер остановлен 07:04 UTC (людей в V1 с 23:57 UTC не было,
только системный `Support`). Блоки 0–1 прошли, блок 2 (одна транзакция: `delete` + `insert` ~10 млн строк `Load` и `HistoryLocation*`) —
`Msg 9002 … log … full due to ACTIVE_TRANSACTION` в 07:12 UTC: журнал `autodispatch_log.ldf` вырос до 22 ГБ, на диске
`/var/opt/mssql/data` (там же **все** базы, включая `autocall` V1) осталось **101 МБ**. База ушла в RECOVERING, откатила блок 2 и вернулась в ONLINE;
`autocall` всё время работал. Журнал сжат пользователем (`checkpoint` + `dbcc shrinkfile (autodispatch_log, 0)`) до 8 МБ — свободно 22.5 ГБ.
Режим FULL ни при чём: копий журнала нет, `log_reuse_wait` = NOTHING, журнал очищается сам; причина — объём одной транзакции блока 2
(удаление пишет в журнал строки целиком, вставка — ещё раз). Состояние после отката: блоки 0–1 догнаны, грузы и история — от 2026-11-30,
FK отключены (`nocheck` до блока 6) — **контейнер в таком виде не запускать**. Догон удалением в этом месте не помещается; варианты —
перенос заново в пустую БД (как 2026-11-30: `drop database` освобождает ещё 13 ГБ, вставка в пустые таблицы) и/или расширить диск сервера БД.
Перед любым прогоном проверять `exec xp_fixeddrives`.

**Перенос заново 2026-11-30** (вместо догона): контейнер остановлен → `drop database autodispatch` (`autodispatch_log` не тронут) →
`create autodispatch.sql` + пользователь `ClaudeReadonly` (`db_datareader`, `db_denydatawriter`; пропадает вместе с БД) → старт контейнера
(5 миграций, Seed) и остановка → весь скрипт в одной сессии под sa — **34 минуты**, без шага «записи нового сервера». Итоги: `HistoryObject`
3 950 278 строк (7 227 МБ), `Event` 10 535 167. Проверено через MCP: 8 компаний, 19 пользователей (у всех роли, у 17 настройки), 89 FK включены
и доверенные, `GeocodeAddress` 249 791; `Load`, `DatCompany`, `SetupPacket`, `ShipperReceiverCompany`, `CustomerCompany`, `Trailer`, `Driver`,
`Truck`, `DatDriver` совпадают с `autocall` по компаниям `autodispatch`, кроме груза и адреса, созданных в V1 в 12:59 UTC — после снимка.

## Файлы — весь `E:\Files` через FileZilla (решено 2026-11-19)

**Решение пользователя 2026-11-19:** документы переносятся **все** (весь `E:\Files`, 255 ГБ на 2026-11-11, а не 147.5 ГБ активных компаний) —
FileZilla по уже настроенным подключениям в промежуточный `/home/safer/temp` (уточнено 2026-11-19), оттуда на хосте —
`Scripts/copy-dispatch-files.sh`. Отступление от «данные неактивных компаний не переносим»: их строки в БД не переносятся,
поэтому документы неактивных компаний лежат на хосте, но App и сервер до них не доходят (каталог ищется только по `EntityId` перенесённой строки).
Место на хосте есть: `/` 878 ГБ, свободно 765 ГБ (2026-11-19) — хватает на две копии (255 ГБ в `temp` + 255 ГБ в `files`), обе на `/dev/md2`.
Цель — `/home/autodispatch/files/{EntityId}/…` (volume `/files`). Служебные `_recycle`, `_temp` (создал сервер) и `_fonts` скрипт не трогает.
`/home/safer/temp` (`drwxrwxrwx`, на 2026-11-19 в нём только `input.html`, `output.pdf` от 2026-03-19; ни cron, ни контейнеры его не чистят)
используется как приёмник; скрипт берёт из него только каталоги с именем-Guid.

Каталог = `EntityId` сущности ([[v1-inventory]]): груз, карриер (`DatCompany`), setup packet, водитель, трак, трейлер, дефект и ремонт, шаблоны
`DispatchCompany` (V1 `FileGetFullPath`, сервер `DispatchFileHelper`). Сервер строит путь через `Guid.ToString()` — **нижний регистр**, а на Linux
регистр важен. Блок 5 скрипта — список каталогов, которые нужны App (по перенесённым строкам `autodispatch`, `IsDeleted = 0`, нижний регистр);
на 2026-11-18 — 120 832 сущности: Load 87 594, DatCompany 23 797, SetupPacket 4 532, Trailer 4 433, Truck 135, Driver 127, Defect 93,
DefectRepair 73, DispatchCompany 48. Раньше список брал только грузы, карриеров и setup packet — замер 147.5 ГБ сделан по ним.

1. **Первичная заливка** FileZilla: `E:\Files\*` → `/home/safer/temp/` (или вся папка `E:\Files` → `/home/safer/temp/Files` — скрипт берёт её сам).
   Если на каком-то участке FTP, а не SFTP, — тип передачи Binary (в Auto FileZilla меняет концы строк у `.txt`/`.html`). Записать дату начала —
   от неё считается досинк.
   **Перед заливкой включить в FileZilla «Передача → Сохранять дату и время изменения файлов» (Transfer → Preserve timestamps of transferred
   files)**: по времени изменения сервер показывает дату документа в App ([[audit]] C4, `LastWriteTime`; время создания на хосте всегда =
   дата копирования). Проверка после заливки — `stat` пары файлов на хосте.
   **2026-11-27: первичная заливка прошла без этой настройки** (`stat`: Modify = 2026-11-19, дата заливки). Перезаливать не нужно — даты
   восстанавливаются по списку с V1: `Scripts/export-files-mtime.ps1` на V1 (время изменения UTC, размер, путь — `D:\files-mtime.txt`) →
   FileZilla на хост → `Scripts/apply-files-mtime.sh` на хосте **до** шага 2 (меняется только время; файл с другим размером не трогается —
   придёт досинком, список в `files-mtime-size-differs.txt`; `--lower` — для уже скопированного `/home/autodispatch/files`).
   Проверено локально 2026-11-27.
2. **Копирование в `files`** — `Scripts/copy-dispatch-files.sh` на хосте под root (написан 2026-11-19, проверен на хосте на тестовых каталогах в `/tmp`):
   rsync всех каталогов-Guid из `/home/safer/temp` в `/home/autodispatch/files`, имя каталога в нижнем регистре (каталоги уже в нижнем — одним
   rsync по списку, остальные по одному с переименованием), владелец root, права 755/644; повторный запуск докопирует только новое.
   Скрипт и `dirs.txt` в рабочей копии с CRLF — на хост через `sed 's/\r$//'` (команды в шапке скрипта).
   ```sh
   bash /root/copy-dispatch-files.sh --check /root/dirs.txt
   ```
3. **Проверка** — `--check dirs.txt` (блок 5): сколько нужных App каталогов нет в `files`, список — `/home/autodispatch/files-missing.txt`
   (у части сущностей файлов нет — отсутствие сверяется с `E:\Files`, а не считается ошибкой).
4. **Досинк** (перед сверкой этапа 7 и в окно переключения): на V1 `robocopy E:\Files D:\files-delta /S /MAXAGE:YYYYMMDD` (дата начала прошлой
   передачи; V1 пишет файл заново, поэтому дата изменения = дата загрузки) → FileZilla `D:\files-delta\*` → `/home/safer/temp/` с заменой (с сохранением времени, как в шаге 1; robocopy время сохраняет сам) →
   снова `copy-dispatch-files.sh` → очистить `D:\files-delta`. Файлы, удалённые в V1 после заливки (перенос в `RecyclePath`), на хосте остаются
   и будут видны в App — принято (мелочь).
5. `/home/safer/temp` с копией удалить после переключения (этап 8), не раньше: он источник досинка.

**2026-12-01: Web переехал на новый хост `3.147.173.23`** — шаги 2–5 меняются: нормализация `copy-dispatch-files.sh` на старом хосте, `rsync` на
новый через временный ключ, досинк FileZilla с V1 сразу на новый хост (без `/home/safer/temp`). План и настройка FileZilla — [[aws-host]]
«Документы: перенос на новый хост». Первичная заливка на новый хост ✅ 2026-12-01 (568 204 файла, 273.7 ГБ); досинки №1 и №2 из V1 ✅ 2026-12-02 —
документы V1 перенесены полностью (568 949 файлов). `/home/safer/temp/Files` на старом хосте удалена 2026-12-02 (шаг 5).
Из 120 998 каталогов блока 5 нет 42 514 — сущности без документов (все SetupPacket: их файлы в каталоге карриера) и 149 новых после 2026-11-19.

`Scripts/sync-dispatch-files.ps1` (`tar | ssh` пачками по `dirs.txt`, 2026-11-18) — **не используется**: на сервере V1 нет `tar` и `ssh`
(Server 2016 или старше), выбран FileZilla. Оставлен как запасной вариант (параметры `-Tar`, `-Ssh`, проверен локально с заглушкой ssh).
Замер размеров 2026-11-11 — `files-size.ps1` (HashSet по `ids.txt`, регистр Guid в нижний).

### Сжатие документов — варианты, пока не делаем (2026-11-30)

**Решение пользователя 2026-11-30: не делаем**, варианты записаны на будущее. Замер на хосте (одноразовый контейнер, `/home/safer/temp` только
на чтение): `/home/safer/temp/Files` — 568 211 файлов, 273.7 ГБ; `/home/autodispatch/files` на 2026-11-30 пуст (шаг 2 не выполнен);
`/dev/md2` — ext4, занято 327 ГБ, свободно 507 ГБ.

| Тип | Файлов | Объём | Доля |
|---|---|---|---|
| PDF | 419 949 | 184.8 ГБ | 67.5 % |
| JPG / JPEG | 71 138 | 49.8 ГБ | 18.2 % |
| без расширения (в выборке в основном `%PDF`: `pdf (9)`, `MC_2022_11_04`) | 73 603 | 37.3 ГБ | 13.6 % |
| PNG, HEIC, JFIF, BMP, TXT и прочее | ~3 500 | ~1.8 ГБ | 0.7 % |

Сжимаемость (выборка, `gzip -6`): PDF 143 → 127 МБ (~11 %), JPG 113 → 112 МБ (~1 %) — форматы уже сжаты внутри.

| Вариант | Выигрыш | Для App и сервера | Минусы |
|---|---|---|---|
| Сжатие файловой системы (Btrfs / ZFS, zstd) | ~8–10 %, ~20–25 ГБ | прозрачно | ext4 сжатия нет — отдельный раздел или диск и переезд `files` |
| Архивы старых каталогов (zip / tar.zst) | ~8–10 % архивируемого | App документов не видит — сервер ищет каталог по `EntityId` | нужна правка кода = изменение логики (против правил проекта) |
| Пережатие PDF (Ghostscript, качество сканов) | обычно 30–60 % на сканах | прозрачно | меняет сами документы (подписанные confirmation, страховки, W-9) и дату изменения — App показывает её как дату документа ([[audit]] C4) |
| Жёсткие ссылки на одинаковые файлы (`rdfind` / `jdupes`) | по числу точных копий (оценка ниже) | прозрачно, документы и даты не меняются | одна копия на все ссылки: если сервер перезаписывает существующий файл на месте (`WriteAllBytes` открывает тот же inode), изменятся все «копии» — проверить запись и удаление (`_recycle`) до применения |

Точные копии (md5 файлов > 10 КБ с совпадающим размером, весь `/home/safer/temp/Files`, включая неактивные компании): кандидатов по размеру
366 218 файлов (154.7 ГБ), **лишних копий 22 939 файлов — 32.4 ГБ (~12 %)** — самый большой выигрыш из прозрачных вариантов.

## Локальная копия компании (2026-11-19)

Для проверки App под настоящим пользователем на локальном сервере: `DataBase/copy company to local.sql` — запускается в SSMS на `(local)\SQLEXPRESS`,
читает пробный перенос `autodispatch` на `db.myautocall.net` через linked server `DB.MYAUTOCALL.NET` (`OPENQUERY`, фильтр выполняется на сервере)
и пишет в `autodispatch_local`. Параметр `@email` — пользователь; копируются его компания со всем содержимым (как блоки 1–4, снимки — по ссылкам
и `ReferenceId` объектов компании), сам пользователь с ролями и `UserSetting`, каталог `SetupPacketFactoringCompany`; SIP — из `autocall.dbo.Users`.
Пароль по умолчанию ставится от локального `admin@myautocall.net` (`@passwordFrom = null` — пароль V1). Повторный запуск заменяет копию
(в локальной БД одна компания, служебные Company/System/Admin не трогаются). Без транзакции (MSDTC), FK выключаются на время копии и включаются
с проверкой. Документы не копируются. Колонки — общие у локальной и серверной таблицы (на сервере ещё нет миграции `Add_SipLogin`).
По умолчанию `@email` — тестовый пользователь Anton Gmail (Owner DDM Logistics, решено 2026-11-19); подходит любой email из
`autodispatch.dbo.IdentityUsers` на сервере (вход в App — по email). Объём DDM Logistics: 3 632 груза, 449 746 событий, 58 водителей,
73 трака, 1 026 setup packet, 13 секций `UserSetting`, снимков грузов и событий 262 тыс. / 372 МБ (MCP 2026-11-19).
LEVSKI INC — 590 грузов, 1 тыс. событий, 972 снимка; BEST AMERICAN — 51 тыс. / 7.7 млн — не для локальной копии.

Документы локальной копии (2026-11-20) — `Scripts/pull-local-files.ps1`: список каталогов — запрос блока 5 по `autodispatch_local`
(у DDM ~6 300 сущностей), на хосте — `ls` источника (`/home/safer/temp/Files`, регистр имён не важен), скачивание `ssh … tar -c | tar -x`
пачками через cmd в `FilesPath` локального Web, уже скачанные пропускаются; `-SizeOnly` — только размер (`du`), `-ActiveLoadsOnly` — без
грузов в Paid. Подключать каталог хоста к отладочному Web напрямую (SSHFS/SMB) не стали: локальный сервер пишет в `FilesPath`
(загрузки, `_recycle`, `_temp`) и менял бы настоящие документы. Файл скрипта — UTF-8 с BOM (кириллица в строках, PowerShell 5.1).

## Перенос одного пользователя (2026-12-02)

`DataBase/migrate user from autocall.sql` — на случай, если после запуска объявится пользователь, которого блок 0 не перенёс (нет входа за год,
не allowed) или перенёс не всё (роли, настройки App). Под sa, целиком; в шапке `@email`, `@commit` (по умолчанию 0 — на сухую, откат),
`@ignoreStatus`. **Только добавляет**: нет в `autodispatch` — создаёт как блок 0.4–0.5 (пароль, имя, телефон, софтфон, подпись из V1, роли,
секции настроек); есть с тем же Id — строку не трогает (пароль и прочее могли смениться в новой системе), добавляет недостающие роли и секции.
Сначала показывает пользователя в V1 (компания, перенесена ли она, статус, входы, роли AutoDispatch) и в `autodispatch`.
Стоп с сообщением: email не найден (или несколько не удалённых); компании нет в `autodispatch` — сначала перенести компанию
(«Перенос одной компании» ниже; блоки 1–2 основного скрипта для этого не годятся — перезаливают таблицы целиком и стёрли бы данные новой системы); нет ролей AutoDispatch; удалён / не allowed
без `@ignoreStatus = 1`; в `autodispatch` другой пользователь с этим email или этот удалён. `set quoted_identifier on` в скрипте —
`sqlcmd` по умолчанию off, и insert падает с Msg 1934. Проверено 2026-12-02: диагностика и стопы — на боевой (`ClaudeReadonly`, без вставки);
вставка — на `autocall_local`/`autodispatch_local` во внешней транзакции с откатом (новый пользователь: 1 + 1 роль + 13 секций; после удаления
роли и двух секций повторный прогон добавил ровно их).

## Перенос одной компании (2026-12-09)

`DataBase/migrate company from autocall.sql` — компания V1, не попавшая в перенос 2026-12-02 (нет `d_Event` с 2026-05-18), когда она всё-таки
нужна. Повод — **Speed Freight Inc** (`0C1227CE-FF3C-4D0C-BF31-04F91225B33B`): клиент AutoCall (11 не удалённых пользователей, входы в App
до 2026-11-24), dispatch не пользовался с 2020 года (37 грузов, последний создан 2020-06-03, последнее событие 2023-06-14) — по правилу
«активные компании» не перенесена. В `autodispatch_log` (`UserLogin` с 2026-11-18, `Log` с 2026-11-13) попыток входа с `@speedfreightinc.com`
на 2026-12-09 не было. Пользователи компании перенесены в AutoCall V3.

Под sa, целиком; в шапке `@companyId`, `@commit` (по умолчанию 0 — всё вставляется и откатывается, итоги показываются).
**Только добавляет**, FK не выключаются: вставка одной транзакцией по зависимостям — `HistoryObject` → `Company` → `DispatchCompany` → справочники →
`Yard`/`Warehouse` → контакты, страховые и фактор-компании setup packet → `SetupPacket` → `DatCompany` (+ снятие дублей контактов) → `DatDriver` →
`Trailer` → `Truck` → `Driver` (`CurrentLoadId` после грузов: `Driver.CurrentLoadId` → `Load`, `Load.HistoryDriverId` → `Driver`) → `Defect` →
`Load` → `HistoryLocation*` → `Event` → пользователи, роли, настройки. Id сохраняются (`EntityId` и identity): в V1 уникальны, новый сервер
нумерует после `max(Id)` переноса 2026-12-02, у старой компании Id ниже — пересечение дало бы нарушение PK и откат всего. Отбор снимков и
событий — как блоки 3–4, только по `@companyId`; ссылки груза на чужие `DatCompany`/`Shipper`/`Receiver`/`DispatchCompany` обнуляются (как блок 6),
так же ссылки положения груза на положения чужих трейлеров и DAT-водителей, если их нет в `autodispatch`. Стоп: компании нет в `autocall` или
она уже есть в `autodispatch` (пользователей тогда — «Перенос одного пользователя»). Файлы не нужны — на хост скопирован весь `E:\Files`
([[aws-host]]). Кэши сервера по компании (`DispatchService._companyToEvent` и др.) заполняются при первом запросе — перезапуск не нужен.

**Пользователи** (решено 2026-12-09): все не удалённые allowed (`VerifyId = 2`) с ролью AutoDispatch, **без окна по входу** — логины заводятся
заранее и выдаются новым сотрудникам, правило «вход за год» блока 0 их отсекало. Blocked (`VerifyId = 3`) и waiting не переносятся — как
решено 2026-11-13 ([[plan]]); понадобится — «Перенос одного пользователя» с `@ignoreStatus = 1`. Email, уже занятый в `autodispatch`, пропускается.

**Speed Freight на боевой (MCP, 2026-12-09), ожидаемо:** `Company` 1, `DispatchCompany` 1, `DatCompany` 32, `Load` 37 (2 удалённых),
`HistoryLocationLoad` 54 (10 из них — на положение трейлера BEST AMERICAN 2023-06-14, строка в `autodispatch` есть, ссылки остаются),
`HistoryObject` 78 (~100 КБ), `Event` 88 из 96 (8 — со снимками вне отбора), пользователи 9 из 11 (max@, marko@ — blocked); пересечений
Id с `autodispatch` нет; bruno@ (имя «Mike», как у mike@ddmlogistics.com) получит `Mike (bruno@speedfreightinc.com)`.
**Проверено локально** (`autocall_local` → `autodispatch_local`, на сухую, FK включены): Speed Freight (старая копия: 37 грузов, 10 событий,
10 пользователей) и UA LOGISTICS (setup packet 383 с контактами и страховыми, `DatCompany` 711 / дубли контактов у 167, трейлеры 146,
траки 11, водители 21, грузы 1 137, события 3 354) — всё вставилось и откатилось. `HistoryLocation*` локально пустые — их select проверен на боевой.

**Неперенесённые пользователи перенесённых компаний** (MCP, 2026-12-09; не удалённые, Id нет в `autodispatch`): allowed с ролью AutoDispatch —
одна **Nina** (nina@ddmlogistics.com, DDM, Dispatcher, вход 2023-09-25 — отсекло окно «вход за год») → «Перенос одного пользователя».
Blocked с ролью — 79: TORPEDO 48, BEST AMERICAN 24, DDM 7 (в т. ч. tyler@ddmlogistics.com, вход в App 2026-09-09) — не переносятся.
Без роли AutoDispatch — BEST AMERICAN 15, DDM 11 (все с общим email `DDM@DDMLOGISTICS.COM`). Попыток входа ни у кого из них нет.

## Окно переключения

Остановить запись в V1 → догон (весь скрипт, «Догон»; если App этапа 7 писал в `autodispatch` — сначала удалить его `Event`/`HistoryObject`)
→ досинк файлов («Файлы», шаг 4: дельта FileZilla в `/home/safer/temp` + `copy-dispatch-files.sh`) → ссылка ClickOnce нового App пользователям 7 компаний → после проверки удалить
`dbo._MigrateHistoryKeep` и `/home/safer/temp` с копией `E:\Files`. Укладывается в один вечер; DNS не трогается, у нового сервера свой поддомен.

## Проверка на боевой БД — 2026-11-13 (MCP `db-readonly`, `sqlcmd`)

- **Колонки**: все колонки 28 таблиц `d_*` есть в `autodispatch` (с учётом переименований). Отличия типов — только расширяющие: в V1 часть строк
  `varchar` (`Load`, `DatCompany`, `SetupPacket` — там, где стоял `DataType("VARCHAR")` и миграция была поправлена руками), у нас везде `nvarchar`;
  `DefectRepair.Date`, `Event.CreatedDate`, `Load.LastStatusChangedDate/BindDate/AssignedTrailerDate`, `DispatchCompany.BnsfLastDone`,
  `SetupPacket.EmailSent/WorkersCompensationSignatureDate` — `datetime` → `datetime2`. Оставлено как есть, `insert … select` проходит без конвертаций.
- **Ссылки**: по всем FK `Load` и остальных таблиц для активных компаний «висячих» нет, кроме трёх удалённых грузов (`IsDeleted = 1`) одной из активных компаний,
  ссылающихся на `DatCompany`, `Shipper/Receiver` и `ActualCompany` неактивной компании `82C1221B…` — блок 6 обнуляет.
  `HistoryId` всех объектов и `HistoryLocation*` есть в `d_HistoryObject`; `Location`/`OriginLocation` не null; координаты влезают в `decimal(9,6)`.
- **Замеры** (6 месяцев на 2026-11-13): `d_Load` 164 284 / 89 490 активных, `d_DatCompany` 53 973 / 24 502, `d_ShipperReceiverCompany` 65 067 / 36 054,
  `d_CustomerCompany` 10 938 / 5 938, `d_SetupPacket` 12 882 / 4 531, `d_Trailer` 6 906 / 4 706, `d_DatDriver` 1 502 / 1 332, `d_CacheLoadIndex` 67 917 / 38 656 (не переносится, 2026-11-16),
  `d_ActualCompany` 150 / 52, `d_Driver` 298 / 147, `d_Truck` 330 / 149, `d_Warehouse` 51 / 17, `d_Yard` 14 / 5, `d_SetupPacketFactoringCompany` 188 (все).
- **Активность 7 компаний** (события за 6 мес / создано грузов): TORPEDO 517 979 / 2 701, Baltic 24 561 / 1 478, DDM 15 568 / 272, BEST SOURCE 120 / 10,
  LEVSKI 8 / 4, UA LOGISTICS 2 / 1, BEST AMERICAN 1 / 0. Две последние фактически неактивны, все их пользователи blocked/deleted — переносятся данные без пользователей.
- **Пользователи, правило «вход за 6 месяцев» не годится**: `autocall_reference.dbo.Session` пишется только сайтом (User-Agent браузера), входы App
  там не отражены. У TORPEDO пользователь `billing` (6 334 правки грузов за полгода) и у Baltic `Vlad` (94) по Session «не входили» и выпали бы.
  **Решено 2026-11-13**: признак входа = `Users.LastModifiedDate >= 12 мес` (окно год, у компаний 6 месяцев) (обновляется при работе из App: у `billing` без веб-сессий — 2026-11-06,
  у всех кандидатов заполнен `AppVersion`) **или** `Session.LastActivity`. Кандидатов (`IsDeleted = 0`, `VerifyId = 2`, роль) 19, с входом за год 17:
  выпадают `Nina` DDM (2023) и один из TORPEDO; за 12 месяцев событий у 8 компаний против 7 за 6 — окно компаний не трогаем. Дублей отображаемых имён нет, пустых `Users.Name` нет.
- Системный `Support` (Admin, компания вне активных) правит грузы всех компаний — в V3 его роль выполняет штатный Admin из Seed.

## Пробный перенос на хосте — 2026-11-18 (проверено через MCP `db-readonly`)

Пользователь создал `autodispatch` на `db.myautocall.net` (compat 150, `Latin1_General_100_CI_AI_SC_UTF8`), применил миграции
`20261113085341_Init` и `20261118085359_Dispatch` и прогнал скрипт на данных 2026-11-18. Это база для проверки этапа 7 ([[plan]] «Решить»)
и репетиция окна переключения. Логин `ClaudeReadonly` читает `autodispatch`, `autodispatch_log` — нет.

- **Количество строк совпадает с `autocall` по компаниям `autodispatch.Company`**: `Load` 89 568, `DatCompany` 24 504, `ShipperReceiverCompany` 36 096,
  `CustomerCompany` 5 938, `SetupPacket` 4 532, `Trailer` 4 706, `DatDriver` 1 332, `Driver` 147, `Truck` 149, `DispatchCompany` 52, `Warehouse` 17, `Yard` 5.
  Остальное: `Event` 10 515 680, `HistoryObject` 3 938 126, `HistoryLocationLoad` 6 573 359, `HistoryLocationTrailer` 3 556 313,
  `HistoryLocationDatDriver` 166 478, `SetupPacketContact` 20 342, `SetupPacketInsuranceAgency` 13 172, `UserSetting` 201.
- **Компании и пользователи**: 8 компаний (7 активных + системная), 19 пользователей (17 перенесённых + System и Admin из Seed), у всех есть роли,
  у всех 17 есть настройки. UA LOGISTICS — без пользователей (решение выше). Грузов: BEST AMERICAN 51 349 (последний 2025-08-27), TORPEDO 20 392,
  Baltic 11 503, DDM 3 632, UA LOGISTICS 2 092, LEVSKI 590, BEST SOURCE 10.
- **FK**: все включены и доверенные (`is_disabled = 0`, `is_not_trusted = 0`) — блок 6 прошёл.
- **Снимок**: последнее событие 2026-11-18 10:13 UTC. V1 продолжает работать — через несколько часов в `autocall` уже 144 новых события
  активных компаний и 8 изменённых грузов. Перед сверкой этапа 7 — догон (решено 2026-11-18, «Догон»).
- Осталась служебная `dbo._MigrateHistoryKeep` (3 938 126 Id) — нужна для возобновления блоков 3–4; удалить после переключения (этап 8).
- Файлы не синхронизированы — переносятся FileZilla (решено 2026-11-19), «Файлы».
