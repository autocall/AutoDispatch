namespace AutoDispatch.Web.Common;

// Общие настройки, одинаковые на всех окружениях. Окружение — AppSettings.Environment.*.cs, секреты — AppSettings.Secrets.cs.
public partial class AppSettings {

    public const string ApplicationName = "AutoDispatch.Web";

    #region [ Identity ]

    public const string AdminUserName = "Admin";
    public const string AdminEmail = "admin@myautocall.net";
    public const string SystemUserName = "System";
    public const string SystemEmail = "system@myautocall.net";

    public const int PasswordMinLength = 6;

    public static readonly TimeSpan JwtLifetime = TimeSpan.FromDays(30);
    public static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(30);
    public const string CookieName = "AutoDispatch.Auth";
    public const string LogInPath = "/Account/LogIn";

    #endregion [ Identity ]

    #region [ Email ]

    public const string MailgunApiUrl = "https://api.mailgun.net";
    /// <summary>
    ///     Страница сайта, куда ведёт ссылка из письма сброса пароля </summary>
    public const string ResetPasswordPath = "/Account/ResetPassword";
#if DEBUG
    /// <summary>
    ///     Debug: все письма — SMTP компаний (EmailUtils) и Mailgun — уходят только сюда, настоящие получатели — в теме
    ///     «[DEBUG to: …]». Локальная БД — копия боевой, с настоящими адресами и SMTP компаний (аудит D8) </summary>
    public const string DebugEmailRecipient = "nata.kachina88@gmail.com";
#endif

    #endregion [ Email ]

    #region [ Download ]

    /// <summary>
    ///     Загрузки из DownloadPath (как /Download WebV1): ClickOnce-публикация AutoDispatch App в корне </summary>
    public const string DownloadRequestPath = "/Download";
    public const string DownloadApplicationFile = "AutoDispatch.application";
    public const string DownloadSetupFile = "setup.exe";

    #endregion [ Download ]

    #region [ Places ]

    /// <summary>
    ///     Геокодинг Safer (автокомплит городов и координаты по place_id), замена прокси keeppingin </summary>
    public const string BrokersnapshotApiUrl = "https://brokersnapshot.com";
    public static readonly TimeSpan BrokersnapshotTimeout = TimeSpan.FromSeconds(5);
    public const int PlaceSearchMaxLength = 100;
    public const int PlaceSearchMinLength = 2;

    #endregion [ Places ]

    #region [ Map ]

    /// <summary>
    ///     Карта маршрута /Map?r=…: ссылку выдаёт Api/Maps/Link, точки зашифрованы в r (AES-GCM, Secrets:Map:Key) — подменить
    ///     координаты в ссылке нельзя; r же служит пропуском на страницу и её запросы, cookie-логин не нужен.
    ///     Срока действия у ссылки нет </summary>
    public const string MapPath = "/Map";
    /// <summary>
    ///     Выбор места на карте для App (V1 Dispatch/SelectLocation) и остановки трейлера (V1 Dispatch/OrderStops) — те же
    ///     правила: ссылка из Api/Maps/SelectLocationLink и Api/Maps/OrderStopsLink, пропуск — r </summary>
    public const string MapSelectLocationPath = "/Map/SelectLocation";
    public const string MapOrderStopsPath = "/Map/OrderStops";
    /// <summary>
    ///     Остановок, добавляемых кликом по карте — лимит waypoints Google Directions в Safer </summary>
    public const int MapMaxStops = 25;

    #endregion [ Map ]

    #region [ Limits ]

    public static readonly TimeSpan SqlTimeout = TimeSpan.FromSeconds(30);

    #endregion [ Limits ]

    #region [ Logging ]

    /// <summary>
    ///     Имя свойства Serilog, которым помечается область логов: using (_l.Scope("auth")) { ... } </summary>
    public const string LogScopeProperty = "Scope";
    /// <summary>
    ///     Свойство с деталями записи (JSON, короткий текст исключения) — колонка Details таблицы Log </summary>
    public const string LogDetailsProperty = "Details";
    /// <summary>
    ///     Свойство с id запуска App — колонка Session таблицы Log </summary>
    public const string LogSessionProperty = "Session";
    /// <summary>
    ///     Таблица Serilog в LogDataBaseName (создаёт сам sink; существующую не меняет — колонки через миграции AdLogDbContext) </summary>
    public const string LogTableName = "Log";
    /// <summary>
    ///     Клиентское время записи из Api/Logs — в LogEvent; TimeStamp — время получения сервером </summary>
    public const string LogClientTimeProperty = "ClientTime";
    public const int LogRetainedDays = 30;
    public const int LogFileRetainedDays = 7;
    public const int LogPageSize = 200;
    /// <summary>
    ///     Запись каждого HTTP-запроса (UseSerilogRequestLogging) — основной объём таблицы Log; выключено (решение 2026-10-26) </summary>
    public static readonly bool LogRequests = false;

