using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// Partir una pieza de la marcada (0.43), como en AccuMark: por qué lado se mide, cuánto (medida o tanto por ciento) y la costura que se añade a cada
/// parte. También haciendo clic en el dibujo.
/// </summary>
internal sealed class MarkerSplitWindow : Window
{
    private enum Side { Left, Right, Bottom, Top }

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private readonly Placement placement;
    private readonly Func<bool, double, double, bool> split;
    private readonly Vec2 size;
    private readonly TextBlock message = Message();
    private readonly TextBox at = Box("50 %", 90), seam;
    private readonly SplitPicture picture;
    private Side side = Side.Left;

    public MarkerSplitWindow(PatternDocument doc, Placement placement, double seamMm, Func<bool, double, double, bool> split)
    {
        (this.placement, this.split) = (placement with { TiltDeg = 0, Offset = Vec2.Zero }, split);
        size = MarkerGeometry.SizeOf(doc, placement);
        Setup(this, $"Partir {doc.ForMarkers.PieceOf(placement.Instance.PieceId).Name}", 520);
        seam = Box(Units.Format(seamMm), 90);
        picture = new SplitPicture(MarkerGeometry.PlacedShape(doc, doc.Marker with { Settings = null, Limits = new Dictionary<int, PieceLimits>() }, this.placement), MarkerBook.ColorOf(placement.Instance)) { Height = 210 };
        picture.Picked += v =>
        {
            var from = side switch { Side.Left => v.X, Side.Right => size.X - v.X, Side.Bottom => v.Y, _ => size.Y - v.Y };
            at.Text = Units.Format(Math.Round(from));
        };
        var sides = new UniformGrid { Rows = 1 };
        foreach (var (text, value) in new[] { ("Izquierda", Side.Left), ("Derecha", Side.Right), ("Abajo", Side.Bottom), ("Arriba", Side.Top) })
        {
            var choice = PlotWindow.Picked(text, null, null);
            choice.IsChecked = value == side;
            choice.Checked += (_, _) =>
            {
                side = value;
                Refresh();
            };
            sides.Children.Add(choice);
        }
        at.TextChanged += (_, _) => Refresh();
        seam.TextChanged += (_, _) => Refresh();
        var ok = PrimaryBtn("Partir", () =>
        {
            if (Apply()) Close();
        });
        var cancel = Btn("Cancelar", Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        Content = new Border
        {
            Padding = new Thickness(20, 16, 20, 16),
            Child = new StackPanel
            {
                Children =
                {
                    new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = picture },
                    Hint("Haz clic en el dibujo por donde quieras partirla, o escribe la medida."),
                    new Border { Height = 10 },
                    Caption("Medir desde"),
                    sides,
                    new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { Field($"A qué distancia ({Units.Symbol} o %)", at, 170), Field($"Costura en cada parte ({Units.Symbol})", seam, 190) } },
                    message,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0), Children = { ok, cancel } },
                },
            },
        };
        Refresh();
    }

    internal string Says => message.Text;

    internal void Type(string distance, string seamText) => (at.Text, seam.Text) = (distance, seamText);

    private bool Across => side is Side.Left or Side.Right;

    /// <summary>Lo escrito, medido desde ese lado tal como se ve la pieza en la tela.</summary>
    private (double Seen, double Seam)? Read(out string? error)
    {
        error = null;
        var length = Across ? size.X : size.Y;
        var text = at.Text.Trim();
        double from;
        if (text.EndsWith('%'))
        {
            if (!double.TryParse(text.TrimEnd('%').Trim().Replace('.', ','), NumberStyles.Float, Es, out var part) || part <= 0 || part >= 100)
            {
                error = "El tanto por ciento va entre 1 y 99.";
                return null;
            }
            from = length * part / 100;
        }
        else if (!Units.TryParse(text, out from))
        {
            error = "Escribe la distancia, por ejemplo 12 o 40 %.";
            return null;
        }
        if (!Units.TryParse(seam.Text, out var width) || width < 0)
        {
            error = "La costura tiene que ser un número.";
            return null;
        }
        if (from < 5 || from > length - 5)
        {
            error = $"Por ahí la pieza mide {Units.Format(length)} {Units.Symbol}: la medida tiene que dejar algo a los dos lados.";
            return null;
        }
        return (side is Side.Left or Side.Bottom ? from : length - from, width);
    }

    private void Refresh()
    {
        if (picture is null) return;
        var read = Read(out var error);
        Note(message, error ?? "", error: true);
        picture.Show(Across, read?.Seen, read?.Seam ?? 0);
    }

    internal bool Apply()
    {
        if (Read(out var error) is not { } read)
        {
            Note(message, error ?? "", error: true);
            return false;
        }
        var (seen, width) = read;
        // De como se ve en la tela a como es la pieza: girada o volteada, se mide desde el otro lado.
        var turned = Across ? placement.Rotated180 : placement.Rotated180 != placement.Flipped;
        return split(Across, turned ? (Across ? size.X : size.Y) - seen : seen, width);
    }
}

/// <summary>La pieza que se va a partir, con la línea del corte y la costura de cada lado. Un clic dice por dónde.</summary>
internal sealed class SplitPicture : FrameworkElement
{
    private readonly IReadOnlyList<Vec2> shape;
    private readonly int sizeIndex;
    private readonly Vec2 size;
    private (bool Across, double? At, double Seam) cut;

    public SplitPicture(IReadOnlyList<Vec2> shape, int sizeIndex)
    {
        (this.shape, this.sizeIndex) = (shape, sizeIndex);
        size = new Vec2(shape.Max(v => v.X), shape.Max(v => v.Y));
        Cursor = Cursors.Cross;
    }

    public event Action<Vec2>? Picked;

    public void Show(bool across, double? at, double seam)
    {
        cut = (across, at, seam);
        InvalidateVisual();
    }

    private (double Scale, double Left, double Bottom) Fit()
    {
        var k = Math.Min((ActualWidth - 32) / size.X, (ActualHeight - 32) / size.Y);
        return (k, (ActualWidth - size.X * k) / 2, (ActualHeight + size.Y * k) / 2);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var (k, left, bottom) = Fit();
        var p = e.GetPosition(this);
        Picked?.Invoke(new Vec2((p.X - left) / k, (bottom - p.Y) / k));
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (ActualWidth < 60 || ActualHeight < 60) return;
        var (k, left, bottom) = Fit();
        MarkerPicture.Draw(dc, [(shape, sizeIndex)], new Rect(left, bottom - size.Y * k, size.X * k, size.Y * k), 1.4);
        if (cut.At is not double at) return;
        var accent = new Pen(Res("AccentBrush"), 2);
        var seam = new Pen(Res("AccentBrush"), 1) { DashStyle = new DashStyle([5, 3], 0) };
        foreach (var (d, pen) in new[] { (at, accent), (at - cut.Seam, seam), (at + cut.Seam, seam) })
        {
            if (pen == seam && cut.Seam <= 0) continue;
            if (cut.Across) dc.DrawLine(pen, new Point(left + d * k, bottom - size.Y * k - 10), new Point(left + d * k, bottom + 10));
            else dc.DrawLine(pen, new Point(left - 10, bottom - d * k), new Point(left + size.X * k + 10, bottom - d * k));
        }
    }
}
