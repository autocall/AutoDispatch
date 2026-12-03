using AutoMapper;
using LinqToDB;
using LinqToDB.AspNet;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Data;
using AutoDispatch.Web.Data.Context;
using AutoDispatch.Web.Logic;
using AutoDispatch.Web.Logic.Mapping;
using AutoDispatch.Web.Logic.Services.Dispatch;
using AutoDispatch.Web.Server.Mapping;

namespace AutoDispatch.Web.Test;

/// <summary>
///     Чистка истории (bugs B3) против БД сервера (ConnectionStrings:DefaultConnection): свои снимки старше HistoryExpiresDays
///     без ссылок — удаляются, с событием — вместе с событием (FK_Event_HistoryObject_HistoryId); старый снимок активного груза,
///     свежий снимок и текущие снимки Yard — остаются. Удаляет и настоящие подходящие снимки локальной БД — это и есть чистка.
///     Пока AppSettings.HistoryCleanupSnapshots выключен — снимки и события не удаляются вовсе, прогон без ошибки </summary>
[Collection("LocalData")] // последовательно с 15, 16, 17, 19: пишет в локальную БД
public class HistoryCleanup_Test {

    private static readonly Guid DdmCompanyId = Guid.Parse("DF578A7C-71C4-426A-9CC1-A578D61AD492");

    private readonly ITestOutputHelper _output;
    private readonly string _connectionString;

    public HistoryCleanup_Test(ITestOutputHelper output) {
        this._output = output;
        var serverDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoDispatch.Web.Server"));
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(serverDir, "appsettings.Development.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();
        this._connectionString = configuration.GetConnectionString("DefaultConnection");
    }

    [Fact]
    public async Task Test01_DeletesOnlyExpiredUnreferenced() {
        var activeLoadId = (await ListAsync<Guid>("SELECT TOP 1 EntityId FROM [Load] WHERE Status <> 6 AND IsDeleted = 0", null)).Single();
        var yardHistories = await ListAsync<int>("SELECT HistoryId FROM Yard", null);
        Assert.NotEmpty(yardHistories);

        var orphan = await InsertHistoryAsync(Guid.NewGuid(), daysAgo: 60);
        var orphanWithEvent = await InsertHistoryAsync(Guid.NewGuid(), daysAgo: 60);
        var eventId = (await ListAsync<int>("INSERT INTO Event (CompanyId, CreatedDate, Type, HistoryId) OUTPUT INSERTED.Id " +
            "VALUES (@company, DATEADD(DAY, -60, GETUTCDATE()), 1, @p)", orphanWithEvent, ("@company", DdmCompanyId))).Single();
        var activeLoadOld = await InsertHistoryAsync(activeLoadId, daysAgo: 60);
        var recent = await InsertHistoryAsync(Guid.NewGuid(), daysAgo: 5);
        var mine = new[] { orphan, orphanWithEvent, activeLoadOld, recent };
        try {
            await CleanupAsync();

            var left = await ListAsync<int>($"SELECT Id FROM HistoryObject WHERE Id IN ({String.Join(",", mine)})", null);
            _output.WriteLine($"Left of {String.Join(",", mine)}: {String.Join(",", left)}");
            var eventLeft = await ListAsync<int>("SELECT Id FROM Event WHERE Id = @p", eventId);
            if (AppSettings.HistoryCleanupSnapshots) {
                Assert.DoesNotContain(orphan, left);
                Assert.DoesNotContain(orphanWithEvent, left);
                Assert.Empty(eventLeft);
            } else {
                // удаление снимков выключено до решения пользователя (plan «Чистка снимков истории») — не удаляется ничего
                Assert.Contains(orphan, left);
                Assert.Contains(orphanWithEvent, left);
                Assert.Single(eventLeft);
            }
            Assert.Contains(activeLoadOld, left);
            Assert.Contains(recent, left);
            Assert.Equal(yardHistories.Count, (await ListAsync<int>("SELECT h.Id FROM Yard y JOIN HistoryObject h ON h.Id = y.HistoryId", null)).Count);

            // второй прогон подряд: удалять нечего, ошибки нет
            await CleanupAsync();
        } finally {
            await ListAsync<int>("DELETE FROM Event WHERE Id = @p; SELECT 0", eventId);
            await ListAsync<int>($"DELETE FROM HistoryObject WHERE Id IN ({String.Join(",", mine)}); SELECT 0", null);
        }
    }

    /// <summary>
    ///     Как HistoryCleanupBackgroundService: сервис из ServicesHost своего scope, CommandTimeout соединения не задан (-1) </summary>
    private async Task CleanupAsync() {
        var services = new ServiceCollection();
        services.AddLinqToDBContext<LinqToDbContext>((provider, options) => options.UseSqlServer(_connectionString));
        services.AddLinqToDBContext<LogLinqToDbContext>((provider, options) => options.UseSqlServer(_connectionString));
        services.AddScoped<UnitOfWork>();
        var mapper = new MapperConfiguration(conf => {
            conf.AddProfile(new LogicMappingProfile());
            conf.AddProfile(new ViewMappingProfile());
            conf.AddProfile(new DispatchMappingProfile());
        }).CreateMapper();
        services.AddScoped(provider => new ServicesHost(provider.GetRequiredService<UnitOfWork>(), mapper, provider));
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ServicesHost>().GetService<HistoryCleanupService>().DoAsync();
    }

    private async Task<int> InsertHistoryAsync(Guid referenceId, int daysAgo) {
        return (await ListAsync<int>("INSERT INTO HistoryObject (Data, CreatedDate, ReferenceId, Undo) OUTPUT INSERTED.Id " +
            "VALUES (0x00, DATEADD(DAY, -@days, GETUTCDATE()), @p, 0)", referenceId, ("@days", daysAgo))).Single();
    }

    private async Task<List<T>> ListAsync<T>(string sql, object p, params (string Name, object Value)[] extra) {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        if (p != null) {
            command.Parameters.AddWithValue("@p", p);
        }
        foreach (var (name, value) in extra) {
            command.Parameters.AddWithValue(name, value);
        }
        var result = new List<T>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) {
            result.Add(reader.GetFieldValue<T>(0));
        }
        return result;
    }
}
