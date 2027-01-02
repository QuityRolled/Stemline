using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Stemline.App.ViewModels;
using Stemline.Core;

namespace Stemline.App.Views;

/// <summary>Koyu, noktalı sonsuz ızgara arka planı.</summary>
public sealed class GraphBackdropControl : Control
{
    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.Parse("#0b1020"));
    private static readonly IBrush DotBrush = new SolidColorBrush(Color.Parse("#2a3652"));

    public double Scale { get; set; } = 1;
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        context.FillRectangle(BackgroundBrush, new Rect(0, 0, w, h));
        var spacing = 26 * Scale;
        if (spacing < 9) spacing = 9;
        if (spacing > 90) spacing = 90;
        var startX = OffsetX % spacing;
        if (startX > 0) startX -= spacing;
        var startY = OffsetY % spacing;
        if (startY > 0) startY -= spacing;
        for (var x = startX; x < w; x += spacing)
            for (var y = startY; y < h; y += spacing)
                context.FillRectangle(DotBrush, new Rect(x, y, 1.6, 1.6));
    }
}

/// <summary>Bağlantı eğrilerini (bezier) çizen katman.</summary>
public sealed class GraphEdgesControl : Control
{
    private static readonly IBrush EdgeBrush = new SolidColorBrush(Color.Parse("#7a8fb8"));
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#3FA9FF"));
    private static readonly IBrush WireBrush = new SolidColorBrush(Color.Parse("#3EE08F"));

    public GraphEditorViewModel? Editor { get; set; }
    public Dictionary<GraphPortViewModel, Point> Anchors { get; } = new();
    public GraphPortViewModel? WireStart { get; set; }
    public Point WireEnd { get; set; }
    public bool HasWire { get; set; }

    public override void Render(DrawingContext context)
    {
        if (Editor == null) return;
        foreach (var edge in Editor.Edges.ToList())
        {
            var from = Resolve(edge.FromNode, edge.FromPort, false);
            var to = Resolve(edge.ToNode, edge.ToPort, true);
            if (from == null || to == null) continue;
            var selected = ReferenceEquals(edge, Editor.SelectedEdge);
            DrawCurve(context, from.Value, to.Value,
                new Pen(selected ? SelectedBrush : EdgeBrush, selected ? 3 : 2));
        }
        if (HasWire && WireStart != null && Anchors.TryGetValue(WireStart, out var start))
            DrawCurve(context, start, WireEnd, new Pen(WireBrush, 2, DashStyle.Dash));
    }

    private Point? Resolve(string nodeId, string port, bool input)
    {
        var portVm = Editor?.FindPort(nodeId, port, input);
        if (portVm == null) return null;
        return Anchors.TryGetValue(portVm, out var pt) ? pt : null;
    }

    private static void DrawCurve(DrawingContext context, Point a, Point b, Pen pen)
    {
        var dx = Math.Max(60, Math.Abs(b.X - a.X) * 0.5);
        var c1 = new Point(a.X + dx, a.Y);
        var c2 = new Point(b.X - dx, b.Y);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(a, false);
            g.CubicBezierTo(c1, c2, b);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geometry);
    }

    public PresetGraphEdge? HitTestEdge(Point point, double tolerance = 11)
    {
        if (Editor == null) return null;
        PresetGraphEdge? best = null;
        var bestDist = tolerance;
        foreach (var edge in Editor.Edges.ToList())
        {
            var from = Resolve(edge.FromNode, edge.FromPort, false);
            var to = Resolve(edge.ToNode, edge.ToPort, true);
            if (from == null || to == null) continue;
            var a = from.Value;
            var b = to.Value;
            var dx = Math.Max(60, Math.Abs(b.X - a.X) * 0.5);
            var c1 = new Point(a.X + dx, a.Y);
            var c2 = new Point(b.X - dx, b.Y);
            var prev = a;
            for (var i = 1; i <= 30; i++)
            {
                var cur = Bezier(a, c1, c2, b, i / 30.0);
                var d = DistanceToSegment(point, prev, cur);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = edge;
                }
                prev = cur;
            }
        }
        return best;
    }

    public static Point Bezier(Point a, Point c1, Point c2, Point b, double t)
    {
        var u = 1 - t;
        var x = u * u * u * a.X + 3 * u * u * t * c1.X + 3 * u * t * t * c2.X + t * t * t * b.X;
        var y = u * u * u * a.Y + 3 * u * u * t * c1.Y + 3 * u * t * t * c2.Y + t * t * t * b.Y;
        return new Point(x, y);
    }

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        var v = b - a;
        var len2 = v.X * v.X + v.Y * v.Y;
        if (len2 < 0.0001) return Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));
        var t = Math.Clamp(((p.X - a.X) * v.X + (p.Y - a.Y) * v.Y) / len2, 0, 1);
        var proj = new Point(a.X + v.X * t, a.Y + v.Y * t);
        return Math.Sqrt((p.X - proj.X) * (p.X - proj.X) + (p.Y - proj.Y) * (p.Y - proj.Y));
    }
}
