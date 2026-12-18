using AutoDispatch.Web.Logic.Services;

namespace AutoDispatch.Web.Test;

/// <summary>
///     Том документов (AI/wiki/bugs.md B23): /files на одном разделе с /logs — значит, на системном диске (контейнер стартовал раньше
///     тома) → «Wrong documents disk» на /Admin/Monitor, /health 503, Error при старте. Строки /proc/self/mountinfo — с хоста
///     3.147.173.23 (2026-12-18) и как было 2026-12-17 </summary>
public class DocumentsVolume_Test {

    private const string Root = "732 600 0:123 / / rw,relatime - overlay overlay rw,lowerdir=/var/lib/docker/overlay2/l/A";
    private const string Logs = "753 732 259:5 /home/autodispatch/logs /logs rw,relatime - ext4 /dev/root rw,discard,errors=remount-ro,commit=30";
    private const string Keys = "751 732 259:5 /home/autodispatch/keys /keys rw,relatime - ext4 /dev/root rw,discard,errors=remount-ro,commit=30";

    /// <summary> Том смонтирован до старта контейнера — /files на своём разделе </summary>
    [Fact]
    public void Test01_Volume() {
        string[] mountinfo = [Root, Keys, Logs, "757 732 259:2 / /files rw,noatime - ext4 /dev/nvme1n1 rw"];
        Assert.Equal("259:2", MetricService.GetDevice("/files/", mountinfo));
        Assert.Equal("259:2", MetricService.GetDevice("/files/_temp", mountinfo));
        Assert.Equal("259:5", MetricService.GetDevice("/logs/", mountinfo));
        // каталог без своей точки монтирования — корень контейнера; /filesX — не /files
        Assert.Equal("0:123", MetricService.GetDevice("/app", mountinfo));
        Assert.Equal("0:123", MetricService.GetDevice("/filesX", mountinfo));
    }

    /// <summary> 2026-12-17: контейнер стартовал раньше тома — /files взял пустую точку монтирования на системном диске, как /logs </summary>
    [Fact]
    public void Test02_SystemDisk() {
        string[] mountinfo = [Root, Keys, Logs, "757 732 259:5 /home/autodispatch/files /files rw,noatime - ext4 /dev/root rw,discard"];
        Assert.Equal(MetricService.GetDevice("/logs/", mountinfo), MetricService.GetDevice("/files/", mountinfo));
    }

    /// <summary> У разработчика (Windows) не проверяется: оба каталога могут быть на одном диске </summary>
    [Fact]
    public void Test03_NotLinux() {
        if (OperatingSystem.IsLinux() == false) {
            Assert.True(MetricService.IsDocumentsVolume());
        }
    }
}
