using System.Xml.Linq;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Logic.Dtos;

namespace AutoDispatch.Web.Logic.Services;

/// <summary>
///     Блок Download на Home: ClickOnce AppV3 из AppSettings.DownloadPath (Home/Download WebV1) </summary>
public class DownloadService : BaseService {

    public DownloadService(ServicesHost host) : base(host) { }

    /// <summary>
    ///     Версии из манифеста развёртывания — их показывает AppV3 (VersionHelper), а не версия сборки </summary>
    public DownloadDto Get() {
        var path = Path.Combine(AppSettings.DownloadPath, AppSettings.DownloadApplicationFile);
        if (File.Exists(path) == false) {
            return new DownloadDto();
        }
        var elements = XDocument.Load(path).Root?.Elements().ToList() ?? [];
        return new DownloadDto {
            Version = elements.FirstOrDefault(e => e.Name.LocalName == "assemblyIdentity")?.Attribute("version")?.Value,
            MinimumVersion = elements.FirstOrDefault(e => e.Name.LocalName == "deployment")?.Attribute("minimumRequiredVersion")?.Value
        };
    }
}
