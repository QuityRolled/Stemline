using Avalonia;
using Avalonia.Media;
using Stemline.Core;

namespace Stemline.App.ViewModels;

public enum NodeState
{
    Idle,
    Active,
    Done,
    Error,
    Cancelled,
}

/// <summary>Zincir görselleştirmesindeki tek bir düğümün görünümü.</summary>
public sealed class PipelineNodeViewModel : ObservableObject
{
    private static readonly IBrush IdleBackground = Brush("#171e30");
    private static readonly IBrush IdleBorder = Brush("#28334e");
    private static readonly IBrush IdleTitle = Brush("#e8edfb");
    private static readonly IBrush IdleSubtitle = Brush("#98a4c2");
    private static readonly IBrush IdleBadgeBackground = Brush("#202941");
    private static readonly IBrush IdleBadgeForeground = Brush("#a8b3cf");
    private static readonly IBrush IdleDot = Brush("#566585");

    private static readonly IBrush ActiveBackground = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#142c46"), 0),
            new GradientStop(Color.Parse("#16323a"), 1),
        },
    };

    private static readonly IBrush ActiveBorder = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#3FA9FF"), 0),
            new GradientStop(Color.Parse("#3EE08F"), 1),
        },
    };

    private static readonly IBrush ActiveTitle = Brush("#ffffff");
    private static readonly IBrush ActiveSubtitle = Brush("#C2E6FF");
    private static readonly IBrush ActiveBadgeBackground = Brush("#173a55");
    private static readonly IBrush ActiveBadgeForeground = Brush("#D6ECFF");
    private static readonly IBrush ActiveDot = Brush("#3FA9FF");

    private static readonly IBrush DoneBackground = Brush("#11241f");
    private static readonly IBrush DoneBorder = Brush("#2e9d77");
    private static readonly IBrush DoneTitle = Brush("#f2f5ff");
    private static readonly IBrush DoneSubtitle = Brush("#8fdcc0");
    private static readonly IBrush DoneBadgeBackground = Brush("#123a34");
    private static readonly IBrush DoneBadgeForeground = Brush("#8FEEC4");
    private static readonly IBrush DoneDot = Brush("#3EE08F");

    private static readonly IBrush ErrorBackground = Brush("#281823");
    private static readonly IBrush ErrorBorder = Brush("#a84a62");
    private static readonly IBrush ErrorTitle = Brush("#ffe2e8");
    private static readonly IBrush ErrorSubtitle = Brush("#ffb4ba");
    private static readonly IBrush ErrorBadgeBackground = Brush("#45202c");
    private static readonly IBrush ErrorBadgeForeground = Brush("#ffb4ba");
    private static readonly IBrush ErrorDot = Brush("#ff6b78");

    private static readonly IBrush CancelledBackground = Brush("#1a2233");
    private static readonly IBrush CancelledBorder = Brush("#586a8e");
    private static readonly IBrush CancelledTitle = Brush("#e8edfb");
    private static readonly IBrush CancelledSubtitle = Brush("#b8c4de");
    private static readonly IBrush CancelledBadgeBackground = Brush("#252f47");
    private static readonly IBrush CancelledBadgeForeground = Brush("#cbd5ee");
    private static readonly IBrush CancelledDot = Brush("#8fa3c8");

    private NodeState _state = NodeState.Idle;
    private string _title = "";
    private string _subtitle = "";
    private string _idleBadge = "";

    public PipelineNodeViewModel(string title, string subtitle, string idleBadge)
    {
        _title = title;
        _subtitle = subtitle;
        _idleBadge = idleBadge;
    }

    public string Title
    {
        get => _title;
        private set
        {
            if (_title == value) return;
            _title = value;
            OnPropertyChanged();
        }
    }

    public string Subtitle
    {
        get => _subtitle;
        private set
        {
            if (_subtitle == value) return;
            _subtitle = value;
            OnPropertyChanged();
        }
    }

    public string IdleBadge
    {
        get => _idleBadge;
        private set
        {
            if (_idleBadge == value) return;
            _idleBadge = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Badge));
        }
    }

    public void SetTexts(string title, string subtitle, string idleBadge)
    {
        Title = title;
        Subtitle = subtitle;
        IdleBadge = idleBadge;
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Badge));
    }

    public NodeState State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            _state = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Badge));
            OnPropertyChanged(nameof(Background));
            OnPropertyChanged(nameof(BorderBrush));
            OnPropertyChanged(nameof(TitleBrush));
            OnPropertyChanged(nameof(SubtitleBrush));
            OnPropertyChanged(nameof(BadgeBackground));
            OnPropertyChanged(nameof(BadgeForeground));
            OnPropertyChanged(nameof(DotBrush));
        }
    }

    public bool IsActive => _state == NodeState.Active;
    public bool IsDone => _state == NodeState.Done;

    public string Badge => _state switch
    {
        NodeState.Active => L.T("NodeBadgeRunning"),
        NodeState.Done => L.T("NodeBadgeDone"),
        NodeState.Error => L.T("NodeBadgeError"),
        NodeState.Cancelled => L.T("NodeBadgeCancelled"),
        _ => IdleBadge,
    };

    public IBrush Background => _state switch
    {
        NodeState.Active => ActiveBackground,
        NodeState.Done => DoneBackground,
        NodeState.Error => ErrorBackground,
        NodeState.Cancelled => CancelledBackground,
        _ => IdleBackground,
    };

    public IBrush BorderBrush => _state switch
    {
        NodeState.Active => ActiveBorder,
        NodeState.Done => DoneBorder,
        NodeState.Error => ErrorBorder,
        NodeState.Cancelled => CancelledBorder,
        _ => IdleBorder,
    };

    public IBrush TitleBrush => _state switch
    {
        NodeState.Active => ActiveTitle,
        NodeState.Done => DoneTitle,
        NodeState.Error => ErrorTitle,
        NodeState.Cancelled => CancelledTitle,
        _ => IdleTitle,
    };

    public IBrush SubtitleBrush => _state switch
    {
        NodeState.Active => ActiveSubtitle,
        NodeState.Done => DoneSubtitle,
        NodeState.Error => ErrorSubtitle,
        NodeState.Cancelled => CancelledSubtitle,
        _ => IdleSubtitle,
    };

    public IBrush BadgeBackground => _state switch
    {
        NodeState.Active => ActiveBadgeBackground,
        NodeState.Done => DoneBadgeBackground,
        NodeState.Error => ErrorBadgeBackground,
        NodeState.Cancelled => CancelledBadgeBackground,
        _ => IdleBadgeBackground,
    };

    public IBrush BadgeForeground => _state switch
    {
        NodeState.Active => ActiveBadgeForeground,
        NodeState.Done => DoneBadgeForeground,
        NodeState.Error => ErrorBadgeForeground,
        NodeState.Cancelled => CancelledBadgeForeground,
        _ => IdleBadgeForeground,
    };

    public IBrush DotBrush => _state switch
    {
        NodeState.Active => ActiveDot,
        NodeState.Done => DoneDot,
        NodeState.Error => ErrorDot,
        NodeState.Cancelled => CancelledDot,
        _ => IdleDot,
    };

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
