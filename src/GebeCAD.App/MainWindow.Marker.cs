using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;

namespace GebeCAD.App;

/// <summary>Modo Marcada: selector Patrón | Marcada y panel derecho (orden, bandeja, pieza, resultado).</summary>
public partial class MainWindow
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
    private bool markerMode;

    private void Mode_Checked(object? sender, RoutedEventArgs e)
    {
        if (tools is null) return;
        markerMode = MarkerModeButton.IsChecked == true;
        tools[currentTool].Cancel();
        MarkerArea.CancelHold();

        Surface.Visibility = markerMode ? Visibility.Collapsed : Visibility.Visible;
        MarkerArea.Visibility = markerMode ? Visibility.Visible : Visibility.Collapsed;
        RailBorder.Visibility = markerMode ? Visibility.Collapsed : Visibility.Visible;
        GradingToggle.IsEnabled = !markerMode;
        MessageText.Text = "";

        if (markerMode)
        {
            MarkerArea.UpdateLayout();
            MarkerArea.FitToFabric();
            MarkerArea.Focus();
            if (editor.Document.Pieces.Count == 0)
                ShowResult("Todavía no hay piezas. Crea alguna en «Patrón» para poder colocarla en la marcada.");
        }
        else
        {
            BuildToolInputs(tools[currentTool].Inputs);
            Surface.Focus();
        }
        OnEditorChanged();
        CommandStateChanged?.Invoke();
    }

    /// <summary>Panel derecho de la marcada. No se reconstruye mientras se escribe en uno de sus campos.</summary>
    private void BuildMarkerPanel()
    {
        if (!markerMode || MarkerPanel.IsKeyboardFocusWithin) return;
        MarkerPanel.Children.Clear();
        var doc = editor.Document;
        var marker = doc.Marker;

        // Orden de marcada
        var order = new StackPanel();
        order.Children.Add(CardHeading("Orden de marcada"));
        order.Children.Add(Field($"Ancho de la tela ({Units.Symbol})"));
        var widthBox = new TextBox { Text = Units.Format(marker.FabricWidthMm), Margin = new Thickness(0, 0, 0, 10) };
        order.Children.Add(widthBox);

        order.Children.Add(Field("Cantidad por talla"));
        var sizeBoxes = new List<TextBox>();
        var sizesGrid = TwoColumnGrid();
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var box = new TextBox { Text = marker.QuantityOf(k).ToString(Spanish), Margin = new Thickness(8, 0, 0, 4), Width = 70, HorizontalAlignment = HorizontalAlignment.Left };
            AddRow(sizesGrid, doc.Sizes.Names[k] + (k == doc.Sizes.BaseIndex ? " (base)" : ""), box);
            sizeBoxes.Add(box);
        }
        order.Children.Add(sizesGrid);

        var copyBoxes = new List<(int PieceId, TextBox Box)>();
        if (doc.Pieces.Count > 0)
        {
            order.Children.Add(Field("Piezas por prenda", top: 8));
            var piecesGrid = TwoColumnGrid();
            foreach (var piece in doc.Pieces)
            {
                var box = new TextBox { Text = marker.CopiesOf(piece.Id).ToString(Spanish), Margin = new Thickness(8, 0, 0, 4), Width = 70, HorizontalAlignment = HorizontalAlignment.Left };
                AddRow(piecesGrid, piece.Name, box);
                copyBoxes.Add((piece.Id, box));
            }
            order.Children.Add(piecesGrid);
        }
        var apply = new Button { Content = "Aplicar orden", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 8, 0, 0) };
        apply.Click += (_, _) => ApplyMarkerOrder(widthBox, sizeBoxes, copyBoxes);
        order.Children.Add(apply);
        MarkerPanel.Children.Add(Card(order));

        MarkerPanel.Children.Add(Card(BuildMarkerSettings(marker)));

        // Bandeja (las piezas ya colocadas no salen aquí)
        var pending = MarkerGeometry.Unplaced(doc, marker);
        var tray = new StackPanel();
        tray.Children.Add(CardHeading(pending.Count == 0 ? "Bandeja" : $"Bandeja · {pending.Count} pendiente{(pending.Count == 1 ? "" : "s")}"));
        if (pending.Count == 0)
        {
            tray.Children.Add(new TextBlock
            {
                Text = MarkerGeometry.RequiredInstances(doc, marker).Count == 0
                    ? "La orden no pide ninguna pieza. Pon cantidades por talla y pulsa «Aplicar orden»."
                    : "Todas las piezas están colocadas.",
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("MutedTextBrush"),
            });
        }
        else
        {
            tray.Children.Add(new TextBlock { Text = "Haz clic en una pieza y después en la tela.", Foreground = (Brush)FindResource("MutedTextBrush"), Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
            // Una entrada por pieza y talla, con cuántas faltan (se coge la siguiente).
            var wrap = new WrapPanel();
            var groups = pending.GroupBy(i => (i.PieceId, i.SizeIndex)).ToArray();
            foreach (var g in groups.Take(80))
            {
                var name = doc.FindPiece(g.Key.PieceId)!.Name;
                var count = g.Count();
                var button = new Button { Content = $"{name} · {doc.Sizes.Names[g.Key.SizeIndex]}" + (count > 1 ? $"  ×{count}" : ""), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 3, 10, 3), Tag = "bandeja" };
                var first = g.First();
                button.Click += (_, _) =>
                {
                    MarkerArea.Hold(first);
                    UpdateHint();
                };
                wrap.Children.Add(button);
            }
            tray.Children.Add(wrap);
            if (groups.Length > 80) tray.Children.Add(new TextBlock { Text = $"… y {groups.Length - 80} más.", Foreground = (Brush)FindResource("MutedTextBrush") });
        }
        MarkerPanel.Children.Add(Card(tray));

        // Pieza seleccionada
        if (MarkerArea.SelectedIndex is int sel && sel < marker.Placements.Count && doc.FindPiece(marker.Placements[sel].Instance.PieceId) is { } selPiece)
        {
            var p = marker.Placements[sel];
            var selected = new StackPanel();
            selected.Children.Add(CardHeading("Pieza seleccionada"));
            selected.Children.Add(new TextBlock
            {
                Text = $"{selPiece.Name} · talla {doc.Sizes.Names[p.Instance.SizeIndex]}" + (p.Rotated180 ? " · girada 180°" : "") + (p.Flipped ? " · volteada" : ""),
                FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TealBrush"), Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap,
            });
            // Pieza a borde y pieza a pieza (lo más corto, entre líneas de corte).
            var (bottom, top, start, end) = MarkerGeometry.EdgeDistances(doc, marker, sel);
            var near = MarkerGeometry.NearestPiece(doc, marker, sel);
            string Cm(double mm) => $"{Units.Format(mm)} {Units.Symbol}";
            selected.Children.Add(new TextBlock
            {
                Text = $"Al orillo de abajo: {Cm(bottom)}\nAl orillo de arriba: {Cm(top)}\nAl inicio de la marcada: {Cm(start)}\nAl final de la marcada: {Cm(end)}"
                    + (near is { } n ? $"\nA la pieza más cercana: {Cm(n.Distance)} ({doc.FindPiece(marker.Placements[n.Index].Instance.PieceId)!.Name} · {doc.Sizes.Names[marker.Placements[n.Index].Instance.SizeIndex]})" : ""),
                LineHeight = 20, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap,
            });
            if (MarkerGeometry.Issues(doc, marker).TryGetValue(sel, out var why))
                selected.Children.Add(new TextBlock { Text = "Ojo: " + why + ".", Foreground = DialogParts.Res("ErrorBrush"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            var actions = new WrapPanel();
            actions.Children.Add(ActionButton("Girar 180° (R)", MarkerArea.RotateSelectedOrHeld));
            actions.Children.Add(ActionButton("Voltear (F)", MarkerArea.FlipSelectedOrHeld));
            actions.Children.Add(ActionButton("Arrimar (B)", MarkerArea.BumpSelected));
            actions.Children.Add(ActionButton("A la bandeja (Supr)", MarkerArea.ReturnSelectedToTray));
            selected.Children.Add(actions);
            MarkerPanel.Children.Add(Card(selected));
        }

        // Resultado (0.21: datos de la marcada y avisos con su motivo)
        var stats = MarkerGeometry.Stats(doc, marker);
        var placed = MarkerGeometry.ValidPlacements(doc, marker).Count;
        var required = MarkerGeometry.RequiredInstances(doc, marker).Count;
        var issues = MarkerGeometry.Issues(doc, marker);
        string M(double mm) => (mm / 1000).ToString("0.000", Spanish) + " m";
        var result = new StackPanel();
        result.Children.Add(CardHeading("Datos de la marcada"));
        var text = (marker.Options.Code.Length > 0 ? $"Código: {marker.Options.Code}\n" : "")
            + $"Largo usado: {M(stats.LengthMm)}\n"
            + $"Ancho: {Units.Format(marker.FabricWidthMm)} {Units.Symbol}" + (marker.Options.Tubular ? " (tubular, ancho plano)" : "") + "\n"
            + $"Aprovechamiento: {stats.EfficiencyPct.ToString("0.0", Spanish)} %\n"
            + $"Prendas en la marcada: {stats.Garments}\n"
            + (stats.Garments > 0 ? $"Consumo por prenda: {M(stats.PerGarmentMm)}\n" : "")
            + (stats.Plies is int plies ? $"Capas para la orden: {plies}\nTela total: {M(stats.TotalFabricMm!.Value)}\n" : "")
            + $"Piezas colocadas: {placed} de {required}";
        result.Children.Add(new TextBlock { Text = text, LineHeight = 20, TextWrapping = TextWrapping.Wrap });
        foreach (var w in stats.Warnings)
            result.Children.Add(new TextBlock { Text = w, Foreground = DialogParts.Res("WarnBrush"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        if (issues.Count > 0)
        {
            var list = string.Join("\n", issues.OrderBy(kv => kv.Key).Take(6).Select(kv =>
            {
                var pl = marker.Placements[kv.Key];
                return $"• {doc.FindPiece(pl.Instance.PieceId)?.Name} · {doc.Sizes.Names[pl.Instance.SizeIndex]}: {kv.Value}";
            }));
            if (issues.Count > 6) list += $"\n… y {issues.Count - 6} más.";
            result.Children.Add(new TextBlock
            {
                Text = $"{issues.Count} pieza{(issues.Count == 1 ? " con problema" : "s con problemas")} (en rojo):\n{list}",
                Foreground = DialogParts.Res("ErrorBrush"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
            });
        }
        var bump = new CheckBox
        {
            Content = new TextBlock { Text = "Arrimar a la izquierda al dejar una pieza", TextWrapping = TextWrapping.Wrap },
            IsChecked = MarkerArea.AutoBump, Margin = new Thickness(0, 10, 0, 0),
        };
        bump.Checked += (_, _) => MarkerArea.AutoBump = true;
        bump.Unchecked += (_, _) => MarkerArea.AutoBump = false;
        result.Children.Add(bump);
        MarkerPanel.Children.Add(Card(result));
    }

    /// <summary>Ajustes de la marcada (0.21): código, separaciones, tubular, giros y límites del tendido.</summary>
    private StackPanel BuildMarkerSettings(Marker marker)
    {
        var o = marker.Options;
        var panel = new StackPanel { Tag = "ajustes" };
        panel.Children.Add(CardHeading("Ajustes de la marcada"));
        TextBox Box(string text) => new() { Text = text, Margin = new Thickness(8, 0, 0, 4), Width = 90, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(Field("Código"));
        var codeRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var code = new TextBox { Text = o.Code };
        var suggest = ActionButton("Sugerir", () => code.Text = MarkerGeometry.SuggestCode(editor.Document, editor.Document.Marker, DateTime.Now));
        suggest.Margin = new Thickness(6, 0, 0, 0);
        suggest.ToolTip = "Referencia, tejido, ancho, tallas y fecha";
        DockPanel.SetDock(suggest, Dock.Right);
        codeRow.Children.Add(suggest);
        codeRow.Children.Add(code);
        panel.Children.Add(codeRow);

        var grid = TwoColumnGrid();
        var gap = Box(Units.Format(o.GapMm));
        gap.ToolTip = "Separación mínima entre piezas";
        var selvedge = Box(Units.Format(o.SelvedgeMm));
        selvedge.ToolTip = "Tela que se deja sin usar junto a cada orillo";
        AddRow(grid, $"Separación ({Units.Symbol})", gap);
        AddRow(grid, $"Resguardo orillo ({Units.Symbol})", selvedge);
        panel.Children.Add(grid);
        CheckBox Check(string text, bool value, string tip) => new() { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = value, Margin = new Thickness(0, 4, 0, 0), ToolTip = tip };
        var tubular = Check("Tejido tubular (bloque sin fin: los bordes son dobleces)", o.Tubular, "El ancho es el del tubo plano; no hay orillos, así que no se deja resguardo");
        var rotate = Check("Se puede girar 180° (tela de dos sentidos)", o.Rotate180Allowed, "Sin dibujo, pelo ni brillo con dirección");
        var flip = Check("Se puede voltear (igual por las dos caras)", o.FlipAllowed, "Para cortar el par (izquierda y derecha) volteando la pieza");
        panel.Children.Add(tubular);
        panel.Children.Add(rotate);
        panel.Children.Add(flip);

        panel.Children.Add(Field("Categoría de tendido", top: 10));
        var category = new ComboBox { IsEditable = true, Text = o.Category, Margin = new Thickness(0, 0, 0, 6) };
        foreach (var c in settings.MarkerCategories) category.Items.Add(c.Name);
        category.Text = o.Category;
        var limits = TwoColumnGrid();
        var plies = Box(o.MaxPlies?.ToString(Spanish) ?? "");
        var spread = Box(o.MaxSpreadMm is { } ms ? Units.Format(ms) : "");
        spread.ToolTip = "Largo máximo de tendido (lo que cabe en la mesa de corte)";
        AddRow(limits, "Capas máximas", plies);
        AddRow(limits, $"Largo máx. ({Units.Symbol})", spread);
        category.SelectionChanged += (_, _) =>
        {
            if (category.SelectedItem is string n && settings.MarkerCategories.FirstOrDefault(c => c.Name == n) is { } cat)
            {
                plies.Text = cat.MaxPlies?.ToString(Spanish) ?? "";
                spread.Text = cat.MaxSpreadMm is { } l ? Units.Format(l) : "";
            }
        };
        panel.Children.Add(category);
        panel.Children.Add(limits);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        bool Read(out MarkerSettings result)
        {
            result = o;
            if (!TryRead(gap, out var g) || !TryRead(selvedge, out var sv)) return false;
            int? p = null;
            if (plies.Text.Trim().Length > 0)
            {
                if (!int.TryParse(plies.Text.Trim(), NumberStyles.Integer, Spanish, out var pv))
                {
                    ShowMessage("Las capas máximas tienen que ser un número entero.");
                    return false;
                }
                p = pv;
            }
            double? l = null;
            if (spread.Text.Trim().Length > 0)
            {
                if (!TryRead(spread, out var lv)) return false;
                l = lv;
            }
            result = new MarkerSettings(code.Text.Trim(), g, sv, tubular.IsChecked == true, rotate.IsChecked == true, flip.IsChecked == true, category.Text.Trim(), p, l);
            return true;
        }
        var saveCategory = ActionButton("Guardar categoría", () =>
        {
            if (!Read(out var r)) return;
            if (r.Category.Length == 0)
            {
                ShowMessage("Escribe el nombre de la categoría (p. ej. «Punto fino» o «Vaquero»).");
                return;
            }
            settings.MarkerCategories = [.. settings.MarkerCategories.Where(c => c.Name != r.Category), new MarkerCategory { Name = r.Category, MaxPlies = r.MaxPlies, MaxSpreadMm = r.MaxSpreadMm }];
            settings.Save();
            ShowResult($"Categoría «{r.Category}» guardada en este equipo.");
            BuildMarkerPanel();
        });
        saveCategory.ToolTip = "Recordar estas capas y este largo para la categoría (en este ordenador)";
        var apply = ActionButton("Aplicar ajustes", () =>
        {
            if (!Read(out var r)) return;
            MarkerArea.Focus();
            Run(new SetMarkerCommand(editor.Document.Marker with { Settings = r }, "Ajustes de la marcada"));
            BuildMarkerPanel();
        });
        buttons.Children.Add(saveCategory);
        buttons.Children.Add(apply);
        panel.Children.Add(buttons);
        return panel;
    }

    private void ApplyMarkerOrder(TextBox widthBox, List<TextBox> sizeBoxes, List<(int PieceId, TextBox Box)> copyBoxes)
    {
        if (!TryRead(widthBox, out var width)) return;
        var quantities = new int[sizeBoxes.Count];
        for (var i = 0; i < sizeBoxes.Count; i++)
        {
            if (!int.TryParse(sizeBoxes[i].Text.Trim(), NumberStyles.Integer, Spanish, out quantities[i]))
            {
                ShowMessage("Las cantidades por talla deben ser números enteros, por ejemplo 2.");
                sizeBoxes[i].Focus();
                return;
            }
        }
        var copies = new Dictionary<int, int>();
        foreach (var (pieceId, box) in copyBoxes)
        {
            if (!int.TryParse(box.Text.Trim(), NumberStyles.Integer, Spanish, out var c))
            {
                ShowMessage("Las piezas por prenda deben ser números enteros, por ejemplo 2.");
                box.Focus();
                return;
            }
            if (c != 1) copies[pieceId] = c;
        }
        var draft = editor.Document.Marker with { FabricWidthMm = width, SizeQuantities = quantities, PieceCopies = copies };
        // Se quitan de la tela las piezas que la nueva orden ya no pide.
        var required = MarkerGeometry.RequiredInstances(editor.Document, draft).ToHashSet();
        draft = draft with { Placements = draft.Placements.Where(p => required.Contains(p.Instance)).ToArray() };
        MarkerArea.Focus();
        Run(new SetMarkerCommand(draft, "Orden de marcada"));
        MarkerArea.FitToFabric();
        BuildMarkerPanel();
    }

    private Border Card(UIElement content) => new() { Style = (Style)FindResource("Card"), Child = content };

    private TextBlock CardHeading(string text) => new() { Text = text, Style = (Style)FindResource("CardTitle") };

    private TextBlock Field(string text, double top = 0) =>
        new() { Text = text, Style = (Style)FindResource("FieldLabel"), Margin = new Thickness(0, top, 0, 3) };

    private static Button ActionButton(string text, Action action)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 3, 10, 3) };
        b.Click += (_, _) => action();
        return b;
    }

    private static Grid TwoColumnGrid()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        return g;
    }

    private static void AddRow(Grid grid, string label, UIElement editorElement)
    {
        var row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetRow(text, row);
        Grid.SetRow(editorElement, row);
        Grid.SetColumn(editorElement, 1);
        grid.Children.Add(text);
        grid.Children.Add(editorElement);
    }

    /// <summary>Prueba de humo de la marcada: orden, colocar piezas con arrimado, girar y comprobar el resultado.</summary>
    internal void RunMarkerSmokeTest()
    {
        MarkerModeButton.IsChecked = true;
        var doc = editor.Document;
        var draft = doc.Marker with { FabricWidthMm = 1500, SizeQuantities = Enumerable.Range(0, doc.Sizes.Count).Select(k => k == doc.Sizes.BaseIndex ? 2 : k == doc.Sizes.BaseIndex + 1 ? 1 : 0).ToArray() };
        if (editor.TryExecute(new SetMarkerCommand(draft, "Orden")) is { } error) throw new InvalidOperationException(error);
        var y = 50.0;
        foreach (var inst in MarkerGeometry.Unplaced(doc, doc.Marker))
        {
            MarkerArea.Hold(inst);
            if (!MarkerArea.DropAt(new Vec2(3000, y))) throw new InvalidOperationException("No se pudo colocar una pieza en la marcada.");
            y += 420;
        }
        MarkerArea.RotateSelectedOrHeld();
        if (MarkerGeometry.Unplaced(doc, doc.Marker).Count != 0) throw new InvalidOperationException("Quedaron piezas sin colocar.");
        if (MarkerGeometry.EfficiencyPercent(doc, doc.Marker) <= 0) throw new InvalidOperationException("El aprovechamiento no se calculó.");

        // 0.21: con una tela de un sentido no se puede girar 180° (se avisa y no se gira).
        if (editor.TryExecute(new SetMarkerCommand(doc.Marker with { Settings = doc.Marker.Options with { Rotate180Allowed = false, GapMm = 5, Code = "PRUEBA" } }, "Ajustes")) is { } settingsError)
            throw new InvalidOperationException(settingsError);
        var sel = MarkerArea.SelectedIndex ?? throw new InvalidOperationException("Marcada: no quedó ninguna pieza elegida.");
        if (doc.Marker.Placements[sel].Rotated180) MarkerArea.RotateSelectedOrHeld();
        MarkerArea.RotateSelectedOrHeld();
        if (doc.Marker.Placements[sel].Rotated180) throw new InvalidOperationException("Marcada: se giró 180° una pieza en una tela de un sentido.");
        if (MarkerGeometry.Stats(doc, doc.Marker).Garments <= 0) throw new InvalidOperationException("Marcada: no salen las prendas.");
        BuildMarkerPanel();
        MarkerArea.FitToFabric();
        UpdateLayout();
    }

    internal void LeaveMarkerMode() => PatternModeButton.IsChecked = true;
}
