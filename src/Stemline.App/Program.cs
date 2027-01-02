using Avalonia;
using Stemline.Core;

namespace Stemline.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Güncelleme helper kipi: arayüz açmadan dosyaları değiştirir ve uygulamayı yeniden başlatır.
        if (args.Length > 0 && string.Equals(args[0], UpdateRestart.ApplyArgument, StringComparison.Ordinal))
        {
            Environment.ExitCode = UpdateRestart.RunApplyHelper(args[1..]);
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
