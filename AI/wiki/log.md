# Wiki Log

## [2026-11-11] ingest | старт wiki AutoDispatch V3

Создана база знаний нового репозитория по итогам анализа V1 (`D:\Develop\AutoCall`) и AutoCall V3 (`D:\Develop\AutoCallV3\Repo`).
Страницы: [[plan]] (этапы, оценка, решения), [[v1-inventory]] (что переносим), [[protocol]] (конверт `EventRequest`, reflection,
`TypeNameHandling`, long-polling), [[data-migration]] (замеры боевой БД и файлов, блоки скрипта), [[deploy]] (хост, контейнер, volume).
Решения пользователя 2026-11-11: переносить 7 компаний с событиями за 6 месяцев, `d_Event` для них переносить, `d_Message`
и `ChatService` не переносить, места под 147.5 ГБ файлов на хосте хватает. Установлено: `Microsoft.ReportViewer` к dispatch
не относится (`Web/Reports/*.aspx` AutoCall и `SimilarLoadsDialog` лоадборда).

## [2026-11-11] decision | решения этапа 0

Пользователь: ключи БД остаются Guid; поддомен `dispatch.myautocall.net`; свои БД `autodispatch` + `autodispatch_log`
на `db.myautocall.net`; своя Identity, переносятся только роли AutoDispatch (Agent, Warehouse, Dispatcher, Sales, Accounting,
Owner, Admin). Обновлены [[plan]] (таблица «Решить», этап 0 выполнен), [[deploy]], [[data-migration]], `CLAUDE.md`.

## [2026-11-11] build | этап 1 — скелет AutoDispatch Web

`Sources/Web` скопирован из AutoCall V3 (`AutoCall.Web.*` → `AutoDispatch.Web.*`), вырезаны Pattern/PreparedPattern/RecordFilter/
Email/DatSoap/Proxy/Settings/CallReport/Vodia и метрики AutoCall; `RoleEnum` = 7 ролей AutoDispatch; `UserSetting` оставлен для карты.
Созданы `Deploy/AutoDispatch.Web`, `Deploy/nginx/dispatch.myautocall.net.conf`, `server-setup.txt`, `Scripts/publish-autodispatch-web.ps1`,
`Scripts/commands.txt`, `DataBase/create autodispatch*.sql`, `create log indexes.sql`. Локальные БД `autodispatch_local` и
`autodispatch_log_local` созданы в SQL Express. Проверено: build, `/Test`, логин-страница, таблица `Log`, офлайн-тесты.
Ждёт пользователя: миграции `Init` (`AdDbContext`, `AdLogDbContext`), сборка фронта (Node), первая публикация. Страница [[web]].

## [2026-11-12] build | блок 0 переноса — компании и пользователи

Написан `DataBase/migrate from autocall dispatch.sql` (только блок 0): активные компании по `d_Event`, пользователи с ролями AutoDispatch и входом за 6 месяцев, все роли, постоянные таблицы маппинга `_MigrateCompany`/`_MigrateUser`. На боевой БД не прогонялся (нет доступа из сессии). [[data-migration]] дополнена.

## [2026-11-13] deploy | первая публикация AutoDispatch Web

`dispatch.myautocall.net` поднят: БД, nginx, certbot, контейнер `2026.11.13-2`, метрика CPU в cron веб-хоста. В [[deploy]] добавлен раздел
«Первая публикация» с граблями (`AllowedHosts` из V3, nvm под другим пользователем, фактическое место `metric_cpu.sh`). Обновлены
`Deploy/server-setup.txt` и шапка `Deploy/metric_cpu.sh`.

## [2026-11-13] decision | этап 2: Guid для Identity, UserVerify → IsDeleted, Users.Name → UserName

Решения пользователя записаны в [[plan]] («Решить»): ключи пользователей и компаний — Guid со старыми Id (контракт несёт Guid, маппинг не нужен);
`UserVerify` не переносится — статус = `IsDeleted`, как в V3, проверка на `Request` — этап 4; отображаемое имя — `UserName`.
Скелет [[web]] переведён на `IdentityUser<Guid>` (47 файлов, сборка и 8 офлайн-тестов ок, 3 HTTP-теста ждут сервер),
`DataBase/migrate from autocall dispatch.sql` блок 0 переписан без таблиц маппинга, [[data-migration]] обновлена.
Миграцию `Init` пересоздаёт пользователь. Открыто для этапа 2: `DbGeography` на Linux, справочники `City/State/Country`. Префикс классов `Ac` → `Ad` (AutoDispatch) переименован в коде и wiki.

## [2026-11-13] decision | этап 2: геоданные и справочники

Записано в [[plan]] («Решить»): `geography` → `Latitude/Longitude decimal(9,6)` (как в V3; радиус в `LoadHistory2` — гаверсинус в сыром SQL,
автокомплит — `PlaceService`/Safer); таблиц `City/State/Country` нет, `State`/`Country` — статический класс в коде с прежними Id для
`d_SetupPacket*`. Вопросов, влияющих на схему этапа 2, не осталось. Префикс классов `Ac` → `Ad` сделан в коде и wiki.

## [2026-11-13] ingest | этап 2: 28 сущностей dispatch перенесены в AutoDispatch.Web.Data

Новая страница [[data-model]]. Источник — V1 `Entities/Dispatch`, `Entities/Base`, `Mappings/Dispatch` (2084 строки). Перенесены как есть с
решениями дня: таблицы без `d_`, `ActualCompany` → `DispatchCompany` (+ `ActualCompanyId` → `DispatchCompanyId`), `geography` → decimal-пары,
без FK на IdentityUsers и State/Country, все FK NoAction, nvarchar как в V1. `DispatchMap` подключён в `AdDbContext` и `LinqToDbContext`,
тест `07_DispatchModel` (EF-модель без БД, пары навигаций, колонки LinqToDB) — 3 теста проходят. Обновлены [[plan]], [[data-migration]], index.
Дальше: миграция `Dispatch` (пользователь), публикация, блоки 1–5 скрипта переноса.

## [2026-11-13] deploy | публикация с миграцией Dispatch

Контейнер `autodispatch.web:6292491`: `Migrating AdDbContext` → `Seeding database` → старт, `/Test` ok. 28 таблиц dispatch созданы на проде.
EF предупреждал о decimal без типа (`DefectRepair.Cost`, `Load.CarrierViewTracking/LineHaul/DatRate`) — в миграции и так `decimal(18,2)`,
в сущностях тип задан явно, снапшот не меняется, новая миграция не нужна.

## [2026-11-13] ingest | блоки 1–6 скрипта переноса

`DataBase/migrate from autocall dispatch.sql` дописан: блоки 1–2 (объекты, грузы, история положений — списки колонок сгенерированы из миграции
`Dispatch`, переименования `ActualCompanyId`/geography подставлены), 3–4 (`HistoryObject`/`Event` пакетами, возобновляемо, `_MigrateHistoryKeep`),
5 (список каталогов файлов), 6 (включение FK с проверкой). На боевой БД не прогонялся. [[data-migration]] обновлена.

## [2026-11-13] query | проверка переноса на боевой БД через db-readonly

MCP `db-readonly` подключён к репозиторию (`.mcp.json`, `AI/mcp/db-readonly`, `.env` в gitignore); запросы дольше 15 с — через `sqlcmd` тем же логином.
Сверены колонки `d_*` ↔ `autodispatch`, FK активных компаний (3 висячие ссылки — блок 6 обнуляет), замеры, активность компаний, кандидаты-пользователи.
Решения в [[plan]]: признак входа = `Users.LastModifiedDate` или `Session` (16 пользователей), все строки dispatch — `varchar`. [[data-migration]], [[data-model]] обновлены.

## [2026-11-13] query | collation и перенос

Прогон блока 2 упал на `CacheLoadIndex.City` (`Québec…`): `autodispatch` в UTF-8, `varchar(N)` там в байтах. Скан строк `d_*`: вне ASCII — массово,
вне Latin-1 — 52 строки мусора. Вопрос collation записан в [[plan]] как открытый (рекомендация — `SQL_Latin1_General_CP1_CI_AS`, как у `autocall`),
решить до боевого прогона переноса; этап 3 от него не зависит. Также исправлен скрипт: `#active` создаётся один раз в шапке.

## [2026-11-13] ingest | этап 3 — серверная логика dispatch

Перенесён BLL V1 в `AutoDispatch.Web.Logic` (~11 тыс. строк): `DispatchService` 9 partial-файлов и `IDispatchService` (74 метода, без чата и
`ReportSimilarLoads` — решено не портировать), 15 сервисов, конвертеры + `DispatchMappingProfile`, `WebServices` (CarrierView, Bnsf, Safer, Bandwidth,
OpenAI), `Utils` (PDF, письма), хелперы, общий контракт `Sources/Shared/AutoDispatch.Dtos` с `Common/` из `AutoCall.Common`. В Server: профиль в
`Program.cs`, 4 `BackgroundService` вместо Quartz (список снят с `JobScheduler.cs`), `Resources/` из V1, каталоги `files/_recycle`, `files/_temp`,
новые ключи `Secrets` в примерах конфигов. `AdUser.Signature` добавлена (миграция — пользователь). Тест `08_DispatchLogic` (8) проходит, решение собирается.
Не реализовано: `ReportService.RtfToPdf` (Telerik, открыто). Новая страница [[web-logic]], [[plan]] — статус этапа 3 и строки «Решить»
(ReportSimilarLoads, iTextSharp LGPL, AdUser.Signature, PDF для OpenAI, кэш геокодинга, Telerik, Quartz).

## [2026-11-16] decision | RTF→PDF и iTextSharp по образцу Safer
RTF→PDF: Telerik Document Processing .NET Standard (`Telerik.Documents.Flow` + `Flow.FormatProviders.Pdf` 2022.1.217, локальный NuGet-источник
как в `D:\Develop\Safer\Source\Libraries\Telerik`) — установленные WPF DLL R1 2022 ссылаются на `PresentationCore`, на Linux не годятся; пакеты Flow
на машине отсутствуют, ждём от пользователя. iTextSharp: `iTextSharp.LGPLv2.Core` как в Safer, оставлена последняя бесплатная 3.8.7. [[plan]], [[web-logic]].

## [2026-11-16] code | RTF→PDF на Telerik Document Processing .NET Standard
Пакеты Flow + Flow.FormatProviders.Pdf 2022.1.217 (аккаунт Telerik, UI for WPF 2022.1.222) и Core/Fixed/Zip из Safer — в `Sources/Web/Libraries/Telerik`,
`Sources/Web/nuget.config`. `TelerikPdfHelper` (Logic): шрифты из `Resources/Fonts` (скопированы из Windows: Calibri ×4, Arial, Courier New, Symbol,
Wingdings; Brush Script MT уже был), PNG → JPEG через ImageSharp. Тест `Test09_RtfToPdf` на 3 шаблонах проходит на Windows; в Linux-контейнере не проверен.
Уточнено: в Safer RTF→PDF нет (Razor → DinkToPdf), оттуда взят только локальный источник пакетов. Найдено: Release-сборка Logic падает без лицензии
ImageSharp 4.x (проверка в `SixLabors.ImageSharp.targets`, в Debug пропускается) — publish не пройдёт. [[plan]], [[web-logic]].

## [2026-11-16] code | ImageSharp → SkiaSharp, шрифты Microsoft заменены на OFL
Проверена реализация `TelerikPdfHelper` (RTF→PDF): по PDF через PdfPig шаблоны setup packet реально используют Calibri (regular/bold/italic),
маркеры списков Arial «•», Courier New «o», Wingdings «▪», Symbol «•» и Brush Script MT — карта шрифтов верна, Times New Roman/Cambria не запрашиваются.
ImageSharp 4.x (ключ при Release) заменён на SkiaSharp 4.154.0 (как в Safer, уже был транзитивно) — `ImageHelper`, `JpegImageConverter`;
Release-сборка решения проходит. Шрифты Microsoft убраны из `Resources/Fonts`, вместо них Carlito ×4, Liberation Sans/Mono (+ `OFL-*.txt`);
Wingdings — `AppSettings.HostFontsPath` = `/files/_fonts` на хосте, иначе пустой маркер 3-го уровня. `Test09_RtfToPdf` ждёт Carlito, 11 тестов проходят.
[[plan]] (строки «ImageSharp», «Шрифты в репозитории», «Telerik Documents»), [[web-logic]], [[deploy]].

## [2026-11-16] code | шрифт подписи — DancingScript-Bold из Safer
`BRUSHSCI.TTF` (Brush Script MT, Monotype) заменён на `DancingScript-Bold.ttf` (OFL), которым подписывает документы Safer: W9 (`ReportService`),
confirmation (`DispatchPdfGenerator`), «Brush Script MT» в RTF-шаблонах (`TelerikPdfHelper`). В `Resources/Fonts` теперь только OFL-шрифты. [[plan]], [[web-logic]].

## [2026-11-16] verify | PDF в Linux-контейнере
`AutoDispatch.Web.Test` опубликован под linux-x64 и прогнан в `mcr.microsoft.com/dotnet/sdk:10.0` на `ububuilder` (одноразовый контейнер, удалён).
Найдено и исправлено: (1) параллельные `RtfToPdf` рушат статический `FontsRepository` Telerik — экспорт под `lock`; (2) managed SkiaSharp 4.154.0
не принимал `libSkiaSharp.so` 4.150.1 от PDFtoImage — явный `SkiaSharp.NativeAssets.Linux.NoDependencies` 4.154.0 (как пин в Safer).
После этого 12/12 тестов (RTF→PDF трёх шаблонов, PDF→PNG через pdfium, превью SkiaSharp) проходят; PNG страницы визуально верный (Carlito, маркеры).
`ldd` на `aspnet:10.0` — зависимостей не хватает нет. [[plan]], [[web-logic]].

## [2026-11-16] decision | CacheLoadIndex не переносится
Скан строковых колонок `d_*` в `autocall` (не-ASCII и переполнение в байтах UTF-8): переполнение только в `d_CacheLoadIndex.Company`/`City` (61 строка) из-за
`SUBSTRING(…,1,16)`; в остальных 40 колонках не-ASCII (тире, апострофы, `Ö`, кириллица в именах файлов) влезает. Таблица была кэшем автокомплита
`SearchLoads`, читал её только он. Убраны сущность, `DispatchMap`, тест (27 типов), `LoadIndexCacheService`, вызовы в `DispatchService.Save`,
`HistoryCleanupBackgroundService`, блок 2 скрипта. `SearchLoads` на этапе 4 — прямой запрос по `Load`. Рекомендация по collation пересмотрена: оставить UTF-8. [[plan]], [[data-model]], [[data-migration]], [[web-logic]].

## [2026-11-17] implement | Этап 4: Api/Dispatch Request/Response
`ApiDispatchController` (Request, Response, RequestZip, ResponseZip), `DispatchRequestHandlers` (таблица `Name → handler` из `IDispatchService`,
Expression-делегаты, роли по `MinAccess`), `DispatchPollRegistry` (отмена предыдущего long-polling пользователя), whitelist `$type` в `MscorlibBinder`,
проверка `IsDeleted` на каждом запросе. Тест `09_DispatchApi` (3 теста) проходит против локального сервера с миграциями `Init/Dispatch/Alter_Dispatch`.
Открыто и вынесено в «Решить»: маршруты остальных эндпоинтов App (старые URL V1 vs маршруты V3 — противоречие плана и критерия этапа),
состав ответа логина (`roles`/`hasBnsfRailway`/`customStatuses` из OAuth V1 против `SessionDto`). Мёртвые вызовы клиента V1 без сервера: `api/DatCompany/SendSetupPocket`, `Api/Account/Check`. [[plan]], [[protocol]].

## [2026-11-17] implement | Этап 4: остальные эндпоинты App, SessionDto
Решения пользователя: маршруты V3 (App адаптируется на этапе 6), `SessionDto` расширен (`HasBnsfRailway`, `CustomStatuses`). Сделано:
`ApiDispatchHelpersController` (SearchLoads, SearchCustomers, PlaceAutocomplete, PlaceDetails, Distance, ExtractLoadFromPdf/2), `ApiDatCompanyController`,
`ApiActualCompanyController`, `ApiCensusController`, `ApiSetupPacketController`, `DispatchService.SearchLoadsAsync` (без `CacheLoadIndex`, компания через
`ShipperReceiverCompany`), статика `/Temp`. Найдено: camelCase `JsonExtension` переписывает ключи словарей — `Api/DatCompany/Search` сериализуется без него.
`09_DispatchApi` — 4 теста проходят (Distance локально 400: нет `GoogleMap:Api`). Таблица эндпоинтов — [[protocol]]; статус этапа — [[plan]].

## [2026-11-17] decision | Этап 5 разбит: публичный сайт без SetupPacket, SetupPacket — этап 6 на daisyUI + Stimulus
Решение пользователя: старую knockout-реализацию SetupPacket не тянуть, переписать сразу на daisyUI + Stimulus отдельным этапом 6 (до App).
Этапы 6–8 → 7–9 (`plan`, ссылки в `protocol`, `web`). Сверка этапа 5 с кодом V1 добавила в «Решить»: `Dispatch/Dispatcher` (веб-борд на карте,
~4 800 строк knockout, ссылок нет — рекомендация не переносить), карты для App (Bearer + `?t=` V1 против `/Map?r=` V3, `SelectLocation` парсит HTML,
EO.WebBrowser → WebView2 на этапе 7), публичные URL как в V1 + редирект с `myautocall.net` на этапе 8. [[plan]].

## [2026-11-17] decision | Этап 5: `Dispatch/Dispatcher` не переносится, карты App — по схеме `/Map` V3
`RouteLocation`/`RouteLocation2` заменяет готовый `/Map`; `SelectLocation` и `OrderStops` — новые страницы с токеном `r`, результат в App через `postMessage` WebView2 (этап 7). [[plan]].

## [2026-11-17] implement | Этап 5: Confirmation и карты для App
`ConfirmationController` (`/Confirmation/?LoadId=`, POST htmx, `Download/{id}`) + `Views/Shared/_PublicLayout`; `Map/SelectLocation` и `Map/OrderStops`
(`MapService`: `CreateSelectLocationLink`, `CreateOrderStopsLink`/`ParseOrderStopsLink`, `GetLocationAsync`, `GetOrderStopsAsync`, `GetStopsRouteAsync`;
`Api/Maps/SelectLocationLink|OrderStopsLink`; `select_location_controller.ts`, `order_stops_controller.ts`, `map_common.ts`). Найдено: `Expenses_DtoToVm`
терял Gains/Expenses после whitelist `$type` этапа 4 — исправлено, тест `08.Test10`. Тесты `10_PublicSite` (3) проходят против локального сервера с тестовыми
данными (компания, карриер, трейлер, 2 груза). [[public-site]], [[plan]], [[protocol]].

## [2026-11-17] implement | Этап 6: SetupPacket (CarrierRegistration) на daisyUI + Stimulus
`CarrierRegistrationController` (Index/View/Edit, Step00–14, Prev01–14, DownloadFileMC/COI), `PrintController`, модели шагов в Logic + маппинг,
`SetupPacketService.SaveStepFileAsync`, views 9 включённых шагов и партиалы, Stimulus `copy_fields`/`toggle`/`mask`/`w9`, шрифт подписи.
Отступления: выключенные шаги 3, 8–12 и views версии 1 не перенесены (вынесены в «Решить»), packet без карточки FMCSA создаётся без
предзаполнения. Тесты `11_SetupPacket` (2) проходят; попутно `09.Test03` — id события из конверта. Safer в этот день отдавал 502
(`02_Places`, `09.Test04` падали по внешней причине). [[setup-packet]], [[plan]].

## [2026-11-17] decision | Отступления этапа 6 приняты
Пользователь: выключенные шаги 3, 8–12 и views версии 1 не переносить; packet без карточки FMCSA создаётся без предзаполнения — оставить. [[plan]], [[setup-packet]].