    /// <summary>
    ///     Api/Logs: записей в пачке (лишние отбрасываются), длины Message и Details, квота на пользователя за окно </summary>
    public const int ClientLogBatchLimit = 100;
    public const int ClientLogMessageMaxLength = 500;
    public const int ClientLogDetailsMaxLength = 4000;
    public const int ClientLogQuota = 1000;
    public static readonly TimeSpan ClientLogQuotaWindow = TimeSpan.FromMinutes(10);

    #endregion [ Logging ]

    #region [ Vodia ]

    /// <summary>
    ///     CDR-лог Vodia PBX за день (имя файла — дата в часовом поясе PBX); логин и пароль — Secrets:Vodia. Как AutoCall V3:
    ///     софтфоны App звонят через ту же PBX (Call Report перенесён 2026-11-24, AI/wiki/plan.md) </summary>
    public const string VodiaCdrUrl = "ftp://phone.myautocall.net:10021//logs/cdr/{0:yyyyMMdd}.txt";
    public static readonly TimeSpan VodiaFtpTimeout = TimeSpan.FromSeconds(60);
    /// <summary>
    ///     Phone channel congestion: сколько периодов с наибольшим числом одновременных звонков показывать </summary>
    public const int CongestionTopPeriods = 10;

    #endregion [ Vodia ]

    #region [ Monitoring ]

    /// <summary>
    ///     Пользователь считается онлайн, если был запрос за это время </summary>
    public static readonly TimeSpan OnlineTimeout = TimeSpan.FromMinutes(5);
    /// <summary>
    ///     Как часто онлайн-пользователи сбрасываются в UserActivity </summary>
    public static readonly TimeSpan ActivityFlushInterval = TimeSpan.FromMinutes(5);
    public const int UserLoginRetainedDays = 365;
    public const int UserActivityRetainedDays = 365;

    #endregion [ Monitoring ]

    #region [ Metrics ]

    /// <summary>
    ///     Как часто снимается CPU и сохраняются закрытые минуты (как MetricBackgroundService в Safer) </summary>
    public static readonly TimeSpan MetricFlushInterval = TimeSpan.FromSeconds(20);
    /// <summary>
    ///     Сколько последних периодов показывают вкладки Days / Hours / Minutes (дней не больше MetricRetainedDays).
    ///     День и час, открытые переходом по строке, показываются целиком: 24 часа и 60 минут </summary>
    public const int MetricRecentPeriods = 10;
    /// <summary>
    ///     ~25 строк в минуту: 90 дней — около 3,2 млн строк </summary>
    public const int MetricRetainedDays = 90;

    #endregion [ Metrics ]
}

// Настройки dispatch (V1 IAppSettings и web.config), общие для всех окружений
public partial class AppSettings {

    #region [ Dispatch ]

