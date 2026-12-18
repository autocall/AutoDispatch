using AutoDispatch.Web.Common;
using AutoDispatch.Web.Logic;
using AutoDispatch.Web.Logic.Services.Dispatch;

namespace AutoDispatch.Web.Server.BackgroundServices;

/// <summary>
///     V1 BnsfRailwayJob (30 мин): отчёт BNSF по компаниям с BnsfLogin. В V1 выключен системным флагом (последний прогон
///     2025-03-13), здесь — AppSettings.BnsfRefreshEnabled: выключенный сервис не регистрируется (Program.cs) </summary>
public class BnsfRefreshBackgroundService : BaseBackgroundService {

    protected override TimeSpan Interval => AppSettings.BnsfRefreshInterval;
    protected override string Name => "bnsf-refresh";

    public BnsfRefreshBackgroundService(IServiceProvider serviceProvider) : base(serviceProvider) { }

    protected override Task ExecuteIterationAsync(ServicesHost host, CancellationToken stoppingToken) {
        return host.GetService<DispatchService>().BnsfRefreshes();
    }
}
