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
            new GradientStop(Color.Parse("#2c2038"), 0),
            new GradientStop(Color.Parse("#322431"), 1),
        },
    };

    private static readonly IBrush ActiveBorder = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#ff7ab6"), 0),
            new GradientStop(Color.Parse("#ff9f5a"), 1),
        },
    };

    private static readonly IBrush ActiveTitle = Brush("#ffffff");
    private static readonly IBrush ActiveSubtitle = Brush("#ffd3b5");
    private static readonly IBrush ActiveBadgeBackground = Brush("#4b2a3c");
    private static readonly IBrush ActiveBadgeForeground = Brush("#ffd0e4");
    private static readonly IBrush ActiveDot = Brush("#ff7ab6");

    private static readonly IBrush DoneBackground = Brush("#15212b");
    private static readonly IBrush DoneBorder = Brush("#3a8079");
    private static readonly IBrush DoneTitle = Brush("#f2f5ff");
    private static readonly IBrush DoneSubtitle = Brush("#8fd6c6");
    private static readonly IBrush DoneBadgeBackground = Brush("#173a33");
    private static readonly IBrush DoneBadgeForeground = Brush("#7ee8c1");
    private static readonly IBrush DoneDot = Brush("#6fe3b2");

    private static readonly IBrush ErrorBackground = Brush("#281823");
    private static readonly IBrush ErrorBorder = Brush("#a84a62");
    private static readonly IBrush ErrorTitle = Brush("#ffe2e8");
    private static readonly IBrush ErrorSubtitle = Brush("#ffb3c0");
    private static readonly IBrush ErrorBadgeBackground = Brush("#45202c");
    private static readonly IBrush ErrorBadgeForeground = Brush("#ffb3c0");
    private static readonly IBrush ErrorDot = Brush("#ff6b81");

    private static readonly IBrush CancelledBackground = Brush("#261f1c");
    private static readonly IBrush CancelledBorder = Brush("#8a5a3a");
    private static readonly IBrush CancelledTitle = Brush("#fff0e2");
    private static readonly IBrush CancelledSubtitle = Brush("#ffc08f");
    private static readonly IBrush CancelledBadgeBackground = Brush("#3d2c1e");
    private static readonly IBrush CancelledBadgeForeground = Brush("#ffc08f");
    private static readonly IBrush CancelledDot = Brush("#ff9f5a");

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
