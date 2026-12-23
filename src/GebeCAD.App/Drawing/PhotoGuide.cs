using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GebeCAD.App.Drawing;

/// <summary>El dibujo de «Digitalizar foto» sin foto: un tapete con el patrón de papel y el folio al lado, encuadrados como en el móvil.</summary>
internal sealed class PhotoGuide : FrameworkElement
{
    private static readonly Brush Paper = CuttingMat.Solid(0xFFFBFAF6), Shadow = CuttingMat.Solid(0x38000000), Pencil = CuttingMat.Solid(0xFF8B949C), Sheet = CuttingMat.Solid(0xFF0B8F6A);
    private static readonly Pen Seam = CuttingMat.Line(PhotoCanvas.Seam, 2.2), Rule = CuttingMat.Line(Pencil, 1.2), Frame = CuttingMat.Line(Brushes.White, 3), Corner = CuttingMat.Line(PhotoCanvas.Seam, 2.2), Dot = CuttingMat.Line(Brushes.White, 1.4);

    /// <summary>Lo que tapan por la derecha las instrucciones.</summary>
    public double RightCover { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(CuttingMat.Colour, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var room = ActualWidth - RightCover;
        const double w = 560, h = 440;
        var scale = Math.Min(1.35, Math.Min((room - 40) / w, (ActualHeight - 40) / h));
        // En este dibujo, 1 mm del patrón son 0,55 puntos.
        var (x, y) = ((room - (w * scale)) / 2, (ActualHeight - (h * scale)) / 2);
        CuttingMat.Grid(dc, ActualWidth, ActualHeight, new Point(x, y), 0.55 * Math.Max(scale, 0.3));
        if (scale < 0.35) return;
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));

        // El folio, un poco girado: da igual cómo caiga.
        dc.PushTransform(new RotateTransform(-6, 118, 230));
        var sheet = new Rect(60, 148, 116, 164);
        dc.DrawRectangle(Shadow, null, new Rect(64, 153, 116, 164));
        dc.DrawRectangle(Paper, null, sheet);
        var text = new FormattedText("Folio A4", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, PhotoCanvas.Strong, 17, Sheet, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(sheet.X + ((sheet.Width - text.Width) / 2), sheet.Y + 70));
        dc.Pop();

        // Un delantero de papel, con su costura y los puntos que saca la app.
        dc.PushTransform(new RotateTransform(3, 380, 230));
        dc.PushTransform(new TranslateTransform(5, 6));
        dc.DrawGeometry(Shadow, null, Cut);
        dc.Pop();
        dc.DrawGeometry(Paper, null, Cut);
        dc.DrawLine(Rule, new Point(300, 268), new Point(470, 268));
        dc.DrawLine(Rule, new Point(330, 150), new Point(330, 350));
        dc.DrawLine(Rule, new Point(330, 350), new Point(324, 338));
        dc.DrawLine(Rule, new Point(330, 350), new Point(336, 338));
        dc.DrawGeometry(null, Seam, Sewing);
        foreach (var p in Curves) dc.DrawEllipse(PhotoCanvas.Seam, Dot, p, 4.6, 4.6);
        foreach (var p in Corners) dc.DrawEllipse(Brushes.White, Corner, p, 5, 5);
        dc.Pop();

        // El encuadre de la cámara.
        foreach (var (cx, cy, dx, dy) in new[] { (14, 40, 1, 1), (546, 40, -1, 1), (14, 420, 1, -1), (546, 420, -1, -1) })
        {
            dc.DrawLine(Frame, new Point(cx, cy), new Point(cx + (dx * 34), cy));
            dc.DrawLine(Frame, new Point(cx, cy), new Point(cx, cy + (dy * 34)));
        }
        dc.Pop();
    }

    private static readonly Point[] Corners = [new(292, 128), new(352, 88), new(448, 116), new(478, 214), new(470, 384), new(292, 388)];
    private static readonly Point[] Curves = [new(332, 122), new(448, 174)];
    private static readonly Geometry Sewing = Frozen("M292,128 C322,130 350,124 352,88 L448,116 C440,156 446,198 478,214 L470,384 L292,388 Z");
    private static readonly Geometry Cut = Frozen("M278,114 C312,118 336,112 339,70 L464,106 C454,152 460,188 493,205 L484,398 L278,402 Z");

    private static Geometry Frozen(string path)
    {
        var g = Geometry.Parse(path);
        g.Freeze();
        return g;
    }
}
