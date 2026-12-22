using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GebeCAD.App.Drawing;

/// <summary>Un texto ya montado, listo para ponerlo en cualquier sitio del dibujo.</summary>
internal sealed record TextShape(System.Windows.Media.Drawing Glyphs, double Width, double Height);

/// <summary>
/// Textos del dibujo ya montados (0.37.2). Montar un texto es lo más lento de pintar el patrón, y casi siempre son los mismos: nombres de
/// puntos y de piezas, «HILO», medidas.
/// </summary>
internal sealed class TextShapes(Typeface font)
{
    private const int Max = 4000;

    private readonly Dictionary<(string Text, double Size, Brush Brush), TextShape> known = [];
    private double dpi;

    public TextShape Get(string text, double size, Brush brush, double pixelsPerDip)
    {
        if (pixelsPerDip != dpi || known.Count > Max)
        {
            known.Clear();
            dpi = pixelsPerDip;
        }
        if (known.TryGetValue((text, size, brush), out var shape)) return shape;
        var label = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, size, brush, pixelsPerDip);
        var group = new DrawingGroup();
        using (var dc = group.Open()) dc.DrawText(label, new Point(0, 0));
        group.Freeze();
        return known[(text, size, brush)] = new TextShape(group, label.Width, label.Height);
    }

    public void Clear() => known.Clear();

    public static void Draw(DrawingContext dc, TextShape shape, Point at)
    {
        dc.PushTransform(new TranslateTransform(at.X, at.Y));
        dc.DrawDrawing(shape.Glyphs);
        dc.Pop();
    }
}
