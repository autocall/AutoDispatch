using System.Diagnostics;
using System.Text.RegularExpressions;
using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using Microsoft.Extensions.DependencyInjection;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Data.Entities.Log;
using AutoDispatch.Web.Logic.Dtos.Log;
using AutoDispatch.Web.Logic.Monitoring;

namespace AutoDispatch.Web.Logic.Services;

/// <summary>
///     Данные для /Admin/Monitor: пинг обеих БД, онлайн-пользователи </summary>
public class MonitorService : BaseService {

    private OnlineTracker Tracker => Host.ServiceProvider.GetRequiredService<OnlineTracker>();

    /// <summary> Запись App при старте (App.xaml.cs) </summary>
    private const string StartedMessage = "AutoDispatch started";
    private static readonly Regex MachineDetail = new(@"^Machine (.+), user (.+?)\r?$", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex VersionDetail = new(@"^Version (\S+)\r?$", RegexOptions.Multiline | RegexOptions.Compiled);

    public MonitorService(ServicesHost host) : base(host) { }

    public async Task<List<DbPingDto>> PingAsync() {
        return [
            await PingAsync(UnitOfWork.Context, AppSettings.DataBaseName),
            await PingAsync(UnitOfWork.LogContext, AppSettings.LogDataBaseName)
        ];
    }

    public async Task<List<OnlineUserDto>> GetOnlineAsync() {
        var apps = await GetOnlineAppsAsync();
        return Tracker.GetOnline().Select(e => new OnlineUserDto {
            UserId = e.UserId,
            CompanyId = e.CompanyId,
            Email = e.Email,
            Source = e.Source,
            LastSeen = e.LastSeen,
            Apps = apps.GetValueOrDefault(e.UserId) ?? []
        }).ToList();
    }

    /// <summary>
    ///     Запущенные App онлайн по пользователям. Компьютер и версия — из записи App «AutoDispatch started» того же запуска
    ///     (Details: «Version 1.0.0.4», «Machine PC, user PCCC»); поиск по UserName — по индексу IX_Log_UserName_Id </summary>
    public async Task<Dictionary<Guid, List<OnlineAppDto>>> GetOnlineAppsAsync() {
        var sessions = Tracker.GetOnlineSessions();
        if (sessions.Count == 0) {
            return new Dictionary<Guid, List<OnlineAppDto>>();
        }
        var userIds = sessions.Select(e => e.UserId).ToHashSet();
        var emails = Tracker.GetSeenSince(DateTime.MinValue).Where(e => userIds.Contains(e.UserId)).Select(e => e.Email).Distinct().ToList();
        var keys = sessions.Select(e => e.Session).Distinct().ToList();
        var started = (await UnitOfWork.LogContext.GetTable<LogEntry>()
                .Where(e => emails.Contains(e.UserName) && keys.Contains(e.Session) && e.Message.StartsWith(StartedMessage))
                .Select(e => new { e.Session, e.Details }).ToListAsync())
            .GroupBy(e => e.Session).ToDictionary(g => g.Key, g => g.First().Details);
        return sessions.GroupBy(e => e.UserId).ToDictionary(g => g.Key, g => g.Select(e => {
            var details = started.GetValueOrDefault(e.Session) ?? "";
            var machine = MachineDetail.Match(details);
            var version = VersionDetail.Match(details);
            return new OnlineAppDto {
                Session = e.Session,
                Machine = machine.Success ? $"{machine.Groups[1].Value} ({machine.Groups[2].Value})" : null,
                Version = version.Success ? version.Groups[1].Value : null,
                LastSeen = e.LastSeen
            };
        }).OrderBy(e => e.Machine ?? "~").ThenBy(e => e.Session).ToList());
    }

    #region [ private ]

    private static async Task<DbPingDto> PingAsync(DataConnection db, string name) {
        var sw = Stopwatch.StartNew();
        try {
            await db.ExecuteAsync<int>("select 1");
            return new DbPingDto { Name = name, Ok = true, Milliseconds = sw.Elapsed.TotalMilliseconds };
        } catch (Exception e) {
            return new DbPingDto { Name = name, Ok = false, Milliseconds = sw.Elapsed.TotalMilliseconds, Error = e.GetBaseException().Message };
        }
    }

    #endregion [ private ]
}
