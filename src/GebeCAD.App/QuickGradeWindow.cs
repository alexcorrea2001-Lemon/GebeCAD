using System.Globalization;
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
/// «Escalado rápido» (0.46): la pieza entera crece en proporción. Se escribe cuánto gana de ancho y de alto en cada talla y se ve al momento, con todas
/// las tallas superpuestas y lo que mide cada una.
/// </summary>
internal sealed class QuickGradeWindow : Window
{
    private readonly PatternDocument doc;
    private readonly Func<ICommand, string?> run;
    private readonly HashSet<int> chosen;
    private readonly NestPicture picture = new() { Air = 26, MinHeight = 160 };
    private readonly TextBlock title = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Res("TextBrush") };
    private readonly TextBlock message = Message();
    private readonly WrapPanel pieces = new();
    private readonly AnchorPicker anchor;
    private readonly TextBox[] same = new TextBox[2];
    private readonly TextBox[][] steps = [[], []];
    private readonly TextBlock[][] results = [[], []];
    private readonly Button apply;
    private int current;
    private bool percent, filling = true;

    public QuickGradeWindow(PatternDocument doc, IReadOnlyList<int> selected, Func<ICommand, string?> run)
    {
        (this.doc, this.run) = (doc, run);
        var all = doc.PiecesOnTable.Select(p => p.Id).ToArray();
        chosen = [.. selected.Where(all.Contains)];
        if (chosen.Count == 0) chosen.Add(all[0]);
        current = chosen.First();
        Setup(this, "Escalado rápido", Math.Min(1080, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (860, 540);
        Height = Math.Min(740, SystemParameters.WorkArea.Height - 40);
        anchor = new AnchorPicker(new Vec2(0.5, 0.5), Refresh);

        apply = PrimaryBtn("Escalar", () =>
        {
            if (Apply()) Close();
        });
        var cancel = Btn("Cancelar", Close);
        (cancel.IsCancel, cancel.Margin) = (true, new Thickness(0));

        // A la izquierda, qué piezas, en qué se escribe y qué sitio se queda quieto.
        var units = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (text, value) in new[] { (Units.Symbol == "cm" ? "Centímetros" : $"Medida ({Units.Symbol})", false), ("Tanto por ciento", true) })
        {
            var b = new RadioButton { Style = (Style)Application.Current.FindResource("PlotChip"), GroupName = "medida", Content = text, IsChecked = value == percent, Padding = new Thickness(12, 6, 12, 6) };
            b.Checked += (_, _) =>
            {
                percent = value;
                Refresh();
            };
            units.Children.Add(b);
        }
        var left = new StackPanel
        {
            Margin = new Thickness(24, 20, 20, 16),
            Children =
            {
                Sub("Piezas"), Muted("Todas las que elijas crecen lo mismo."), pieces,
                Gap(), Sub("Se escribe en"), units, Muted("El tanto por ciento es de lo que mide cada pieza en la talla base."),
                Gap(), Sub("No se mueve"), Muted("La pieza crece hacia fuera desde aquí."), anchor,
            },
        };
        BuildPieces(all);

        // A la derecha, el dibujo y debajo las cuentas de cada talla.
        var sheet = new DockPanel { Margin = new Thickness(26, 18, 26, 12) };
        var legend = NestPicture.Legend(doc.Sizes);
        legend.Margin = new Thickness(0, 6, 0, 0);
        var head = new StackPanel { Children = { title, legend } };
        DockPanel.SetDock(head, Dock.Top);
        var table = Table();
        DockPanel.SetDock(table, Dock.Bottom);
        sheet.Children.Add(head);
        sheet.Children.Add(table);
        sheet.Children.Add(picture);

        var foot = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { apply, cancel } };
        DockPanel.SetDock(buttons, Dock.Right);
        foot.Children.Add(buttons);
        (message.Margin, message.VerticalAlignment) = (new Thickness(0, 0, 12, 0), VerticalAlignment.Center);
        foot.Children.Add(message);
        var bottom = new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 10, 22, 12), Child = foot };
        DockPanel.SetDock(bottom, Dock.Bottom);
        var side = new ScrollViewer { Width = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = left };
        DockPanel.SetDock(side, Dock.Left);
        Content = new DockPanel { Children = { bottom, side, new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1, 0, 0, 0), Child = sheet } } };
        filling = false;
        Refresh();
        Loaded += (_, _) =>
        {
            same[0].Focus();
            same[0].SelectAll();
        };
    }

    private static TextBlock Sub(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush"), Margin = new Thickness(0, 0, 0, 4) };

    private static TextBlock Muted(string text) => new() { Text = text, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };

    private static Border Gap() => new() { Height = 16 };

    private void BuildPieces(int[] all)
    {
        foreach (var id in all)
        {
            var piece = doc.FindPiece(id)!;
            var look = new NestPicture { Width = 58, Height = 58, Air = 5 };
            look.Show(NestPicture.OnlyBase(doc, id), 0);
            var words = new StackPanel { Children = { look, new TextBlock { Text = piece.Name, FontSize = 11.5, MaxWidth = 70, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center } } };
            var chip = new ToggleButton { Style = (Style)Application.Current.FindResource("PlotChip"), Content = words, IsChecked = chosen.Contains(id), Padding = new Thickness(5, 4, 5, 5), ToolTip = piece.Name };
            System.Windows.Automation.AutomationProperties.SetName(chip, piece.Name);
            chip.Click += (_, _) =>
            {
                if (chip.IsChecked == true) (_, current) = (chosen.Add(id), id);
                else if (chosen.Remove(id) && current == id && chosen.Count > 0) current = chosen.First();
                Refresh();
            };
            pieces.Children.Add(chip);
        }
    }

    /// <summary>Arriba, lo que mide cada talla; debajo, entre talla y talla, lo que crece.</summary>
    private Border Table()
    {
        var sizes = doc.Sizes;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        for (var i = 0; i < 2 * sizes.Count - 1; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(i % 2 == 0 ? 50 : 52) });
        for (var i = 0; i < 3; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void Put(UIElement e, int row, int column)
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            grid.Children.Add(e);
        }
        Put(new TextBlock { Text = "Crece\npor talla", FontSize = 12, Foreground = Res("MutedTextBrush"), TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 10, 4) }, 0, 1);
        for (var k = 0; k < sizes.Count; k++)
        {
            var name = new TextBlock { Text = sizes.Names[k], FontSize = 13, FontWeight = k == sizes.BaseIndex ? FontWeights.Bold : FontWeights.SemiBold, Foreground = Res("TextBrush"), TextTrimming = TextTrimming.CharacterEllipsis };
            var cell = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6), Background = System.Windows.Media.Brushes.Transparent, Children = { NestPicture.Swatch(k, sizes.BaseIndex), new Border { Width = 5 }, name } };
            var size = k;
            cell.MouseEnter += (_, _) => picture.Highlighted = size;
            cell.MouseLeave += (_, _) => picture.Highlighted = -1;
            Put(cell, 0, 2 + 2 * k);
        }
        foreach (var row in new[] { 0, 1 })
        {
            var what = row == 0 ? "Ancho" : "Alto";
            Put(new TextBlock { Text = what, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Res("TextBrush") }, row + 1, 0);
            var all = same[row] = Box("", 66);
            (all.TextAlignment, all.HorizontalAlignment, all.Margin) = (TextAlignment.Center, HorizontalAlignment.Center, new Thickness(0, 3, 10, 3));
            System.Windows.Automation.AutomationProperties.SetName(all, $"{what}: lo mismo en cada talla");
            steps[row] = new TextBox[sizes.StepCount];
            results[row] = new TextBlock[sizes.Count];
            for (var k = 0; k < sizes.Count; k++)
            {
                results[row][k] = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, FontWeight = k == sizes.BaseIndex ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Res("TextBrush") };
                Put(results[row][k], row + 1, 2 + 2 * k);
                if (k == sizes.StepCount) break;
                var box = steps[row][k] = Box("", 46);
                (box.TextAlignment, box.HorizontalAlignment, box.FontSize, box.Margin) = (TextAlignment.Center, HorizontalAlignment.Center, 12, new Thickness(0, 3, 0, 3));
                System.Windows.Automation.AutomationProperties.SetName(box, $"{what}: de la {sizes.Names[k]} a la {sizes.Names[k + 1]}");
                box.TextChanged += (_, _) =>
                {
                    if (filling) return;
                    // Con saltos distintos, el de «igual» se vacía.
                    filling = true;
                    all.Text = steps[row].All(b => b.Text.Trim() == steps[row][0].Text.Trim()) ? steps[row][0].Text : "";
                    filling = false;
                    Refresh();
                };
                Put(box, row + 1, 3 + 2 * k);
            }
            all.TextChanged += (_, _) =>
            {
                if (filling) return;
                filling = true;
                foreach (var b in steps[row]) b.Text = all.Text;
                filling = false;
                Refresh();
            };
            Put(all, row + 1, 1);
        }
        var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new Border { Padding = new Thickness(0, 0, 0, 12), Child = grid } };
        return new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 0), Child = scroll };
    }

    // ---------- Para la prueba de humo ----------

    internal TextBox[] SameBoxes => same;
    internal TextBox[][] StepBoxes => steps;
    internal string Says => message.Text;
    internal string Result(int row, int size) => results[row][size].Text;
    internal void Choose(Vec2 at) => anchor.Choose(at);

    // ---------- Las cuentas ----------

    /// <summary>Lo escrito en esa fila, un crecimiento por salto (mm, o tanto por ciento). Vacío es nada.</summary>
    private double[] Growth(int row) => [.. steps[row].Select((box, k) =>
    {
        var text = box.Text.Trim();
        if (text.Length == 0) return 0;
        if (percent ? double.TryParse(text.TrimEnd('%', ' ').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) : Units.TryParse(text, out value)) return value;
        throw new ArgumentException($"{(row == 0 ? "Ancho" : "Alto")}, de la {doc.Sizes.Names[k]} a la {doc.Sizes.Names[k + 1]}: «{text}» no es un número.");
    })];

    private void Refresh()
    {
        if (filling) return;
        var piece = doc.FindPiece(current)!;
        title.Text = chosen.Count > 1 ? $"{piece.Name} y {chosen.Count - 1} más" : piece.Name;
        apply.IsEnabled = false;
        try
        {
            var (w, h) = (Growth(0), Growth(1));
            var measures = QuickGrade.Sizes(doc, current, w, h, percent);
            for (var k = 0; k < measures.Count; k++) (results[0][k].Text, results[1][k].Text) = (Cm(measures[k].X), Cm(measures[k].Y));
            if (chosen.Count == 0) throw new ArgumentException("Elige al menos una pieza.");
            if (w.Concat(h).All(v => v == 0))
            {
                picture.Show(NestPicture.OnlyBase(doc, current), 0, Still());
                Note(message, "");
                return;
            }
            var copy = doc.CloneForPreview();
            QuickGrade.Make(copy, [.. chosen], w, h, percent, anchor.Value).Do(copy);
            picture.Show(NestPicture.Of(copy, current), doc.Sizes.BaseIndex, Still());
            var had = chosen.Count(id => doc.FindPiece(id)!.Edges.SelectMany(e => doc.FindLine(e.LineId)!.PointIds).Any(p => doc.FindPoint(p)!.Grade is not null));
            Note(message, had == 0 ? "" : had == 1 ? "Sustituye al escalado que ya tenía." : $"Sustituye al escalado que ya tenían {had} piezas.");
            apply.IsEnabled = true;
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
    }

    private Vec2 Still()
    {
        var sew = doc.Whole.PieceSewLine(doc.Whole.FindPiece(current)!);
        var (min, max) = (new Vec2(sew.Min(p => p.X), sew.Min(p => p.Y)), new Vec2(sew.Max(p => p.X), sew.Max(p => p.Y)));
        return new Vec2(min.X + (max.X - min.X) * anchor.Value.X, min.Y + (max.Y - min.Y) * anchor.Value.Y);
    }

    private static string Cm(double mm) => Units.Format(mm);

    internal bool Apply()
    {
        try
        {
            if (run(QuickGrade.Make(doc, [.. chosen], Growth(0), Growth(1), percent, anchor.Value)) is not { } error) return true;
            Note(message, error, error: true);
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
        return false;
    }
}
