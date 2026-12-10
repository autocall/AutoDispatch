using LinqToDB;
using LinqToDB.Async;
using LinqToDB.AspNet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using AutoDispatch.Dtos.Dtos;
using AutoDispatch.Web.Data.Context;
using AutoDispatch.Web.Data.Entities.Dispatch;
using AutoDispatch.Web.Logic.Helpers.Dispatch;

namespace AutoDispatch.Web.Test;

/// <summary>
///     B17 (AI/wiki/bugs.md): груз уходит в App с MC# и контактами брокера и с контактами клиента — иначе сохранение из карточки стирало их
///     брокеру и клиенту (SaveCompaniesAsync). Против БД сервера (ConnectionStrings:DefaultConnection): брокер и клиент — существующие,
///     MC# и контакты меняются в транзакции и откатываются </summary>
[Collection("LocalData")]
public class LoadCompanyNames_Test {

    private readonly string _connectionString;

    public LoadCompanyNames_Test() {
        var serverDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AutoDispatch.Web.Server"));
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(serverDir, "appsettings.Development.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();
        this._connectionString = configuration.GetConnectionString("DefaultConnection");
    }

    [Fact]
    public async Task Test01_BrokerMcAndContacts_CustomerContacts() {
        var services = new ServiceCollection();
        services.AddLinqToDBContext<LinqToDbContext>((provider, options) => options.UseSqlServer(_connectionString));
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LinqToDbContext>();

        var brokerId = await db.GetTable<DatCompany>().Where(e => e.EntityType == 1 && e.IsDeleted == false).Select(e => e.EntityId).FirstAsync();
        var customerId = await db.GetTable<CustomerCompany>().Where(e => e.IsDeleted == false).Select(e => e.EntityId).FirstAsync();
        await using var transaction = await db.BeginTransactionAsync();
        try {
            await db.GetTable<DatCompany>().Where(e => e.EntityId == brokerId)
                .Set(e => e.McNumber, 999017).Set(e => e.Contacts, "B17 broker contacts").UpdateAsync();
            await db.GetTable<CustomerCompany>().Where(e => e.EntityId == customerId)
                .Set(e => e.Contacts, "B17 customer contacts").UpdateAsync();
            LoadCompanyNames.RemoveDatBroker(brokerId);
            LoadCompanyNames.RemoveCustomer(customerId);

            // первый раз — из БД, второй — из кэша
            for (var i = 0; i < 2; i++) {
                var brokerLoad = new LoadDto { DatBrokerId = brokerId };
                var customerLoad = new LoadDto { CustomerId = customerId };
                await new List<LoadDto> { brokerLoad, customerLoad }.IncludeCompaniesAsync(db);
                Assert.NotNull(brokerLoad.DatBrokerCompany);
                Assert.Equal(999017, brokerLoad.McNumber);
                Assert.Equal("B17 broker contacts", brokerLoad.Contacts);
                Assert.NotNull(customerLoad.CustomerCompany);
                Assert.Null(customerLoad.McNumber);
                Assert.Equal("B17 customer contacts", customerLoad.Contacts);
            }
        } finally {
            await transaction.RollbackAsync();
            LoadCompanyNames.RemoveDatBroker(brokerId);
            LoadCompanyNames.RemoveCustomer(customerId);
        }
    }
}
