using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Output;

namespace GebeCAD.App.Drawing;

/// <summary>Dibuja en pantalla o en la hoja lo que se va a sacar en papel (0.41): los mismos trazos y textos en los dos sitios.</summary>
internal sealed class PlotInk
{
    /// <summary>Cuerpo de la letra para que sus mayúsculas midan lo que pide el texto.</summary>
    private const double EmPerHeight = 1.15;

    private static readonly Typeface Font = new("Segoe UI");
    private readonly PlotSheet sheet;
    private readonly (PlotKind Kind, Geometry Geometry)[] layers;

    public PlotInk(PlotSheet sheet)
    {
        this.sheet = sheet;
        // Un solo dibujo por clase de trazo, en mm: acercar o mover la vista no lo rehace.
        layers = sheet.Paths.GroupBy(p => p.Kind).OrderByDescending(g => g.Key).Select(g => (g.Key, Lines(g))).ToArray();
    }

    /// <summary>Trazos en un solo dibujo, en mm.</summary>
    public static Geometry Lines(IEnumerable<PlotPath> paths)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
            foreach (var path in paths)
            {
                if (path.Points.Count < 2) continue;
                ctx.BeginFigure(new Point(path.Points[0].X, path.Points[0].Y), false, path.Closed);
                ctx.PolyLineTo(path.Points.Skip(1).Select(p => new Point(p.X, p.Y)).ToList(), true, false);
            }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>De mm (Y hacia arriba) a la pantalla o la hoja: <paramref name="origin"/> es donde cae el punto (0, 0).</summary>
    public static MatrixTransform Map(Point origin, double scale)
    {
        var map = new MatrixTransform(scale, 0, 0, -scale, origin.X, origin.Y);
        map.Freeze();
        return map;
    }

    /// <param name="origin">Dónde cae el punto (0, 0) del dibujo.</param>
    /// <param name="scale">Unidades de pantalla por mm.</param>
    /// <param name="line">Grueso de la línea de corte.</param>
    /// <param name="smallest">Los textos más bajos que esto no se dibujan (en la vista previa, de lejos).</param>
    public void Draw(DrawingContext dc, Point origin, double scale, double line, double smallest = 0)
    {
        dc.PushTransform(Map(origin, scale));
        foreach (var (kind, geometry) in layers) dc.DrawGeometry(null, PenOf(kind, line, scale), geometry);
        dc.Pop();
        foreach (var t in sheet.Texts)
        {
            if (t.HeightMm * scale < smallest) continue;
            var text = new FormattedText(t.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, t.HeightMm * EmPerHeight * scale, Brushes.Black, 1);
            var at = new Point(origin.X + t.At.X * scale, origin.Y - t.At.Y * scale);
            dc.PushTransform(new RotateTransform(-t.AngleDeg, at.X, at.Y));
            dc.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));
            dc.Pop();
        }
    }

    private static Pen PenOf(PlotKind kind, double line, double scale)
    {
        var thin = kind is PlotKind.Sew or PlotKind.Internal or PlotKind.Guide or PlotKind.Grain;
        var pen = new Pen(kind is PlotKind.Sew or PlotKind.Guide ? Brushes.DimGray : Brushes.Black, line * (thin ? 0.6 : 1) / scale) { LineJoin = PenLineJoin.Round };
        // Los trazos miden 8 mm con 4 de hueco, como en el plotter; de lejos, lo justo para que se vean.
        if (kind is PlotKind.Sew or PlotKind.Guide) pen.DashStyle = new DashStyle([Math.Max(8, 4 / scale) / pen.Thickness, Math.Max(4, 2 / scale) / pen.Thickness], 0);
        pen.Freeze();
        return pen;
    }
}
