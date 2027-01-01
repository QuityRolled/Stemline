using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MVSepZinciri.App.ViewModels;
using MVSepZinciri.App.Views;
using MVSepZinciri.Core;

namespace MVSepZinciri.App;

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
            var viewModel = new MainViewModel(settingsStore, api, runner);

            desktop.MainWindow = new MainWindow { DataContext = viewModel };
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
