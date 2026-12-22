using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>Muchas líneas del mismo trazo juntas en una sola figura (0.37.2).</summary>
internal sealed class LineBatch(ViewTransform view)
{
    private readonly Dictionary<Pen, (StreamGeometry Shape, StreamGeometryContext Context)> open = [];

    public void Add(Pen pen, IReadOnlyList<Vec2> line, Vec2 shift, bool close = false)
    {
        if (line.Count < 2) return;
        if (!open.TryGetValue(pen, out var to))
        {
            var shape = new StreamGeometry();
            open[pen] = to = (shape, shape.Open());
        }
        to.Context.BeginFigure(At(line[0] + shift), false, close);
        for (var i = 1; i < line.Count; i++) to.Context.LineTo(At(line[i] + shift), true, false);
    }

    /// <summary>Las pinta, en el orden de esos trazos.</summary>
    public void Draw(DrawingContext dc, params Pen[] order)
    {
        foreach (var pen in order)
        {
            if (!open.Remove(pen, out var done)) continue;
            done.Context.Close();
            done.Shape.Freeze();
            dc.DrawGeometry(null, pen, done.Shape);
        }
    }

    private Point At(Vec2 p)
    {
        var s = view.WorldToScreen(p);
        return new Point(s.X, s.Y);
    }
}
