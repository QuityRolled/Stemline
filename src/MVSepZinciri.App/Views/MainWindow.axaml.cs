using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MVSepZinciri.App.Services;
using MVSepZinciri.App.ViewModels;
using MVSepZinciri.Core;
using Shapes = Avalonia.Controls.Shapes;

namespace MVSepZinciri.App.Views;

public partial class MainWindow : Window
{
    private static readonly IBrush EdgeIdle = new SolidColorBrush(Color.Parse("#33405f"));
    private static readonly IBrush EdgeDone = new SolidColorBrush(Color.Parse("#4f9e90"));
    private static readonly IBrush EdgeActive = new SolidColorBrush(Color.Parse("#ff9f5a"));
    private static readonly IBrush EdgeError = new SolidColorBrush(Color.Parse("#b8586e"));
    private static readonly IBrush EdgeCancelled = new SolidColorBrush(Color.Parse("#8a5a3a"));

    private static readonly FilePickerFileType AudioFileType = new("Ses dosyaları")
    {
        Patterns = Chain.SupportedExtensions.Select(e => "*" + e).ToList(),
    };

    private MainViewModel? _attachedVm;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_attachedVm != null)
        {
            _attachedVm.LogAppended -= OnLogAppended;
            _attachedVm.PipelineChanged -= OnPipelineChanged;
        }

        _attachedVm = Vm;
        if (_attachedVm != null)
        {
            _attachedVm.LogAppended += OnLogAppended;
            _attachedVm.PipelineChanged += OnPipelineChanged;
        }

        Dispatcher.UIThread.Post(DrawConnectors, DispatcherPriority.Background);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (Vm != null) _ = Vm.InitializeAsync();
        Dispatcher.UIThread.Post(() =>
        {
            DrawConnectors();
            ScrollLogToEnd();
        }, DispatcherPriority.Loaded);
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_attachedVm != null)
        {
            _attachedVm.LogAppended -= OnLogAppended;
            _attachedVm.PipelineChanged -= OnPipelineChanged;
            _attachedVm.CancelRun();
        }
        base.OnClosed(e);
    }

    private void OnPipelineChanged() => Dispatcher.UIThread.Post(DrawConnectors, DispatcherPriority.Background);

    private void OnLogAppended() => Dispatcher.UIThread.Post(ScrollLogToEnd, DispatcherPriority.Background);

    private void ScrollLogToEnd()
    {
        var length = LogBox.Text?.Length ?? 0;
        LogBox.CaretIndex = length;
        var scroller = LogBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        scroller?.ScrollToEnd();
    }

    private void PipelineArea_SizeChanged(object? sender, SizeChangedEventArgs e) => DrawConnectors();

    /// <summary>Düğümlerin gerçek konumlarına göre bağlantı çizgilerini çizer.</summary>
    private void DrawConnectors()
    {
        var vm = Vm;
        if (vm == null || ConnectorCanvas == null) return;
        if (PipelineArea.Bounds.Width < 10 || PipelineArea.Bounds.Height < 10) return;

        var nodes = new (Control Control, PipelineNodeViewModel Node)[]
        {
            (SongNode, vm.SongNode),
            (DemucsNode, vm.DemucsNode),
            (DeEffectNode, vm.DeEffectNode),
            (CleanNode, vm.CleanNode),
            (VocalNode, vm.VocalNode),
            (InstrumentalNode, vm.InstrumentalNode),
        };

        var rects = new Dictionary<Control, Rect>();
        foreach (var (control, _) in nodes)
        {
            var origin = control.TranslatePoint(new Point(0, 0), PipelineArea);
            if (origin == null) return;
            rects[control] = new Rect(origin.Value, control.Bounds.Size);
        }

        ConnectorCanvas.Children.Clear();

        AddCurvedEdge(rects[SongNode], rects[DemucsNode], vm.DemucsNode.State);
        AddCurvedEdge(rects[DemucsNode], rects[DeEffectNode], vm.DeEffectNode.State);
        AddCurvedEdge(rects[DeEffectNode], rects[CleanNode], vm.CleanNode.State);
        AddCurvedEdge(rects[CleanNode], rects[VocalNode], vm.VocalNode.State);

        // Demucs4 HT çıktısından Instrumental düğümüne inen yumuşak dal.
        var demucs = rects[DemucsNode];
        var inst = rects[InstrumentalNode];
        var startX = demucs.X + demucs.Width / 2;
        var endX = inst.X + inst.Width / 2;
        var start = new Point(startX, demucs.Bottom + 2);
        var end = new Point(endX, inst.Y - 7);
        var branchBrush = EdgeBrush(vm.InstrumentalNode.State);

        var branch = new StreamGeometry();
        using (var ctx = branch.Open())
        {
            ctx.BeginFigure(start, false);
            ctx.CubicBezierTo(new Point(startX, start.Y + 16), new Point(endX, end.Y - 16), end);
            ctx.EndFigure(false);
        }
        ConnectorCanvas.Children.Add(new Shapes.Path
        {
            Data = branch,
            Stroke = branchBrush,
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round,
        });
        AddPolyline(branchBrush,
            new Point(endX - 4.5, inst.Y - 11),
            new Point(endX, inst.Y - 5),
            new Point(endX + 4.5, inst.Y - 11));

        var branchDot = new Shapes.Ellipse { Width = 5, Height = 5, Fill = branchBrush };
        Canvas.SetLeft(branchDot, startX - 2.5);
        Canvas.SetTop(branchDot, start.Y - 2.5);
        ConnectorCanvas.Children.Add(branchDot);
    }

    private void AddCurvedEdge(Rect from, Rect to, NodeState targetState)
    {
        var y = from.Y + from.Height / 2;
        var x1 = from.Right + 3;
        var x2 = to.Left - 7;
        if (x2 <= x1 + 1) return;
        var brush = EdgeBrush(targetState);
        var bend = Math.Clamp((x2 - x1) * 0.5, 3, 12);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(x1, y), false);
            ctx.CubicBezierTo(new Point(x1 + bend, y), new Point(x2 - bend, y), new Point(x2, y));
            ctx.EndFigure(false);
        }

        ConnectorCanvas.Children.Add(new Shapes.Path
        {
            Data = geometry,
            Stroke = brush,
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round,
        });

        // Küçük, yumuşak ok ucu.
        var tipX = to.Left - 2;
        AddPolyline(brush,
            new Point(tipX - 5, y - 4),
            new Point(tipX, y),
            new Point(tipX - 5, y + 4));
    }

    private void AddPolyline(IBrush brush, params Point[] points)
    {
        ConnectorCanvas.Children.Add(new Shapes.Polyline
        {
            Points = points.ToList(),
            Stroke = brush,
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        });
    }

    private static IBrush EdgeBrush(NodeState state) => state switch
    {
        NodeState.Active => EdgeActive,
        NodeState.Done => EdgeDone,
        NodeState.Error => EdgeError,
        NodeState.Cancelled => EdgeCancelled,
        _ => EdgeIdle,
    };

    // ------------------------------------------------------------------
    // Başlık çubuğu
    // ------------------------------------------------------------------

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        for (var visual = e.Source as Visual; visual != null && visual != this; visual = visual.GetVisualParent())
        {
            if (visual is Button) return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            e.Handled = true;
            return;
        }

        BeginMoveDrag(e);
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Minimize_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object? sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    // ------------------------------------------------------------------
    // Şarkı ekleme ve seçim
    // ------------------------------------------------------------------

    private async void AddSongs_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || Vm.IsRunning) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Şarkı ekle",
                AllowMultiple = true,
                FileTypeFilter = [AudioFileType, FilePickerFileTypes.All],
            });
            var paths = files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).ToList();
            if (paths.Count > 0) Vm.AddFiles(paths);
        }
        catch (Exception ex)
        {
            Vm.AppendLog($"⚠ Dosya seçici açılamadı: {ex.Message}");
            Vm.ShowInfo("Dosya seçici açılamadı: " + ex.Message, InfoKind.Error);
        }
    }

    private async void PastePath_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || Vm.IsRunning) return;
        string? clipboardText = null;
        try
        {
            var clipboard = Clipboard;
#pragma warning disable CS0618 // Avalonia 11.3'te önerilen yeni pano API'si bu sürümde IClipboard için henüz kullanılamıyor.
            if (clipboard != null) clipboardText = await clipboard.GetTextAsync();
#pragma warning restore CS0618
        }
        catch
        {
            // Pano erişilemezse kullanıcı yolu pencereye kendisi yazabilir.
        }

        var prefill = "";
        if (!string.IsNullOrWhiteSpace(clipboardText))
        {
            var trimmed = clipboardText.Trim();
            if (trimmed.Length <= 4000 &&
                (trimmed.Contains('\n') || trimmed.Contains('\\') || trimmed.Contains('/') || Chain.IsSupportedAudio(trimmed.Trim('"'))))
                prefill = trimmed;
        }

        Vm.OpenPathDialog(prefill);
        Dispatcher.UIThread.Post(() =>
        {
            PathBox.Focus();
            PathBox.CaretIndex = PathBox.Text?.Length ?? 0;
        }, DispatcherPriority.Input);
    }

    private void AddFromPath_Click(object? sender, RoutedEventArgs e) => Vm?.AddFromPathDialog();

    private void SongCard_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm == null || sender is not Control card || card.DataContext is not SongItemViewModel song) return;
        for (var visual = e.Source as Visual; visual != null && visual != card; visual = visual.GetVisualParent())
        {
            if (visual is Button) return;
        }
        Vm.SelectedSong = song;
    }

    private void RemoveSong_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || sender is not Control control || control.DataContext is not SongItemViewModel song) return;
        Vm.RemoveSong(song);
    }

    private void ClearList_Click(object? sender, RoutedEventArgs e) => Vm?.ClearSongs();

    // ------------------------------------------------------------------
    // Sürükle-bırak
    // ------------------------------------------------------------------

    private void Window_DragOver(object? sender, DragEventArgs e)
    {
        var paths = GetDroppedPaths(e).Where(Chain.IsSupportedAudio).ToList();
        var canDrop = Vm != null && !Vm.IsRunning && paths.Count > 0;
        e.DragEffects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.IsVisible = canDrop;
        e.Handled = true;
    }

    private void Window_DragLeave(object? sender, RoutedEventArgs e) => DropOverlay.IsVisible = false;

    private void Window_Drop(object? sender, DragEventArgs e)
    {
        DropOverlay.IsVisible = false;
        if (Vm == null || Vm.IsRunning) return;
        var paths = GetDroppedPaths(e).Where(Chain.IsSupportedAudio).ToList();
        if (paths.Count > 0) Vm.AddFiles(paths);
        e.Handled = true;
    }

    private static IEnumerable<string> GetDroppedPaths(DragEventArgs e)
    {
        var files = e.Data.GetFiles();
        if (files == null) yield break;
        foreach (var item in files)
        {
            var path = item.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path)) yield return path!;
        }
    }

    // ------------------------------------------------------------------
    // Çıktı klasörü ve ayarlar
    // ------------------------------------------------------------------

    private async void ChooseOutputFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || Vm.IsRunning) return;
        var folder = await PickFolderAsync("Çıktı klasörünü seç", Vm.OutputFolder);
        if (!string.IsNullOrEmpty(folder)) Vm.SetOutputFolder(folder);
    }

    private async void BrowseOutputFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var folder = await PickFolderAsync("Çıktı klasörünü seç", Vm.DraftOutputFolder);
        if (!string.IsNullOrEmpty(folder)) Vm.DraftOutputFolder = folder;
    }

    private async Task<string?> PickFolderAsync(string title, string? startFolder)
    {
        try
        {
            var options = new FolderPickerOpenOptions { Title = title, AllowMultiple = false };
            if (!string.IsNullOrWhiteSpace(startFolder) && Directory.Exists(startFolder))
                options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(startFolder);

            var folders = await StorageProvider.OpenFolderPickerAsync(options);
            return folders.FirstOrDefault()?.TryGetLocalPath();
        }
        catch (Exception ex)
        {
            Vm?.AppendLog($"⚠ Klasör seçici açılamadı: {ex.Message}");
            return null;
        }
    }

    private void OpenOutputFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        try
        {
            Directory.CreateDirectory(Vm.OutputFolder);
            Shell.OpenFolder(Vm.OutputFolder);
            Vm.AppendLog($"Çıktı klasörü açıldı: {Vm.OutputFolder}");
        }
        catch (Exception ex)
        {
            Vm.AppendLog($"⚠ Çıktı klasörü açılamadı: {ex.Message}");
            Vm.ShowInfo("Çıktı klasörü açılamadı: " + ex.Message, InfoKind.Error);
        }
    }

    private void OpenSettings_Click(object? sender, RoutedEventArgs e) => Vm?.OpenSettings();

    private void RunConnectionTest_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) _ = Vm.TestConnectionsAsync();
    }

    private void SaveSettings_Click(object? sender, RoutedEventArgs e) => Vm?.SaveSettings();

    private void CloseOverlay_Click(object? sender, RoutedEventArgs e) => Vm?.CloseOverlay();

    private void DismissInfoBar_Click(object? sender, RoutedEventArgs e) => Vm?.DismissInfoBar();

    private void OpenApiKeyPage_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Shell.OpenUrl("https://mvsep.com/en/user-api");
        }
        catch (Exception ex)
        {
            Vm?.AppendLog($"⚠ Tarayıcı açılamadı: {ex.Message}");
            Vm?.ShowInfo("Tarayıcı açılamadı. Adres: https://mvsep.com/en/user-api", InfoKind.Warning);
        }
    }

    // ------------------------------------------------------------------
    // Kuyruk ve log
    // ------------------------------------------------------------------

    private async void Start_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.RunQueueAsync();
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Vm?.CancelRun();

    private async void CopyLog_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        try
        {
            var clipboard = Clipboard;
            if (clipboard == null)
            {
                Vm.ShowInfo("Pano kullanılamıyor.", InfoKind.Warning);
                return;
            }
            await clipboard.SetTextAsync(Vm.LogText ?? "");
            Vm.NotifyLogCopied();
        }
        catch (Exception ex)
        {
            Vm.ShowInfo("Log panoya kopyalanamadı: " + ex.Message, InfoKind.Error);
        }
    }

    private void ClearLog_Click(object? sender, RoutedEventArgs e) => Vm?.ClearLog();

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Vm?.IsOverlayOpen == true)
        {
            Vm.CloseOverlay();
            e.Handled = true;
        }
    }
}
