using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Stemline.App.ViewModels;
using Stemline.App.Views;
using Stemline.Core;

namespace Stemline.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Uygulama tek pencerede çalışır; servisler burada bir kez oluşturulur.
            var settingsStore = new SettingsStore();
            IMvsepApi api = new MvsepApiClient();
            var runner = new PipelineRunner(api);
            var updateService = new UpdateService(currentVersion: AppVersion.Current);
            var viewModel = new MainViewModel(
                settingsStore,
                api,
                runner,
                updater: updateService,
                updateRestart: request =>
                {
                    // Helper kopyası başlatılır, ardından uygulama temiz biçimde kapanır.
                    if (UpdateRestart.Launch(request.StagingDir, request.TargetDir))
                        desktop.Shutdown();
                });

            desktop.MainWindow = new MainWindow { DataContext = viewModel };
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
