using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Media;
using Avalonia.Threading;
using MVSepZinciri.Core;

namespace MVSepZinciri.App.ViewModels;

public enum InfoKind
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed class ServerTestRow
{
    private static readonly IBrush OkFg = new SolidColorBrush(Color.Parse("#7ee8c1"));
    private static readonly IBrush OkBg = new SolidColorBrush(Color.Parse("#173a33"));
    private static readonly IBrush FailFg = new SolidColorBrush(Color.Parse("#ff9eab"));
    private static readonly IBrush FailBg = new SolidColorBrush(Color.Parse("#3d1f2a"));

    public ServerTestRow(ConnectionTestResult result)
    {
        RegionName = result.Region.Name;
        Host = result.Region.Host;
        Reachable = result.Reachable;
        StatusText = result.Reachable ? "Erişilebilir" : "Erişilemiyor";
        LatencyText = result.Reachable ? result.LatencyText : "";
        DetailText = result.Reachable ? "" : result.Message;
        StatusForeground = result.Reachable ? OkFg : FailFg;
        StatusBackground = result.Reachable ? OkBg : FailBg;
        DotBrush = result.Reachable ? OkFg : FailFg;
    }

    public string RegionName { get; }
    public string Host { get; }
    public bool Reachable { get; }
    public string StatusText { get; }
    public string LatencyText { get; }
    public string DetailText { get; }
    public bool HasDetail => DetailText.Length > 0;
    public IBrush StatusForeground { get; }
    public IBrush StatusBackground { get; }
    public IBrush DotBrush { get; }
}

/// <summary>Ana pencerenin tüm durumu ve komutları.</summary>
public sealed class MainViewModel : ObservableObject
{
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#98a4c2"));
    private static readonly IBrush WarningTextBrush = new SolidColorBrush(Color.Parse("#ffc08f"));
    private static readonly IBrush SuccessTextBrush = new SolidColorBrush(Color.Parse("#7ee8c1"));

    private readonly SettingsStore _settingsStore;
    private readonly IMvsepApi _api;
    private readonly PipelineRunner _runner;
    private readonly StringBuilder _log = new();
    private readonly Func<string, string?> _readEnvironment;

    private AppSettings _settings = new();
    private ResolvedApiKey _apiKey = ResolvedApiKey.None;
    private ServerRegion _selectedServer;
    private SongItemViewModel? _selectedSong;
    private CancellationTokenSource? _runCts;
    private CancellationTokenSource? _testCts;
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
    private bool _isApiKeyRevealed;
    private string _draftApiKey = "";
    private ServerRegion? _draftServer;
    private decimal? _draftTimeout;
    private string _draftOutputFolder = "";
    private string _existingKeyHint = "";
    private string _settingsError = "";
    private string _pathDialogText = "";
    private string _pathDialogError = "";
    private bool _isTesting;
    private string _testKeyStatus = "";
    private bool _testKeyOk;

    public MainViewModel(SettingsStore settingsStore, IMvsepApi api, PipelineRunner runner, Func<string, string?>? readEnvironment = null)
    {
        _settingsStore = settingsStore;
        _api = api;
        _runner = runner;
        _readEnvironment = readEnvironment ?? Environment.GetEnvironmentVariable;
        _settings.Normalize();
        _selectedServer = Servers[0];

        SongNode = new PipelineNodeViewModel("Şarkı", "giriş", "giriş");
        DemucsNode = new PipelineNodeViewModel("Demucs4 HT", "ayır", "1. adım");
        DeEffectNode = new PipelineNodeViewModel("DeEffect", "efektleri sil", "2. adım");
        CleanNode = new PipelineNodeViewModel("Clean Vocals", "temizle", "3. adım");
        VocalNode = new PipelineNodeViewModel("Vocal", "WAV 16-bit", "çıktı");
        InstrumentalNode = new PipelineNodeViewModel("Instrumental", "WAV", "çıktı");
    }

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
    // Başlangıç ve sunucu / çıktı klasörü
    // ------------------------------------------------------------------

