using Avalonia.Headless.XUnit;
using Stemline.App.ViewModels;
using Stemline.Core;
using Xunit;

namespace Stemline.UiSmokeTests;

public sealed class ApiKeySecretTests
{
    private const string FakeSecret = "test-only-env-secret-value";
    private const string StoredKey = "stored-settings-key";

    public ApiKeySecretTests() => L.Language = AppLanguage.English;

    [AvaloniaFact]
    public async Task SecretKey_IsUsedForTestAndQueue_AndNeverPersisted()
    {
        var temp = Path.Combine(Path.GetTempPath(), "mvsep-secret-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(temp, "cikti");
        Directory.CreateDirectory(outDir);
        try
        {
            var song = Path.Combine(temp, "parca.mp3");
            File.WriteAllBytes(song, [1, 2, 3, 4, 5, 6, 7, 8]);

            var store = new SettingsStore(Path.Combine(temp, "config"), useDpapi: false);
            store.Save(new AppSettings
            {
                ApiKey = StoredKey,
                ServerId = "global",
                TimeoutSeconds = 60,
                OutputFolder = outDir,
            });

            var api = new PreviewApi();
            var vm = new MainViewModel(store, api, new PipelineRunner(api, Path.Combine(temp, "work")),
                name => name == ApiKeyResolver.EnvironmentVariableName ? FakeSecret : null);

            await vm.InitializeAsync();

            Assert.True(vm.IsApiKeyFromSecret);
            Assert.False(vm.CanEditApiKey);
            Assert.Contains("API key: read from the Secret (MVSEP_API_KEY).", vm.LogText);
            Assert.DoesNotContain(FakeSecret, vm.LogText);

            // Secret varken alan devre dışıdır; programatik olarak yazılmaya çalışılsa bile kaydedilmez.
            vm.OpenSettings();
            vm.DraftApiKey = "should-be-ignored";
            vm.DraftTimeout = 75;
            vm.DraftOutputFolder = outDir;
            Assert.True(vm.SaveSettings());

            var json = File.ReadAllText(store.FilePath);
            Assert.DoesNotContain(FakeSecret, json);
            Assert.DoesNotContain("should-be-ignored", json);
            var reloaded = store.Load();
            Assert.Equal(StoredKey, reloaded.ApiKey);
            Assert.Equal(75, reloaded.TimeoutSeconds);

            // Bağlantı testi anahtarı Secret'tan alır.
            vm.OpenSettings();
            await vm.TestConnectionsAsync();
            Assert.Equal(FakeSecret, api.LastUserKey);
            Assert.Contains("from Secret", vm.TestKeyStatus);
            Assert.DoesNotContain(FakeSecret, vm.TestKeyStatus);
            Assert.DoesNotContain(FakeSecret, vm.LogText);
            vm.CloseOverlay();

            // Kuyruk da anahtarı Secret'tan alır; sahte API iş oluştururken hata verir.
            vm.AddFiles([song]);
            await vm.RunQueueAsync();
            Assert.Equal(FakeSecret, api.LastCreateKey);
            Assert.False(vm.IsRunning);
            Assert.Equal(SongRunState.Error, vm.Songs[0].Status);
            Assert.DoesNotContain(FakeSecret, vm.LogText);
            Assert.DoesNotContain(FakeSecret, File.ReadAllText(store.FilePath));
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }
}
