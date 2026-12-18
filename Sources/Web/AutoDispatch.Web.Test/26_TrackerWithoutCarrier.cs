using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit.Abstractions;
using AutoDispatch.Web.Common;

namespace AutoDispatch.Web.Test;

/// <summary>
///     B16 (AI/wiki/bugs.md): позиция CarrierView по грузу без карриера — трекер выключается автоматически, позиция в груз не пишется.
///     Против поднятого сервера в Debug и его БД: в Debug запись в CarrierView не уходит (BaseWebService.IsBlockedInDebug), поэтому
///     проверяется ветка «CarrierView не ответил» — ошибка в логе, трекер у груза остаётся, позиция не записана; настоящий CarrierView не трогается.
///     Груз — существующий с трекером без карриера (старые трекеры V1, их ~10 000), сам груз не меняется </summary>
[Collection("LocalData")]
public class TrackerWithoutCarrier_Test {

    private readonly ITestOutputHelper _output;
    private readonly string _connectionString;
    private readonly string _logConnectionString;

    public TrackerWithoutCarrier_Test(ITestOutputHelper output) {
        this._output = output;
        var serverDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoDispatch.Web.Server"));
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(serverDir, "appsettings.Development.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();
        this._connectionString = configuration.GetConnectionString("DefaultConnection");
        this._logConnectionString = configuration.GetConnectionString("LogConnection");
    }

    [Fact]
    public async Task Test01_PositionWithoutCarrier() {
        // трекер, который есть ровно у одного живого груза без карриера
        var (loadId, trackerId, index) = await QueryAsync(_connectionString, @"
            SELECT TOP 1 l.EntityId, l.TrackerId, l.[Index] FROM Load l
            WHERE l.IsDeleted = 0 AND l.DatCompanyId IS NULL AND l.TrackerId IN
                (SELECT TrackerId FROM Load WHERE IsDeleted = 0 AND TrackerId IS NOT NULL GROUP BY TrackerId HAVING COUNT(*) = 1)
            ORDER BY l.CreatedDate DESC",
            r => (r.GetGuid(0), r.GetInt32(1), r.GetInt32(2)));
        var positionsBefore = await ScalarAsync<int>(_connectionString, $"SELECT COUNT(*) FROM HistoryLocationLoad WHERE LoadId = '{loadId}'");
        var logIdBefore = await ScalarAsync<long>(_logConnectionString, "SELECT CONVERT(bigint, ISNULL(MAX(Id), 0)) FROM Log");
        _output.WriteLine($"load {index} ({loadId}), tracker {trackerId}, positions {positionsBefore}");

        var body = "{\"load\":{\"id\":" + trackerId + ",\"load_id\":\"" + index + "\",\"driver_phone\":\"+10000000000\",\"driver_is_late\":false," +
                   "\"client_url\":null,\"statuses\":[],\"locations\":[{\"comment\":null},{\"comment\":null}]}," +
                   "\"position\":{\"type\":\"drive\",\"address\":\"Test, IL\",\"latitude\":41.88,\"longitude\":-87.63}}";
        using var http = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true });
        var response = await http.PostAsync($"{AppSettings.Website}/Dispatch/UpdateLocation", new StringContent(body, Encoding.UTF8, "application/json"));
        var text = await response.Content.ReadAsStringAsync();
        _output.WriteLine(text);
        Assert.True(response.IsSuccessStatusCode, text);
        Assert.Contains("true", text.ToLower()); // ответ CarrierView — как при обычной позиции