## [2026-11-17] decision | Настройки пользователя App
Пользователь: перенести текущие настройки, разделить по секциям как в V3; `Settings.Binary` не переносить — только свойства dispatch.
Найдено при разборе этапа 7: App V1 хранил настройки через WCF `svc/SettingsService` (в инвентаре пропущено). Классификация 16 секций по коду V1,
шаг 0.5 блока 0 `migrate from autocall dispatch.sql` (проверен select'ом на `autocall`: 17 пользователей, 201 строка, JSON валиден).
Открыто: дефолты колонок/фильтров компании (`Company.DefaultColumnSettings/DefaultFilterSettings`, заполнено у 1 из 7). [[user-settings]], [[plan]],
[[data-migration]], [[protocol]], [[v1-inventory]].

## [2026-11-17] decision | Дефолты колонок и фильтров компании не переносятся
Пользователь: `Company.DefaultColumnSettings/DefaultFilterSettings` V1 не переносить — новые пользователи получают дефолты кода App. [[user-settings]], [[plan]].

## [2026-11-17] decision | Telerik WPF в App — R1 2022 WPF60, как в V3
Решение пользователя: не «текущие пакеты», а установленный R1 2022 `Binaries/WPF60` (2022.1.222) по `HintPath`. Сверка 26 DLL V1 (2021.1.223):
19 есть с теми же именами, 7 (Documents, FormatProviders.*, RichTextBoxUI) слиты в `Telerik.Windows.Controls.RichTextBox.dll` с теми же namespace. [[plan]].

## [2026-11-18] decision | DI и AutoMapper в App — как в AutoCall V3
Решение пользователя: MS DI с регистрацией конкретных классов без интерфейсов, все регистрации при старте; AutoMapper 12 только для
автоматических маппингов; конвертеры V1 — статические `XConverter.ToVm/ToDto` (F12 ведёт в код), без reflection. Отступление от V3 —
`App.Services` в UI (~60 мест: диалоги V1 создаются через `new`). Отвергнут фасад `ServiceLocator` + прослойка `TypeConverter`. [[plan]] «Решить».

## [2026-11-18] refactor | Сервер: конвертеры dispatch — статические классы, DispatchMappingProfile без reflection
По решению пользователя правится только `DispatchMappingProfile`: ~30 конвертеров `Mapping/Dispatch` → `XConverter.ToModel/ToDto`,
`BaseConverter.Fill*`, `ObjectConverter` для обобщённых методов `DispatchService`, `DispatchCrudService.ToDto/ToModel`; около 100 мест
`Mapper.Map<…>` → вызов конвертера. Сборка без ошибок, офлайн-тесты 27/27 (новый `Test11_ObjectConverterByType`); 12 HTTP-тестов
ждут запущенного сервера (миграции). [[web-logic]], [[plan]].

## [2026-11-18] query | Сканер TWAIN в App — использование по боевой БД
Схемы трейлеров сканировала одна активная компания (BEST AMERICAN): 2 454 схемы, 2020–2024, последняя 2024-09-01, после — ни одной.
`ScanEmail` у 2 пользователей. Сканы документов груза не отличить от загрузки. Вопрос открыт в [[plan]] «Решить» («Сканер TWAIN в App»).

## [2026-11-18] decision | Сканер TWAIN в App — переносится как есть
Решение пользователя: проверить использование у клиентов нельзя, сканер переносится как есть (TwainDotNet). Если под net10 или со сканером
клиента не заработает — переделать `ScannerDialog` на NTwain. [[plan]] «Решить», этап 7.

## [2026-11-18] decision | Сканер: ScanFileHelper.FindFile/RenameTempFile — закомментированными
Решение пользователя: мёртвый код `FindFile` и `RenameTempFile` и вызов в `DispatchActions` переносятся закомментированными с пометкой;
`DeleteOldTempFiles` остаётся. [[plan]] «Решить» — «Сканер TWAIN в App».

## [2026-11-18] lint | Предел загрузки файлов закрыт по коду
App V1 ограничивает файл 20 МБ (`FileSizeHelper.Check20MBSize`), эндпоинты App на сервере с `DisableRequestSizeLimit`, nginx `100m` — достаточно.
Пометка «уточнить» снята в [[deploy]] и [[web]].

## [2026-11-18] decision | Перенос: Company — все активные компании, в том числе без пользователей
Блок 6 скрипта переноса падал на `FK_Truck_Company_CompanyId`: UA LOGISTICS INC (`9B33CE4A…`) в `#active` (2 события за 6 мес), но без пользователей
allowed, поэтому не попала в `#company`, а её Truck/Driver/Trailer/Load перенеслись. Решение пользователя: переносить компанию без пользователей —
шаг 0.3 берёт `Company` по `#active`. [[data-migration]]

## [2026-11-18] decision | Критерий этапа 7 — проверка на хосте (вариант Б)
Решение пользователя: проверять на `autodispatch` на `db.myautocall.net`, куда перенесены данные 2026-11-18. Проверено через MCP: доступ есть,
количество строк 12 основных таблиц совпадает с `autocall`, FK доверенные, 17 пользователей с ролями и настройками. V1 продолжает работать
(снимок 10:13 UTC). [[plan]] «Решить», [[data-migration]] «Пробный перенос на хосте».

## [2026-11-18] decision | Догон переноса перед сверкой этапа 7; скрипт под догон, файлы
Решение пользователя: перед сверкой догнать перенос; файлы не синхронизированы. Скрипт `migrate from autocall dispatch.sql` поправлен под повторный
запуск: окно `#active` зафиксировано с 2026-05-18 (иначе UA LOGISTICS выпала бы 2026-12-08), блок 0 не удаляет `Company` (FK данных после блока 6
не дали бы удалить) и чистит Identity-claims/logins/tokens, блок 3 дополняет `_MigrateHistoryKeep` и докачивает пропущенные снимки ниже `max(Id)`,
итог блока 3 выводит `maxId`, шаг удаления записей нового сервера (закомментирован), комментарий блоков 1–5 «не прогонялись» заменён.
Блок 5 брал только Load/DatCompany/SetupPacket — теперь все сущности с каталогами (Driver, Truck, Trailer, Defect, DefectRepair, DispatchCompany),
из `autodispatch`, Guid в нижнем регистре. Новый `Scripts/sync-dispatch-files.ps1` (Full пачками с возобновлением, Diff с `-DeleteExtra`).
Правки скрипта и синхронизация не выполнялись. [[data-migration]] «Догон», «Файлы»; [[plan]] этап 7.

## [2026-11-18] update | sync-dispatch-files.ps1 — параметры -Tar/-Ssh
На сервере V1 нет `tar` (Server 2016 или старше). Добавлены пути к портативным bsdtar и Win32-OpenSSH; прогон с заглушкой ssh локально:
каталог `AAAA…` на диске уходит в архив как `aaaa…`, строки-заголовки `dirs.txt` отбрасываются, повторный запуск пропускает залитые пачки. [[data-migration]] «Файлы».

## [2026-11-19] decision | Документы — весь E:\Files через FileZilla
Решение пользователя: документы переносятся целиком FileZilla (подключения есть), а не скриптом по списку — на сервере V1 нет `tar`/`ssh`.
Хост: свободно 765 ГБ из 878, в `/home/autodispatch/files` пока только `_recycle`, `_temp`. После заливки — каталоги в нижний регистр (команда в
[[data-migration]] «Файлы»), досинк — `robocopy /MAXAGE` + FileZilla. `sync-dispatch-files.ps1` помечен «не используется». Обновлены
[[data-migration]], [[deploy]], [[plan]] («Решить»), `Deploy/server-setup.txt`, хаб.

## [2026-11-19] update | Документы: FileZilla в /home/safer/temp, затем copy-dispatch-files.sh
Уточнение пользователя: FileZilla кладёт весь `E:\Files` в `/home/safer/temp`, оттуда — в `/home/autodispatch/files`. Новый `Scripts/copy-dispatch-files.sh`
(на хосте под root): rsync всех каталогов-Guid, имена в нижнем регистре, root 755/644, повтор докопирует только новое (досинк), `--check dirs.txt`
(блок 5) — список отсутствующих. Проверен на хосте на тестовых каталогах в `/tmp` (регистр, права 600 → 644, пробелы в именах, дельта), тест удалён.
Хост: `temp` и `files` на одном `/dev/md2`, свободно 765 ГБ — две копии по 255 ГБ помещаются; `temp` никто не чистит. `temp` удалить после
переключения. Ручная команда `mv` в нижний регистр в [[data-migration]] заменена скриптом; обновлены [[plan]], [[deploy]], `Deploy/server-setup.txt`, хаб.

## [2026-11-19] decision | Софтфоны в App — переносятся AutoPhone и AutoPhone v.2, мёртвый код — закомментированным
Звонок по клику — часть dispatch-диалогов (колонка Phone бордов, справочники, карточка карриера, контакты груза/карриера/брокера), шёл через
софтфон модуля AutoCall. Решение пользователя: перенести те, что есть в AutoCall V3 — AutoPhone (MicroSIP), AutoPhone v.2 (`AutoPhoneV2`, Abto),
None, и окно Settings только с вкладкой Call Services. Сервер: `AdUser.SipLogin/SipPassword` + `SessionDto` (миграция — пользователь); скрипт
переноса — SIP в шаге 0.4, секция `CallServiceSettings` в 0.5 (13 из 17 пользователей, JSON проверен на боевой). Мёртвый код V1 —
`EditBaseLoadControl.Phone_OnMouseUp`, `PhoneControl`, DAT rate (`GetHybridRate` на сервере V1 всегда `DISABLED`) — закомментированным с пометкой.
[[plan]] «Решить» — «Софтфоны в App», [[user-settings]], [[data-migration]].

## [2026-11-19] ingest | Этап 7 — клиент AutoDispatch App перенесён (код)
`Sources/App/AutoDispatch.sln` (.NET 10, x86): AutoCall.Common, AutoDispatch.Data/Logic/Logic.Contracts, AutoPhoneV2, AutoCall.WPF (`AssemblyName = AutoDispatch`).
Unity → MS DI без интерфейсов, AutoMapper — только автоматические пары, остальное статические конвертеры; data-сервисы на `BaseApi` V3, один вход
`Api/Account/SignIn`; `SettingsService` по секциям (сервер `ApiSettingsController` + `UserSettingService.GetAllJsonAsync/SetJsonAsync`); Serilog +
`ServerLogSink`; карты — WebView2; софтфоны MicroSIP/Abto; ClickOnce x86 + `Scripts/publish-autodispatch-app.ps1`. Данные модуля AutoCall,
которыми пользовался dispatch, заменены (коды оборудования и зоны штатов — статические таблицы с `autocall`, поиск городов — Places).
Мёртвый код V1 закомментирован с пометкой. Сборка 0 ошибок, App до входа, AutoMapper и `SettingsService` проверены; вход ждёт миграции
`AdUser.SipLogin/SipPassword`. Новая страница [[app]]; обновлены [[plan]], [[user-settings]], [[protocol]], [[deploy]], [[index]].

## [2026-11-19] fix | New Driver Application Package.pdf — назначение и адрес
Исправлено описание в [[deploy]]: PDF — бланк для нового водителя по ссылке в справочнике Drivers App, а не вложение писем setup packet.
Адрес в `DriversDialog` — `{WebUrl}Download/…` вместо `//Download` V1 (Kestrel с `RequestPath /Download` его не отдаёт). [[app]].

## [2026-11-19] decision | App: сертификат ClickOnce из V3, проекты не переименовываются
Решение пользователя: `AutoCall.Common` и `AutoCall.WPF` остаются с именами V1; подпись ClickOnce — сертификатом AutoCall V3
(`AutoCall.Publish_3_TemporaryKey.pfx`, `CN=AutoCall`, в `.gitignore`), отпечаток записан в `ClickOnceProfile.pubxml`; пробный `msbuild /t:Publish`
подписал манифест. Папка `Resources/phone` совпадает с V1/V3 и вся относится к двум софтфонам — не менялась. [[deploy]], [[app]], [[plan]].

## [2026-11-19] fix | App: иконки RichTextEditor под Telerik R1 2022
`XamlParseException` при создании `RichTextEditor` — `images/msoffice/16/new.png` не найден: в WPF60 R1 2022 ресурсы бывшего `RichTextBoxUI` лежат
в `Telerik.Windows.Controls.RichTextBox.dll` с префиксом `RichTextBoxUI/`. Пути `IconSources` исправлены, все 185 иконок есть во всех трёх темах. [[app]].
Стартовые проекты: в `AutoDispatch.sln` и `AutoDispatch.Web.sln` первыми стоят `AutoCall.WPF` и `AutoDispatch.Web.Server`.

## [2026-11-19] ingest | Локальная копия одной компании для проверки App
`DataBase/copy company to local.sql`: компания пользователя `@email` из пробного `autodispatch` (linked server, `OPENQUERY`) в `autodispatch_local`,
пароль от локального admin, повторный запуск заменяет копию. Синтаксис проверен `parseonly`, фильтры — через MCP на LEVSKI INC; сам скрипт не запускался
(чтение linked server из сессии Claude запрещено). [[data-migration]] «Локальная копия компании».

## [2026-11-19] decision | локальная копия по умолчанию — тестовый пользователь Anton Gmail (DDM Logistics)

`copy company to local.sql`: `@email` по умолчанию сменён на тестового пользователя (Owner DDM Logistics); объёмы DDM записаны в [[data-migration]].

## [2026-11-19] fix | copy company to local.sql — конфликт collation

`#rcol` создавалась в collation сервера (`SQL_Latin1_General_CP1_CI_AS`), `autodispatch_local` — `Latin1_General_100_CI_AI_SC_UTF8`; колонки временной таблицы теперь `collate database_default`.

## [2026-11-20] fix | App: XamlParseException OnWindowLoaded при запуске

`MainWindow.xaml` ссылался на удалённые с модулем AutoCall `OnWindowLoaded` (горячие клавиши) и `Window_Activated` (подсветка иконки) — атрибуты убраны. Корневые события всех XAML проверены скриптом, других висячих нет; App собирается. [[app]]

## [2026-11-20] decision | кэш адресов геокодинга в БД (GeocodeAddress) + перенос из Cache V1

App висел на Loading: LoadLoads DDM (~3 500 активных грузов, 3 173 в Canceled1, ~2 200 точек) по одному запрашивал адреса у Safer (~160 мс), кэш в памяти обнулялся перезапуском, 100 с клиента не хватало; Safer часть точек отдаёт 500 (дубль ключа ResultGoogle/QueryLatLngGoogle на его стороне). Решение 2026-11-13 пересмотрено для адресов: таблица `GeocodeAddress`, `GeocodeService` — память → таблица → Safer по 8 параллельно, одинаковые точки одним вызовом; блок 7 скрипта переноса — адреса из `Cache` (формат ключа проверен на данных, UTF-16 → UTF-8 без потерь проверено локально). Web собирается; миграция — пользователь; блок 7 не прогонялся. [[plan]], [[data-migration]], [[data-model]], [[web-logic]]

## [2026-11-20] fix | проверка App под DDM: создание груза, статусы, инвойс

Прогон App через UI Automation (локальная копия DDM). Создан груз 9086 (Carrier, Chicago → Dallas, confirmation загружен в files/{EntityId}), назначен водитель. Найдено и исправлено: (1) App — нет пары AutoMapper `LocationDto ↔ LocationViewModel`, из-за неё молча не работали подсказки Origin/Destination окна груза (`QueryLoadDto → QueryLoadViewModel`) и поиск Carrier History (`CarrierHistoryViewModel → RequestHistory2Dto`); остальные пары проверены прогоном всех TypeMap. (2) Web — `_modifyLocationAsync` принимал `BaseDispatchEntity`, LinqToDB `UpdateAsync` падал «no fields to update» при любой смене положения (At The Pick Up и др.); сделан generic. (3) Web — `Api/ActualCompany/List` отдавал вариант веб-грида без шаблонов confirmation/BOL/invoice, LogoBig и Customizes (V1 для WPF — `SearchForAsync`, полный); инвойс в App падал `StringBuilder.Remove(-1)`; теперь `SearchFor2Async`. Не ошибки: `confirmation.rtf` UNITED GLOBAL — документы не скопированы локально; Distance не считается после ввода Destination — как в V1. [[app]], [[web-logic]]

## [2026-11-20] ingest | документы для локальной копии — Scripts/pull-local-files.ps1

Скачивание с хоста только каталогов {EntityId} строк autodispatch_local (запрос блока 5) из /home/safer/temp/Files в FilesPath локального Web, tar | ssh пачками, докачка; прямое подключение каталога хоста к отладке отклонено — локальный сервер пишет в FilesPath. Скрипт не запускался. [[data-migration]]

## [2026-11-20] decision | локальные документы — E:\AutoDispatch\Files

`FilesPath` в локальном AppSettings.Environment.Local.cs (gitignored) и `-Target` по умолчанию в Scripts/pull-local-files.ps1 — `E:\AutoDispatch\Files\` (решение пользователя); прежнее содержимое D:\Develop\AutoDispatch\Data\files скопировано туда. Шаблон .example не менялся. [[data-migration]]

## [2026-11-20] ingest | страница app-testing — журнал ручной проверки App

Сессия 1 (до перезапуска) перенесена из лога в [[app-testing]]; дальнейшие проверки пишутся туда.

## [2026-11-20] query | проверка App, сессия 4

Distance с новым ключом работает; Send Invoice не уходит — у DDM LOGISTICS INC нет пароля SMTP (и в V1), у ящика ddmtest2019@gmail.com Gmail отклоняет пароль (535, нужен пароль приложения) — данные; BOL/confirmation брокера, справочники, Loads History, Settings, Map, Show Trip, View History, Edit Load, Broker Accounting — работают. Итог и открытые пункты — [[app-testing]].

## [2026-11-20] query | бланк водителя, SMTP компаний, сканер

New Driver Application Package.pdf скопирован из V1 Web/Download в локальный DownloadPath (ссылка Drivers — 200). Найден пробел: в V3 нет интерфейса настройки компаний dispatch (SMTP, шаблоны, логотипы, нумерация) — в V1 админская страница ActualCompany/Index, не перенесена; вопрос пользователю. Сканер не проверить — нет устройств. [[app-testing]]

## [2026-11-20] ingest | страница Dispatch Companies (V1 ActualCompany/Index) для Admin и Owner

Решение пользователя: перенести. `/Admin/DispatchCompanies` — `AdminDispatchCompaniesController`, views `AdminDispatchCompanies/*`, `DispatchCompanyFormConverter`, Stimulus `board`/`rows`, `LogoGenerator` (SkiaSharp вместо System.Drawing), дефолтные логотипы в `wwwroot/images/dispatch`; `DispatchCompanyService.HasPasswordsAsync` и удаление убранных Customizes, null-safe пароль в тестовом письме. Отличия от V1 (пароли не выводятся, Test SMS через Bandwidth) и локальная проверка под временными Owner/Admin — [[dispatch-companies]]. Переименование таблиц `d_ActualCompany` → `DispatchCompany`, `d_ActualCompanyCustom` → `DispatchCompanyCustom` повторено на странице и в решении. Обновлены [[plan]] (решение, этап 5), [[app-testing]] (пункт «Открыто» закрыт), [[index]].

## [2026-11-20] query | Send Invoice после настройки SMTP на странице Dispatch Companies

Test SMTP с формы ушёл (пароль приложения рабочий), но Save не сохранил: поле получателя теста `type=email` с «test test» блокировало отправку формы браузером. Поля теста — `type=text` (адрес проверяет сервер), ошибки формы — списком сверху. Send Invoice 9086 снова не ушёл — у DDM прежний SMTP. [[app-testing]] сессия 5, [[dispatch-companies]].

## [2026-11-20] query | проверка App, сессия 5: Send Invoice, Undo, Parse Confirmation, Generate Load, Split

Send Invoice с SMTP nata.kachina88@gmail.com ушёл, Undo откатил. Исправлено: `MscorlibBinder` (внешнее имя сборки оставалось `System.Private.CoreLib`, тест ужесточён), null в `ExpensesConverter.ToDto`/Gains (Split в App падал), маска пароля на странице Dispatch Companies, обрезка пробелов в SMTP-адресах. Ключ OpenAI в локальном `appsettings.Development.json` был с обёрткой `@"…"` — убрана. [[app-testing]] сессия 5, [[dispatch-companies]].

## [2026-11-22] query | проверка App, сессия 6: Split, confirmation, Factoring, Issues/Bond/Paid, комментарии RadDocument

Split, Resend/Edit Confirmation (только на nata.kachina88@gmail.com), Factoring Company, Send Invoice на factoring, Issues → Bond → Paid, фильтры Accounting — работают. Исправлено: колонки комментариев пустели после сохранения груза в App V3 — Telerik V3 пишет RadDocument с `assembly=Telerik.Windows.Controls.RichTextBox`, XPath искал только namespace V1; теперь namespace берётся из документа (`LoadViewModel`, `DatCompanyViewModel`). Parse Confirmation: ключ OpenAI тот же, что в V1, и отклонён — нужен действующий. Post Load в V3 не подключён (модуль AutoCall) — решить. [[app-testing]] сессия 6.

## [2026-11-22] decision | Post Load убран из App, Parse Confirmation оставлен не допроверенным

Post Load (V1 — переход в лоадборд DAT, модуль AutoCall) в V3 не подключён — пункты меню, команда и действие удалены. Parse Confirmation оставлен как есть: ключ OpenAI отклонён, разбор целиком проверяется только на сервере (OpenAI забирает картинки по URL сайта). Модель и температура OpenAI остаются константами `AppSettings.General` (как V1). [[app-testing]] 6.1, 6.11.

## [2026-11-22] query | проверка App, сессия 6 (продолжение): CarrierView, setup packet, окно карриера

Sync Tracker работает (только чтение CarrierView); Enable/Disable не протестированы — нет тестового номера. Найдено: webhook CarrierView `POST /Dispatch/UpdateLocation` V1 не перенесён и пропущен в инвентаризации — решить. Email Setup Packet ушёл только на nata.kachina88@gmail.com. Исправлено: Edit Carrier/Broker спрашивал о сохранении без правок — окно пересохраняет комментарий в формате Telerik V3, `HasChanges` теперь сравнивает текст. Комментарии в колонках после перезапуска App видны (6.3). Схема трейлера — как V1. [[app-testing]] 6.12–6.19.

## [2026-11-22] decision | webhook CarrierView перенесён

V1 `DispatchController.UpdateLocation` → `CarrierViewController` (`POST /Dispatch/UpdateLocation`, без логина, ответ как V1) + `DispatchService.CarrierViewUpdateLocationAsync`; `CarrierViewStatusesJson` с `$type` как в бою, Sync выровнен. Проверено на копии сервера тестовым телом. При переезде сменить адрес webhook в настройках CarrierView — [[deploy]] «Переключение с V1», [[app-testing]] 6.14, [[v1-inventory]].

## [2026-11-23] query | проверка после перезапуска: ссылка setup packet, webhook, тесты

Ссылка регистрации карриера из письма открывается (формат V1, на сервере — домен dispatch.myautocall.net). `/Dispatch/UpdateLocation` отвечает на запущенном Web. Тесты `DispatchLogic`+`DispatchApi`+`PublicSite` 20/20. Проверка Edit Carrier без вопроса о сохранении (6.17) не выполнена: окно RDP-сессии не принимает мышь и снимки экрана, строку грида через UIA не выбрать. [[app-testing]].

## [2026-11-23] query | Edit Carrier: вопрос о сохранении — вторая причина из V1

После перезапуска App вопрос «save the changes» у PINA TRUCKING LLC остался: окно при каждом открытии добавляет телефон из FMCSA (формат «(xxx) xxx-xxxx» против цифр в контактах) — так же в V1, в боевой базе у карриеров копятся одинаковые телефоны. Решение — за пользователем. [[app-testing]] 6.17.

## [2026-11-23] decision | дубли телефонов карриеров: исправление App и чистка при переносе

`EditCarrierDialog` сравнивает телефон/факс из FMCSA после того же конвертера, что и при сохранении — не добавляет его при каждом открытии. В блок 1 скрипта переноса добавлена чистка точных повторов `DatCompany.Contacts` (OPENJSON во временную таблицу + STRING_AGG); на локальной копии 8281 → 4368 контактов. [[app-testing]] 6.17, [[data-migration]].

## [2026-11-23] query | Edit Carrier закрывается без вопроса — проверено

После перезапуска App: PINA TRUCKING LLC и MSD TRUCKING INC (комментарий V1, телефон из FMCSA) закрываются без «save the changes», в БД ничего не записано. [[app-testing]] 6.17.

## [2026-11-23] query | All Carriers: поиск работает, ссылки FMCSA с машины разработки — 403

Поиск census проверен пользователем. safer.fmcsa.dot.gov и ai.fmcsa.dot.gov отвечают 403 (AWS ELB) на любой запрос с машины разработки (Франкфурт, AWS) — блокировка по адресу, не ошибка ссылок; шаблоны совпадают с V1. [[app-testing]] 6.18.

## [2026-11-23] query | setup packet по ссылке: регистрация и Accept — три исправления

Прошёл регистрацию карриера по HTTP (STRAIGHT THROUGH — packet из V1, BH GLOBAL — новый) и Accept в App: письмо с setup packet и W-9 ушло на nata.kachina88@gmail.com. Исправлено: `ConfidantContactId` в форме шага 0; `AccessDenied`, когда создателя карриера нет среди перенесённых пользователей; генерация W-9 на iTextSharp.LGPLv2.Core. Тест `11_SetupPacket` усилен, 2/2. [[app-testing]] 6.20–6.23, [[setup-packet]].

## [2026-11-23] decision | форма W-9 Rev. March 2024 из Safer, поле 3b в контракте

`fw9.pdf` заменён на `FormW9.pdf` Safer, текст шага 7 — по Safer Step06, `GenerateW9Pdf` переписан под новые имена полей (SSN/EIN на уровне Page1 — в Safer, похоже, заполняются по старым путям). Поле 3b `W9ForeignPartnersHas` добавлено в `SetupPacketDto` (решение пользователя — исключение «контракт не меняется»), сущность, конвертеры сервера и App, тест `11_SetupPacket`. Нужна EF-миграция пользователя. [[plan]] «Форма W-9 2024», [[setup-packet]], [[protocol]], [[data-model]], [[data-migration]], [[app-testing]] 6.24.

## [2026-11-23] query | W-9 2024 после миграции: тесты и Accept

Миграция пользователя `20261123092555_Alter_SetupPackage` добавила `SetupPacket.W9ForeignPartnersHas`. Тесты Web 22/22; Accept в App (STRAIGHT THROUGH, LLC+P, 3b) — письмо с setup packet и W-9 новой формы ушло на nata.kachina88@gmail.com, PDF проверен просмотром. [[app-testing]] 6.24.

## [2026-11-23] query | setup_packet.pdf: обрезанные заголовки контактов — ошибка V1, исправлена

Пользователь заметил обрезанные заголовки на странице Contact Information setup packet. Та же ошибка в PDF V1: `FillRtfTemplate` удалял маркеры MARKER1..4 до вырезания секций и затем резал по устаревшим позициям. Исправлено, тест `Test12_SetupPacketContactSections`. [[app-testing]] 6.25.

## [2026-11-23] query | setup packet: рамки, заголовок Accounting, W-9 3b и Requester, шаг 13 View

Рамки таблиц PDF (стиль Table Grid, Telerik рисует, WPF V1 нет) убраны в `FillRtfTemplate`; заголовок секции AfterHour в шаблонах — «Accounting Contact Information»; на шаге 7 галочка 3b после текста, Requester в строке с 5–6; шаг 13 в просмотре без полей файлов. Тесты дополнены, 24/24. [[app-testing]] 6.26.

## [2026-11-23] query | W-9 шаг 7: 3b, пункт 4, сообщения о незаполненных полях как в V1

Галочка 3b в конце текста, подписи и списки пункта 4 с новой строки (daisyUI 5 без `form-control`). «Заполните это поле» — подсказка браузера; по решению пользователя формы регистрации `novalidate`, сообщения сервера под полем, как в V1; Business name обязательный, как в V1. Обновлены [[setup-packet]] (замена инструментов, раскладка шага 7) и [[app-testing]] 6.27.

## [2026-11-23] decision | W-9: SSN или EIN, не оба — отступление от V1

V1 принимал оба номера; по инструкции IRS (Part I — один TIN) и как в Safer шаг 7 теперь отклоняет оба сразу. Записано в [[plan]] (решения), [[setup-packet]], [[app-testing]] 6.28.

## [2026-11-23] query | шаг 13: поля загрузки файлов — daisyUI file-input-ghost

По просьбе пользователя поля File MC / File COI шага 13 — `file-input file-input-ghost` вместо `file-input-bordered` ([[setup-packet]]).

## [2026-11-23] query | App: документы не открывались — UseShellExecute в .NET 10

`Process.Start` файла без `UseShellExecute = true` (в .NET 10 по умолчанию false) — 13 мест открытия файлов в App исправлены, [[app-testing]] 6.29.

## [2026-11-23] decision | W-9 2024 — версия setup packet 3, старые packet'ы на форме V1

По замечанию пользователя W-9 2024 — только для новых packet'ов через версию packet'а (как `_02` в V1): `SetupPacketVersion = 3`, view, шаблон и заполнение PDF по версии. Обновлены [[plan]] «Форма W-9 2024», [[setup-packet]], [[app-testing]] 6.30.

## [2026-11-23] fix | Регистрация: «same as» по колонке полей, дата подписи Agreement по умолчанию

«same as» в контактах (шаг 2) и агентствах (шаг 6) — над полем, в колонке First & Last Name / Company Name; дата подписи шага 4 — сегодня с первого показа (V1 `moment(null)`), поле только для чтения, как в V1. [[app-testing]] 6.31.

## [2026-11-24] decision | App: убрана мигающая метка «new» у кнопок My Carriers

По решению пользователя `new.gif` (`IsNewDatCompany` — есть завершённые, но не принятые setup packet'ы) снят с кнопок My Carriers в `DispatchBoard` и `DispatchAccountBoard`; App собирается. [[plan]] «Метка «new» у My Carriers», [[app-testing]] 6.32.

## [2026-11-24] decision | App: метка «new» у My Carriers остаётся, как в V1

Решение предыдущей записи отменено пользователем: удаление `new.gif` откачено, строка в [[plan]] убрана, [[app-testing]] 6.32 обновлена.

## [2026-11-24] test | Setup packet: Accept v2/v3, повторная отправка, Workers Compensation «No», Insurance Instructions

Проверено через `Api/Dispatch` на копии сервера: W-9 по версии packet'а, переход v2→v3 с шага 4, возврат на шаг 6, все письма (в том числе Insurance Instructions) — на тестовый адрес. Найдено: Release-сборка тестов и сервера берёт боевой `Website` — записано в [[app-testing]] «Окружение». [[app-testing]] 6.33.

## [2026-11-24] fix | Test01 SetupPacket: скрытые Id контактов/агентств и даты — как браузер

Пустые контакты в setup_packet.pdf тестового карриера — тест не отправлял скрытые `*ContactId`/`*InsuranceAgencyId`, `W9AgreeDate`, `WorkersCompensationSignatureDate`; регистрация в браузере не затронута. Тест исправлен, 6.33 уточнена. [[app-testing]] 6.34.

## [2026-11-24] fix | Снимок setup packet для App — с контактами и агентствами (Accept давал «error»)

`SaveWithHistoryAsync` писал снимок из сущности LinqToDB без связей (в V1 их подтягивал EF); App обновлял packet из события и терял `WorkersCompensationInsuranceAgency` — Accept после правки в Web падал. `SaveSetupPacket` перезаписывает снимок со связями. [[app-testing]] 6.35.

## [2026-11-24] test | Брокерские борды: полный цикл брокерского груза в App

Broker Dispatch → Broker Accounting на тестовых грузах 13170/13171: Assign/Unassign Carrier, Create/Send/Delete Confirmation, BOL, статусы, Attach Invoice/Check, Paid/Unpaid, canceled, Undo, Delete — ошибок нет; письмо — только на тестовый адрес. [[app-testing]] сессия 7.

## [2026-11-24] test | Брокерские борды: Line Haul, Expenses, Accessorial, Change Location, Copy Summary, Export

Тестовый груз 13172: правки ставок и расходов (форматы JSON как V1), выбор места на карте и история мест, сводка в буфер, выгрузка в Excel — ошибок нет; груз удалён. [[app-testing]] 7.11–7.17.

## [2026-11-24] change | Карты App в едином виде: SelectLocation и OrderStops как /Map

По замечанию пользователя: карточка места не наезжает на поиск (раскладка /Map), панель «Map options» (спутник, Traffic, Weather, тема) — общий `_MapOptionsPart` + `map_options_controller.ts`, координаты — Copy и Google Maps (в App — системный браузер). [[public-site]] «Единый вид карт», [[app-testing]] 7.18.

## [2026-11-24] change | Карта выбора места: без Copy/Google Maps и строки ссылки

По решению пользователя кнопки координат убраны (App снова без перехвата NewWindowRequested), строку ссылки как у Show Trip не добавлять; раскладка и Map options остаются. [[public-site]] «Единый вид карт».

## [2026-11-24] change | Перенесена страница Factoring Companies (`/Admin/FactoringCompanies`, только Admin)

Справочник факторинговых компаний для шага 2 setup packet — V1 `FactoringCompany/Index`: список с поиском и сортировкой, добавление, правка, удаление; доступ только Admin (решение пользователя; в V1 страница была без авторизации). [[setup-packet]], [[plan]], [[app-testing]] 7.19.

## [2026-11-24] change | Перенесена страница Custom Statuses; имена статусов при входе App

`/Admin/CustomStatuses` (Admin, Owner — как V1) на перенесённом `CustomStatusService`. Найдено и исправлено: `SessionDto.CustomStatuses` уходил в App без имён (`BaseDto` — `[DataContract]`, у `Name/CompanyId` не было `[DataMember]`) — по решению пользователя атрибуты добавлены в контракт. [[dispatch-companies]], [[plan]], [[protocol]], [[app-testing]] 7.20.

## [2026-11-24] fix | App: ссылка на Custom Statuses в окне фильтров — на новый сайт

`FiltersDialog` открывал V1 `https://myautocall.net/CustomStatus`; теперь `Settings.WebUrl` + `Admin/CustomStatuses`. [[app-testing]] 7.20.

## [2026-11-24] fix | App: ссылки окна новой версии — на dispatch.myautocall.net

`NewVersionDialog` вёл на `v3.myautocall.net/Download/setup.exe` и `AutoCall.application` (AutoCall V3) — теперь `dispatch.myautocall.net/Download/setup.exe` и `AutoDispatch.application`. Окно в App не открывается (вызов убран с модулем AutoCall), текст — про AutoCall V2/DAT. Ссылки Settings (DeskPins, ABTO VoIP SDK, Vodia, расширение Chrome) — обработчики без разметки и в V1, на экране их нет; не трогались. [[app]]

## [2026-11-24] change | App: удалены NewVersionDialog и неиспользуемые ссылки Settings

По решению пользователя: `NewVersionDialog` (AutoCall V1 — переход пользователей на AutoCall V2, в AutoDispatch не открывался) удалён вместе с правкой его ссылок из предыдущей записи; из `SettingsDialog` удалены обработчики без разметки (Vodia, расширение Chrome, DeskPins, ABTO VoIP SDK) и ненужный `using System.Diagnostics`. App собирается. [[app]]

## [2026-11-24] fix | App: AutoPhone v.2 не запускался в Debug-сборке

`PhoneForm.ConfigurePhone` (V1) возвращал false под `#if DEBUG` — софтфон Abto не создавался, ошибок нет. Заглушка убрана, как в AutoCall V3; ошибки настройки телефона пишутся в лог. [[app-testing]] 7.21.

## [2026-11-24] fix | App: заглушка AutoPhone v.2 для Debug возвращена

Без `#if DEBUG return false` App из VS (F5) падал при старте `0xc000041d` — AutoPhone v.2 выбран в настройках и стартует вместе с App. Заглушка V1 возвращена с предупреждением в логе; AutoPhone v.2 проверять Release-сборкой без отладчика. [[app-testing]] 7.21.

## [2026-11-24] fix | App: AutoPhone v.2 — ContextMenu → ContextMenuStrip (причина падения по F5)

Падение `0xc000041d` вызывал не отладчик, а `new ContextMenu()` в `SIPPhone_Load` (V1): в .NET 10 WinForms бросает `PlatformNotSupportedException`. Как в AutoCall V3 — `ContextMenuStrip`; заглушка `#if DEBUG` снова убрана, `InvalidCastException` при создании телефона перехватывается. Прежняя запись о проверке потоков под отладчиком — неверная гипотеза. [[app-testing]] 7.21.

## [2026-11-24] change | Софтфоны: лог (Scope sip) и метрики звонков/регистрации как в AutoCall V3

App: `CallService` (звонки, ошибки), `MicroSIPHelper`/`AbtoPhoneHelper`, `PhoneForm` (регистрация SIP, `IsCallError` → Failed, `CreateAbtoPhone` + диагностика COM; регистрация SDK вынесена в `AutoPhoneV2/Services/SipVoipSdk`), `ClientMetrics` звонков и SIP. Сервер: `MetricTypeEnum` 42–46, `ClientMetricsDto.Calls/SipRegistered`, `MetricCollector`, колонки на `/Admin/Metrics`; миграция не нужна (строки Metric по типу). [[app]], [[plan]], [[app-testing]] 7.21–7.22.

## [2026-11-24] fix | Web: место склада при Move To Warehouse (keepLocation)

`BindLoads` (склад) и `SaveParentAsync` ставили `CurrentLocation`, а `_saveWithHistory_SpecialUpdate` возвращал место из БД (V1 EF-сущность уже несла изменение, V3 перечитывает БД). Добавлен флаг `keepLocation` в `BaseSaveAsync`/`BaseSavesAsync`/`SaveWithHistory(ies)Async`. Проверено на копии сервера, тесты 46/46; в Web пользователя — после перезапуска. [[web-logic]], [[app-testing]] 8.5.

## [2026-11-24] test | App: сессия 8 — Carrier Dispatch (трейлер и склад, документы, несколько точек, связка с брокерским грузом)

16 проверок на грузах 20 и 13173 (части /1, /2): Assign Driver с confirmation, окно Trailer, OrderStops (0 остановок у assigned — как V1; 4 остановки, перетаскивание меняет маршрут 2 505 → 2 170 mi и сохраняет порядок), Assign Brokerage Load (Shipment как V1), Go To Linked Load (по Pro#, не по ShipmentId), Edit Consolidation на контейнере. Найдена и исправлена одна ошибка (8.5); как V1 — перенос строки между таблицами только по Refresh, View Trailer у груза на складе ничего не делает. [[app-testing]].

## [2026-11-24] test | App: Move To Warehouse после перезапуска Web — место склада сохраняется

Груз 20 → Ontario Whse и часть 13173/1 с трейлера → Hodgkins Whse получили координаты склада (исправление 8.5 подтверждено в App). Move To Warehouse на строке контейнера с назначенными частями ничего не делает — как V1 (`ReplaceContainers`). [[app-testing]] 8.5, 8.17.

## [2026-11-24] fix | App: раскладки гридов V1 не применялись (имя сборки AutoCall.WPF → AutoDispatch)

Раскладки `PersistenceManager` (`EquipmentsDialogGridView*`, `DatCompaniesDialogGridView`) V1 записаны с типами `…ColumnProxy, AutoCall.WPF, Version=…`. В App V3 (`AutoDispatch`) они молча пропускались, а при закрытии окна App перезаписывал их дефолтными. По решению пользователя исправлено в App: `GridViewExtensions.SetSettings` заменяет имя сборки перед загрузкой. Проверено отдельной программой на коде App и Telerik R1 2022: 355 раскладок из `autocall_local` — до правки 0, после правки применились все 355. Версии Telerik 2016/2021 не мешают. `DockingLayout` не загружается — как V1. [[app-testing]] 8.18, [[user-settings]], [[app]].

## [2026-11-24] query | Серверная часть: все ли страницы dispatch перенесены, что осталось

Меню WebV1 сверено с контроллерами V3. Страницы dispatch перенесены все: Dispatch Companies, Factoring Companies, Custom Statuses, Confirmation, CarrierRegistration + Print, Map (SelectLocation/OrderStops/маршрут), Download, webhook CarrierView, Api для App. По решению не переносятся страницы модуля AutoCall: AutoCall Emails (почта DAT-лоадборда), CHRobinson, Data Sources, Lifetime, Home (звонки, кэш DAT, флаги GPS; флаг BNSF заменён `BnsfRefreshEnabled`), UnCity, TruckStop, CallReport, UserScript. `GetHybridRate` в V1 всегда возвращал DISABLED. Найден пробел: в `/Admin/Users` нельзя задать `Signature` и учётку AutoPhone, которые в V1 правились на странице User — в [[plan]] «Решить».

## [2026-11-24] fix | Web: Signature и AutoPhone в /Admin/Users, перенос Call Report

По решению пользователя: в форме пользователя под Name — Signature (подпись агента на confirmed, V1 `User/Index`), шрифтом подписи; в списке — колонка AutoPhone (`SipLogin`, ссылка на `/CallReport` компании, как AutoCall V3). Call Report изначально считался частью AutoCall, но софтфоны App переносятся — перенесён копией AutoCall V3: `/CallReport`, блок Phone channel congestion на Home (Owner, Admin), `CallReportService`, `VodiaWebService` (CDR Vodia по FTP), `Secrets:Vodia` (в example и [[deploy]]), тест `14_CallReport` 2/2. Проверено на копии сервера (7183) временным тестом: колонка и ссылка, порядок полей, сохранение и возврат подписи, страницы рисуются; без `Secrets:Vodia` — «Vodia FTP is not configured». Найдено: Save пользователя с пробелом в имени падает на правиле Identity — в [[plan]] «Решить». [[web]], [[plan]].

## [2026-11-25] fix | Web: имя пользователя с пробелом сохраняется в /Admin/Users

По решению пользователя `options.User.AllowedUserNameCharacters = null`: `UserName` в AutoDispatch — отображаемое имя V1 `Users.Name` (вход по email), правило Identity «только буквы и цифры» не давало сохранить перенесённых пользователей вроде «Anton Gmail». В AutoCall V3 `UserName` — логин V1 (обычно email), поэтому там ошибки у этого пользователя нет. Проверено на копии сервера (7183): Save без изменений — 200, строка пользователя и роль прежние. [[plan]] «Имя пользователя с пробелом».

## [2026-11-25] lint | Аудит кода Web и App

Проверка `Sources/Web`, `Sources/App`, `Sources/Shared` на мёртвый код, ошибки и недочёты — только чтение, 4 прохода + сборка Web (ошибок нет), приложения не запускались. Новая страница [[audit]]: 6 пунктов «до переключения» (path traversal в `FileLoad/FileSave/FileDelete/FileRename`, кэш user→company без сброса, `IsDeleted` только в `Api/Dispatch` и `Api/Account`, setup packet меняется анонимно через `Mode=Edit`, App не обрабатывает истёкший JWT, ошибка `Request` блокирует очередь), 18 регрессий и ошибок нового кода, 5 проверок в контейнере (TZ/культура, шрифт логотипа, `PacificNow`, даты и регистр файлов), 22 ошибки V1 «как есть», мёртвый код по проектам, 9 расхождений wiki с кодом ([[protocol]], [[app]], [[user-settings]], [[web]], [[web-logic]], [[plan]], [[data-model]]). Ничего не исправлено и не удалено, расхождения в самих страницах не правились — статус у всех пунктов «открыто».

## [2026-11-25] fix | Web: IsDeleted проверяется на всех эндпоинтах API (аудит A3)

По решению пользователя — первый вариант из [[audit]] A3: проверка `IsDeleted` перенесена в `ApiBaseController.OnActionExecutionAsync` (все действия API без `[AllowAnonymous]`, один `FindByIdAsync` на запрос), удалённому пользователю — 401 `Unauthorized`. `CheckUserAsync` из `ApiDispatchController` убран, чтобы не ходить в БД дважды: `Api/Dispatch/Request|Response` для удалённого теперь отвечают 401 вместо 200 со `Status=Failed` — App на 401 повторяет запрос раз в 5 с (а не без паузы, см. B6). Смена роли и пароля токен по-прежнему не отзывает. Решение собирается; против сервера не проверено (тест `09_DispatchApi` не запускался).

## [2026-11-25] lint | [[audit]] A4: уточнено, что такое «завершённый» packet

Запись A4 дополнена: «завершённый» = `SetupPacketCompleted` (карриер отправил `Step14`), отдельно от `SetupPacketAccept` (диспетчер принял); повторный `Step14` перегенерирует W-9 и setup packet и шлёт письма на `ConfidantContact.Email` из packet'а, а не диспетчеру; `Accept` при анонимной правке не сбрасывается; добавлены смежные находки (View/Edit без сверки компании, анонимные `DownloadFileMC/COI`). Код не менялся.

## [2026-11-25] fix | Аудит A1, A2, A5, A6 (A4 отложен)

По решению пользователя. **A1** (Web): имя документа от клиента проверяется `DispatchFileHelper.CheckFileName` (только имя файла) во всех файловых методах и в сохранении страховки; тест `08_DispatchLogic.Test13`, офлайн-тесты 24/24. **A2** (Web): `UserService.UpdateAsync` сбрасывает кэш user→company и кэш имён. **A5** (App, вариант 2): на 401 `EngineManager` поднимает `SessionExpired`, `MainWindow` показывает окно входа; тот же пользователь — работа продолжается, иначе App закрывается. **A6** (App): 4xx и неразбираемый ответ снимают запрос с очереди с ошибкой, повторяются только сеть, таймаут и 5xx; таймаут `EngineDataService` — 100 с. Web и App собираются; клиентские правки и A2 в работе не проверены. Статусы — [[audit]]. A4 (setup packet без логина) не делался.

## [2026-11-25] fix | App: таймауты канала dispatch — Request 10 минут, long-polling 100 с

По решению пользователя (уточнение A6 в [[audit]]): `HttpClient.Timeout` в новом клиенте покрывает весь запрос вместе с отправкой тела (в V1 100 с ограничивали только ожидание ответа), поэтому при 100 с большой `FileSave` на медленном канале уходил бы в бесконечный повтор. `EngineDataService`: общий таймаут клиента 10 минут (`App.xaml.cs`), у `ResponseAsync` свой `CancellationTokenSource` на 100 с. App собирается, в работе не проверено.

## [2026-11-25] fix | Аудит B3, B5, B6, B9, B10; B2 — найдена причина

По решению пользователя. **B3** (Web): маленький логотип и favicon в `_PublicLayout` — `LogoSmall` без второго префикса `data:`. **B5** (Web): чистка истории — по времени суток (`AppSettings.HistoryCleanupTimeUtc` 07:00 UTC = 01:00 Central, как V1 QuartzJob, но каждый день), а не через 24 ч от старта контейнера; `HistoryCleanupInterval` удалён. **B6** (App): пауза 5 с в цикле long-polling при `Response.Status = Failed`. **B9** (Web): одиночный геокодинг сохраняет пустой адрес при `ZERO_RESULTS`. **B10** (App): несохранённая секция настроек возвращается в `_dirty`. **B2**: история положений в Show Trip потеряна при замене `RouteLocation` на `/Map` V3 (решение 2026-11-17), возвращать ли — не решено. Сборка Web и App без ошибок, офлайн-тесты `08_DispatchLogic` 24/24; в работающем приложении не проверялось. [[audit]].

## [2026-11-25] fix | Аудит B2: история положений груза на карте Show Trip

По решению пользователя (функционал карты как в V1). `Api/Maps/Link?loadId=` кладёт груз в токен `/Map` (блок kind `Load`), страница запрашивает `Map/History` и рисует точки `HistoryLocationLoad` зелёными кругами с адресом в подсказке, как `DispatchLoad` в V1 `RouteLocation`; App передаёт `load.EntityId` из `ShowTripAction`. Проверено на локальном сервере: тесты `10_PublicSite` 3/3, реальный груз — 740 точек; в WebView2 App глазами не проверялось. [[public-site]], [[audit]].

## [2026-11-25] fix | Аудит B15, B17; уточнение B5

**B15**: восстановлены русские комментарии в `AdminFactoringCompaniesController.cs`. **B17**: в `appsettings.Development.json.example` добавлен `Secrets:Vodia`. **B5**: в [[audit]] отмечено, что исправлена только чистка истории — `RetentionService` (логи и метрики, 6 ч) по-прежнему ждёт интервал от старта контейнера.

## [2026-11-25] fix | Аудит B4: подавление ошибки Telerik под .NET 10

`App_OnDispatcherUnhandledException` узнаёт ошибку грида Telerik (`CellRegionsPartitioner`, вставка строки при выделенных ячейках) по типу `ArgumentOutOfRangeException` и `ParamName = "count"` вместо текста сообщения формата .NET Framework. Поведение как в V1: ошибка игнорируется без окна и записи в лог. [[audit]].

## [2026-11-25] lint | [[audit]] B9: происхождение исправлено, отступление от V1 записано в [[plan]]

B9 был помечен как «новое», но в V1 одиночный геокодинг вёл себя так же (исключение `ZERO_RESULTS` до записи в `Cache`). Правка (пустой адрес сохраняется) — улучшение сверх V1; пользователь решил оставить, записано в [[plan]] «Кэш геокодинга».

## [2026-11-25] test | Аудит: B1 воспроизведён и исправлен, B12 подтверждён, A3 и B3 проверены

B1 — тест `15_LocationRace` (блокировка `HistoryLocationLoad` останавливает сервер между двумя грузами трейлера): на старом коде правка LineHaul затиралась (777 → 100); `_modifyLocationAsync` пишет только положение и `LastModified*`, как EF V1 — тест проходит, Web 55/55 на копии сервера (7183). B12 — по коду BrokerSnapshot (Safer) `ExternalLogin Type=1` проверяет токен у `myautocall.net/api/Dispatch/CheckToken` (V1): JWT AutoDispatch не пройдёт; вариант исправления — на решение пользователя. A3 — тест `01_Account.Test03_DeletedUserUnauthorized` (6 API → 401). B3 — логотипы `/Confirmation` валидны. [[audit]].

## [2026-11-25] test | Аудит: проверка исправлений в App (A5, B2, B6, B10)

App против локального Web (DDM, Anton Gmail), UI Automation и `IsDeleted` в БД. B2 — Show Trip груза 20 показывает историю положений. A5 — сообщение об истёкшей сессии, повторный вход, опрос восстановлен, правка Consolidation, отправленная во время 401, записана после входа. B6 — параллельный опрос того же пользователя App отменяет через ~7 с, не сразу. B10 — сбой PUT пишется в лог, секция возвращается в `_dirty`, но `LoginDialog` → `SettingsService.LoadAsync()` её стирает; там же при входе другим пользователем закрытие окна пишет настройки прежнего пользователя новому — в [[audit]] A5 ⏳. Тестовые следы: у груза 9884 Consolidation «2511725». [[audit]].

## [2026-11-25] fix | Аудит: настройки при повторном входе (A5/B10), BrokerSnapshot прямой ссылкой (B12)

`SettingsService.LoadAsync` после повторного входа того же пользователя сохраняет несохранённые секции (`_dirty`), другого — отбрасывает (кэш помнит `_userId`). `MainWindow.OnSessionExpired` при входе другим пользователем ставит `_skipSavingColumns`: раскладка и выбранные компании прежнего пользователя не пишутся новому. B12 — решение пользователя «как AutoCall V3»: четыре окна (DatBrokers, DatCarriers, EditBroker, EditCarrier) открывают `brokersnapshot.com/SearchCompanies/Search?…` напрямую, без `ExternalLogin` и токена. Сборка App без ошибок; в App не проверено (сервер остановлен). [[audit]].
## [2026-11-25] test | Аудит: проверка в App исправлений настроек при повторном входе и B12

Сортировка Warehouses → закрытие при `IsDeleted` (401, секция отложена) → истёкшая сессия, вход → закрытие Yards записало обе секции; сортировка восстановлена и снова снята. B12 — SaferSnap «link» в окне Carriers открывает `brokersnapshot.com/Company/carpathian-eagle-inc` без `ExternalLogin`. Вход другим пользователем не проверен (Debug `LoginDialog` входит учёткой `Settings.cs`). [[audit]].
## [2026-11-26] fix | [[audit]] B7, B8, B13; статус B12

B7 — `ServicesHost.GetService` под `lock`. B8 — `ServiceLocator.CreateScope()` вместо `GetHost()`, `UserNameCache.Get` освобождает scope. Оба — отличия от копии AutoCall V3, [[plan]] «`ServicesHost` и `ServiceLocator`». B13 — по решению пользователя удалены эндпоинт `Api/Dispatch/Helpers/ExtractLoadFromPdf2` и обёртка в App ([[protocol]], [[plan]]). B12 — значок статуса исправлен на ✅ (пункт закрыт 2026-11-25). Web и App собираются; на работающем сервере не проверялось (сервер и App были запущены под отладчиком).

## [2026-11-26] fix | [[audit]] B11

Борд истории карриера (`DispatchCarrierHistoryBoard`): `catch` с записью в лог в обработчике подсказок города и в загрузке координат; Search ждёт загрузку координат выбранных мест. App собирается; в работающей программе не проверялось.

## [2026-11-26] test | [[audit]] B11 — проверка в App

Loads History, радиус 50. Ожидание координат: блокировка `IdentityUsers` на 6 с держит PlaceDetails, Search ждёт — Elgin, Total 55 = БД. Ошибки подсказок и координат (401 при `IsDeleted`) — только в лог App, без «App Error». Остаток: если PlaceDetails упал, поиск с радиусом молча идёт от 0/0 (Aurora — 0 вместо 54).
## [2026-11-26] fix | Борд истории: поиск по городу без радиуса

Найдено пользователем при проверке B11: подсказка места уходила на сервер как «Visalia, Ca, USA», условие `OriginCity LIKE` ничего не находило. Название подсказки теперь «город, штат» без страны, как у городов DAT в V1. [[app]] «Что заменено», [[audit]] B11. App собирается; в работающей программе не проверялось.

## [2026-11-26] test | Борд истории: поиск по городу проверен пользователем

Поиск по городу без радиуса в App работает ([[audit]] B11).

## [2026-11-26] test | [[audit]] B7, B8 — тест `16_ServiceScopes`

Новый `AutoDispatch.Web.Test/16_ServiceScopes.cs`, в процессе теста без сервера. B7: 32 потока одновременно `ServicesHost.GetService` — один экземпляр; без `lock` (HEAD) — `InvalidOperationException` порчи `Dictionary`. B8: 20 промахов `UserNameCache.Get` — 1 сессия SQL Server с Application Name теста; со старым `ServiceLocator.GetHost()` — 16 открытых соединений. Прогон на копии исходников (сервер держит DLL).
## [2026-11-26] fix | [[audit]] B11 проверка, B14, B16

B11 — подписи «City, ST» проверены в App: поиск без радиуса по названию города совпадает с БД (Chicago 15, Chicago→Riverside 2), радиус 50 — 53. B14 — страница `/Account/AccessDenied` (403), тест `01_Account.Test04_AccessDeniedPage` воспроизводит 404 на старом сервере; Web 59/59 на копии; отличие от V3 — [[plan]] «Страница AccessDenied». B16 — `ProcessExit` пишет выход и `CloseAndFlush` при `Environment.Exit`; проверено закрытием App при заблокированной `IdentityUsers`: строка «exited: Environment.Exit» дошла до сервера.
## [2026-11-26] decision | [[audit]] B18 — оставить как в AutoCall V3

Разобраны предупреждения сборки Web: AutoMapper 13.0.1 (CVE-2026-32933, CVE-2026-128081, CVE-2026-128082 — `StackOverflowException` на глубокой вложенности; исправления только в 15.1.4+ / 16.3.0, коммерческая лицензия), `System.Security.Cryptography.Pkcs` 9.0.x транзитивно через SqlClient и Telerik (CVE-2026-84008, CVE-2026-70162), устаревшие `KnownNetworks` и SkiaSharp `DrawText`/`DrawBitmap`. Риск по коду низкий. Решение пользователя: оставить как в V3 (там то же), менять вместе с V3 — [[plan]] «Уязвимые пакеты и устаревшие API (B18)».
## [2026-11-26] fix | [[audit]] D1 — запрос App только к записям своей компании

Перед исправлением проверено по боевой БД V1: грузы, созданные или изменённые пользователем не своей компании (2583 / 1582 из 164 тыс.), — системные учётки (`SystemAdmin`, `AutoCallAdmin` — webhook CarrierView раз в 5 минут, по снимкам `d_HistoryObject`) и пользователи, переведённые между компаниями без пересечения периодов; ссылок между компаниями нет, кроме 4 грузов 2018 года. Исправление: компания запроса в `ServicesHost`, проверка в `GetByIdAsync`, `CompanyId` из DTO не принимается, `LoadHistoryObjects`, история координат, `BindLoads`, файлы — [[plan]] «Изоляция компаний в Api/Dispatch (D1)». Тест `17_CompanyIsolation`, `15_LocationRace` переведён на пользователя компании трейлера; Web 60/60 дважды.

## [2026-11-26] fix | [[audit]] D10 — лимит входа и сброса пароля по IP в nginx

Решение пользователя: делать здесь, потом перенести в AutoCall V3, где в логе видны боты `ForgotPassword` с gmail-адресами с точками. `Deploy/nginx/dispatch.myautocall.net.conf`: `map` POST → IP, зоны `dispatch_login` и `dispatch_forgot` по 20 запросов за 5 минут, 429 с JSON `{ error }`; `proxy_set_header` перенесены на уровень `server`. Формы сайта показывают 429 в alert (`login_controller.ts`), App — через `ReadError`. `server-setup.txt` — как перенести в файл на хосте после certbot и проверить curl. Локально nginx не запускался — проверка на хосте. [[plan]] «Лимит входа и сброса пароля (D10)», [[deploy]].

## [2026-11-26] fix | [[audit]] D8 — письма в Debug на тестовый ящик, без DEBUG-интервалов

В Debug все письма (SMTP компаний и Mailgun) — только на `AppSettings.DebugEmailRecipient`, получатели — в теме; `#if !DEBUG` у Insurance Instructions убран; `LoadSetWaitingStatusAsync` — интервалы как на боевом, тест одного груза закомментирован в методе. Тест `18_DebugEmail` с локальным SMTP-приёмником; Web 61/61. [[plan]] «Письма и задачи в Debug (D8)».

## [2026-11-26] decision | [[audit]] D3, D4, D9, D11 — отложены

Решение пользователя: пока оставить как есть, исправить позже. Предложения записаны в статусах строк [[audit]].

## [2026-11-26] decision | [[audit]] D3, D4, D9, D11 — отложены, варианты исправления

Решение пользователя: пока оставить как есть, исправить позже. Предложено:
- **D3** (webhook CarrierView без секрета) — в ячейке [[audit]]: ключ в адресе webhook, 401 без ключа, `CarrierViewLink` только с домена CarrierView.
- **D4** (PNG rate confirmation в `/files/_temp`, анонимно по `/Temp`) — удалять PNG после ответа OpenAI + фоновая очистка `_temp` старше часа; альтернатива — картинки в запрос OpenAI base64, `/Temp` убрать (заодно распознавание по картинкам заработает локально).
- **D9** (без транзакций, гонка номеров) — блокировка в памяти процесса на компанию вокруг выдачи `NextLoadNumber`/`NextInvoiceNumber` (один контейнер); транзакции не добавлять. По боевой БД V1 с 2024 года одна настоящая гонка номеров (2025-07-17, два груза в одну секунду), остальные 7 дублей разнесены на часы и дни.
- **D11** (`ExceptionHandler` отдаёт текст любого исключения, как в V3) — `InfoException` 400 с текстом, `AccessDeniedException` 403, остальные 500 с общим текстом и номером ошибки, полный текст только в лог; потом перенести в V3.

## [2026-11-26] fix | [[audit]] D2, D5, D6, D15–D17, D19, D20, D22 — ошибки V1 и клиент

Воспроизведено тестами `19_V1Bugs` на старом коде и исправлено: D2 — строка кастомизации чужой компании dispatch из формы переезжала в компанию Owner (`DispatchCompanyService` пропускает её); D5 — `SaveLoads` с новым подгрузом без `IndexExtra` падал (фильтр `!=` → `==`, `NextIndexExtra` без пустых; из App не достижимо — App нумерует сам); D6 — `LoadHistory2` считал удалённые (DDM: 211 вместо 164, 42 строки на странице из 50), `[IsDeleted]=0` и последняя страница при выходе за конец. D22: `Confirmation/Download` — без удалённых грузов; таймаут SMTP в .NET 10 действует и на `SendMailAsync` (замечание аудита верно только для V1) — по умолчанию 100 с вместо 10. App (проверено сборкой Debug и Release): D15 `Connect(3000)` к MicroSIP, D16 выход при завершении Dispatcher, D17 флаг `_closed` в диалогах WebView2, D19 ссылка Custom Status из `Settings.WebUrl`, итоги компании `D2FD7AFF` и Debug-скан с путём V1 убраны, кнопка Test — только Debug; D20 кнопка Debug — только Debug-сборка. Тесты, меняющие локальную БД (15, 16, 17, 19), — в одной последовательной коллекции xUnit `LocalData`. Web 65/65 дважды. D7, D12, D13, D14, D18, D21 — решено не трогать.

## [2026-11-26] fix | [[audit]] E2, E3 — панель входящего звонка и ресурсы App удалены

Решения пользователя: Bria не переносится — цепочка входящего звонка (сигнал давал только V1 `BriaCallService`) удалена целиком: `CallRinging`/`OnRinging`, обработчики и панель `MainWindow`, `InboundCallViewModel`; D18 закрыт. AutoCall теперь отдельно — удалены ресурсы без ссылок: 66 `<Resource>` (иконки лоадбордов, брокеров, телефонии модуля AutoCall), 17 файлов вне csproj, 12 звуков `sounds-*.wav`, `Properties/Resources.resx` с дизайнером — 97 файлов, 3,6 МБ, `AutoDispatch.dll` Release 4,07 → 2,86 МБ. Иконки CarrierView (имена собираются в конвертере), SDK софтфона и `telephone-ring.wav` оставлены. Проверка: поиск по имени без учёта регистра, после удаления все 71 путь `Resources/…` в XAML и коде существуют (кроме `zoiper.png` — только в комментарии и в HEAD тоже не было); сборка Debug и Release. App не запускался. Мёртвый код (остальное E) — не трогать до решения пользователя.

## [2026-11-26] fix | [[audit]] E2, E3 — один экземпляр App, раскладка панелей не сохраняется

Один экземпляр: в V1 — запускатель `AutoCall.Launch` (mutex + `WM_SHOWME`), в AutoCall V3 и здесь запрета не было. Восстановлен в `App.Application_Startup` (mutex в сеансе Windows, Debug — своё имя), проверен двумя запусками; отличие от V3 — [[plan]] «Один экземпляр App». `DockingLayout`: V1 писал раскладку при закрытии, а загрузку закомментировал — запись, методы `SettingsService` и секция в скрипте переноса убраны, [[user-settings]] обновлён. Сборка App Debug и Release.

## [2026-11-26] fix | [[audit]] E — удалён мёртвый код группы «смело удалять» (E1–E3)

Перед удалением каждый пункт перепроверен по именам типов и методов. Аудит искал по имени файла и дал ложные пункты: атрибуты валидации
`LoadViewModel`/`TrailerViewModel`, `FullPathToFileNameConverter`, `OpenDetailsHandler`, `SyncLocationClass`, `SearchTrailerWarehouseViewModel`,
`ApiLoginRequest.Version` используются; ветка `AgreementAgree` версии 1 в `Step04` достижима (packet'ы версии 0–1) и, похоже, ломает шаг 4
у старых packet'ов — не тронута, вынесена отдельно. Скелет V3 (`_l.d/dt`, `GetEmail`, `IsInRole(Enum)`, `NotDefaultAttribute`, `IApi`) оставлен.
Web: `ApiPlacesController` + тест `02_Places`, `ApiAccount.ChangePassword/Identity` + `ChangePasswordDto` (решение пользователя: только здесь,
в V3 не трогать — [[plan]] «Мёртвые API скелета V3»), `RequestZip/ResponseZip`, шаги регистрации 3 и 8–12 (действия, модели, маппинг),
`FixLocationLoadsService`, текстовая ветка OpenAI (PdfPig — в тестовый проект), 9 методов, `Appendix1.rtf`.
App: `ResponseStop`, 4 метода `DispatchService`, 19 классов `Logic.Contracts`, 45 файлов WPF (конвертеры, диалоги, расширения, `Annotations.cs`),
49 неиспользуемых ресурсов XAML и 4 словаря, `ViewHistoryCarrierCommand`, `EditCheckCommand`, параметры `MapRouteHelper`, `App.IsDebug`.
Проверка: Web build + тесты 64/64; App Debug/Release собираются (Release `AutoDispatch.dll` 2,86 → 2,75 МБ), App запускается до окна входа.
Главное окно и диалоги, где убраны ресурсы, вручную не открывались. Страницы: [[audit]], [[plan]], [[protocol]], [[setup-packet]], [[web]], [[web-logic]], [[app]], [[deploy]].

## [2026-11-26] check | Прокликан App после удаления мёртвого кода; баг шага 4 setup packet'а записан

App (Debug, под отладчиком VS, локальный сервер): пять досок, Loads History с поиском, Trailer (`DetailsTrailerLayoutDialog`), Edit Load
с дочерним грузом, New Load, View Carrier, Edit Contacts, Edit Carrier, Brokers → Edit Broker, Factoring Company, Settings — без ошибок.
XAML Binding Failures — только «ItemTemplate … ignored … RadWatermarkTextBox» (×28), к удалённым ресурсам не относится.
Не проверен `EditContainerLoadControl` (нет контейнерного груза).
Баг `Step04` для packet'ов версии 0–1 (форма не шлёт `AgreementAgree`, сохранение молча не проходит) — решение пользователя: оставить как есть;
записан в [[setup-packet]], [[plan]] «SetupPacket: views версии 1», [[audit]] E1.

## [2026-11-26] fix | [[audit]] E1 — имя пакета в package-lock.json

`AutoDispatch.Web.Server/package-lock.json`: `name` `autocall.web` → `autodispatch.web` (две строки, как в `package.json`); `npm ci --dry-run` — без ошибок.
`npm install --package-lock-only` дописывал посторонние записи (wasm-зависимости Tailwind) — не принято, правка только имени.
Остальные пункты раздела E — решение пользователя: пока оставить как есть.

## [2026-11-26] lint | [[audit]] F — расхождения wiki с кодом исправлены

Сверено с кодом: `IDispatchService` — 79 методов (`LoadHistory2` и др.), `DispatchMap.EntityTypes` — 27, `ApiBaseController` проверяет `IsDeleted`
на каждом запросе, `HistoryCleanupBackgroundService` — только чистка истории. Исправлено: [[protocol]] (79, `FileDelete`/`FileRename`,
`ProviderEnabled/Disabled`), [[plan]] (§0 — эталоны V3 читаются по месту; §2 — из 29 сущностей V1 перенесены 27; этап 4 — `RequestZip/ResponseZip`
удалены), [[app]] (`ObjectConverter` удалён, `Session` не вызывается), [[web-logic]] (фоновая чистка истории без индекса грузов).
Строки про `IsDeleted`, `DockingLayout`, `Api/Places`/`Identity`, PdfPig уже были закрыты раньше — помечены ✅.

## [2026-11-26] fix | [[audit]] C1 — часовой пояс и культура контейнера как у сервера WebV1

V3 их не задаёт (UTC, invariant), но код V1 считает «сегодня» по `DateTime.Now` и форматирует даты `ToShortDateString()`. Сервер WebV1:
пояс US Central — из боевой БД (`DeliveredDate` по `Now` против `LastModifiedDate` по `UtcNow`: −5 ч летом, −6 ч зимой), культура en-US —
`8/22/2025` в серверном `setup_packet_2025_08_22.pdf` (confirmation не подходит: его формирует App). Сделано: `ENV TZ=America/Chicago`
в `Deploy/AutoDispatch.Web/Dockerfile`, en-US по умолчанию в `Program.cs`; образ `aspnet:10.0` — Ubuntu 24.04 с `tzdata` и `libicu74`
(это же снимает опасение C3). Сборка сервера — без ошибок. Отличие от V3 — [[plan]] «Часовой пояс и культура сервера».
Проверить после публикации: `date` в контейнере, дата в письме и PDF.

## [2026-11-26] fix | [[audit]] C2, C4, C5 — шрифт логотипа, дата документов, регистр расширений

C2: `LogoGenerator` рисует `LiberationSans-Regular.ttf` из `Resources/Fonts` (Embolden вместо Arial Bold), тест `08.Test14`.
C4: `FileDto.CreatedDate` — `LastWriteTime`; в [[data-migration]] «Файлы» — FileZilla с сохранением времени. На хосте файлов ещё нет
(`/files` контейнера — только `_recycle`, `_temp`), проверка — после заливки.
C5: оказался багом V1, а не Linux (`EndsWith` с учётом регистра и на Windows; в выборке 738 из 14 276 файлов `.PDF/.PNG/.JPG`) — расширения без
учёта регистра в `ImageHelper.IsImage` и `GenerateMergedInvoice`, тест `08.Test15`, отступление — [[plan]] «Расширения файлов без учёта регистра».
Регистр имён БД ↔ диск в выборке совпадает, подкаталогов `Insurance` нет — без изменений. Сборка Web, тесты 71/71.

## [2026-11-26] fix | [[audit]] A4 — завершённый setup packet без логина не меняется

Вариант 1 (решение пользователя): `CarrierRegistrationController.LoadForPostAsync` — `Mode` агента из формы принимается только под логином
сайта для карриера своей компании (Admin — любой, как `AdminDispatchCompaniesController`), иначе режим карриера и `_l.w`; в режиме карриера
завершённый packet не меняют шаги, `Prev` и повторный `Step14`; `View`/`Edit` агенту чужой компании — 403. Тест `11.Test01` дополнен
(на старом поведении — падение: редирект на `Edit`), все тесты Web 71/71. Отступление от V1 — [[plan]] «Защита завершённого setup packet'а».

## [2026-11-27] change | Логи и метрики перед запуском

По просьбе пользователя — залогировать по максимуму перед запуском. Решение и отступления — [[plan]] «Логи и метрики перед запуском».
Сервер: метрики `Request` (задержка, вызовы, ошибки, медленные > 5 с + warning с именем метода), long-polling, память, диск,
9 внешних сервисов (`MetricConverter.Externals`, 100–126), счётчики App 48–50; колонки `/Admin/Metrics`; `Session` из `X-Request-Id`;
фоновые задачи — запуск и итерации; `RetentionService` по часам UTC ([[audit]] B5 закрыт); отказ D1 и 401 API — warning;
прирост `Event`/`HistoryObject` за сутки; `/health`; большие JSON V1 — в `Details`. App: `_webl` без ограничения «раз в минуту»,
переходы связи и медленные запросы в `EngineManager`, `Relogins`, предупреждение о памяти.
Проверено: сборка Web и App (MSBuild VS), тесты Web 75/75 (новые `04.Test05–06`, `05.Test08–09`), на локальном сервере —
`/health` 200, новые метрики в `Metric`, страница метрик 24 колонки. App вручную не запускался. Не сделано: реальный DB CPU,
внешний мониторинг `/health` — [[deploy]].

## [2026-11-27] query | DB CPU в V3 и AutoDispatch; удалён мёртвый код

Оповещения по `/health` решено не делать — смотрят явно ([[plan]]). Удалены `EventResponseWrapper.SkipError` и
`StringExtension.GetDeterministicHashCode` (App собирается). DB CPU: по `autocall_v3_log.Metric` в V3 не работал — сначала
SQL-замер давал 100 % постоянно, затем скрипт на веб-хосте дублирует Web CPU; сервер БД — отдельный Linux-хост AWS, скрипт
надо ставить туда — [[deploy]] «Метрика CPU».
DB CPU скрыт на `/Admin/Metrics` (колонка закомментирована в `Views/AdminMetrics/Index.cshtml`, Server — 4 колонки);
сбор, `Api/Metrics/Add`, `metric_cpu_3.sh` и тип `DbCpu` работают. Вернуть — когда скрипт будет на сервере БД.
Память и диск перенесены с `/Admin/Metrics` на `/Admin/Monitor` (карточка Server под Application): память — сейчас, пик за 24 ч
и 24 ч назад в текущем запуске; диск — занято/всего/свободно, прирост за 24 ч и в среднем за 7 дней, дней до заполнения.
Метрика 12 — `WebDiskUsedMb` (МБ вместо %: процент слишком груб для суточного прироста). Тест `04.Test07`. Сборка через
отдельный каталог артефактов (запущенный сервер держит `obj`), вживую Overview не открывался — посмотреть после перезапуска.

## [2026-11-27] query | Geocoding, Mailgun, OpenAI

Метрика Geocoding снова так называется и считает только api/v2 Brokersnapshot (геокодинг, маршруты); карточка карриера и поиск
компаний (api/v3) — внешний сервис Companies (127–129). Mailgun — только письмо сброса пароля (`PasswordService`), письма компаний
идут через их SMTP. OpenAI: ключ из V1 отклоняется (`Incorrect API key provided`), нужен действующий — [[deploy]] «Секреты».
Убраны метрики Mailgun (только сброс пароля) и Vodia (только Call Report): редки, сбои и так пишутся в лог (error при ответе с
ошибкой и исключении, warning — не настроен). Time zone → Keeppingin, Distance → Google Distance.
Убраны колонки и счётчики App disconnects и relogins (48–49): в V3 их нет, оба события и так пишутся в лог App
(«Connection lost/restored», «Session expired: …»). В группе App остались exceptions и slow. App собирается, тесты метрик 5/5.
Убрана метрика Safer FMCSA (запасной путь карточки карриера при сбое Companies, сбои — в логе). Колонка OpenAI скрыта на
`/Admin/Metrics` (метрика собирается, ключ не действует). Порядок групп: Server, Users, Dispatch, External services, телефония,
App. Проверено на локальном сервере: шапка и строки по 16 ячеек, карточка Server на Overview отображается.

## [2026-11-27] change | /Admin/Logs — кнопка Newer, как в V3

Перенесена доработка AutoCall V3 (там пока не закоммичена): курсор `LogFilterDto.After` — ближайшие записи над курсором,
показ по убыванию; Newer — строкой между шапкой таблицы и списком (новые записи сверху), Older — под таблицей, ссылки фильтров сбрасывают и `After`. Раньше была только Older —
вернуться к более новым можно было лишь сбросом фильтра. Тест `05.Test10` (локальная БД логов: Older дважды, Newer → вторая страница).
Порядок вкладок шапки: сначала Download, Dispatch Companies, Custom Statuses, Factoring Companies, затем Companies, Users, Logs,
Overview, Metrics.

## [2026-11-27] plan | [[app-testing]] — чек-лист контрольного прогона после аудита (сессия 9)

19 пунктов по вкладкам Carrier Dispatch, Broker Dispatch, Carrier Accounting с привязкой к пунктам [[audit]] (D1, A1, C5, C1, A4, A5,
B10, D17) и проверкой по логу сессии App. Мёртвый код App проверен статически: ссылок на удалённые ресурсы, темы и ключи `App.xaml` нет.

## [2026-11-27] test | [[app-testing]] сессия 9 — контрольный прогон после аудита

Прогон через UI Automation под pilipenko.anton@gmail.com (DDM, Owner): 9.1–9.5, 9.7, 9.8, 9.10–9.13, 9.15–9.17 — пройдены, ложных
«Access denied» (D1) нет. Найдено и исправлено: (1) C5 в App — `ImageHelper.IsImage` с учётом регистра, `.PNG` не попадал в Preview
Images; (2) «Slow handler» в `EngineManager` — ложные срабатывания на модальных окнах (FilesLoad 43 s), убран, остался «Slow request»;
(3) `LogsApi` выбрасывал пачку на 401 — записи об истёкшей сессии терялись. ⚠️ FMCSA (safer.fmcsa.dot.gov) отвечает 403 этой машине
(AWS) — ссылка Broker Registration и запасной путь Safer FMCSA сервера с облачного хоста не работают. Не проверены: 9.6, 9.9, 9.14, 9.18.
Дополнено: 9.6 (консолидация контейнера 13173), 9.9 (Create/Send Invoice 9083 с POD `.PDF` и Merged — письмо только на
`DebugEmailRecipient`, груз → billed, метрика SMTP), 9.18 (обрыв связи с Web — «Connection lost/restored after 137 s»). Не проверен 9.14.
9.9 подтверждён пользователем: во вложении письма склеенный PDF — инвойс и страница `POD.PDF` (C5 для склейки работает). 9.19 закрыт.

## [2026-11-27] change | Публичные страницы — маленький логотип в шапке

`_PublicLayout`: в шапке `LogoSmall` (32×32) вместо `LogoBig`, как в подвале — CarrierRegistration, Confirmation, Print. CSS пересобран
(`npm run build:css`, новый класс `w-8`). [[public-site]].

## [2026-11-27] fix | [[app-testing]] 9.14 — setup packet: галочки и [company_name]

Пользователь прошёл setup packet (PINA TRUCKING LLC). В PDF: галочки «á€€3?» (испорченная при переносе `ReportService.Check`) и
незаменённый «[company_name]» (ошибка V1). Исправлено: ✓ шрифтом DejaVu Sans (новый файл в `Resources/Fonts`), `[company_name]` —
LegalName брокера; решение — [[plan]] «Галочки и [company_name] в setup_packet.pdf», тест `08.Test16`. Тесты DispatchLogic 32/32.

## [2026-11-27] fix | [[app-testing]] 9.14 — пробел после [company_name] в шаблоне

Повторный PDF setup packet: галочки ✓ в порядке, но «TEST BROKER LLCare», «LLCmust» — в `000102040506071314_02.rtf` после
плейсхолдера не было пробела (в V1 не видно, плейсхолдер не заменялся). Добавлены пробелы в шаблон, `08.Test16` проверяет «LLC are» / «LLC must»;
[[plan]] «Галочки и [company_name] в setup_packet.pdf».

## [2026-11-27] feature | метрики активности Active и Tracking

По аналогии с паттернами AutoCall V3: `ActiveUsers` (13) — пользователи с изменяющими запросами App (`DispatchRequestHandler.IsChange`),
колонка Active в Users; `TrackedLoads` (14) — грузы с позицией от webhook CarrierView, колонка Tracking в Dispatch. По статусам грузов
не делали: в боевой БД статусы забиты старыми грузами. Тесты `04.Test08`, `04.Test09` (поймал порядок статических полей в
`DispatchRequestHandlers` — `ReadNames` объявлен до `All`). [[plan]] «Логи и метрики перед запуском», [[web]].

## [2026-11-27] ops | даты документов на хосте

`stat` на хосте: у документов в `/home/safer/temp/Files` Modify = 2026-11-19 — FileZilla залила без «Preserve timestamps», App
показывал бы дату заливки ([[audit]] C4). Перезаливка не нужна: `Scripts/export-files-mtime.ps1` (V1, список время · размер · путь) +
`Scripts/apply-files-mtime.sh` (хост, только время; другой размер — пропуск). `copy-dispatch-files.sh` (rsync -a) даты сохраняет.
[[data-migration]] «Файлы», шаг 1.

## [2026-11-30] lint | [[plan]] — устаревшие «Осталось» в этапах 1, 2, 7; [[audit]] D4, D11 — предложения в ячейках

Этапы 1 и 2: публикация, миграции `Init`/`Dispatch` и пробный перенос на хосте уже сделаны (2026-11-13, 2026-11-18) — строки «Осталось» заменены фактами.
Этап 7: проверка App шла на локальной копии ([[app-testing]]), на хосте не выполнена; через MCP `db-readonly` — в `autodispatch.__EFMigrationsHistory`
только `Init` и `Dispatch`, `Add_SipLogin`, `Add_GeocodeAddress`, `Alter_SetupPackage` ждут публикации. В [[audit]] D4 и D11 вместо ссылки на лог —
предложения исправления (D4: base64 в запрос OpenAI без `/Temp`; D11: 400/403/500 с номером, пользовательские `throw new Exception` → `InfoException`), строки кода D4 обновлены.

## [2026-11-30] fix | [[audit]] D11 — ExceptionHandler не отдаёт текст исключений

`InfoException` → 400 с текстом, `AccessDeniedException` → 403, остальное → 500 «Server error {номер}», полный текст с номером — в лог.
Сообщения разбора PDF в `OpenAIService` (страницы, «document was not recognized») переведены в `InfoException` — App показывает их как раньше.
`Request`/`Response` App не затронуты. Тест `20_ExceptionHandler` (4) проходит (Release: Debug-сборку держал запущенный сервер). [[protocol]] обновлён.
В V3 пока не перенесено.

## [2026-11-30] deploy | публикация AutoDispatch Web 2026.11.30-1

`Scripts/publish-autodispatch-web.ps1 -Tag 2026.11.30-1` (коммит `b8ae7c1` с D11). Перед публикацией: на хосте был `2026.11.18-1`,
все 20 обязательных ключей `Secrets` в `appsettings.Production.json` есть (в т. ч. `Vodia` с 2026-11-25), миграции только добавляют.
При старте применены `Add_SipLogin`, `Add_GeocodeAddress`, `Alter_SetupPackage` (проверено через MCP), фоновые службы стартовали, `/Test` и `/Account/LogIn` — 200.
Не сделано: nginx-лимит входа ([[audit]] D10) — вручную по `Deploy/server-setup.txt`; `GeocodeAddress` на хосте пуст — заполнит блок 7 при догоне.
[[plan]] этап 7.

## [2026-11-30] ops | [[audit]] D10 — лимит входа и сброса пароля применён на хосте

Пользователь перенёс в `/etc/nginx/sites-available/dispatch.myautocall.net.conf` (файл правил certbot — не копировался поверх): `map` и две
`limit_req_zone` над `server`, два `location ~*` и `@dispatch_auth_limited` в блок с 443; `proxy_http_version`/`proxy_set_header` — из `location /`
на уровень `server`. `nginx -t` ok, reload. Предупреждение `could not build optimal proxy_headers_hash` — безвредно, способ убрать записан в [[deploy]].
Проверка циклом `curl` (`server-setup.txt`): 21-й POST — 429 (пользователь, 2026-11-30).

## [2026-11-30] decision | Сжатие документов — варианты записаны, пока не делаем

Замер на хосте: `/home/safer/temp/Files` — 568 211 файлов, 273.7 ГБ (PDF 67.5 %, JPG 18 %, без расширения 13.6 % — в основном тоже PDF);
gzip на выборке: PDF ~11 %, JPG ~1 %; точные копии — 22 939 файлов, 32.4 ГБ. Варианты (сжатие ФС, архивы, пережатие PDF, жёсткие ссылки на копии) с минусами — [[data-migration]]
«Сжатие документов». Решение пользователя: пока не делаем. Попутно: `/home/autodispatch/files` пуст — шаг 2 «Файлы» ещё не выполнен.

## [2026-11-30] ops | перенос данных заново в пустую `autodispatch`

Решение пользователя: не догонять, а перенести заново — в `autodispatch` делались тестовые правки. Порядок, итоги (34 минуты, `maxId`
HistoryObject 6 591 108 / Event 17 606 691) и проверка через MCP — [[data-migration]] «Догон», таблица прогонов. Расхождение с `autocall` —
только груз и адрес, созданные в V1 после снимка. `/files` на хосте по-прежнему пуст (шаг 2 «Файлы»).

## [2026-12-01] ingest | [[aws-host]] — новый хост Web 3.147.173.23

Решение пользователя: до запуска Web переезжает на EC2 `3.147.173.23`, БД остаётся на `db.myautocall.net`, документы — на отдельном томе sc1.
Осмотр сервера по SSH (`ubuntu`, ключ `E:\autocall_ubuntu_keys`), только чтение: t3a.xlarge, Ubuntu 26.04, Docker/nginx/certbot есть, рядом Safer
(порт 5006), БД 1433 и FMCSA (200) доступны, пустой том 500 ГБ `nvme2n1`. Выбор диска (sc1 против gp3, прирост 25–51 ГБ/год), бэкап, шаги
переезда — новая страница [[aws-host]]; ссылки в [[deploy]], [[plan]], index.

## [2026-12-01] decision | [[aws-host]] — шифрование тома документов

Решение пользователя: шифрование тома `vol-076c0a2195c857761` не меняем, том остаётся как создан (без пересоздания). Записано в [[aws-host]] «Диск под документы».

## [2026-12-01] ops | [[aws-host]] — подготовка нового хоста 3.147.173.23

По разрешению пользователя: том документов размечен (ext4, `-m 0`, `noatime,nofail`, по UUID) и смонтирован в `/home/autodispatch/files`;
каталоги, `appsettings.Production.json` и `keys/` перенесены со старого хоста (хеши совпадают); nginx-сайт dispatch (порт 80, D10) включён;
docker context `autodispatch-aws` + запись в `~/.ssh/config`, параметр `-DockerContext` в `Scripts/publish-autodispatch-web.ps1`.
Контейнер не запущен — два сервера на одной БД продублировали бы фоновые задачи (SMS `LoadSendSms`). Документы — позже. Детали — [[aws-host]] «Шаги переезда».

## [2026-12-01] ops | [[aws-host]] — переключение Web на 3.147.173.23

Решение пользователя: переключаем сейчас. Старый контейнер остановлен (не удалён), cron метрики на старом хосте закомментирован; на новом
опубликован `2026.12.01-1` (`-DockerContext autodispatch-aws`), `/Test` 200, cron метрики перенесён. Попутно: Windows OpenSSH не принимает ключ
на `E:` (доступ `BUILTIN\Users`) — в `~/.ssh/config` копия ключа в `~/.ssh`. Осталось: DNS (пользователь), certbot, документы.

## [2026-12-01] ops | [[aws-host]] — DNS и сертификат

DNS `dispatch.myautocall.net` → `3.147.173.23` переключил пользователь; certbot выпустил сертификат (до 2027-03-01, редирект с 80), D10 в блоке 443,
пробное продление успешно, метрика CPU идёт. Web полностью на новом хосте; документы и бэкап — не сделаны.

## [2026-12-01] ops | `publish-autodispatch-web.ps1` — новый хост по умолчанию

По просьбе пользователя `-DockerContext` по умолчанию `autodispatch-aws` (3.147.173.23); прежний хост — `-DockerContext ububuilder`. [[aws-host]]

## [2026-12-01] update | [[deploy]] и `Deploy/server-setup.txt` — под новый хост 3.147.173.23

По просьбе пользователя: [[deploy]] — хост, docker context `autodispatch-aws`, диск документов, шаги `server-setup.txt`, certbot до 2027-03-01,
метрика CPU на новом хосте, бэкап тома; «Первая публикация 2026-11-13» оставлена как история старого хоста. `server-setup.txt` переписан под
EC2 (`ubuntu` + `sudo`, ssh config, диск, `--resolve` до DNS, запрет двух контейнеров на одной БД). Не тронуты: `publish-autodispatch-app.ps1`
(ещё `root@67.220.74.190`), комментарии в `Dockerfile`, `metric_cpu.sh`, `Scripts/commands.txt`, скрипты файлов.

## [2026-12-01] update | скрипты и комментарии — под новый хост 3.147.173.23

По просьбе пользователя: `publish-autodispatch-app.ps1` — `ubuntu@3.147.173.23`, `sudo tar --no-same-owner` (каталог `download` — root);
выгрузка проверена тем же `cmd`/Windows ssh во временный каталог, саму публикацию App не запускали. Комментарии `Dockerfile`, `metric_cpu.sh`,
`Scripts/commands.txt` (context `autodispatch-aws`, `ssh ubuntu@…`). [[deploy]]

## [2026-12-01] decision | [[aws-host]] — план переноса документов на новый хост

Решения пользователя: первичная заливка — со старого хоста `rsync` через временный ключ (нормализация `copy-dispatch-files.sh` там же — на новом
не помещаются копия и результат); досинк — FileZilla с V1 сразу на новый хост. Записаны шаги, команды, настройка FileZilla (SFTP, ключ,
сохранение дат), открытые вопросы: Security Group 22 для IP V1, пользователь FileZilla (`ubuntu` или отдельный только-SFTP — рекомендован),
тариф исходящего трафика старого хоста. По просьбе пользователя ничего не выполнялось. Ссылки — [[data-migration]] «Файлы», [[plan]] «Перенос документов».

## [2026-12-01] ops | AutoCall V3 переехал на тот же хост 3.147.173.23

По просьбе пользователя (до переноса документов dispatch): `autocall.web:2026.11.09-1` перенесён образом, с `config`/`keys`/`download` и копией
сертификата `v3`; на старом хосте nginx пересылает `v3` на новый на время TTL DNS (4 ч); cron `metric_cpu_2.sh` перенесён. Описание — в репозитории
V3 `AI/wiki/aws-host.md`; здесь — строка «Соседи» в [[aws-host]]. Замечено: TTL записи `dispatch.myautocall.net` тоже 4 ч.

## [2026-12-01] ops | Документы dispatch на новом хосте — первичная заливка завершена

`rsync` со старого хоста 09:36–14:18 UTC (sc1 — ~15 МБ/с): 568 204 файла, 273.7 ГБ, без ошибок, совпадает с источником, даты сохранены.
Сверка с блоком 5 (120 998 каталогов): нет 42 514, ни одного из них не было и в копии `E:\Files` на старом хосте — сущности без документов
(в т.ч. все 4 536 SetupPacket: их файлы в каталоге карриера) и 149 созданных после 2026-11-19 (придут досинком). Временный ключ `ad-move-2026-12`
удалён с обоих хостов. Осталось — досинк из V1 FileZilla (решения: пользователь SFTP, Security Group). [[aws-host]], [[data-migration]].

## [2026-12-02] ops | Досинк документов из V1: FileZilla под ubuntu, скрипт collect-files-delta.ps1

Решение пользователя: FileZilla с V1 на новый хост под `ubuntu` (проще; риск `sudo` принят). Найдено: 721 файл первой заливки (в основном `.txt`)
FileZilla передала в текстовом режиме — CRLF → LF, на хосте они неверные; дата в V1 старая, по дате не находятся. Новый `Scripts/collect-files-delta.ps1`
(V1): файлы с `-Since` + список `-ListFile` (`AI/Inbox/files-size-differs.txt`) в `D:\files-delta` с сохранением времени; проверен локально.
На хосте создан `/home/ubuntu/files-delta`. В FileZilla обязателен тип передачи Binary. [[aws-host]] шаг 6.

## [2026-12-02] ops | Досинк документов №1 из V1 на новый хост

1 467 файлов (579 МБ): 746 изменённых после 2026-11-19 + 721 испорченный первой заливкой (CRLF → LF), FileZilla SFTP под `ubuntu`, Binary,
с сохранением времени. Размеры и время проверены против списка V1, разложено `copy-dispatch-files.sh --src /home/ubuntu/files-delta`
(файлов 568 949, каталогов 145 272). Следующий — `-Since 2026-12-01`. [[aws-host]] шаг 6.

## [2026-12-02] ops | Первый догон БД упал: кончился диск сервера БД

Контейнер остановлен 07:04 UTC, скрипт под sa: блоки 0–1 прошли, блок 2 — `Msg 9002` (журнал `autodispatch` 22 ГБ, на диске всех баз осталось
101 МБ, V1 работал). Откат, журнал сжат до 8 МБ — свободно 22.5 ГБ. Блоки 0–1 новые, грузы от 2026-11-30, FK отключены — контейнер не запускать
до повторного переноса. Догон удалением не помещается; варианты — перенос в пустую БД, расширение диска. [[data-migration]] «Догон».

## [2026-12-02] code | Скрипт переноса одного пользователя по email

`DataBase/migrate user from autocall.sql` (просьба пользователя): пользователь V1, не перенесённый блоком 0 или перенесённый не полностью, —
только добавление (пользователь / недостающие роли / недостающие секции настроек), на сухую по умолчанию, стопы с причиной. Проверен:
диагностика на боевой под `ClaudeReadonly`, вставка — локально с откатом. [[data-migration]] «Перенос одного пользователя».

## [2026-12-02] ops | Финальный перенос БД при закрытии V1, контейнер запущен

V1: `QuartzScheduler` = `false` (задачи V1 выключены). `autodispatch` пересоздана, миграции, весь скрипт ~09:29–10:25 UTC; снимок — последнее
событие 09:38:57 UTC, maxId `HistoryObject` 6 593 422, `Event` 17 610 450. FK 89 включены и доверенные, 12 таблиц совпадают с `autocall`,
19 пользователей. Контейнер `autodispatch.web:2026.12.01-1` запущен 10:28 UTC. Осталось: webhook CarrierView, досинк файлов. [[data-migration]].

## [2026-12-02] ops | Публикация AutoDispatch.Web 2026.12.02-1

По просьбе пользователя, из рабочей копии: последний коммит 5f3ddf7 + незакоммиченный вход по кнопке со страницы «сайт переехал» V1
(`Account/Handoff`, `Identity/SiteMovedHandoff.cs`, `Secrets:SiteMoved:HandoffKey` — ключ в конфиге сервера уже есть). Тесты: 79 прошли (в т.ч. 13
`SiteMovedHandoff`), 18 интеграционных не запускались — нужен локальный Web на `localhost:7092`. Контейнер `autodispatch.web:2026.12.02-1`,
`/Test` 200, `POST /Account/Handoff` без пропуска → 302 на вход. Откат — образ `2026.12.01-1`.

## [2026-12-02] ops | Досинк документов №2 — новых файлов нет

`collect-files-delta.ps1 -Since 2026-12-01` после закрытия V1: 102 файла, все уже в `files` (размер и время совпадают), раскладка передала 0.
Документы V1 перенесены полностью (568 949 файлов). [[aws-host]].

## [2026-12-02] ops | Старый хост: удалена копия E:\Files в /home/safer/temp

По команде пользователя `rm -rf /home/safer/temp/Files` (145 080 каталогов, ~256 ГБ) — 11:23–11:24 UTC, rc=0; диск `/` 530 → 274 ГБ занято,
свободно 560 ГБ. Оставлены `files-mtime*.txt`, `input.html`, `output.pdf` и вторая копия `/home/autodispatch/files` (~274 ГБ). [[aws-host]].

## [2026-12-02] ops | New Driver Application Package.pdf на сервере

Из V1 `Web/Download` (353 369 байт, sha256 совпадает с копией в `Data/download`) в `/home/autodispatch/download` (root 644, дата 2020-07-15);
`https://dispatch.myautocall.net/Download/New%20Driver%20Application%20Package.pdf` — 200, `application/pdf`. Ссылка в шапке Drivers App работает. [[deploy]], [[app]].

## [2026-12-02] query | Ошибки «_engine_EventReceived: A task was canceled» — два ПК под одним пользователем

В логах `app.web` поток ошибок от info@agkexpress.com с двух сессий App: `DispatchPollRegistry` (как V1 `CurrentTasks`) держит один long-poll
на пользователя, ПК по очереди отменяют опрос друг друга. Приложение работает, события не теряются, задержка чужих изменений до ~5 с.
Решение пользователя: пока не править, исправить при жалобах; три варианта записаны в [[plan]] «Решить» — «Long-polling с двух ПК», [[protocol]].

## [2026-12-02] query | Действия пользователей App в логе не видны

Успешные изменяющие запросы `Api/Dispatch/Request` (сохранение и удаление грузов, файлы, undo) не логируются — только ошибки, медленные
и отправки почты/SMS. По БД info@agkexpress.com с 2026-12-01 создала 14 и изменила 22 груза — в логах не видно. Пользователь хочет видеть
действия, чтобы при ошибке восстановить последовательность. Предложение (Information в `ApiDispatchController.InvokeAsync` по `IsChange`)
записано в [[plan]] «Решить» — «Действия пользователей App в логе», решение не принято.

## [2026-12-02] decision | Действия пользователей App в логе — что логировать

Решено: сервер — Information на каждый успешный изменяющий запрос `Api/Dispatch/Request`, включая `Location*Changed`; App (scope `ui`) —
(1) все сообщения `MessageBoxEx`, (2) открытие/закрытие окон `BaseDispatchDialog`, (3) переключение досок, карта, настройки, справочники
в главном окне. Не логировать экспорт, печать, фильтры, клики и ввод. Реализация не начата. [[plan]] «Действия пользователей App в логе».

## [2026-12-02] query | «A task was canceled» у второго клиента — общий логин на трёх ПК

lukasz@gta-network.com: сессии App на трёх разных машинах (DESKTOP2, LAPTOP-CJUQ1T73, DESKTOP-FPDPNG9) под одним логином — опросы
отменяют друг друга. Старый сервер V1 не влияет: реестр опросов — в памяти процесса нового сервера. Дописано в [[plan]] «Long-polling с двух ПК».

## [2026-12-02] create | Страница bugs — баги в работе

По просьбе пользователя: отдельная страница [[bugs]] для ошибок после запуска — симптом, причина, пользователи, на которых
воспроизводится, варианты, решение; последующие ошибки пишутся туда. B1 — long-polling при общем логине (info@agkexpress.com,
lukasz@gta-network.com). Ссылки из [[plan]] «Long-polling с двух ПК», index, хаб.

## [2026-12-02] ops | MCP db-readonly: доступ к autodispatch_log

Скрипт `DataBase/grant readonly autodispatch_log.sql` (как V3 `grant readonly autocall_v3_log.sql`) выполнен пользователем — `ClaudeReadonly`
читает `Log`, `Metric`, `UserActivity`, `UserLogin`. Первым запросом дособраны данные [[bugs]] B1: info@agkexpress.com — 3 компьютера, 255 записей;
lukasz@gta-network.com — 4 компьютера, 572 записи; других пользователей с ошибкой нет.

## [2026-12-02] query | Разбор боевых логов: B2–B5 и наблюдения

Ошибки и предупреждения `autodispatch_log.dbo.Log` с запуска (2026-12-01 10:00 UTC), кроме B1. Заведены [[bugs]]: B2 — Distance
`REQUEST_DENIED` от Google (21 ошибка, вероятно ограничение ключа по IP или выключенный API); B3 — `history-cleanup`: `finally` с
`CommandTimeout = -1` скрывает настоящую ошибку очистки; B4 — webhook CarrierView без `load` → NRE; B5 — `ExceptionHandler` пишет без
UserName/Session (стоит до `RequestContextMiddleware`). Наблюдения: входы пользователей AutoCall без dispatch, 100 с `LoadLoads` у одного ПК,
разрыв сети у клиента. Ошибки метрик 2026-12-01 10:12–10:14 — во время переноса БД, до запуска контейнера.

## [2026-12-02] ops | B2: причина REQUEST_DENIED подтверждена

С хоста `3.147.173.23` запрос Distance Matrix с ключом `GoogleMap:Api` из `appsettings.Production.json` (ключ не выводился): `REQUEST_DENIED`,
«not authorized to use this API key. Request received from IP address 3.147.173.23». Исправление — добавить IP в ограничения ключа в
Google Cloud Console (делает пользователь). [[bugs]] B2.

## [2026-12-02] ops | B2 исправлен — Distance работает

Пользователь добавил `3.147.173.23` в IP-ограничения ключа `GoogleMap:Api` в Google Cloud Console; повторный запрос Distance Matrix с хоста —
`"status" : "OK"` (Chicago → Detroit, 455 км). [[bugs]] B2 закрыт.

## [2026-12-02] query | webhook CarrierView: приходит через перенаправление со старого сайта

`POST https://myautocall.net/Dispatch/UpdateLocation` → 307 на `dispatch.myautocall.net`; `www.myautocall.net` не отвечает. Последнее обновление
трекера в `autocall` 11:06 UTC, первый webhook в `autodispatch_log` 11:07 UTC, далее 24 → 138 в час (3 → 23 трекера). С запуска V3 до 11:06 позиции
шли в V1. Адрес webhook в CarrierView нужно сменить до выключения старого сервера — [[deploy]] «Переключение с V1».

## [2026-12-03] query | логи за 2026-12-02 14:00 – 12-03 05:46 UTC: новые ошибки

Новый баг B6: `Unhandled Exception` при закрытии App у lukasz@gta-network.com (2 ПК, 19:52 и 19:54 UTC): `Close()` в `MainWindow.OnWindowClosing`
вызывается внутри Closing, когда `SaveSettingsAsync` завершается синхронно. Наблюдения: сбой Brokersnapshot 00:00–02:00 UTC (~300 ошибок
геокодинга, восстановилось само), неудачный вход olivia@prolinetransport.com (пользователь AutoCall), сеть у ПК lukasz. B1 продолжается у тех же
двоих, B2 — последняя ошибка 15:04 UTC, B4 не повторялся, B3 — следующий запуск очистки в 07:00 UTC. Записано в [[bugs]].

## [2026-12-03] fix | B6 «App Error» при закрытии App

`MainWindow.OnWindowClosing`: `Close()` → `_ = Dispatcher.InvokeAsync(Close)` и флаг `_closing` от повторного крестика. Сборка прошла, в UI не
проверено, App не опубликован. В [[bugs]] B1 к варианту 1 дописаны нагрузка, наличие сессии в `X-Request-Id` у Response и смена смысла метрики.

## [2026-12-03] fix | B1 long-polling по запуску App; Online и Active — «логины · App»

Решение пользователя: вариант 1 по B1 и метрики по запуску App. `DispatchPollRegistry` — ключ `(userId, сессия X-Request-Id)`, без сессии — как V1;
`ApiBaseController.GetAppSession`; `MetricCollector.AddUserSession`, новые `OnlineSessions` 51 и `ActiveSessions` 15 (без миграции — `MetricId` tinyint
без справочника); `/Admin/Metrics`: Online и Active — «логины · App» (подпись `logins · App` в заголовке), Polling — запуски App, AbtoPhone без
регистрации — по запуску App. Отступления от V1 и V3 записаны в [[plan]] «Long-polling с двух ПК». Сборка и 12 unit-тестов прошли, HTTP-тесты не
запускались; сервер не опубликован. Обновлены [[bugs]] B1, [[protocol]], [[app]].

## [2026-12-03] query | что осталось по багам; B3 повторился

B3 `history-cleanup` упал второй раз (2026-12-03 07:02 UTC), очистка не прошла ни разу. Вероятная настоящая причина — внешние ключи `NO_ACTION` на
`HistoryObject` в схеме V3 (`FK_Event_HistoryObject_HistoryId`, `FK_Yard_HistoryObject_HistoryId`): запрос V1 удаляет снимки раньше событий. Других новых
ошибок с 05:46 UTC нет. Записано в [[bugs]] B3.

## [2026-12-03] fix | B3 чистка истории: причина подтверждена, исправлено и проверено на локальной БД

Причина: ключи `NO_ACTION` на `HistoryObject` — локально старый запрос даёт ошибку 547 `FK_Event_HistoryObject_HistoryId`; на проде под правило попадают
только 5 текущих снимков `Yard`. `HistoryCleanupService`: `ResetCommandTimeout` при −1, отбор в `#history`, события и снимки — одной транзакцией, события
раньше, исключение `Yard`, счётчики удалённого в лог. Проверка: копия локальной БД, снимок «до» (строки, контрольные суммы 35 таблиц, наборы Id), прогон —
удалено ровно ожидаемое (9 снимков, 5 событий), остальное без изменений; тест `22_HistoryCleanup`; 44 теста без сервера проходят. Найдено: в V1 удаление
снимков не работало никогда (NULL в `HistoryWarehouseId` под `NOT IN`) — после выкладки V3 начнёт удалять то, что V1 хранил; вопрос в [[plan]] «Решить» —
«Чистка снимков истории»; поправка посылки в [[data-migration]]. Обновлены [[bugs]] B3, [[plan]], [[data-migration]].

## [2026-12-03] decision | подсказка для пользователей AutoCall на входе; чистка снимков отложена

App `LoginDialog` и сайт `Account/LogIn`: под полями — «Using AutoCall? This is the AutoDispatch app/site. Download AutoCall at v3.myautocall.net/Download»,
как в AutoCall V3 (там — ссылка на dispatch.myautocall.net/Download). Сборки App (MSBuild) и сервера прошли, CSS (`npm run build:css`) содержит
`text-base-content/60`; страница и окно глазами не проверены. Решение по чистке снимков отложено пользователем — [[plan]] «Чистка снимков истории».

## [2026-12-03] fix | Debug: SMS и запись в CarrierView не отправляются

`BaseWebService.IsBlockedInDebug` — в Debug `SmsWebService.SendSmsAsync` и не-GET запросы `CarrierViewWebService` не уходят наружу (warning в лог,
`Failed` «Debug: … is not sent»); в Release — без изменений. Причина: локальная БД — копия боевой, `load-send-sms` раз в 5 мин слал бы SMS на настоящий
номер склада TORPEDO, создание трекера — SMS водителю. Тест `18_DebugEmail.Test02`, сборки Debug и Release прошли. [[audit]] D8.

## [2026-12-03] fix | App: сигнал второго запуска — AutoDispatch.ShowMe

`SingleInstanceWindow` (`NativeMethods.WM_SHOWME`): `RegisterWindowMessage("WM_SHOWME")` → `"AutoDispatch.ShowMe"`, как AutoCall V3 (`"AutoCall.ShowMe"`):
у пользователя, работающего в обоих приложениях, повторный запуск одного не поднимает окно другого. Мьютексы и так разные. Сборка App прошла.

## [2026-12-03] deploy | сервер и App 1.0.0.1

Удаление снимков в чистке выключено до решения (`AppSettings.HistoryCleanupSnapshots = false`, [[plan]] «Чистка снимков истории»). Перед выкладкой:
100 тестов Debug против локального `dotnet watch` (вкл. HTTP), `22_HistoryCleanup` в Release против локальной БД (снимки не удаляются, без ошибки).
Сервер: `publish-autodispatch-web.ps1`, контейнер `autodispatch.web:6487a99` перезапущен 10:56 UTC; `/Test` и `/Health` — 200, на `/Account/LogIn` подсказка
про AutoCall, ошибок после старта нет (у App — `Connection lost: 502` на время перезапуска). Тег образа — тот же `6487a99`, что у прошлой выкладки
(изменения не закоммичены): прежний образ откатом по тегу не поднять. App: `publish-autodispatch-app.ps1`, 1.0.0.1, `minimumRequiredVersion` 1.0.0.1.
Вошло: [[bugs]] B1, B3, B6, метрики «логины · App», подсказка на входе, Debug без SMS и записи в CarrierView, сигнал «AutoDispatch.ShowMe».

## [2026-12-03] query | Confirmation: «Load … was not found» — сканер ссылок Microsoft
`Load 'fabcbd8e-823a-7fd3-cf9d-78611bda8ec7' was not found` (14:28:16 UTC) — не потерянный груз: Guid подменён из груза #56373 через 10 с после
отправки письма, запрос с IP Microsoft (nginx access.log), получатель подписал по правильной ссылке. Записано в [[bugs]] «Наблюдения».

## [2026-12-03] query | App: NRE в Send SMS и «row.DataContext == null»
Заведён [[bugs]] B7: `DispatchHelper.GetMessage` — `.ToUpper()` у пустого адреса/получателя, «App Error» при SMS по доставке у
szymon@ddmlogistics.com (код V1, решение не принято). `row.DataContext == null #err` у info@agkexpress.com — проверка V1 при правом клике,
не падение, в «Наблюдения». Статусы B1 и B6 — опубликованы 2026-12-03.

## [2026-12-03] decision | B7, B8: решения пользователя
[[bugs]] B7 — вариант 1: окно Send SMS открывать с пустым полем. `row.DataContext == null #err` вынесено из «Наблюдений» в B8 — понизить
Fatal до Error, раз App не падает. Оба — со следующей доработкой App, код не менялся.

## [2026-12-03] query | логи за 2026-12-03: сводка; B9 — подпись confirmation затирается сохранением из App
За сутки (UTC): Error 685, Fatal 1, Warning 51. 87% ошибок — сбой Brokersnapshot 00:00–03:35 (уже в «Наблюдениях»). B1 после выкладки в 10:56
проверен: циклов отмены нет, остались 2 записи на обрывах сети у старых сессий App 1.0.0.0. B6 — 8 нормальных выходов, `Environment.Exit` нет.
B2, B4, B5 не повторялись. B3 — первый прогон после выкладки 2026-12-04 около 07:00 UTC. Новый [[bugs]] B9: `Load … is not confirmed` на Download
груза 56387 через 33 с после подписи — `SaveLoad` из App со старой копией вернул `ConfirmedDate`/`ConfirmedFile` в NULL (код как в V1). С 2026-12-02
потеряно 7 подписей из 85 (6 грузов lukasz@gta-network.com); решение не принято. Медленная загрузка повторилась на DESKTOP-PA51SUV (`LoadLoads`
63–122 с, 4 запуска) — в «Наблюдениях»; посмотреть nginx `access.log` не удалось (ssh не разрешён в этой сессии).

## [2026-12-04] query | B10: медленный старт App — ответы API без сжатия
По nginx `access.log` за 2026-12-03: на запуск App у lukasz@gta-network.com — `ActualCompany` 3,7 МБ, `LoadDatCompanies` 8,9 МБ, `LoadLoads` ~21,6 МБ;
у agkexpress `LoadLoads` 33 МБ. ПК DESKTOP-PA51SUV (46.173.100.37) получает ~200–230 КБ/с — отсюда 63–122 с. В nginx `gzip_types` закомментирован
(JSON не сжимается), App не шлёт `Accept-Encoding`; в V1 и V3 так же. Заведён [[bugs]] B10, решение не принято. Медленная загрузка из «Наблюдений»
перенесена в B10.

## [2026-12-04] query | что исправлено сегодня; B3 проверен; варианты B10; коммит SMS 03be696
Сегодня в коде один коммит — 03be696 (2026-12-04 06:34 UTC): `SmsWebService` — Bandwidth через OAuth 2.0 Client Credentials (токен
`api.bandwidth.com/api/v1/oauth2/token`, кэш на час), секреты `Sms:Bandwidth:ClientId`/`ClientSecret` вместо `User`/`Password`. Локальный `master` =
03be696, на `origin` не отправлен (ahead 1); сервер сегодня не перезапускался — на проде старая версия. Перед выкладкой — новые ключи
в `appsettings.Production.json` на хосте; записано в [[deploy]] «Секреты». [[bugs]] B3: первый прогон после выкладки в 07:01 UTC — `Successed`,
удалено 0, 1 мин 19 с — проверено. B10: варианты дополнены — файл сайта nginx (общий `nginx.conf` не трогать), обе половины нужны вместе, App можно
выпустить с B7 и B8, вариант сжатия в `Program.cs`. Лог за 2026-12-04 до 09:20 UTC — ошибок нет, обрывы сети у старой сессии lukasz — в «Наблюдениях».

## [2026-12-04] fix | B7 окно Send SMS при пустом адресе, B8 Fatal → Error
По решениям 2026-12-03. [[bugs]] B7 (App Error при Send SMS, если в грузе пустой адрес или получатель): `DispatchHelper.GetMessage` —
`?.ToUpper()` у `ShipperCompany`, `OriginAddress`, `OriginCity`, `ReceiverCompany`, `DestinationAddress`, `DestinationCity` во всех четырёх
шаблонах (12 вызовов); окно открывается, пустое поле — пустая строка в тексте SMS. B8 (Fatal `row.DataContext == null` при правом клике по строке
доски): `DispatchBoardBase` — `_l.f` → `_l.e` только у этой проверки. Сборка `AutoDispatch.sln` (MSBuild VS 18) — 0 ошибок. В UI не проверено,
App не опубликован — уйдёт со следующей публикацией.

## [2026-12-04] deploy | App 1.0.0.2; сервер не выложен — ошибка в конфиге на хосте
App: `publish-autodispatch-app.ps1`, 1.0.0.2, `minimumRequiredVersion` 1.0.0.2 (обязательное обновление); на `/Download/AutoDispatch.application` —
1.0.0.2. Вошло: [[bugs]] B7 (окно Send SMS при пустом адресе или получателе), B8 (Fatal `row.DataContext == null` → Error). Изменения App не закоммичены.
Сервер (к выкладке — только коммит 03be696, SMS через OAuth Bandwidth) собран в Release, 0 ошибок, но **не выложен**: в
`/home/autodispatch/config/appsettings.Production.json` на хосте (правился 2026-12-04 06:42 UTC — добавлены `ClientId`/`ClientSecret`) в строке 39
после `"Password": "…"` нет запятой перед `"ClientId"`. .NET такой JSON не читает (комментарии и висячие запятые допускает, пропуск запятой — нет),
перезапуск контейнера оставил бы сайт лежать. Работающий контейнер `autodispatch.web:6487a99` читал файл при старте 2026-12-03 — сейчас не затронут.
Правка файла на хосте заблокирована правилами доступа сессии — ждёт пользователя. Проверка после правки — разбор JSON с пропуском `//`-строк.

## [2026-12-04] deploy | сервер 03be696 — SMS через OAuth Bandwidth
Пользователь поставил запятую в строке 39 `appsettings.Production.json` на хосте (09:43 UTC); разбор как в .NET — JSON OK, ключи `Sms:Bandwidth:ClientId`
и `ClientSecret` заполнены (`User`/`Password` остались, сервер их не читает). Токен Bandwidth по новым ключам с хоста — HTTP 200, `expires_in` 3600
(SMS не отправлялась). `publish-autodispatch-web.ps1`: контейнер `autodispatch.web:03be696` перезапущен 09:46 UTC; `/Test` (version 03be696),
`/Health`, `/Account/LogIn`, `/Download/AutoDispatch.application` — 200; после старта в логе только `Connection lost: 502` у одной сессии App на время
перезапуска. Откат — образ `autodispatch.web:6487a99`. Реальная отправка SMS после выкладки не проверена — первая SMS из App покажет.

## [2026-12-04] query | SMS после выкладки 03be696 проверена; «read only» в карточке разбитого груза
Тестовая SMS из App 1.0.0.2 (окно Send SMS в карточке груза) в 09:59:28 UTC: `SMS sent to …` — Bandwidth принял (OAuth-токен, from +14062999164,
1 сегмент, id сообщения в Details). Доставку подтверждает только телефон. Серые поля Pickup…Del # в карточке груза #3 — не read only: груз
разбит (`ContainerType` Quantity/Distance, дочерние #3/1 и #3/2), блок остановок выключен `IsEnabled="{Binding Container, …Inverse…}"` — как в V1
(`EditContainerLoadControl.xaml`); остановки и SMS по ним — в карточках дочерних грузов справа.

## [2026-12-07] query | лог 2026-12-04 10:00 – 2026-12-07 05:00 UTC
Error 118 (все 2026-12-04), Fatal нет. Почти всё — сбой Brokersnapshot `geo/google/latlng` 17:02–17:40 UTC и `LoadNameOfLocation` от него; в то же
окно таймауты keeppingin `TimeZone_Get` (`SaveLoads` agkexpress по 10 с). Новый [[bugs]] B11: Census с пустым фильтром — Brokersnapshot 500
«Missing required parameters» (как в V1). B10 — повтор на PA51SUV (113 с) и второй ПК lukasz (PC/PCCC, Windows 8.1, `LoadLoads` 266,6 с, ≈ 82 КБ/с).
B9 — 34 подписи без потерь; пропавшая подпись 56392 — снятие карриера в App (законный сброс). B3 — прогоны 12-05 и 12-06 без ошибок. B7, B8 не
повторялись, все запуски App — 1.0.0.2. Остальное (медленные письма в `SaveDatCompany`/`ConfirmationSend`, трекер после снятия карриера, старая
ссылка Confirmation, софтфон) — в «Наблюдениях».

## [2026-12-07] decision | B3, B5, B9, B10, B11: решения пользователя; страница доработки логирования
B3 — снимки истории не удалять, оставить как есть (`HistoryCleanupSnapshots = false`, [[plan]] «Чистка снимков истории»). B5 — писать пользователя и
сессию в ошибках `ExceptionHandler`, в составе доработки логирования. B9 — сначала логировать каждый сброс подписи и разобрать (старая копия или
законное действие, из какого окна), исправление — по результатам; восстановление 6 грузов не решено. Законных сбросов в App пять (смена ставки,
удаление файла подписи, Delete Confirmation, снятие карриера, Undo) — варианты B9 уточнены. Сервер отличит старую копию по `LastModifiedDate`
пришедшего груза против БД (App возит поле туда и обратно). B10 — сжимать (вариант 1), отступление записано в [[plan]] «Сжатие ответов API». B11 —
при пустом фильтре в окне Census показывать пояснение и не отправлять запрос; подтверждено по коду: сейчас при неудаче остаётся список последнего
удачного поиска. Новая страница [[logging]]: задача доработки логирования (действия пользователей от 2026-12-02 + сбросы подписи + B5).

## [2026-12-07] decision | B11: сообщение и при других ошибках поиска Census; какие ошибки возможны
Пользователь решил показывать сообщение в окне Census of Companies при любой ошибке поиска. В [[bugs]] B11 — таблица из 7 ошибок цепочки
App → `Api/Census/Search` → Brokersnapshot (пустой фильтр, таймаут 60 с, 5xx Brokersnapshot, ключ Brokersnapshot, нет связи, 500 сервера,
истёкший вход) со сверкой по логу с 2026-12-01: в поиске была только ошибка пустого фильтра. Предложено (ждёт подтверждения): очищать список,
одно общее сообщение, сырой текст ошибки — в лог App. Тот же поиск в карточке груза, Carrier History и Create Invoice при ошибке молчит — не решено.

## [2026-12-07] decision | B11: ошибки поиска компаний — сообщение пользователю и текст в лог, во всех местах поиска
Пользователь подтвердил предложенное: в окне Census при ошибке очищать список, показывать одно общее «Company search failed. Try again later.»,
сырой текст — в лог App. Так же — в автоподборе брокера (карточка груза, Carrier History), поиске по MC# в карточке груза и Create Invoice.
Только App, сервер не меняется; не сделано, нужна публикация App. Кандидат [[logging]] о потерянном тексте `Filter_TextChanged` закрыт этим решением.

## [2026-12-07] deploy | B10: сжатие ответов API — nginx на хосте, App 1.0.0.3
nginx: в `server` сайта `gzip_types application/json`, `gzip_proxied any`, `gzip_comp_level 5`, `gzip_vary on` — в репозитории и на хосте
(вставкой в файл после certbot, копия прежнего — `/home/ubuntu/dispatch.myautocall.net.conf.bak-20261207`), `nginx -t`, `reload`; сайт, V3 и
Safer отвечают. App: `AutomaticDecompression = GZip | Deflate` для `AddApi` и `EngineDataService` (`App.xaml.cs`), сборка без ошибок,
опубликовано 1.0.0.3 (`minimumRequiredVersion` 1.0.0.3). Сервер не менялся. Проверка — по `access.log` (размер ответов `/Api/Dispatch/Request`,
`/Api/ActualCompany`) и времени `LoadLoads` после первых запусков 1.0.0.3 ([[bugs]] B10 «Как проверить»).

## [2026-12-07] check | B10: сжатие на запуске App 1.0.0.3 (pilipenko)
По `access.log`: запуск pilipenko 1.0.0.3 против его запуска 1.0.0.2 2026-12-04 с того же IP — ≈ 38,1 МБ → ≈ 3,56 МБ (в 10,7 раза); `LoadLoads`
25,3 МБ → 2,29 МБ, `Api/Settings` 181 КБ → 17 КБ, `Api/ActualCompany` 627 КБ → 171 КБ (логотипы). Ошибок в сессии нет. Время на медленной
сети — по следующим запускам lukasz ([[bugs]] B10).

## [2026-12-07] query | B10: что ещё ускорить старт App, быстрая ли БД
БД и сервер не узкое место: `Slow request` сервера (от 5 с) для `LoadLoads`/`LoadDatCompanies` не было ни разу, на быстрой сети `LoadLoads` с 25 МБ —
2–3 с. Постоянно открытый App под lukasz — 1.0.0.0 с 2026-12-02 на ПК с быстрым стартом (не медленные PA51SUV/PCCC). У Torpedo 65 % грузов
запуска — `Billed`/`Canceled1` старше года на Carrier Accounting (у DDM ~85 % — `Canceled1`), логотипы 22 компаний ~1,9 МБ не сжимаются.
Варианты (не решено) — в [[bugs]] B10: убрать старые грузы с ACCOUNTING, уменьшить логотипы, в App грузить ASSIGNED LOADS первыми.

## [2026-12-07] decision | B10: доски ACCOUNTING грузить в фоне, с индикатором загрузки
Пользователь решил делать вариант 3 (пока не делать): сначала грузы ASSIGNED LOADS, ACCOUNTING — отдельным запросом в фоне; на досках ACCOUNTING до
прихода списка — индикатор как при входе в App с объёмом загруженного. «X из Y строк» невозможно без нового метода сервера (контракт) — только объём
в МБ во время загрузки и число грузов после. Строка в [[plan]] «Доски ACCOUNTING грузятся в фоне» — что сделать и что учесть (последовательная
очередь `EngineManager`, события long-polling до прихода списка).

## [2026-12-07] decision | Доски ACCOUNTING в фоне: текст индикатора и что учесть
Индикатор на досках ACCOUNTING — просто «Loading accounting loads…» (без объёма и счётчика строк). В [[plan]] «Доски ACCOUNTING грузятся в фоне»
расписано, что учесть при реализации: одна последовательная очередь `EngineManager`, события long-polling раньше фонового ответа, грузы,
переходящие между досками во время загрузки, статистика доски, ошибка фонового запроса.

## [2026-12-07] query | нерешённые баги, отложенные задачи, расхождения wiki с кодом
Сводка по [[bugs]], [[plan]], [[logging]], [[audit]], [[aws-host]], [[deploy]]. Статусы B1, B3, B5–B8, B10, B11 сверены с кодом — совпадают.
Устаревшие места wiki (не исправлены, ждут решения пользователя): [[web-logic]] шапка и «Открыто» (БД, миграция `Signature`), [[plan]] §3 «не сделано:
запуск против БД», §7 «Осталось», §8 без отметки, строка «Long-polling с двух ПК» — «сервер не опубликован», [[app]] «Осталось» 1–2, [[aws-host]]
«Шаги переезда» п. 4 — «досинк не сделан» (сделан 2026-12-02), [[aws-host]] — копия `/home/autodispatch/files` на старом хосте «пуст» против
~274 ГБ по [[log]], [[web]] «Что осталось от V3» — Identity int-ключи (в коде Guid), [[deploy]] «уточнить» `proxy_read_timeout` (ожидание 30 с,
nginx 120 с), [[audit]] C — «ни один пункт на хосте не проверялся», комментарий `HistoryCleanupService` «до решения пользователя».

## [2026-12-07] lint | устаревшие места wiki исправлены (по сверке выше)
По просьбе пользователя. [[web-logic]] — шапка (копия DDM, бой с 2026-12-02) и «Открыто» (открыт только ключ OpenAI); [[plan]] — §3, §7 (вход
работает, сверка с V1 отдельным шагом не записана), §8 «Сделано 2026-12-01/02» с тем, что по wiki не сделано (webhook CarrierView, бэкап
документов, копия на старом хосте, `_MigrateHistoryKeep`), строки «Перенос документов» и «Long-polling с двух ПК»; [[app]] «Осталось»;
[[aws-host]] — шаг 4 переезда, состояние на 2026-12-01, список 721 файла; [[data-migration]] — досинк №2 и удаление `/home/safer/temp/Files`;
[[web]] — Identity на Guid; [[deploy]] — `proxy_read_timeout` 120 с больше `EventWaitTimeout` 30 с; [[audit]] C — что проверено на хосте;
[[index]] — строка web-logic. Комментарии в коде `AppSettings.HistoryCleanupSnapshots` и `HistoryCleanupService` — «решено не включать».
Не тронуто (это открытые вопросы, а не устаревшие места): Collation, бэкап `/files`, `GmailSmtp` — «уточнить».

## [2026-12-07] query | сверка этапа 7, GmailSmtp, Collation
GmailSmtp — закрыт (пользователь: у каждой компании свой SMTP): в V1 `GmailSmtpHost/Port` читает только `AutoCallEmailService` (модуль AutoCall),
в коде V3 настройки нет — [[deploy]] «Секреты», [[v1-inventory]]. Collation — проверено через MCP: `autodispatch` и `autodispatch_log` —
`Latin1_General_100_CI_AI_SC_UTF8`, `autocall` — `SQL_Latin1_General_CP1_CI_AS`; ошибок `truncated` в логе с 2026-12-02 нет; закрытие строки
в [[plan]] «Решить» — ждёт подтверждения пользователя. Сверка с V1 под одним пользователем (критерий этапа 7) не проводилась, проверка была на
локальной копии ([[app-testing]]); как записать критерий — ждёт решения пользователя.

## [2026-12-07] decision | критерий этапа 7 выполнен заменой; Collation — UTF-8
Пользователь подтвердил оба варианта. Критерий этапа 7: цикл груза — на локальной копии DDM ([[app-testing]]), данные — счётчики при финальном
переносе 2026-12-02; сверка бордов бок о бок с V1 не проводилась, после закрытия V1 не нужна — [[plan]] этап 7, [[app]] «Осталось». Collation
`autodispatch` — оставлен UTF-8 `Latin1_General_100_CI_AI_SC_UTF8`, строка [[plan]] «Решить» закрыта. [[index]] обновлён.

## [2026-12-07] query | логирование: что пишется, что решено, что можно добавить
Сводка по коду и [[logging]]. Найдено: `Slow request … 0 bytes` в App — `EventResponseWrapper.Size` нигде не заполняется (всегда 0);
вызовы `_l.e("…", строка)` без места подстановки — только 5 мест поиска компаний, все уже в [[bugs]] B11. Предложены кандидаты (не решено):
номер объекта в `Dialog opened`, время старта App одной записью, размер ответа в `Slow request`, тело webhook CarrierView без груза ([[bugs]] B4)
и позиции по грузу без карриера, `error_message` Google ([[bugs]] B2), грузы, переведённые в Waiting фоновой задачей, дифф Dispatch Companies.

## [2026-12-07] decision | логирование: семь дополнительных записей
Пользователь добавил в задачу доработки логирования все семь кандидатов — [[logging]] п. 4: номер объекта в `Dialog opened` у окон груза, карриера
и брокера (меняет решение 2026-12-02 «без номера», [[plan]] «Действия пользователей App в логе»), `Startup: boards ready in N s` с запросами старта,
размер ответа в `Slow request` (`EventResponseWrapper.Size`), webhook CarrierView без `load` — Warning с сырым телом ([[bugs]] B4 решён вариантом 1)
и позиции по грузу без карриера, `error_message` Google в Distance ([[bugs]] B2 вариант 2), перевод в Waiting фоновой задачей, изменённые поля
Dispatch Companies без паролей и токенов. [[bugs]] B2, B4, B10 и [[index]] обновлены.

## [2026-12-07] check | B10: старты lukasz на App 1.0.0.3
PA51SUV: `LoadLoads` 9,9 / 15,5 / 6,5 с вместо 63–122 с; три других ПК — без медленных запросов. PCCC не запускался. Старая сессия 1.0.0.0 открыта.
Замечено: `latlng` Brokersnapshot 500 на точке 40.76709, -80.7282 при каждом старте ([[bugs]] B10).

## [2026-12-08] query | latlng 40.76709, -80.7282; ошибки за 2026-12-07; «Truckstop is not logged in»
`latlng` — единичный сбой Brokersnapshot 17:26 UTC: событие положения разошлось по 4 App lukasz, 6 одновременных запросов на одну точку, 500 и
таймауты; не «при каждом старте», как было сказано в проверке B10 (исправлено). Других ошибок AutoDispatch за день нет, предупреждения — обрывы
сети у старой сессии lukasz 1.0.0.0. «Truckstop is not logged in» — AutoCall V3 (`autocall_v3_log`, 7 записей, dispatch@oldjamesfreight.com),
вне AutoDispatch. Записано в [[bugs]] «Наблюдения».

## [2026-12-08] query | latlng 40.76709, -80.7282 и ошибки с 2026-12-07 05:00
`latlng` — разовый сбой Brokersnapshot 2026-12-07 17:26 (10 с): webhook CarrierView обновил положение трака, 5 открытых App lukasz и webhook
запросили адрес одной точки параллельно; в 17:33 адрес получен. Исправлена запись 2026-12-07 («при каждом старте» — неверно). Кандидат —
объединять одинаковые одиночные запросы адреса. Других ошибок за сутки нет — [[bugs]] «Наблюдения».

## [2026-12-08] code | доработка логирования — сделано в коде, не опубликовано
Все пункты [[logging]]: лента действий сервера (`DispatchRequestDescriber` в `ApiDispatchController`), App — `MessageBoxEx`, окна `BaseDispatchDialog`
(с объектом у окон груза, карриера, брокера), главное окно; `Confirmation reset` (`ConfirmationResetLog`, сохранение и Undo, метод —
`ServicesHost.DispatchRequestName`); UserName и Session в `ExceptionHandler` ([[bugs]] B5); `Startup: boards ready` (`StartupLog`), размер ответа в
`Slow request`; webhook CarrierView без `load` — Warning с сырым телом ([[bugs]] B4), позиции по грузу без карриера; `error_message` Google ([[bugs]] B2);
`LoadWaiting`; изменённые поля Dispatch Companies. Сверх задачи: ошибка сохранения, показанная в самом окне (`Dialog X error shown`), и выбор
компании в главном окне. Тест `23_ActionLog`, весь набор 104/104 против локального сервера, App собирается MSBuild. Публикация — по решению пользователя.

## [2026-12-08] test | доработка логирования — проверка на локальном сервере
Сервер в Debug на копии БД: тесты 104/104; вживую проверены п. 2 (сброс подписи при SaveLoad старой копией — B9 воспроизведён — и при Undo),
п. 3 (Session в ExceptionHandler), п. 4.4 (webhook без load), п. 4.2 (старт App 15.7 с). Найден артефакт теста 22_HistoryCleanup (событие со
снимком 0x00 роняет EventNotificationAsync у открытого App DDM). Обновлены logging («Проверено вживую»), bugs (B9).

## [2026-12-08] test | доработка логирования — ручная проверка App
Лента сессии App в порядке (порядок — по ClientTime, TimeStamp — время пачки). Окно груза писало `closed` вместо OK/Cancel (немодальное) —
исправлено (`LogResult`, номер груза в `closed`). Вопрос удаления груза не пишется: ~97 прямых `MessageBox.Show` в обход `MessageBoxEx`. logging обновлён.

## [2026-12-08] test | B9 воспроизведён руками в App
Локальный сервер, груз 13131: карточка открыта до подписи → подпись на /Confirmation → Save в той же карточке → `Confirmation reset … SaveLoads`
(`appCopyIsOlder: true`), дата Confirmed пропала. Источник B9 — карточка груза, открытая до подписи. Обновлён bugs (B9).

## [2026-12-08] test | B9 контрольный прогон; новый B12
Карточка, открытая после подписи, подпись не стирает — B9 только при карточке, открытой до подписи. Груз 13131 возвращён без подписи.
Новый B12 — зависание карточки груза при Ctrl+C/Ctrl+V в комментарии (не разобран, нужен стек). Обновлены bugs, index.

## [2026-12-08] code | лента App: MessageBoxEx.Show и команды доски; B9 — следить по логу
`MessageBox.Show` → `MessageBoxEx.Show` (92 вызова, вопрос с ответом в лог); `Command.Execute` пишет `Action {Команда}: load …` (82 команды, имя
через nameof). App собирается (0 ошибок CS), в UI не проверено. B9 решено пока не исправлять — следить по `Confirmation reset` после публикации,
SQL-счёт в bugs. Обновлены logging (п. 1 «Дополнено»), bugs (B9).

## [2026-12-08] test | лента App: команды и вопросы проверены; п. 4.6 проверен
`Action DeleteConfirmation/DeleteBOL/DeleteLoad` + `UI question … — No` записаны; кавычки вокруг ответа убраны. LoadWaiting: груз 22 переведён
задачей в Waiting1, запись есть, груз возвращён. Осталось руками: п. 4.7, сообщения только с OK. logging обновлён.

## [2026-12-08] test | п. 4.7 проверен; новый груз — сбой keeppingin 502
Dispatch Companies: `workEmail` «старое -> новое», `smtP_Password` — «changed». Новый груз на Carrier Dispatch: лента `Action CreateLoad` →
окно → `UI alert`/`UI error` проверок формы → `Dialog EditLoadDialog error shown: … 502` — сервис часовых поясов keeppingin.com кратковременно
недоступен (повтор — 200). В бою 3 таких сбоя за неделю. Записано в bugs «Наблюдения».

## [2026-12-08] deploy | публикация логирования: сервер 38495a0, App 1.0.0.4
Сервер `38495a0` на 3.147.173.23 (`/Test` — ok, Production), App 1.0.0.4 ClickOnce с `minimumRequiredVersion` 1.0.0.4 (обязательное обновление
при запуске). Статусы logging, B2, B4, B5, B9, plan, index — «опубликовано».

## [2026-12-09] query | логи за 2026-12-08 00:00 – 2026-12-09 04:46 UTC: первый день нового логирования
Error 27, Fatal нет, Warning 147. [[bugs]] B9 повторился один раз из 37 подписей — груз 56434 (lukasz): карточка груза открыта за 8 с до подписи,
OK через 27 с стёр подпись, Download карриера — `is not confirmed`; лента сессии подтверждает сценарий ручного воспроизведения. Остальные 11 сбросов
законные (снятие карриера, смена ставки, повторная отправка). Новые: B13 — `Secrets:Map:Key` на проде не base64, `MapService` падает в конструкторе,
карта выбора места у agkexpress — 500 (9 раз); B14 — OpenAI 401 на `ExtractLoadFromPdf` (ключ V1 недействителен, в конфиге с `@"`). B10: старт App
8–26 с. Трекер 56420 после снятия карриера — 83 warning. Сводка дня — [[bugs]] «Наблюдения».

## [2026-12-09] ops | B13 ключ карты заменён, контейнер перезапущен; B14 синтаксис ключа OpenAI
Пользователь задал новый `Secrets:Map:Key` и убрал `@"` из ключа OpenAI на хосте; `docker restart autodispatch.web` (образ `a0620eb`). Проверено:
сервер поднялся без ошибок, `/Test` — 200, `/Map?r=AAAA` — 403 `Map link invalid` (ключ читается). [[bugs]] B13 — исправлено, B14 — ждёт ключ.

## [2026-12-09] code | B15 принудительное обновление App — сделано в коде, не опубликовано
Как AutoCall V3: `SignIn` старой версии — 426 с текстом `AppVersionHelper`. Отступление от V3: `AppVersionMiddleware` — 401 на `/Api/*` запущенному
старому App (кроме `Api/Account`, `Api/Logs`, `Api/Metrics`, браузера и мастер-входа — claim `Master`), App сам показывает окно входа и закрывается.
`DownloadService.MinimumVersion` как V3. Тест `24_AppVersion` (в т.ч. против локального сервера с временным манифестом), весь набор — 108 из 108.
[[plan]] «Принудительное обновление App», [[bugs]] B15.

## [2026-12-09] query | B9 — варианты пересмотрены; B16 — трекер после снятия карриера
B9: копия до подписи отличается от законного сброса по `LastModifiedDate` копии против `ConfirmedDate` (2026-12-08: 11 законных — 0 с, B9 — 27,6 с) —
новый вариант 1 «копия, взятая до подписи, подпись не стирает». 56434 не восстанавливать (пользователь). B16 из «Наблюдений»: трекинга грузов
без карриера нет (позиции за 3 дня — только 56420), варианты выключения трекера; решение не принято.

## [2026-12-09] query | B13: карта на проде — ключ Google Maps JS V1 не разрешён для dispatch.myautocall.net
После замены `Map:Key` `/Map` из App открывается, но подложка Google — «didn't load Google Maps correctly». На проде `GoogleMap:JsKey` —
ключ V1 `AIzaSyD5…` (ограничен referrer сайта V1); локально он давал `RefererNotAllowedMapError`, проверка шла с ключом V3, на прод не перенесённым.
Нужно разрешить `https://dispatch.myautocall.net/*` в Google Cloud Console или поставить ключ V3. [[bugs]] B13.

## [2026-12-09] ops | B13: ключ Google Maps JS V3 на проде, контейнер перезапущен
Пользователь поставил в `GoogleMap:JsKey` ключ V3 `AIzaSyCM…`; `docker restart autodispatch.web`, `/Test` — 200, ошибок при старте нет. Подложку
карты проверить в App. [[bugs]] B13.

## [2026-12-09] query | карта работает (B13 закрыт); Show Trip груза 9884 — история трейлера за 2 месяца
Подложка Google на проде с ключом V3 загружается — [[bugs]] B13 закрыт. Show Trip груза 9884 (2023) рисует полосу маркеров CA → IL: 758 точек
истории из V1, позиции трейлера писались в груз, оставшийся на доске Dispatch, ещё 2 месяца после доставки; маркеры — как V1. Варианты
отступлений — [[public-site]] «История положений груза».

## [2026-12-09] fix | маркеры карты — четверть круга при сотнях точек
SVG иконки маркера без `width`/`height`: при множестве маркеров Google рисует их в canvas и обрезает. Добавлен размер в `map_controller.icon()` и
`map_common.ts`. Проверено headless Edge на грузе 9884 (до — четверть, после — целые круги). Нужна публикация сервера. [[public-site]].

## [2026-12-09] decision | Show Trip: история положений — как в V1
Пользователь проверил карту после правки маркеров («карта ок»); историю груза показывать всеми точками маркерами, как в V1, без отступлений.
[[public-site]] «История положений груза».

## [2026-12-09] fix | B9 вариант 1 — копия груза до подписи не стирает подпись (в коде, не опубликовано)
Решение пользователя: вариант 1, 56434 не восстанавливать. `ConfirmationKeep.Apply` перед `ConfirmationResetLog.Write`: по времени копии App
против серверных дат отправки и подписи возвращает файл confirmation, отправку и подпись; правки карточки сохраняются; смена карриера и
замена/удаление файла в карточке — сброс, как раньше. Warning `Confirmation kept`. Тест `25_ConfirmationKeep`, 10 из 10 (без сервера).
[[bugs]] B9, [[plan]], [[logging]].

## [2026-12-09] test | B9 проверен руками локально — подпись осталась
Груз 13131: карточка открыта после отправки, карриер подписал, OK в карточке — `Confirmation kept … SaveLoads` (`kept: signature`, копия старше
на 71,8 с), подпись в БД на месте, карриер скачал подписанный документ. Письмо сначала не уходило — `SMTP_Password` локальной компании затёрт
при проверке п. 4.7 2026-12-08, пользователь ввёл заново. [[bugs]] B9.

## [2026-12-09] fix | B16 — сервер выключает трекер CarrierView у груза без карриера (в коде, не опубликовано)
Решение пользователя: вариант 1 на сервере, автоматическое выключение — в лог. Webhook: позиция по грузу без карриера → `DisableCarrierViewTracker`
от системного пользователя, позиция не пишется; Warning `Tracker disabled automatically: load N …, last load change … by …`, отказ —
`Tracker auto-disable failed …` (`_l.e` не пишет `InfoException` — поэтому `_l.w`). Тест `26_TrackerWithoutCarrier` (Debug — CarrierView
не вызывается), весь набор 113 из 113. Как трекинг виден в App — колонки Tracker на досках Broker. [[bugs]] B16, [[plan]], [[logging]].

## [2026-12-09] query | Speed Freight Inc не перенесена — нет событий d_Event с 2026-05-18
Клиент AutoCall (11 пользователей, входы в App до 2026-11-24), dispatch не пользовался с 2020 (37 грузов, последнее событие 2023-06-14) —
вне отбора «активные компании». Попыток входа в AutoDispatch с `@speedfreightinc.com` в `autodispatch_log` нет. [[data-migration]].

## [2026-12-09] decision | перенос компании после запуска; пользователи — все allowed без окна по входу, blocked — нет
Пользователь: логины заводятся заранее и выдаются новым сотрудникам — окно «вход за год» не применять. Blocked (`VerifyId = 3`) по-прежнему
не переносить. Написан `DataBase/migrate company from autocall.sql` (только вставка, FK включены, на сухую по умолчанию); проверен на
`autocall_local` → `autodispatch_local` (Speed Freight, UA LOGISTICS) и select'ами на боевой. На боевой не запускался — его запускает пользователь
под sa. Неперенесённые пользователи перенесённых компаний: allowed с ролью — одна Nina (DDM), blocked — 79. [[data-migration]], [[plan]].

## [2026-12-09] deploy | сервер `fcfdfc3` — B9, B15, B16, маркеры карты
`Scripts/publish-autodispatch-web.ps1`, контейнер `autodispatch.web:fcfdfc3` запущен в 09:19:55 UTC; `/Test` 200, `/health` OK, ошибок после
старта нет, исправление маркеров отдаётся в `build/app.js`. Минимальная версия App в манифесте — 1.0.0.4, запусков старше с 2026-12-08 нет.
B16 на настоящем CarrierView: 09:23:13 `Tracker disabled automatically: load 56420 …, tracker 109860` — `TrackerId` у груза NULL, новая позиция
не записана. Статусы в [[bugs]] (B9, B15, B16), [[plan]], [[public-site]], [[index]] — «опубликовано».

## [2026-12-09] query | B2 повтор — Distance REQUEST_DENIED с 13:03 UTC
39 ошибок `/Api/Dispatch/Helpers/Distance` (lukasz 6fe9b7, 9d8bda; agkexpress 12088f), Google: IP `3.147.173.23` не разрешён для ключа. Distance
работал до 2026-12-08 22:03 (все новые грузы с расстоянием), сломался между 03:20 и 13:03 UTC 2026-12-09 — в окно правки конфига на хосте по B13/B14.
Версии: в `GoogleMap:Api` попал ключ V3 `AIzaSyCM…` (браузерный) или изменены ограничения ключа в Google Cloud Console. Проверка — у пользователя
на хосте. [[bugs]] B2.

## [2026-12-09] ops | B2 повтор исправлен — перезапуск контейнера после правки конфига
Пользователь поправил конфиг на хосте и перезапустил `autodispatch.web` (14:49:37–14:49:55 UTC). Ошибок Distance после старта нет; первый новый
груз (14:50:31, Marysville → Chicago) — Distance 297. 12 грузов за 13:03–14:47 без расстояния. [[bugs]] B2.

## [2026-12-09] update | B2 — причина подтверждена: в `GoogleMap:Api` был ключ V3
Пользователь: в `GoogleMap:Api` на проде стоял `AIzaSyCM…` (браузерный ключ V3, попал при правке B13), возвращён серверный ключ V1 `AIzaSyAN…`.
[[bugs]] B2 — версия 1; [[deploy]] «Секреты» и `appsettings.Production.json.example` — `JsKey` и `Api` разные ключи, блок из Development не копировать.

## [2026-12-10] query | логи за 2026-12-09 04:46 – 2026-12-10 04:38 UTC; дыра в B15
Error 79, Fatal нет, Warning 187; 407 сохранений, 83 `ConfirmationSend`, 40 подписей. B2 — 42 (исправлено в 14:49). **B15 не закрывает старые
App:** у `EngineDataService` нет User-Agent, `Api/Dispatch/Request`/`Response` проходят проверку версии — App 1.0.0.0 (0c783d) сохранял грузы
21:22–21:43, отказ получали только поиск и настройки, окна входа не было; варианты 1 + 2 (User-Agent в App и отказ пустому User-Agent на
сервере) — не решено. B11 повторился у lukasz (3). B9 не повторился (11 законных сбросов). Обрывы связи — сеть офиса lukasz 20:53–21:06 и
два App на ночь. `dj@pakilogisticsllc.com` — 4 неудачных входа: PAKI Logistics (AutoCall, dispatch 2 дня в 2025-08) не перенесена.
[[bugs]] B11, B15, «Наблюдения».

## [2026-12-10] query | B15 — сон ПК: App заморожен, версию сам не проверяет; сервер видит старую версию через 1 с после пробуждения, дыра только в User-Agent

## [2026-12-10] query | B15 — как принудительное закрытие выглядит для пользователя: session expired → вход с паролем → текст 426 → Cancel → «Пуск»; риск потери несохранённой карточки

## [2026-12-10] update | B15 — дыра закрыта в коде (варианты 1 + 2, решение пользователя): User-Agent у EngineDataService, LogsApi, MetricsApi; сервер — пустой User-Agent = 1.0.0.4; тест 24_AppVersion против локального сервера, 115 из 115; не опубликовано — нужен сервер и App 1.0.0.5 с обязательным обновлением. [[bugs]] B15, [[plan]]

## [2026-12-10] update | B11 — сделано в коде: окно Census (пустой фильтр — подсказка без запроса, ошибка — общее сообщение), «Search failed» у полей Broker и MC# карточки груза и на Carrier History, Alert в Create Invoice; текст ошибки в лог App; сборка App, в UI не проверялось; выйдет с App 1.0.0.5. [[bugs]] B11, [[logging]]

## [2026-12-10] update | B11 — автоподбор брокера (карточка, Carrier History) и поиск по MC#: пользователю ничего, только текст ошибки в лог (решение пользователя: «Search failed» пугает); окно Census и Create Invoice — с сообщением. [[bugs]] B11

## [2026-12-10] update | B11 — исправлено: `_l` форматирует через String.Format, а не шаблон Serilog — `{Error}` давал в логе «failed: {Error}» без текста (видно в локальном логе при ручной проверке), заменено на `{0}`. Ручная проверка: окно Census, автоподбор, MC# — работают; Create Invoice не проверен — сервер на шаге 4 был с нормальным токеном. [[bugs]] B11

## [2026-12-10] query | B11 ручная проверка Create Invoice: поиск FMCSA не уходит — у копии груза 9088 в App нет MC# (сервер отдаёт грузы без MC# брокера, App дописывает из списка брокеров при загрузке, как V1); опасение о стирании MC# брокера при сохранении на проде не подтвердилось (21 брокер с 2026-12-01). [[bugs]] B11

## [2026-12-10] update | B17 (новый) — груз на доске без MC# и контактов брокера/клиента (LoadCompanyNames пишет только имя); поправка к записи выше: сверка «21 брокер без потерь» была по перевозчикам (тип 2, 18), брокеры (тип 1) не менялись с 2026-07-22, грузов с брокером с 2026-12-01 нет. Ветка Alert в Create Invoice (B11) вручную не проверяема до B17. [[bugs]] B11, B17

## [2026-12-10] update | B17 сделан (вариант 1): LoadCompanyNames пишет в груз MC# и контакты брокера и контакты клиента; тест 27_LoadCompanyNames, сервер 116/116; не опубликовано, вручную в App не проверено. [[bugs]] B17, B11

## [2026-12-10] update | B17 и B11 проверены вручную локально: MC# 273 у груза 9088, окно Create Invoice, текст ошибки в логе App. [[bugs]] B11, B17

## [2026-12-10] update | Web: /Admin/Users и /Admin/Companies как V3 2026-12-09 — число пользователей у компании, теги Activity и App Outdated, колонка Last seen, без Time zone; тега Source нет (DAT вырезан). Сборка прошла, страницы не проверены (локальный сервер был занят). [[web]]

## [2026-12-10] update | Web: /Admin/Users и /Admin/Companies проверены тестом 28_AdminUsers против локального сервера; весь набор 116 из 117 — упал только DispatchApi Test04_Helpers из-за внешних Brokersnapshot (таймаут 500) и Safer FMCSA (unrecognized page). [[web]]

## [2026-12-10] update | Web: запущенные App под одним логином (сессии X-Request-Id, компьютер и версия из «AutoDispatch started») — «Online · N App» в /Admin/Users и колонка App в Online now на Overview. Компиляция прошла; тест 28_AdminUsers.Test02 не запускался — локальный сервер запущен у пользователя. [[web]] [[bugs]] B1

## [2026-12-10] update | Web: Overview — запущенные App перенесены в колонку Source (бейдж «App · N», строка на копию), отдельная колонка App убрана. [[web]]

## [2026-12-10] update | Web: весь набор тестов сервера 118 из 118 против локального сервера, в том числе 28_AdminUsers.Test01 и Test02 (запущенные App под одним логином: Users и Overview, колонка Source); DispatchApi Test04_Helpers снова проходит (Brokersnapshot и Safer ответили). [[web]]

## [2026-12-10] deploy | Сервер `666956f` 09:48 UTC (B15 сервер, B17, /Admin/Users и /Admin/Companies как V3, запущенные App под одним логином) и App 1.0.0.5 обязательная ~09:50 UTC (B15 App, B11). Проверено: /Test — 666956f Production, ошибок после старта нет; B15 — старый App 1.0.0.4 lukasz остановлен в 09:51. ClickOnceProfile.pubxml (ревизия 6, MinimumRequiredVersion 1.0.0.5) изменён скриптом, не закоммичен. [[bugs]] B11, B15, B17 [[web]]

## [2026-12-10] query | Разбор лога за 2026-12-10 (04:38–16:20 UTC, сервер `666956f`, App 1.0.0.5): Error 23, Warning 92. Новый баг B18 — Create Confirmation падает с `ToFewBraces` (9 раз, agkexpress, груз 21811, шиппер `GULFSTREAM 100\`; RTF-подстановка без экранирования, как в V1), варианты — решение за пользователем. Разовые: NRE в `GetSettings` при закрытии App во время загрузки (lukasz), `InvalidProgramException` в `LoadLoads_Completed` (agkexpress, okriv, после перезапуска прошло). B9 не повторился, B15 останавливает старые App; `ConfirmationSend` пишется в лог дважды на одну отправку. [[bugs]] B18

## [2026-12-11] query | B18: пользователь выбрал вариант 1 (экранирование в ReportService App), делать позже. Разбор лога за конец рабочего дня 2026-12-10 (16:20 – 2026-12-11 07:34 UTC): Error 1 (`Your file is already open!` — проверка V1), Warning 137; B18 не повторился, B9 нет (5 законных сбросов), B15 остановил App 1.0.0.0 и 1.0.0.4, B16 выключил трекер 56469; ночью DNS на ПК lukasz OFFICE23, перебор входа с gmail с точками. [[bugs]] B18

## [2026-12-11] update | B18 сделано в коде: `ReportService` App экранирует `\ { }` в данных, подставляемых в RTF-шаблоны confirmation, BOL и invoice (кроме полей, которые код собирает в RTF сам). Проверено консольной программой на шаблонах по умолчанию: до правки ToFewBraces / UnclosedGroups / потеря текста, после — документы собираются, обычные данные дают тот же текст. Не опубликовано. Отличие от V1 — в plan. Найдено: серверный `FillRtfTemplate` (setup packet) подставляет так же. [[bugs]] B18 [[plan]]

## [2026-12-11] update | B18: публикацию App с правкой пользователь отложил. В [[bugs]] B18 записан план проверки: локально на копии DDM (груз с шиппером `B18 TEST\`, получателем `B18 {TULSA}`, Pro# `B18{1}\`, доплатой Other `Fee {x}\` → Create Confirmation, Create BOL, Create Invoice, обычный груз без изменений) и после публикации — запрос к логу на `RtfBraceNestingException`. [[bugs]] B18 [[app-testing]]

## [2026-12-11] query | B18 проверен в App локально (UI Automation, копия DDM, Debug-сборка с правкой): груз 13177 с шиппером `B18 TEST\`, получателем `B18 {TULSA}`, адресом `TNG\TRIPLE 1`, Pro# `B18{1}\`, доплатой Other `Fee {x}\` — Create Confirmation и Create BOL собираются, значения как введены; Create Invoice у груза 41 (Pro# `b235d3\`) — тоже. Ошибок в логе нет. Не сделано: Other в invoice через UI, сравнение обычного груза с прежним PDF. Замечено: после OK в Edit Load нижняя таблица показывала старые Shipper/Receiver/Origin Address до Refresh — не разбиралось. [[app-testing]] сессия 10, [[bugs]] B18

## [2026-12-11] decision | B18: экранирование `\ { }` в RTF-документах App реализовано и проверено, но по решению пользователя закомментировано до решения о публикации — такие символы пока считаются некорректными данными, пусть Create Confirmation падает, а не формирует confirmation с некорректными значениями. `ReportService.cs` возвращён к коду V1, реализация оставлена комментариями (блок `// B18 (AI/wiki/bugs.md)` и 18 строк `// B18:`), сборка Logic без ошибок, в сборке экранирования нет. Отмечено: `\` в середине имени и сейчас не роняет App, а теряет часть текста. [[bugs]] B18 [[plan]] [[app-testing]]

## [2026-12-11] ops | fw9.pdf в /Download: при обсуждении перехода на основной домен myautocall.net выяснилось, что `/Download/fw9.pdf` (в V1 — пустой бланк W-9 Rev. December 2014 в `Web/Download`, в коде V1 на него ничего не ссылается, ссылка внешняя) на dispatch отдаёт 404. По решению пользователя положен актуальный бланк — `Resources/Documents/fw9_03.pdf` (Rev. March 2024) под именем `fw9.pdf` — в `/home/autodispatch/download` на `3.147.173.23` и в локальный `DownloadPath`. `https://dispatch.myautocall.net/Download/fw9.pdf` — 200, `application/pdf`, 140815 байт. [[deploy]]

## [2026-12-14] query | Разбор лога за 2026-12-11 – 2026-12-14 05:05 UTC (пятница и выходные, сервер `666956f` без перезапусков, App 1.0.0.5): Error 2 (разовый таймаут Brokersnapshot `latlng` на webhook), Warning 185, новых багов нет. B18 не повторился (28 Create Confirmation, 36 Create BOL), B9 нет (8 законных сбросов), B16 выключил трекеры 56477 и 56469. Уточнена причина `DatCompanyId is NULL` на `/Confirmation`: при Delivered карриер переходит в `HistoryDatCompanyId`, проверка смотрит только `DatCompanyId` (как в V1). Старт App 57,3 с у DESKTOP-DS71H3V — сеть ПК; обрывы связи у ноутбука lukasz и ПК agkexpress; al@mtrexpressinc.com — клиент AutoCall без dispatch. [[bugs]] Наблюдения

## [2026-12-14] query | Воспроизведено локально (копия DDM, груз 13178): после Delivered на Broker Dispatch страница `/Confirmation/?LoadId=…` показывает Error (`DatCompanyId is NULL`, карриер в `HistoryDatCompanyId`), а `/Confirmation/Download/{Id}` отдаёт подписанный PDF. Поведение V1; править ли — решает пользователь. [[bugs]] Наблюдения

## [2026-12-14] decision | Страница `/Confirmation` после доставки: пользователь выбрал «только подписанные». `ConfirmationController.LoadAsync` берёт карриера из `HistoryDatCompanyId`, если `DatCompanyId` пуст и груз подписан; неподписанный доставленный — Error, как V1; `ConfirmedSend` не менялся. Тест `29_ConfirmationDelivered` (только чтение БД): против запущенного старого сервера Test01 (подписанный 13178) падает — воспроизведено, Test02 (неподписанный) проходит. Сборка без ошибок; против сервера с правкой не проверено — нужен перезапуск локального сервера. Отступление от V1 — в [[plan]]. [[bugs]] Наблюдения

## [2026-12-14] update | Страница `/Confirmation` после доставки проверена на перезапущенном локальном сервере: `29_ConfirmationDelivered` и `10_PublicSite` — 5 из 5 (сборка в отдельный каталог, пароль и строка подключения — переменными окружения); пользователь вручную — страница 13178 открывается, PDF скачивается. Полный набор тестов не запускался: открытый App под DDM мешает `22_HistoryCleanup`. Не опубликовано. [[plan]] [[bugs]] Наблюдения

## [2026-12-14] update | Полный набор тестов сервера против локального сервера с правкой `/Confirmation` (App закрыт): 120 тестов. В общем прогоне 4 падения (`AdminUsers`, `CustomStatuses`, `FactoringCompanies`, `SetupPacket.Test02` — 302 вместо 200) из-за гонки в самих тестах: `01_Account.Test04_AccessDeniedPage` на время теста удаляет у admin@myautocall.net роль Admin в БД, параллельные классы, вошедшие в это окно, получают cookie без роли. Без Test04 — 119 из 119, Test04 отдельно — проходит, роль Admin восстановлена. Тесты не правились. [[plan]] [[bugs]] Наблюдения

## [2026-12-14] update | Тесты сервера: `Account_Test` перенесён в коллекцию xUnit `AdminRole` с `DisableParallelization = true` (как `LogCapture` в `23_ActionLog`) — Test04 снимает у admin@myautocall.net роль Admin в БД и больше не пересекается с параллельными классами, входящими под админом. Три полных прогона подряд против локального сервера (с правкой `/Confirmation`, App закрыт) — 120 из 120 каждый; роль Admin на месте. Не закоммичено. [[plan]] [[bugs]] Наблюдения

## [2026-12-14] deploy | Сервер `4c5b2b0` 10:06 UTC (страница `/Confirmation` после доставки — подписанный груз берёт карриера из `HistoryDatCompanyId`; тесты: `29_ConfirmationDelivered`, `Account_Test` в непараллельной коллекции). App не публиковался. Проверено: `/Test` — `4c5b2b0` Production, `/health` 200, после старта ошибок нет, только 502 у App agkexpress на время перезапуска. До выкладки замечено: контейнер `666956f` штатно перезапущен вручную в 08:28 UTC (shutdown, RestartCount 0, хост без перезагрузки). Откат — образ `autodispatch.web:666956f`. [[plan]] [[bugs]] Наблюдения [[deploy]]

## [2026-12-14] query | Новый баг B19 — окно фильтров App: Cancel → «Do you want to save changes?» Yes → App Error `DialogResult can be set only after Window is created and shown as dialog` (2026-12-14 09:06 UTC, тестовый логин pilipenko.anton@gmail.com, создание фильтра). Причина: `IsCancel` у кнопки Cancel (стиль `CancelButtonStyle`) — WPF закрывает диалог как Cancel, пока `async void btnOk_OnClick` ждёт сохранения настроек; фильтр сохранён на сервере, но доска его не применяет до перезапуска; при ошибке проверки на «Yes» правки теряются. Код и стиль как в V1. Варианты — решение за пользователем. Пользователь проверил на проде страницу confirmation 21822 после выкладки `4c5b2b0` — открывается; ручной перезапуск контейнера в 08:28 — по другой задаче. [[bugs]] B19

## [2026-12-14] decision | B19 (окно фильтров: Cancel → «Save changes? Yes» роняет App): пользователь выбрал вариант 1 — на «Yes» снимать `IsCancel` у кнопки Cancel на время щелчка, окно закрывает сохранение с OK. Сейчас не делаем, сделать позже. Отступление от V1 записано в [[plan]]. [[bugs]] B19

## [2026-12-14] query | Новый баг B20 — lukasz@gta-network.com (ПК Gamemax, App 1.0.0.5, сессия `63202b`), 13:44–13:45 UTC: 7 раз «App Error» `NullReferenceException at EditBaseLoadControl.RadAutoCompleteBox_LostFocusAsync` в карточке нового груза; карточку закрыл Cancel и завёл груз заново (56491, Avenel, NJ 07001 → Chicago). Причина: при уходе из поля города App берёт первую подсказку `PlaceAutocomplete` и `PlaceDetails`, пустой ответ не проверяет. Запросом к Safer проверено: «Avenel, NJ 07001» — первая подсказка `postal_code`, `placeid` — `found: false` (другие города с ZIP находятся). Код как в V1. Других ошибок у lukasz за 2026-12-14 нет (один `Slow request LoadLoads` 12,5 с). Варианты — решение за пользователем. [[bugs]] B20

## [2026-12-14] query | логи за 2026-12-14 00:00 – 2026-12-15 04:43 UTC
Error 22, Fatal нет, Warning 52; 482 сохранения, 45 отправок confirmation, 43 подписи; все App 1.0.0.5. Новых багов нет. **B20 повторился
у agkexpress** (16:40, сессия `4ca3f6`) — ветка выбора подсказки из списка (`RadAutoCompleteBox_SearchAddressSelectionChanged`), раньше
предсказанная по коду; груз 21845 сохранён с другой подсказкой. Avenel в Safer по-прежнему `found: false`. Правка `/Confirmation` (`4c5b2b0`)
работает: подписанные доставленные 12922, 56442, 21785 открылись без Error; неподписанные доставленные 56444 и 56418 — Error, как решено;
по 56418 диспетчер откатил доставку через Undo и переотправил — карриер подписал, груз снова Picked Up. B9 не повторился (9 законных
сбросов); 56495 — подпись сброшена повторной отправкой, начатой в ту же секунду, что подпись (логика V1), повторно не подписан. B18 не
повторился (41 Create Confirmation, 32 Create BOL). [[bugs]] B20, «Наблюдения»

## [2026-12-15] update | B20: записан план ручной проверки. Воспроизводится локально (локальный Web ходит в тот же Safer): New Load, Address пустой, Origin `Avenel, NJ 07001` → уход из поля — «App Error»; контроль — `Avenel, NJ` и адрес + город находятся; по коду то же при выборе подсказки «Avenel, NJ 07001, USA» в поле Address (не проверено). Поиск координат запускается при уходе из Shipper, Address и Origin. [[bugs]] B20

## [2026-12-15] update | B20 воспроизведён локально (пользователь, сессия `9d6e07`): Origin `Avenel, NJ 07001` при пустом Address — 4 «App Error» с тем же стеком (`RadAutoCompleteBox_LostFocusAsync`). Подсказок на «Avenel» пользователь не увидел: в Shipper/Origin подсказки — только прошлые грузы компании (в локальной БД грузов с Avenel 0), Google-подсказки — только в Address; Safer на «Avenel» отдаёт 5, на «Avenel, NJ 07001» — 3. Шаг 5 (выбор подсказки в Address) не пройден. [[bugs]] B20

## [2026-12-15] update | B20 шаг 5 подтверждён локально: в Address подсказки Google есть, выбор «Avenel, NJ 07001, USA» — «App Error» (09:02:42, `RadAutoCompleteBox_SearchAddressSelectionChanged`, `EditBaseLoadControl.cs:319`). Оба пути — уход из поля и выбор подсказки — подтверждены; решение по вариантам не принято. [[bugs]] B20

## [2026-12-15] query | B20 — почему Safer не находит Avenel 07001 (по ответу и коду Safer `D:\Develop\Safer\Source`): подсказки autocomplete — только текст и place_id без координат; `geo/google/placeid` отвечает `{"found": false, "location_type": "APPROXIMATE"}` — Google ответил с координатами, но в ответе нет `locality` и улицы, `ConverterGeoResponse.Apply`/`HasComponents` бракуют его как «админ. граница»; отказ закэширован в Safer навсегда. В окне подсказка показывается как «07001 Avenel, NJ, USA» (main_text + secondary_text). Вариант 2 в B20 уточнён. [[bugs]] B20

## [2026-12-15] decision | B20: пользователь выбрал вариант 1 — проверка пустого ответа в App. Сделано в `EditBaseLoadControl.cs` (уход из поля точки погрузки и доставки, выбор подсказки адреса): при пустом `PlaceDetails` точка не меняется, Warning `Place details not found: place_id …`. Сборка `AutoCall.WPF` в отдельный каталог — без ошибок; в UI не проверено, не опубликовано. Отступление от V1 — в [[plan]]. [[bugs]] B20

## [2026-12-15] update | B20 проверен в UI локально (сессия `5a1595`): «App Error» нет; выбор подсказки «Avenel, NJ 07001, USA» в Address — Warning `Place details not found: place_id ChIJQzTD_WO0w4kRyDQN8RuKzLo, selected …`, точка не поставлена (карта открылась на центре по умолчанию), подсказка «NJ Tpke» — координаты 40.57253, -74.25073. Уход из поля Origin при пустом Address (шаги 1–2) по логу не проверен. [[bugs]] B20

## [2026-12-15] update | B20 — шаги 1–2 проверены в UI локально (сессия `5a1595`): новая карточка, Address пустой, Origin `Avenel, NJ 07001`, уход из поля и повтор — три Warning `Place details not found: … search 'Avenel, NJ 07001'` (09:30:21–09:30:30), «App Error» нет; шаг 5 повторён — Warning `selected …`. Оба пути проверены, осталась публикация App. Попутно: в 09:28–09:29 минута ошибок локального SQL Express (таймауты, «server was not found»), App переподключился через 69 с — среда, не B20. [[bugs]] B20 [[plan]]

## [2026-12-15] query | B19 (окно фильтров: Cancel → «Save changes? Yes») — проверка по боевому логу: «App Error» только у тестового логина (2026-12-14), но вторая ветка была у клиента — lukasz 2026-12-09 18:29: Cancel → Yes → `Please enter 'name'` → окно закрылось как Cancel, правки потеряны молча. Окно фильтров в бою: 14 открытий за 2026-12-09…14, «Yes» — 2 раза (оба — B19), «No» — 2. `btnOk_OnClick` сохраняет через `Task.Factory.StartNew` — всегда асинхронно, поэтому Cancel → Yes с правильными данными даёт «App Error» каждый раз. [[bugs]] B19

## [2026-12-15] update | B19 (окно фильтров: Cancel → «Save changes? Yes»): по решению пользователя сделано сейчас, выпуск вместе с B20. `FiltersDialog.btnClose_OnClick`, ветка «Yes»: `IsCancel` у кнопки Cancel снимается на этот щелчок, возврат к значению стиля — `Dispatcher.BeginInvoke` после вызова `btnOk_OnClick` (раньше нельзя: `MessageBoxEx.Error` при ошибке проверки крутит очередь Dispatcher). Сборка `AutoCall.WPF` — без ошибок, в UI не проверено, не опубликовано. План ручной проверки — в [[bugs]] B19. [[plan]]

## [2026-12-15] update | B19 проверен в UI локально (сессия `34c4b9`, Broker Dispatch): Cancel → Yes — `closed: OK` без «App Error»; ошибки проверки «Please enter 'name'» и «Please press '+' or clear 'value'» — окно остаётся открытым до ответа No; Cancel → No — как прежде; тестовый фильтр `B19 test` в итоговых настройках `FiltersColumns` отсутствует. Записей `DialogResult can be set only` нет. Осталась публикация App вместе с B20. [[bugs]] B19 [[plan]]

## [2026-12-15] deploy | App 1.0.0.6 обязательная (`minimumRequiredVersion` 1.0.0.6), 10:09 UTC, коммит `7c67440`: B19 — окно фильтров, Cancel → «Save changes? Yes» без «App Error», при ошибке проверки окно остаётся открытым; B20 — пустой ответ `PlaceDetails` в карточке груза без «App Error», Warning `Place details not found`. Сервер не менялся. Проверено: `/Download/AutoDispatch.application` отдаёт версию 1.0.0.6 и `minimumRequiredVersion="1.0.0.6"`, манифест `AutoDispatch_1_0_0_6` — 200. В бою в момент выкладки никто не работал (последнее действие в App — 02:44 UTC); открытая с ночи копия 1.0.0.5 у agkexpress (`4ca3f6`) молчит с 05:35 — будет остановлена сервером (B15), когда ПК проснётся. `ClickOnceProfile.pubxml` (ревизия 7, `MinimumRequiredVersion` 1.0.0.6) изменён скриптом, не закоммичен. [[bugs]] B19 B20 [[plan]] [[deploy]]

## [2026-12-16] query | логи за 2026-12-15 04:43 – 2026-12-16 04:49 UTC
Error 15, Fatal нет, Warning 66; 460 сохранений, 56 отправок confirmation, 53 подписи; все 16 запусков — App 1.0.0.6, «App Error» нет.
**B9 — первые `Confirmation kept` в бою:** agkexpress 21855 и 21854 — карточка груза открыта на другом ПК до отправки confirmation,
сервер сохранил дату отправки (копии старше на 10,9 и 75 с), оба груза потом подписаны. Повторная отправка после подписи сбрасывает
подпись (V1) — 6 раз, 4 подписаны заново; 21848 (agkexpress, Resend того же файла через 28 мин после подписи, затем Delivered) остался
без подписи, `/Confirmation` для него теперь Error — вопрос пользователю, считать ли багом. **Новый B21 — лента действий App теряет
записи:** `ServerLogSink` схлопывает записи по шаблону, а у всех команд один шаблон `Action {Action}{Loads}` — с 2026-12-08 скрыто ~320
`Action` (~10 %) и 283 `UI question` (~20 %), строка-итог называет чужую команду; код как в AutoCall V3, варианты — решение за
пользователем. «Invalid Origin: 'Wilkes-Barre, PA 18706'» ×4 (lukasz) — проверка V1 не пускает дефис в городе, обход — без дефиса.
B8 повторился (agkexpress, Error). B15: остановлены старые 1.0.0.5 — agkexpress okriv `0306cd`, lukasz Kritika Basant `232ffa`.
B19/B20 в бою не встречались. Ночью 2026-12-16 — 5 таймаутов и 502 Brokersnapshot `latlng`. B10: ПК PC lukasz — старт 23–38 с из-за сети.
[[bugs]] B8 B9 B21, «Наблюдения»

## [2026-12-16] decision | Сброс подписи при повторной отправке confirmation того же файла (21848, ранее 56495) — пользователь: не баг, оставляем как V1 (любая отправка сбрасывает подпись). [[bugs]] «Наблюдения»

## [2026-12-16] query | B8 и B21 — причина и как воспроизвести локально
B8 (`row.DataContext == null` при правом щелчке по строке доски): обработчик на `GridViewRow`, null — контейнер строки отвязан от груза при
изменении списка доски (виртуализация RadGridView: груз ушёл с доски по live-фильтру `Load.BoardType`, поиск, `RefreshWrappersAsync` с
`Reset` от 100 элементов). Вывод по коду, не проверен; случай 2026-12-15 — Broker Accounting, через 10 с после Paid 21816, повторный щелчок
через 1,7 с сработал. Воспроизведение — вероятностное (Delivered с правыми щелчками в первую секунду; поиск на Broker Accounting).
B21 (лента действий App теряет записи) — детерминированно: шесть Delete Load → No за минуту, в `autodispatch_log_local` пять записей и
строка `repeated 1 more times`, в файле лога App — все шесть. [[bugs]] B8 B21

## [2026-12-16] decision | B21 (лента действий App теряет записи): пользователь выбрал вариант 1. Сделано в `ServerLogSink.Emit` — ключ повтора
`{уровень}|{готовый текст}|{тип исключения}` вместо шаблона. Проверено временной программой (scratchpad, MSBuild VS 18 без ошибок): старый код
теряет `Paid` 21816 и пишет итог `AttachInvoice 21779 … repeated 9` — как в бою 2026-12-15; новый — все шесть команд и вопросов, одинаковые
по-прежнему схлопываются (5 + `repeated 3`). В UI не проверено, не опубликовано. Отступление от V3 — в [[plan]]. [[bugs]] B21 [[logging]]

## [2026-12-16] query | логи за 2026-12-16 04:49 – 2026-12-17 03:38 UTC
Error 19, Fatal нет, Warning 51; 552 сохранения, 48 отправок confirmation, 45 подписей; все 11 запусков — App 1.0.0.6, «App Error» нет,
сервер `4c5b2b0` без перезапусков. **Новый B22** — webhook CarrierView с `"rotation":null` (водитель отслеживается через браузер, груз 56532)
записан как `request without load`: `PositionResponse.rotation` — `float`, Newtonsoft в ASP.NET Core бракует всё тело, V1 (MVC 5) — только
поле; потеряны 2 позиции, варианты — решение за пользователем. **CarrierView `subscription: Active load limit reached`** у lukasz 5 раз
(предел активных грузов в подписке LastPoint) — диспетчер освобождал места, выключая трекеры старых грузов; трекеры 56527 и 56521 CarrierView
уже не знает (`Load by [id => …] is undefined`), `TrackerId` у грузов остаётся — как V1, обход по коду — Sync Tracker (не проверено).
**B9 — первый `kept: signature`** (56558: карточка открыта до подписи, OK через 17 с после подписи — подпись сохранена); 9 законных
сбросов. B16 сработал (56533). B21 повторился — 16 строк, ~80 записей. Разовый обрыв SQL в 15:21:27 (2 запроса); `Load … was not found`
на `/Confirmation` ×2 — сканер почты (Guid из 56527 и 56547). [[bugs]] B9 B16 B21 B22, «Наблюдения»

## [2026-12-16] fix | B22 — позиция CarrierView из браузера (`rotation: null`)

Решение пользователя — вариант 1: `PositionResponse.rotation` → `float?` (`CarrierViewWebService.cs:175`), поле не используется; поведение V1
(позиция принимается) восстановлено. Тест `30_CarrierViewBrowserPosition.cs` — тело как в бою, разбор настройками Newtonsoft от MVC: до
правки `Error converting value {null} to type 'System.Single'`, после — проходит. Через поднятый сервер не проверялось; не опубликовано.
[[bugs]] B22

## [2026-12-16] query | влияние «трекер, который CarrierView не знает» (56527, 56521)

Только отображение и повторное включение: ошибка при Disable, в колонке Tracker остаются иконка, телефон и время последней позиции; Enable
недоступен при непустом `TrackerId`; позиции не идут. Остальная работа с грузом не затронута. Живых грузов с `TrackerId` — 10 979, позиции за
сутки — у 34 (наследие V1), ошибка видна только при Disable. Обход — Sync Tracker (не проверен). [[bugs]] «Наблюдения» 2026-12-16

## [2026-12-17] deploy | Сервер `0ea8172` 05:15 UTC (B22) и App 1.0.0.7 обязательная 05:17 UTC (B21)

Коммит `0ea8172`. Сервер: B22 — позиция CarrierView из браузера (`rotation: null`) принимается; с прошлой публикации `4c5b2b0` в Web
изменились только модель и тест. App: B21 — `ServerLogSink` схлопывает повторы по готовому тексту, а не по шаблону. Проверено: `/Test` —
`0ea8172` Production, `/health` 200, после старта ошибок нет; манифест `/Download/AutoDispatch.application` — версия и
`minimumRequiredVersion` 1.0.0.7, `AutoDispatch_1_0_0_7` — 200. В бою никто не работал (ночь в США); у lukasz открытый с вечера 1.0.0.6
(`5e5b1d`, только переподключения) пережил перезапуск (502, восстановлен через 51 с) и в 05:18 остановлен сервером (B15: `Request rejected,
outdated App: AutoDispatch/1.0.0.6, required 1.0.0.7` → «session expired»). `ClickOnceProfile.pubxml` (ревизия 8, `MinimumRequiredVersion`
1.0.0.7) изменён скриптом, не закоммичен. Откат сервера — образ `autodispatch.web:4c5b2b0`. [[bugs]] B21 B22 [[plan]] [[logging]] [[deploy]]

## [2026-12-17] query | логи за 2026-12-17 03:38 – 15:24 UTC — новый B23 (том документов не подключён к контейнеру)

Error 184, Fatal нет, Warning 50. **B23:** хост выключился (`systemd-poweroff`) в 07:01:04 и загрузился в 07:01:31; docker и контейнер
стартовали в 07:01:42, том EBS смонтирован в 07:01:48 (`nofail`, docker его не ждёт) — в контейнере `/files` = пустой каталог на `/dev/root`.
С 11:44 у всех: `confirmation.rtf … DirectoryNotFoundException` ×23 (сервер) и «App Error: actualCompany.ConfirmationData IS NULL» ×57
(agkexpress vladi/okriv, lukasz PC/USER/Gamemax/Office6) — confirmation не создан ни один; старые документы не открываются (56474 на `/Confirmation`,
`File doesn't exists`). 35 `FileSave` после 07:01 (agkexpress, 3 BOL и 16 пар invoice/check) лежат на системном диске, конфликтов имён с томом
нет. Загрузка 2026-12-09 07:08 — видимо, то же, тогда без последствий. Хост проверен по ssh только чтением. Остальное: B21 после App 1.0.0.7 —
строк `repeated` нет (исправление работает); сбой Safer geo/Brokersnapshot 15:17 ~25 с (502 и таймауты `PlaceAutocomplete`, lukasz USER — 5 окон
«Server error»); CarrierView «Several addresses match '1357 Isett Avenue, Muscatine, IA 52761'» ×4 (56561, lukasz); 8 отказов старому 1.0.0.6 (B15).
[[bugs]] B23 B21 B15 [[aws-host]]

## [2026-12-17] ops | B23 — файлы перенесены на том документов, контейнер перезапущен

По просьбе пользователя на хосте: 36 файлов (35 + BOL 15:38) с системного диска (`mount --bind /`) скопированы на том без перезаписи —
конфликтов нет, sha256 совпадают; `docker restart autodispatch.web` 15:40:03, в контейнере `/files` = `/dev/nvme1n1`, 145 647 каталогов,
`/health` 200, `/Test` `0ea8172`; второй проход — новых файлов нет; все 36 читаются через контейнер с тома, sha256 совпадают; оригиналы
удалены, bind снят. Запущенные до 15:40:23 App держат пустой шаблон confirmation (загружается при старте) — нужен перезапуск App (okriv
в 15:40:54 снова ошибка). Защита от повтора (docker ждёт том) не сделана — решение за пользователем. [[bugs]] B23 [[aws-host]]

## [2026-12-17] query | B23 — лог после исправления (15:40:23–15:56 UTC): confirmation работают; защита от повтора отложена

После перезапуска App confirmation работают: vladi (App перезапущен 15:46) создал и отправил 7 confirmation по 6 грузам agkexpress
(21883–21888) без ошибок, 21888 и 21883 подписаны. «ConfirmationData IS NULL» после исправления — 3, все в App, запущенных до 15:40:23
(okriv 15:28, vladi 15:37, lukasz Gamemax 15:13); на 15:56 не перезапускали okriv и все ПК lukasz. Перерыв на перезапуск — 502 у App
(все переподключились), Enable Tracker 56574 (lukasz) попал в него, повтор — отказ CarrierView «Several addresses match». **Решение
пользователя:** пока рабочее время, на хосте ничего не делаем — защита от повтора (docker ждёт том) отложена на нерабочее время. [[bugs]] B23

## [2026-12-17] query | B23 — было ли видно на /Admin/Monitor, что том документов не подключён

Явно — нет. Косвенно — карточка Server: Disk считается по разделу, где лежит `/files`, поэтому с 07:01 до 15:40 там был системный диск
(`WebDiskUsedMb` 263 962 → 25 707 МБ → 263 969 МБ после перезапуска): «Disk 25 of 96 GB» вместо «258 of 491 GB», «Growth: last 24 h −233 GB»,
бейдж зелёный (ступени по проценту, 85/95). `/health` весь день 200. [[bugs]] B23

## [2026-12-17] decision | B23 — метка на томе документов (проверка в /Admin/Monitor и /health) — сделать позже

Пользователь: записать, сделать позже. Файл-метка на томе EBS; сервер не видит `{FilesPath}/.documents-volume` — красная строка на
`/Admin/Monitor` и ошибка `/health`. Отступление от AutoCall V3 — строка в [[plan]] «Решить» вместе с защитой от повтора на хосте (docker ждёт
том, тоже позже, вариант не выбран). [[bugs]] B23

## [2026-12-17] query | новый B24 — CarrierView не принимает адрес погрузки («Several addresses match … and country»)

Вопрос пользователя по `UI error: locations.0.address: Several addresses match '25401 Elliot Road, Defiance, OH 43512'` (lukasz, 16:39 UTC).
Это ответ CarrierView на Enable Tracker: 2026-12-17 — 20 отказов по 6 грузам (56561, 56567, 56574, 56572, 56576, 56571) из 32 `CreateLoad`,
первый — 15:18:57; с 2026-12-02 по 2026-12-16 (244 `CreateLoad`) — ни одного. Адрес уходит без страны (`{Address}, {City}`, как V1) — похоже,
CarrierView изменил проверку адреса. Трекер на этих грузах не включается. Варианты (страна в адресе / спросить CarrierView / как V1) —
решение за пользователем. [[bugs]] B24

## [2026-12-17] query | B24 — действительно ли «1357 Isett Avenue, Muscatine, IA 52761» неоднозначен

Серверный ключ Google для Geocoding API закрыт (только Distance Matrix) — проверено подсказками Safer (Google Places) с хоста. Для Isett — две:
`1357 Isett Avenue` (здание, точное совпадение) и `1357 North Isett Avenue`. У всех 6 отклонённых — 2–5 подсказок (местами опечатки в грузе:
`Elliot` вместо `Elliott`, `1111O'NEILL`), но и у 3 из 12 принятых — по 2: геокодер CarrierView другой. `, USA` число подсказок не меняет —
вариант «страна в адресе», по этому замеру, вряд ли поможет; добавлен обход — исправить адрес погрузки в карточке. [[bugs]] B24

## [2026-12-18] query | логи за 2026-12-17 целиком (03:38 – 2026-12-18 03:38 UTC)

Error 241, Fatal нет, Warning 96; 476 сохранений, 19 отправок confirmation, 17 подписей — все после 15:50; все 36 запусков — App 1.0.0.7.
Error по причинам: B23 — 168, Safer — 49, B24 — 22, часовой пояс — 2. **B23:** после исправления «ConfirmationData IS NULL» — 4 (старые
сессии, последняя — lukasz Gamemax 16:29, затем перезапуск); со старым шаблоном на конец дня остались okriv `3a92a0` (оставлен на ночь),
szymon `00c3fc` (DDM, UNITED GLOBAL — свой шаблон, запущен 15:26, Create Confirmation не делал) и, возможно, lukasz Office6 `b84ea9`.
history-cleanup (07:00:00 UTC, ~1 мин 19 с) 2026-12-17 прерван выключением хоста на 53-й секунде — совпадение по времени записано.
**B24:** за день 34 `CreateLoad`, 12 прошли, 22 отказа по 7 грузам; новый текст отказа — `Addresses not found by '152 US Highway 206 S
Unit 17A, Hillsborough, NJ 08844'` (56578); адрес ни разу не правили, ни один из 7 на трекинг не поставлен; в 14:40 Enable Tracker 56566 —
29 с (обычно до 6 с). **B21 проверен в бою** — 40 грузов цепочкой At Pick Up → Delivered, все 120 `Action` в ленте. B22 не проверен —
браузерных позиций не было. Остальное — без новых багов: Safer 15:17 (~25 с) и 3 разовых `latlng` (19:22 — ошибка БД самого Safer
`PK_ResultGoogle`); keeppingin таймаут 15:27 — комментарий 56528 не сохранён; обрыв сети ПК lukasz Gamemax и USER 19:21–19:23 (117 и 163 с)
без потерь; B9 — 4 законных сброса (снятие карриера); B16 — 56559. [[bugs]] B21 B22 B23 B24, «Наблюдения» 2026-12-17

## [2026-12-18] decision | B23 — защита от повтора: drop-in docker и метка тома документов
Пользователь выбрал строгий drop-in `RequiresMountsFor=/home/autodispatch/files` (без тома не стартует весь docker — выяснилось, что там же
`autocall.web` AutoCall V3, не только Safer; мягкий `WantsMountsFor` предложен, не выбран) и текст метки «Wrong documents disk — mount the volume
and restart the container». На хосте 05:44–05:47 UTC: метка `/home/autodispatch/files/.documents-volume` (после проверки `findmnt`, читается из
контейнера), drop-in `docker.service.d/autodispatch-files.conf` + `daemon-reload` — docker не перезапускался, 5 контейнеров работают; при загрузке
не проверено. Код сервера: `AppSettings.DocumentsVolumeMarkerPath`, `MetricService.IsDocumentsVolume`, `ServerStatsDto.DocumentsVolumeOk`,
красная строка в карточке Server, `/health` 503 `…, wrong documents disk`, Error при старте; тест `31_DocumentsVolume`; локально 13/13.
Нужна публикация сервера. `Deploy/server-setup.txt`, `AppSettings.Environment.Local.cs.example` дополнены. Обновлены [[bugs]] B23, [[plan]]
(строка B23), [[aws-host]], [[deploy]], [[index]].

## [2026-12-18] decision | B23 — вместо файла-метки сервер проверяет, что `/files` не на системном диске
Пользователь: метку могут удалить — проверять, что `/files` не на системном диске (файлов там быть не должно). Системный диск в контейнере —
раздел `/logs`: `MetricService.IsDocumentsVolume` сравнивает major:minor `FilesPath` и `LogsPath` по `/proc/self/mountinfo` (только Linux);
признак «появились файлы» — поздний (2026-12-17 confirmation падали раньше первой записи). Код метки убран, тест `31_DocumentsVolume`
переписан на строки `mountinfo` с хоста (сейчас `/files` 259:2 `nvme1n1`, `/logs` 259:5 `/dev/root`; 2026-12-17 — `/files` на `/dev/root`);
локально 15/15. Метка на хосте осталась, не используется. Варианты, не выбранные: `chattr +i`, порог размера, `confirmation.rtf`, docker
монтирует том по UUID. Обновлены [[bugs]] B23, [[plan]], [[aws-host]], [[deploy]], [[index]].

## [2026-12-18] host | B23 — файл-метка удалена с тома документов
`/home/autodispatch/files/.documents-volume` (создан в 05:44, текст сверен) удалён по решению пользователя — заменён проверкой раздела `/files`
против `/logs`. Обновлены [[bugs]] B23, [[aws-host]], [[index]].

## [2026-12-18] decision | B23 — проверку раздела `/files` оставить как есть (только сообщает)
Проверка срабатывает при старте сервера, раньше любой записи пользователей (до неё — только пустые `_recycle`/`_temp`). Не запускаться на
системном диске (самовосстановление перезапусками docker), отказ записи и `chattr +i` — предложены, пользователь оставил как есть. [[bugs]] B23.

## [2026-12-18] publish | сервер `82f93b5` — проверка диска документов (B23)
Коммит `82f93b5` (код проверки `/files` против `/logs`, тест `31_DocumentsVolume`, `Deploy/server-setup.txt`), опубликован в 06:21 UTC
`Scripts/publish-autodispatch-web.ps1`. `/Test` — `82f93b5` Production, `/health` 200; в контейнере `/files` 259:2, `/logs` 259:5; Error при
старте нет, в логе — только ожидаемые 502 у App lukasz на время перезапуска. Обновлены [[bugs]] B23, [[plan]], [[index]].

## [2026-12-18] decision | логирование ответов CarrierView ([[logging]] п. 5, для B24)
Разбор: отказ CarrierView на Enable Tracker — HTTP 200 + `success: false`, сервер не логировал (InfoException), в логе только `UI error` App;
ответы на изменение и выключение трекера и тело webhook не писались (17-12: 34 CreateLoad, 22 отказа, HTTP-ошибок 0; webhook 3 862, с
изменением 259). Пользователь: отказ — Error (вместе с `UI error` — две Error), тело webhook — только при изменении и ошибке. Сделано в коде:
`CarrierViewWebService` (`BaseResponse`, `DescribeResponse`, строка ответа с ответом в Details, строка `CarrierView DisableLoad`),
`CarrierViewUpdateLocationAsync` (Details у `UpdateLocation`), `CarrierViewController` (ошибка — исключение и тело в Details). Тесты
`32_CarrierViewLog`, `26_TrackerWithoutCarrier` Test01/Test02; весь набор 129/129. Не опубликовано. Обновлены [[logging]], [[bugs]] B24, [[index]].

## [2026-12-18] fix | bnsf-refresh не пишет пустые итерации в лог
Вопрос по /Admin/Logs: зачем логируется `bnsf-refresh`, если джоб выключен. Причина: `BnsfRefreshBackgroundService` регистрировался всегда,
флаг проверялся внутри итерации, и `BaseBackgroundService` раз в 30 мин писал `bnsf-refresh iteration done` (48 пустых строк в сутки + `started`
при каждом старте). Сделано: в `Program.cs` сервис регистрируется только при `AppSettings.BnsfRefreshEnabled` (флаг `const` → `static readonly`,
как `HistoryCleanupSnapshots`), проверка из итерации убрана. Боевая БД V1: у 2 из 3 компаний с BnsfLogin последний прогон `BnsfLastDone`
2025-03-13 (сообщения «Zero trailers» и «not found»), у третьей прогонов не было. Кнопка BNSF Refresh (`BnsfRefresh`) не затронута. Сборка
Server без новых предупреждений. Не опубликовано. Обновлён [[web-logic]].

## [2026-12-18] fix | фоновые задачи: load-send-sms выключен, пустые итерации не пишутся ([[logging]] п. 6)
Вопрос по /Admin/Logs: что пишет `load-send-sms`. Боевой `autodispatch_log` с 30.11: `load-send-sms iteration done` ~5 060, `started` 23,
`SMS sent to (203) 500-6917` — 0 (последний груз BEST AMERICAN `LoadSendSmsCompanyId` — 2025-08-27); `load-waiting iteration done` ~5 000,
`LoadWaiting: … → Waiting` — 0 (задача, как в V1, смотрит только доску Carrier `Board == 0`, все работают на Broker). Решение пользователя: SMS
выключить флагом и не писать пустые итерации. Сделано: `AppSettings.LoadSendSmsEnabled = false` — сервис не регистрируется, `SetSms` не
помечает грузы; `LogIterations => false` у `load-send-sms` и `load-waiting`; при `LogIterations = false` не пишется и `started` (у `metrics`
остаются только сбой и долгая итерация). App `Metrics report failed` / `was not accepted` (160 + 14, одна на обрыв; у lukasz 113 — DNS) оставлены.
Сборка `AutoDispatch.Web.sln` без новых предупреждений, тесты не запускались. Не опубликовано. Обновлены [[logging]], [[web-logic]], [[plan]],
[[audit]] D7, [[index]].

## [2026-12-18] decision | тег «CarrierView» на /Admin/Logs ([[logging]] п. 5)
Пользователь: локально заглушку CarrierView не делать — проверить ответы на продакшене; сделать отдельный тег для ответов CarrierView. Теги
Source — Scope записей за 7 дней, поэтому: `CarrierViewWebService.LogScope = "carrierview"` вокруг `SendAsync` (запросы, ответы, ошибки,
`Debug: not sent`; строка запроса перенесена в `SendAsync`, текст прежний), строки `SyncCarrierViewTracker`; подпись «CarrierView» в
`LogsIndexViewModel.ScopeLabels`. Webhook — без тега (~3,9 тыс. в день). Тест `26_TrackerWithoutCarrier` Test01 (Scope) и Test03 (тег на
странице, фильтр, без webhook); весь набор 129/129 до Test03, CarrierView 7/7. Не опубликовано. Обновлены [[logging]], [[index]].

## [2026-12-18] query | теги scope в /Admin/Logs после отключения задач
Список тегов — `LogService.GetScopesAsync`: scope записей за последние 7 дней. `bnsf-refresh` и `load-send-sms` уйдут сами через 7 дней после
публикации, `load-waiting` и `metrics` — пока задача ничего не пишет. Кода не меняли. Дописано в [[logging]] п. 6.

## [2026-12-18] ingest | страница background-jobs: выключенные BNSF и SMS складу
Новая страница [[background-jobs]]: все фоновые задачи сервера (scope, класс, задача V1, расписание, состояние, что пишут в лог), общие правила
`BaseBackgroundService`, разделы «Опрос BNSF» и «SMS складу» — что делают, почему выключены, что работает без них, как включить. Проверено по
боевым БД 2026-12-18: в V3 логин BNSF только у TORPEDO EXPEDITED INC (`BnsfLastDone` пуст, в логе V3 ни одного `BnsfRefresh`); грузы BEST
AMERICAN — 51 349, последний 2025-08-27, у всех 13 dispatch-компаний его грузов есть `SMS_Phone`; в логе `activity iteration done` ~2 100 за
7 дней, `history-cleanup` ежедневно дольше минуты (Warning). Из кода: задача BNSF читает только трейлеры из отчёта — очищает колонки лишь
кнопка. Ссылки: [[web-logic]], [[logging]], [[plan]], [[audit]] D7, [[dispatch-companies]] (BNSF и `SMS_Phone`), [[deploy]], [[aws-host]];
[[index]].

## [2026-12-18] fix | activity без пустых итераций; ручная SMS из App — не задача load-send-sms
`ActivityFlushService.LogIterations => false` (решение пользователя): было ~2 100 строк `activity iteration done` за 7 дней, теперь только сбой
и долгая итерация. Вопрос: относится ли к выключенной задаче отправка SMS из App (окно с текстом и номером) — нет: кнопка SMS у Pickup/Delivery
в окне груза → `SendSmsDialog` → метод `SendSms` → `SmsWebService` с `SMS_Phone` компании; флаг `LoadSendSmsEnabled` её не касается. В V3 одна
отправка (04.12). Сборка `AutoDispatch.Web.sln` без ошибок, тесты не запускались. Не опубликовано. Обновлены [[background-jobs]], [[logging]] п. 6, [[index]].

## [2026-12-18] publish | сервер `79c395a` — фоновые задачи без пустых итераций, BNSF и SMS складу выключены, ответы CarrierView в логе
Коммит `79c395a` (выключены `LoadSendSmsJob` и `BnsfRailwayJob`, без пустых итераций `activity`, `load-waiting`, `metrics`; логирование ответов
CarrierView для B24), опубликован в 07:36 UTC (01:36 Central; за 40 мин до этого действий пользователей в логе не было)
`Scripts/publish-autodispatch-web.ps1`. `/Test` — `79c395a` Production, `/health` 200. При старте `started` только у `history-cleanup` и
`retention`; первый 5-минутный прогон в 07:41 строк не оставил; `Metric` пишется (07:40). Error нет; Warning — App lukasz: 502 на время
перезапуска, «Connection restored after 46 s». Строки ответа CarrierView проверятся на первом Enable Tracker. Обновлены [[logging]] п. 5 и 6,
[[bugs]] B24, [[background-jobs]], [[index]].
