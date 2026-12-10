using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json.Linq;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Logic.Dtos.App;
using AutoDispatch.Web.Server.Models;

namespace AutoDispatch.Web.Test;

/// <summary>
///     /Admin/Users и /Admin/Companies как AutoCall V3 2026-12-09: число пользователей у компании, теги Activity и App Outdated,
///     колонка Last seen, без Time zone. Против поднятого сервера (AppSettings.Website), вход — AdminEmail и Secrets:System:Password </summary>
public class AdminUsers_Test {

    private readonly string _password;

    public AdminUsers_Test() {
        var serverDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoDispatch.Web.Server"));
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(serverDir, "appsettings.Development.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();
        this._password = configuration["Secrets:System:Password"];
    }

    /// <summary> Вход на сайт админом (cookie) </summary>
    private async Task<HttpClient> SignInSiteAsync() {
        var http = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        });
        var loginPage = await http.GetStringAsync($"{AppSettings.Website}/Account/LogIn");
        var token = Regex.Match(loginPage, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var login = await http.PostAsync($"{AppSettings.Website}/Account/LogIn", new FormUrlEncodedContent(new Dictionary<string, string> {
            ["__RequestVerificationToken"] = token, ["Email"] = AppSettings.AdminEmail, ["Password"] = _password, ["RememberMe"] = "false"
        }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return http;
    }

    private static async Task<string> GetAsync(HttpClient http, string path) {
        var response = await http.GetAsync(AppSettings.Website + path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Test01_UsersAndCompaniesPages() {
        using var http = await SignInSiteAsync();
        Task<string> GetAsync(string path) => AdminUsers_Test.GetAsync(http, path);

        // Companies: у ссылки Users — число активных пользователей, у кого-то из компаний оно не ноль (есть хотя бы Admin)
        var companies = await GetAsync("/Admin/Companies");
        var counts = Regex.Matches(companies, @"Users \((\d+)\)").Select(e => Int32.Parse(e.Groups[1].Value)).ToList();
        Assert.NotEmpty(counts);
        Assert.Contains(counts, e => e > 0);

        // Users: теги и колонки
        var users = await GetAsync("/Admin/Users");
        Assert.Contains("Last seen", users);
        Assert.DoesNotContain("Time zone", users);
        Assert.Contains("Inactive 30", users); // «+» Razor кодирует
        Assert.Contains("Outdated", users);

        // админ только что вошёл и делает запросы — Online и 24 h, но не Inactive и не Never
        var email = WebUtility.HtmlEncode(AppSettings.AdminEmail);
        Assert.Contains(email, await GetAsync("/Admin/Users?Activity=Online"));
        var day = await GetAsync("/Admin/Users?Activity=Day");
        Assert.Contains(email, day);
        Assert.Contains("name=\"Activity\" value=\"Day\"", day); // поиск по Email тег не сбрасывает
        Assert.DoesNotContain(email, await GetAsync("/Admin/Users?Activity=Inactive"));
        Assert.DoesNotContain(email, await GetAsync("/Admin/Users?Activity=Never"));

        // Outdated: страница открывается, в строках — только подсвеченные версии
        var outdated = await GetAsync("/Admin/Users?Outdated=true");
        Assert.Contains("name=\"Outdated\" value=\"true\"", outdated);
    }

    /// <summary>
    ///     Общий логин на двух ПК (B1): два запуска App (сессии X-Request-Id) под админом — «Online · N App» в /Admin/Users и список
    ///     на Overview; компьютер и версия — из записи «AutoDispatch started», у запуска без неё — хвост сессии </summary>
    [Fact]
    public async Task Test02_SeveralAppsUnderOneLogin() {
        var tag = Guid.NewGuid().ToString("N")[..6];
        var withMachine = $"20261210-000000-{tag}";
        var withoutMachine = $"20261210-000001-{tag}";
        var machine = $"TESTPC{tag} (tester) 9.9.9.9";

        using var app = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true });
        var signIn = await app.PostAsJsonAsync($"{AppSettings.Website}/Api/Account/SignIn",
            new SignInViewModel { Email = AppSettings.AdminEmail, Password = _password });
        app.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (string)JObject.Parse(await signIn.Content.ReadAsStringAsync())["token"]);
        async Task PostLogsAsync(string session, ClientLogBatchDto batch) {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{AppSettings.Website}/Api/Logs") { Content = JsonContent.Create(batch) };
            request.Headers.Add("X-Request-Id", $"{session}-1");
            Assert.Equal(HttpStatusCode.OK, (await app.SendAsync(request)).StatusCode);
        }
        // как App.xaml.cs при старте
        await PostLogsAsync(withMachine, new ClientLogBatchDto {
            Session = withMachine,
            Entries = [new ClientLogEntryDto {
                Time = DateTime.UtcNow, Level = "Information", Scope = "session", Message = "AutoDispatch started. Version 9.9.9.9, logs at C:\\test",
                Details = $"Version 9.9.9.9\r\nOS test\r\nMachine TESTPC{tag}, user tester\r\nSession {withMachine}\r\nLogs at C:\\test"
            }]
        });
        await PostLogsAsync(withoutMachine, new ClientLogBatchDto { Session = withoutMachine });

        using var http = await SignInSiteAsync();
        // запись лога попадает в БД пачкой — ждать до 15 с
        string users = null;
        for (var i = 0; i < 30; i++) {
            users = WebUtility.HtmlDecode(await GetAsync(http, "/Admin/Users?Activity=Online"));
            if (users.Contains(machine)) break;
            await Task.Delay(500);
        }
        Assert.Contains(machine, users);
        Assert.Contains($"session …{tag}", users);
        Assert.True(Int32.Parse(Regex.Match(users, @"Online · (\d+) App").Groups[1].Value) >= 2, "Online · N App");

        var overview = WebUtility.HtmlDecode(await GetAsync(http, "/Admin/Monitor"));
        Assert.Contains(machine, overview);
        Assert.Contains($"session …{tag}", overview);
        Assert.Matches(@"App · \d+\s*</span>", overview);
    }
}
