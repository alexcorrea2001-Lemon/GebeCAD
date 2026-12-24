using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Ui;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App.Drawing;

/// <summary>El color con el que se pinta cada color de tela de la orden (0.52): el que dice su nombre o, si no se conoce, uno de una lista.</summary>
internal static class ClothColors
{
    private static readonly (string Name, Color Color)[] known =
    [
        ("marino", Rgb(0x2B, 0x3C, 0x63)), ("celeste", Rgb(0x8F, 0xBF, 0xE3)), ("turquesa", Rgb(0x2F, 0xA8, 0xA6)), ("azul", Rgb(0x3E, 0x74, 0xB8)), ("granate", Rgb(0x7C, 0x26, 0x36)), ("burdeos", Rgb(0x7C, 0x26, 0x36)),
        ("rojo", Rgb(0xC2, 0x3B, 0x3B)), ("roja", Rgb(0xC2, 0x3B, 0x3B)), ("fucsia", Rgb(0xC9, 0x3C, 0x86)), ("rosa", Rgb(0xE3, 0x9A, 0xB0)), ("caqui", Rgb(0x8C, 0x85, 0x5C)), ("verde", Rgb(0x4B, 0x8B, 0x5A)),
        ("mostaza", Rgb(0xC7, 0x98, 0x2B)), ("amarill", Rgb(0xE6, 0xC2, 0x4A)), ("naranja", Rgb(0xDB, 0x7C, 0x35)), ("lila", Rgb(0xB0, 0x9A, 0xD0)), ("morad", Rgb(0x7A, 0x55, 0xA3)), ("camel", Rgb(0xBD, 0x92, 0x60)),
        ("marron", Rgb(0x7A, 0x56, 0x3E)), ("beige", Rgb(0xD9, 0xC9, 0xAC)), ("crud", Rgb(0xEC, 0xE4, 0xD2)), ("blanc", Rgb(0xF8, 0xF8, 0xF6)), ("negr", Rgb(0x3A, 0x3C, 0x40)), ("gris", Rgb(0x9A, 0xA1, 0xA9)),
    ];
    private static readonly Color[] others = [Rgb(0x7F, 0xA6, 0xCF), Rgb(0xD7, 0xA1, 0x6A), Rgb(0x7D, 0xB3, 0xA4), Rgb(0xB2, 0x9A, 0xCB), Rgb(0xCF, 0x8E, 0x9F), Rgb(0xA8, 0xB0, 0x74)];

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    public static Color Of(string name, int place)
    {
        var key = CommandSearch.Normalize(name);
        return known.FirstOrDefault(k => key.Contains(k.Name, StringComparison.Ordinal)) is { Name: not null } found ? found.Color : others[place % others.Length];
    }

    public static Brush Brush(string name, int place)
    {
        var b = new SolidColorBrush(Of(name, place));
        b.Freeze();
        return b;
    }
}

/// <summary>Un montón de tela en la mesa: una marcada con sus prendas a lo largo y sus capas de cada color.</summary>
internal sealed record ClothPile(IReadOnlyList<(string Size, int Model, double LengthMm)> Garments, IReadOnlyList<(Brush Cloth, int Plies)> Colors, int Lays, string Words)
{
    public double LengthMm => Garments.Sum(g => g.LengthMm);
    public int Plies => Colors.Sum(c => c.Plies);
}

/// <summary>
/// La mesa de corte vista de lado (0.52), con un montón por cada marcada de la orden: lo largo que es, las prendas que lleva de cada talla y las capas de
/// cada color. La raya de trazos es hasta donde se puede apilar. Al pinchar un montón se elige su marcada.
/// </summary>
internal sealed class LayTable : FrameworkElement
{
    private const double Head = 22, Below = 46, Between = 22;
    private IReadOnlyList<ClothPile> piles = [];
    private int? most;
    private int chosen = -1;
    private Rect[] places = [];

    public event Action<int>? Picked;

    public void Show(IReadOnlyList<ClothPile> now, int? maxPlies)
    {
        (piles, most) = (now, maxPlies);
        InvalidateVisual();
    }

    public void Choose(int pile)
    {
        chosen = pile;
        InvalidateVisual();
    }

