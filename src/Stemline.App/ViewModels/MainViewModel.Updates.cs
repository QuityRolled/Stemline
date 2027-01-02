using System.Globalization;
using Avalonia.Media;
using Stemline.Core;

namespace Stemline.App.ViewModels;

public enum UpdatePromptPhase
{
    None,
    Available,
    Downloading,
    Ready,
    Error,
}

/// <summary>Uygulama içi güncelleme akışı: günlük sessiz kontrol, onaylı indirme, yeniden başlatma.</summary>
public sealed partial class MainViewModel
{
    private static readonly IBrush UpdateErrorBrush = new SolidColorBrush(Color.Parse("#ffb4ba"));
    private static readonly IBrush UpdateSuccessBrush = new SolidColorBrush(Color.Parse("#8FEEC4"));

    private UpdateService? _updater;
    private Func<DateTimeOffset> _clock = () => DateTimeOffset.UtcNow;
    private Action<UpdateRestartRequest>? _updateRestartAction;
    private CancellationTokenSource? _updateCts;
    private UpdateInfo? _updateInfo;
    private string? _downloadedStagingDir;
    private string? _downloadedVersion;
    private bool _isUpdatePromptOpen;
    private bool _isCheckingUpdates;
    private UpdatePromptPhase _updatePhase = UpdatePromptPhase.None;
    private int _updateProgress;
    private string _updateProgressText = "";
    private string _updateErrorText = "";
    private string _updateWarningText = "";
    private string _settingsUpdateStatus = "";
    private bool _settingsUpdateIsError;
    private bool _draftAutoUpdateCheck = true;
    private bool _pendingUpdatePrompt;

    private void InitUpdates(UpdateService? updater, Func<DateTimeOffset>? clock, Action<UpdateRestartRequest>? restart)
    {
        _updater = updater;
        if (clock != null) _clock = clock;
        _updateRestartAction = restart;
    }

    public string CurrentVersion => _updater?.CurrentVersion ?? AppVersion.Current;
    public string CurrentVersionText => L.F("UpdateCurrentVersion", CurrentVersion);
    public bool IsUpdatePromptOpen => _isUpdatePromptOpen;
    public bool IsUpdateAvailableView => _isUpdatePromptOpen && _updatePhase == UpdatePromptPhase.Available;
    public bool IsUpdateDownloadingView => _isUpdatePromptOpen && _updatePhase == UpdatePromptPhase.Downloading;
    public bool IsUpdateReadyView => _isUpdatePromptOpen && _updatePhase == UpdatePromptPhase.Ready;
    public bool IsUpdateErrorView => _isUpdatePromptOpen && _updatePhase == UpdatePromptPhase.Error;
    public int UpdateProgress => _updateProgress;
    public string UpdateProgressText => _updateProgressText;
    public string UpdateErrorText => _updateErrorText;
    public string UpdateWarningText => _updateWarningText;
    public bool HasUpdateWarning => !string.IsNullOrWhiteSpace(_updateWarningText);

    public string UpdateVersionLine => _updateInfo == null
        ? ""
        : L.F("UpdateVersionLine", "v" + _updateInfo.Version, "v" + CurrentVersion);

    public string UpdateNotesText => string.IsNullOrWhiteSpace(_updateInfo?.Notes)
        ? L.T("UpdateNoNotes")
        : _updateInfo!.Notes.Trim();

    public string SettingsUpdateStatus
    {
        get => _settingsUpdateStatus;
        private set
        {
            if (!SetProperty(ref _settingsUpdateStatus, value ?? "")) return;
            OnPropertyChanged(nameof(HasSettingsUpdateStatus));
        }
    }

    public bool HasSettingsUpdateStatus => !string.IsNullOrWhiteSpace(_settingsUpdateStatus);
    public bool SettingsUpdateIsError => _settingsUpdateIsError;
    public IBrush SettingsUpdateBrush => _settingsUpdateIsError ? UpdateErrorBrush : UpdateSuccessBrush;

    public bool DraftAutoUpdateCheck
    {
        get => _draftAutoUpdateCheck;
        set => SetProperty(ref _draftAutoUpdateCheck, value);
    }

    public bool IsCheckingUpdates => _isCheckingUpdates;
    public bool CanCheckUpdates => !_isCheckingUpdates;
    public string CheckNowButtonText => _isCheckingUpdates ? L.T("UpdateChecking") : L.T("UpdateCheckNow");

    private void SetSettingsUpdateStatus(string text, bool isError)
    {
        _settingsUpdateIsError = isError;
        SettingsUpdateStatus = text;
        OnPropertyChanged(nameof(SettingsUpdateIsError));
        OnPropertyChanged(nameof(SettingsUpdateBrush));
    }

