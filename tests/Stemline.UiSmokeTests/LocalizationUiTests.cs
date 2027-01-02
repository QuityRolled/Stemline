using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Stemline.App.ViewModels;
using Stemline.App.Views;
using Stemline.Core;
using Xunit;

namespace Stemline.UiSmokeTests;

public sealed class LocalizationUiTests
{
    public LocalizationUiTests() => L.Language = AppLanguage.English;

    [AvaloniaFact]
    public async Task DefaultIsEnglish_SwitchingToTurkishRefreshesUiImmediately_AndPersists()
    {
        var temp = Path.Combine(Path.GetTempPath(), "stemline-loc-ui-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(temp, "out");
        Directory.CreateDirectory(outDir);
        try
        {
            var song = Path.Combine(temp, "song.mp3");
            File.WriteAllBytes(song, [1, 2, 3, 4, 5, 6, 7, 8]);
            var configDir = Path.Combine(temp, "config");
            var store = new SettingsStore(configDir, useDpapi: false);
            store.Save(new AppSettings
            {
                ApiKey = "stored-key-not-real",
                ServerId = "global",
                TimeoutSeconds = 60,
                OutputFolder = outDir,
            });

            var api = new PreviewApi();
            var vm = new MainViewModel(store, api, new PipelineRunner(api, Path.Combine(temp, "work")), _ => null);
            var window = new MainWindow { DataContext = vm };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await vm.InitializeAsync();
            Dispatcher.UIThread.RunJobs();

            // Varsayılan dil İngilizce.
            Assert.Equal(AppLanguage.English, L.Language);
            Assert.Equal("en", vm.SelectedLanguage.Code);
            Assert.Equal("Stemline", window.Title);
            Assert.Equal("About", vm.Loc.AboutButton);
            Assert.Equal("Key read from Secret", vm.SecretStatusText);
            Assert.Contains("Stemline is ready.", vm.LogText);
            Assert.Contains("API key: read from the settings file", vm.LogText);

            vm.AddFiles([song]);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Waiting", vm.Songs[0].StatusText);
            Assert.Equal("Start separation", vm.PrimaryButtonText);
            Assert.Contains("0/1 completed", vm.SummaryText);

            // Ayarlardan Türkçeye geç: arayüz anında yenilenir.
            vm.OpenSettings();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(outDir, vm.DraftOutputFolder);
            Assert.Equal("Reset to default", vm.Loc.OutputFolderReset);
            vm.ResetDraftOutputFolder();
            Assert.Equal(AppPaths.GetDefaultOutputFolder(), vm.DraftOutputFolder);
            vm.DraftOutputFolder = outDir;
            vm.SelectedLanguage = vm.Languages.First(l => l.Code == "tr");
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(AppLanguage.Turkish, L.Language);
            Assert.Equal("Anahtar Secret'tan okundu", vm.SecretStatusText);
            Assert.Equal("Ayrımı başlat", vm.PrimaryButtonText);
            Assert.Equal("Bekliyor", vm.Songs[0].StatusText);
            Assert.Contains("0/1 tamamlandı", vm.SummaryText);
            Assert.Equal("Ayarlar", vm.Loc.SettingsButton);
            Assert.Equal("Bağlantı ve API ayarları", vm.Loc.SettingsTitle);
            Assert.Equal("Stemline", vm.Loc.AppTitle);
            Assert.Equal("Hakkında", vm.Loc.AboutButton);
            Assert.Contains("MVSep API anahtarı", vm.Loc.ApiKeyLabel);

            // Seçim settings.json içinde kalıcıdır; anahtar düz metin olarak yazılmaz.
            var json = File.ReadAllText(store.FilePath);
            Assert.Contains("\"language\": \"tr\"", json);
            Assert.DoesNotContain("stored-key-not-real", json);
            var reloaded = store.Load();
            Assert.Equal("tr", reloaded.Language);
            Assert.Equal("stored-key-not-real", reloaded.ApiKey);

            // Yeni oturum Türkçe açılır.
            var vm2 = new MainViewModel(store, api, new PipelineRunner(api, Path.Combine(temp, "work2")), _ => null);
            await vm2.InitializeAsync();
            Assert.Equal(AppLanguage.Turkish, L.Language);
            Assert.Equal("tr", vm2.SelectedLanguage.Code);
            Assert.Contains("Stemline hazır.", vm2.LogText);
            Assert.Equal("Ayrımı başlat", vm2.PrimaryButtonText);

            // İngilizceye geri dön.
            vm2.SelectedLanguage = vm2.Languages.First(l => l.Code == "en");
            Assert.Equal(AppLanguage.English, L.Language);
            Assert.Equal("Start separation", vm2.PrimaryButtonText);
            Assert.Equal("en", store.Load().Language);

            window.Close();
        }
        finally
        {
            L.Language = AppLanguage.English;
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }
}
