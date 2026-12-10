using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Newtonsoft.Json.Linq;
using Xunit.Abstractions;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Logic.Helpers;
using AutoDispatch.Web.Logic.Services;
using AutoDispatch.Web.Server.Models;

namespace AutoDispatch.Web.Test;

/// <summary>
///     App старше обязательной версии: AppVersionHelper (вход и AppVersionMiddleware) — без сервера, как AutoCall V3 09_AppVersion;
///     AppVersionMiddleware — против поднятого сервера (AI/wiki/bugs.md B15) </summary>
public class AppVersion_Test {

    private const string Url = "https://dispatch.myautocall.net/Download";

    private readonly ITestOutputHelper _output;
    private readonly string _password;
    private readonly string _jwtKey;

    public AppVersion_Test(ITestOutputHelper output) {
        this._output = output;
        var serverDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoDispatch.Web.Server"));
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(serverDir, "appsettings.Development.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();
        this._password = configuration["Secrets:System:Password"];
        this._jwtKey = configuration["Secrets:Jwt:PrivateKey"];
    }

    /// <summary> Старее обязательной — и известная версия, и 1.0.0 (запуск мимо ClickOnce); в тексте только что делать, без номеров </summary>
    [Theory]
    [InlineData("AutoDispatch/1.0.0.3")]
    [InlineData("AutoDispatch/1.0.0")]
    public void Test01_OlderVersionRejected(string userAgent) {
        var message = AppVersionHelper.GetOutdatedMessage(userAgent, "1.0.0.4", Url);
        Assert.StartsWith("Your AutoDispatch version is outdated. Start AutoDispatch from the Start menu", message);
        Assert.Contains(Url, message);
        Assert.DoesNotContain("1.0.", message);
    }

    [Fact]
    public void Test02_NotRejected() {
        Assert.Null(AppVersionHelper.GetOutdatedMessage("AutoDispatch/1.0.0.4", "1.0.0.4", Url));
        Assert.Null(AppVersionHelper.GetOutdatedMessage("AutoDispatch/1.0.0.5", "1.0.0.4", Url));
        // браузер (сайт), не App, и приложение не опубликовано (локальный сервер) — сравнивать не с чем
        Assert.Null(AppVersionHelper.GetOutdatedMessage("Mozilla/5.0 (Windows NT 10.0; Win64; x64)", "1.0.0.4", Url));
        Assert.Null(AppVersionHelper.GetOutdatedMessage("AutoDispatch/1.0.0", null, Url));
        Assert.Null(AppVersionHelper.GetOutdatedMessage(null, null, Url));
    }

    /// <summary> Без User-Agent — App ≤ 1.0.0.4 (основной канал шёл без версии): проходит, пока обязательная 1.0.0.4, отклоняется с 1.0.0.5 </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Test04_NoUserAgentIsOldApp(string userAgent) {
        Assert.Null(AppVersionHelper.GetOutdatedMessage(userAgent, "1.0.0.4", Url));
        Assert.StartsWith("Your AutoDispatch version is outdated", AppVersionHelper.GetOutdatedMessage(userAgent, "1.0.0.5", Url));
    }

