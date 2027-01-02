using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Stemline.App.ViewModels;
using Stemline.App.Views;
using Stemline.Core;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Stemline.UiSmokeTests.PreviewAppBuilder))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Stemline.UiSmokeTests;

public static class PreviewAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Stemline.App.App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "avares://Stemline/Assets/Fonts#Manrope",
                FontFallbacks =
                [
                    new FontFallback { FontFamily = new FontFamily("avares://Stemline/Assets/Fonts#Manrope") },
                    new FontFallback { FontFamily = new FontFamily("avares://Stemline/Assets/Fonts#Noto Sans Symbols 2") },
                ],
            });
}

/// <summary>Yalnızca arayüz görüntüsü ve bağlama testleri için sahte API; ağa çıkmaz.</summary>
public sealed class PreviewApi : IMvsepApi
{
    public string? LastUserKey { get; private set; }
    public string? LastCreateKey { get; private set; }

    public Task<UserInfo> GetUserAsync(ServerRegion region, string apiKey, ApiCallOptions options, Action<string>? log, CancellationToken ct)
    {
        LastUserKey = apiKey;
        return Task.FromResult(new UserInfo("Preview account", "", 1240, true));
    }

    public Task<ConnectionTestResult> TestServerAsync(ServerRegion region, ApiCallOptions options, CancellationToken ct)
    {
        if (region.Id == "sg")
            return Task.FromResult(new ConnectionTestResult(region, false, 0,
                "Bağlantı zaman aşımına uğradı (8 sn). Sunucu: sg.mvsep.com. Bağlantıyı test edip başka bir sunucu seçin veya zaman aşımını artırın."));
        if (region.Id == "hk")
            return Task.FromResult(new ConnectionTestResult(region, false, 0,
                "Sunucu geçici olarak yanıt vermiyor (HTTP 503). Kısa bir süre sonra tekrar denenecek."));
        var latency = region.Id == "global" ? 184 : region.Id == "de" ? 212 : 198;
        return Task.FromResult(new ConnectionTestResult(region, true, latency, "Erişilebilir"));
    }

    public Task<string> CreateSeparationAsync(ServerRegion region, string apiKey, SeparationRequest request, ApiCallOptions options, Action<string>? log, CancellationToken ct)
    {
        LastCreateKey = apiKey;
        throw new MvsepApiException(ApiErrorKind.Server, "MVSep sunucusu geçici bir hata döndürdü (test).", "test", isTransient: false);
    }

    public Task<SeparationStatus> GetStatusAsync(ServerRegion region, string hash, ApiCallOptions options, CancellationToken ct) =>
        Task.FromResult(new SeparationStatus { Hash = hash, Status = "processing", Message = "processing" });

    public Task<SeparationStatus> WaitForCompletionAsync(ServerRegion region, string hash, ApiCallOptions options, Action<SeparationStatus> onUpdate, Action<string>? log, CancellationToken ct) =>
        Task.FromResult(new SeparationStatus { Hash = hash, Status = "done", Message = "done" });

    public Task DownloadFileAsync(ServerRegion region, SeparationFile file, string destinationPath, ApiCallOptions options, Action<long, long?>? onProgress, Action<string>? log, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<bool> CancelJobAsync(ServerRegion region, string apiKey, string hash, ApiCallOptions options, Action<string>? log, CancellationToken ct) =>
        Task.FromResult(true);
}

public sealed class MainWindowPreviewTests
{
    public MainWindowPreviewTests() => L.Language = AppLanguage.English;

