using Avalonia.Media;
using Stemline.Core;

namespace Stemline.App.ViewModels;

/// <summary>Listedeki bir şarkının durumu, ilerlemesi ve adım durumları.</summary>
public sealed class SongItemViewModel : ObservableObject
{
    private static readonly IBrush WaitingFg = new SolidColorBrush(Color.Parse("#b7c1db"));
    private static readonly IBrush WaitingBg = new SolidColorBrush(Color.Parse("#202941"));
    private static readonly IBrush RunningFg = new SolidColorBrush(Color.Parse("#BFE4FF"));
    private static readonly IBrush RunningBg = new SolidColorBrush(Color.Parse("#16395c"));
    private static readonly IBrush DoneFg = new SolidColorBrush(Color.Parse("#8FEEC4"));
    private static readonly IBrush DoneBg = new SolidColorBrush(Color.Parse("#173a33"));
    private static readonly IBrush ErrorFg = new SolidColorBrush(Color.Parse("#ff9aa2"));
    private static readonly IBrush ErrorBg = new SolidColorBrush(Color.Parse("#3d1f2a"));
    private static readonly IBrush CancelledFg = new SolidColorBrush(Color.Parse("#cbd5ee"));
    private static readonly IBrush CancelledBg = new SolidColorBrush(Color.Parse("#252f47"));

    private static readonly IBrush TextMuted = new SolidColorBrush(Color.Parse("#98a4c2"));
    private static readonly IBrush TextInfo = new SolidColorBrush(Color.Parse("#cbd5ee"));
    private static readonly IBrush TextAccent = new SolidColorBrush(Color.Parse("#7CC7FF"));
    private static readonly IBrush TextDanger = new SolidColorBrush(Color.Parse("#ff9aa2"));
    private static readonly IBrush TextSuccess = new SolidColorBrush(Color.Parse("#8FEEC4"));
    private static readonly IBrush CardIdleBorder = new SolidColorBrush(Color.Parse("#222c45"));
    private static readonly IBrush CardSelectedBorder = new SolidColorBrush(Color.Parse("#3FA9FF"));
    private static readonly IBrush CardIdleBackground = new SolidColorBrush(Color.Parse("#151c2d"));
    private static readonly IBrush CardSelectedBackground = new SolidColorBrush(Color.Parse("#16253c"));

    private readonly string? _savedNote;
    private string? _vocalPath;
    private string? _instrumentalPath;
    private SongRunState _status = SongRunState.Waiting;
    private double _progressPercent;
    private string _detailText;
    private IBrush _detailBrush = TextMuted;
    private bool _isSelected;
    private bool _canEdit = true;

    public SongItemViewModel(string inputPath, string? savedNote = null)
    {
        InputPath = Path.GetFullPath(inputPath);
        FileName = Path.GetFileName(InputPath);
        FolderPath = Path.GetDirectoryName(InputPath) ?? "";
        _savedNote = savedNote;
        _detailText = savedNote ?? L.T("SongWaitingDetail");
        _detailBrush = savedNote == null ? TextMuted : TextAccent;
    }

    /// <summary>Dil değiştiğinde metinleri yeniler.</summary>
    public void RefreshLocalization()
    {
        if (_status == SongRunState.Waiting)
            DetailText = _savedNote ?? L.T("SongWaitingDetail");
        else if (_status == SongRunState.Cancelled)
            DetailText = L.T("SongCancelledDetail");
        else if (_status == SongRunState.Done && _vocalPath != null)
            DetailText = _instrumentalPath != null
                ? L.F("SongDoneDetail", Path.GetFileName(_vocalPath), Path.GetFileName(_instrumentalPath))
                : Path.GetFileName(_vocalPath);
        OnPropertyChanged(nameof(StatusText));
    }

    public string InputPath { get; }
    public string FileName { get; }
    public string FolderPath { get; }

    private const int MaxStages = 16;
    private string[] _stageTitles = Chain.Steps.Select(s => s.Title).ToArray();

    /// <summary>Seçili preset'in adım durumları (en fazla 16 adım).</summary>
    public StageRunState[] StageStates { get; } = Enumerable.Repeat(StageRunState.Pending, MaxStages).ToArray();

    /// <summary>Şarkı çalışırken preset adımlarının başlıklarını ayarlar.</summary>
    public void ConfigureSteps(IReadOnlyList<string> titles)
    {
        _stageTitles = titles.Count == 0 ? [""] : titles.Take(MaxStages).ToArray();
        for (var i = 0; i < StageStates.Length; i++) StageStates[i] = StageRunState.Pending;
        ErrorStageId = null;
    }

    public int StageCount => _stageTitles.Length;

    /// <summary>Hatanın oluştuğu adımın kimliği (demucs, deeffect, clean) veya null.</summary>
    public string? ErrorStageId { get; private set; }