    /// <summary>
    ///     Версия setup packet: шаблоны Documents/*_NN и шаги Step*_NN (V1 SetupPacketVersion = 2). 3 — W-9 Rev. March 2024
    ///     (Step07_03, fw9_03.pdf, поле 3b); packet'ы версий до 3 — W-9 Rev. November 2017, как заполняли (решено 2026-11-23, AI/wiki/plan.md) </summary>
    public const int SetupPacketVersion = 3;
    /// <summary>
    ///     Снимки HistoryObject и Event старше этого срока удаляет HistoryCleanupService (V1 QuartzService historyExpires) </summary>
    public const int HistoryExpiresDays = 30;
    /// <summary>
    ///     Удалять ли снимки HistoryObject старше HistoryExpiresDays и события на них. Выключено 2026-12-03; решено 2026-12-07 не включать
    ///     (AI/wiki/plan.md «Чистка снимков истории»): V1 их фактически не удалял. Включить — первый прогон удалит всё, что к тому
    ///     времени подпадёт под правило. Положения удалённых грузов чистятся всегда </summary>
    public static readonly bool HistoryCleanupSnapshots = false;
    /// <summary>
    ///     Опрос BNSF Rail Central раз в 30 минут (V1 BnsfRailwayJob). Выключено: флаг BNSFRailwayFlag V1 хранился в системных
    ///     настройках, у трёх компаний с логином BnsfLastDone старше 30 дней (проверено 2026-11-13; последний прогон 2025-03-13).
    ///     Выключенный BnsfRefreshBackgroundService не регистрируется. readonly, а не const — иначе предупреждение о недостижимом коде </summary>
    public static readonly bool BnsfRefreshEnabled = false;
    public static readonly TimeSpan BnsfRefreshInterval = TimeSpan.FromMinutes(30);
    /// <summary>
    ///     LoadWaitingJob и LoadSendSmsJob V1 — раз в 5 минут </summary>
    public static readonly TimeSpan LoadWaitingInterval = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan LoadSendSmsInterval = TimeSpan.FromMinutes(5);
    /// <summary>
    ///     QuartzJob V1 — раз в сутки в 01:00 по времени сервера V1 (Central): 07:00 UTC = 01:00 CST / 02:00 CDT.
    ///     По времени суток, а не через интервал от старта: публикация перезапускает контейнер и обнуляла бы ожидание </summary>
    public static readonly TimeSpan HistoryCleanupTimeUtc = TimeSpan.FromHours(7);
    /// <summary>
    ///     Сколько ждёт Api/Dispatch/Response новых событий компании перед пустым ответом (V1 ReconnectInterval) </summary>
    public static readonly TimeSpan EventWaitTimeout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan EventPollInterval = TimeSpan.FromSeconds(1);
    /// <summary>
    ///     Api/Dispatch/Request дольше — warning в лог с именем метода и метрика DispatchRequestSlowCounter </summary>
    public static readonly TimeSpan DispatchSlowRequest = TimeSpan.FromSeconds(5);
    /// <summary>
    ///     Итерация фоновой задачи дольше — warning в лог (BaseBackgroundService) </summary>
    public static readonly TimeSpan BackgroundSlowIteration = TimeSpan.FromMinutes(1);
    /// <summary>
    ///     Телефон склада TORPEDO для SMS о грузах из WA (V1 LoadSendSms_Process, захардкожено) и компания, для которой это работает </summary>
    public const string LoadSendSmsPhone = "(203) 500-6917";
    public static readonly Guid LoadSendSmsCompanyId = new Guid("D2FD7AFF-5982-4E20-A0B9-06C4DE600684");
    /// <summary>
    ///     SMS складу о грузах из WA. Выключено 2026-12-18: последний груз LoadSendSmsCompanyId (BEST AMERICAN) создан 2025-08-27,
    ///     с запуска V3 ни одного SMS. Выключенный LoadSendSmsBackgroundService не регистрируется, а грузы не помечаются SendSms —
    ///     иначе после включения ушли бы SMS по старым грузам </summary>
    public static readonly bool LoadSendSmsEnabled = false;

    public const string OpenAiModel = "gpt-4o-mini";
    public const decimal OpenAiTemperature = 0.0M;
    public const string OpenAiUrl = "https://api.openai.com/v1/chat/completions";
    public const string CarrierViewUrl = "https://carrierview.com";
    public static readonly TimeSpan ExternalTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    ///     Шаблоны писем, RTF/PDF документов и шрифт подписи — Resources/ рядом с приложением (V1 Emails/, Documents/, Content/fonts) </summary>
    public static readonly string ResourcesPath = Path.Combine(AppContext.BaseDirectory, "Resources");
    public static string DocumentsPath => Path.Combine(ResourcesPath, "Documents");
    public static string EmailsPath => Path.Combine(ResourcesPath, "Emails");
    public static string FontsPath => Path.Combine(ResourcesPath, "Fonts");
    /// <summary> Шрифты, которых нет в репозитории (Wingdings — лицензия Microsoft): кладутся на хост в volume /files, TelerikPdfHelper </summary>
    public static string HostFontsPath => Path.Combine(FilesPath, "_fonts");
    /// <summary>
    ///     Логи разбора PDF через OpenAI (V1 logs/openai) </summary>
    public static string OpenAiLogsPath => Path.Combine(LogsPath, "openai");
    /// <summary>
    ///     PNG страниц rate confirmation для OpenAI (V1 Web/Temp, отдавался как https://{Domain}/Temp/{file}) — подкаталог FilesPath,
    ///     отдаётся по TempRequestPath (этап 4) </summary>
    public static string TempPath => Path.Combine(FilesPath, "_temp");
    public const string TempRequestPath = "/Temp";

    #endregion [ Dispatch ]
}
