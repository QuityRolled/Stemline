using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Stemline.App.ViewModels;
using Stemline.App.Views;
using Stemline.Core;
using Xunit;

namespace Stemline.UiSmokeTests;

/// <summary>Testlerde ağa çıkmayan, indirmeyi taklit eden güncelleme servisi.</summary>
public sealed class FakeUpdateService : UpdateService
{
    public UpdateCheckResult Result { get; set; } = new() { CurrentVersion = "1.5.0", LatestVersion = "1.5.0" };
    public int CheckCalls { get; private set; }
    public int DownloadCalls { get; private set; }
    public byte[]? ArchiveBytes { get; set; }
    public Exception? DownloadError { get; set; }

    public FakeUpdateService() : base(http: null, currentVersion: "1.5.0") { }

    public override Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        CheckCalls++;
        return Task.FromResult(Result);
    }

    public override Task<string> DownloadAsync(UpdateInfo info, string destinationPath, IProgress<UpdateDownloadProgress>? progress = null, CancellationToken ct = default)
    {
        DownloadCalls++;
        if (DownloadError != null) return Task.FromException<string>(DownloadError);
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(destinationPath, ArchiveBytes ?? []);
        progress?.Report(new UpdateDownloadProgress(1, 2));
        progress?.Report(new UpdateDownloadProgress(2, 2));
        return Task.FromResult(destinationPath);
    }

    public static FakeUpdateService WithUpdate(string version = "1.6.0", string notes = "Brand new update notes.\n- Faster separation") 
    {
        var bytes = BuildZip(("Stemline.exe", "new exe"), ("README.md", "docs"));
        return new FakeUpdateService
        {
            ArchiveBytes = bytes,
            Result = new UpdateCheckResult
            {
                IsAvailable = true,
                CurrentVersion = "1.5.0",
                LatestVersion = version,
                Update = new UpdateInfo(version, notes, "Stemline-win-x64.zip", "https://example.invalid/Stemline-win-x64.zip", bytes.Length, null,
                    "https://github.com/QuityRolled/Stemline/releases/tag/v" + version),
            },
        };
    }

    public static byte[] BuildZip(params (string Name, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = zip.CreateEntry(name).Open();
                using var writer = new StreamWriter(stream);
                writer.Write(content);
            }
        }
        return ms.ToArray();
    }
}

public sealed class UpdateUiTests
{
    public UpdateUiTests() => L.Language = AppLanguage.English;

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "stemline-update-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private sealed class Harness : IDisposable
    {
        public string Root { get; } = TempDir();
        public SettingsStore Store { get; }
        public FakeUpdateService Updater { get; }
        public MainViewModel Vm { get; }
        public List<UpdateRestartRequest> Restarts { get; } = [];

        public Harness(FakeUpdateService updater, bool autoUpdate = true, string lastCheck = "", DateTimeOffset? now = null, bool saveSettings = true)
        {
            Store = new SettingsStore(Path.Combine(Root, "config"), useDpapi: false);
            Updater = updater;
            var outDir = Path.Combine(Root, "out");
            if (saveSettings)
            {
                Store.Save(new AppSettings
                {
                    ApiKey = "test-key",
                    OutputFolder = outDir,
                    AutoUpdateCheck = autoUpdate,
                    LastUpdateCheckUtc = lastCheck,
                });
            }
            var api = new PreviewApi();
            Vm = new MainViewModel(
                Store,
                api,
                new PipelineRunner(api, Path.Combine(Root, "work")),
                updater: Updater,
                clock: () => now ?? new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero),
                updateRestart: Restarts.Add);
        }

        public MainViewModel Initialized()
        {
            Vm.InitializeAsync().GetAwaiter().GetResult();
            return Vm;
        }

