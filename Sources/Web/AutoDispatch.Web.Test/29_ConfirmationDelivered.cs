using System.Net;
using Microsoft.Extensions.Configuration;
using Xunit.Abstractions;
using AutoDispatch.Web.Common;

namespace AutoDispatch.Web.Test;

/// <summary>
///     /Confirmation доставленного груза против поднятого сервера и его БД (только чтение). Delivered и Move to Accounting на Broker Dispatch
///     переносят карриера в HistoryDatCompanyId (App LoadViewModel.SaveHistory): подписанный груз — страница «was signed» с Download,
///     неподписанный — Error, как V1 (AI/wiki/plan.md «Страница confirmation после доставки») </summary>
public class ConfirmationDelivered_Test {

    private readonly ITestOutputHelper _output;
    private readonly string _connectionString;

    public ConfirmationDelivered_Test(ITestOutputHelper output) {
        this._output = output;
        var serverDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoDispatch.Web.Server"));
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(serverDir, "appsettings.Development.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();
        this._connectionString = configuration.GetConnectionString("DefaultConnection");
    }

    private static HttpClient Http() => new(new HttpClientHandler {
        ServerCertificateCustomValidationCallback = (sender, certificate, chain, errors) => true
    }) { Timeout = TimeSpan.FromSeconds(90) };

    /// <summary>
    ///     Последний доставленный груз: карриер только в HistoryDatCompanyId (и он есть в DatCompany), подписан или нет </summary>
    private async Task<Guid?> DeliveredLoadAsync(bool signed) {
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $@"
            SELECT TOP 1 l.EntityId FROM Load l
            JOIN DatCompany c ON c.EntityId = l.HistoryDatCompanyId
            JOIN DispatchCompany d ON d.EntityId = l.DispatchCompanyId
            WHERE l.IsDeleted = 0 AND l.Board = 3 AND l.DatCompanyId IS NULL AND l.ConfirmationFile IS NOT NULL
              AND l.ConfirmedDate IS {(signed ? "NOT NULL" : "NULL")}
            ORDER BY l.LastModifiedDate DESC";
        return (Guid?)await command.ExecuteScalarAsync();
    }

    [Fact]
    public async Task Test01_SignedAfterDelivery() {
        var loadId = await DeliveredLoadAsync(signed: true);
        if (loadId == null) {
            _output.WriteLine("No signed delivered load in the database — not checked");
            return;
        }
        using var http = Http();
        var page = await http.GetAsync($"{AppSettings.Website}/Confirmation/?LoadId={loadId}");
        var html = await page.Content.ReadAsStringAsync();
        _output.WriteLine($"Load {loadId}: {page.StatusCode}, {html.Length} chars");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.DoesNotContain("Something went wrong", html);
        Assert.Contains("was signed", html);
        Assert.Contains($"/Confirmation/Download/{loadId}", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Test02_UnsignedAfterDelivery() {
        var loadId = await DeliveredLoadAsync(signed: false);
        if (loadId == null) {
            _output.WriteLine("No unsigned delivered load in the database — not checked");
            return;
        }
        using var http = Http();
        var page = await http.GetAsync($"{AppSettings.Website}/Confirmation/?LoadId={loadId}");
        var html = await page.Content.ReadAsStringAsync();
        _output.WriteLine($"Load {loadId}: {page.StatusCode}, {html.Length} chars");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Something went wrong", html);
    }
}
