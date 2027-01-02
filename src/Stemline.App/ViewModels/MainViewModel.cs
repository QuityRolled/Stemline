using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Media;
using Avalonia.Threading;
using Stemline.Core;

namespace Stemline.App.ViewModels;

public enum InfoKind
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed record LanguageOption(string Code, string Label);

public sealed class ServerTestRow
{
    private static readonly IBrush OkFg = new SolidColorBrush(Color.Parse("#8FEEC4"));
    private static readonly IBrush OkBg = new SolidColorBrush(Color.Parse("#173a33"));
    private static readonly IBrush FailFg = new SolidColorBrush(Color.Parse("#ff9aa2"));
    private static readonly IBrush FailBg = new SolidColorBrush(Color.Parse("#3d1f2a"));

    private readonly ConnectionTestResult _result;

    public ServerTestRow(ConnectionTestResult result)
    {
        _result = result;
        StatusForeground = result.Reachable ? OkFg : FailFg;
        StatusBackground = result.Reachable ? OkBg : FailBg;
        DotBrush = result.Reachable ? OkFg : FailFg;
    }

    public string RegionName => _result.Region.Name;
    public string Host => _result.Region.Host;
    public bool Reachable => _result.Reachable;
    public string StatusText => _result.Reachable ? L.T("TestReachable") : L.T("TestUnreachable");
    public string LatencyText => _result.Reachable ? _result.LatencyText : "";
    public string DetailText => _result.Reachable ? "" : _result.Message;
    public bool HasDetail => DetailText.Length > 0;
    public IBrush StatusForeground { get; }
    public IBrush StatusBackground { get; }
    public IBrush DotBrush { get; }
}

