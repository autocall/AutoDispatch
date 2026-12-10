using System.Collections.Concurrent;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Data.Enums;

namespace AutoDispatch.Web.Logic.Monitoring;

/// <summary>
///     Singleton: кто делал запросы и когда. Заполняется middleware на каждый аутентифицированный запрос,
///     читается страницей мониторинга, сбрасывается в UserActivity фоновым сервисом </summary>
public class OnlineTracker {

    public record Entry(Guid UserId, Guid CompanyId, string Email, LoginSourceEnum Source, DateTime LastSeen);

    public record SessionEntry(Guid UserId, string Session, DateTime LastSeen);

    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();
    private readonly ConcurrentDictionary<(Guid UserId, string Session), SessionEntry> _sessions = new();

    /// <summary> session — запуск App из X-Request-Id; у сайта null </summary>
    public void Touch(Guid userId, Guid companyId, string email, LoginSourceEnum source, string session = null) {
        var now = DateTime.UtcNow;
        _entries[userId] = new Entry(userId, companyId, email, source, now);
        if (session != null) {
            _sessions[(userId, session)] = new SessionEntry(userId, session, now);
        }
    }

    /// <summary>
    ///     Онлайн сейчас: запрос был не позже AppSettings.OnlineTimeout назад </summary>
    public List<Entry> GetOnline() {
        var since = DateTime.UtcNow - AppSettings.OnlineTimeout;
        return _entries.Values.Where(e => e.LastSeen >= since).OrderByDescending(e => e.LastSeen).ToList();
    }

    /// <summary>
    ///     Запущенные App онлайн (как GetOnline): у общего логина Dispatch — по копии на каждый ПК (AI/wiki/bugs.md B1) </summary>
    public List<SessionEntry> GetOnlineSessions() {
        var since = DateTime.UtcNow - AppSettings.OnlineTimeout;
        return _sessions.Values.Where(e => e.LastSeen >= since).ToList();
    }

    public List<Entry> GetSeenSince(DateTime since) {
        return _entries.Values.Where(e => e.LastSeen >= since).ToList();
    }

    /// <summary>
    ///     Убрать тех, кого не было сутки, чтобы словарь не рос </summary>
    public void Cleanup() {
        var limit = DateTime.UtcNow.AddDays(-1);
        foreach (var key in _entries.Where(e => e.Value.LastSeen < limit).Select(e => e.Key).ToList()) {
            _entries.TryRemove(key, out _);
        }
        foreach (var key in _sessions.Where(e => e.Value.LastSeen < limit).Select(e => e.Key).ToList()) {
            _sessions.TryRemove(key, out _);
        }
    }
}
