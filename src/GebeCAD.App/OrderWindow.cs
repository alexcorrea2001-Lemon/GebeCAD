using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;
using Shape = System.Windows.Shapes;

namespace GebeCAD.App;

/// <summary>Lo que la ventana de la orden abre o usa de la principal.</summary>
internal sealed record OrderLinks(Action OpenVariants, Action OpenModels, Func<IReadOnlyList<StoredFabric>> Fabrics, Action GoToMarkers);

/// <summary>
/// Orden de producción (0.19, y otra desde la 0.52). Arriba, la mesa de corte con las marcadas en que se reparte; a la izquierda, lo que se pide: prendas de
/// cada modelo, variante, color y talla; a la derecha, cómo se corta cada tela y sus marcadas, que se pueden cambiar a mano. Se reparte mientras se escribe.
/// </summary>
internal sealed partial class OrderWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Prendas en cada marcada con las que empieza una orden nueva.</summary>
    private const int UsualGarments = 6;

    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly Action<string> openFile;
    private readonly OrderLinks links;
    private ProductionOrder order;

    /// <summary>El proyecto con las telas guardadas que se hayan elegido aquí ya puestas, para repartir contando con ellas.</summary>
    private PatternDocument stage;
    private readonly Dictionary<string, StoredFabric> cloths = [];
    private string fabric;
    private bool dirty, filling;
    private readonly Dictionary<Control, string> wrong = [];

    private readonly LayTable table = new() { Height = 184 };
    internal readonly TextBox NumberBox = Box("", 118);
    private readonly TextBlock garments = new() { FontSize = 30, FontWeight = FontWeights.SemiBold, LineHeight = 34, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
    private readonly TextBlock of = Muted("", 12.5), cloth = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly WrapPanel chips = new() { Margin = new Thickness(0, 0, 0, 2) };
    private readonly StackPanel asked = new(), cutting = new();
    private readonly TextBlock message = Message();
    private readonly Button make, save;
    private readonly DispatcherTimer later;
    private long lastMs;

    public OrderWindow(Func<PatternDocument> document, Func<ICommand, string?> run, Action<string> openFile, OrderLinks links)
    {
        (this.document, this.run, this.openFile, this.links) = (document, run, openFile, links);
        Setup(this, "Orden de producción", Math.Min(1180, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (900, 560);
        Height = Math.Min(880, SystemParameters.WorkArea.Height - 30);
        FontSize = 13;
        Foreground = Res("TextBrush");
        var doc = document();
        stage = doc;
        order = doc.Order ?? ProductionOrder.CreateDefault(doc) with { MaxGarments = UsualGarments };
        fabric = doc.MarkerFabrics.Contains(order.Fabric) ? order.Fabric : doc.MarkerFabrics[0];
        NumberBox.Text = order.Number;
        NumberBox.TextChanged += (_, _) => Change(o => o with { Number = NumberBox.Text.Trim() });
        AutomationProperties.SetName(NumberBox, "Número de la orden");
        table.Picked += ShowMarker;
        later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        later.Tick += (_, _) => Recalculate();
        make = PrimaryBtn("Hacer las marcadas", () =>
        {
            if (!MakeMarkers()) return;
            Close();
            links.GoToMarkers();
        }, "Guarda la orden y crea en «Marcada» las que salen del reparto. Lo que ya tengas colocado y siga valiendo se queda");
        save = Btn("Guardar", () => Save(), "Guarda la orden sin tocar las marcadas (Ctrl+Z lo deshace)");
        StartFromMarkers();

        var top = Band();
        DockPanel.SetDock(top, Dock.Top);
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        var columns = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } } };
        void Put(UIElement e, int column)
        {
            Grid.SetColumn(e, column);
            columns.Children.Add(e);
        }
        Put(Scrolled(asked, new Thickness(22, 16, 14, 6)), 0);
        Put(new Border { Width = 1, Background = Res("CardBorderBrush") }, 1);
        Put(Scrolled(cutting, new Thickness(20, 16, 16, 6)), 2);
        Content = new DockPanel { Children = { top, foot, columns } };
        Rebuild();
        dirty = false;
        Buttons();
    }

    private static ScrollViewer Scrolled(UIElement content, Thickness padding) => new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = padding, Child = content } };

    private static TextBlock Muted(string text, double size = 12) => new() { Text = text, FontSize = size, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap };

    private static string Count(int n, string one, string many) => $"{n.ToString("#,0", Es)} {(n == 1 ? one : many)}";

    private static UIElement Docked(UIElement e, Dock side)
    {
        DockPanel.SetDock(e, side);
        return e;
    }

    private static Shape.Ellipse Dot(Brush color, double size = 10) => new() { Width = size, Height = size, Fill = color, Stroke = Res("CardBorderBrush"), StrokeThickness = 0.8, VerticalAlignment = VerticalAlignment.Center };

    // ---------- Arriba: la mesa ----------

    private Border Band()
    {
        var number = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10), Children = { new TextBlock { Text = "Orden", FontSize = 12.5, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }, NumberBox } };
        var words = new StackPanel { Width = 214, Margin = new Thickness(0, 0, 22, 0), Children = { number, garments, of, cloth } };
        return new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 14, 22, 8),
            Child = new DockPanel { Children = { Docked(words, Dock.Left), new StackPanel { Children = { chips, table } } } },
        };
    }

    private void ShowBand()
    {
        var total = order.TotalGarments(stage);
        garments.Text = Count(total, "prenda", "prendas");
        var models = stage.ForMarkers.Models.Count(m => m.Doc.CutSizes.Names.Any(n => order.QuantityOf(m.Number, n) > 0));
        of.Text = string.Join(", ", new[] { models > 1 ? $"de {models} modelos o variantes" : "", order.Colors.Count > 1 ? $"en {order.Colors.Count} colores" : order.Colors.Count == 1 ? $"en {order.Colors[0]}" : "" }.Where(t => t.Length > 0));
        of.Visibility = of.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var plan = Plan;
        double Cloth(FabricPlan p) => p.Markers.Sum(m => OrderPlan.LengthOf(stage, p, m).Mm * OrderPlan.PliesOf(stage, p, m));
        var markers = plans.Values.Sum(p => p.Markers.Count);
        cloth.Text = markers == 0 ? "" : $"{Count(markers, "marcada", "marcadas")}, {Costing.Metres(plans.Values.Sum(Cloth))} de tela";
        chips.Children.Clear();
        foreach (var p in plans.Values)
        {
            var name = p.Fabric.Name;
            var chip = new RadioButton
            {
                Style = (Style)FindResource("PlotChip"), GroupName = "tela", Padding = new Thickness(11, 4, 11, 4), IsChecked = name == fabric, ToolTip = $"Las marcadas de {name}",
                Content = $"{name}  {Costing.Metres(Cloth(p))}",
            };
            AutomationProperties.SetName(chip, name);
            chip.Checked += (_, _) => ShowFabric(name);
            chips.Children.Add(chip);
        }
        chips.Visibility = plans.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        var names = stage.ForMarkers.Models.ToDictionary(m => m.Number, m => m.Doc.CutSizes.Names);
        table.Show([.. (plan?.Markers ?? []).Select(m => new ClothPile(
            [.. plan!.Items.SelectMany((i, k) => Enumerable.Repeat((names[i.Model][i.Size], i.Model, OrderPlan.GarmentLength(stage, plan.Fabric, i)), m.Garments[k]))],
            [.. plan.Colors.Select((c, k) => (c.Length > 0 ? ClothColors.Brush(c, k) : Res("AccentSoftBrush"), OrderPlan.PliesOf(stage, plan, m) / Math.Max(1, m.Repeats) * m.Times[k])).Where(c => c.Item2 > 0)],
            OrderPlan.LaysOf(stage, plan, m), WordsOf(plan, m)))], plan?.Fabric.MaxPlies);
    }

    /// <summary>«40 capas de 5,20 m»; si son varios tendidos, también.</summary>
    private string WordsOf(FabricPlan plan, PlannedMarker m)
    {
        var (length, real) = OrderPlan.LengthOf(stage, plan, m);
        return $"{Count(OrderPlan.PliesOf(stage, plan, m), "capa", "capas")} de {(real ? "" : "≈ ")}{Costing.Metres(length)}" + (OrderPlan.LaysOf(stage, plan, m) is > 1 and var lays ? $", en {lays} tendidos" : "");
    }

    // ---------- Izquierda: qué se pide ----------

    private readonly List<(int Model, int Color, string Size, TextBox Box)> quantities = [];
    private readonly List<(int Model, TextBlock Text)> totals = [];

    /// <summary>Todo otra vez: al abrir, y cuando cambian los modelos, las variantes, los colores o la tela elegida.</summary>
    private void Rebuild()
    {
        filling = true;
        wrong.Clear();
        BuildAsked();
        filling = false;
        Recalculate(rebuildCutting: true);
    }

    private static Border Section(string title, UIElement? aside, UIElement content)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        if (aside is not null) head.Children.Add(Docked(aside, Dock.Right));
        head.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        return Card(new StackPanel { Children = { head, content } });
    }

    private static Button LinkButton(string text, Action action, string tip)
    {
        var b = new Button { Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = tip, Content = new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentTextBrush") } };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => action();
        return b;
    }

    private void BuildAsked()
    {
        asked.Children.Clear();
        quantities.Clear();
        totals.Clear();
        asked.Children.Add(ColorsPart());
        var models = stage.ForMarkers.Models.ToArray();
        foreach (var m in models) asked.Children.Add(ModelPart(m, models.Length > 1));
        var more = new WrapPanel { Margin = new Thickness(0, -2, 0, 14) };
        more.Children.Add(Btn("Variantes de la prenda…", () => Elsewhere(links.OpenVariants), "La misma prenda con otras piezas u otra tela: manga larga o corta, por ejemplo"));
        more.Children.Add(Btn("Otros modelos…", () => Elsewhere(links.OpenModels), "Añade a la orden prendas de otro patrón, que se cortan con esta tela"));
        asked.Children.Add(more);
        asked.Children.Add(OthersPart());
    }

    /// <summary>Va a otra ventana, y a la vuelta pone la orden al día.</summary>
    private void Elsewhere(Action open)
    {
        open();
        stage = Staged();
        order = Cutting.Pruned(document(), order);
        Rebuild();
    }

    private Border ColorsPart()
    {
        var list = new WrapPanel { Margin = new Thickness(0, 0, 0, -6) };
        for (var c = 0; c < order.Colors.Count; c++)
        {
            var color = c;
            var dot = Dot(ClothColors.Brush(order.Colors[c], c), 14);
            dot.Margin = new Thickness(0, 0, 6, 0);
            var box = Box(order.Colors[c], 104);
            box.MaxLength = Fabric.MaxNameLength;
            AutomationProperties.SetName(box, $"Color {c + 1}");
            box.TextChanged += (_, _) =>
            {
                dot.Fill = ClothColors.Brush(box.Text, color);
                if (!filling && box.Text.Trim().Length > 0) RenameColor(color, box.Text.Trim());
                Change(o => o with { Colors = [.. o.Colors.Select((n, k) => k == color ? box.Text.Trim() : n)] }, box, box.Text.Trim().Length == 0 ? "Cada color necesita un nombre." : null);
                foreach (var (model, _, name) in colorNames.Where(n => n.Color == color)) name.Text = box.Text;
            };
            var remove = new Button { Style = (Style)FindResource("PanelRowButton"), Focusable = true, Content = "✕", FontSize = 11, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(2, 0, 0, 0), ToolTip = $"Quitar {order.Colors[c]}", Foreground = Res("MutedTextBrush") };
            AutomationProperties.SetName(remove, $"Quitar el color {order.Colors[c]}");
            remove.Click += (_, _) =>
            {
                order = order.WithoutColor(color);
                dirty = true;
                Rebuild();
            };
            list.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 6), Children = { dot, box, remove } });
        }
        var add = LinkButton("+ Añadir color", () => AddColor(), "Si se corta en varios colores, cada uno lleva sus cantidades");
        add.Margin = new Thickness(order.Colors.Count == 0 ? -10 : 0, 0, 0, 6);
        list.Children.Add(add);
        var content = new StackPanel();
        if (order.Colors.Count == 0) content.Children.Add(Muted("Todo en un solo color. Si se corta en varios, añádelos: se tienden juntos los que llevan las mismas tallas.", 12.5));
        content.Children.Add(list);
        return Section("Colores", null, content);
    }

    /// <summary>Un color más, con un nombre para cambiarlo (también en la prueba de humo).</summary>
    internal void AddColor(string? name = null)
    {
        var next = Enumerable.Range(order.Colors.Count + 1, 200).Select(n => $"Color {n}").First(n => !order.Colors.Contains(n));
        order = order.WithColor(name ?? next);
        dirty = true;
        Rebuild();
        if (name is null && asked.Children[0] is Border first) (Boxes(first).LastOrDefault())?.Focus();
    }

    private static IEnumerable<TextBox> Boxes(DependencyObject from)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>())
        {
            if (child is TextBox box) yield return box;
            foreach (var inner in Boxes(child)) yield return inner;
        }
    }

    private readonly List<(int Model, int Color, TextBlock Name)> colorNames = [];

    /// <summary>Las prendas de un modelo o variante: las tallas en columnas y los colores en filas.</summary>
    private Border ModelPart(MarkerModel m, bool several)
    {
        colorNames.RemoveAll(n => n.Model == m.Number);
        var sizes = m.Doc.CutSizes;
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        if (order.Colors.Count > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        for (var k = 0; k < sizes.Count; k++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        void Put(UIElement e, int row, int column)
        {
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            grid.Children.Add(e);
        }
        var first = order.Colors.Count > 0 ? 1 : 0;
        for (var k = 0; k < sizes.Count; k++)
            Put(new TextBlock { Text = sizes.Names[k], ToolTip = sizes.Names[k], TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 6, 4), FontWeight = k == sizes.BaseIndex ? FontWeights.Bold : FontWeights.Normal, Foreground = Res(k == sizes.BaseIndex ? "TextBrush" : "MutedTextBrush") }, 0, first + k);
        for (var c = 0; c < order.ColorCount; c++)
        {
            if (order.Colors.Count > 0)
            {
                var name = new TextBlock { Text = order.Colors[c], TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) };
                colorNames.Add((m.Number, c, name));
                Put(name, c + 1, 0);
            }
            for (var k = 0; k < sizes.Count; k++)
            {
                var (color, size) = (c, sizes.Names[k]);
                var box = Box(order.QuantityOf(m.Number, c, size) is > 0 and var q ? q.ToString(Es) : "", 52);
                (box.TextAlignment, box.MaxLength, box.Margin) = (TextAlignment.Center, 6, new Thickness(0, 0, 6, 6));
                AutomationProperties.SetName(box, $"Prendas de la talla {size}" + (order.Colors.Count > 0 ? $" en {order.Colors[c]}" : "") + (several ? $" de {m.Name}" : ""));
                box.GotKeyboardFocus += (_, _) => box.SelectAll();
                box.TextChanged += (_, _) =>
                {
                    var many = 0;
                    var good = box.Text.Trim().Length == 0 || int.TryParse(box.Text.Trim(), NumberStyles.None, Es, out many) && many <= ProductionOrder.MaxQuantity;
                    Change(o => o.WithRow(m.Number, color, Written(o.QuantitiesOf(m.Number, color), size, many)), box, good ? null : $"La cantidad de la talla {size} tiene que ser un número entero, por ejemplo 20.");
                };
                quantities.Add((m.Number, c, size, box));
                Put(box, c + 1, first + k);
            }
        }
        var total = Muted("", 12.5);
        totals.Add((m.Number, total));
        var title = several ? m.Name : "Cuántas prendas de cada talla";
        var part = Section(title, total, new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = grid });
        // El color con el que sale en la mesa y en la tela, en el canto.
        if (several) (part.BorderThickness, part.BorderBrush) = (new Thickness(4, 1, 1, 1), ModelColors.Brush(m.Number));
        return part;
    }

    private static Dictionary<string, int> Written(IReadOnlyDictionary<string, int> before, string size, int many)
    {
        var now = before.ToDictionary(q => q.Key, q => q.Value);
        if (many == 0) now.Remove(size);
        else now[size] = many;
        return now;
    }

    /// <summary>Lo que se escribe menos: lo que se admite de más, la tela que hay, el casado y las notas.</summary>
    private Border OthersPart()
    {
        TextBox Number(string text, string what, double most, Func<ProductionOrder, double?, ProductionOrder> set, bool length = false)
        {
            var box = Box(text, 84);
            box.TextChanged += (_, _) =>
            {
                double v = 0;
                var typed = box.Text.Trim().TrimEnd('%').Trim();
                var good = typed.Length == 0 || (length ? Units.TryParse(typed, out v) : double.TryParse(typed.Replace('.', ','), NumberStyles.Float, Es, out v)) && v >= 0 && v <= most;
                Change(o => set(o, typed.Length == 0 ? null : v), box, good ? null : $"{what}: escribe un número que valga, o déjalo vacío.");
            };
            return box;
        }
        var fields = new WrapPanel();
        var over = Number(order.ExtraPct == 0 ? "" : order.ExtraPct.ToString("0.#", Es), "Prendas de más", ProductionOrder.MaxExtraPct, (o, v) => o with { ExtraPct = v ?? 0 });
        over.ToolTip = "Si se admiten unas pocas prendas de más, suelen hacer falta menos marcadas. Vacío: salen justas";
        fields.Children.Add(Field("Prendas de más (%)", over, 128));
        fields.Children.Add(Field($"Tela que hay ({Units.Symbol})", Number(order.LengthMm is { } l ? Units.Format(l) : "", "Tela que hay", 1_000_000, (o, v) => o with { LengthMm = v is > 0 ? v : null }, length: true), 128));
        var least = Number(order.MinEfficiencyPct?.ToString("0.#", Es) ?? "", "Aprovechamiento", 100, (o, v) => o with { MinEfficiencyPct = v is > 0 ? v : null });
        least.ToolTip = "Si una marcada aprovecha menos tela, se avisa";
        fields.Children.Add(Field("Aprovechar al menos (%)", least, 158));

        var kinds = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (text, kind) in new[] { ("No", MatchKind.None), ("Raya", MatchKind.Stripes), ("Cuadro", MatchKind.Plaid) })
        {
            var chip = new RadioButton { Style = (Style)FindResource("PlotChip"), Content = text, GroupName = "casado", IsChecked = order.Match == kind, Padding = new Thickness(14, 5, 14, 5) };
            chip.Checked += (_, _) => Change(o => o with { Match = kind });
            kinds.Children.Add(chip);
        }
        var lines = new StackPanel();
        void ShowLines()
        {
            lines.Children.Clear();
            foreach (var m in order.MatchLines)
            {
                var line = document().FindLine(m.LineId);
                var ends = line is null ? "?" : $"{document().FindPoint(line.StartPointId)?.Name} → {document().FindPoint(line.EndPointId)?.Name}";
                var remove = LinkButton("Quitar", () =>
                {
                    order = order with { MatchLines = [.. order.MatchLines.Where(x => x != m)] };
                    dirty = true;
                    ShowLines();
                    Buttons();
                }, "Quitar esta línea de casado");
                lines.Children.Add(new DockPanel { Children = { Docked(remove, Dock.Right), new TextBlock { Text = $"{document().FindPiece(m.PieceId)?.Name}: línea {ends}" + (m.Number > 0 ? $", con las de número {m.Number}" : ", con la raya de la tela"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } });
            }
            if (order.MatchLines.Count == 0) lines.Children.Add(Muted("Ninguna línea marcada. Se marcan en el patrón con «Línea de casado»."));
        }
        ShowLines();
        var notes = new TextBox { Text = order.Notes, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 58, Padding = new Thickness(6, 4, 6, 4), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        notes.TextChanged += (_, _) => Change(o => o with { Notes = notes.Text.Trim() });
        AutomationProperties.SetName(notes, "Notas");
        return Section("Otros datos", null, new StackPanel { Children = { fields, Caption("Casar la raya o el cuadro"), kinds, lines, new Border { Height = 10 }, Caption("Notas"), notes } });
    }

    // ---------- Cambiar, repartir y guardar ----------

    /// <summary>Un cambio en la orden. Si lo escrito no vale, se dice y se queda lo de antes.</summary>
    private void Change(Func<ProductionOrder, ProductionOrder> now, Control? box = null, string? problem = null)
    {
        if (filling) return;
        if (box is not null) wrong.Remove(box);
        if (problem is not null) wrong[box!] = problem;
        else order = now(order);
        dirty = true;
        // Con un pedido muy grande se espera a que se termine de escribir.
        later.Stop();
        if (lastMs > 60) later.Start();
        else Recalculate();
    }

    private void Recalculate(bool rebuildCutting = false)
    {
        later.Stop();
        var clock = Stopwatch.StartNew();
        MakePlans();
        ShowBand();
        foreach (var (model, text) in totals)
        {
            var n = stage.ForMarkers.Models.First(m => m.Number == model).Doc.CutSizes.Names.Sum(s => order.QuantityOf(model, s));
            text.Text = n == 0 ? "ninguna" : Count(n, "prenda", "prendas");
        }
        if (rebuildCutting) BuildCutting();
        else ShowMarkers();
        lastMs = clock.ElapsedMilliseconds;
        Buttons();
    }

    private string? Problem => wrong.Count > 0 ? wrong.Values.First() : order.Validate(stage);

    private void Buttons()
    {
        var problem = Problem;
        Note(message, dirty || plans.Count > 0 ? problem ?? "" : "", error: true);
        var done = problem is null && plans.Count > 0 && plans.Values.All(p => OrderPlan.IsDone(document(), p)) && cloths.Count == 0;
        make.IsEnabled = problem is null && !done && plans.Values.Any(p => p.Markers.Count > 0);
        make.Content = document().IsPlanned ? done ? "Las marcadas están al día" : "Poner al día las marcadas" : "Hacer las marcadas";
        save.IsEnabled = problem is null && dirty;
    }

    private Border Foot()
    {
        message.Margin = new Thickness(14, 0, 14, 0);
        message.VerticalAlignment = VerticalAlignment.Center;
        var close = Btn("Cerrar", Close);
        close.IsCancel = true;
        close.Margin = new Thickness(0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { make, save, close } };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { Btn("Hoja de la orden…", SaveSheet, "Guarda la hoja para imprimir: lo que se pide, las marcadas con sus capas y las piezas (se abre en el navegador)") } };
        if (document().Order is not null) left.Children.Add(Btn("Quitar la orden", RemoveOrder, "Borra la orden; las marcadas se quedan (Ctrl+Z la recupera)"));
        return new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 10, 20, 12),
            Child = new DockPanel { Children = { Docked(right, Dock.Right), Docked(left, Dock.Left), message } },
        };
    }

    internal string Says => message.Text;
    internal ProductionOrder Order => order;

    /// <summary>Guarda la orden y las telas elegidas. Devuelve false (y lo explica) si algo no vale.</summary>
    internal bool Save()
    {
        if (!Do(marker: false)) return false;
        Note(message, "Orden guardada.");
        return true;
    }

    /// <summary>Guarda la orden y pone las marcadas como dice el reparto. Se deshace de una vez.</summary>
    internal bool MakeMarkers() => Do(marker: true);

    private bool Do(bool marker)
    {
        if (later.IsEnabled) Recalculate();
        if (Problem is { } problem)
        {
            Note(message, problem, error: true);
            return false;
        }
        var steps = new List<Func<PatternDocument, ICommand>> { _ => new SetOrderCommand(order) };
        foreach (var (name, stored) in cloths) steps.Add(d => new SetGuestsCommand(StoredFabrics.Applied(d, name, stored), "Tela"));
        FabricPlan[] now = [.. plans.Values];
        if (marker) steps.Add(d => new SetGuestsCommand(OrderPlan.Applied(d, now), "Marcadas"));
        if (run(new SequenceCommand(marker ? "Marcadas de la orden" : "Orden de producción", [.. steps])) is { } error)
        {
            Note(message, error, error: true);
            return false;
        }
        cloths.Clear();
        (stage, dirty) = (document(), false);
        order = document().Order!;
        Recalculate();
        return true;
    }

    private void SaveSheet()
    {
        if (!Save()) return;
        var doc = document();
        var name = doc.Order!.Number.Length > 0 ? $"Orden {doc.Order.Number}" : "Orden de produccion";
        name = string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' ? c : '_'));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Página para imprimir|*.html", FileName = name + ".html" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, OrderSheet.Html(doc, doc.Order, DateTime.Now), new UTF8Encoding(true));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note(message, $"No se ha podido guardar la hoja: {e.Message}", error: true);
            return;
        }
        Note(message, $"Hoja guardada en {Path.GetFileName(dialog.FileName)}. Se abre en el navegador: desde ahí, Imprimir (o Guardar como PDF).");
        openFile(dialog.FileName);
    }

    private void RemoveOrder()
    {
        if (run(new SetOrderCommand(null)) is { } error)
        {
            Note(message, error, error: true);
            return;
        }
        dirty = false;
        Close();
    }

    /// <summary>Al cerrar con algo escrito sin guardar, se pregunta: una orden larga cuesta de escribir.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!dirty || e.Cancel) return;
        var answer = Chrome.AppDialog.Ask(this, Chrome.DialogKind.Question, "¿Guardar la orden?", "Has cambiado la orden y no está guardada.", ["Guardar", "No guardar", "Seguir aquí"], 0, 2);
        if (answer == 2 || (answer == 0 && !Save())) e.Cancel = true;
    }

    internal static void OpenWithShell(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Sin navegador asociado: el archivo queda guardado igualmente.
        }
    }
}