    private void NotifyCheckState()
    {
        OnPropertyChanged(nameof(IsCheckingUpdates));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(CheckNowButtonText));
    }

    private void NotifyUpdateState()
    {
        OnPropertyChanged(nameof(IsUpdatePromptOpen));
        OnPropertyChanged(nameof(IsUpdateAvailableView));
        OnPropertyChanged(nameof(IsUpdateDownloadingView));
        OnPropertyChanged(nameof(IsUpdateReadyView));
        OnPropertyChanged(nameof(IsUpdateErrorView));
        OnPropertyChanged(nameof(UpdateVersionLine));
        OnPropertyChanged(nameof(UpdateNotesText));
        OnPropertyChanged(nameof(UpdateWarningText));
        OnPropertyChanged(nameof(HasUpdateWarning));
        OnPropertyChanged(nameof(UpdateErrorText));
    }

    private void NotifyUpdateProgress()
    {
        OnPropertyChanged(nameof(UpdateProgress));
        OnPropertyChanged(nameof(UpdateProgressText));
    }

    private void RefreshUpdateLocalization()
    {
        OnPropertyChanged(nameof(CurrentVersionText));
        OnPropertyChanged(nameof(UpdateVersionLine));
        OnPropertyChanged(nameof(UpdateNotesText));
        OnPropertyChanged(nameof(UpdateWarningText));
        OnPropertyChanged(nameof(CheckNowButtonText));
        NotifyCheckState();
    }

    /// <summary>Günde bir kez sessiz kontrol: sadece AutoUpdateCheck açıksa ve son kontrolden 24 saat geçtiyse.</summary>
    public static bool IsAutoCheckDue(DateTimeOffset now, string? lastCheckUtc)
    {
        if (string.IsNullOrWhiteSpace(lastCheckUtc)) return true;
        if (!DateTimeOffset.TryParse(lastCheckUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var last)) return true;
        return now.ToUniversalTime() - last.ToUniversalTime() >= TimeSpan.FromHours(24);
    }

    private void StartAutoUpdateCheck()
    {
        if (_updater == null || !_settings.AutoUpdateCheck) return;
        if (!IsAutoCheckDue(_clock(), _settings.LastUpdateCheckUtc)) return;
        _ = CheckForUpdatesAsync(manual: false);
    }

    public bool CanShowUpdatePrompt() =>
        !IsOverlayOpen && !IsGraphEditorOpen && !_isUpdatePromptOpen;

    /// <summary>
    /// GitHub Releases kontrolü. manual=true (Ayarlar → Şimdi kontrol et) sonucu Ayarlar'da gösterir,
    /// güncelleme varsa güncelleme penceresini açar. İndirme bu adımda başlamaz.
    /// </summary>
    public async Task<bool> CheckForUpdatesAsync(bool manual)
    {
        if (_updater == null)
        {
            if (manual) SetSettingsUpdateStatus(L.T("UpdateDevBuild"), isError: false);
            return false;
        }
        if (_isCheckingUpdates) return false;

        _isCheckingUpdates = true;
        NotifyCheckState();
        if (manual) SetSettingsUpdateStatus(L.T("UpdateChecking"), isError: false);

        try
        {
            var result = await _updater.CheckAsync();
            _settings.LastUpdateCheckUtc = _clock().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
            SaveSettingsQuietly();

            if (result.IsAvailable && result.Update != null)
            {
                _updateInfo = result.Update;
                _updateErrorText = "";
                if (_downloadedVersion != result.Update.Version)
                {
                    _downloadedStagingDir = null;
                    _downloadedVersion = null;
                }
                _updatePhase = _downloadedStagingDir != null ? UpdatePromptPhase.Ready : UpdatePromptPhase.Available;
                if (manual)
                {
                    _pendingUpdatePrompt = false;
                    if (IsOverlayOpen) CloseOverlay();
                    ShowUpdatePrompt();
                }
                else if (CanShowUpdatePrompt())
                {
                    ShowUpdatePrompt();
                }
                else
                {
                    // Açık bir diyalog/editör varken pencere gösterme; kapanınca göster.
                    _pendingUpdatePrompt = true;
                }
                return true;
            }

            if (manual)
            {
                if (!string.IsNullOrWhiteSpace(result.Error))
                    SetSettingsUpdateStatus(L.F("UpdateCheckFailed", result.Error), isError: true);
                else
                    SetSettingsUpdateStatus(L.F("UpdateUpToDate", CurrentVersion), isError: false);
            }
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            _isCheckingUpdates = false;
            NotifyCheckState();
        }
    }

    public void CheckUpdatesFromSettings() => _ = CheckForUpdatesAsync(manual: true);

    /// <summary>Bekleyen sessiz güncelleme bildirimini, açık diyalog kalmadıysa gösterir.</summary>
    public void MaybeShowPendingUpdatePrompt()
    {
        if (!_pendingUpdatePrompt || _updateInfo == null || !CanShowUpdatePrompt()) return;
        _pendingUpdatePrompt = false;
        ShowUpdatePrompt();
    }

    public void ShowUpdatePrompt()
    {
        if (_updateInfo == null) return;
        _updateWarningText = CurrentUpdateBlockReason() ?? "";
        if (_updatePhase == UpdatePromptPhase.None || _updatePhase == UpdatePromptPhase.Error)
            _updatePhase = _downloadedStagingDir != null ? UpdatePromptPhase.Ready : UpdatePromptPhase.Available;
        _isUpdatePromptOpen = true;
        NotifyUpdateState();
    }

    /// <summary>X veya Esc ile güvenle kapanır; süren indirme iptal edilir, indirilen dosya korunur.</summary>
    public void CloseUpdatePrompt()
    {
        if (!_isUpdatePromptOpen) return;
        if (_updatePhase == UpdatePromptPhase.Downloading)
        {
            _updateCts?.Cancel();
            _updatePhase = _downloadedStagingDir != null ? UpdatePromptPhase.Ready : UpdatePromptPhase.Available;
        }
        _isUpdatePromptOpen = false;
        _pendingUpdatePrompt = false;
        NotifyUpdateState();
    }

    private string? CurrentUpdateBlockReason()
    {
        if (IsRunning) return L.T("UpdateWarningRunning");
        if (IsGraphEditorOpen && Editor.IsDirty) return L.T("UpdateWarningUnsaved");
        return null;
    }

    public bool HasOpenWork => CurrentUpdateBlockReason() != null;

    /// <summary>Kullanıcı "Şimdi güncelle" dediğinde indirir. Açık iş varsa önce uyarır ve başlamaz.</summary>
    public async Task<bool> BeginUpdateDownloadAsync()
    {
        if (_updateInfo == null || _updater == null) return false;
        var block = CurrentUpdateBlockReason();
        if (block != null)
        {
            _updateWarningText = block;
            NotifyUpdateState();
            return false;
        }
        if (_updatePhase == UpdatePromptPhase.Downloading) return false;
        if (_downloadedStagingDir != null && _downloadedVersion == _updateInfo.Version)
        {
            _updatePhase = UpdatePromptPhase.Ready;
            _updateWarningText = "";
            NotifyUpdateState();
            return true;
        }

        var info = _updateInfo;
        var baseDir = Path.Combine(AppPaths.LocalDataDir, "updates", info.Version);
        var archivePath = Path.Combine(baseDir, info.AssetName);
        var stagingDir = Path.Combine(baseDir, "staging");
        _updatePhase = UpdatePromptPhase.Downloading;
        _updateProgress = 0;
        _updateProgressText = "";
        _updateErrorText = "";
        _updateWarningText = "";
        NotifyUpdateState();
        NotifyUpdateProgress();

        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;

        try
        {
            var progress = new Progress<UpdateDownloadProgress>(p =>
            {
                _updateProgress = p.Percent;
                _updateProgressText = L.F("UpdatePercent", p.Percent,
                    FormatSize(p.BytesReceived), FormatSize(p.TotalBytes > 0 ? p.TotalBytes : info.AssetSize));
                NotifyUpdateProgress();
            });
            await _updater.DownloadAsync(info, archivePath, progress, ct);
            await Task.Run(() => UpdatePackage.Extract(archivePath, stagingDir), ct);
            _downloadedStagingDir = stagingDir;
            _downloadedVersion = info.Version;
            _updateProgress = 100;
            _updatePhase = UpdatePromptPhase.Ready;
            _updateWarningText = "";
            NotifyUpdateState();
            NotifyUpdateProgress();
            return true;
        }
        catch (OperationCanceledException)
        {
            _updatePhase = _downloadedStagingDir != null ? UpdatePromptPhase.Ready : UpdatePromptPhase.Available;
            NotifyUpdateState();
            return false;
        }
        catch (Exception ex)
        {
            _updatePhase = UpdatePromptPhase.Error;
            _updateErrorText = ex.Message;
            NotifyUpdateState();
            return false;
        }
        finally
        {
            if (ReferenceEquals(_updateCts?.Token, ct))
            {
                _updateCts?.Dispose();
                _updateCts = null;
            }
        }
    }

    /// <summary>İndirilen güncellemeyi uygulamak için helper'ı başlatır. Açık iş varsa engeller ve uyarır.</summary>
    public bool RestartToApplyUpdate()
    {
        if (_updatePhase != UpdatePromptPhase.Ready || string.IsNullOrWhiteSpace(_downloadedStagingDir))
            return false;
        var block = CurrentUpdateBlockReason();
        if (block != null)
        {
            _updateWarningText = block;
            NotifyUpdateState();
            return false;
        }
        try
        {
            var request = new UpdateRestartRequest(_downloadedStagingDir!, AppContext.BaseDirectory);
            if (_updateRestartAction != null)
            {
                _updateRestartAction(request);
            }
            else
            {
                UpdateRestart.Launch(request.StagingDir, request.TargetDir);
            }
            return true;
        }
        catch (Exception ex)
        {
            _updatePhase = UpdatePromptPhase.Error;
            _updateErrorText = ex.Message;
            NotifyUpdateState();
            return false;
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        return string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000_000.0:0.0} MB");
    }
}
