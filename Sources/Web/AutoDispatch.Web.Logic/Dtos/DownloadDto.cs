namespace AutoDispatch.Web.Logic.Dtos;

public class DownloadDto {
    /// <summary>
    ///     Версия ClickOnce-публикации AppV3; null — приложение не опубликовано </summary>
    public string Version { get; set; }

    /// <summary>
    ///     Обязательная версия публикации (minimumRequiredVersion): App старше неё не входит и не работает — AppVersionHelper </summary>
    public string MinimumVersion { get; set; }
}
