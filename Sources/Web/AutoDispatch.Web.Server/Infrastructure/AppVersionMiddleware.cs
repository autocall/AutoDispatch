using System.Net;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Common.Extensions;
using AutoDispatch.Web.Logic;
using AutoDispatch.Web.Logic.Helpers;
using AutoDispatch.Web.Logic.Services;
using AutoDispatch.Web.Server.Extensions;

namespace AutoDispatch.Web.Server.Infrastructure;

/// <summary>
///     Запущенный App старше обязательной версии (minimumRequiredVersion манифеста ClickOnce) получает 401 на Api: App сам показывает окно
///     входа («session expired»), вход отклоняется с текстом AppVersionHelper (ApiAccountController.SignIn, 426), отмена закрывает App.
///     Так закрываются копии, запущенные до публикации и не перезапускавшиеся днями (AI/wiki/bugs.md B15); в AutoCall V3 проверка
///     только при входе. Не проверяются: вход (Api/Account), логи и метрики App (последние записи сессии доходят до сервера),
///     вход мастер-паролем поддержки (AuthService.MasterClaim) </summary>
public class AppVersionMiddleware {

    public static readonly string DownloadUrl = $"{AppSettings.Website}{AppSettings.DownloadRequestPath}";

    private static readonly string[] ExcludedPaths = ["/Api/Account", "/Api/Logs", "/Api/Metrics"];
    private static readonly TimeSpan MinimumVersionCache = TimeSpan.FromMinutes(1);

    // манифест читается не на каждый запрос (long polling App), а раз в минуту — новая публикация действует через минуту
    private static string _minimumVersion;
    private static DateTime _minimumVersionRead;

    private readonly RequestDelegate _next;

    public AppVersionMiddleware(RequestDelegate next) {
        this._next = next;
    }

    public async Task Invoke(HttpContext context, ServicesHost host) {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/Api", StringComparison.OrdinalIgnoreCase) == false ||
            ExcludedPaths.Any(e => path.StartsWithSegments(e, StringComparison.OrdinalIgnoreCase)) ||
            context.User.Identity?.IsAuthenticated != true ||
            context.User.HasClaim(e => e.Type == AuthService.MasterClaim)) {
            await _next(context);
            return;
        }
        var userAgent = context.Request.GetUserAgent();
        var minimumVersion = GetMinimumVersion(host);
        var outdated = AppVersionHelper.GetOutdatedMessage(userAgent, minimumVersion, DownloadUrl);
        if (outdated == null) {
            await _next(context);
            return;
        }
        _l.w($"Request rejected, outdated App: {(userAgent == "" ? "no User-Agent" : userAgent)}, required {minimumVersion}");
        context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonExtension.Serialize(new { error = outdated }));
    }

    private static string GetMinimumVersion(ServicesHost host) {
        if (DateTime.UtcNow - _minimumVersionRead > MinimumVersionCache) {
            _minimumVersion = host.GetService<DownloadService>().Get().MinimumVersion;
            _minimumVersionRead = DateTime.UtcNow;
        }
        return _minimumVersion;
    }
}
