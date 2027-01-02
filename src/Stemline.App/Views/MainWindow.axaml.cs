using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stemline.App.Services;
using Stemline.App.ViewModels;
using Stemline.Core;
using Shapes = Avalonia.Controls.Shapes;

namespace Stemline.App.Views;

public partial class MainWindow : Window
{
    private static readonly IBrush EdgeIdle = new SolidColorBrush(Color.Parse("#33405f"));
    private static readonly IBrush EdgeDone = new SolidColorBrush(Color.Parse("#3EE08F"));
    private static readonly IBrush EdgeActive = new SolidColorBrush(Color.Parse("#3FA9FF"));
    private static readonly IBrush EdgeError = new SolidColorBrush(Color.Parse("#d95464"));
    private static readonly IBrush EdgeCancelled = new SolidColorBrush(Color.Parse("#7a8fb8"));

    private static FilePickerFileType CreateAudioFileType() => new(L.T("AudioFiles"))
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
            Vm?.RefreshBindingHints();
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
                Title = L.T("AddSongs"),
                AllowMultiple = true,
                FileTypeFilter = [CreateAudioFileType(), FilePickerFileTypes.All],
            });
            var paths = files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).ToList();
            if (paths.Count > 0) Vm.AddFiles(paths);
        }
        catch (Exception ex)
        {
            Vm.AppendLog(L.F("LogPickerFailed", ex.Message));
            Vm.ShowInfo(L.F("InfoPickerFailed", ex.Message), InfoKind.Error);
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
        var folder = await PickFolderAsync(L.T("ChooseOutputFolder"), Vm.OutputFolder);
        if (!string.IsNullOrEmpty(folder)) Vm.SetOutputFolder(folder);
    }

    private async void BrowseOutputFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var folder = await PickFolderAsync(L.T("ChooseOutputFolder"), Vm.DraftOutputFolder);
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
            Vm?.AppendLog(L.F("LogFolderPickerFailed", ex.Message));
            return null;
        }
    }

    private void ResetOutputFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || Vm.IsRunning) return;
        Vm.ResetDraftOutputFolder();
    }

    private void OpenOutputFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        try
        {
            Directory.CreateDirectory(Vm.OutputFolder);
            Shell.OpenFolder(Vm.OutputFolder);
            Vm.AppendLog(L.F("LogOutputOpened", Vm.OutputFolder));
        }
        catch (Exception ex)
        {
            Vm.AppendLog(L.F("LogOutputOpenFailed", ex.Message));
            Vm.ShowInfo(L.F("InfoOutputOpenFailed", ex.Message), InfoKind.Error);
        }
    }

    private void OpenSettings_Click(object? sender, RoutedEventArgs e) => Vm?.OpenSettings();

    private void OpenAbout_Click(object? sender, RoutedEventArgs e) => Vm?.OpenAbout();

    // ------------------------------------------------------------------
    // Güncelleme penceresi ve Ayarlar → güncelleme bölümü
    // ------------------------------------------------------------------

    private void CheckUpdates_Click(object? sender, RoutedEventArgs e) => Vm?.CheckUpdatesFromSettings();

    private void CloseUpdate_Click(object? sender, RoutedEventArgs e) => Vm?.CloseUpdatePrompt();

    private async void UpdateNow_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.BeginUpdateDownloadAsync();
    }

    private void UpdateRestart_Click(object? sender, RoutedEventArgs e) => Vm?.RestartToApplyUpdate();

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
            Vm?.AppendLog(L.F("LogBrowserFailed", ex.Message));
            Vm?.ShowInfo(L.T("InfoBrowserFailed"), InfoKind.Warning);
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
                Vm.ShowInfo(L.T("ClipboardUnavailable"), InfoKind.Warning);
                return;
            }
            await clipboard.SetTextAsync(Vm.LogText ?? "");
            Vm.NotifyLogCopied();
        }
        catch (Exception ex)
        {
            Vm.ShowInfo(L.F("LogCopyFailed", ex.Message), InfoKind.Error);
        }
    }

    private void ClearLog_Click(object? sender, RoutedEventArgs e) => Vm?.ClearLog();

    // ------------------------------------------------------------------
    // Presetler ve hızlı slotlar
    // ------------------------------------------------------------------

    private void OpenPresets_Click(object? sender, RoutedEventArgs e) => Vm?.OpenPresets();

    private void RefreshCatalog_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) _ = Vm.LoadCatalogAsync(true);
    }

    private void NewPreset_Click(object? sender, RoutedEventArgs e) => Vm?.NewPresetDraft();

    private void CopyPreset_Click(object? sender, RoutedEventArgs e) => Vm?.CopySelectedPreset();

    private void DeletePreset_Click(object? sender, RoutedEventArgs e) => Vm?.DeleteSelectedPreset();

    private void MovePresetUp_Click(object? sender, RoutedEventArgs e) => Vm?.MoveSelectedPreset(-1);

    private void MovePresetDown_Click(object? sender, RoutedEventArgs e) => Vm?.MoveSelectedPreset(1);

    private void AddStep_Click(object? sender, RoutedEventArgs e) => Vm?.AddDraftStep();

    private void RemoveStep_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null && sender is Control control && control.DataContext is StepRowViewModel row)
            Vm.RemoveDraftStep(row.Index);
    }

    private void MoveStepUp_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null && sender is Control control && control.DataContext is StepRowViewModel row)
            Vm.MoveDraftStep(row.Index, -1);
    }

    private void MoveStepDown_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null && sender is Control control && control.DataContext is StepRowViewModel row)
            Vm.MoveDraftStep(row.Index, 1);
    }

    private void SaveNewPreset_Click(object? sender, RoutedEventArgs e) => Vm?.SaveDraftAsNew();

    private void SavePresetChanges_Click(object? sender, RoutedEventArgs e) => Vm?.SaveDraftChanges();

    private void EditPreset_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null && sender is Control control && control.DataContext is PresetItemViewModel item)
            Vm.EditPreset(item);
    }

    private void CloseEditor_Click(object? sender, RoutedEventArgs e) => Vm?.EditorRequestClose();

    private void SaveEditorPreset_Click(object? sender, RoutedEventArgs e) => Vm?.SaveEditor();

    private void EditorSaveClose_Click(object? sender, RoutedEventArgs e) => Vm?.EditorSaveAndClose();

    private void EditorDiscard_Click(object? sender, RoutedEventArgs e) => Vm?.EditorDiscardAndClose();

    private void EditorConfirmCancel_Click(object? sender, RoutedEventArgs e) => Vm?.EditorCancelConfirm();

    private void EditorConvertConfirm_Click(object? sender, RoutedEventArgs e) => Vm?.EditorConfirmConvert();

    private async void ExportEditorPreset_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || !Vm.IsGraphEditorOpen) return;
        try
        {
            var name = string.IsNullOrWhiteSpace(Vm.Editor.PresetName) ? "preset" : Vm.Editor.PresetName.Trim();
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = L.T("PresetExportTitle"),
                SuggestedFileName = SafeFileName(name) + ".mvsep-preset.json",
                DefaultExtension = "json",
                FileTypeChoices = [new FilePickerFileType(L.T("PresetFileFilter")) { Patterns = ["*.json"] }],
            });
            var path = file?.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path)) Vm.ExportEditorJson(path!);
        }
        catch (Exception ex)
        {
            Vm.AppendLog(L.F("PresetExportFailed", ex.Message));
        }
    }

    private async void ExportPreset_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm?.SelectedPreset == null) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = L.T("PresetExportTitle"),
                SuggestedFileName = SafeFileName(Vm.SelectedPreset.Name) + ".stemline-preset.json",
                DefaultExtension = "json",
                FileTypeChoices = [new FilePickerFileType(L.T("PresetFileFilter")) { Patterns = ["*.json"] }],
            });
            var path = file?.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path)) Vm.ExportSelectedPreset(path!);
        }
        catch (Exception ex)
        {
            Vm.AppendLog(L.F("PresetExportFailed", ex.Message));
        }
    }

    private async void ImportPreset_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = L.T("PresetImportTitle"),
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(L.T("PresetFileFilter")) { Patterns = ["*.json", "*.txt"] }, FilePickerFileTypes.All],
            });
            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path)) Vm.ImportPresetFromFile(path!);
        }
        catch (Exception ex)
        {
            Vm.AppendLog(L.F("PresetImportFailed", ex.Message));
        }
    }

    private async void Slot_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || sender is not Control control || control.DataContext is not SlotViewModel slot) return;
        await Vm.TriggerSlotAsync(slot.Index);
    }

    private static string SafeFileName(string name)
    {
        foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
        name = name.Trim().TrimEnd('.');
        return name.Length == 0 ? "preset" : name.Length > 80 ? name[..80] : name;
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm == null) return;
        if (Vm.IsGraphEditorOpen)
        {
            var focusedIsText = FocusManager?.GetFocusedElement() is TextBox;
            if (e.Key == Key.Escape)
            {
                if (Vm.Editor.ShowCloseConfirm || Vm.Editor.ShowConvertConfirm) Vm.EditorCancelConfirm();
                else Vm.EditorRequestClose();
                e.Handled = true;
                return;
            }
            if (focusedIsText)
            {
                if (e.Key == Key.Escape) e.Handled = true;
                return;
            }
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (e.Key == Key.Delete)
            {
                Vm.Editor.DeleteSelection();
                e.Handled = true;
                return;
            }
            if (ctrl && e.Key == Key.Z)
            {
                Vm.Editor.Undo();
                e.Handled = true;
                return;
            }
            if (ctrl && e.Key == Key.Y)
            {
                Vm.Editor.Redo();
                e.Handled = true;
                return;
            }
            if (ctrl && e.Key == Key.C)
            {
                Vm.Editor.CopySelection();
                e.Handled = true;
                return;
            }
            if (ctrl && e.Key == Key.V)
            {
                Vm.Editor.Paste();
                e.Handled = true;
                return;
            }
        }
        if (e.Key == Key.Escape && Vm.IsOverlayOpen)
        {
            Vm.CloseOverlay();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Vm.IsUpdatePromptOpen)
        {
            Vm.CloseUpdatePrompt();
            e.Handled = true;
        }
    }
}
