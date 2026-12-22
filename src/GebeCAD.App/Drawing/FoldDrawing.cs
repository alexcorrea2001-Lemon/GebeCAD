using System.Windows;
using System.Windows.Media;
using GebeCAD.App.Chrome;
using GebeCAD.App.Tools;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>Con qué se pinta cada cosa de una pieza plegada.</summary>
internal sealed record FoldPens(Pen Contour, Pen Cut, Pen Inner, Pen InnerFold, Pen Pleat, Pen Mark, Pen Grain, Pen Fold, Brush Paper);

/// <summary>Dibujo de una pieza plegada (0.38): la parte plegada va encima, como un papel que deja ver un poco lo de debajo.</summary>
internal static class FoldDrawing
{
    /// <summary>Vista previa de la herramienta: solo lo que se mueve y los dobleces.</summary>
    public static void Draw(DrawingContext dc, ViewTransform view, FoldedView folded)
    {
        var paper = Paper(0x60);
        foreach (var panel in folded.Panels.Where(p => p.Moves)) Area(dc, view, panel.Seen, paper);
        foreach (var line in folded.Lines)
            if (line.Part == FoldedPart.Fold) Preview.Polyline(dc, view, line.Points, Preview.Highlight);
            else if (line.Moved && line.Part is not FoldedPart.Cut) Preview.Polyline(dc, view, line.Points, Preview.Pen);
    }

    public static void Draw(DrawingContext dc, ViewTransform view, FoldedView folded, FoldPens pens)
    {
        void Lines(bool moved)
        {
            foreach (var line in folded.Lines.Where(l => l.Moved == moved && l.Part != FoldedPart.Fold))
                Preview.Polyline(dc, view, line.Points, line.Part switch
                {
                    FoldedPart.Contour => pens.Contour,
                    FoldedPart.Cut => pens.Cut,
                    FoldedPart.InnerFold => pens.InnerFold,
                    FoldedPart.Pleat => pens.Pleat,
                    FoldedPart.Notch => pens.Mark,
                    FoldedPart.Grain => pens.Grain,
                    _ => pens.Inner,
                });
        }
        Lines(false);
        foreach (var panel in folded.Panels.Where(p => p.Moves)) Area(dc, view, panel.Seen, pens.Paper);
        Lines(true);
        foreach (var drill in folded.Drills) DrawingSurface.DrawDrill(dc, view, drill.Position, drill.DiameterMm, pens.Mark);
        foreach (var line in folded.Lines.Where(l => l.Part == FoldedPart.Fold)) Preview.Polyline(dc, view, line.Points, pens.Fold);
    }

    /// <summary>Color del lienzo, algo transparente.</summary>
    public static Brush Paper(byte alpha)
    {
        var brush = new SolidColorBrush(ThemeManager.ToColor((ThemeManager.Canvas.Background & 0x00FFFFFF) | ((uint)alpha << 24)));
        brush.Freeze();
        return brush;
    }

    private static void Area(DrawingContext dc, ViewTransform view, IReadOnlyList<Vec2> loop, Brush brush)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            var path = loop.Select(p => view.WorldToScreen(p)).Select(p => new Point(p.X, p.Y)).ToArray();
            ctx.BeginFigure(path[0], true, true);
            ctx.PolyLineTo(path[1..], false, false);
        }
        g.Freeze();
        dc.DrawGeometry(brush, null, g);
    }
}