/// <summary>Ana pencerenin tüm durumu ve komutları.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#98a4c2"));
    private static readonly IBrush WarningTextBrush = new SolidColorBrush(Color.Parse("#ffdf9e"));
    private static readonly IBrush SuccessTextBrush = new SolidColorBrush(Color.Parse("#8FEEC4"));

    private readonly SettingsStore _settingsStore;
    private readonly PresetStore _presetStore;
    private readonly Func<CancellationToken, Task<CatalogResult>> _catalogLoader;
    private readonly IMvsepApi _api;
    private readonly PipelineRunner _runner;
    private readonly StringBuilder _log = new();
    private readonly Func<string, string?> _readEnvironment;

    private AppSettings _settings = new();
    private ResolvedApiKey _apiKey = ResolvedApiKey.None;
    private ServerRegion _selectedServer;
    private LanguageOption _selectedLanguage;
    private SongItemViewModel? _selectedSong;
    private CancellationTokenSource? _runCts;
    private CancellationTokenSource? _testCts;
    private readonly List<ConnectionTestResult> _lastResults = [];
    private bool _initialized;
    private bool _loading = true;
    private bool _isRunning;
    private bool _isCancelling;

    private string _logText = "";
    private string _infoBarText = "";
    private InfoKind _infoBarKind = InfoKind.Info;
    private bool _isOverlayOpen;
    private bool _isSettingsOpen;
    private bool _isPathOpen;
    private bool _isAboutOpen;
    private bool _isApiKeyRevealed;
    private string _draftApiKey = "";
    private ServerRegion? _draftServer;
    private decimal? _draftTimeout;
    private string _draftOutputFolder = "";
    private bool _draftCleanTemps;
    private string _settingsError = "";
    private string _pathDialogText = "";
    private string _pathDialogError = "";
    private bool _isTesting;
    private string _testKeyStatus = "";
    private bool _testKeyOk;

    public MainViewModel(
        SettingsStore settingsStore,
        IMvsepApi api,
        PipelineRunner runner,
        Func<string, string?>? readEnvironment = null,
        PresetStore? presetStore = null,
        Func<CancellationToken, Task<CatalogResult>>? catalogLoader = null,
        UpdateService? updater = null,
        Func<DateTimeOffset>? clock = null,
        Action<UpdateRestartRequest>? updateRestart = null)
    {
        _settingsStore = settingsStore;
        InitUpdates(updater, clock, updateRestart);
        _presetStore = presetStore ?? new PresetStore(settingsStore.DirectoryPath, "presets.json");
        _catalogLoader = catalogLoader ?? (ct => ModelCatalog.LoadAsync(null, null, ct));
        _api = api;
        _runner = runner;
        _readEnvironment = readEnvironment ?? Environment.GetEnvironmentVariable;
        InitializePresetState();
        _settings.Normalize();
        _selectedServer = Servers[0];
        _selectedLanguage = Languages[0];

        SongNode = new PipelineNodeViewModel(L.T("NodeSongTitle"), L.T("NodeSongSubtitle"), L.T("NodeSongBadge"));
        DemucsNode = new PipelineNodeViewModel("Demucs4 HT", L.T("NodeDemucsSubtitle"), L.T("NodeDemucsBadge"));
        DeEffectNode = new PipelineNodeViewModel("DeEffect", L.T("NodeDeEffectSubtitle"), L.T("NodeDeEffectBadge"));
        CleanNode = new PipelineNodeViewModel("Clean Vocals", L.T("NodeCleanSubtitle"), L.T("NodeCleanBadge"));
        VocalNode = new PipelineNodeViewModel("Vocal", L.T("NodeVocalSubtitle"), L.T("NodeOutputBadge"));
        InstrumentalNode = new PipelineNodeViewModel("Instrumental", L.T("NodeInstrumentalSubtitle"), L.T("NodeOutputBadge"));
    }

    public UiStrings Loc { get; } = new();

    public IReadOnlyList<LanguageOption> Languages { get; } =
    [
        new LanguageOption("en", "English"),
        new LanguageOption("tr", "Türkçe"),
    ];

    public ObservableCollection<SongItemViewModel> Songs { get; } = [];
    public ObservableCollection<ServerRegion> Servers { get; } = new(ServerRegion.All);
    public ObservableCollection<ServerTestRow> TestResults { get; } = [];

    public PipelineNodeViewModel SongNode { get; }
    public PipelineNodeViewModel DemucsNode { get; }
    public PipelineNodeViewModel DeEffectNode { get; }
    public PipelineNodeViewModel CleanNode { get; }
    public PipelineNodeViewModel VocalNode { get; }
    public PipelineNodeViewModel InstrumentalNode { get; }

    public event Action? PipelineChanged;
    public event Action? LogAppended;

    // ------------------------------------------------------------------
    // Dil
    // ------------------------------------------------------------------

    public LanguageOption SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value == null || _selectedLanguage.Code == value.Code) return;
            _selectedLanguage = value;
            OnPropertyChanged();
            ApplyLanguage(value.Code, persist: _initialized && !_loading);
        }
    }

    private void ApplyLanguage(string code, bool persist)
    {
        var language = L.FromCode(code);
        L.Language = language;
        var settingCode = language == AppLanguage.Turkish ? "tr" : "en";
        var changed = !string.Equals(_settings.Language, settingCode, StringComparison.Ordinal);
        _settings.Language = settingCode;

        Loc.Refresh();
        RefreshLocalizedState();

        if (persist && changed) SaveSettingsQuietly();
    }

    private void RefreshLocalizedState()
    {
        SongNode.SetTexts(L.T("NodeSongTitle"), L.T("NodeSongSubtitle"), L.T("NodeSongBadge"));
        DemucsNode.SetTexts("Demucs4 HT", L.T("NodeDemucsSubtitle"), L.T("NodeDemucsBadge"));
        DeEffectNode.SetTexts("DeEffect", L.T("NodeDeEffectSubtitle"), L.T("NodeDeEffectBadge"));
        CleanNode.SetTexts("Clean Vocals", L.T("NodeCleanSubtitle"), L.T("NodeCleanBadge"));
        VocalNode.SetTexts("Vocal", L.T("NodeVocalSubtitle"), L.T("NodeOutputBadge"));
        InstrumentalNode.SetTexts("Instrumental", L.T("NodeInstrumentalSubtitle"), L.T("NodeOutputBadge"));
        foreach (var node in new[] { SongNode, DemucsNode, DeEffectNode, CleanNode, VocalNode, InstrumentalNode })
            node.RefreshLocalization();

        foreach (var song in Songs) song.RefreshLocalization();

        var serverId = _selectedServer.Id;
        for (var i = 0; i < ServerRegion.All.Count && i < Servers.Count; i++) 
            Servers[i] = new ServerRegion(ServerRegion.All[i].Id, ServerRegion.All[i].BaseUrl, ServerRegion.All[i].Deprecated);
        _selectedServer = Servers.First(s => s.Id == serverId);
        if (_draftServer != null) _draftServer = Servers.First(s => s.Id == _draftServer.Id);
        OnPropertyChanged(nameof(SelectedServer));
        OnPropertyChanged(nameof(DraftServer));

        if (_lastResults.Count > 0)
        {
            TestResults.Clear();
            foreach (var result in _lastResults) TestResults.Add(new ServerTestRow(result));
            OnPropertyChanged(nameof(HasTestResults));
        }

        OnPropertyChanged(nameof(SecretStatusText));
        OnPropertyChanged(nameof(ApiKeyWatermark));
        OnPropertyChanged(nameof(ExistingKeyHint));
        OnPropertyChanged(nameof(TestButtonText));
        OnPropertyChanged(nameof(CancelButtonText));
        OnPropertyChanged(nameof(PrimaryButtonText));
        OnPropertyChanged(nameof(SongCountText));
        OnPropertyChanged(nameof(SummaryText));
        RefreshPresetLocalization();
        RefreshUpdateLocalization();
        UpdatePipeline();
    }

    // ------------------------------------------------------------------
    // Başlangıç ve sunucu / çıktı klasörü
    // ------------------------------------------------------------------

    public Task InitializeAsync()
    {
        if (_initialized) return Task.CompletedTask;
        _initialized = true;
        _loading = true;
        _settings = _settingsStore.Load(msg => AppendLog(msg));
        L.Language = L.FromCode(_settings.Language);
        _selectedLanguage = Languages.First(l => l.Code == L.Code);
        _selectedServer = Servers.First(s => s.Id == _settings.ServerId);
        ResolveApiKey();
        _loading = false;

        OnPropertyChanged(nameof(SelectedLanguage));
        OnPropertyChanged(nameof(SelectedServer));
        OnPropertyChanged(nameof(OutputFolder));
        Loc.Refresh();
        RefreshLocalizedState();

        AppendLog(L.T("AppReady"));
        AppendLog(L.F("LogServer", _selectedServer.Name, _selectedServer.Host, _settings.TimeoutSeconds));
        if (_apiKey.IsFromSecret)
            AppendLog(L.T("LogKeySecret"));
        else
            AppendLog(_apiKey.HasKey ? L.T("LogKeySettings") : L.T("LogKeyMissing"));
        AppendLog(L.F("LogOutputFolder", _settings.OutputFolder));
        AppendLog(L.T("LogOutputFolderLayout"));
        AppendLog(L.T("LogChain"));
        LoadPresetLibraryOnStartup();

        if (!_apiKey.HasKey)
            ShowInfo(L.T("InfoNoKey"), InfoKind.Warning);

        UpdatePipeline();
        NotifyQueueState();
        StartAutoUpdateCheck();
        return Task.CompletedTask;
    }

    /// <summary>ItemsSource yüklendikten sonra Seçili Sunucu listesini yeniden bağlar.</summary>
    public void RefreshBindingHints()
    {
        OnPropertyChanged(nameof(SelectedServer));
        OnPropertyChanged(nameof(DraftServer));
        OnPropertyChanged(nameof(SelectedLanguage));
    }

    public ServerRegion SelectedServer
    {
        get => _selectedServer;
        set
        {
            if (value == null || _selectedServer.Id == value.Id) return;
            _selectedServer = value;
            OnPropertyChanged();
            if (_loading || !_initialized) return;
            _settings.ServerId = value.Id;
            SaveSettingsQuietly();
            AppendLog(L.F("LogServerSelected", value.Name, value.Host));
        }
    }

    public string OutputFolder => _settings.OutputFolder;

    /// <summary>Anahtar MVSEP_API_KEY ortam değişkeninden (proje Secret'ından) mı okundu?</summary>
    public bool IsApiKeyFromSecret => _apiKey.IsFromSecret;

    /// <summary>Secret tanımlıyken API anahtarı alanı düzenlenemez.</summary>
    public bool CanEditApiKey => !_apiKey.IsFromSecret;

    public string SecretStatusText => L.T("SecretStatus");

    public string ApiKeyWatermark => _apiKey.IsFromSecret
        ? L.T("ApiKeyWatermarkSecret")
        : L.T("ApiKeyWatermark");

    private void ResolveApiKey()
    {
        _apiKey = ApiKeyResolver.Resolve(_settings, _readEnvironment);
        OnPropertyChanged(nameof(IsApiKeyFromSecret));
        OnPropertyChanged(nameof(CanEditApiKey));
        OnPropertyChanged(nameof(SecretStatusText));
        OnPropertyChanged(nameof(ApiKeyWatermark));
        OnPropertyChanged(nameof(ExistingKeyHint));
    }

    public void SetOutputFolder(string folder)
    {
        if (IsRunning)
        {
            AppendLog(L.T("LogOutputLocked"));
            return;
        }

        string full;
        try
        {
            full = Path.GetFullPath(Environment.ExpandEnvironmentVariables((folder ?? "").Trim().Trim('"')));
            Directory.CreateDirectory(full);
        }
        catch (Exception ex) when (IsPathException(ex))
        {
            var msg = L.F("ErrOutputUnusable", ex.Message);
            AppendLog("✗ " + msg);
            ShowInfo(msg, InfoKind.Error);
            return;
        }

        _settings.OutputFolder = full;
        SaveSettingsQuietly();
        OnPropertyChanged(nameof(OutputFolder));
        if (IsSettingsOpen) DraftOutputFolder = full;
        AppendLog(L.F("LogOutputFolder", full));
    }

    private void SaveSettingsQuietly()
    {
        try
        {
            _settingsStore.Save(_settings, msg => AppendLog(msg));
        }
        catch (Exception ex)
        {
            AppendLog(L.F("LogSettingsSaveFailed", ex.Message));
        }
    }

    // ------------------------------------------------------------------
    // Şarkı listesi
    // ------------------------------------------------------------------

    public bool HasSongs => Songs.Count > 0;
    public bool HasNoSongs => Songs.Count == 0;
    public string SongCountText => L.F("SongCount", Songs.Count);

    public string SummaryText
    {
        get
        {
            if (Songs.Count == 0) return L.T("SummaryEmpty");
            var done = Songs.Count(s => s.Status == SongRunState.Done);
            var running = Songs.Count(s => s.Status == SongRunState.Running);
            var error = Songs.Count(s => s.Status == SongRunState.Error);
            var cancelled = Songs.Count(s => s.Status == SongRunState.Cancelled);
            var waiting = Songs.Count(s => s.Status == SongRunState.Waiting);
            var parts = new List<string> { L.F("SummaryDone", done, Songs.Count) };
            if (running > 0) parts.Add(L.F("SummaryRunning", running));
            if (error > 0) parts.Add(L.F("SummaryError", error));
            if (cancelled > 0) parts.Add(L.F("SummaryCancelled", cancelled));
            if (waiting > 0 && (done + error + cancelled) > 0) parts.Add(L.F("SummaryWaiting", waiting));
            return string.Join(" · ", parts);
        }
    }

    public SongItemViewModel? SelectedSong
    {
        get => _selectedSong;
        set
        {
            if (ReferenceEquals(_selectedSong, value)) return;
            if (_selectedSong != null) _selectedSong.IsSelected = false;
            _selectedSong = value;
            if (_selectedSong != null) _selectedSong.IsSelected = true;
            OnPropertyChanged();
            UpdatePipeline();
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            if (!value) IsCancelling = false;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsNotRunning));
            OnPropertyChanged(nameof(CanManageSongs));
            OnPropertyChanged(nameof(CanEditSettings));
            OnPropertyChanged(nameof(CanEditPresets));
            foreach (var song in Songs) song.CanEdit = !value;
            NotifyQueueState();
        }
    }

    public bool IsNotRunning => !_isRunning;
    public bool CanManageSongs => !_isRunning;
    public bool CanEditSettings => !_isRunning;

    public bool IsCancelling
    {
        get => _isCancelling;
        private set
        {
            if (_isCancelling == value) return;
            _isCancelling = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanCancel));
            OnPropertyChanged(nameof(CancelButtonText));
        }
    }

    public bool CanCancel => IsRunning && !IsCancelling;
    public string CancelButtonText => IsCancelling ? L.T("CancellingButton") : L.T("CancelButton");

    public bool HasResumable => Songs.Any(s => s.Status is SongRunState.Error or SongRunState.Cancelled);
    public bool HasRunnable => Songs.Any(s => s.Status is SongRunState.Waiting or SongRunState.Error or SongRunState.Cancelled);
    public bool CanStart => !IsRunning && HasRunnable;

    public string PrimaryButtonText
    {
        get
        {
            if (!IsRunning && HasSongs && Songs.All(s => s.Status == SongRunState.Done))
                return L.T("PrimaryAllDone");
            return HasResumable ? L.T("PrimaryResume") : L.T("PrimaryStart");
        }
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        if (IsRunning)
        {
            AppendLog(L.T("LogListLocked"));
            return;
        }

        SongItemViewModel? lastAdded = null;
        foreach (var raw in paths)
        {
            var candidate = (raw ?? "").Trim().Trim('"').Trim();
            if (candidate.Length == 0) continue;
            try
            {
                candidate = Environment.ExpandEnvironmentVariables(candidate);
                var full = Path.GetFullPath(candidate);
                if (!File.Exists(full))
                {
                    AppendLog(L.F("LogFileMissing", candidate));
                    continue;
                }
                if (!Chain.IsSupportedAudio(full))
                {
                    AppendLog(L.F("LogUnsupportedFormat", Path.GetFileName(full)));
                    continue;
                }
                if (Songs.Any(s => string.Equals(s.InputPath, full, StringComparison.OrdinalIgnoreCase)))
                {
                    AppendLog(L.F("LogAlreadyListed", Path.GetFileName(full)));
                    continue;
                }

                var note = _runner.DescribeSavedProgress(full);
                var song = new SongItemViewModel(full, note) { CanEdit = true };
                Songs.Add(song);
                lastAdded = song;
                AppendLog(L.F("LogAdded", song.FileName) + (note != null ? L.T("LogSavedProgressFound") : ""));
            }
            catch (Exception ex) when (IsPathException(ex))
            {
                AppendLog(L.F("LogInvalidPath", candidate));
            }
        }

        if (lastAdded != null) SelectedSong = lastAdded;
        NotifyCollectionChanged();
    }

    public void RemoveSong(SongItemViewModel song)
    {
        if (IsRunning)
        {
            AppendLog(L.T("LogListLocked"));
            return;
        }
        if (!Songs.Remove(song)) return;
        AppendLog(L.F("LogRemoved", song.FileName));
        if (ReferenceEquals(SelectedSong, song))
            SelectedSong = Songs.LastOrDefault();
        NotifyCollectionChanged();
    }

    public void ClearSongs()
    {
        if (IsRunning)
        {
            AppendLog(L.T("LogClearLocked"));
            return;
        }
        var count = Songs.Count;
        if (count == 0) return;
        Songs.Clear();
        SelectedSong = null;
        AppendLog(L.F("LogListCleared", count));
        NotifyCollectionChanged();
    }

    private void NotifyCollectionChanged()
    {
        OnPropertyChanged(nameof(HasSongs));
        OnPropertyChanged(nameof(HasNoSongs));
        NotifyQueueState();
        UpdatePipeline();
    }

    private void NotifyQueueState()
    {
        OnPropertyChanged(nameof(SongCountText));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(HasResumable));
        OnPropertyChanged(nameof(HasRunnable));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(PrimaryButtonText));
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(CancelButtonText));
    }

    // ------------------------------------------------------------------
    // Bilgi çubuğu ve log
    // ------------------------------------------------------------------

    public string InfoBarText
    {
        get => _infoBarText;
        private set
        {
            if (_infoBarText == value) return;
            _infoBarText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInfoBar));
        }
    }

    public bool HasInfoBar => !string.IsNullOrEmpty(_infoBarText);
    public InfoKind InfoBarKind => _infoBarKind;
    public IBrush InfoBarBackground => _infoBarKind switch
    {
        InfoKind.Success => new SolidColorBrush(Color.Parse("#102a26")),
        InfoKind.Warning => new SolidColorBrush(Color.Parse("#2f2a1c")),
        InfoKind.Error => new SolidColorBrush(Color.Parse("#331c22")),
        _ => new SolidColorBrush(Color.Parse("#152a42")),
    };
    public IBrush InfoBarBorder => _infoBarKind switch
    {
        InfoKind.Success => new SolidColorBrush(Color.Parse("#2b6659")),
        InfoKind.Warning => new SolidColorBrush(Color.Parse("#665527")),
        InfoKind.Error => new SolidColorBrush(Color.Parse("#70323d")),
        _ => new SolidColorBrush(Color.Parse("#2f5a86")),
    };
    public IBrush InfoBarForeground => _infoBarKind switch
    {
        InfoKind.Success => new SolidColorBrush(Color.Parse("#b9f6e0")),
        InfoKind.Warning => new SolidColorBrush(Color.Parse("#ffe6a8")),
        InfoKind.Error => new SolidColorBrush(Color.Parse("#ffb4ba")),
        _ => new SolidColorBrush(Color.Parse("#cfe6ff")),
    };

    public void ShowInfo(string text, InfoKind kind)
    {
        _infoBarKind = kind;
        InfoBarText = text;
        OnPropertyChanged(nameof(InfoBarKind));
        OnPropertyChanged(nameof(InfoBarBackground));
        OnPropertyChanged(nameof(InfoBarBorder));
        OnPropertyChanged(nameof(InfoBarForeground));
    }

    public void ClearInfoBar()
    {
        InfoBarText = "";
    }

    public void DismissInfoBar() => InfoBarText = "";

    public string LogText
    {
        get => _logText;
        private set
        {
            if (_logText == value) return;
            _logText = value;
            OnPropertyChanged();
        }
    }

    public void AppendLog(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        foreach (var raw in message.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.TrimEnd().Length == 0) continue;
            _log.Append('[').Append(DateTime.Now.ToString("HH:mm:ss")).Append("] ").AppendLine(raw.TrimEnd());
        }

        if (_log.Length > 400_000)
        {
            var text = _log.ToString();
            var keep = 250_000;
            var cut = text.LastIndexOf('\n', Math.Min(text.Length - 1, text.Length - keep));
            _log.Clear();
            _log.Append(cut >= 0 ? text[(cut + 1)..] : text[^keep..]);
        }

        LogText = _log.ToString();
        LogAppended?.Invoke();
    }

    public void ClearLog()
    {
        _log.Clear();
        LogText = "";
    }

    public void NotifyLogCopied() => ShowInfo(L.T("LogCopied"), InfoKind.Info);

    // ------------------------------------------------------------------
    // Ayarlar ve bağlantı testi
    // ------------------------------------------------------------------

    public bool IsOverlayOpen
    {
        get => _isOverlayOpen;
        private set => SetProperty(ref _isOverlayOpen, value);
    }

    public bool IsSettingsOpen
    {
        get => _isSettingsOpen;
        private set => SetProperty(ref _isSettingsOpen, value);
    }

    public bool IsPathOpen
    {
        get => _isPathOpen;
        private set => SetProperty(ref _isPathOpen, value);
    }

    public bool IsAboutOpen
    {
        get => _isAboutOpen;
        private set => SetProperty(ref _isAboutOpen, value);
    }

    public bool IsApiKeyRevealed
    {
        get => _isApiKeyRevealed;
        set => SetProperty(ref _isApiKeyRevealed, value);
    }

    public string DraftApiKey
    {
        get => _draftApiKey;
        set => SetProperty(ref _draftApiKey, value ?? "");
    }

    public ServerRegion? DraftServer
    {
        get => _draftServer;
        set => SetProperty(ref _draftServer, value);
    }

    public decimal? DraftTimeout
    {
        get => _draftTimeout;
        set => SetProperty(ref _draftTimeout, value);
    }

    public string DraftOutputFolder
    {
        get => _draftOutputFolder;
        set => SetProperty(ref _draftOutputFolder, value ?? "");
    }

    /// <summary>Ayarlar ekranındaki çıktı klasörünü varsayılan yola (Music\Stemline) döndürür.</summary>
    public void ResetDraftOutputFolder()
    {
        DraftOutputFolder = AppPaths.GetDefaultOutputFolder();
    }

    public bool DraftCleanTemps
    {
        get => _draftCleanTemps;
        set => SetProperty(ref _draftCleanTemps, value);
    }

    public string ExistingKeyHint => L.T(_apiKey.IsFromSecret
        ? "HintKeySecret"
        : string.IsNullOrEmpty(_settings.ApiKey) ? "HintNoKey" : "HintHasKey");

    public string SettingsError
    {
        get => _settingsError;
        private set
        {
            if (!SetProperty(ref _settingsError, value)) return;
            OnPropertyChanged(nameof(HasSettingsError));
        }
    }
    public bool HasSettingsError => !string.IsNullOrEmpty(_settingsError);

    public string PathDialogText
    {
        get => _pathDialogText;
        set => SetProperty(ref _pathDialogText, value ?? "");
    }

    public string PathDialogError
    {
        get => _pathDialogError;
        private set
        {
            if (!SetProperty(ref _pathDialogError, value)) return;
            OnPropertyChanged(nameof(HasPathDialogError));
        }
    }
    public bool HasPathDialogError => !string.IsNullOrEmpty(_pathDialogError);

    public bool IsTesting
    {
        get => _isTesting;
        private set
        {
            if (!SetProperty(ref _isTesting, value)) return;
            OnPropertyChanged(nameof(TestButtonText));
            OnPropertyChanged(nameof(CanTest));
        }
    }
    public bool CanTest => !_isTesting;
    public string TestButtonText => _isTesting ? L.T("TestingButton") : L.T("TestButton");

    public string TestKeyStatus
    {
        get => _testKeyStatus;
        private set
        {
            if (!SetProperty(ref _testKeyStatus, value)) return;
            OnPropertyChanged(nameof(HasTestKeyStatus));
            OnPropertyChanged(nameof(TestKeyBrush));
        }
    }
    public bool HasTestKeyStatus => !string.IsNullOrEmpty(_testKeyStatus);
    public IBrush TestKeyBrush => _testKeyOk ? SuccessTextBrush : WarningTextBrush;

    public bool HasTestResults => TestResults.Count > 0;

    public void OpenSettings(bool runTest = false)
    {
        if (IsRunning) return;
        _testCts?.Cancel();
        ResolveApiKey();
        DraftApiKey = "";
        DraftServer = _selectedServer;
        DraftTimeout = _settings.TimeoutSeconds;
        DraftOutputFolder = _settings.OutputFolder;
        DraftCleanTemps = _settings.CleanTempsAfterRun;
        DraftAutoUpdateCheck = _settings.AutoUpdateCheck;
        SettingsUpdateStatus = "";
        _settingsUpdateIsError = false;
        IsApiKeyRevealed = false;
        OnPropertyChanged(nameof(ExistingKeyHint));
        SettingsError = "";
        TestResults.Clear();
        _lastResults.Clear();
        TestKeyStatus = "";
        _testKeyOk = false;
        OnPropertyChanged(nameof(HasTestResults));
        IsPathOpen = false;
        IsPresetsOpen = false;
        IsGraphEditorOpen = false;
        IsAboutOpen = false;
        IsSettingsOpen = true;
        IsOverlayOpen = true;
        if (runTest) _ = TestConnectionsAsync();
    }

    public void OpenAbout()
    {
        if (IsRunning) return;
        _testCts?.Cancel();
        IsSettingsOpen = false;
        IsPathOpen = false;
        IsPresetsOpen = false;
        IsGraphEditorOpen = false;
        IsAboutOpen = true;
        IsOverlayOpen = true;
    }

    public void OpenPathDialog(string? prefill)
    {
        if (IsRunning)
        {
            AppendLog(L.T("LogPathLocked"));
            return;
        }
        PathDialogText = prefill ?? "";
        PathDialogError = "";
        IsSettingsOpen = false;
        IsPresetsOpen = false;
        IsAboutOpen = false;
        IsPathOpen = true;
        IsOverlayOpen = true;
    }

    public void CloseOverlay()
    {
        if (IsGraphEditorOpen)
        {
            EditorRequestClose();
            return;
        }
        _testCts?.Cancel();
        IsOverlayOpen = false;
        IsSettingsOpen = false;
        IsPathOpen = false;
        IsPresetsOpen = false;
        IsAboutOpen = false;
        SettingsError = "";
        PathDialogError = "";
        MaybeShowPendingUpdatePrompt();
    }

    public bool SaveSettings()
    {
        if (IsRunning) return false;

        var timeout = DraftTimeout.HasValue ? (int)Math.Round(DraftTimeout.Value) : _settings.TimeoutSeconds;
        if (timeout < AppSettings.MinTimeoutSeconds || timeout > AppSettings.MaxTimeoutSeconds)
        {
            SettingsError = L.F("ErrTimeoutRange", AppSettings.MinTimeoutSeconds, AppSettings.MaxTimeoutSeconds);
            return false;
        }

        // Secret tanımlıysa alan düzenlenemez ve anahtar ayarlar dosyasına yazılmaz; kayıtlı değer olduğu gibi korunur.
        var newKey = _settings.ApiKey;
        if (!_apiKey.IsFromSecret)
        {
            newKey = string.IsNullOrWhiteSpace(DraftApiKey) ? _settings.ApiKey : DraftApiKey.Trim();
            if (string.IsNullOrWhiteSpace(newKey))
            {
                SettingsError = L.T("ErrKeyRequired");
                return false;
            }
        }

        string folder;
        try
        {
            folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables((DraftOutputFolder ?? "").Trim().Trim('"')));
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (IsPathException(ex))
        {
            SettingsError = L.F("ErrOutputUnusable", ex.Message);
            return false;
        }

        var server = DraftServer ?? _selectedServer;
        var updated = new AppSettings
        {
            ApiKey = newKey,
            ServerId = server.Id,
            TimeoutSeconds = timeout,
            OutputFolder = folder,
            Language = _selectedLanguage.Code,
            CleanTempsAfterRun = DraftCleanTemps,
            AutoUpdateCheck = DraftAutoUpdateCheck,
            LastUpdateCheckUtc = _settings.LastUpdateCheckUtc,
        };
        updated.Normalize();

        try
        {
            _settingsStore.Save(updated, msg => AppendLog(msg));
        }
        catch (Exception ex)
        {
            SettingsError = L.F("ErrSettingsSave", ex.Message);
            return false;
        }

        var keyChanged = !_apiKey.IsFromSecret && updated.ApiKey != _settings.ApiKey;
        _settings = updated;
        L.Language = L.FromCode(updated.Language);
        var chosen = Servers.First(s => s.Id == updated.ServerId);
        if (_selectedServer.Id != chosen.Id)
        {
            _selectedServer = chosen;
            OnPropertyChanged(nameof(SelectedServer));
        }
        OnPropertyChanged(nameof(OutputFolder));
        var keyLog = _apiKey.IsFromSecret ? L.T("KeyLogSecret") : keyChanged ? L.T("KeyLogUpdated") : L.T("KeyLogUnchanged");
        AppendLog(L.F("LogSettingsSaved", chosen.Name, chosen.Host, timeout, keyLog));
        CloseOverlay();
        ShowInfo(L.T("InfoSettingsSaved"), InfoKind.Success);
        return true;
    }

    public void AddFromPathDialog()
    {
        var lines = (PathDialogText ?? "")
            .Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Trim().Trim('"').Trim())
            .Where(l => l.Length > 0)
            .ToList();

        if (lines.Count == 0)
        {
            PathDialogError = L.T("ErrPathEmpty");
            return;
        }

        var before = Songs.Count;
        AddFiles(lines);
        if (Songs.Count > before)
        {
            IsOverlayOpen = false;
            IsPathOpen = false;
            PathDialogError = "";
        }
        else
        {
            PathDialogError = L.T("ErrPathNoValidFile");
        }
    }

    public async Task TestConnectionsAsync()
    {
        _testCts?.Cancel();
        _testCts?.Dispose();
        var cts = new CancellationTokenSource();
        _testCts = cts;

        IsTesting = true;
        TestResults.Clear();
        _lastResults.Clear();
        TestKeyStatus = "";
        _testKeyOk = false;
        OnPropertyChanged(nameof(HasTestResults));

        var timeout = DraftTimeout.HasValue ? (int)Math.Round(DraftTimeout.Value) : _settings.TimeoutSeconds;
        timeout = Math.Clamp(timeout, AppSettings.MinTimeoutSeconds, AppSettings.MaxTimeoutSeconds);
        var draftServer = DraftServer ?? _selectedServer;
        // Secret tanımlıysa bağlantı testi anahtarı ortam değişkeninden alır; alan değeri kullanılmaz.
        var key = _apiKey.IsFromSecret
            ? _apiKey.Value
            : string.IsNullOrWhiteSpace(DraftApiKey) ? _settings.ApiKey : DraftApiKey.Trim();

        AppendLog(L.F("TestStarting", string.Join(", ", ServerRegion.All.Select(r => r.Host))));

        List<ConnectionTestResult> results;
        try
        {
            // TestServerAsync kendi içinde zaman aşımını 8 sn ile sınırlar; tüm sunucular paralel denenir.
            var tasks = ServerRegion.All.Select(r => _api.TestServerAsync(r, new ApiCallOptions(timeout, 1), cts.Token)).ToList();
            results = (await Task.WhenAll(tasks)).ToList();
        }
        catch (OperationCanceledException)
        {
            await RunOnUiAsync(() =>
            {
                if (ReferenceEquals(_testCts, cts)) IsTesting = false;
            });
            return;
        }

        if (cts.IsCancellationRequested || !ReferenceEquals(_testCts, cts)) return;

        var keyStatus = "";
        var keyOk = false;
        var selectedResult = results.FirstOrDefault(r => r.Region.Id == draftServer.Id);

        if (selectedResult == null || !selectedResult.Reachable)
        {
            keyStatus = L.F("TestSelectedUnreachable", draftServer.Host);
        }
        else if (key.Length == 0)
        {
            keyStatus = L.T("TestNoKey");
        }
        else
        {
            try
            {
                var user = await _api.GetUserAsync(draftServer, key, new ApiCallOptions(Math.Min(timeout, 20), 2), null, cts.Token);
                if (cts.IsCancellationRequested || !ReferenceEquals(_testCts, cts)) return;
                keyOk = true;
                var who = string.IsNullOrWhiteSpace(user.Name) ? L.T("TestAccountVerified") : user.Name;
                var credits = user.PremiumEnabled ? L.F("TestCredits", user.PremiumMinutes) : "";
                keyStatus = L.F("TestKeyValid", draftServer.ShortName, who, credits, _apiKey.IsFromSecret ? L.T("TestFromSecret") : "");
            }
            catch (OperationCanceledException)
            {
                await RunOnUiAsync(() =>
                {
                    if (ReferenceEquals(_testCts, cts)) IsTesting = false;
                });
                return;
            }
            catch (MvsepApiException ex)
            {
                keyStatus = ex.Kind == ApiErrorKind.Unauthorized
                    ? L.T("TestKeyInvalid")
                    : L.F("TestKeyFailed", ex.UserMessage);
            }
        }

        await RunOnUiAsync(() =>
        {
            if (!ReferenceEquals(_testCts, cts)) return;
            _lastResults.Clear();
            _lastResults.AddRange(results);
            TestResults.Clear();
            foreach (var result in results) TestResults.Add(new ServerTestRow(result));
            _testKeyOk = keyOk;
            TestKeyStatus = keyStatus;
            OnPropertyChanged(nameof(HasTestResults));
            OnPropertyChanged(nameof(TestKeyBrush));
            IsTesting = false;

            foreach (var result in results)
                AppendLog(result.Reachable
                    ? L.F("TestRowOk", result.Region.Name, result.Region.Host, result.LatencyMs)
                    : L.F("TestRowFail", result.Region.Name, result.Region.Host, result.Message));
            AppendLog((keyOk ? "✓ " : "⚠ ") + keyStatus);
        });
    }

    // ------------------------------------------------------------------
    // Kuyruk yürütme
    // ------------------------------------------------------------------

    public async Task RunQueueAsync()
    {
        if (IsRunning || !CanStart) return;

        if (!_apiKey.HasKey)
        {
            AppendLog(L.T("LogQueueNoKey"));
            ShowInfo(L.T("InfoQueueNoKey"), InfoKind.Warning);
            OpenSettings();
            return;
        }

        string outputFolder;
        try
        {
            outputFolder = Path.GetFullPath(_settings.OutputFolder);
            Directory.CreateDirectory(outputFolder);
        }
        catch (Exception ex) when (IsPathException(ex))
        {
            var msg = L.F("ErrOutputCreate", ex.Message);
            AppendLog("✗ " + msg);
            ShowInfo(msg, InfoKind.Error);
            return;
        }

        ClearInfoBar();
        var snapshot = _settings.Clone();
        snapshot.ApiKey = _apiKey.Value; // Secret ise yalnızca bellekteki iş kopyasına konur; ayarlar dosyasına yazılmaz.
        snapshot.Normalize();

        _runCts?.Dispose();
        _runCts = new CancellationTokenSource();
        var ct = _runCts.Token;
        var queue = Songs.Where(s => s.Status != SongRunState.Done).ToList();

        var activePreset = SelectedPreset?.Preset ?? Preset.Default;
        snapshot.CleanTempsAfterRun = _settings.CleanTempsAfterRun;
        IsRunning = true;
        AppendLog("————————————————————————————————————————");
        AppendLog(L.F("LogQueueStarted", queue.Count, snapshot.Server.Name, snapshot.TimeoutSeconds));
        AppendLog(L.F("RunnerPresetActive", activePreset.Name));

        var cancelledByUser = false;
        var authFailed = false;

        try
        {
            foreach (var song in queue)
            {
                ct.ThrowIfCancellationRequested();

                song.ConfigureSteps(StageTitlesFor(activePreset));
                song.SetRunning();
                SelectedSong = song;
                UpdatePipeline();
                NotifyQueueState();

                try
                {
                    var result = await _runner.RunAsync(
                        song.InputPath,
                        snapshot,
                        activePreset,
                        progress => Dispatcher.UIThread.Post(() =>
                        {
                            song.ApplyProgress(progress);
                            UpdatePipeline();
                        }),
                        line => Dispatcher.UIThread.Post(() => AppendLog(line)),
                        ct);

                    song.MarkAllStagesDone();
                    song.SetDone(result.VocalPath!, result.InstrumentalPath);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    song.SetCancelled(FirstRunningStageIndex(song));
                    cancelledByUser = true;
                    UpdatePipeline();
                    NotifyQueueState();
                    break;
                }
                catch (PipelineStageException ex)
                {
                    song.SetError(ex, StageIndex(ex.StageId));
                    AppendLog($"✗ {song.FileName}: {ex.Message}");
                    if (ex.CanResume) AppendLog(L.T("LogResumeHint"));
                    ShowInfo($"{song.FileName}: {ex.Message}", InfoKind.Error);

                    if (ex.InnerException is MvsepApiException { Kind: ApiErrorKind.Unauthorized })
                    {
                        authFailed = true;
                        UpdatePipeline();
                        NotifyQueueState();
                        break;
                    }
                }
                catch (MvsepApiException ex)
                {
                    song.SetError(new PipelineStageException("", L.T("StagePrepTitle"), ex.UserMessage, false, ex), -1);
                    AppendLog($"✗ {song.FileName}: {ex.UserMessage}");
                    ShowInfo($"{song.FileName}: {ex.UserMessage}", InfoKind.Error);
                    if (ex.Kind == ApiErrorKind.Unauthorized)
                    {
                        authFailed = true;
                        UpdatePipeline();
                        NotifyQueueState();
                        break;
                    }
                }
                catch (Exception ex)
                {
                    var message = L.F("ErrUnexpected", ex.Message);
                    song.SetError(new PipelineStageException("", L.T("StageUnexpectedTitle"), message, false, ex), -1);
                    AppendLog($"✗ {song.FileName}: {message}");
                    ShowInfo($"{song.FileName}: {message}", InfoKind.Error);
                }

                UpdatePipeline();
                NotifyQueueState();
            }
        }
        catch (OperationCanceledException)
        {
            cancelledByUser = true;
        }
        finally
        {
            if (cancelledByUser)
            {
                AppendLog(L.T("LogQueueStopped"));
                ShowInfo(L.T("InfoCancelled"), InfoKind.Warning);
            }
            else if (authFailed)
            {
                AppendLog(L.T("LogQueueStoppedAuth"));
                ShowInfo(L.T("InfoAuthFailed"), InfoKind.Error);
            }
            else
            {
                var doneCount = Songs.Count(s => s.Status == SongRunState.Done);
                var errorCount = Songs.Count(s => s.Status == SongRunState.Error);
                if (errorCount == 0)
                {
                    AppendLog(L.T("LogQueueDone"));
                    ShowInfo(L.F("InfoAllDone", doneCount, outputFolder), InfoKind.Success);
                }
                else
                {
                    AppendLog(L.F("LogQueueDoneErrors", doneCount, errorCount));
                    ShowInfo(L.F("InfoQueueDoneErrors", doneCount, errorCount), InfoKind.Error);
                }
            }

            IsRunning = false;
            _runCts?.Dispose();
            _runCts = null;
            UpdatePipeline();
            NotifyQueueState();
        }
    }

    public void CancelRun()
    {
        if (_runCts == null || _runCts.IsCancellationRequested) return;
        IsCancelling = true;
        AppendLog(L.T("LogCancelRequested"));
        _runCts.Cancel();
    }

    // ------------------------------------------------------------------
    // Zincir görselleştirmesi
    // ------------------------------------------------------------------

    public void UpdatePipeline()
    {
        var song = SelectedSong;

        SongNode.State = song == null
            ? NodeState.Idle
            : song.Status switch
            {
                SongRunState.Running => NodeState.Active,
                SongRunState.Done => NodeState.Done,
                SongRunState.Error => NodeState.Error,
                SongRunState.Cancelled => NodeState.Cancelled,
                _ => NodeState.Idle,
            };

        var lastIndex = Math.Max(0, _activeStageIds.Count - 1);
        var lastId = _activeStageIds.Count > 0 ? _activeStageIds[lastIndex] : "clean";
        DemucsNode.State = StageNodeState(song, 0, _activeStageIds.Count > 0 ? _activeStageIds[0] : "demucs");
        DeEffectNode.State = StageNodeState(song, 1, _activeStageIds.Count > 1 ? _activeStageIds[1] : "deeffect");
        CleanNode.State = StageNodeState(song, lastIndex, lastId);

        if (song == null)
        {
            VocalNode.State = NodeState.Idle;
            InstrumentalNode.State = NodeState.Idle;
        }
        else
        {
            VocalNode.State = song.Status switch
            {
                SongRunState.Done => NodeState.Done,
                SongRunState.Error when song.ErrorStageId == lastId => NodeState.Error,
                SongRunState.Running when song.StageStates[lastIndex] == StageRunState.Done => NodeState.Active,
                SongRunState.Running when song.StageStates[lastIndex] == StageRunState.Running && song.ProgressPercent >= 93 => NodeState.Active,
                _ => NodeState.Idle,
            };

            var first = song.StageStates[0];
            var firstId = _activeStageIds.Count > 0 ? _activeStageIds[0] : "demucs";
            InstrumentalNode.State = first switch
            {
                StageRunState.Done => NodeState.Done,
                StageRunState.Running => NodeState.Active,
                StageRunState.Failed => NodeState.Error,
                _ => song.Status == SongRunState.Error && song.ErrorStageId == firstId ? NodeState.Error : NodeState.Idle,
            };
        }

        PipelineChanged?.Invoke();
    }

    private static NodeState StageNodeState(SongItemViewModel? song, int stageIndex, string stageId)
    {
        if (song == null) return NodeState.Idle;
        var state = song.StageStates[Math.Clamp(stageIndex, 0, song.StageStates.Length - 1)];
        if (state == StageRunState.Done) return NodeState.Done;
        if (state == StageRunState.Running) return NodeState.Active;
        if (state == StageRunState.Failed) return NodeState.Error;
        if (song.Status == SongRunState.Error && song.ErrorStageId == stageId) return NodeState.Error;
        return NodeState.Idle;
    }

    private int StageIndex(string? stageId)
    {
        if (string.IsNullOrEmpty(stageId)) return -1;
        return _activeStageIds.IndexOf(stageId);
    }

    private static int FirstRunningStageIndex(SongItemViewModel song)
    {
        for (var i = 0; i < song.StageCount; i++)
            if (song.StageStates[i] == StageRunState.Running) return i;
        return -1;
    }

    private static bool IsPathException(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException;

    private static async Task RunOnUiAsync(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }
        await Dispatcher.UIThread.InvokeAsync(action);
    }
}
