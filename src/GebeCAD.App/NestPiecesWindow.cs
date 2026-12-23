using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// «Juntar tallas» (0.46): la misma pieza, dibujada una vez por talla, se convierte en una sola escalada. Arriba, una ficha por talla con el dibujo de su
/// pieza (se proponen solas); a la derecha, cómo queda con todas superpuestas.
/// </summary>
internal sealed class NestPiecesWindow : Window
{
    private readonly PatternDocument doc;
    private readonly Func<ICommand, string?> run;
    private readonly int[] all;
    private readonly Dictionary<int, int> parts = [];
    private readonly NestPicture picture = new() { Air = 26, MinHeight = 200 };
    private readonly WrapPanel cards = new();
    private readonly TextBlock title = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Res("TextBrush") };
    private readonly TextBlock says = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock message = Message();
    private readonly CheckBox remove = new() { Content = new TextBlock { Text = "Quitar las piezas sueltas al terminar", TextWrapping = TextWrapping.Wrap }, IsChecked = true, Margin = new Thickness(0, 14, 0, 0) };
    private readonly AnchorPicker anchor;
    private readonly Button apply;
    private readonly Popup popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private int main;

    public NestPiecesWindow(PatternDocument doc, int? selected, Func<ICommand, string?> run)
    {
        (this.doc, this.run) = (doc, run);
        all = [.. doc.PiecesOnTable.Select(p => p.Id)];
        // Sin pieza elegida, la que más tallas sueltas parece tener.
        main = selected is int id && all.Contains(id) ? id : all.Take(40).MaxBy(p => NestPieces.Suggest(doc, p).Count);
        Setup(this, "Juntar tallas", Math.Min(1080, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (860, 540);
        Height = Math.Min(740, SystemParameters.WorkArea.Height - 40);
        anchor = new AnchorPicker(new Vec2(0.5, 0.5), Refresh);

        apply = PrimaryBtn("Juntar", () =>
        {
            if (Apply()) Close();
        });
        var cancel = Btn("Cancelar", Close);
        (cancel.IsCancel, cancel.Margin) = (true, new Thickness(0));

        var left = new StackPanel
        {
            Margin = new Thickness(24, 20, 14, 16),
            Children =
            {
                Sub("Una pieza por talla"), Muted("Haz clic en una ficha para cambiar su pieza. Las tallas que dejes vacías se calculan con las que tengas."), cards,
                new Border { Height = 14 }, Sub("Se apilan por"), Muted("Es el sitio que no se mueve entre tallas. No cambia la forma de ninguna."), anchor, remove,
            },
        };
        var sheet = new DockPanel { Margin = new Thickness(26, 18, 26, 14) };
        var legend = NestPicture.Legend(doc.Sizes);
        legend.Margin = new Thickness(0, 6, 0, 0);
        var head = new StackPanel { Children = { title, legend, says } };
        DockPanel.SetDock(head, Dock.Top);
        sheet.Children.Add(head);
        sheet.Children.Add(picture);

        var foot = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { apply, cancel } };
        DockPanel.SetDock(buttons, Dock.Right);
        foot.Children.Add(buttons);
        (message.Margin, message.VerticalAlignment) = (new Thickness(0, 0, 12, 0), VerticalAlignment.Center);
        foot.Children.Add(message);
        var bottom = new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 10, 22, 12), Child = foot };
        DockPanel.SetDock(bottom, Dock.Bottom);
        var columns = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(460) }, new ColumnDefinition { MinWidth = 340 } } };
        var side = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1, 0, 0, 0), Child = sheet };
        Grid.SetColumn(side, 1);
        columns.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = left });
        columns.Children.Add(side);
        Content = new DockPanel { Children = { bottom, columns } };
        Propose();
    }

    private static TextBlock Sub(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush"), Margin = new Thickness(0, 0, 0, 4) };

    private static TextBlock Muted(string text) => new() { Text = text, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };

    private void Propose()
    {
        parts.Clear();
        foreach (var p in NestPieces.Suggest(doc, main)) parts[p.Size] = p.PieceId;
        Build();
    }

    // ---------- Para la prueba de humo ----------

    internal IReadOnlyDictionary<int, int> Parts => parts;
    internal string Says => says.Text;

    internal void Put(int size, int? piece)
    {
        if (piece is int id)
        {
            foreach (var other in parts.Where(p => p.Value == id).Select(p => p.Key).ToArray()) parts.Remove(other);
            parts[size] = id;
        }
        else parts.Remove(size);
        Build();
    }

    // ---------- Las fichas ----------

    private void Build()
    {
        cards.Children.Clear();
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var size = k;
            var isBase = k == doc.Sizes.BaseIndex;
            var piece = isBase ? main : parts.TryGetValue(k, out var id) ? id : (int?)null;
            var name = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
                Children = { NestPicture.Swatch(k, doc.Sizes.BaseIndex), new TextBlock { Text = isBase ? $"{doc.Sizes.Names[k]} base" : doc.Sizes.Names[k], FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(6, 0, 0, 0) } },
            };
            var body = new StackPanel { Width = 92, Children = { name, Look(piece, 92, 84), Named(piece is int p ? doc.FindPiece(p)!.Name : "Elegir…", 92) } };
            var card = new ToggleButton { Style = (Style)Application.Current.FindResource("PlotChip"), Content = body, IsChecked = piece is not null, Padding = new Thickness(4, 7, 4, 7), Margin = new Thickness(0, 0, 8, 8), ToolTip = isBase ? "La pieza de la talla base: sobre ella se montan las demás" : $"Elegir la pieza de la talla {doc.Sizes.Names[k]}" };
            System.Windows.Automation.AutomationProperties.SetName(card, $"Talla {doc.Sizes.Names[k]}");
            card.Click += (_, _) =>
            {
                card.IsChecked = piece is not null;
                Pick(card, size, isBase);
            };
            cards.Children.Add(card);
        }
        Refresh();
    }

    private NestPicture Look(int? piece, double width, double height)
    {
        var look = new NestPicture { Width = width, Height = height, Air = 7 };
        if (piece is int id) look.Show(NestPicture.OnlyBase(doc, id), 0);
        return look;
    }

    private static TextBlock Named(string text, double width) => new() { Text = text, FontSize = 11.5, MaxWidth = width, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center };

    /// <summary>Las piezas del patrón, con su dibujo, para elegir la de esa talla.</summary>
    private void Pick(UIElement at, int size, bool isBase)
    {
        var list = new WrapPanel { Width = 432, Margin = new Thickness(10, 10, 4, 4) };
        void Option(int? id)
        {
            var body = new StackPanel { Width = 84, Children = { Look(id, 84, 70), Named(id is int p ? doc.FindPiece(p)!.Name : "Ninguna", 84) } };
            var on = isBase ? id == main : id is int x ? parts.GetValueOrDefault(size, -1) == x : !parts.ContainsKey(size);
            var b = new ToggleButton { Style = (Style)Application.Current.FindResource("PlotChip"), Content = body, IsChecked = on, Padding = new Thickness(4, 5, 4, 5) };
            b.Click += (_, _) =>
            {
                popup.IsOpen = false;
                if (!isBase) Put(size, id);
                else if (id is int chosen && chosen != main)
                {
                    main = chosen;
                    Propose();
                }
                else Build();
            };
            list.Children.Add(b);
        }
        if (!isBase) Option(null);
        foreach (var id in all.Where(id => isBase || id != main)) Option(id);
        popup.Child = new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Child = new ScrollViewer { MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list },
        };
        popup.PlacementTarget = at;
        popup.IsOpen = true;
    }

    // ---------- Cómo queda ----------

    private NestPlan Plan(PatternDocument on) => NestPieces.Make(on, main, [.. parts.Select(p => new NestPart(p.Key, p.Value))], anchor.Value, remove.IsChecked == true);

    private void Refresh()
    {
        if (cards.Children.Count == 0) return;
        title.Text = doc.FindPiece(main)!.Name;
        Note(message, "");
        apply.IsEnabled = false;
        if (parts.Count == 0)
        {
            says.Text = "Haz clic en la ficha de otra talla y elige su pieza.";
            says.Foreground = Res("MutedTextBrush");
            picture.Show(NestPicture.OnlyBase(doc, main), 0);
            return;
        }
        try
        {
            var copy = doc.CloneForPreview();
            var plan = Plan(copy);
            plan.Command.Do(copy);
            var sew = doc.PieceSewLine(doc.FindPiece(main)!);
            var (min, max) = (new Vec2(sew.Min(p => p.X), sew.Min(p => p.Y)), new Vec2(sew.Max(p => p.X), sew.Max(p => p.Y)));
            picture.Show(NestPicture.Of(copy, main), doc.Sizes.BaseIndex, new Vec2(min.X + (max.X - min.X) * anchor.Value.X, min.Y + (max.Y - min.Y) * anchor.Value.Y));
            var empty = Enumerable.Range(0, doc.Sizes.Count).Where(k => k != doc.Sizes.BaseIndex && !parts.ContainsKey(k)).Select(k => doc.Sizes.Names[k]).ToArray();
            says.Text = plan.Warnings.Count > 0 ? string.Join("\n", plan.Warnings)
                : "Todas las tallas casan con su pieza." + (empty.Length == 0 ? "" : $" {(empty.Length == 1 ? "La" : "Las")} {string.Join(", ", empty)} {(empty.Length == 1 ? "se calcula" : "se calculan")} con las demás.");
            says.Foreground = Res(plan.Warnings.Count > 0 ? "WarnBrush" : "TealBrush");
            apply.IsEnabled = true;
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
    }

    internal bool Apply()
    {
        try
        {
            if (run(Plan(doc).Command) is not { } error) return true;
            Note(message, error, error: true);
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
        return false;
    }
}
