using System.Text.RegularExpressions;

namespace AutoDispatch.Web.Logic.Helpers;

/// <summary>
///     Версия App из User-Agent («AutoDispatch/1.0.0.4»). Старше обязательной из манифеста ClickOnce — вход отклоняется (как AutoCall V3),
///     запросы уже запущенного App — тоже (AppVersionMiddleware): ClickOnce обновляет только при запуске из «Пуска», а exe со значка на
///     панели задач запускается мимо него (AI/wiki/bugs.md B15) </summary>
public static class AppVersionHelper {

    private static readonly Regex ClientVersion = new(@"\bAutoDispatch/(\d+(?:\.\d+){1,3})\b", RegexOptions.Compiled);

    /// <summary> null — версия подходит или сравнить не с чем (не App, приложение не опубликовано); иначе — текст для окна входа </summary>
    public static string GetOutdatedMessage(string userAgent, string minimumVersion, string downloadUrl) {
        var match = ClientVersion.Match(userAgent ?? "");
        if (match.Success == false || Version.TryParse(minimumVersion, out var minimum) == false) {
            return null;
        }
        if (Version.Parse(match.Groups[1].Value) >= minimum) {
            return null;
        }
        // без номеров версий — пользователю нужно только, что делать; окно входа App — 300 px, высота по тексту
        return "Your AutoDispatch version is outdated. Start AutoDispatch from the Start menu, it updates automatically, or download it at " +
            $"{downloadUrl}. If you start AutoDispatch from a taskbar icon, unpin it and pin AutoDispatch from the Start menu.";
    }
}
