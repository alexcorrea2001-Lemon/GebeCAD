using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>La pieza de ahora encima de como estaba (0.48): lo de antes, a rayas naranjas; lo de ahora, relleno. Donde más se separan, una diana.</summary>
internal sealed class ComparePicture : FrameworkElement
{
    private PieceChanges? changes;
    private IReadOnlyList<Vec2> now = [];
    private IReadOnlyList<(int Number, IReadOnlyList<Vec2> Path)> lines = [];
    private IReadOnlyList<Vec2> notches = [];
    private int highlighted = -1;

    public static readonly Brush Before = new SolidColorBrush(Color.FromRgb(0xE0, 0x6C, 0x3C));

    static ComparePicture() => Before.Freeze();

    /// <summary>Línea que se resalta (al pasar por su fila), o -1.</summary>
    public int Highlighted
    {
        set
        {
            if (highlighted == value) return;
            highlighted = value;
            InvalidateVisual();
        }
    }

    public void Show(PatternDocument doc, PieceEntity piece, PieceChanges result)
    {
        changes = result;
        now = doc.PieceSewLine(piece);
        lines = [.. result.Lines.Select((l, i) => (Number: i + 1, l.LineId)).Where(l => l.LineId is not null).Select(l => (l.Number, doc.LinePolyline(doc.FindLine(l.LineId!.Value)!)))];
        notches = [.. piece.Notches.Where(n => piece.UsesLine(n.LineId)).Select(n => Polyline.AtDistance(doc.LinePolyline(doc.FindLine(n.LineId)!), doc.NotchPosition(n)).Point)];
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double air = 34;
        if (changes is not { } c || now.Count == 0 || ActualWidth < 100 || ActualHeight < 100) return;
        Vec2[] all = [.. now, .. c.Old];
        var (min, max) = (new Vec2(all.Min(p => p.X), all.Min(p => p.Y)), new Vec2(all.Max(p => p.X), all.Max(p => p.Y)));
        var k = Math.Min((ActualWidth - 2 * air) / Math.Max(max.X - min.X, 1), (ActualHeight - 2 * air) / Math.Max(max.Y - min.Y, 1));
        var (left, bottom) = ((ActualWidth - (max.X - min.X) * k) / 2, (ActualHeight + (max.Y - min.Y) * k) / 2);
        Point At(Vec2 v) => new(left + (v.X - min.X) * k, bottom - (v.Y - min.Y) * k);
        void Path(IReadOnlyList<Vec2> shape, bool closed, Pen? pen, Brush? fill)
        {
            if (shape.Count < 2) return;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(At(shape[0]), fill is not null, closed);
                ctx.PolyLineTo([.. shape.Skip(1).Select(At)], true, true);
            }
            g.Freeze();
            dc.DrawGeometry(fill, pen, g);
        }
        var solid = new Pen(Res("TextBrush"), 1.8) { LineJoin = PenLineJoin.Round };
        var old = new Pen(Before, 2) { DashStyle = new DashStyle([4, 3], 0), LineJoin = PenLineJoin.Round };
        Path(now, true, solid, Res("SegmentBackBrush"));
        foreach (var (number, path) in lines)
        {
            if (c.Lines[number - 1].Inside) Path(path, false, new Pen(Res("TextBrush"), 1.1), null);
            if (number - 1 == highlighted) Path(path, false, new Pen(Res("AccentBrush"), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, null);
        }
        Path(c.Old, true, old, null);
        foreach (var path in c.OldInside) Path(path, false, new Pen(Before, 1.2) { DashStyle = new DashStyle([4, 3], 0) }, null);
        foreach (var n in notches) dc.DrawEllipse(Res("TextBrush"), null, At(n), 3, 3);
        foreach (var n in c.OldNotches) dc.DrawEllipse(null, new Pen(Before, 1.6), At(n), 5, 5);

        // El número de cada línea, por fuera de ella.
        var middle = Polygon.Centroid([.. now]);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var (number, path) in lines)
        {
            var (p, t) = Polyline.AtDistance(path, Polyline.Length(path) / 2);
            var side = new Vec2(-t.Y, t.X);
            if (!c.Lines[number - 1].Inside && side.X * (p.X - middle.X) + side.Y * (p.Y - middle.Y) < 0) side *= -1;
            var at = At(p) + new Vector(side.X, -side.Y) * 17;
            var on = number - 1 == highlighted;
            var text = new FormattedText(number.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface((FontFamily)Application.Current.FindResource("UiFont"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 11.5, on ? Res("CardBrush") : Res("MutedTextBrush"), dpi);
            dc.DrawEllipse(on ? Res("AccentBrush") : Res("CardBrush"), new Pen(on ? Res("AccentBrush") : Res("CardBorderBrush"), 1), at, 10, 10);
            dc.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));
        }
        if (c.Furthest > 0.05)
        {
            var spot = At(c.FurthestAt);
            dc.DrawEllipse(null, new Pen(Res("AccentBrush"), 2.2), spot, 9, 9);
            dc.DrawEllipse(Res("AccentBrush"), null, spot, 2.4, 2.4);
        }
    }
}