        public void Dispose()
        {
            try { Directory.Delete(Root, true); } catch { }
        }
    }

    private static void WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition()) return;
            Thread.Sleep(10);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(condition(), "Condition was not met in time.");
    }

    [AvaloniaFact]
    public void AutoCheckDue_IsOncePerDay_AndRespectsSetting()
    {
        var now = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
        Assert.True(MainViewModel.IsAutoCheckDue(now, ""));
        Assert.True(MainViewModel.IsAutoCheckDue(now, "not-a-date"));
        Assert.True(MainViewModel.IsAutoCheckDue(now, now.AddHours(-25).ToString("O")));
        Assert.False(MainViewModel.IsAutoCheckDue(now, now.AddHours(-1).ToString("O")));
        Assert.True(MainViewModel.IsAutoCheckDue(now, now.AddHours(-24).ToString("O")));

        // Otomatik kontrol kapalıysa sessiz kontrol yapılmaz.
        using var off = new Harness(FakeUpdateService.WithUpdate(), autoUpdate: false);
        off.Initialized();
        WaitUntil(() => !off.Vm.IsCheckingUpdates);
        Assert.Equal(0, off.Updater.CheckCalls);
        Assert.False(off.Vm.IsUpdatePromptOpen);

        // Son kontrol 1 saat önceyse tekrar kontrol edilmez.
        using var recent = new Harness(FakeUpdateService.WithUpdate(), lastCheck: now.AddHours(-1).ToString("O"), now: now);
        recent.Initialized();
        WaitUntil(() => !recent.Vm.IsCheckingUpdates);
        Assert.Equal(0, recent.Updater.CheckCalls);
    }

    [AvaloniaFact]
    public void SilentAutoCheck_ShowsPromptWithoutDownloading_AndLaterOrXCloses()
    {
        using var h = new Harness(FakeUpdateService.WithUpdate("1.6.0", "Release notes line"));
        var vm = h.Initialized();
        WaitUntil(() => vm.IsUpdatePromptOpen);

        Assert.Equal(1, h.Updater.CheckCalls);
        Assert.Equal(0, h.Updater.DownloadCalls); // indirme otomatik başlamaz
        Assert.True(vm.IsUpdateAvailableView);
        Assert.False(vm.IsUpdateDownloadingView);
        Assert.Contains("1.6.0", vm.UpdateVersionLine);
        Assert.Contains("1.5.0", vm.UpdateVersionLine);
        Assert.Contains("Release notes line", vm.UpdateNotesText);
        Assert.Equal("Update now", vm.Loc.UpdateNow);
        Assert.Equal("Later", vm.Loc.UpdateLater);

        vm.CloseUpdatePrompt();
        Assert.False(vm.IsUpdatePromptOpen);
        Assert.Equal(0, h.Updater.DownloadCalls);

        // Sonraki açılışta günlük kontrol tekrar yapılmaz (son kontrol kaydedildi).
        var saved = h.Store.Load();
        Assert.False(string.IsNullOrWhiteSpace(saved.LastUpdateCheckUtc));
        using var h2 = new Harness(FakeUpdateService.WithUpdate(), lastCheck: saved.LastUpdateCheckUtc, now: new DateTimeOffset(2027, 1, 2, 13, 0, 0, TimeSpan.Zero));
        h2.Initialized();
        WaitUntil(() => !h2.Vm.IsCheckingUpdates);
        Assert.Equal(0, h2.Updater.CheckCalls);
    }

    [AvaloniaFact]
    public void SilentAutoCheck_DefersWhileSettingsOpen_ThenShowsPromptAfterClose()
    {
        using var h = new Harness(FakeUpdateService.WithUpdate());
        // Initialize çağırmadan önce ayarları açık tut.
        h.Vm.OpenSettings();
        h.Vm.InitializeAsync().GetAwaiter().GetResult();
        WaitUntil(() => h.Updater.CheckCalls == 1 && !h.Vm.IsCheckingUpdates);
        Assert.False(h.Vm.IsUpdatePromptOpen); // açık diyalog varken gösterilmez
        Assert.True(h.Vm.IsSettingsOpen);
        h.Vm.CloseOverlay();
        Assert.True(h.Vm.IsUpdatePromptOpen);
    }

    [AvaloniaFact]
    public async Task Download_StartsOnlyOnConsent_ThenReadyAndRestartInvokesUpdater()
    {
        using var h = new Harness(FakeUpdateService.WithUpdate());
        var vm = h.Initialized();
        WaitUntil(() => vm.IsUpdatePromptOpen);
        Assert.Equal(0, h.Updater.DownloadCalls);

        Assert.True(await vm.BeginUpdateDownloadAsync());
        Assert.Equal(1, h.Updater.DownloadCalls);
        Assert.True(vm.IsUpdateReadyView);
        Assert.False(vm.IsUpdateAvailableView);
        Assert.Equal(100, vm.UpdateProgress);

        Assert.True(vm.RestartToApplyUpdate());
        var request = Assert.Single(h.Restarts);
        Assert.Contains("staging", request.StagingDir, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(request.TargetDir));
    }

    [AvaloniaFact]
    public async Task OpenJob_WarnsAndBlocksDownloadAndRestart()
    {
        using var h = new Harness(FakeUpdateService.WithUpdate());
        var vm = h.Initialized();
        WaitUntil(() => vm.IsUpdatePromptOpen);
        SetIsRunning(vm, true);

        vm.ShowUpdatePrompt();
        Assert.True(vm.HasUpdateWarning);
        Assert.Equal("A job is running. Finish or cancel it before updating.", vm.UpdateWarningText);
        Assert.False(await vm.BeginUpdateDownloadAsync());
        Assert.Equal(0, h.Updater.DownloadCalls);

        SetIsRunning(vm, false);
        Assert.True(await vm.BeginUpdateDownloadAsync());
        Assert.True(vm.IsUpdateReadyView);
        SetIsRunning(vm, true);
        Assert.False(vm.RestartToApplyUpdate());
        Assert.Empty(h.Restarts);
        Assert.True(vm.HasUpdateWarning);

        SetIsRunning(vm, false);
        Assert.True(vm.RestartToApplyUpdate());
        Assert.Single(h.Restarts);
    }

    [AvaloniaFact]
    public async Task DownloadFailure_ShowsErrorAndCanRetry()
    {
        var updater = FakeUpdateService.WithUpdate();
        updater.DownloadError = new IOException("network dropped");
        using var h = new Harness(updater);
        var vm = h.Initialized();
        WaitUntil(() => vm.IsUpdatePromptOpen);

        Assert.False(await vm.BeginUpdateDownloadAsync());
        Assert.True(vm.IsUpdateErrorView);
        Assert.Contains("network dropped", vm.UpdateErrorText);

        updater.DownloadError = null;
        Assert.True(await vm.BeginUpdateDownloadAsync());
        Assert.True(vm.IsUpdateReadyView);
    }

    [AvaloniaFact]
    public async Task Settings_ShowsCurrentVersion_AutoTogglePersists_AndCheckNowReportsStatusOrOpensPrompt()
    {
        // Güncel sürüm: durum Ayarlar'da kalır.
        using var upToDate = new Harness(new FakeUpdateService());
        var vm = upToDate.Initialized();
        WaitUntil(() => !vm.IsCheckingUpdates && upToDate.Updater.CheckCalls == 1);
        vm.OpenSettings();
        Assert.Contains("1.5.0", vm.CurrentVersionText);
        Assert.Equal("Updates", vm.Loc.UpdateSectionTitle);
        Assert.Equal("Check now", vm.CheckNowButtonText);
        Assert.True(vm.DraftAutoUpdateCheck);

        Assert.False(await vm.CheckForUpdatesAsync(manual: true));
        Assert.True(vm.IsSettingsOpen);
        Assert.True(vm.HasSettingsUpdateStatus);
        Assert.False(vm.SettingsUpdateIsError);
        Assert.Contains("up to date", vm.SettingsUpdateStatus);
        Assert.Contains("1.5.0", vm.SettingsUpdateStatus);

        vm.DraftAutoUpdateCheck = false;
        Assert.True(vm.SaveSettings());
        var saved = upToDate.Store.Load();
        Assert.False(saved.AutoUpdateCheck);
        Assert.False(string.IsNullOrWhiteSpace(saved.LastUpdateCheckUtc));

        // Türkçe metinler.
        L.Language = AppLanguage.Turkish;
        vm.Loc.Refresh();
        Assert.Equal("Güncellemeler", vm.Loc.UpdateSectionTitle);
        Assert.Equal("Şimdi kontrol et", vm.CheckNowButtonText);
        Assert.Equal("Mevcut sürüm: v1.5.0", vm.CurrentVersionText);
        Assert.Equal("Şimdi güncelle", vm.Loc.UpdateNow);
        Assert.Equal("Sonra", vm.Loc.UpdateLater);
        Assert.Equal("Yeniden başlat", vm.Loc.UpdateRestart);
        L.Language = AppLanguage.English;
        vm.Loc.Refresh();

        // Güncelleme var: manuel kontrol güncelleme penceresini açar.
        using var available = new Harness(FakeUpdateService.WithUpdate("1.8.0"));
        var vm2 = available.Initialized();
        WaitUntil(() => vm2.IsUpdatePromptOpen);
        vm2.CloseUpdatePrompt();
        vm2.OpenSettings();
        Assert.True(await vm2.CheckForUpdatesAsync(manual: true));
        Assert.False(vm2.IsSettingsOpen);
        Assert.True(vm2.IsUpdatePromptOpen);
        Assert.Contains("1.8.0", vm2.UpdateVersionLine);
    }

    [AvaloniaFact]
    public void UpdatePromptWindow_ShowsBrand_ClosesWithXAndEscape_AndSettingsShowsUpdateCard()
    {
        var repoRoot = FindRepoRoot();
        var artifacts = Path.Combine(repoRoot, "artifacts");
        Directory.CreateDirectory(artifacts);

        using var h = new Harness(FakeUpdateService.WithUpdate("1.6.0", "### English\n- Faster pipeline\n- Better graph editor\n\n### Türkçe\n- Daha hızlı işlem hattı\n- Daha iyi grafik editörü"));
        var vm = h.Initialized();
        WaitUntil(() => vm.IsUpdatePromptOpen);

        var window = new MainWindow { DataContext = vm, Width = 1920, Height = 1080 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var panel = window.FindControl<Grid>("UpdatePromptPanel");
        Assert.NotNull(panel);
        Assert.True(panel!.IsVisible);

        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(artifacts, "ui-update.png"));

        // X ile kapanır.
        var close = window.FindControl<Button>("UpdateCloseButton");
        Assert.NotNull(close);
        close!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.IsUpdatePromptOpen);
        Assert.False(panel.IsVisible);

        // Esc ile kapanır.
        vm.ShowUpdatePrompt();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsUpdatePromptOpen);
        var esc = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
        window.RaiseEvent(esc);
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.IsUpdatePromptOpen);

        // Ayarlar güncelleme kartı görünür ve "Şimdi kontrol et" düğmesi vardır.
        vm.OpenSettings();
        Dispatcher.UIThread.RunJobs();
        var check = window.FindControl<Button>("CheckUpdatesButton");
        Assert.NotNull(check);
        Assert.True(check!.IsVisible);
        Assert.Contains("Check now", check.Content?.ToString() ?? "");
        frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(artifacts, "ui-settings-update.png"));

        window.Close();
    }

    private static void SetIsRunning(MainViewModel vm, bool value)
    {
        var prop = typeof(MainViewModel).GetProperty(nameof(MainViewModel.IsRunning))!;
        prop.SetValue(vm, value);
        var notify = typeof(MainViewModel).GetMethod("NotifyQueueState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        notify.Invoke(vm, null);
    }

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
}
