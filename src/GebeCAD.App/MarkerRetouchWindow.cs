using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// «Retocar» (0.51): un arreglo («Largo», «Cintura»…) hecho solo a las piezas elegidas de la marcada. Se ve la pieza como era y como queda. El patrón no
/// cambia. Es el «Dynamic Alter» de AccuMark.
/// </summary>
internal sealed class MarkerRetouchWindow : Window
{
    private readonly PatternDocument doc;
    private readonly Marker marker;
    private readonly IReadOnlyList<int> chosen;
    private readonly Func<IReadOnlyDictionary<string, double>, string?> apply;
    private readonly TextBlock message = Message();
    private readonly RetouchPicture picture;
    private readonly List<(string Name, TextBox Box)> boxes = [];

    public MarkerRetouchWindow(PatternDocument doc, IReadOnlyList<int> chosen, IReadOnlyList<string> names, Func<IReadOnlyDictionary<string, double>, string?> apply)
    {
        (this.doc, marker, this.chosen, this.apply) = (doc, doc.Marker, chosen, apply);
        var first = marker.Placements[chosen[0]];
        var piece = doc.ForMarkers.PieceOf(first.Instance.PieceId).Name;
        Setup(this, chosen.Count == 1 ? $"Retocar {piece}, talla {doc.ForMarkers.SizeName(first.Instance)}" : $"Retocar {chosen.Count} piezas", 500);
        picture = new RetouchPicture(Shape(null), MarkerBook.ColorOf(first.Instance)) { Height = 210, Margin = new Thickness(4) };
        var table = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } } };
        foreach (var name in names)
        {
            var now = first.Retouch?.Amounts.GetValueOrDefault(name) ?? 0;
            var box = Box(now == 0 ? "" : Units.Format(now), 90);
            box.TextAlignment = TextAlignment.Right;
            box.Margin = new Thickness(0, 0, 0, 6);
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            box.TextChanged += (_, _) => Refresh();
            var row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = $"{name} ({Units.Symbol})", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(label, row);
            Grid.SetRow(box, row);
            Grid.SetColumn(box, 1);
            table.Children.Add(label);
            table.Children.Add(box);
            boxes.Add((name, box));
        }
        var ok = PrimaryBtn("Retocar", () =>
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
                    Card(picture), table,
                    Hint((chosen.Count == 1 ? "Solo cambia esta pieza de la marcada" : "Solo cambian estas piezas de la marcada") + "; el patrón y las demás siguen igual. Con un número negativo mengua, y vacío vuelve a como era."),
                    new Border { Height = 10 }, message,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0), Children = { ok, cancel } },
                },
            },
        };
        Refresh();
    }

    internal string Says => message.Text;

    internal void Type(int index, string text) => boxes[index].Box.Text = text;

    /// <summary>La primera pieza, tal como entra en la tela, con esos arreglos.</summary>
    private IReadOnlyList<Vec2> Shape(PieceRetouch? with) =>
        MarkerGeometry.PlacedShape(doc, marker with { Settings = null, Limits = new Dictionary<int, PieceLimits>() }, new Placement(marker.Placements[chosen[0]].Instance.Whole, Vec2.Zero, false, false) { Retouch = with });

    private (Dictionary<string, double> Amounts, string? Error) Read()
    {
        var amounts = new Dictionary<string, double>();
        string? error = null;
        foreach (var (name, box) in boxes)
        {
            if (box.Text.Trim().Length == 0) amounts[name] = 0;
            else if (Units.TryParse(box.Text, out var mm)) amounts[name] = mm;
            else error ??= $"«{name}» tiene que ser un número, por ejemplo 2 o −1,5.";
        }
        return (amounts, error);
    }

    private void Refresh()
    {
        if (picture is null) return;
        var (amounts, error) = Read();
        Note(message, error ?? "", error: true);
        if (error is not null) return;
        var used = amounts.Where(a => a.Value != 0).ToDictionary(a => a.Key, a => a.Value);
        picture.Show(used.Count == 0 ? null : Shape(new PieceRetouch(used)));
    }

    internal bool Apply()
    {
        var (amounts, error) = Read();
        error ??= apply(amounts);
        Note(message, error ?? "", error: true);
        return error is null;
    }
}

/// <summary>La pieza como era, a trazos, y como queda.</summary>
internal sealed class RetouchPicture(IReadOnlyList<Vec2> before, int color) : FrameworkElement
{
    private IReadOnlyList<Vec2>? after;

    public void Show(IReadOnlyList<Vec2>? now)
    {
        after = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 60 || ActualHeight < 60) return;
        var all = after is null ? before : [.. before, .. after];
        var (min, max) = (new Vec2(all.Min(v => v.X), all.Min(v => v.Y)), new Vec2(all.Max(v => v.X), all.Max(v => v.Y)));
        var k = Math.Min((ActualWidth - 20) / (max.X - min.X), (ActualHeight - 20) / (max.Y - min.Y));
        Point At(Vec2 v) => new(ActualWidth / 2 + (v.X - (min.X + max.X) / 2) * k, ActualHeight / 2 - (v.Y - (min.Y + max.Y) / 2) * k);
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
        dc.DrawGeometry(MarkerSurface.SizeBrush(color), new Pen(Res("IconBrush"), 1.4), Path(after ?? before));
        if (after is not null) dc.DrawGeometry(null, new Pen(Res("AccentBrush"), 1.4) { DashStyle = new DashStyle([5, 3], 0) }, Path(before));
    }
}
