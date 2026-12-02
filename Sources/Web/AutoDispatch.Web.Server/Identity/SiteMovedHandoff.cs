using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace AutoDispatch.Web.Server.Identity;

/// <summary>
///     Пропуск со старого сайта myautocall.net (V1, SiteMovedController) после переезда: вошедший там пользователь
///     попадает сюда уже вошедшим (POST Account/Handoff). Формат: base64url(«audience|email|expires|nonce») + "." +
///     base64url(HMAC-SHA256 ключом Secrets:SiteMoved:HandoffKey от первой части). Живёт минуты, срабатывает один раз.
///     Так же, как в AutoCall V3 (там Audience = "v3") </summary>
public static class SiteMovedHandoff {

    public const string Audience = "dispatch";
    /// <summary>
    ///     V1 выдаёт пропуск на 2 минуты; дальше — подделка или чужие часы </summary>
    private static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(5);
    /// <summary>
    ///     Использованные nonce до истечения их пропуска. Один экземпляр сервера — памяти процесса достаточно </summary>
    private static readonly ConcurrentDictionary<string, long> UsedNonces = new();

    /// <summary>
    ///     Email из пропуска; null — пропуск неверный, просрочен, выдан другому сайту или уже использован </summary>
    public static string Validate(string token, string key, DateTimeOffset now) {
        if (String.IsNullOrEmpty(token) || String.IsNullOrEmpty(key)) return null;
        var dot = token.IndexOf('.');
        if (dot <= 0) return null;
        var payload = token[..dot];

        string[] parts;
        try {
            var signature = Base64Url.DecodeFromChars(token.AsSpan(dot + 1));
            var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.ASCII.GetBytes(payload));
            if (CryptographicOperations.FixedTimeEquals(expected, signature) == false) return null;
            parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(payload)).Split('|');
        } catch (FormatException) {
            return null;
        }
        if (parts.Length != 4 || parts[0] != Audience || long.TryParse(parts[2], out var expires) == false) return null;

        var nowUnix = now.ToUnixTimeSeconds();
        if (expires <= nowUnix || expires > nowUnix + (long)MaxLifetime.TotalSeconds) return null;

        foreach (var used in UsedNonces.Where(e => e.Value <= nowUnix)) {
            UsedNonces.TryRemove(used.Key, out _);
        }
        return UsedNonces.TryAdd(parts[3], expires) ? parts[1] : null;
    }
}
