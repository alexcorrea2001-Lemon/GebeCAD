using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// «Hueco por lado» (0.51): cuánto se deja a cada lado de una pieza de la marcada, con las casillas alrededor de su dibujo. Puede ser solo sitio guardado o
/// cortarla así de grande, en bloque.
/// </summary>
internal sealed class MarkerSidesWindow : Window
{
    private readonly PatternDocument doc;
    private readonly Marker marker;
    private readonly Placement placement;
    private readonly Func<Marker, string?> apply;
    private readonly TextBlock message = Message();
    private readonly TextBox start, end, bottom, top;
    private readonly RadioButton keep, cut;
    private readonly SidesPicture picture;
    private readonly TextBlock says = Hint("");

    public MarkerSidesWindow(PatternDocument doc, Placement placement, Func<Marker, string?> apply)
    {
        (this.doc, marker, this.apply) = (doc, doc.Marker, apply);
        // Tal como entra en la tela: el hueco va con la pieza y gira con ella.
        this.placement = new Placement(placement.Instance.Whole, Vec2.Zero, false, false);
        var piece = doc.ForMarkers.PieceOf(placement.Instance.PieceId).Name;
        Setup(this, $"Hueco por lado: {piece}", 560);
        var now = marker.Limits.GetValueOrDefault(placement.Instance.PieceId)?.Sides ?? new SideGaps(0, 0, 0, 0, false);
        TextBox Side(double mm, string side)
        {
            var box = Box(mm == 0 ? "" : Units.Format(mm), 74);
            (box.TextAlignment, box.HorizontalAlignment, box.VerticalAlignment) = (TextAlignment.Center, HorizontalAlignment.Center, VerticalAlignment.Center);
            box.ToolTip = $"Hueco {side} ({Units.Symbol})";
            System.Windows.Automation.AutomationProperties.SetName(box, $"Hueco {side}");
            box.TextChanged += (_, _) => Refresh();
            return box;
        }
        (start, end, bottom, top) = (Side(now.Start, "a la izquierda"), Side(now.End, "a la derecha"), Side(now.Bottom, "abajo"), Side(now.Top, "arriba"));
        picture = new SidesPicture(MarkerGeometry.InstanceShape(doc, marker with { Limits = new Dictionary<int, PieceLimits>(), Settings = null }, this.placement.Instance), MarkerBook.ColorOf(placement.Instance)) { Height = 210, Margin = new Thickness(10) };
        var around = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } },
        };
        void Put(UIElement item, int row, int column)
        {
            Grid.SetRow(item, row);
            Grid.SetColumn(item, column);
            around.Children.Add(item);
        }
        Put(top, 0, 1);
        Put(start, 1, 0);
        Put(picture, 1, 1);
        Put(end, 1, 2);
        Put(bottom, 2, 1);
        (keep, cut) = (PlotWindow.Picked("Guardar el sitio", "IconSideGaps", "Se corta igual; las demás piezas no se le acercan"), PlotWindow.Picked("Cortarla así de grande", "IconCutPiece", "En bloque, para entretelarla o recortarla después"));
        (now.Cut ? cut : keep).IsChecked = true;
        cut.Checked += (_, _) => Refresh();
        keep.Checked += (_, _) => Refresh();

        var ok = PrimaryBtn("Guardar", () =>
        {
            if (Apply()) Close();
        });
        var none = Btn("Quitar el hueco", () => (start.Text, end.Text, bottom.Text, top.Text) = ("", "", "", ""));
        none.HorizontalAlignment = HorizontalAlignment.Left;
        var cancel = Btn("Cancelar", Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { ok, cancel } };
        DockPanel.SetDock(right, Dock.Right);
        Content = new Border
        {
            Padding = new Thickness(20, 16, 20, 16),
            Child = new StackPanel
            {
                Children =
                {
                    Card(around), new UniformGrid { Rows = 1, Children = { keep, cut } }, says, new Border { Height = 10 }, message,
                    new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { right, none } },
                },
            },
        };
        Refresh();
    }

    internal string Says => message.Text;

    /// <summary>Escribe los huecos (prueba de humo).</summary>
    internal void Type(string left, string right, string down, string up, bool block)
    {
        (start.Text, end.Text, bottom.Text, top.Text) = (left, right, down, up);
        (block ? cut : keep).IsChecked = true;
    }

    private (SideGaps? Sides, string? Error) Read()
    {
        string? error = null;
        double One(TextBox box, string side)
        {
            if (box.Text.Trim().Length == 0) return 0;
            if (Units.TryParse(box.Text, out var mm)) return mm;
            error ??= $"El hueco {side} tiene que ser un número, por ejemplo 1,5.";
            return 0;
        }
        var made = new SideGaps(One(start, "de la izquierda"), One(end, "de la derecha"), One(bottom, "de abajo"), One(top, "de arriba"), cut.IsChecked == true);
        error ??= new PieceLimits { Sides = made }.Validate();
        return (made, error);
    }

    private void Refresh()
    {
        if (picture is null || cut is null || keep is null) return;
        var (made, error) = Read();
        Note(message, error ?? "", error: true);
        says.Text = "Vale para esta pieza en todas sus tallas, y gira con ella. "
            + (cut.IsChecked == true ? "El contorno que se corta es el grande; el suyo se dibuja dentro." : "Al sacarla en el plotter, su contorno no cambia.");
        if (error is null) picture.Show(made!);
    }

    internal bool Apply()
    {
        var (made, error) = Read();
        if (error is null)
        {
            var id = placement.Instance.PieceId;
            var own = (marker.Limits.GetValueOrDefault(id) ?? new PieceLimits()) with { Sides = made!.IsNone ? null : made };
            var limits = new Dictionary<int, PieceLimits>(marker.Limits);
            if (own.IsDefault) limits.Remove(id);
            else limits[id] = own;
            error = apply(marker with { Limits = limits });
        }
        Note(message, error ?? "", error: true);
        return error is null;
    }
}

