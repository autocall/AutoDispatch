using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using AutoDispatch.Dtos.Enums;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Data.Entities.Dispatch;

namespace AutoDispatch.Web.Logic.Services.Dispatch;

/// <summary>
///     Чистка истории раз в сутки (V1 QuartzService.DoAsync; таблицы без префикса d_): события и положения удалённых грузов,
///     снимки HistoryObject старше HistoryExpiresDays, на которые не ссылаются живые объекты и грузы не в статусе Paid.
///     Отличия от V1 (bugs B3): на HistoryObject в V3 ссылаются внешние ключи NO_ACTION — события на удаляемые снимки удаляются
///     до снимков (V1 удалял их после, «HistoryId NOT IN HistoryObject»), в одной транзакции; текущий снимок Yard не удаляется
///     (в V1 исключения не было). В V1 удаление снимков не срабатывало вовсе: NOT IN по HistoryWarehouseId с NULL — поэтому
///     удаление снимков выключено флагом AppSettings.HistoryCleanupSnapshots (решено 2026-12-07 не включать, bugs B3) </summary>
public class HistoryCleanupService : DispatchBaseService {

    public HistoryCleanupService(ServicesHost host) : base(host) { }

    private sealed class Deleted {
        public int Events { get; set; }
        public int Locations { get; set; }
        public int Histories { get; set; }
    }

    public async Task DoAsync() {
        var historyExpires = AppSettings.HistoryExpiresDays;
        // снимки к удалению — один раз: сначала события на них (FK_Event_HistoryObject_HistoryId), потом сами снимки.
        // Пока AppSettings.HistoryCleanupSnapshots выключен, блок в запрос не входит
        var snapshots = $@"
SELECT [Id] INTO #history FROM [dbo].[HistoryObject] WHERE DATEDIFF(DAY, [CreatedDate], GETDATE()) > {historyExpires} AND
    -- Objects
    [Id] NOT IN (SELECT HistoryId FROM dbo.Driver) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.DatDriver) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.DatCompany) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.Trailer) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.Truck) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.Warehouse) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.SetupPacket) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.Load) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.Yard) AND
    -- Skips actual loads
    [ReferenceId] NOT IN (SELECT EntityId FROM dbo.Load WHERE Status <> {(int)LoadStatus.Completed} /*paid*/ AND [IsDeleted] = 0) AND
    -- HistoryLocation..
    [Id] NOT IN (SELECT HistoryId FROM dbo.HistoryLocationLoad) AND
    [Id] NOT IN (SELECT HistoryWarehouseId FROM dbo.HistoryLocationLoad WHERE HistoryWarehouseId IS NOT NULL) AND
    [Id] NOT IN (SELECT HistoryDatCompanyId FROM dbo.HistoryLocationLoad WHERE HistoryDatCompanyId IS NOT NULL) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.HistoryLocationTruck) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.HistoryLocationTrailer) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.HistoryLocationDriver) AND
    [Id] NOT IN (SELECT HistoryId FROM dbo.HistoryLocationDatDriver)

BEGIN TRANSACTION
DELETE FROM [dbo].[Event] WHERE [HistoryId] IN (SELECT [Id] FROM #history)
SET @events = @events + @@ROWCOUNT
DELETE FROM [dbo].[HistoryObject] WHERE [Id] IN (SELECT [Id] FROM #history)
SET @histories = @@ROWCOUNT
COMMIT TRANSACTION
DROP TABLE #history";
        var query = $@"
SET NOCOUNT ON
SET XACT_ABORT ON
DECLARE @events int, @locations int, @histories int = 0
-- deletes [Event] of deleted loads
DELETE FROM [dbo].[Event] WHERE [HistoryId] IN (SELECT [Id] FROM [dbo].[HistoryLocationLoad] WHERE [LoadId] IN (SELECT [EntityId] FROM [dbo].[Load] WHERE [IsDeleted] = 1))
SET @events = @@ROWCOUNT
-- deletes [HistoryLocationLoad] of deleted loads
DELETE FROM [dbo].[HistoryLocationLoad] WHERE [LoadId] IN (SELECT [EntityId] FROM [dbo].[Load] WHERE [IsDeleted] = 1)
SET @locations = @@ROWCOUNT
{(AppSettings.HistoryCleanupSnapshots ? snapshots : "")}
SELECT @events AS Events, @locations AS Locations, @histories AS Histories
";
        var timeout = Db.CommandTimeout;
        try {
            Db.CommandTimeout = (int)TimeSpan.FromMinutes(30).TotalSeconds;
            // прирост за сутки и размер таблиц (этап 9 плана): рост Event и HistoryObject — основной объём БД
            var since = DateTime.UtcNow.AddDays(-1);
            var events = await Table<Event>().CountAsync(e => e.CreatedDate >= since);
            var histories = await Table<HistoryObject>().CountAsync(e => e.CreatedDate >= since);
            var deleted = (await Db.QueryToListAsync<Deleted>(query)).Single();
            var eventTotal = await Table<Event>().LongCountAsync();
            var historyTotal = await Table<HistoryObject>().LongCountAsync();
            _l.i($"HistoryCleanupService.DoAsync Successed: deleted Event {deleted.Events}, HistoryLocationLoad {deleted.Locations}, " +
                 $"HistoryObject {deleted.Histories}; last 24 h — Event +{events}, HistoryObject +{histories}; " +
                 $"total — Event {eventTotal}, HistoryObject {historyTotal}");
        } finally {
            // не задан — -1, а LinqToDB не принимает отрицательное: исключение отсюда скрывало настоящую ошибку (bugs B3)
            if (timeout < 0) {
                Db.ResetCommandTimeout();
            } else {
                Db.CommandTimeout = timeout;
            }
        }
    }
}