        // позиция чужого водителя в груз не записана, трекер в Debug не выключен (CarrierView не вызывался)
        Assert.Equal(positionsBefore, await ScalarAsync<int>(_connectionString, $"SELECT COUNT(*) FROM HistoryLocationLoad WHERE LoadId = '{loadId}'"));
        Assert.Equal(trackerId, await ScalarAsync<int>(_connectionString, $"SELECT TrackerId FROM Load WHERE EntityId = '{loadId}'"));
        // в логе — попытка выключения с номером груза и трекера
        // лог пишется в БД пачками — ждать до 10 с
        string message = null;
        for (var i = 0; i < 20 && message == null; i++) {
            message = await ScalarAsync<string>(_logConnectionString,
                $"SELECT TOP 1 Message FROM Log WHERE Id > {logIdBefore} AND Message LIKE 'Tracker auto-disable failed: load%{loadId}%' ORDER BY Id");
            if (message == null) await Task.Delay(500);
        }
        _output.WriteLine(message);
        Assert.Contains($"tracker {trackerId}", message);
        // запрос выключения в CarrierView — своей строкой, как создание трекера, с тегом CarrierView (Scope) и отказом Debug под ним (2026-12-18)
        Assert.Equal(1, await ScalarAsync<int>(_logConnectionString,
            $"SELECT COUNT(*) FROM Log WHERE Id > {logIdBefore} AND Message = 'CarrierView DisableLoad: tracker {trackerId}' AND Scope = 'carrierview'"));
        Assert.Equal(1, await ScalarAsync<int>(_logConnectionString,
            $"SELECT COUNT(*) FROM Log WHERE Id > {logIdBefore} AND Message LIKE 'Debug: not sent — CarrierView PATCH /api/loads/{trackerId}/disable' AND Scope = 'carrierview'"));
    }

    /// <summary>
    ///     Ошибка обработки webhook (2026-12-18): в Details — исключение и тело webhook. Без position обработка падает до записи
    ///     позиции и выключения трекера — груз не меняется </summary>
    [Fact]
    public async Task Test02_WebhookErrorWithBody() {
        var (_, trackerId, index) = await QueryAsync(_connectionString, @"
            SELECT TOP 1 l.EntityId, l.TrackerId, l.[Index] FROM Load l
            WHERE l.IsDeleted = 0 AND l.DatCompanyId IS NULL AND l.TrackerId IN
                (SELECT TrackerId FROM Load WHERE IsDeleted = 0 AND TrackerId IS NOT NULL GROUP BY TrackerId HAVING COUNT(*) = 1)
            ORDER BY l.CreatedDate DESC",
            r => (r.GetGuid(0), r.GetInt32(1), r.GetInt32(2)));
        var logIdBefore = await ScalarAsync<long>(_logConnectionString, "SELECT CONVERT(bigint, ISNULL(MAX(Id), 0)) FROM Log");
        var body = "{\"load\":{\"id\":" + trackerId + ",\"load_id\":\"" + index + "\",\"driver_phone\":\"+10000000000\",\"statuses\":[]," +
                   "\"locations\":[{\"comment\":null},{\"comment\":null}]}}";
        using var http = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true });
        var response = await http.PostAsync($"{AppSettings.Website}/Dispatch/UpdateLocation", new StringContent(body, Encoding.UTF8, "application/json"));
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("false", text.ToLower()); // как в V1: 200 {Success: false, Error}

        string details = null;
        for (var i = 0; i < 20 && details == null; i++) {
            details = await ScalarAsync<string>(_logConnectionString,
                $"SELECT TOP 1 Details FROM Log WHERE Id > {logIdBefore} AND Level = 'Error' AND Message LIKE 'UpdateLocation: NullReferenceException%' ORDER BY Id");
            if (details == null) await Task.Delay(500);
        }
        _output.WriteLine(details);
        Assert.Contains("NullReferenceException", details);
        Assert.Contains(body, details);
    }

    /// <summary>
    ///     Тег CarrierView на /Admin/Logs (Scope carrierview, 2026-12-18): позиция по грузу без карриера даёт запрос выключения трекера —
    ///     в строке Source появляется тег, по нему видна эта запись. В Debug в CarrierView ничего не уходит, груз не меняется </summary>
    [Fact]
    public async Task Test03_CarrierViewTagOnLogsPage() {
        var (_, trackerId, index) = await QueryAsync(_connectionString, @"
            SELECT TOP 1 l.EntityId, l.TrackerId, l.[Index] FROM Load l
            WHERE l.IsDeleted = 0 AND l.DatCompanyId IS NULL AND l.TrackerId IN
                (SELECT TrackerId FROM Load WHERE IsDeleted = 0 AND TrackerId IS NOT NULL GROUP BY TrackerId HAVING COUNT(*) = 1)
            ORDER BY l.CreatedDate DESC",
            r => (r.GetGuid(0), r.GetInt32(1), r.GetInt32(2)));
        var logIdBefore = await ScalarAsync<long>(_logConnectionString, "SELECT CONVERT(bigint, ISNULL(MAX(Id), 0)) FROM Log");
        var body = "{\"load\":{\"id\":" + trackerId + ",\"load_id\":\"" + index + "\",\"driver_phone\":\"+10000000000\",\"driver_is_late\":false," +
                   "\"client_url\":null,\"statuses\":[],\"locations\":[{\"comment\":null},{\"comment\":null}]}," +
                   "\"position\":{\"type\":\"drive\",\"address\":\"Test, IL\",\"latitude\":41.88,\"longitude\":-87.63}}";
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, ServerCertificateCustomValidationCallback = (_, _, _, _) => true });
        Assert.True((await http.PostAsync($"{AppSettings.Website}/Dispatch/UpdateLocation", new StringContent(body, Encoding.UTF8, "application/json"))).IsSuccessStatusCode);
        var line = $"CarrierView DisableLoad: tracker {trackerId}";
        for (var i = 0; i < 20 && await ScalarAsync<int>(_logConnectionString, $"SELECT COUNT(*) FROM Log WHERE Id > {logIdBefore} AND Message = '{line}'") == 0; i++) {
            await Task.Delay(500);
        }

        // вход админом (cookie), как AdminUsers_Test
        var serverDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoDispatch.Web.Server"));
        var password = new ConfigurationBuilder().AddJsonFile(Path.Combine(serverDir, "appsettings.Development.json"), optional: true)
            .AddEnvironmentVariables().Build()["Secrets:System:Password"];
        var loginPage = await http.GetStringAsync($"{AppSettings.Website}/Account/LogIn");
        var token = Regex.Match(loginPage, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var login = await http.PostAsync($"{AppSettings.Website}/Account/LogIn", new FormUrlEncodedContent(new Dictionary<string, string> {
            ["__RequestVerificationToken"] = token, ["Email"] = AppSettings.AdminEmail, ["Password"] = password, ["RememberMe"] = "false"
        }));
        Assert.Equal(System.Net.HttpStatusCode.Redirect, login.StatusCode);

        var logs = await http.GetStringAsync($"{AppSettings.Website}/Admin/Logs");
        Assert.Matches("title=\"carrierview\"\\s+href=\"[^\"]*Scope=carrierview[^\"]*\">\\s*CarrierView\\s*</a>", logs);
        var tagged = await http.GetStringAsync($"{AppSettings.Website}/Admin/Logs?Scope=carrierview");
        Assert.Contains(line, tagged);
        Assert.DoesNotContain("TrackerId:", tagged); // webhook — без тега
    }

    private static async Task<T> ScalarAsync<T>(string connectionString, string sql) {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)await command.ExecuteScalarAsync();
    }

    private static async Task<T> QueryAsync<T>(string connectionString, string sql, Func<SqlDataReader, T> read) {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "no load with a tracker and without a carrier");
        return read(reader);
    }
}
