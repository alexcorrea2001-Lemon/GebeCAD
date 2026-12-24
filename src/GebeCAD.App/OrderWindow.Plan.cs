using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>La parte derecha de la orden (0.52): cómo se corta la tela elegida y las marcadas en que se reparte.</summary>
internal sealed partial class OrderWindow
{
    /// <summary>El reparto de cada tela que se corta en la orden.</summary>
    private readonly Dictionary<string, FabricPlan> plans = [];

    /// <summary>Las que se han cambiado a mano: ya no se reparten solas.</summary>
    private readonly HashSet<string> byHand = [];

    private readonly StackPanel markers = new();
    private readonly TextBlock coverage = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 3) };
    private readonly TextBlock how = Muted("", 12.5);
    private readonly Button again = LinkButton("Volver a repartir", () => { }, "Olvida lo cambiado a mano y reparte otra vez con los límites de arriba");
    private readonly List<Border> cards = [];
    private readonly List<TextBlock> cardWords = [];
    private string shownShape = "";

    private FabricPlan? Plan => plans.GetValueOrDefault(fabric);

    /// <summary>Reparto de una tela (prueba de humo).</summary>
    internal FabricPlan? PlanOf(string name)
    {
        // Si el reparto espera a que se deje de escribir, se hace ya.
        if (later.IsEnabled) Recalculate();
        return plans.GetValueOrDefault(name);
    }

    /// <summary>Al abrir, si las marcadas del proyecto no son las que saldrían solas, son cambiadas a mano: se enseñan tal cual.</summary>
    private void StartFromMarkers()
    {
        again.Click += (_, _) => ShareAgain();
        foreach (var name in stage.MarkerFabrics)
        {
            var now = OrderPlan.Current(stage, order, name);
            if (now.Markers.Count == 0 || OrderPlan.IsDone(stage, OrderPlan.For(stage, order, name))) continue;
            plans[name] = now;
            byHand.Add(name);
        }
    }

    private void MakePlans()
    {
        foreach (var name in stage.MarkerFabrics)
        {
            var plan = byHand.Contains(name) && plans.TryGetValue(name, out var made) ? OrderPlan.Again(stage, order, made) : wrong.Count == 0 || !plans.ContainsKey(name) ? OrderPlan.For(stage, order, name) : plans[name];
            if (plan.Items.Count == 0) plans.Remove(name);
            else plans[name] = plan;
        }
        if (!plans.ContainsKey(fabric) && plans.Count > 0 && stage.MarkerFabrics.FirstOrDefault(plans.ContainsKey) is { } first) fabric = first;
    }

    /// <summary>Al cambiar el nombre de un color, las marcadas cambiadas a mano lo siguen.</summary>
    private void RenameColor(int color, string name)
    {
        foreach (var f in byHand) plans[f] = plans[f] with { Colors = [.. plans[f].Colors.Select(c => c.Length > 0 && c == order.Colors[color] ? name : c)] };
    }

    private void ShowFabric(string name)
    {
        if (fabric == name) return;
        fabric = name;
        table.Choose(-1);
        ShowBand();
        BuildCutting();
    }

    internal void ShareAgain()
    {
        byHand.Remove(fabric);
        dirty = true;
        Recalculate(rebuildCutting: true);
    }

    // ---------- Cómo se corta ----------

    private PatternDocument Staged()
    {
        var now = document();
        foreach (var (name, stored) in cloths) now = MarkerModels.Applied(now, StoredFabrics.Applied(now, name, stored));
        return now;
    }

    private void BuildCutting()
    {
        cutting.Children.Clear();
        cutting.Children.Add(LimitsPart());
        (again.Parent as Panel)?.Children.Remove(again);
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 8), Children = { Docked(again, Dock.Right), new TextBlock { Text = stage.MarkerFabrics.Count > 1 ? $"Marcadas de {fabric}" : "Marcadas", FontSize = 14, FontWeight = FontWeights.SemiBold } } };
        cutting.Children.Add(head);
        how.Margin = new Thickness(2, 0, 0, 10);
        cutting.Children.Add(coverage);
        cutting.Children.Add(how);
        cutting.Children.Add(markers);
        shownShape = "";
        ShowMarkers();
    }

    private Border LimitsPart()
    {
        var now = order.FabricOf(stage, fabric);
        TextBox Number(string text, string what, Func<OrderFabric, double?, OrderFabric> set, bool length, double most)
        {
            var box = Box(text, 78);
            AutomationProperties.SetName(box, what);
            box.TextChanged += (_, _) =>
            {
                double v = 0;
                var typed = box.Text.Trim();
                var whole = 0;
                var good = typed.Length == 0 || (length ? Units.TryParse(typed, out v) : int.TryParse(typed, NumberStyles.None, Es, out whole));
                if (!length) v = whole;
                good = good && (typed.Length == 0 ? !length || most != Fabric.MaxWidthMm : v > 0 && v <= most);
                Change(o => o.WithFabric(set(o.FabricOf(stage, fabric), typed.Length == 0 ? null : v)), box, good ? null : $"{what}: escribe un número que valga{(most == Fabric.MaxWidthMm ? "" : ", o déjalo vacío si no hay límite")}.");
            };
            return box;
        }
        var fields = new WrapPanel
        {
            Children =
            {
                Field($"Ancho ({Units.Symbol})", Number(Units.Format(now.WidthMm), "Ancho de la tela", (f, v) => f with { WidthMm = v ?? f.WidthMm }, true, Fabric.MaxWidthMm), 84),
                Field("Capas como mucho", Number(now.MaxPlies?.ToString(Es) ?? "", "Capas como mucho", (f, v) => f with { MaxPlies = (int?)v }, false, ProductionOrder.MaxPliesLimit), 110),
                Field("Prendas por marcada", Number(now.MaxGarments?.ToString(Es) ?? "", "Prendas en cada marcada", (f, v) => f with { MaxGarments = (int?)v }, false, Marker.MaxQuantity), 122),
                Field($"Largo de la mesa ({Units.Symbol})", Number(now.MaxSpreadMm is { } l ? Units.Format(l) : "", "Largo de la mesa", (f, v) => f with { MaxSpreadMm = v }, true, 1_000_000), 130),
            },
        };
        var below = new WrapPanel();
        var empty = Muted("Vacío, sin límite.", 12.5);
        (empty.VerticalAlignment, empty.Margin) = (VerticalAlignment.Center, new Thickness(0, 2, 14, 2));
        below.Children.Add(empty);
        if (order.Colors.Count > 1)
        {
            var any = new System.Windows.Controls.Primitives.ToggleButton { Style = (Style)FindResource("PlotChip"), IsChecked = now.AnyColor, Margin = new Thickness(0), Content = "Aquí el color da igual", ToolTip = "Para un forro o una entretela que valen para todos los colores: se corta todo junto" };
            void Set(bool on)
            {
                Change(o => o.WithFabric(o.FabricOf(stage, fabric) with { AnyColor = on }));
                BuildCutting();
            }
            any.Checked += (_, _) => Set(true);
            any.Unchecked += (_, _) => Set(false);
            below.Children.Add(any);
        }
        return Section(stage.MarkerFabrics.Count > 1 ? $"Cómo se corta {fabric}" : "Cómo se corta", StoredPicker(), new StackPanel { Children = { fields, below } });
    }

    /// <summary>Elegir una tela guardada: pone su ancho, sus límites y lo demás que se le permita.</summary>
    private ComboBox? StoredPicker()
    {
        var known = links.Fabrics();
        if (known.Count == 0) return null;
        var pick = new ComboBox { MinWidth = 150, ToolTip = "Pone el ancho, los límites y lo que deja esa tela. Se guardan en «Tela y permisos» de la marcada" };
        AutomationProperties.SetName(pick, "Tela guardada");
        pick.Items.Add("Tela guardada…");
        foreach (var f in known) pick.Items.Add(f.Name);
        var on = cloths.GetValueOrDefault(fabric)?.Name ?? stage.MarkerOf(fabric).Options.Category;
        pick.SelectedItem = known.Any(f => f.Name == on) ? on : pick.Items[0];
        pick.SelectionChanged += (_, _) =>
        {
            if (known.FirstOrDefault(f => f.Name == pick.SelectedItem as string) is { } f) Use(f);
        };
        return pick;
    }

    internal void Use(StoredFabric f)
    {
        cloths[fabric] = f;
        stage = Staged();
        var now = order.FabricOf(stage, fabric);
        order = order.WithFabric(now with { WidthMm = f.WidthMm ?? now.WidthMm, MaxPlies = f.Settings.MaxPlies, MaxSpreadMm = f.Settings.MaxSpreadMm, MaxGarments = f.MaxGarments ?? now.MaxGarments });
        dirty = true;
        Recalculate(rebuildCutting: true);
    }

    // ---------- Las marcadas ----------

    /// <summary>Pone al día las tarjetas; solo se hacen otra vez si cambian las tallas, los colores o cuántas son.</summary>
    private void ShowMarkers()
    {
        var plan = Plan;
        again.Visibility = byHand.Contains(fabric) ? Visibility.Visible : Visibility.Collapsed;
        how.Text = plan is null ? "" : byHand.Contains(fabric) ? "Cambiadas a mano." : "Repartidas solas. Cambia lo que quieras: prendas, capas, o añade otra.";
        if (plan is null)
        {
            markers.Children.Clear();
            (shownShape, coverage.Text) = ("", "");
            return;
        }
        var shape = byHand.Contains(fabric) ? ShapeOf(plan) : "";
        if (shape.Length == 0 || shape != shownShape)
        {
            BuildMarkers(plan);
            shownShape = shape;
        }
        for (var k = 0; k < cardWords.Count; k++) cardWords[k].Text = Made(plan, plan.Markers[k]);
        Cover(plan);
    }

    private string ShapeOf(FabricPlan plan) => $"{fabric} {plan.Markers.Count} {string.Join(",", plan.Items)} {string.Join(",", plan.Colors)}";

    /// <summary>Lo que sale de una marcada y la tela que gasta.</summary>
    private string Made(FabricPlan plan, PlannedMarker m)
    {
        var (length, real) = OrderPlan.LengthOf(stage, plan, m);
        var plies = OrderPlan.PliesOf(stage, plan, m);
        var garments = m.Garments.Sum() * m.Repeats;
        return $"Salen {Count(garments, "prenda", "prendas")}. {(real ? "Mide" : "Medirá unos")} {Costing.Metres(length)}: {Costing.Metres(length * plies)} de tela" + (OrderPlan.LaysOf(stage, plan, m) is > 1 and var lays ? $", en {lays} tendidos." : ".");
    }

    private void Cover(FabricPlan plan)
    {
        string Which(Func<int, int, int> of)
        {
            var names = stage.ForMarkers.Models.ToDictionary(m => m.Number, m => (m.Name, m.Doc.CutSizes.Names));
            var some = new List<string>();
            for (var c = 0; c < plan.Colors.Count; c++)
                for (var i = 0; i < plan.Items.Count; i++)
                    if (of(c, i) is > 0 and var n)
                        some.Add($"{n} de la {names[plan.Items[i].Model].Names[plan.Items[i].Size]}" + (names.Count > 1 ? $" ({names[plan.Items[i].Model].Name})" : "") + (plan.Colors[c].Length > 0 ? $" en {plan.Colors[c]}" : ""));
            return string.Join(", ", some.Take(5)) + (some.Count > 5 ? $" y {some.Count - 5} más" : "");
        }
        var says = new List<string>();
        if (plan.Missing > 0) says.Add($"{(plan.Missing == 1 ? "Falta" : "Faltan")} {Which((c, i) => plan.WantedOf(c, i) - plan.MadeOf(c, i))}.");
        if (plan.Extra > 0) says.Add($"{(plan.Extra == 1 ? "Sobra" : "Sobran")} {Which((c, i) => plan.MadeOf(c, i) - plan.WantedOf(c, i))}.");
        coverage.Text = says.Count == 0 ? "Sale justo lo que se pide." : string.Join(" ", says);
        coverage.Foreground = Res(plan.Missing > 0 ? "WarnBrush" : "TealBrush");
    }

    private void BuildMarkers(FabricPlan plan)
    {
        filling = true;
        markers.Children.Clear();
        cards.Clear();
        cardWords.Clear();
        for (var k = 0; k < plan.Markers.Count; k++) markers.Children.Add(MarkerCard(plan, k));
        var add = LinkButton("+ Añadir otra marcada", () => Edit(p => p with { Markers = [.. p.Markers, new PlannedMarker([.. p.Items.Select((_, i) => i == 0 ? 1 : 0)], [.. p.Colors.Select((_, c) => c == 0 ? 1 : 0)])] }), "Una marcada más, para repartir a mano");
        add.Margin = new Thickness(-8, 0, 0, 8);
        markers.Children.Add(add);
        filling = false;
    }

    /// <summary>Cambia el reparto a mano: desde entonces no se reparte solo.</summary>
    private void Edit(Func<FabricPlan, FabricPlan> now)
    {
        if (filling || Plan is not { } plan) return;
        plans[fabric] = now(plan);
        byHand.Add(fabric);
        // Si las tarjetas valen, no se hacen otra vez: se está escribiendo en una.
        if (plans[fabric].Markers.Count == plan.Markers.Count) shownShape = ShapeOf(plan);
        dirty = true;
        Recalculate();
    }

    private Border MarkerCard(FabricPlan plan, int k)
    {
        var m = plan.Markers[k];
        var each = Math.Max(1, OrderPlan.PliesOf(stage, plan, m) / Math.Max(1, m.Repeats));
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var remove = new Button { Style = (Style)FindResource("PanelRowButton"), Focusable = true, Content = "✕", FontSize = 11, Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(8, -4, -6, -4), ToolTip = "Quitar esta marcada", Foreground = Res("MutedTextBrush") };
        AutomationProperties.SetName(remove, $"Quitar la marcada {k + 1}");
        remove.Click += (_, _) => Edit(p => p with { Markers = [.. p.Markers.Where((_, i) => i != k)] });
        head.Children.Add(Docked(remove, Dock.Right));
        head.Children.Add(new TextBlock { Text = $"Marcada {k + 1}", FontWeight = FontWeights.SemiBold });

        // Las capas de cada color y, a su lado, las prendas de cada talla.
        TextBox Whole(int value, string what, Action<int> set, int step = 1)
        {
            var box = Box(value.ToString(Es), 46);
            (box.TextAlignment, box.MaxLength, box.HorizontalAlignment) = (TextAlignment.Center, 6, HorizontalAlignment.Center);
            AutomationProperties.SetName(box, $"{what}, marcada {k + 1}");
            box.GotKeyboardFocus += (_, _) => box.SelectAll();
            box.TextChanged += (_, _) =>
            {
                if (filling) return;
                var typed = box.Text.Trim();
                var good = int.TryParse(typed.Length == 0 ? "0" : typed, NumberStyles.None, Es, out var n) && n % step == 0 && n <= ProductionOrder.MaxQuantity;
                wrong.Remove(box);
                if (!good) wrong[box] = step == 1 ? $"{what}: escribe un número entero." : $"{what}: con la tela enfrentada las capas van de dos en dos.";
                if (good) set(n / step);
                else Buttons();
            };
            return box;
        }
        FrameworkElement Cell(string caption, UIElement box, Brush? dot, bool strong = false) => new StackPanel
        {
            Margin = new Thickness(0, 0, 8, 8),
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3), Children = { dot is null ? new Border() : Small(dot), new TextBlock { Text = caption, FontSize = 12, MaxWidth = 84, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = caption, Foreground = Res(strong ? "TextBrush" : "MutedTextBrush") } } },
                box,
            },
        };
        static FrameworkElement Small(Brush brush)
        {
            var d = Dot(brush, 9);
            d.Margin = new Thickness(0, 1, 4, 0);
            return d;
        }
        var names = stage.ForMarkers.Models.ToDictionary(x => x.Number, x => (x.Name, x.Doc.CutSizes.Names));
        var several = names.Count > 1;
        var sizes = new WrapPanel { Margin = new Thickness(0, 0, 0, -8) };
        for (var i = 0; i < plan.Items.Count; i++)
        {
            var (item, at) = (plan.Items[i], i);
            var name = names[item.Model].Names[item.Size];
            sizes.Children.Add(Cell(name, Whole(m.Garments[i], $"Prendas de la talla {name}", n => Edit(p => p with { Markers = Put(p.Markers, k, x => x with { Garments = [.. x.Garments.Select((g, j) => j == at ? n : g)] }) })), several ? ModelColors.Brush(item.Model) : null, strong: true));
        }
        var plies = new WrapPanel { Margin = new Thickness(0, 0, 0, -8) };
        for (var c = 0; c < plan.Colors.Count; c++)
        {
            var (color, at) = (plan.Colors[c], c);
            plies.Children.Add(Cell(color.Length > 0 ? color : "Capas", Whole(m.Times[c] * each, color.Length > 0 ? $"Capas en {color}" : "Capas", n => Edit(p => p with { Markers = Put(p.Markers, k, x => x with { Times = [.. x.Times.Select((t, j) => j == at ? n : t)] }) }), each), color.Length > 0 ? ClothColors.Brush(color, c) : null));
        }
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 220 } } };
        var left = new StackPanel { Children = { Caption("Prendas que lleva"), sizes } };
        var right = new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(14, 0, 0, 0), Margin = new Thickness(6, 0, 0, 0), Child = new StackPanel { Children = { Caption(plan.Colors.Count > 1 || plan.Colors[0].Length > 0 ? "Capas de cada color" : "Se tienden"), plies } } };
        Grid.SetColumn(right, 1);
        row.Children.Add(left);
        row.Children.Add(right);
        var words = Muted("", 12.5);
        words.Margin = new Thickness(0, 10, 0, 0);
        cardWords.Add(words);
        var card = Card(new StackPanel { Children = { head, row, words } });
        card.Margin = new Thickness(0, 0, 0, 10);
        card.PreviewMouseLeftButtonDown += (_, _) => Mark(k);
        card.GotKeyboardFocus += (_, _) => Mark(k);
        cards.Add(card);
        return card;
    }

    private static IReadOnlyList<PlannedMarker> Put(IReadOnlyList<PlannedMarker> all, int at, Func<PlannedMarker, PlannedMarker> now) => [.. all.Select((m, i) => i == at ? now(m) : m)];

    /// <summary>Señala una marcada, en la mesa y en la lista.</summary>
    private void Mark(int k)
    {
        table.Choose(k);
        for (var i = 0; i < cards.Count; i++) cards[i].BorderBrush = Res(i == k ? "AccentBrush" : "CardBorderBrush");
    }

    private void ShowMarker(int k)
    {
        Mark(k);
        if (k < cards.Count) cards[k].BringIntoView();
    }

    // ---------- Para la prueba de humo ----------

    internal void Type(int model, int color, string size, string text) => quantities.First(q => q.Model == model && q.Color == color && q.Size == size).Box.Text = text;

    /// <summary>Escribe el ancho, las capas, las prendas por marcada y el largo de la mesa de la tela que se ve.</summary>
    internal void Limits(string width, string plies, string garments, string length)
    {
        TextBox[] boxes = [.. Boxes(cutting.Children[0])];
        (boxes[0].Text, boxes[1].Text, boxes[2].Text, boxes[3].Text) = (width, plies, garments, length);
    }

    internal void See(string name) => ShowFabric(name);

    /// <summary>Baja hasta el final de las dos columnas.</summary>
    internal void ToEnd()
    {
        foreach (var view in new[] { asked, cutting }.Select(p => ((Border)p.Parent).Parent).OfType<ScrollViewer>()) view.ScrollToEnd();
        UpdateLayout();
    }

    /// <summary>Escribe en una marcada las prendas de su columna <paramref name="item"/>.</summary>
    internal void TypeGarments(int marker, int item, string text) => Boxes(cards[marker]).ElementAt(item).Text = text;

    internal string Covered => coverage.Text;
    internal bool CanMake => make.IsEnabled;
}