    /// <summary>
    ///     Запущенный App старше обязательной: 401 с текстом на Api, логи App проходят; новая версия и мастер-пароль проходят.
    ///     Кладёт временный манифест в локальный DownloadPath (сервер читает его раз в минуту — ждёт до 70 с) и удаляет его.
    ///     Обычный вход — токен мастер-входа, переподписанный без claim Master (паролей пользователей у теста нет) </summary>
    [Fact]
    public async Task Test03_RunningOutdatedAppRejected() {
        var manifest = Path.Combine(AppSettings.DownloadPath, AppSettings.DownloadApplicationFile);
        if (File.Exists(manifest)) {
            _output.WriteLine($"Skipped: {manifest} exists — a real publication, not overwritten");
            return;
        }
        var masterToken = await SignInAsync("AutoDispatch/1.0.0.4");
        var userToken = WithoutMasterClaim(masterToken);
        Directory.CreateDirectory(AppSettings.DownloadPath);
        await File.WriteAllTextAsync(manifest,
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><asmv1:assembly xmlns:asmv1=\"urn:schemas-microsoft-com:asm.v1\" xmlns=\"urn:schemas-microsoft-com:asm.v2\">" +
            "<assemblyIdentity name=\"AutoDispatch.application\" version=\"1.0.0.5\" /><deployment install=\"true\" minimumRequiredVersion=\"1.0.0.5\" /></asmv1:assembly>");
        try {
            // кэш обязательной версии на сервере — минута
            HttpResponseMessage response = null;
            for (var i = 0; i < 15; i++) {
                response = await GetSettingsAsync(userToken, "AutoDispatch/1.0.0.4");
                if (response.StatusCode == HttpStatusCode.Unauthorized) break;
                await Task.Delay(TimeSpan.FromSeconds(5));
            }
            var body = await response!.Content.ReadAsStringAsync();
            _output.WriteLine($"{response.StatusCode}: {body}");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.StartsWith("Your AutoDispatch version is outdated", (string)JObject.Parse(body)["error"]);

            Assert.Equal(HttpStatusCode.OK, (await GetSettingsAsync(userToken, "AutoDispatch/1.0.0.5")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await GetSettingsAsync(masterToken, "AutoDispatch/1.0.0.4")).StatusCode);
            // основной канал App ≤ 1.0.0.4 (Request/Response) шёл без User-Agent — тоже 401 (B15); мастер-вход — нет
            Assert.Equal(HttpStatusCode.Unauthorized, (await GetSettingsAsync(userToken, null)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await GetSettingsAsync(masterToken, null)).StatusCode);
            // сайт (браузер) не проверяется
            Assert.Equal(HttpStatusCode.OK, (await GetSettingsAsync(userToken, "Mozilla/5.0")).StatusCode);
            // логи старого App доходят — и с версией, и без User-Agent: ответ не 401 (тело пустое — 400, это не важно)
            Assert.NotEqual(HttpStatusCode.Unauthorized, (await PostLogsAsync(userToken, "AutoDispatch/1.0.0.4")).StatusCode);
            Assert.NotEqual(HttpStatusCode.Unauthorized, (await PostLogsAsync(userToken, null)).StatusCode);
            // вход мастер-паролем со старой версией — как V3, поддержку не останавливаем
            Assert.NotNull(await SignInAsync("AutoDispatch/1.0.0.4"));
        } finally {
            File.Delete(manifest);
        }
    }

    private static HttpClient CreateHttp(string userAgent) {
        var http = new HttpClient(new HttpClientHandler {
            ServerCertificateCustomValidationCallback = (sender, certificate, chain, errors) => true
        });
        if (userAgent != null) {
            http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        }
        return http;
    }

    private async Task<string> SignInAsync(string userAgent) {
        using var http = CreateHttp(userAgent);
        var response = await http.PostAsJsonAsync($"{AppSettings.Website}/Api/Account/SignIn",
            new SignInViewModel { Email = AppSettings.AdminEmail, Password = _password });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return (string)JObject.Parse(body)["token"];
    }

    private static async Task<HttpResponseMessage> GetSettingsAsync(string token, string userAgent) {
        using var http = CreateHttp(userAgent);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.GetAsync($"{AppSettings.Website}/Api/Settings");
    }

    private static async Task<HttpResponseMessage> PostLogsAsync(string token, string userAgent) {
        using var http = CreateHttp(userAgent);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.PostAsync($"{AppSettings.Website}/Api/Logs", new StringContent("{}", Encoding.UTF8, "application/json"));
    }

    private string WithoutMasterClaim(string token) {
        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(token);
        Assert.Contains(jwt.Claims, e => e.Type == AuthService.MasterClaim);
        var claims = jwt.Claims.Where(e => e.Type != AuthService.MasterClaim && e.Type is not ("exp" or "nbf" or "iat"));
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtKey)), SecurityAlgorithms.HmacSha256);
        return handler.WriteToken(new JwtSecurityToken(claims: claims, expires: DateTime.UtcNow.AddHours(1), signingCredentials: credentials));
    }
}
