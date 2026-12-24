using System.Windows.Media;

namespace GebeCAD.App.Drawing;

/// <summary>Colores que elige quien usa la app (0.54): el de cada talla y el de cada número de piquete. Sin elegir, los de siempre.</summary>
internal static class Inks
{
    private static readonly Color[] Usual =
    [
        Color.FromRgb(0xE0, 0x6C, 0x3C), Color.FromRgb(0x3C, 0x8D, 0xD9), Color.FromRgb(0x8E, 0x5C, 0xD6),
        Color.FromRgb(0xD9, 0xA4, 0x1E), Color.FromRgb(0xC8, 0x3E, 0x8C), Color.FromRgb(0x4B, 0xA8, 0x4F),
    ];

    private static IReadOnlyDictionary<string, string> sizes = new Dictionary<string, string>();
    private static IReadOnlyDictionary<int, string> notches = new Dictionary<int, string>();
    private static readonly Dictionary<(Color Color, double Width), Pen> pens = [];
    private static readonly Dictionary<Color, Brush> brushes = [];

    /// <summary>Nombres de las tallas del patrón que se está viendo: el color va con el nombre de la talla.</summary>
    public static IReadOnlyList<string> SizeNames { get; set; } = [];

    public static void Use(IReadOnlyDictionary<string, string> sizeColors, IReadOnlyDictionary<int, string> notchColors) => (sizes, notches) = (sizeColors, notchColors);

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>El color de esa talla. La base no pasa por aquí: va con el de las líneas.</summary>
    public static Color OfSize(int size, int baseIndex) => size < SizeNames.Count && sizes.TryGetValue(SizeNames[size], out var hex) ? Parse(hex) : UsualOf(size, baseIndex);

    public static Color UsualOf(int size, int baseIndex) => Usual[Math.Max(0, size < baseIndex ? size : size - 1) % Usual.Length];

    public static Brush SizeBrush(int size, int baseIndex) => BrushOf(OfSize(size, baseIndex));

    public static Pen SizePen(int size, int baseIndex) => PenOf(OfSize(size, baseIndex), 1.1);

    /// <summary>El lápiz de ese número de piquete, o el de todos si no tiene color propio.</summary>
    public static Pen NotchPen(int type, Pen usual) => notches.TryGetValue(type, out var hex) ? PenOf(Parse(hex), usual.Thickness + 0.4) : usual;

    public static Brush BrushOf(Color color)
    {
        if (brushes.TryGetValue(color, out var known)) return known;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brushes[color] = brush;
    }

    private static Pen PenOf(Color color, double width)
    {
        if (pens.TryGetValue((color, width), out var known)) return known;
        var pen = new Pen(BrushOf(color), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pens[(color, width)] = pen;
    }
}
