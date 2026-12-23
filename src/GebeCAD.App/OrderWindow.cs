using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// Orden de producción (0.19): lo que pide la fábrica sobre el modelo. Número, tejido con ancho y largo, límites del
/// tendido, dirección, casado de cuadro o raya y cantidad por talla. Saca la hoja de orden y la pasa a la marcada.
/// </summary>
internal sealed class OrderWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly Action<string> openFile;
    internal readonly TextBox NumberBox = Box();
    internal readonly ComboBox FabricBox = new() { IsEditable = true };
    internal readonly TextBox WidthBox = Box();
    internal readonly TextBox LengthBox = Box();
    internal readonly TextBox MaxSpreadBox = Box();
    internal readonly TextBox MaxPliesBox = Box();
    internal readonly TextBox MinEfficiencyBox = Box();
    internal readonly TextBox GapBox = Box();
    private readonly RadioButton oneWay = new() { Content = "Un sentido (dibujo o pelo: todas las piezas igual)", Margin = new Thickness(0, 0, 0, 4) };
    private readonly RadioButton bothWays = new() { Content = "Dos sentidos (se pueden girar 180°)" };
    private readonly RadioButton matchNone = new() { Content = "No", Margin = new Thickness(0, 0, 14, 0) };
    private readonly RadioButton matchStripes = new() { Content = "Raya", Margin = new Thickness(0, 0, 14, 0) };
    private readonly RadioButton matchPlaid = new() { Content = "Cuadro" };
    private readonly StackPanel matchRows = new();
    internal readonly Dictionary<string, TextBox> Quantities = [];
    private readonly TextBlock total = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox notes = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 54, Padding = new Thickness(4, 3, 4, 3), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock message = Message();
    private List<MatchLine> matchLines = [];

    public OrderWindow(Func<PatternDocument> document, Func<ICommand, string?> run, Action<string> openFile)
    {
        this.document = document;
        this.run = run;
        this.openFile = openFile;
        Setup(this, "Orden de producción", 620);
        var doc = Doc;
        var order = doc.Order ?? ProductionOrder.CreateDefault(doc);

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Lo que pide la fábrica sobre este modelo. Con «Hoja de orden» sale para imprimir; con «Pasar a la marcada», la marcada toma el ancho, las cantidades y las piezas de este tejido.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Res("MutedTextBrush"),
            Margin = new Thickness(0, 0, 0, 12),
        });

        // Orden y tejido.
        NumberBox.Text = order.Number;
        foreach (var f in doc.Model.Fabrics) FabricBox.Items.Add(f.Name);
        FabricBox.Text = order.Fabric;
        FabricBox.SelectionChanged += (_, _) =>
        {
            if (FabricBox.SelectedItem is string n && doc.Model.FabricNamed(n) is { } f) WidthBox.Text = Units.Format(f.WidthMm);
        };
        WidthBox.Text = Units.Format(order.WidthMm);
        LengthBox.Text = order.LengthMm is { } l ? Units.Format(l) : "";
        var top = new WrapPanel();
        top.Children.Add(Field("Número de orden", NumberBox, 150));
        top.Children.Add(Field("Tejido", FabricBox, 160));
        top.Children.Add(Field($"Ancho ({Units.Symbol})", WidthBox, 100));
        top.Children.Add(Field($"Largo disponible ({Units.Symbol}, opcional)", LengthBox, 150));
        panel.Children.Add(Card(Stack(Heading("Orden y tejido"), top,
            doc.Model.Fabrics.Count == 0 ? Hint("El modelo no tiene tejidos: añádelos en Producción › Modelo para elegirlos de la lista.") : new TextBlock())));

        // Límites del tendido.
        MaxSpreadBox.Text = order.MaxSpreadMm is { } s ? Units.Format(s) : "";
        MaxPliesBox.Text = order.MaxPlies?.ToString(Es) ?? "";
        MinEfficiencyBox.Text = order.MinEfficiencyPct?.ToString("0.#", Es) ?? "";
        GapBox.Text = Units.Format(order.GapMm);
        var limits = new WrapPanel();
        limits.Children.Add(Field($"Largo máx. de tendido ({Units.Symbol})", MaxSpreadBox, 150));
        limits.Children.Add(Field("Capas máximas", MaxPliesBox, 110));
        limits.Children.Add(Field("Aprovechamiento mín. (%)", MinEfficiencyBox, 150));
        limits.Children.Add(Field($"Separación piezas ({Units.Symbol})", GapBox, 130));
        oneWay.IsChecked = order.Direction == FabricDirection.OneWay;
        bothWays.IsChecked = order.Direction == FabricDirection.BothWays;
        panel.Children.Add(Card(Stack(Heading("Tendido"), limits, Caption("Dirección del tejido"), oneWay, bothWays,
            Hint("Los límites vacíos no se aplican."))));

        // Casado.
        matchNone.IsChecked = order.Match == MatchKind.None;
        matchStripes.IsChecked = order.Match == MatchKind.Stripes;
        matchPlaid.IsChecked = order.Match == MatchKind.Plaid;
        var kinds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        kinds.Children.Add(matchNone);
        kinds.Children.Add(matchStripes);
        kinds.Children.Add(matchPlaid);
        matchLines = [.. order.MatchLines];
        RefreshMatch();
        panel.Children.Add(Card(Stack(Heading("Casado de cuadro o raya"), kinds, matchRows,
            Hint("Para marcar en qué línea casa cada pieza: Línea de casado y clic en la línea. Cada cuánto se repite la raya se pone en la marcada, en «Tela y permisos»."))));

        // Cantidades por talla.
        var grid = new WrapPanel();
        foreach (var n in doc.CutSizes.Names)
        {
            var box = Box(order.QuantityOf(n) == 0 ? "" : order.QuantityOf(n).ToString(Es), 64);
            box.TextAlignment = TextAlignment.Right;
            box.TextChanged += (_, _) => RefreshTotal();
            Quantities[n] = box;
            grid.Children.Add(Field(n == doc.CutSizes.BaseName ? $"{n} (base)" : n, box, 74));
        }
        RefreshTotal();
        panel.Children.Add(Card(Stack(Heading("Cantidad por talla"), grid, total)));

        notes.Text = order.Notes;
        panel.Children.Add(Card(Stack(Heading("Notas"), notes)));

        panel.Children.Add(message);
        var bar = new DockPanel { LastChildFill = false };
        var close = new Button { Content = "Cerrar", IsCancel = true, Padding = new Thickness(16, 5, 16, 5) };
        var save = PrimaryBtn("Guardar", () => Apply(), "Guardar la orden (Ctrl+Z lo deshace)");
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(save, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(save);
        bar.Children.Add(Btn("Hoja de orden…", SaveSheet, "Guardar la hoja para imprimir (se abre en el navegador; desde ahí, Imprimir o Guardar como PDF)"));
        bar.Children.Add(Btn("Pasar a la marcada", ToMarker, "La marcada toma el ancho, las cantidades por talla y las piezas de este tejido"));
        if (doc.Order is not null) bar.Children.Add(Btn("Quitar orden", RemoveOrder, "Borrar la orden (Ctrl+Z la recupera)"));
        panel.Children.Add(bar);
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = SystemParameters.WorkArea.Height - 80,
            Content = new Border { Padding = new Thickness(18), Child = panel },
        };
    }

    private PatternDocument Doc => document();

    private static StackPanel Stack(params UIElement[] items)
    {
        var p = new StackPanel();
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private void RefreshTotal()
    {
        var sum = Quantities.Values.Sum(b => int.TryParse(b.Text.Trim(), NumberStyles.Integer, Es, out var q) && q > 0 ? q : 0);
        total.Text = $"Total: {sum} {(sum == 1 ? "prenda" : "prendas")}";
    }

    private void RefreshMatch()
    {
        matchRows.Children.Clear();
        var doc = Doc;
        if (matchLines.Count == 0)
        {
            matchRows.Children.Add(new TextBlock { Text = "Sin líneas de casado.", Foreground = Res("MutedTextBrush") });
            return;
        }
        foreach (var m in matchLines.ToArray())
        {
            var piece = doc.FindPiece(m.PieceId)?.Name ?? "?";
            var line = doc.FindLine(m.LineId);
            var ends = line is null ? "?" : $"{doc.FindPoint(line.StartPointId)?.Name} → {doc.FindPoint(line.EndPointId)?.Name}";
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var remove = Btn("Quitar", () =>
            {
                matchLines.Remove(m);
                RefreshMatch();
            });
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(new TextBlock { Text = $"{piece} · línea {ends}" + (m.Number > 0 ? $" · con las de número {m.Number}" : " · con la raya de la tela"), VerticalAlignment = VerticalAlignment.Center });
            matchRows.Children.Add(row);
        }
    }

    private bool Optional(TextBox box, string what, out double? mm)
    {
        mm = null;
        if (box.Text.Trim().Length == 0) return true;
        if (!Units.TryParse(box.Text, out var v))
        {
            Note(message, $"«{what}» no es un número.", error: true);
            return false;
        }
        mm = v;
        return true;
    }

    /// <summary>Lee la ventana y guarda la orden. Devuelve false (y lo explica) si algo no vale.</summary>
    internal bool Apply()
    {
        var doc = Doc;
        if (!Units.TryParse(WidthBox.Text, out var width))
        {
            Note(message, "El ancho de la tela no es un número. Escribe, por ejemplo, 150", error: true);
            return false;
        }
        if (!Optional(LengthBox, "Largo disponible", out var length) || !Optional(MaxSpreadBox, "Largo máximo de tendido", out var spread)) return false;
        if (!Units.TryParse(GapBox.Text.Trim().Length == 0 ? "0" : GapBox.Text, out var gap))
        {
            Note(message, "La separación entre piezas no es un número.", error: true);
            return false;
        }
        int? plies = null;
        if (MaxPliesBox.Text.Trim().Length > 0)
        {
            if (!int.TryParse(MaxPliesBox.Text.Trim(), NumberStyles.Integer, Es, out var p))
            {
                Note(message, "Las capas máximas tienen que ser un número entero.", error: true);
                return false;
            }
            plies = p;
        }
        double? efficiency = null;
        if (MinEfficiencyBox.Text.Trim().Length > 0)
        {
            if (!double.TryParse(MinEfficiencyBox.Text.Trim().TrimEnd('%').Trim(), NumberStyles.Float, Es, out var e))
            {
                Note(message, "El aprovechamiento mínimo tiene que ser un número (por ejemplo 82,5).", error: true);
                return false;
            }
            efficiency = e;
        }
        var quantities = new Dictionary<string, int>();
        foreach (var (size, box) in Quantities)
        {
            var t = box.Text.Trim();
            if (t.Length == 0) continue;
            if (!int.TryParse(t, NumberStyles.Integer, Es, out var q))
            {
                Note(message, $"La cantidad de la talla {size} tiene que ser un número entero.", error: true);
                return false;
            }
            if (q != 0) quantities[size] = q;
        }
        var match = matchPlaid.IsChecked == true ? MatchKind.Plaid : matchStripes.IsChecked == true ? MatchKind.Stripes : MatchKind.None;
        var order = new ProductionOrder(NumberBox.Text.Trim(), FabricBox.Text.Trim(), width, length, spread, plies, efficiency, gap,
            bothWays.IsChecked == true ? FabricDirection.BothWays : FabricDirection.OneWay, match,
            match == MatchKind.None ? [] : matchLines, quantities, notes.Text.Trim());
        if (run(new SetOrderCommand(order)) is { } error)
        {
            Note(message, error, error: true);
            return false;
        }
        Note(message, "Orden guardada.");
        return true;
    }

    private void SaveSheet()
    {
        if (!Apply()) return;
        var doc = Doc;
        var name = doc.Order!.Number.Length > 0 ? $"Orden {doc.Order.Number}" : "Orden de produccion";
        name = string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' ? c : '_'));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Página para imprimir|*.html", FileName = name + ".html" };
        if (dialog.ShowDialog(this) != true) return;
        File.WriteAllText(dialog.FileName, OrderSheet.Html(doc, doc.Order, DateTime.Now), new UTF8Encoding(true));
        Note(message, $"Hoja guardada en {Path.GetFileName(dialog.FileName)}. Se abre en el navegador: desde ahí, Imprimir (o Guardar como PDF).");
        openFile(dialog.FileName);
    }

    /// <summary>Guarda la orden y la lleva a la marcada.</summary>
    internal void ToMarker()
    {
        if (!Apply()) return;
        if (run(new OrderToMarkerCommand()) is { } error)
        {
            Note(message, error, error: true);
            return;
        }
        var rows = Cutting.PiecesToCut(Doc, Doc.Order!);
        Note(message, $"Marcada lista: ancho {Units.Format(Doc.Order!.WidthMm)} {Units.Symbol} y {rows.Sum(r => r.Total)} piezas de {Doc.Order.Fabric}. Ábrela en la pestaña Marcada.");
    }

    private void RemoveOrder()
    {
        if (run(new SetOrderCommand(null)) is { } error) Note(message, error, error: true);
        else Close();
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
