using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Stemline.App.ViewModels;
using Stemline.Core;

namespace Stemline.App.Views;

public partial class GraphEditorView : UserControl
{
    private readonly Dictionary<GraphPortViewModel, Control> _portControls = new();
    private GraphEditorViewModel? _editor;
    private double _scale = 1;
    private double _tx = 0;
    private double _ty = 0;

    private bool _panning;
    private bool _marquee;
    private Point _pressScreen;
    private Point _marqueeStartScreen;
    private double _startTx, _startTy;

    private GraphPortViewModel? _wireStart;
    private Point _wireEndWorld;
    private Point _addMenuWorld;

    private List<(GraphNodeViewModel Node, double X, double Y)>? _dragNodes;
    private Point _dragStartScreen;
    private bool _dragMoved;

    public GraphEditorView()
    {
        InitializeComponent();
        Viewport.LayoutUpdated += (_, _) => UpdateAnchors();
        AddHandler(PointerWheelChangedEvent, Viewport_PointerWheelChanged, RoutingStrategies.Tunnel);
        ApplyTransform();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor != null) _editor.GraphChanged -= OnGraphChanged;
        _editor = DataContext as GraphEditorViewModel;
        if (_editor != null) _editor.GraphChanged += OnGraphChanged;
        EdgesLayer.Editor = _editor;
        EdgesLayer.InvalidateVisual();
        UpdateAnchors();
    }

    private void OnGraphChanged()
    {
        EdgesLayer.InvalidateVisual();
        UpdateAnchors();
    }

    private void ApplyTransform()
    {
        World.RenderTransform = new MatrixTransform(new Matrix(_scale, 0, 0, _scale, _tx, _ty));
        Backdrop.Scale = _scale;
        Backdrop.OffsetX = _tx;
        Backdrop.OffsetY = _ty;
        Backdrop.InvalidateVisual();
        EdgesLayer.InvalidateVisual();
    }

    private Point ToScreen(Point world) => new(world.X * _scale + _tx, world.Y * _scale + _ty);
    private Point ToWorld(Point screen) => new((screen.X - _tx) / _scale, (screen.Y - _ty) / _scale);

    private void UpdateAnchors()
    {
        if (_editor == null || EdgesLayer == null) return;
        var changed = false;
        foreach (var kv in _portControls.ToList())
        {
            var control = kv.Value;
            if (!control.IsAttachedToVisualTree()) continue;
            var pt = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), World);
            if (pt == null) continue;
            if (!EdgesLayer.Anchors.TryGetValue(kv.Key, out var old) || Math.Abs(old.X - pt.Value.X) > 0.2 || Math.Abs(old.Y - pt.Value.Y) > 0.2)
            {
                EdgesLayer.Anchors[kv.Key] = pt.Value;
                changed = true;
            }
        }
        if (changed) EdgesLayer.InvalidateVisual();
    }

    private static GraphNodeViewModel? FindNode(object? source)
    {
        var cur = source as Visual;
        while (cur != null)
        {
            if (cur is StyledElement se)
            {
                if (se.DataContext is GraphPortViewModel port) return port.Owner;
                if (se.DataContext is GraphNodeViewModel node) return node;
            }
            cur = cur.GetVisualParent();
        }
        return null;
    }

    private void CloseAddMenu() => AddMenu.IsVisible = false;

    private void ShowAddMenu(Point screen)
    {
        _addMenuWorld = ToWorld(screen);
        AddMenu.Margin = new Thickness(Math.Max(4, screen.X + 4), Math.Max(4, screen.Y + 4), 0, 0);
        AddMenu.IsVisible = true;
    }

    private void AddNodeAt(string type, Point world)
    {
        _editor?.AddNode(type, world.X, world.Y);
        CloseAddMenu();
    }

    private GraphNodeViewModel? NodeOf(object? sender) =>
        (sender as Control)?.DataContext as GraphNodeViewModel;

    // ------------------------------------------------------------------
    // Düğüm sürükleme / seçme
    // ------------------------------------------------------------------

    private void NodeCard_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not GraphNodeViewModel node) return;
        if (e.Source is Control src && FindPortControl(src) != null) return;
        if (_editor == null) return;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl) _editor.SelectOnly(node, additive: true);
        else if (!node.IsSelected) _editor.SelectOnly(node);
        CloseAddMenu();
        e.Handled = true;
    }

    private static GraphPortViewModel? FindPortControl(Visual? source)
    {
        var cur = source;
        while (cur != null)
        {
            if (cur is StyledElement se && se.DataContext is GraphPortViewModel port) return port;
            cur = cur.GetVisualParent();
        }
        return null;
    }

    private void NodeHeader_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border header || header.DataContext is not GraphNodeViewModel node || _editor == null) return;
        if (!e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) return;
        CloseAddMenu();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _editor.SelectOnly(node, additive: true);
            e.Handled = true;
            return;
        }
        if (!node.IsSelected) _editor.SelectOnly(node);
        _dragNodes = _editor.Nodes.Where(n => n.IsSelected).Select(n => (n, n.X, n.Y)).ToList();
        _dragStartScreen = e.GetPosition(Viewport);
        _dragMoved = false;
        _editor.BeginMove();
        e.Pointer.Capture(header);
        e.Handled = true;
    }

    private void NodeHeader_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragNodes == null || _editor == null) return;
        var pos = e.GetPosition(Viewport);
        var dx = (pos.X - _dragStartScreen.X) / _scale;
        var dy = (pos.Y - _dragStartScreen.Y) / _scale;
        if (!_dragMoved && Math.Abs(dx) < 1 && Math.Abs(dy) < 1) return;
        _dragMoved = true;
        foreach (var (node, x, y) in _dragNodes)
            node.SetPositionSilent(x + dx, y + dy);
        _editor.NotifyNodeMoved();
        e.Handled = true;
    }

    private void NodeHeader_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragNodes == null || _editor == null) return;
        e.Pointer.Capture(null);
        _editor.EndMove(_dragMoved);
        _dragNodes = null;
        _dragMoved = false;
        e.Handled = true;
    }

    // ------------------------------------------------------------------
    // Portlar ve bağlantılar
    // ------------------------------------------------------------------

    private void Port_Loaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && control.DataContext is GraphPortViewModel port)
        {
            _portControls[port] = control;
            UpdateAnchors();
        }
    }

    private void Port_Unloaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && control.DataContext is GraphPortViewModel port)
        {
            _portControls.Remove(port);
            EdgesLayer.Anchors.Remove(port);
        }
    }

    private void Port_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not GraphPortViewModel port || _editor == null) return;
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;
        if (_editor.SelectedEdge != null)
        {
            _editor.SelectedEdge = null;
        }
        _editor.SelectOnly(port.Owner);
        _wireStart = port;
        _wireEndWorld = ToWorld(e.GetPosition(Viewport));
        EdgesLayer.WireStart = port;
        EdgesLayer.WireEnd = _wireEndWorld;
        EdgesLayer.HasWire = true;
        EdgesLayer.InvalidateVisual();
        e.Pointer.Capture(Viewport);
        e.Handled = true;
    }

    private GraphPortViewModel? FindPortAt(Point screen, bool wantOutput, GraphPortViewModel start)
    {
        GraphPortViewModel? best = null;
        var bestDist = 22.0;
        foreach (var kv in _portControls.ToList())
        {
            var port = kv.Key;
            if (ReferenceEquals(port, start)) continue;
            if (port.IsOutput != wantOutput) continue;
            var ctrl = kv.Value;
            if (!ctrl.IsAttachedToVisualTree()) continue;
            var center = ctrl.TranslatePoint(new Point(ctrl.Bounds.Width / 2, ctrl.Bounds.Height / 2), Viewport);
            if (center == null) continue;
            var d = Math.Sqrt(Math.Pow(center.Value.X - screen.X, 2) + Math.Pow(center.Value.Y - screen.Y, 2));
            if (d < bestDist)
            {
                bestDist = d;
                best = port;
            }
        }
        return best;
    }

    // ------------------------------------------------------------------
    // Tuval: pan, zoom, seçim kutusu, kenar seçme, menü
    // ------------------------------------------------------------------

    private void Viewport_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_editor == null) return;
        CloseAddMenu();
        if (e.Source is Control src && FindNode(src) != null) return;
        var screen = e.GetPosition(Viewport);
        var world = ToWorld(screen);
        var props = e.GetCurrentPoint(Viewport).Properties;

        if (props.IsRightButtonPressed)
        {
            ShowAddMenu(screen);
            e.Handled = true;
            return;
        }

        if (props.IsMiddleButtonPressed)
        {
            StartPan(e, screen);
            return;
        }

        if (!props.IsLeftButtonPressed) return;

        if (_wireStart != null) return;

        var edge = EdgesLayer.HitTestEdge(world);
        if (edge != null)
        {
            if (e.ClickCount >= 2)
            {
                _editor.DeleteEdge(edge);
            }
            else
            {
                _editor.ClearSelection();
                _editor.SelectedEdge = edge;
            }
            e.Handled = true;
            return;
        }

        if (e.ClickCount >= 2)
        {
            ShowAddMenu(screen);
            e.Handled = true;
            return;
        }

        _editor.ClearSelection();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _marquee = true;
            _marqueeStartScreen = screen;
            Marquee.IsVisible = true;
            UpdateMarquee(screen);
        }
        else
        {
            StartPan(e, screen);
        }
        e.Handled = true;
    }

    private void StartPan(PointerPressedEventArgs e, Point screen)
    {
        _panning = true;
        _pressScreen = screen;
        _startTx = _tx;
        _startTy = _ty;
        e.Pointer.Capture(Viewport);
        e.Handled = true;
    }

    private void Viewport_PointerMoved(object? sender, PointerEventArgs e)
    {
        var screen = e.GetPosition(Viewport);
        if (_wireStart != null)
        {
            _wireEndWorld = ToWorld(screen);
            EdgesLayer.WireEnd = _wireEndWorld;
            EdgesLayer.HasWire = true;
            EdgesLayer.InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_panning)
        {
            _tx = _startTx + (screen.X - _pressScreen.X);
            _ty = _startTy + (screen.Y - _pressScreen.Y);
            ApplyTransform();
            e.Handled = true;
            return;
        }
        if (_marquee)
        {
            UpdateMarquee(screen);
            e.Handled = true;
        }
    }

    private void UpdateMarquee(Point screen)
    {
        var left = Math.Min(_marqueeStartScreen.X, screen.X);
        var top = Math.Min(_marqueeStartScreen.Y, screen.Y);
        var width = Math.Abs(screen.X - _marqueeStartScreen.X);
        var height = Math.Abs(screen.Y - _marqueeStartScreen.Y);
        Marquee.Margin = new Thickness(left, top, 0, 0);
        Marquee.Width = width;
        Marquee.Height = height;
    }

    private void Viewport_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_editor == null) return;
        var screen = e.GetPosition(Viewport);
        if (_wireStart != null)
        {
            var start = _wireStart;
            var target = FindPortAt(screen, !start.IsOutput, start);
            _wireStart = null;
            EdgesLayer.HasWire = false;
            EdgesLayer.WireStart = null;
            EdgesLayer.InvalidateVisual();
            e.Pointer.Capture(null);
            if (target != null && target.IsOutput != start.IsOutput)
            {
                var output = start.IsOutput ? start : target;
                var input = start.IsOutput ? target : start;
                _editor.Connect(output.Owner, output, input.Owner, input);
            }
            e.Handled = true;
            return;
        }
        if (_panning)
        {
            _panning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (_marquee)
        {
            _marquee = false;
            Marquee.IsVisible = false;
            e.Pointer.Capture(null);
            var a = ToWorld(_marqueeStartScreen);
            var b = ToWorld(screen);
            var rect = new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
            var additive = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            var hits = _editor.Nodes.Where(n => new Rect(n.X, n.Y, n.Width, Math.Max(n.Height, 110)).Intersects(rect)).ToList();
            if (!additive) foreach (var n in _editor.Nodes) n.IsSelected = false;
            foreach (var n in hits) n.IsSelected = true;
            _editor.RefreshSelection();
            e.Handled = true;
        }
    }

    private void Viewport_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (_editor == null) return;
        var screen = e.GetPosition(Viewport);
        var before = ToWorld(screen);
        var factor = e.Delta.Y > 0 ? 1.1 : 0.9;
        var next = Math.Clamp(_scale * factor, 0.3, 2.2);
        if (Math.Abs(next - _scale) < 0.0001) return;
        _scale = next;
        _tx = screen.X - before.X * _scale;
        _ty = screen.Y - before.Y * _scale;
        ApplyTransform();
        e.Handled = true;
    }

    // ------------------------------------------------------------------
    // Araç çubuğu ve menü
    // ------------------------------------------------------------------

    private Point ViewportCenterWorld()
    {
        var screen = new Point(Viewport.Bounds.Width / 2, Viewport.Bounds.Height / 2);
        return ToWorld(screen);
    }

    private void AddAlgorithm_Click(object? sender, RoutedEventArgs e)
    {
        var c = ViewportCenterWorld();
        AddNodeAt(GraphNodeType.Algorithm, new Point(c.X - 120, c.Y - 70));
    }

    private void AddEnsemble_Click(object? sender, RoutedEventArgs e)
    {
        var c = ViewportCenterWorld();
        AddNodeAt(GraphNodeType.Ensemble, new Point(c.X - 120, c.Y - 70));
    }

    private void AddOutput_Click(object? sender, RoutedEventArgs e)
    {
        var c = ViewportCenterWorld();
        AddNodeAt(GraphNodeType.Output, new Point(c.X - 120, c.Y - 70));
    }

    private void MenuAddAlgorithm_Click(object? sender, RoutedEventArgs e) => AddNodeAt(GraphNodeType.Algorithm, _addMenuWorld);
    private void MenuAddEnsemble_Click(object? sender, RoutedEventArgs e) => AddNodeAt(GraphNodeType.Ensemble, _addMenuWorld);
    private void MenuAddOutput_Click(object? sender, RoutedEventArgs e) => AddNodeAt(GraphNodeType.Output, _addMenuWorld);

    private void Undo_Click(object? sender, RoutedEventArgs e) => _editor?.Undo();
    private void Redo_Click(object? sender, RoutedEventArgs e) => _editor?.Redo();
    private void Copy_Click(object? sender, RoutedEventArgs e) => _editor?.CopySelection();
    private void Paste_Click(object? sender, RoutedEventArgs e) => _editor?.Paste();
    private void Delete_Click(object? sender, RoutedEventArgs e) => _editor?.DeleteSelection();

    private void AddInput_Click(object? sender, RoutedEventArgs e) => NodeOf(sender)?.AddInput();
    private void RemoveInput_Click(object? sender, RoutedEventArgs e) => NodeOf(sender)?.RemoveInput();
}
