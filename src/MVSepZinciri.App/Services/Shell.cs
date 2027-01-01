using System.Diagnostics;

namespace MVSepZinciri.App.Services;

/// <summary>Windows'ta klasör ve bağlantı açma işleri; diğer platformlarda geliştirme için makul karşılıklar.</summary>
public static class Shell
{
    public static void OpenFolder(string path)
    {
        if (OperatingSystem.IsWindows())
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        else if (OperatingSystem.IsMacOS())
            Process.Start("open", $"\"{path}\"");
        else
            Process.Start("xdg-open", $"\"{path}\"");
    }

    public static void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