/// <summary>La pieza con el hueco de cada lado: a puntos si solo guarda el sitio, y en su color si se corta así.</summary>
internal sealed class SidesPicture(IReadOnlyList<Vec2> shape, int color) : FrameworkElement
{
    private SideGaps? sides;

    public void Show(SideGaps now)
    {
        sides = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 60 || ActualHeight < 60 || sides is null) return;
        var space = Polygon.Expanded(shape, sides.Start, sides.End, sides.Bottom, sides.Top);
        // Siempre se deja algo de aire, para que la pieza no baile al escribir.
        var size = new Vec2(shape.Max(v => v.X), shape.Max(v => v.Y));
        var air = Math.Max(Math.Max(sides.Start, sides.End), Math.Max(sides.Bottom, sides.Top));
        air = Math.Max(air, 0.08 * Math.Max(size.X, size.Y));
        var k = Math.Min(ActualWidth / (size.X + 2 * air), ActualHeight / (size.Y + 2 * air));
        Point At(Vec2 v) => new(ActualWidth / 2 + (v.X - size.X / 2) * k, ActualHeight / 2 - (v.Y - size.Y / 2) * k);
        StreamGeometry Path(IReadOnlyList<Vec2> points)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(At(points[0]), true, true);
                ctx.PolyLineTo([.. points.Skip(1).Select(At)], true, false);
            }
            g.Freeze();
            return g;
        }
        var ink = new Pen(Res("IconBrush"), 1.4);
        var dots = new Pen(Res("AccentBrush"), 1.6) { DashStyle = new DashStyle([1, 2.5], 0), DashCap = PenLineCap.Round };
        var fill = MarkerSurface.SizeBrush(color);
        if (sides.Cut)
        {
            dc.DrawGeometry(fill, ink, Path(space));
            dc.DrawGeometry(null, new Pen(Res("IconBrush"), 1) { DashStyle = new DashStyle([5, 3], 0) }, Path(shape));
        }
        else
        {
            if (!sides.IsNone) dc.DrawGeometry(Res("AccentSoftBrush"), dots, Path(space));
            dc.DrawGeometry(fill, ink, Path(shape));
        }
    }
}
