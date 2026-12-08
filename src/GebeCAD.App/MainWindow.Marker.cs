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

        // Bandeja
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
            var wrap = new WrapPanel();
            foreach (var inst in pending.Take(80))
            {
                var name = doc.FindPiece(inst.PieceId)!.Name;
                var button = new Button { Content = $"{name} · {doc.Sizes.Names[inst.SizeIndex]}", Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 3, 10, 3) };
                button.Click += (_, _) =>
                {
                    MarkerArea.Hold(inst);
                    UpdateHint();
                };
                wrap.Children.Add(button);
            }
            tray.Children.Add(wrap);
            if (pending.Count > 80) tray.Children.Add(new TextBlock { Text = $"… y {pending.Count - 80} más.", Foreground = (Brush)FindResource("MutedTextBrush") });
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
            var actions = new WrapPanel();
            actions.Children.Add(ActionButton("Girar 180° (R)", MarkerArea.RotateSelectedOrHeld));
            actions.Children.Add(ActionButton("Voltear (F)", MarkerArea.FlipSelectedOrHeld));
            actions.Children.Add(ActionButton("Arrimar (B)", MarkerArea.BumpSelected));
            actions.Children.Add(ActionButton("A la bandeja (Supr)", MarkerArea.ReturnSelectedToTray));
            selected.Children.Add(actions);
            MarkerPanel.Children.Add(Card(selected));
        }

        // Resultado
        var length = MarkerGeometry.Length(doc, marker);
        var efficiency = MarkerGeometry.EfficiencyPercent(doc, marker);
        var placed = MarkerGeometry.ValidPlacements(doc, marker).Count;
        var required = MarkerGeometry.RequiredInstances(doc, marker).Count;
        var problems = MarkerGeometry.Problems(doc, marker).Count;
        var result = new StackPanel();
        result.Children.Add(CardHeading("Resultado"));
        result.Children.Add(new TextBlock
        {
            Text = $"Largo: {Units.Format(length)} {Units.Symbol}\n" +
                   $"Ancho: {Units.Format(marker.FabricWidthMm)} {Units.Symbol}\n" +
                   $"Aprovechamiento: {efficiency.ToString("0.0", Spanish)} %\n" +
                   $"Piezas colocadas: {placed} de {required}",
            LineHeight = 20,
        });
        if (problems > 0)
            result.Children.Add(new TextBlock
            {
                Text = $"{problems} pieza{(problems == 1 ? " se solapa o se sale" : "s se solapan o se salen")} de la tela (en rojo).",
                Foreground = Brushes.Firebrick, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
            });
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
        MarkerArea.FitToFabric();
        UpdateLayout();
    }

    internal void LeaveMarkerMode() => PatternModeButton.IsChecked = true;
}