    public SongRunState Status
    {
        get => _status;
        private set
        {
            if (_status == value) return;
            _status = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusForeground));
            OnPropertyChanged(nameof(StatusBackground));
            OnPropertyChanged(nameof(IsError));
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(ShowProgressBar));
        }
    }

    public string StatusText => _status switch
    {
        SongRunState.Waiting => L.T("SongWaiting"),
        SongRunState.Running => L.T("SongRunning"),
        SongRunState.Done => L.T("SongDone"),
        SongRunState.Error => L.T("SongError"),
        SongRunState.Cancelled => L.T("SongCancelled"),
        _ => "",
    };

    public IBrush StatusForeground => _status switch
    {
        SongRunState.Running => RunningFg,
        SongRunState.Done => DoneFg,
        SongRunState.Error => ErrorFg,
        SongRunState.Cancelled => CancelledFg,
        _ => WaitingFg,
    };

    public IBrush StatusBackground => _status switch
    {
        SongRunState.Running => RunningBg,
        SongRunState.Done => DoneBg,
        SongRunState.Error => ErrorBg,
        SongRunState.Cancelled => CancelledBg,
        _ => WaitingBg,
    };

    public bool IsError => _status == SongRunState.Error;
    public bool IsRunning => _status == SongRunState.Running;
    public bool ShowProgressBar => _status is SongRunState.Running or SongRunState.Done or SongRunState.Cancelled || _progressPercent > 0;

    public double ProgressPercent
    {
        get => _progressPercent;
        private set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (Math.Abs(_progressPercent - clamped) < 0.01) return;
            _progressPercent = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ProgressText));
            OnPropertyChanged(nameof(ShowProgressBar));
        }
    }

    public string ProgressText => $"{_progressPercent:0}%";

    public string DetailText
    {
        get => _detailText;
        private set
        {
            if (_detailText == value) return;
            _detailText = value;
            OnPropertyChanged();
        }
    }

    public IBrush DetailBrush
    {
        get => _detailBrush;
        private set
        {
            if (ReferenceEquals(_detailBrush, value)) return;
            _detailBrush = value;
            OnPropertyChanged();
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardBorderBrush));
            OnPropertyChanged(nameof(CardBackground));
        }
    }

    public IBrush CardBorderBrush => _isSelected ? CardSelectedBorder : CardIdleBorder;
    public IBrush CardBackground => _isSelected ? CardSelectedBackground : CardIdleBackground;

    public bool CanEdit
    {
        get => _canEdit;
        set
        {
            if (_canEdit == value) return;
            _canEdit = value;
            OnPropertyChanged();
        }
    }

    public void SetRunning()
    {
        ErrorStageId = null;
        Status = SongRunState.Running;
        DetailText = L.T("SongPreparing");
        DetailBrush = TextAccent;
    }

    public void ApplyProgress(PipelineProgress progress)
    {
        for (var i = 0; i < progress.StageIndex && i < StageStates.Length; i++)
            StageStates[i] = StageRunState.Done;

        if (progress.StageIndex >= 0 && progress.StageIndex < StageStates.Length)
            StageStates[progress.StageIndex] = progress.StageState;

        ProgressPercent = progress.OverallFraction * 100;
        var title = _stageTitles[Math.Clamp(progress.StageIndex, 0, _stageTitles.Length - 1)];
        if (!string.IsNullOrEmpty(title))
            DetailText = $"{title} · {progress.Message}";
        else
            DetailText = progress.Message;
        DetailBrush = _status == SongRunState.Error ? TextDanger : TextInfo;
    }

    public void SetDone(string vocalPath, string? instrumentalPath)
    {
        for (var i = 0; i < StageStates.Length; i++) StageStates[i] = StageRunState.Done;
        ErrorStageId = null;
        ProgressPercent = 100;
        _vocalPath = vocalPath;
        _instrumentalPath = instrumentalPath;
        Status = SongRunState.Done;
        DetailText = instrumentalPath != null
            ? L.F("SongDoneDetail", Path.GetFileName(vocalPath), Path.GetFileName(instrumentalPath))
            : Path.GetFileName(vocalPath);
        DetailBrush = TextSuccess;
    }

    public void SetError(PipelineStageException error, int stageIndex)
    {
        ErrorStageId = string.IsNullOrEmpty(error.StageId) ? null : error.StageId;
        if (stageIndex >= 0 && stageIndex < StageStates.Length)
        {
            for (var i = 0; i < stageIndex; i++) StageStates[i] = StageRunState.Done;
            if (StageStates[stageIndex] != StageRunState.Done)
                StageStates[stageIndex] = StageRunState.Failed;
        }
        Status = SongRunState.Error;
        DetailText = error.Message;
        DetailBrush = TextDanger;
    }

    public void MarkAllStagesDone()
    {
        for (var i = 0; i < StageStates.Length; i++) StageStates[i] = StageRunState.Done;
    }

    public void SetCancelled(int runningStageIndex)
    {
        if (runningStageIndex >= 0 && runningStageIndex < StageStates.Length && StageStates[runningStageIndex] == StageRunState.Running)
            StageStates[runningStageIndex] = StageRunState.Pending;
        ErrorStageId = null;
        Status = SongRunState.Cancelled;
        DetailText = L.T("SongCancelledDetail");
        DetailBrush = TextAccent;
    }
}