    /// <summary>Montones que se ven (prueba de humo).</summary>
    public int Count => piles.Count;

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 160 || ActualHeight < 110) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Words(string text, double size, string color, bool strong, double width = double.PositiveInfinity)
        {
            var t = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, Res(color), dpi);
            if (!double.IsInfinity(width)) (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (Math.Max(1, width), 1, TextTrimming.CharacterEllipsis);
            return t;
        }
        var table = ActualHeight - Below;
        places = [];
        // La mesa.
        dc.DrawRectangle(Res("SegmentBackBrush"), null, new Rect(0, table, ActualWidth, 6));
        dc.DrawLine(new Pen(Res("MutedTextBrush"), 1.4), new Point(0, table), new Point(ActualWidth, table));
        if (piles.Count == 0)
        {
            var empty = Words("Escribe cuántas prendas se piden y aquí verás en qué marcadas se reparten.", 13, "MutedTextBrush", false);
            dc.DrawText(empty, new Point((ActualWidth - empty.Width) / 2, table - 48));
            return;
        }

        // Lo que mide cada montón: el largo, a escala entre todos; el alto, hasta el tope si lo hay.
        int High(ClothPile p) => most is { } limit ? Math.Min(p.Plies, limit) : p.Plies;
        var gap = Math.Min(Between, ActualWidth / (piles.Count * 4.0));
        var room = ActualWidth - gap * (piles.Count + 1);
        var least = Math.Min(64, room / piles.Count);
        var total = piles.Sum(p => Math.Max(p.LengthMm, 1));
        double[] widths = [.. piles.Select(p => Math.Max(least, Math.Min(room * Math.Max(p.LengthMm, 1) / total, 560)))];
        if (widths.Sum() > room) widths = [.. widths.Select(w => w * room / widths.Sum())];
        var tallest = most ?? piles.Max(High);
        var k = (table - Head - 14) / Math.Max(tallest, 1);
        places = new Rect[piles.Count];
        var x = gap;
        for (var i = 0; i < piles.Count; i++)
        {
            var p = piles[i];
            var height = Math.Max(5, High(p) * k);
            var area = new Rect(x, table - height, widths[i], height);
            places[i] = new Rect(x, 0, widths[i], ActualHeight);
            var on = i == chosen;
            // Si se tiende más de una vez, se ve otro montón igual detrás.
            var edge = new Pen(Res(on ? "AccentBrush" : "IconBrush"), on ? 2 : 1.1);
            if (p.Lays > 1) dc.DrawRectangle(Res("SegmentBackBrush"), new Pen(Res("MutedTextBrush"), 1), new Rect(area.X + 6, area.Y - 6, area.Width, area.Height));
            // Las capas de cada color, de abajo arriba.
            var (y, scale) = (table, height / Math.Max(1, p.Plies));
            foreach (var (cloth, plies) in p.Colors)
            {
                dc.DrawRectangle(cloth, null, new Rect(area.X, y - plies * scale, area.Width, plies * scale));
                y -= plies * scale;
            }
            var ply = new Pen(new SolidColorBrush(Color.FromArgb(0x38, 0, 0, 0)), 0.7);
            var step = Math.Max(k, 3.5);
            for (var line = table - step; line > area.Y + 1; line -= step) dc.DrawLine(ply, new Point(area.X, line), new Point(area.Right, line));
            dc.DrawRectangle(null, edge, area);

            // Encima, qué prenda es cada trozo.
            var at = area.X;
            var per = area.Width / Math.Max(p.LengthMm, 1);
            foreach (var g in Grouped(p, per))
            {
                var wide = g.LengthMm * per;
                var face = new Rect(at, area.Y - Head + 1, wide, Head - 3);
                dc.DrawRectangle(ModelColors.Brush(g.Model, 0.22), new Pen(ModelColors.Brush(g.Model), 1), face);
                var name = Words(g.Size, 11.5, "TextBrush", true, wide);
                if (name.Width <= wide + 1) dc.DrawText(name, new Point(at + (wide - name.Width) / 2, face.Y + (face.Height - name.Height) / 2));
                at += wide;
            }

            // Debajo, su número y sus capas.
            var title = Words(piles.Count > 14 ? $"{i + 1}" : widths[i] < 74 ? $"N.º {i + 1}" : $"Marcada {i + 1}", 12.5, on ? "AccentTextBrush" : "TextBrush", true, widths[i] + gap - 2);
            dc.DrawText(title, new Point(area.X, table + 9));
            if (piles.Count <= 14) dc.DrawText(Words(p.Words, 11.5, "MutedTextBrush", false, widths[i] + gap - 4), new Point(area.X, table + 26));
            x += widths[i] + gap;
        }

        // Hasta dónde se puede apilar.
        if (most is not { } top) return;
        var limitAt = table - top * k;
        dc.DrawLine(new Pen(Res("WarnBrush"), 1.2) { DashStyle = new DashStyle([5, 4], 0) }, new Point(0, limitAt), new Point(ActualWidth, limitAt));
        var says = Words($"{top} capas como mucho", 11.5, "WarnBrush", false);
        // A la derecha si queda sitio; si no, en el hueco entre dos montones no cabría: encima de la raya.
        dc.DrawText(says, new Point(ActualWidth - says.Width - 2, x + says.Width < ActualWidth ? limitAt + 3 : limitAt - says.Height - 1));
    }

    /// <summary>Las prendas del montón; las de una misma talla, juntas si no caben sueltas.</summary>
    private static IEnumerable<(string Size, int Model, double LengthMm)> Grouped(ClothPile p, double per)
    {
        if (p.Garments.All(g => g.LengthMm * per >= 26)) return p.Garments;
        return p.Garments.GroupBy(g => (g.Size, g.Model)).Select(g => (g.Count() > 1 ? $"{g.Key.Size} × {g.Count()}" : g.Key.Size, g.Key.Model, g.Sum(x => x.LengthMm)));
    }

    private int At(Point where) => Array.FindIndex(places, r => r.Contains(where));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = At(e.GetPosition(this)) < 0 ? null : Cursors.Hand;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (At(e.GetPosition(this)) is >= 0 and var i) Picked?.Invoke(i);
    }
}