/// <summary>«Comparar con antes» (0.48): la pieza de ahora encima de como estaba al guardarla, y lo que ha cambiado cada línea.</summary>
internal sealed class CompareWindow : Window
{
    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly ComparePicture picture = new() { MinHeight = 200 };
    private readonly TextBlock title = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Res("TextBrush") };
    private readonly TextBlock when = new() { FontSize = 13, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 2, 0, 0) };
    private readonly WrapPanel chips = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly UniformGrid facts = new() { Columns = 2, Margin = new Thickness(-4, 0, -4, 10) };
    private readonly Grid table = new();
    private readonly TextBlock message = Message();
    private readonly List<int> pieces;
    private int current;

    public CompareWindow(Func<PatternDocument> document, IReadOnlyList<int> saved, int first, Func<ICommand, string?> run)
    {
        (this.document, this.run, pieces, current) = (document, run, [.. saved], first);
        Setup(this, "Comparar con antes", Math.Min(1080, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (820, 520);
        Height = Math.Min(700, SystemParameters.WorkArea.Height - 40);

        StackPanel Key(UIElement mark, string text) => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 0), Children = { mark, new TextBlock { Text = text, FontSize = 12.5, Margin = new Thickness(7, 0, 0, 0), Foreground = Res("TextBrush") } } };
        System.Windows.Shapes.Line Stroke(Brush brush, bool dashed) => new() { X2 = 24, Y1 = 1.5, Y2 = 1.5, Height = 3, Stroke = brush, StrokeThickness = 2.4, StrokeDashArray = dashed ? [2.4, 1.6] : [], VerticalAlignment = VerticalAlignment.Center };
        var legend = new WrapPanel
        {
            Margin = new Thickness(0, 10, 0, 0),
            Children = { Key(Stroke(ComparePicture.Before, true), "Antes"), Key(Stroke(Res("TextBrush"), false), "Ahora"), Key(new System.Windows.Shapes.Ellipse { Width = 13, Height = 13, Stroke = Res("AccentBrush"), StrokeThickness = 2.2, VerticalAlignment = VerticalAlignment.Center }, "Donde más ha cambiado") },
        };
        var head = new StackPanel { Children = { title, when, legend } };
        DockPanel.SetDock(head, Dock.Top);
        var sheet = new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(26, 18, 20, 12),
            Child = new DockPanel { Children = { head, picture } },
        };

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new StackPanel { Margin = new Thickness(20, 18, 20, 12), Children = { chips, facts, table } } };
        var side = new Border { Width = 400, Child = scroll };
        DockPanel.SetDock(side, Dock.Right);

        var close = PrimaryBtn("Cerrar", Close);
        (close.IsCancel, close.Margin) = (true, new Thickness(0));
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { Btn("Olvidar lo de antes", Forget, "Deja de guardar cómo estaba esta pieza"), Btn("Guardar como está ahora", Keep, "Desde ahora se compara con la pieza tal como está"), close },
        };
        DockPanel.SetDock(buttons, Dock.Right);
        (message.Margin, message.VerticalAlignment) = (new Thickness(0, 0, 12, 0), VerticalAlignment.Center);
        var bottom = new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 10, 22, 12), Child = new DockPanel { Children = { buttons, message } } };
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Children = { bottom, side, sheet } };
        BuildChips();
        Refresh();
    }

    // Para la prueba de humo.
    internal string Fact(int i) => ((facts.Children[i] as Border)?.Child as StackPanel)?.Children.OfType<TextBlock>().Skip(1).First().Text ?? "";
    internal int Rows => table.RowDefinitions.Count - 1;
    internal void Hover(int line) => picture.Highlighted = line;

    private void BuildChips()
    {
        chips.Children.Clear();
        chips.Visibility = pieces.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var id in pieces)
        {
            var piece = document().FindPiece(id)!;
            var look = new NestPicture { Width = 44, Height = 44, Air = 4 };
            look.Show(NestPicture.OnlyBase(document(), id), 0);
            var chip = new RadioButton
            {
                Style = (Style)Application.Current.FindResource("PlotChip"), GroupName = "comparar", IsChecked = id == current, Padding = new Thickness(5, 4, 5, 5), ToolTip = piece.Name,
                Content = new StackPanel { Children = { look, new TextBlock { Text = piece.Name, FontSize = 11, MaxWidth = 64, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center } } },
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, piece.Name);
            chip.Checked += (_, _) =>
            {
                current = id;
                Refresh();
            };
            chips.Children.Add(chip);
        }
    }

    private static string Cm(double mm) => $"{Units.Format(mm)} {Units.Symbol}";

    private static readonly System.Globalization.CultureInfo Spanish = System.Globalization.CultureInfo.GetCultureInfo("es-ES");

    private static string Whole(double value) => value.ToString("#,0", Spanish);

    private static string Signed(double mm) => Math.Abs(mm) < 0.05 ? "igual" : (mm > 0 ? "+" : "−") + Units.Format(Math.Abs(mm));

    private void Refresh()
    {
        var doc = document();
        var piece = doc.FindPiece(current)!;
        var r = PieceCompare.Compare(doc, current);
        title.Text = piece.Name;
        when.Text = $"Comparada con como estaba el {doc.SnapshotOf(current)!.When} · talla {doc.Sizes.BaseName}, por la línea de costura";
        picture.Show(doc, piece, r);

        facts.Children.Clear();
        void Fact(string caption, string value, string detail) => facts.Children.Add(new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 9), Margin = new Thickness(4),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = caption, FontSize = 12, Foreground = Res("MutedTextBrush") },
                    new TextBlock { Text = value, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush"), Margin = new Thickness(0, 1, 0, 1) },
                    new TextBlock { Text = detail, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap },
                },
            },
        });
        Fact("Lo que más ha cambiado", r.Furthest > 0.05 ? Cm(r.Furthest) : "Nada", r.Furthest > 0.05 ? "de separación, en la diana" : "el contorno es el mismo");
        var round = r.PerimeterNow - r.PerimeterBefore;
        Fact("Contorno", Cm(r.PerimeterNow), Math.Abs(round) < 0.05 ? "igual que antes" : $"antes {Cm(r.PerimeterBefore)} ({Signed(round)})");
        var area = (r.AreaNow - r.AreaBefore) / 100;
        Fact("Superficie", $"{Whole(r.AreaNow / 100)} cm²", Math.Abs(area) < 0.5 ? "igual que antes" : $"{(area > 0 ? "+" : "−")}{Whole(Math.Abs(area))} cm² ({(r.AreaNow / r.AreaBefore - 1).ToString("+0.0 %;−0.0 %", Spanish)})");
        Fact("Piquetes", $"{r.NotchesNow}", r.NotchesNow != r.NotchesBefore ? $"antes {r.NotchesBefore}" : r.NotchesMoved ? "alguno ha cambiado de sitio" : r.NotchesNow == 0 ? "no tiene" : "en el mismo sitio");
        BuildTable(r);
        Note(message, r.Changed ? "" : "La pieza está igual que cuando se guardó.");
    }

    private void BuildTable(PieceChanges r)
    {
        table.Children.Clear();
        table.RowDefinitions.Clear();
        table.ColumnDefinitions.Clear();
        foreach (var width in new[] { 30.0, -1, 66, 66, 66 }) table.ColumnDefinitions.Add(new ColumnDefinition { Width = width < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        void Cell(string text, int row, int column, Brush brush, bool strong = false, double size = 13)
        {
            var t = new TextBlock { Text = text, FontSize = size, Foreground = brush, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, TextAlignment = column > 1 ? TextAlignment.Right : TextAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(column == 0 ? 8 : 0, 6, column == 4 ? 8 : 4, 6), IsHitTestVisible = false };
            Grid.SetRow(t, row);
            Grid.SetColumn(t, column);
            table.Children.Add(t);
        }
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (text, column) in new[] { ("Línea", 0), ("Antes", 2), ("Ahora", 3), ("Cambio", 4) })
        {
            Cell(text, 0, column, Res("MutedTextBrush"), size: 12);
            if (column == 0) Grid.SetColumnSpan(table.Children[^1], 2);
        }
        for (var i = 0; i < r.Lines.Count; i++)
        {
            var (row, line, index) = (i + 1, r.Lines[i], i);
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var back = new Border { Background = Brushes.Transparent, BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0) };
            back.MouseEnter += (_, _) =>
            {
                back.Background = Res("CardBrush");
                picture.Highlighted = index;
            };
            back.MouseLeave += (_, _) =>
            {
                back.Background = Brushes.Transparent;
                picture.Highlighted = -1;
            };
            Grid.SetRow(back, row);
            Grid.SetColumnSpan(back, 5);
            table.Children.Add(back);
            var difference = (line.Now ?? 0) - (line.Before ?? 0);
            var seam = line is { SeamBefore: double sb, SeamNow: double sn } && Math.Abs(sb - sn) > 0.01 ? $"margen {Units.Format(sb)} → {Units.Format(sn)}" : null;
            var moved = line.Before is null ? "nueva" : line.Now is null ? "ya no está" : line.Moved > 0.05 ? $"se separa {Units.Format(line.Moved)}" : null;
            var words = string.Join(" · ", new[] { line.Name ?? (line.Inside ? "De dentro" : null), moved, seam }.OfType<string>());
            Cell($"{row}", row, 0, Res("MutedTextBrush"), strong: true);
            Cell(words.Length == 0 ? "sin cambios" : words, row, 1, words.Length == 0 ? Res("MutedTextBrush") : Res("TextBrush"));
            Cell(line.Before is double b ? Units.Format(b) : "–", row, 2, Res("MutedTextBrush"));
            Cell(line.Now is double n ? Units.Format(n) : "–", row, 3, Res("TextBrush"));
            var both = line.Before is not null && line.Now is not null;
            Cell(both ? Signed(difference) : "", row, 4, both && Math.Abs(difference) >= 0.05 ? Res("AccentBrush") : Res("MutedTextBrush"), strong: both && Math.Abs(difference) >= 0.05);
        }
    }

    private void Keep()
    {
        if (run(PieceCompare.Take(document(), [current], DateTime.Now.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture))) is { } error)
        {
            Note(message, error, error: true);
            return;
        }
        Refresh();
        Note(message, "Guardada como está ahora. Ctrl+Z, ya fuera de aquí, recupera lo de antes.");
    }

    private void Forget()
    {
        if (run(PieceCompare.Forget(document(), [current])) is { } error)
        {
            Note(message, error, error: true);
            return;
        }
        pieces.Remove(current);
        if (pieces.Count == 0)
        {
            Close();
            return;
        }
        current = pieces[0];
        BuildChips();
        Refresh();
    }
}
