using System.Collections.Concurrent;

namespace AutoDispatch.Web.Logic.Services.Dispatch;

/// <summary>
///     Singleton: текущее ожидание Api/Dispatch/Response по запускам App — пользователь + сессия из X-Request-Id
///     (V1 статические CurrentTasks — по userName). Новый запрос запуска отменяет его предыдущее ожидание — у клиента один канал
///     событий, повисший запрос после переподключения не должен держать поток. ПК под общим логином ждут каждый своё: в V1 они
///     отменяли друг друга по кругу (bugs B1, решено 2026-12-03); нет сессии — ключ по пользователю, как V1.
///     Count — запуски App в long-polling (метрики, этап 8) </summary>
public class DispatchPollRegistry {

    private readonly ConcurrentDictionary<(Guid UserId, string Session), CancellationTokenSource> _waiting = new();

    public int Count => _waiting.Count;

    /// <summary>
    ///     Отменяет предыдущее ожидание запуска App и регистрирует новое; токен связан с обрывом запроса </summary>
    public CancellationTokenSource Begin(Guid userId, string session, CancellationToken requestAborted) {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        if (_waiting.TryRemove((userId, session), out var previous)) {
            try {
                previous.Cancel();
            } catch (ObjectDisposedException) {
            }
        }
        _waiting[(userId, session)] = cts;
        return cts;
    }

    /// <summary>
    ///     Снимает ожидание, если его не заместил более новый запрос </summary>
    public void End(Guid userId, string session, CancellationTokenSource cts) {
        _waiting.TryRemove(new KeyValuePair<(Guid UserId, string Session), CancellationTokenSource>((userId, session), cts));
        cts.Dispose();
    }
}