    public Task InitializeAsync()
    {
        if (_initialized) return Task.CompletedTask;
        _initialized = true;
        _loading = true;
        _settings = _settingsStore.Load(msg => AppendLog(msg));
        _selectedServer = Servers.First(s => s.Id == _settings.ServerId);
        ResolveApiKey();
        _loading = false;

        OnPropertyChanged(nameof(SelectedServer));
        OnPropertyChanged(nameof(OutputFolder));

        AppendLog("MVSep Zinciri hazır.");
        AppendLog($"Sunucu: {_selectedServer.Name} ({_selectedServer.Host}) · zaman aşımı: {_settings.TimeoutSeconds} sn");
        if (_apiKey.IsFromSecret)
            AppendLog("API anahtarı: Secret'tan okundu (MVSEP_API_KEY).");
        else
            AppendLog(_apiKey.HasKey ? "API anahtarı: ayarlar dosyasından okundu (gizli)." : "⚠ API anahtarı kayıtlı değil.");
        AppendLog($"Çıktı klasörü: {_settings.OutputFolder}");
        AppendLog("Zincir: Şarkı → Demucs4 HT → DeEffect → Clean Vocals → Vocal + Instrumental (WAV 16-bit)");

        if (!_apiKey.HasKey)
            ShowInfo("MVSep API anahtarı yok. 'Ayarlar' düğmesinden anahtarınızı girin veya MVSEP_API_KEY proje Secret'ını tanımlayın.", InfoKind.Warning);

        UpdatePipeline();
        NotifyQueueState();
        return Task.CompletedTask;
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
            AppendLog($"Sunucu seçildi: {value.Name} ({value.Host})");
        }
    }

    public string OutputFolder => _settings.OutputFolder;

    /// <summary>Anahtar MVSEP_API_KEY ortam değişkeninden (proje Secret'ından) mı okundu?</summary>
    public bool IsApiKeyFromSecret => _apiKey.IsFromSecret;

    /// <summary>Secret tanımlıyken API anahtarı alanı düzenlenemez.</summary>
    public bool CanEditApiKey => !_apiKey.IsFromSecret;

    public string SecretStatusText => "Anahtar Secret'tan okundu";

    public string ApiKeyWatermark => _apiKey.IsFromSecret
        ? "Anahtar Secret'tan okunuyor"
        : "Yeni API anahtarını buraya yapıştırın";

    private void ResolveApiKey()
    {
        _apiKey = ApiKeyResolver.Resolve(_settings, _readEnvironment);
        OnPropertyChanged(nameof(IsApiKeyFromSecret));
        OnPropertyChanged(nameof(CanEditApiKey));
        OnPropertyChanged(nameof(SecretStatusText));
        OnPropertyChanged(nameof(ApiKeyWatermark));
    }

    public void SetOutputFolder(string folder)
    {
        if (IsRunning)
        {
            AppendLog("⚠ İşlem sürerken çıktı klasörü değiştirilemez.");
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
            var msg = $"Çıktı klasörü kullanılamıyor: {ex.Message}";
            AppendLog("✗ " + msg);
            ShowInfo(msg, InfoKind.Error);
            return;
        }

        _settings.OutputFolder = full;
        SaveSettingsQuietly();
        OnPropertyChanged(nameof(OutputFolder));
        if (IsSettingsOpen) DraftOutputFolder = full;
        AppendLog($"Çıktı klasörü: {full}");
    }

    private void SaveSettingsQuietly()
    {
        try
        {
            _settingsStore.Save(_settings, msg => AppendLog(msg));
        }
        catch (Exception ex)
        {
            AppendLog($"⚠ Ayar değişikliği kaydedilemedi: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------
    // Şarkı listesi
    // ------------------------------------------------------------------

    public bool HasSongs => Songs.Count > 0;
    public bool HasNoSongs => Songs.Count == 0;
    public string SongCountText => $"{Songs.Count} şarkı";

    public string SummaryText
    {
        get
        {
            if (Songs.Count == 0) return "Liste boş";
            var done = Songs.Count(s => s.Status == SongRunState.Done);
            var running = Songs.Count(s => s.Status == SongRunState.Running);
            var error = Songs.Count(s => s.Status == SongRunState.Error);
            var cancelled = Songs.Count(s => s.Status == SongRunState.Cancelled);
            var waiting = Songs.Count(s => s.Status == SongRunState.Waiting);
            var parts = new List<string> { $"{done}/{Songs.Count} tamamlandı" };
            if (running > 0) parts.Add($"{running} çalışıyor");
            if (error > 0) parts.Add($"{error} hata");
            if (cancelled > 0) parts.Add($"{cancelled} iptal");
            if (waiting > 0 && (done + error + cancelled) > 0) parts.Add($"{waiting} bekliyor");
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
    public string CancelButtonText => IsCancelling ? "İptal ediliyor…" : "İptal et";

    public bool HasResumable => Songs.Any(s => s.Status is SongRunState.Error or SongRunState.Cancelled);
    public bool HasRunnable => Songs.Any(s => s.Status is SongRunState.Waiting or SongRunState.Error or SongRunState.Cancelled);
    public bool CanStart => !IsRunning && HasRunnable;

    public string PrimaryButtonText
    {
        get
        {
            if (!IsRunning && HasSongs && Songs.All(s => s.Status == SongRunState.Done))
                return "Tümü tamamlandı";
            return HasResumable ? "Kaldığın yerden devam et" : "Ayrımı başlat";
        }
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        if (IsRunning)
        {
            AppendLog("⚠ İşlem sürerken şarkı listesi değiştirilemez.");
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
                    AppendLog($"⚠ Dosya bulunamadı: {candidate}");
                    continue;
                }
                if (!Chain.IsSupportedAudio(full))
                {
                    AppendLog($"⚠ Desteklenmeyen dosya biçimi: {Path.GetFileName(full)}");
                    continue;
                }
                if (Songs.Any(s => string.Equals(s.InputPath, full, StringComparison.OrdinalIgnoreCase)))
                {
                    AppendLog($"• Zaten listede: {Path.GetFileName(full)}");
                    continue;
                }

                var note = _runner.DescribeSavedProgress(full);
                var song = new SongItemViewModel(full, note) { CanEdit = true };
                Songs.Add(song);
                lastAdded = song;
                AppendLog($"＋ Listeye eklendi: {song.FileName}" + (note != null ? " (kayıtlı ilerleme bulundu)" : ""));
            }
            catch (Exception ex) when (IsPathException(ex))
            {
                AppendLog($"⚠ Geçersiz dosya yolu: {candidate}");
            }
        }

        if (lastAdded != null) SelectedSong = lastAdded;
        NotifyCollectionChanged();
    }

    public void RemoveSong(SongItemViewModel song)
    {
        if (IsRunning)
        {
            AppendLog("⚠ İşlem sürerken şarkı listesi değiştirilemez.");
            return;
        }
        if (!Songs.Remove(song)) return;
        AppendLog($"－ Listeden çıkarıldı: {song.FileName}");
        if (ReferenceEquals(SelectedSong, song))
            SelectedSong = Songs.LastOrDefault();
        NotifyCollectionChanged();
    }

    public void ClearSongs()
    {
        if (IsRunning)
        {
            AppendLog("⚠ İşlem sürerken şarkı listesi temizlenemez.");
            return;
        }
        var count = Songs.Count;
        if (count == 0) return;
        Songs.Clear();
        SelectedSong = null;
        AppendLog($"Liste temizlendi ({count} şarkı). Ara çıktılar çalışma klasöründe korunur.");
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
        InfoKind.Success => new SolidColorBrush(Color.Parse("#17322f")),
        InfoKind.Warning => new SolidColorBrush(Color.Parse("#32281d")),
        InfoKind.Error => new SolidColorBrush(Color.Parse("#331c26")),
        _ => new SolidColorBrush(Color.Parse("#1b2940")),
    };
    public IBrush InfoBarBorder => _infoBarKind switch
    {
        InfoKind.Success => new SolidColorBrush(Color.Parse("#2c6a5e")),
        InfoKind.Warning => new SolidColorBrush(Color.Parse("#6a4a2a")),
        InfoKind.Error => new SolidColorBrush(Color.Parse("#703246")),
        _ => new SolidColorBrush(Color.Parse("#2f4770")),
    };
    public IBrush InfoBarForeground => _infoBarKind switch
    {
        InfoKind.Success => new SolidColorBrush(Color.Parse("#a6efdc")),
        InfoKind.Warning => new SolidColorBrush(Color.Parse("#ffd0a6")),
        InfoKind.Error => new SolidColorBrush(Color.Parse("#ffc2cd")),
        _ => new SolidColorBrush(Color.Parse("#cbd5ee")),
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

    public void NotifyLogCopied() => ShowInfo("Log panoya kopyalandı.", InfoKind.Info);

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

    public string ExistingKeyHint
    {
        get => _existingKeyHint;
        private set => SetProperty(ref _existingKeyHint, value);
    }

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
    public string TestButtonText => _isTesting ? "Test ediliyor…" : "Bağlantıyı test et";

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
        IsApiKeyRevealed = false;
        ExistingKeyHint = _apiKey.IsFromSecret
            ? "Alan düzenlenemez; anahtar MVSEP_API_KEY ortam değişkeninden (proje Secret'ı) okunuyor. Sunucu, zaman aşımı ve çıktı klasörünü değiştirebilirsiniz."
            : string.IsNullOrEmpty(_settings.ApiKey)
                ? "Henüz kayıtlı anahtar yok. MVSep hesabınızdaki API sayfasından anahtarınızı alabilirsiniz."
                : "Kayıtlı bir anahtar var. Değiştirmek için yeni anahtarı yazın; boş bırakırsanız mevcut anahtar korunur.";
        SettingsError = "";
        TestResults.Clear();
        TestKeyStatus = "";
        _testKeyOk = false;
        OnPropertyChanged(nameof(HasTestResults));
        IsPathOpen = false;
        IsSettingsOpen = true;
        IsOverlayOpen = true;
        if (runTest) _ = TestConnectionsAsync();
    }

    public void OpenPathDialog(string? prefill)
    {
        if (IsRunning)
        {
            AppendLog("⚠ İşlem sürerken şarkı eklenemez.");
            return;
        }
        PathDialogText = prefill ?? "";
        PathDialogError = "";
        IsSettingsOpen = false;
        IsPathOpen = true;
        IsOverlayOpen = true;
    }

    public void CloseOverlay()
    {
        _testCts?.Cancel();
        IsOverlayOpen = false;
        IsSettingsOpen = false;
        IsPathOpen = false;
        SettingsError = "";
        PathDialogError = "";
    }

    public bool SaveSettings()
    {
        if (IsRunning) return false;

        var timeout = DraftTimeout.HasValue ? (int)Math.Round(DraftTimeout.Value) : _settings.TimeoutSeconds;
        if (timeout < AppSettings.MinTimeoutSeconds || timeout > AppSettings.MaxTimeoutSeconds)
        {
            SettingsError = $"Zaman aşımı {AppSettings.MinTimeoutSeconds} ile {AppSettings.MaxTimeoutSeconds} saniye arasında olmalı.";
            return false;
        }

        // Secret tanımlıysa alan düzenlenemez ve anahtar ayarlar dosyasına yazılmaz; kayıtlı değer olduğu gibi korunur.
        var newKey = _settings.ApiKey;
        if (!_apiKey.IsFromSecret)
        {
            newKey = string.IsNullOrWhiteSpace(DraftApiKey) ? _settings.ApiKey : DraftApiKey.Trim();
            if (string.IsNullOrWhiteSpace(newKey))
            {
                SettingsError = "MVSep API anahtarı gerekli. Anahtarınızı girin veya MVSep API sayfasından yeni bir anahtar alın.";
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
            SettingsError = $"Çıktı klasörü kullanılamıyor: {ex.Message}";
            return false;
        }

        var server = DraftServer ?? _selectedServer;
        var updated = new AppSettings
        {
            ApiKey = newKey,
            ServerId = server.Id,
            TimeoutSeconds = timeout,
            OutputFolder = folder,
        };
        updated.Normalize();

        try
        {
            _settingsStore.Save(updated, msg => AppendLog(msg));
        }
        catch (Exception ex)
        {
            SettingsError = $"Ayarlar kaydedilemedi: {ex.Message}";
            return false;
        }

        var keyChanged = !_apiKey.IsFromSecret && updated.ApiKey != _settings.ApiKey;
        _settings = updated;
        var chosen = Servers.First(s => s.Id == updated.ServerId);
        if (_selectedServer.Id != chosen.Id)
        {
            _selectedServer = chosen;
            OnPropertyChanged(nameof(SelectedServer));
        }
        OnPropertyChanged(nameof(OutputFolder));
        var keyLog = _apiKey.IsFromSecret ? "Secret'tan okunuyor" : keyChanged ? "güncellendi" : "değişmedi";
        AppendLog($"✓ Ayarlar kaydedildi · sunucu: {chosen.Name} ({chosen.Host}) · zaman aşımı: {timeout} sn · API anahtarı: {keyLog}");
        CloseOverlay();
        ShowInfo("Ayarlar kaydedildi. Bağlantıyı test etmek için 'Bağlantıyı test et' düğmesini kullanabilirsiniz.", InfoKind.Success);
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
            PathDialogError = "En az bir dosya yolu yazın veya yapıştırın.";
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
            PathDialogError = "Geçerli bir ses dosyası bulunamadı. Yolu ve dosya biçimini kontrol edin.";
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

        AppendLog($"Bağlantı testi başlıyor: {string.Join(", ", ServerRegion.All.Select(r => r.Host))} | sunucu başına en fazla 8 sn");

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
            keyStatus = $"Seçili sunucu ({draftServer.Host}) erişilemediği için API anahtarı doğrulanamadı.";
        }
        else if (key.Length == 0)
        {
            keyStatus = "API anahtarı girilmedi; yalnızca sunucu erişimi test edildi.";
        }
        else
        {
            try
            {
                var user = await _api.GetUserAsync(draftServer, key, new ApiCallOptions(Math.Min(timeout, 20), 2), null, cts.Token);
                if (cts.IsCancellationRequested || !ReferenceEquals(_testCts, cts)) return;
                keyOk = true;
                var who = string.IsNullOrWhiteSpace(user.Name) ? "hesap doğrulandı" : user.Name;
                var credits = user.PremiumEnabled ? $" · {user.PremiumMinutes} kredi" : "";
                keyStatus = $"API anahtarı geçerli · {draftServer.ShortName} · {who}{credits}{(_apiKey.IsFromSecret ? " · Secret'tan" : "")}";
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
                    ? "API anahtarı geçersiz veya yetkisiz. Anahtarınızı kontrol edin."
                    : $"API anahtarı doğrulanamadı: {ex.UserMessage}";
            }
        }

        await RunOnUiAsync(() =>
        {
            if (!ReferenceEquals(_testCts, cts)) return;
            TestResults.Clear();
            foreach (var result in results) TestResults.Add(new ServerTestRow(result));
            _testKeyOk = keyOk;
            TestKeyStatus = keyStatus;
            OnPropertyChanged(nameof(HasTestResults));
            OnPropertyChanged(nameof(TestKeyBrush));
            IsTesting = false;

            foreach (var result in results)
                AppendLog((result.Reachable ? "✓" : "✗") + $" {result.Region.Name} ({result.Region.Host}): {(result.Reachable ? $"erişilebilir · {result.LatencyMs} ms" : result.Message)}");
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
            AppendLog("⚠ MVSep API anahtarı yok. Önce anahtarınızı girin.");
            ShowInfo("Ayrımı başlatmak için MVSep API anahtarı gerekli. 'Ayarlar' düğmesinden anahtarınızı ekleyin.", InfoKind.Warning);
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
            var msg = $"Çıktı klasörü oluşturulamadı: {ex.Message}";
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

        IsRunning = true;
        AppendLog("————————————————————————————————————————");
        AppendLog($"▶ Kuyruk başlatıldı · {queue.Count} şarkı işlenecek · sunucu: {snapshot.Server.Name} · zaman aşımı: {snapshot.TimeoutSeconds} sn");

        var cancelledByUser = false;
        var authFailed = false;

        try
        {
            foreach (var song in queue)
            {
                ct.ThrowIfCancellationRequested();

                song.SetRunning();
                SelectedSong = song;
                UpdatePipeline();
                NotifyQueueState();

                try
                {
                    var result = await _runner.RunAsync(
                        song.InputPath,
                        snapshot,
                        progress => Dispatcher.UIThread.Post(() =>
                        {
                            song.ApplyProgress(progress);
                            UpdatePipeline();
                        }),
                        line => Dispatcher.UIThread.Post(() => AppendLog(line)),
                        ct);

                    song.SetDone(result.VocalPath!, result.InstrumentalPath!);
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
                    if (ex.CanResume) AppendLog("   'Kaldığın yerden devam et' ile bu şarkıyı sürdürebilirsin.");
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
                    song.SetError(new PipelineStageException("", "Hazırlık", ex.UserMessage, false, ex), -1);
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
                    var message = $"Beklenmeyen hata: {ex.Message}";
                    song.SetError(new PipelineStageException("", "Beklenmeyen hata", message, false, ex), -1);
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
                AppendLog("■ Kuyruk durduruldu. Kalan şarkılar bekliyor.");
                ShowInfo("İşlem iptal edildi. Tamamlanan adımlar korundu; 'Kaldığın yerden devam et' ile sürdürebilirsin.", InfoKind.Warning);
            }
            else if (authFailed)
            {
                AppendLog("■ Kuyruk durduruldu: API anahtarı geçersiz.");
                ShowInfo("API anahtarı geçersiz veya yetkisiz. 'Ayarlar' düğmesinden anahtarınızı güncelleyip 'Kaldığın yerden devam et' ile tekrar deneyin.", InfoKind.Error);
            }
            else
            {
                var doneCount = Songs.Count(s => s.Status == SongRunState.Done);
                var errorCount = Songs.Count(s => s.Status == SongRunState.Error);
                if (errorCount == 0)
                {
                    AppendLog("✓ Kuyruk tamamlandı.");
                    ShowInfo($"Tüm şarkılar tamamlandı ({doneCount}). Çıktılar: {outputFolder}", InfoKind.Success);
                }
                else
                {
                    AppendLog($"■ Kuyruk tamamlandı: {doneCount} şarkı tamam, {errorCount} şarkıda hata var.");
                    ShowInfo($"{doneCount} şarkı tamamlandı, {errorCount} şarkıda hata var. Ayrıntılar listede ve Raw Log Çıktısı'nda.", InfoKind.Error);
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
        AppendLog("İptal isteniyor...");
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

        DemucsNode.State = StageNodeState(song, 0, "demucs");
        DeEffectNode.State = StageNodeState(song, 1, "deeffect");
        CleanNode.State = StageNodeState(song, 2, "clean");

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
                SongRunState.Error when song.ErrorStageId == "clean" => NodeState.Error,
                SongRunState.Running when song.StageStates[2] == StageRunState.Done => NodeState.Active,
                SongRunState.Running when song.StageStates[2] == StageRunState.Running && song.ProgressPercent >= 93 => NodeState.Active,
                _ => NodeState.Idle,
            };

            var first = song.StageStates[0];
            InstrumentalNode.State = first switch
            {
                StageRunState.Done => NodeState.Done,
                StageRunState.Running => NodeState.Active,
                StageRunState.Failed => NodeState.Error,
                _ => song.Status == SongRunState.Error && song.ErrorStageId == "demucs" ? NodeState.Error : NodeState.Idle,
            };
        }

        PipelineChanged?.Invoke();
    }

    private static NodeState StageNodeState(SongItemViewModel? song, int stageIndex, string stageId)
    {
        if (song == null) return NodeState.Idle;
        var state = song.StageStates[stageIndex];
        if (state == StageRunState.Done) return NodeState.Done;
        if (state == StageRunState.Running) return NodeState.Active;
        if (state == StageRunState.Failed) return NodeState.Error;
        if (song.Status == SongRunState.Error && song.ErrorStageId == stageId) return NodeState.Error;
        return NodeState.Idle;
    }

    private static int StageIndex(string? stageId)
    {
        if (string.IsNullOrEmpty(stageId)) return -1;
        for (var i = 0; i < Chain.Steps.Count; i++)
            if (Chain.Steps[i].Id == stageId) return i;
        return -1;
    }

    private static int FirstRunningStageIndex(SongItemViewModel song)
    {
        for (var i = 0; i < song.StageStates.Length; i++)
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
