using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Ui;
using GebeCAD.App.Chrome;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using SetMarkerCommand = GebeCAD.Core.Commands.SetMarkerCommand;

namespace GebeCAD.App;

/// <summary>Modo Marcada: su barra de arriba (0.42) y el panel derecho: cómo va, la bandeja, lo elegido, las prendas y los ajustes.</summary>
public partial class MainWindow
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
    private bool markerMode;
    private MarkerBar markerBar = null!;
    private PatternDocument? markerDoc;
    private bool panelQueued, settingsOpen;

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
        ShowBar();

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

    // ---------- Barra ----------

    /// <summary>Casilla de la barra: vale al salir de ella o con Intro; si lo escrito no sirve, vuelve lo que había.</summary>
    private TextBox BarBox(string name, Func<string> show, Func<string, bool> read)
    {
        var box = new TextBox { Text = show(), Width = 44, Height = 20, MinHeight = 0, Padding = new Thickness(4, 0, 4, 0), FontSize = 12, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        void Take()
        {
            if (!read(box.Text)) ShowMessage($"{name}: escribe un número mayor que cero.");
            box.Text = show();
        }
        box.LostKeyboardFocus += (_, _) => Take();
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            MarkerArea.Focus();
            e.Handled = true;
        };
        return box;
    }

    private void BuildMarkerBar()
    {
        var step = BarBox("Lo que mueve cada flecha", () => Units.Format(MarkerArea.StepMm), text =>
        {
            if (!Units.TryParse(text, out var mm) || mm <= 0 || mm > 5000) return false;
            MarkerArea.StepMm = mm;
            return true;
        });
        var tilt = BarBox("Grados que se inclina", () => MarkerArea.TiltDeg.ToString("0.##", Spanish), text =>
        {
            if (!double.TryParse(text.Trim().Replace('.', ','), NumberStyles.Float, Spanish, out var degrees) || !double.IsFinite(degrees) || degrees <= 0 || degrees > 180) return false;
            MarkerArea.TiltDeg = degrees;
            return true;
        });
        markerBar = new MarkerBar(IsChecked, Execute, target => filePanel.Show(target), ShowMarkerOf, step, tilt);
        CommandStateChanged += () => markerBar.Refresh();
    }

    /// <summary>Arriba, el menú de dibujar o la barra de la marcada, según lo que se esté haciendo.</summary>
    private void ShowBar()
    {
        if (markerBar is null || ribbon is null) return;
        ribbon.CloseMenu();
        RibbonTabsHost.Content = markerMode ? markerBar.TabsBar : ribbon.TabsBar;
        RibbonBodyHost.Content = markerMode ? markerBar.Body : ribbon.Body;
        if (markerMode) RefreshMarkerTabs();
        FitTabs();
    }

    private void RefreshMarkerTabs()
    {
        var doc = editor.Document;
        markerBar.ShowTabs([.. doc.MarkerFabrics.Select(f =>
        {
            var m = doc.MarkerOf(f);
            return new MarkerTab(f, m.Placements.Count == 0 ? "sin hacer" : MetresText(MarkerGeometry.Length(doc, m)));
        })], doc.Marker.Fabric);
    }

    private static string MetresText(double mm) => (mm / 1000).ToString("0.00", Spanish) + " m";

    /// <summary>Pasa a la marcada de ese tejido.</summary>
    internal void ShowMarkerOf(string fabric)
    {
        if (editor.Document.Marker.Fabric != fabric) editor.Document.ShowMarker(fabric);
        MarkerArea.ResetSelection();
        MarkerArea.FitToFabric();
        MarkerArea.Focus();
        OnEditorChanged();
    }

    /// <summary>Órdenes de la barra y de las teclas de la marcada.</summary>
    private void RunMarker(string id)
    {
        if (!markerMode) MarkerModeButton.IsChecked = true;
        ClearNotice();
        var doc = editor.Document;
        if (MarkerCatalog.Slides.FirstOrDefault(x => x.Id == id) is { Id: not null } slide) MarkerArea.Slide(slide.Dx, slide.Dy);
        else
            switch (id)
            {
                case "mkGarment": MarkerArea.LayDown(MarkerGeometry.PendingGarments(doc, doc.Marker).FirstOrDefault()?.Pieces ?? []); break;
                case "mkAllDown": MarkerArea.LayDown(MarkerGeometry.Unplaced(doc, doc.Marker)); break;
                case "mkCopy": CopyMarker(); break;
                case "mkTray":
                    if (CanDelete) MarkerArea.ReturnSelectedToTray();
                    else ShowMessage("Elige antes lo que quieres quitar de la tela.");
                    break;
                case "mkClear":
                    if (doc.Marker.Placements.Count == 0) ShowMessage("La tela ya está vacía.");
                    else Run(new SetMarkerCommand(doc.Marker with { Placements = [] }, "Vaciar la tela"));
                    break;
                case "mkAll": MarkerArea.SelectAll(); break;
                case "mkHalf": MarkerArea.Turn(180); break;
                case "mkFlip": MarkerArea.FlipSelectedOrHeld(); break;
                case "mkStraight": MarkerArea.Straighten(); break;
                case "mkLeft90": MarkerArea.Turn(90); break;
                case "mkRight90": MarkerArea.Turn(-90); break;
                case "mkTiltLeft": MarkerArea.Turn(MarkerArea.TiltDeg); break;
                case "mkTiltRight": MarkerArea.Turn(-MarkerArea.TiltDeg); break;
                case "mkGroup": MarkerArea.GroupSelected(); break;
                case "mkUngroup": MarkerArea.UngroupSelected(); break;
                case "mkFlaw": MarkerArea.ToggleFlaw(); break;
                case "mkSlideOnDrop": MarkerArea.AutoBump = !MarkerArea.AutoBump; break;
                case "mkOverride": MarkerArea.Override = !MarkerArea.Override; break;
            }
        CommandStateChanged?.Invoke();
        MarkerArea.Focus();
    }

    /// <summary>El aviso de lo anterior ya no viene a cuento.</summary>
    private void ClearNotice()
    {
        MessageText.Text = "";
        toast.Hide();
    }

    /// <summary>Teclas de la marcada: se atienden aunque el foco esté en la barra o en el panel, menos al escribir en una casilla.</summary>
    private bool MarkerKey(KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem) return false;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A)
        {
            MarkerArea.SelectAll();
            return true;
        }
        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return false;
        switch (e.Key)
        {
            case Key.D0: MarkerArea.FitToFabric(); return true;
            case Key.OemPlus: ZoomActive(1.25); return true;
            case Key.OemMinus: ZoomActive(0.8); return true;
            case Key.G when Keyboard.Modifiers == ModifierKeys.None: RunMarker("mkGarment"); return true;
        }
        ClearNotice();
        // Con el foco en un botón, las flechas y demás siguen siendo de la marcada.
        if (!MarkerArea.PressKey(e.Key, Keyboard.Modifiers)) return false;
        MarkerArea.Focus();
        CommandStateChanged?.Invoke();
        return true;
    }

    private CopyMarkerWindow NewCopyMarkerWindow() => new(editor.Document,
        () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = FileFilter, CheckFileExists = true, InitialDirectory = PatternFolder };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        },
        path =>
        {
            try
            {
                return GebeCAD.Core.IO.GbcSerializer.Load(path);
            }
            catch (Exception ex) when (ex is GebeCAD.Core.IO.GbcFormatException or System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                ShowError($"No se puede abrir «{System.IO.Path.GetFileName(path)}».\n\n{ex.Message}");
                return null;
            }
        }) { Owner = this };

    private void CopyMarker()
    {
        if (MarkerGeometry.RequiredInstances(editor.Document, editor.Document.Marker).Count == 0)
        {
            ShowMessage("Esta marcada no pide ninguna pieza. Pon antes cuántas prendas lleva de cada talla.");
            return;
        }
        var window = NewCopyMarkerWindow();
        window.ShowDialog();
        if (window.Result is { } source) CopyFrom(source);
    }

    internal void CopyFrom(CopyMarkerWindow.Source source)
    {
        var doc = editor.Document;
        var (copied, left) = MarkerGeometry.CopyLayout(doc, doc.Marker, source.Doc, source.Marker);
        if (copied.Placements.Count == 0)
        {
            ShowMessage("No coincide ninguna pieza: se buscan por su nombre y, si no, por su categoría.");
            return;
        }
        if (editor.TryExecute(new SetMarkerCommand(copied, "Copiar otra marcada")) is { } error)
        {
            ShowMessage(error);
            return;
        }
        MarkerArea.ResetSelection();
        MarkerArea.FitToFabric();
        var clash = MarkerGeometry.Issues(doc, doc.Marker).Count;
        ShowResult($"{copied.Placements.Count} {(copied.Placements.Count == 1 ? "pieza colocada" : "piezas colocadas")}."
            + (left > 0 ? $" {(left == 1 ? "Queda 1" : $"Quedan {left}")} en la bandeja." : "") + (clash > 0 ? " Las que están en rojo se montan: arrímalas." : ""));
    }

    // ---------- Panel ----------

    /// <summary>Rehace el panel cuando acabe lo que se está haciendo: un solo cambio puede avisar varias veces.</summary>
    private void QueueMarkerPanel()
    {
        if (panelQueued) return;
        panelQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            panelQueued = false;
            BuildMarkerPanel();
        }, System.Windows.Threading.DispatcherPriority.Render);
    }

    /// <summary>Panel derecho de la marcada. No se reconstruye mientras se escribe en uno de sus campos.</summary>
    private void BuildMarkerPanel()
    {
        if (!markerMode || MarkerPanel.IsKeyboardFocusWithin) return;
        MarkerPanel.Children.Clear();
        var doc = editor.Document;
        var marker = doc.Marker;
        var (_, issues) = MarkerArea.Shapes(doc);
        MarkerPanel.Children.Add(Card(MarkerSummary(doc, marker, issues)));
        if (MarkerArea.SelectedFlaw is int flaw && flaw < marker.Flaws.Count) MarkerPanel.Children.Add(Card(FlawCard(marker, flaw)));
        if (MarkerArea.Selected is { Count: > 0 } chosen) MarkerPanel.Children.Add(Card(ChosenCard(doc, marker, chosen, issues)));
        MarkerPanel.Children.Add(Card(TrayCard(doc, marker)));
        MarkerPanel.Children.Add(Card(OrderCard(doc, marker)));
        var more = new Expander { Header = CardHeading("Ajustes de la marcada"), IsExpanded = settingsOpen, Content = BuildMarkerSettings(marker), HorizontalAlignment = HorizontalAlignment.Stretch };
        more.Expanded += (_, _) => settingsOpen = true;
        more.Collapsed += (_, _) => settingsOpen = false;
        MarkerPanel.Children.Add(Card(more));
    }

    private static string CmText(double mm) => $"{Units.Format(mm)} {Units.Symbol}";

    private static TextBlock Muted(string text, double top = 0) => new() { Text = text, FontSize = 12, Foreground = DialogParts.Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };

    private static TextBlock Strong(string text, string brush, double top = 6) => new() { Text = text, Foreground = DialogParts.Res(brush), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };

    /// <summary>Cómo va: el largo, la tela que se aprovecha y las piezas que faltan; debajo, lo demás y los avisos.</summary>
    private StackPanel MarkerSummary(PatternDocument doc, Marker marker, IReadOnlyDictionary<int, string> issues)
    {
        var stats = MarkerGeometry.Stats(doc, marker);
        var placed = MarkerGeometry.ValidPlacements(doc, marker).Count;
        var required = MarkerGeometry.RequiredInstances(doc, marker).Count;
        var card = new StackPanel();
        card.Children.Add(CardHeading($"Marcada de {marker.Fabric}"));
        var big = new DockPanel();
        var count = Muted($"{placed} de {required} piezas");
        count.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(count, Dock.Right);
        big.Children.Add(count);
        big.Children.Add(new TextBlock { Text = (stats.LengthMm / 1000).ToString("0.000", Spanish) + " m", FontSize = 22, FontWeight = FontWeights.SemiBold });
        card.Children.Add(big);
        var share = Math.Clamp(stats.EfficiencyPct / 100, 0, 1);
        var bar = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 4), ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) }, new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) } } };
        var back = new Border { Background = DialogParts.Res("SegmentBackBrush"), CornerRadius = new CornerRadius(3) };
        Grid.SetColumnSpan(back, 2);
        bar.Children.Add(back);
        bar.Children.Add(new Border { Background = DialogParts.Res("TealBrush"), CornerRadius = new CornerRadius(3) });
        card.Children.Add(bar);
        card.Children.Add(Muted($"Tela aprovechada: {stats.EfficiencyPct.ToString("0.0", Spanish)} %"));
        string M(double mm) => (mm / 1000).ToString("0.000", Spanish) + " m";
        card.Children.Add(Muted($"Ancho: {CmText(marker.FabricWidthMm)}" + (MarkerGeometry.SpreadName(marker.Options.Spread) is { } spread ? $" (tela {spread})" : "")
            + (stats.Garments > 0 ? $"\nPrendas: {stats.Garments}, a {M(stats.PerGarmentMm)} cada una" : "")
            + (stats.Plies is int plies ? $"\nCapas para la orden: {plies}\nTela en total: {M(stats.TotalFabricMm!.Value)}" : "")
            + (marker.Options.Code.Length > 0 ? $"\nCódigo: {marker.Options.Code}" : ""), 8));
        foreach (var w in stats.Warnings) card.Children.Add(Strong(w, "WarnBrush"));
        if (issues.Count > 0)
        {
            var list = string.Join("\n", issues.OrderBy(kv => kv.Key).Take(6).Select(kv =>
            {
                var p = marker.Placements[kv.Key].Instance;
                return $"• {doc.FindPiece(p.PieceId)?.Name} {doc.Sizes.Names[p.SizeIndex]}: {kv.Value}";
            }));
            if (issues.Count > 6) list += $"\n… y {issues.Count - 6} más.";
            card.Children.Add(Strong($"{issues.Count} {(issues.Count == 1 ? "pieza" : "piezas")} en rojo:\n{list}", "ErrorBrush"));
        }
        return card;
    }

    /// <summary>La bandeja: lo que falta por colocar, con su dibujo y el color de su talla.</summary>
    private StackPanel TrayCard(PatternDocument doc, Marker marker)
    {
        var pending = MarkerGeometry.Unplaced(doc, marker);
        var card = new StackPanel();
        card.Children.Add(CardHeading(pending.Count == 0 ? "Bandeja" : pending.Count == 1 ? "Bandeja: falta 1 pieza" : $"Bandeja: faltan {pending.Count} piezas"));
        if (pending.Count == 0)
        {
            card.Children.Add(Muted(MarkerGeometry.RequiredInstances(doc, marker).Count > 0 ? "Todas las piezas están en la tela."
                : doc.PiecesOnTable.Any() ? "No se pide ninguna pieza. Pon abajo cuántas prendas lleva de cada talla." : "Todavía no hay piezas en el patrón."));
            return card;
        }
        // Una casilla por pieza y talla, con cuántas faltan (se coge la siguiente).
        var tiles = new WrapPanel { Margin = new Thickness(0, 2, -6, 0) };
        var groups = pending.GroupBy(i => (i.PieceId, i.SizeIndex)).ToArray();
        foreach (var g in groups.Take(60))
        {
            var first = g.First();
            var name = doc.FindPiece(g.Key.PieceId)!.Name;
            var tile = new Button
            {
                Style = (Style)FindResource("PanelRowButton"), Tag = "bandeja", Focusable = true, Width = 78, Margin = new Thickness(0, 0, 3, 4), Padding = new Thickness(4), ToolTip = $"{name}, talla {doc.Sizes.Names[g.Key.SizeIndex]}: clic aquí y después en la tela",
                Content = new StackPanel
                {
                    Children =
                    {
                        new TrayPicture(MarkerGeometry.InstanceShape(doc, first), g.Key.SizeIndex, g.Count()) { Height = 44 },
                        new TextBlock { Text = name, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) },
                        new TextBlock { Text = doc.Sizes.Names[g.Key.SizeIndex], FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center },
                    },
                },
            };
            tile.Click += (_, _) => MarkerArea.Hold(first);
            tiles.Children.Add(tile);
        }
        card.Children.Add(tiles);
        if (groups.Length > 60) card.Children.Add(Muted($"… y {groups.Length - 60} más."));
        return card;
    }

    /// <summary>Lo elegido: sus datos y a qué distancia está de los bordes y de la pieza más cercana.</summary>
    private StackPanel ChosenCard(PatternDocument doc, Marker marker, IReadOnlyList<int> chosen, IReadOnlyDictionary<int, string> issues)
    {
        var card = new StackPanel();
        var united = marker.Placements[chosen[0]].Group is > 0 and var group && chosen.All(i => marker.Placements[i].Group == group);
        if (chosen.Count > 1)
        {
            card.Children.Add(CardHeading($"{chosen.Count} piezas {(united ? "unidas" : "elegidas")}"));
            var (min, max) = MarkerGeometry.BoxOf(doc, chosen.Select(i => marker.Placements[i]));
            card.Children.Add(Muted($"Ocupan {CmText(max.X - min.X)} de largo y {CmText(max.Y - min.Y)} de ancho."));
            card.Children.Add(Muted(united ? "Se mueven y giran como una sola." : "Al arrimarlas va cada una por su lado. Para que se muevan como una sola, únelas.", 6));
            return card;
        }
        var index = chosen[0];
        var p = marker.Placements[index];
        card.Children.Add(CardHeading($"{doc.FindPiece(p.Instance.PieceId)!.Name}, talla {doc.Sizes.Names[p.Instance.SizeIndex]}"));
        string[] how = [.. new[] { p.Rotated180 ? "media vuelta" : "", p.Flipped ? "volteada" : "", p.TiltDeg != 0 ? $"inclinada {MarkerGeometry.Degrees(Math.Abs(p.TiltDeg))} a la {(p.TiltDeg > 0 ? "izquierda" : "derecha")}" : "" }.Where(x => x.Length > 0)];
        if (how.Length > 0) card.Children.Add(Strong(char.ToUpper(how[0][0], Spanish) + string.Join(", ", how)[1..], "TealBrush", 0));
        var (bottom, top, start, end) = MarkerGeometry.EdgeDistances(doc, marker, index);
        var near = MarkerGeometry.NearestPiece(doc, marker, index);
        var distances = TwoColumnGrid();
        distances.Margin = new Thickness(0, 6, 0, 0);
        foreach (var (what, mm) in new[] { ("Al orillo de arriba", top), ("Al orillo de abajo", bottom), ("Al principio de la tela", start), ("Al final de la marcada", end) }) AddRow(distances, what, new TextBlock { Text = CmText(mm), Margin = new Thickness(8, 2, 0, 2) });
        if (near is { } n) AddRow(distances, $"A {doc.FindPiece(marker.Placements[n.Index].Instance.PieceId)!.Name} {doc.Sizes.Names[marker.Placements[n.Index].Instance.SizeIndex]}", new TextBlock { Text = CmText(n.Distance), Margin = new Thickness(8, 2, 0, 2) });
        card.Children.Add(distances);
        if (issues.TryGetValue(index, out var why)) card.Children.Add(Strong("Ojo: " + why + ".", "ErrorBrush"));
        return card;
    }

    /// <summary>La zona mala elegida, con sus medidas para escribirlas.</summary>
    private StackPanel FlawCard(Marker marker, int index)
    {
        var f = marker.Flaws[index];
        var card = new StackPanel();
        card.Children.Add(CardHeading("Zona mala"));
        card.Children.Add(Muted("Trozo de tela con una tara, donde no puede ir nada."));
        var grid = TwoColumnGrid();
        grid.Margin = new Thickness(0, 6, 0, 0);
        TextBox Box(double mm) => new() { Text = Units.Format(mm), Width = 80, Margin = new Thickness(8, 0, 0, 4) };
        var (x, length, y, width) = (Box(f.Min.X), Box(f.Max.X - f.Min.X), Box(f.Min.Y), Box(f.Max.Y - f.Min.Y));
        AddRow(grid, $"Desde el principio ({Units.Symbol})", x);
        AddRow(grid, $"Largo ({Units.Symbol})", length);
        AddRow(grid, $"Desde abajo ({Units.Symbol})", y);
        AddRow(grid, $"Ancho ({Units.Symbol})", width);
        card.Children.Add(grid);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(ActionButton("Quitar", MarkerArea.ReturnSelectedToTray));
        buttons.Children.Add(ActionButton("Aplicar", () =>
        {
            if (!TryRead(x, out var x1) || !TryRead(length, out var l) || !TryRead(y, out var y1) || !TryRead(width, out var w)) return;
            MarkerArea.Focus();
            var now = new FabricFlaw(new Vec2(x1, y1), new Vec2(x1 + l, y1 + w));
            Run(new SetMarkerCommand(editor.Document.Marker with { Flaws = [.. editor.Document.Marker.Flaws.Select((old, i) => i == index ? now : old)] }, "Zona mala"));
        }));
        card.Children.Add(buttons);
        return card;
    }

    /// <summary>Lo que lleva la marcada: ancho de tela, prendas de cada talla y piezas por prenda.</summary>
    private StackPanel OrderCard(PatternDocument doc, Marker marker)
    {
        var order = new StackPanel();
        order.Children.Add(CardHeading("Prendas y tela"));
        var widthBox = new TextBox { Text = Units.Format(marker.FabricWidthMm), Margin = new Thickness(8, 0, 0, 8), Width = 70 };
        var top = TwoColumnGrid();
        AddRow(top, $"Ancho de la tela ({Units.Symbol})", widthBox);
        order.Children.Add(top);

        order.Children.Add(Field("Prendas de cada talla"));
        var sizeBoxes = new List<TextBox>();
        var sizes = new WrapPanel { Margin = new Thickness(0, 0, -6, 0) };
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var box = new TextBox { Text = marker.QuantityOf(k).ToString(Spanish), Width = 44, TextAlignment = TextAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(box, $"Prendas de la talla {doc.Sizes.Names[k]}");
            sizes.Children.Add(new StackPanel
            {
                Margin = new Thickness(0, 0, 6, 6),
                Children = { new TextBlock { Text = doc.Sizes.Names[k], FontSize = 12, FontWeight = k == doc.Sizes.BaseIndex ? FontWeights.Bold : FontWeights.Normal, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 2) }, box },
            });
            sizeBoxes.Add(box);
        }
        order.Children.Add(sizes);

        var copyBoxes = new List<(int PieceId, TextBox Box)>();
        if (doc.PiecesOnTable.Any())
        {
            order.Children.Add(Field("Piezas por prenda", top: 4));
            var piecesGrid = TwoColumnGrid();
            foreach (var piece in doc.PiecesOnTable)
            {
                var box = new TextBox { Text = MarkerGeometry.CopiesOf(doc, marker, piece.Id).ToString(Spanish), Margin = new Thickness(8, 0, 0, 4), Width = 44, TextAlignment = TextAlignment.Center };
                AddRow(piecesGrid, piece.Name, box);
                copyBoxes.Add((piece.Id, box));
            }
            order.Children.Add(piecesGrid);
        }
        var apply = ActionButton("Aplicar", () => ApplyMarkerOrder(widthBox, sizeBoxes, copyBoxes));
        apply.HorizontalAlignment = HorizontalAlignment.Right;
        apply.Margin = new Thickness(0, 8, 0, 0);
        order.Children.Add(apply);
        return order;
    }

    /// <summary>Ajustes de la marcada (0.21): código, separaciones, tubular, giros y límites del tendido.</summary>
    private StackPanel BuildMarkerSettings(Marker marker)
    {
        var o = marker.Options;
        var panel = new StackPanel { Tag = "ajustes" };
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
        var maxTilt = Box(o.MaxTiltDeg.ToString("0.##", Spanish));
        maxTilt.ToolTip = "Cuánto se puede inclinar una pieza para encajarla mejor. Con 0, el hilo va siempre a lo largo de la tela";
        AddRow(grid, "Inclinar como mucho (°)", maxTilt);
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
            if (!double.TryParse(maxTilt.Text.Trim().TrimEnd('°').Replace('.', ','), NumberStyles.Float, Spanish, out var tilt))
            {
                ShowMessage("Los grados que se puede inclinar tienen que ser un número, por ejemplo 3.");
                return false;
            }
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
            result = new MarkerSettings(code.Text.Trim(), g, sv, tubular.IsChecked == true, rotate.IsChecked == true, flip.IsChecked == true, category.Text.Trim(), p, l) { MaxTiltDeg = tilt };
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
            // Lo que dice el modelo no se escribe: si cambia el modelo, la marcada va detrás.
            if (c != MarkerGeometry.CopiesOf(editor.Document, editor.Document.Marker with { PieceCopies = new Dictionary<int, int>() }, pieceId)) copies[pieceId] = c;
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