    private static readonly (string Name, string Detail)[] SampleLogs =
    [
        ("▶", "Kuyruk başlatıldı · 4 şarkı işlenecek · sunucu: Global (otomatik yönlendirme) · zaman aşımı: 60 sn"),
        ("", "POST https://mvsep.com/api/separation/create (deneme 1/4) | dosya=\"Fist Bump.mp3\" | sep_type=20, output_format=1, add_opt1=0"),
        ("✓", "Demucs4 HT: iş oluşturuldu (20261231231322-490c31c902-hfdtf…)"),
        ("…", "MVSep durumu: waiting (sırada, önde 1 iş)"),
        ("…", "MVSep durumu: processing"),
        ("✓", "Demucs4 HT tamamlandı."),
        ("✓", "Instrumental kaydedildi: Fist Bump - Instrumental.wav"),
        ("", "POST https://mvsep.com/api/separation/create (deneme 1/4) | dosya=\"demucs-vocals.wav\" | sep_type=138, output_format=1"),
        ("✓", "DeEffect: iş oluşturuldu (20261231231504-8f21aa77c1-deeffect…)"),
        ("…", "MVSep durumu: processing"),
        ("⚠", "Kirilgan.flac: DeEffect adımında durdu — kaldığı yerden sürdürülebilir."),
    ];

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "Stemline.App"))) return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    private static string[] CreateSampleSongs(string temp)
    {
        var names = new[] { "Fist Bump.mp3", "Gece Yolcusu.mp3", "Kirilgan.flac", "Yildiz Tozu.m4a" };
        var paths = names.Select(n => Path.Combine(temp, n)).ToArray();
        foreach (var path in paths) File.WriteAllBytes(path, [1, 2, 3, 4, 5, 6, 7, 8]);
        return paths;
    }

    private static void ApplyPreviewStates(MainViewModel vm, string outDir)
    {
        var s1 = vm.Songs[0];
        var s2 = vm.Songs[1];
        var s3 = vm.Songs[2];

        // 1. şarkı: Demucs tamam, DeEffect çalışıyor.
        s1.SetRunning();
        s1.ApplyProgress(new PipelineProgress(0, StageRunState.Done, "tamamlandı", 1, 1.0 / 3.0));
        s1.ApplyProgress(new PipelineProgress(1, StageRunState.Running, "MVSep'te işleniyor", 0.45, 1.45 / 3.0));

        // 2. şarkı: tamamlandı.
        s2.SetRunning();
        s2.ApplyProgress(new PipelineProgress(0, StageRunState.Done, "tamamlandı", 1, 1.0 / 3.0));
        s2.ApplyProgress(new PipelineProgress(1, StageRunState.Done, "tamamlandı", 1, 2.0 / 3.0));
        s2.SetDone(Path.Combine(outDir, "Gece Yolcusu - Vocal.wav"), Path.Combine(outDir, "Gece Yolcusu - Instrumental.wav"));

        // 3. şarkı: DeEffect adımında zaman aşımı hatası.
        s3.SetRunning();
        s3.ApplyProgress(new PipelineProgress(0, StageRunState.Done, "tamamlandı", 1, 1.0 / 3.0));
        s3.ApplyProgress(new PipelineProgress(1, StageRunState.Running, "MVSep'te işleniyor", 0.45, 1.45 / 3.0));
        s3.SetError(new PipelineStageException(
            "deeffect",
            "DeEffect",
            "DeEffect adımında durdu: Bağlantı zaman aşımına uğradı (20 sn). Sunucu: sg.mvsep.com. Bağlantıyı test edip başka bir sunucu seçin veya zaman aşımını artırın.",
            canResume: true), 1);

        vm.SelectedSong = s1;
        // Test doğrudan şarkı durumlarını değiştirdiği için özet metnini yenile.
        typeof(MainViewModel).GetMethod("NotifyQueueState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(vm, null);
        Dispatcher.UIThread.RunJobs();

        foreach (var (prefix, detail) in SampleLogs)
            vm.AppendLog(prefix.Length == 0 ? detail : $"{prefix} {detail}");
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void MainWindow_WithSecretKey_ShowsStatusAndLocksKeyField()
    {
        const string fakeSecret = "preview-env-secret-not-real";
        var repoRoot = FindRepoRoot();
        var artifacts = Path.Combine(repoRoot, "artifacts");
        Directory.CreateDirectory(artifacts);

        var temp = Path.Combine(Path.GetTempPath(), "mvsep-ui-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(temp, "cikti");
        Directory.CreateDirectory(outDir);

        try
        {
            var songs = CreateSampleSongs(temp);
            var store = new SettingsStore(Path.Combine(temp, "config"), useDpapi: false);
            store.Save(new AppSettings
            {
                ApiKey = "",
                ServerId = "global",
                TimeoutSeconds = 60,
                OutputFolder = outDir,
            });

            var api = new PreviewApi();
            var vm = new MainViewModel(store, api, new PipelineRunner(api, Path.Combine(temp, "work")),
                name => name == ApiKeyResolver.EnvironmentVariableName ? fakeSecret : null);
            var window = new MainWindow { DataContext = vm, Width = 1920, Height = 1080 };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.True(vm.IsApiKeyFromSecret);
            Assert.False(vm.CanEditApiKey);
            Assert.Equal("Key read from Secret", vm.SecretStatusText);
            Assert.Contains("MVSEP_API_KEY", vm.LogText);
            Assert.DoesNotContain(fakeSecret, vm.LogText);

            vm.AddFiles(songs);
            Dispatcher.UIThread.RunJobs();
            ApplyPreviewStates(vm, outDir);

            var secretChip = window.FindControl<Border>("SecretStatusChip");
            Assert.NotNull(secretChip);
            Assert.True(secretChip!.IsVisible);

            var             frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame!.Save(Path.Combine(artifacts, "ui-main.png"));

            // Hakkında penceresi marka banner'ını gösterir.
            vm.OpenAbout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.IsAboutOpen);
            Assert.Equal("About", vm.Loc.AboutButton);
            Assert.Contains("1.5.0", vm.Loc.AboutVersion);
            Assert.NotEmpty(vm.Loc.AboutBrandNote);
            frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame!.Save(Path.Combine(artifacts, "ui-about.png"));
            vm.CloseOverlay();
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.IsAboutOpen);

            // Ayarlar + bağlantı testi görünümü; Secret tanımlıyken alan kilitli olmalı.
            vm.OpenSettings();
            Dispatcher.UIThread.RunJobs();
            vm.TestConnectionsAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var keyBox = window.FindControl<TextBox>("ApiKeyBox");
            var secretLine = window.FindControl<Border>("SecretStatusLine");
            Assert.NotNull(keyBox);
            Assert.NotNull(secretLine);
            Assert.False(keyBox!.IsEnabled);
            Assert.True(secretLine!.IsVisible);
            Assert.Equal(ServerRegion.All.Count, vm.TestResults.Count);
            Assert.True(vm.TestResults[0].Reachable);
            Assert.False(vm.TestResults.First(r => r.Host == "sg.mvsep.com").Reachable);
            Assert.Equal(fakeSecret, api.LastUserKey);
            Assert.Contains("from Secret", vm.TestKeyStatus);
            Assert.DoesNotContain(fakeSecret, vm.LogText);
            Assert.DoesNotContain(fakeSecret, vm.TestKeyStatus);

            frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame!.Save(Path.Combine(artifacts, "ui-settings.png"));

            window.Close();
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }

    [AvaloniaFact]
    public void MainWindow_WithoutSecret_FallsBackToEditableKeyField()
    {
        const string storedKey = "preview-stored-key-not-real";
        var repoRoot = FindRepoRoot();
        var artifacts = Path.Combine(repoRoot, "artifacts");
        Directory.CreateDirectory(artifacts);

        var temp = Path.Combine(Path.GetTempPath(), "mvsep-ui-fallback-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(temp, "cikti");
        Directory.CreateDirectory(outDir);

        try
        {
            var store = new SettingsStore(Path.Combine(temp, "config"), useDpapi: false);
            store.Save(new AppSettings
            {
                ApiKey = storedKey,
                ServerId = "global",
                TimeoutSeconds = 60,
                OutputFolder = outDir,
            });

            var api = new PreviewApi();
            var vm = new MainViewModel(store, api, new PipelineRunner(api, Path.Combine(temp, "work")), _ => null);
            var window = new MainWindow { DataContext = vm, Width = 1920, Height = 1080 };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.False(vm.IsApiKeyFromSecret);
            Assert.True(vm.CanEditApiKey);

            var secretChip = window.FindControl<Border>("SecretStatusChip");
            Assert.NotNull(secretChip);
            Assert.False(secretChip!.IsVisible);

            vm.OpenSettings();
            Dispatcher.UIThread.RunJobs();
            vm.TestConnectionsAsync().GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();

            var keyBox = window.FindControl<TextBox>("ApiKeyBox");
            var secretLine = window.FindControl<Border>("SecretStatusLine");
            Assert.NotNull(keyBox);
            Assert.NotNull(secretLine);
            Assert.True(keyBox!.IsEnabled);
            Assert.False(secretLine!.IsVisible);
            Assert.Equal(storedKey, api.LastUserKey);
            Assert.DoesNotContain("from Secret", vm.TestKeyStatus);

            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame!.Save(Path.Combine(artifacts, "ui-settings-fallback.png"));

            window.Close();
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }
}
