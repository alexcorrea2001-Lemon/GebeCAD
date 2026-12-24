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
    private bool panelQueued;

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
            if (!read(box.Text)) ShowMessage($"{name}: ese número no vale.");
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
        markerBar = NewMarkerBar();
        CommandStateChanged += () => markerBar.Refresh();
    }

    private MarkerBar NewMarkerBar()
    {
        var step = BarBox("Lo que mueve cada flecha", () => Units.Format(MarkerArea.StepMm), text =>
        {
            if (!Units.TryParse(text, out var mm) || mm <= 0 || mm > 5000) return false;
            MarkerArea.StepMm = mm;
            return true;
        });
        var leave = BarBox("Lo que se deja al arrimar", () => Units.Format(MarkerArea.LeaveMm), text =>
        {
            if (!Units.TryParse(text, out var mm) || Math.Abs(mm) > 500) return false;
            MarkerArea.LeaveMm = mm;
            return true;
        });
        leave.ToolTip = "Lo que se deja entre las piezas al arrimarlas, además de la separación de siempre. Con un número negativo se montan esa medida, y salen en rojo";
        var tilt = BarBox("Grados que se inclina", () => MarkerArea.TiltDeg.ToString("0.##", Spanish), text =>
        {
            if (!double.TryParse(text.Trim().Replace('.', ','), NumberStyles.Float, Spanish, out var degrees) || !double.IsFinite(degrees) || degrees <= 0 || degrees > 180) return false;
            MarkerArea.TiltDeg = degrees;
            return true;
        });
        return new MarkerBar(IsChecked, Execute, target => filePanel.Show(target), ShowMarkerOf, step, leave, tilt);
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

    private void RefreshMarkerTabs() => ShowFabricsIn(markerBar);

    private void ShowFabricsIn(MarkerBar bar)
    {
        var doc = editor.Document;
        bar.ShowTabs([.. doc.MarkerKeys.Select(k =>
        {
            var m = doc.MarkerOf(k);
            return new Chrome.FabricTab(k, doc.NameOf(k), m.Placements.Count == 0 ? "sin hacer" : MetresText(MarkerGeometry.Length(doc, m)));
        })], doc.Marker.Key);
    }

    private static string MetresText(double mm) => (mm / 1000).ToString("0.00", Spanish) + " m";

    /// <summary>Pasa a esa marcada.</summary>
    internal void ShowMarkerOf(MarkerKey which)
    {
        if (editor.Document.Marker.Key != which) editor.Document.ShowMarker(which);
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
                case "mkAuto": PlaceAlone(); break;
                case "mkCompact": MarkerArea.Compact(); break;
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
                case "mkAlignTop": MarkerArea.Align(0, 1); break;
                case "mkAlignBottom": MarkerArea.Align(0, -1); break;
                case "mkAlignLeft": MarkerArea.Align(-1, 0); break;
                case "mkAlignRight": MarkerArea.Align(1, 0); break;
                case "mkRepeat": MarkerArea.Repeat(); break;
                case "mkRightOf": MarkerArea.ChooseRightOf(); break;
                case "mkFold": MarkerArea.FoldSelected(); break;
                case "mkSplit": SplitPiece(); break;
                case "mkJoin": MarkerArea.JoinSelected(); break;
                case "mkFabric": NewFabricWindow().ShowDialog(); break;
                case "mkFlaw": MarkerArea.ToggleFlaw(); break;
                case "mkModels": NewModelsWindow().ShowDialog(); break;
                case "mkRetouch": NewRetouchWindow()?.ShowDialog(); break;
                case "mkSides": NewSidesWindow()?.ShowDialog(); break;
                case "mkGuideAcross": MarkerArea.StartGuide(GuideKind.Across); break;
                case "mkGuideAlong": MarkerArea.StartGuide(GuideKind.Along); break;
                case "mkGuideFree": MarkerArea.StartGuide(GuideKind.Free); break;
                case "mkMirrorSides": MarkerArea.TurnOver(ends: false, sides: true); break;
                case "mkMirrorEnds": MarkerArea.TurnOver(ends: true, sides: false); break;
                case "mkMirrorBoth": MarkerArea.TurnOver(ends: true, sides: true); break;
                case "mkMeasure": MarkerArea.ToggleMeasure(); break;
                case "mkLabelsBasic": ShowLabels(MarkerLabels.Basic); break;
                case "mkLabelsPaper": ShowLabels(MarkerLabels.AsPaper); break;
                case "mkLabelsNone": ShowLabels(MarkerLabels.None); break;
                case "mkSlideOnDrop": MarkerArea.AutoBump = !MarkerArea.AutoBump; break;
                case "mkOnlyMarks":
                    MarkerArea.OnlyMarks = !MarkerArea.OnlyMarks;
                    MarkerArea.InvalidateVisual();
                    break;
                case "mkOverride": MarkerArea.Override = !MarkerArea.Override; break;
            }
        CommandStateChanged?.Invoke();
        MarkerArea.Focus();
    }

    private void ShowLabels(MarkerLabels labels)
    {
        (MarkerArea.Labels, MarkerArea.Paper) = (labels, settings.MarkerPlot ?? GebeCAD.Core.Output.MarkerPlot.Default);
        MarkerArea.InvalidateVisual();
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
            case Key.A when Keyboard.Modifiers == ModifierKeys.None: RunMarker("mkAuto"); return true;
        }
        ClearNotice();
        // Con el foco en un botón, las flechas y demás siguen siendo de la marcada.
        if (!MarkerArea.PressKey(e.Key, Keyboard.Modifiers)) return false;
        MarkerArea.Focus();
        CommandStateChanged?.Invoke();
        return true;
    }

    private string? PickPattern()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = FileFilter, CheckFileExists = true, InitialDirectory = PatternFolder };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    /// <summary>Lee otro patrón sin abrirlo aquí; si no se puede, lo dice.</summary>
    private PatternDocument? ReadPattern(string path)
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
    }

    private CopyMarkerWindow NewCopyMarkerWindow() => new(editor.Document, PickPattern, ReadPattern) { Owner = this };

    /// <summary>Otros modelos en la misma tela (0.51).</summary>
    private MarkerModelsWindow NewModelsWindow() => new(() => editor.Document, PickPattern, ReadPattern, (now, what) =>
    {
        if (editor.TryExecute(new GebeCAD.Core.Commands.SetGuestsCommand(now, what)) is { } error) return error;
        MarkerArea.ResetSelection();
        MarkerArea.FitToFabric();
        return null;
    }) { Owner = this };

    /// <summary>Arreglos solo para lo elegido (0.51), o null si no hay ninguno que valga.</summary>
    private MarkerRetouchWindow? NewRetouchWindow()
    {
        var doc = editor.Document;
        var chosen = MarkerArea.Selected;
        if (chosen.Count == 0)
        {
            ShowMessage("Elige antes la pieza que quieres retocar.");
            return null;
        }
        // Los que valen para todas las elegidas.
        var names = chosen.Select(i => MarkerGeometry.RetouchesFor(doc, doc.Marker.Placements[i].Instance.PieceId)).Aggregate((a, b) => [.. a.Intersect(b)]);
        if (names.Count == 0)
        {
            ShowMessage(chosen.Count == 1 ? "Esta pieza no tiene ningún arreglo. Prepáralo en «Largos y a medida» (en Patrón, pestaña Tallas): qué puntos mueve y hacia dónde."
                : "No hay ningún arreglo que valga para todas las piezas elegidas. Retócalas de una en una.");
            return null;
        }
        return new MarkerRetouchWindow(doc, chosen, names, MarkerArea.Retouch) { Owner = this };
    }

    private MarkerSidesWindow? NewSidesWindow()
    {
        var doc = editor.Document;
        if (MarkerArea.Selected is not { Count: > 0 } chosen || chosen.Select(i => doc.Marker.Placements[i].Instance.PieceId).Distinct().Count() > 1)
        {
            ShowMessage("Elige la pieza a la que le quieres poner el hueco, una sola.");
            return null;
        }
        return new MarkerSidesWindow(doc, doc.Marker.Placements[chosen[0]], marker => editor.TryExecute(new SetMarkerCommand(marker, "Hueco por lado"))) { Owner = this };
    }

    /// <summary>Colocación automática (0.44): su ventana busca y, si se acepta, la marcada queda como la que se ve en ella.</summary>
    private void PlaceAlone()
    {
        if (MarkerGeometry.RequiredInstances(editor.Document, editor.Document.Marker).Count == 0)
        {
            ShowMessage("Esta marcada no pide ninguna pieza. Pon antes cuántas prendas lleva de cada talla.");
            return;
        }
        NewAutoWindow().ShowDialog();
    }

    private MarkerAutoWindow NewAutoWindow() => new(editor.Document, marker =>
    {
        if (editor.TryExecute(new SetMarkerCommand(marker, "Colocar sola")) is { } error) return error;
        MarkerArea.ResetSelection();
        MarkerArea.FitToFabric();
        return null;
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
            // Después de pintar la tela: lo que se acaba de elegir se ve al momento y sus datos salen a continuación.
        }, System.Windows.Threading.DispatcherPriority.Input);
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
        if (MarkerArea.PlacingGuide is { } kind) MarkerPanel.Children.Add(Card(NewGuideCard(doc, marker, kind)));
        if (MarkerArea.SelectedGuide is int guide && guide < marker.Guides.Count) MarkerPanel.Children.Add(Card(GuideCard(marker, guide)));
        if (MarkerArea.Measuring) MarkerPanel.Children.Add(Card(MeasureCard()));
        if (MarkerArea.Selected is { Count: > 0 } chosen) MarkerPanel.Children.Add(Card(ChosenCard(doc, marker, chosen, issues)));
        MarkerPanel.Children.Add(Card(TrayCard(doc, marker)));
        MarkerPanel.Children.Add(Card(OrderCard(doc, marker)));
        MarkerPanel.Children.Add(Card(FabricCard(doc, marker)));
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
        card.Children.Add(CardHeading(doc.MarkersOf(marker.Fabric).Count is > 1 and var all ? $"Marcada {marker.Number} de {all} de {marker.Fabric}" : $"Marcada de {marker.Fabric}"));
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
            + (stats.Plies is int plies ? $"\nPara la orden: {(MarkerGeometry.PliesText(marker) is { Length: > 0 } each ? each : plies == 1 ? "1 capa" : $"{plies} capas")}\nTela en total: {M(stats.TotalFabricMm!.Value)}" : "")
            + (marker.Options.Code.Length > 0 ? $"\nCódigo: {marker.Options.Code}" : ""), 8));
        foreach (var w in stats.Warnings) card.Children.Add(Strong(w, "WarnBrush"));
        if (issues.Count > 0)
        {
            var list = string.Join("\n", issues.OrderBy(kv => kv.Key).Take(6).Select(kv =>
            {
                var p = marker.Placements[kv.Key].Instance;
                return $"• {doc.ForMarkers.PieceOf(p.PieceId).Name} {doc.ForMarkers.SizeName(p)}: {kv.Value}";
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
        // Una casilla por pieza y talla, con cuántas faltan (se coge la siguiente). Si hay varios modelos, cada uno con su nombre encima.
        var tiles = new WrapPanel { Margin = new Thickness(0, 2, -6, 0) };
        var groups = pending.GroupBy(i => (i.PieceId, i.SizeIndex, i.Part)).ToArray();
        var models = doc.ForMarkers.Models.ToDictionary(x => x.Number, x => x.Name);
        var shown = -1;
        foreach (var g in groups.Take(60))
        {
            var first = g.First();
            if (models.Count > 1 && MarkerBook.ModelOf(first) is var model && model != shown)
            {
                shown = model;
                tiles.Children.Add(new TextBlock { Text = models[model], Width = 240, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, tiles.Children.Count > 0 ? 6 : 0, 0, 3), TextTrimming = TextTrimming.CharacterEllipsis });
            }
            var name = doc.ForMarkers.PieceOf(g.Key.PieceId).Name + (g.Key.Part is { } part ? part.Second ? " (parte 2)" : " (parte 1)" : "");
            var tile = new Button
            {
                Style = (Style)FindResource("PanelRowButton"), Tag = "bandeja", Focusable = true, Width = 78, Margin = new Thickness(0, 0, 3, 4), Padding = new Thickness(4), ToolTip = $"{name}, talla {doc.ForMarkers.SizeName(first)}: clic aquí y después en la tela",
                Content = new StackPanel
                {
                    Children =
                    {
                        new TrayPicture(MarkerGeometry.InstanceShape(doc, marker, first), MarkerBook.ColorOf(first), g.Count()) { Height = 44 },
                        new TextBlock { Text = name, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 32, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) },
                        new TextBlock { Text = doc.ForMarkers.SizeName(first), FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center },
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
            var (min, max) = MarkerGeometry.BoxOf(doc, marker, chosen.Select(i => marker.Placements[i]));
            card.Children.Add(Muted($"Ocupan {CmText(max.X - min.X)} de largo y {CmText(max.Y - min.Y)} de ancho."));
            if (chosen.Count == 2) card.Children.Add(Strong($"Entre las dos hay {CmText(MarkerGeometry.Between(doc, marker, chosen[0], chosen[1]).Distance)}.", "TealBrush"));
            card.Children.Add(Muted(united ? "Se mueven y giran como una sola." : "Al arrimarlas va cada una por su lado. Para que se muevan como una sola, únelas.", 6));
            return card;
        }
        var index = chosen[0];
        var p = marker.Placements[index];
        card.Children.Add(CardHeading($"{doc.ForMarkers.PieceOf(p.Instance.PieceId).Name}, talla {doc.ForMarkers.SizeName(p.Instance)}"));
        if (doc.ForMarkers.Models.Count() > 1) card.Children.Add(Muted("De " + doc.ForMarkers.Models.First(x => x.Number == MarkerBook.ModelOf(p.Instance)).Name));
        string[] how = [.. new[] { p.Folded ? "media, en el doblez" : p.Instance.Part is { } part ? $"parte {(part.Second ? 2 : 1)} de 2" : "", p.Rotated180 ? "media vuelta" : "", p.Flipped ? "volteada" : "", p.TiltDeg != 0 ? $"inclinada {MarkerGeometry.Degrees(Math.Abs(p.TiltDeg))} a la {(p.TiltDeg > 0 ? "izquierda" : "derecha")}" : "" }.Where(x => x.Length > 0)];
        if (how.Length > 0) card.Children.Add(Strong(char.ToUpper(how[0][0], Spanish) + string.Join(", ", how)[1..], "TealBrush", 0));
        if (p.Retouch is { } retouch)
            card.Children.Add(Strong("Retocada: " + string.Join(", ", retouch.Amounts.Select(a => $"{a.Key} {(a.Value > 0 ? "+" : "−")}{CmText(Math.Abs(a.Value))}")), "TealBrush", 2));
        if (marker.Limits.GetValueOrDefault(p.Instance.PieceId)?.Sides is { } sides)
            card.Children.Add(Muted((sides.Cut ? "Se corta en bloque, más grande: " : "Guarda sitio: ") + string.Join(", ",
                new[] { (sides.Start, "a la izquierda"), (sides.End, "a la derecha"), (sides.Bottom, "abajo"), (sides.Top, "arriba") }.Where(x => x.Item1 > 0).Select(x => $"{CmText(x.Item1)} {x.Item2}")) + ".", 2));
        var (bottom, top, start, end) = MarkerGeometry.EdgeDistances(doc, marker, index);
        var near = MarkerGeometry.NearestPiece(doc, marker, index);
        var distances = TwoColumnGrid();
        distances.Margin = new Thickness(0, 6, 0, 0);
        foreach (var (what, mm) in new[] { ("Al borde de arriba", top), ("Al borde de abajo", bottom), ("Al principio de la tela", start), ("Al final de la marcada", end) }) AddRow(distances, what, new TextBlock { Text = CmText(mm), Margin = new Thickness(8, 2, 0, 2) });
        if (near is { } n) AddRow(distances, $"A {doc.ForMarkers.PieceOf(marker.Placements[n.Index].Instance.PieceId).Name} {doc.ForMarkers.SizeName(marker.Placements[n.Index].Instance)}", new TextBlock { Text = CmText(n.Distance), Margin = new Thickness(8, 2, 0, 2) });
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

    // ---------- Líneas de guía y medir (0.51) ----------

    private static string GuideName(GuideKind kind) => kind switch { GuideKind.Across => "Línea de orillo a orillo", GuideKind.Along => "Línea a lo largo", _ => "Línea entre dos puntos" };

    private static TextBox GuideTextBox(string text) =>
        new() { Text = text, MaxLength = MarkerGuide.MaxText, ToolTip = "Se ve en la línea y sale en el plotter. Por ejemplo, el tono o el número de capas" };

    /// <summary>La línea que se va a poner: con un clic en la tela o con esta medida.</summary>
    private StackPanel NewGuideCard(PatternDocument doc, Marker marker, GuideKind kind)
    {
        var card = new StackPanel { Children = { CardHeading(GuideName(kind)), Muted(kind == GuideKind.Free ? "Haz clic en la tela donde empieza y donde acaba." : "Haz clic en la tela por donde la quieras, o escribe la medida."), } };
        var text = GuideTextBox("");
        text.TextChanged += (_, _) => MarkerArea.GuideText = text.Text;
        var grid = TwoColumnGrid();
        grid.Margin = new Thickness(0, 6, 0, 0);
        TextBox? at = null;
        if (kind != GuideKind.Free)
        {
            at = new TextBox { Text = Units.Format(MarkerGeometry.GuideAt(doc, marker, kind)), Width = 80, Margin = new Thickness(8, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
            AddRow(grid, kind == GuideKind.Across ? $"Desde el principio ({Units.Symbol})" : $"Desde abajo ({Units.Symbol})", at);
        }
        card.Children.Add(grid);
        card.Children.Add(Field("Texto, si quieres", 2));
        card.Children.Add(text);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(ActionButton("Dejarlo", MarkerArea.CancelHold));
        if (at is not null)
            buttons.Children.Add(ActionButton("Ponerla ahí", () =>
            {
                if (!TryRead(at, out var mm)) return;
                MarkerArea.Focus();
                MarkerArea.AddGuide(new MarkerGuide(kind, kind == GuideKind.Across ? new Vec2(mm, 0) : new Vec2(0, mm), default, text.Text));
            }));
        card.Children.Add(buttons);
        return card;
    }

    /// <summary>La línea de guía elegida, con su medida y su texto para cambiarlos.</summary>
    private StackPanel GuideCard(Marker marker, int index)
    {
        var guide = marker.Guides[index];
        var card = new StackPanel { Children = { CardHeading(GuideName(guide.Kind)), Muted("Las piezas paran en ella al arrimarlas. Si pones una encima a propósito, se la salta.") } };
        var grid = TwoColumnGrid();
        grid.Margin = new Thickness(0, 6, 0, 0);
        TextBox Box(double mm) => new() { Text = Units.Format(mm), Width = 80, Margin = new Thickness(8, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
        var values = guide.Kind switch
        {
            GuideKind.Across => new[] { ("Desde el principio", Box(guide.From.X)) },
            GuideKind.Along => [("Desde abajo", Box(guide.From.Y))],
            _ => [("Empieza, a lo largo", Box(guide.From.X)), ("Empieza, desde abajo", Box(guide.From.Y)), ("Acaba, a lo largo", Box(guide.To.X)), ("Acaba, desde abajo", Box(guide.To.Y))],
        };
        foreach (var (label, box) in values) AddRow(grid, $"{label} ({Units.Symbol})", box);
        var text = GuideTextBox(guide.Text);
        card.Children.Add(grid);
        card.Children.Add(Field("Texto, si quieres", 2));
        card.Children.Add(text);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(ActionButton("Quitar", MarkerArea.ReturnSelectedToTray));
        buttons.Children.Add(ActionButton("Aplicar", () =>
        {
            var read = new double[values.Length];
            for (var i = 0; i < read.Length; i++)
                if (!TryRead(values[i].Item2, out read[i])) return;
            MarkerArea.Focus();
            MarkerArea.ChangeGuide(index, guide with
            {
                From = guide.Kind switch { GuideKind.Across => new Vec2(read[0], 0), GuideKind.Along => new Vec2(0, read[0]), _ => new Vec2(read[0], read[1]) },
                To = guide.Kind == GuideKind.Free ? new Vec2(read[2], read[3]) : default, Text = text.Text,
            });
        }));
        card.Children.Add(buttons);
        return card;
    }

    /// <summary>Lo medido en la tela.</summary>
    private StackPanel MeasureCard()
    {
        var card = new StackPanel { Children = { CardHeading("Medir") } };
        if (MarkerArea.Measured is not { } line)
        {
            card.Children.Add(Muted("Haz clic en dos puntos de la tela. Se engancha a las esquinas y a los bordes de las piezas, a los orillos y a las líneas de guía."));
            card.Children.Add(Muted("Para saber lo que hay de una pieza a otra, elige las dos. De una pieza a cada borde, elígela.", 6));
            return card;
        }
        var by = line.To - line.From;
        card.Children.Add(new TextBlock { Text = CmText(by.Length), FontSize = 22, FontWeight = FontWeights.SemiBold });
        var grid = TwoColumnGrid();
        AddRow(grid, "A lo largo de la tela", new TextBlock { Text = CmText(Math.Abs(by.X)), Margin = new Thickness(8, 2, 0, 2) });
        AddRow(grid, "De orillo a orillo", new TextBlock { Text = CmText(Math.Abs(by.Y)), Margin = new Thickness(8, 2, 0, 2) });
        card.Children.Add(grid);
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
        if (marker.Times.Count > 0) order.Children.Add(Muted("Las prendas y las capas salen de la orden de producción."));

        // Las de este patrón y, si lleva otros modelos, las de cada uno.
        var sizeBoxes = new List<(int Model, List<TextBox> Boxes)>();
        foreach (var model in doc.ForMarkers.Models)
        {
            order.Children.Add(Field(doc.ForMarkers.Models.Count() == 1 ? "Prendas de cada talla" : $"Prendas de {model.Name}", sizeBoxes.Count > 0 ? 4 : 0));
            var boxes = new List<TextBox>();
            var sizes = new WrapPanel { Margin = new Thickness(0, 0, -6, 0) };
            var names = model.Doc.CutSizes;
            for (var k = 0; k < names.Count; k++)
            {
                var box = new TextBox { Text = marker.QuantityOf(model.Number, k).ToString(Spanish), Width = 44, TextAlignment = TextAlignment.Center };
                System.Windows.Automation.AutomationProperties.SetName(box, $"Prendas de la talla {names.Names[k]}" + (model.Number > 0 ? $" de {model.Name}" : ""));
                sizes.Children.Add(new StackPanel
                {
                    Margin = new Thickness(0, 0, 6, 6),
                    Children = { new TextBlock { Text = names.Names[k], FontSize = 12, FontWeight = k == names.BaseIndex ? FontWeights.Bold : FontWeights.Normal, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 2) }, box },
                });
                boxes.Add(box);
            }
            order.Children.Add(sizes);
            sizeBoxes.Add((model.Number, boxes));
        }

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
        var buttons = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var apply = ActionButton("Aplicar", () => ApplyMarkerOrder(widthBox, sizeBoxes, copyBoxes));
        apply.Margin = new Thickness(0);
        DockPanel.SetDock(apply, Dock.Right);
        buttons.Children.Add(apply);
        var models = ActionButton(doc.Guests.Count == 0 ? "Añadir otro modelo…" : "Otros modelos…", () => Execute("mkModels"));
        models.Margin = new Thickness(0);
        models.HorizontalAlignment = HorizontalAlignment.Left;
        buttons.Children.Add(models);
        order.Children.Add(buttons);
        return order;
    }

    /// <summary>Cómo es la tela y qué se permite, en pocas palabras; se cambia en su ventana (0.43).</summary>
    private StackPanel FabricCard(PatternDocument doc, Marker marker)
    {
        var o = marker.Options;
        var card = new StackPanel();
        card.Children.Add(CardHeading("Tela y permisos"));
        var lines = new List<string> { o.Spread == FabricSpread.Open ? "Tela abierta, todas las hojas igual" : "Tela " + MarkerGeometry.SpreadName(o.Spread) + (o.PerPlacement == 2 ? ": de cada pieza colocada salen dos" : "") };
        if (o.Bundling != Bundling.SameWay) lines.Add(o.Bundling == Bundling.AlternateGarments ? "Una prenda en un sentido y la siguiente en el otro" : "Cada talla en un sentido");
        lines.Add($"Media vuelta: {(o.Rotate180Allowed ? "sí" : "no")}. Voltear: {(o.FlipAllowed ? "sí" : "no")}. Inclinar: {(o.MaxTiltDeg > 0 ? "hasta " + MarkerGeometry.Degrees(o.MaxTiltDeg) : "no")}");
        if (o.GapMm > 0) lines.Add($"Separación entre piezas: {CmText(o.GapMm)}");
        string Shrinks(double pct, string way) => pct == 0 ? "" : $"{(pct > 0 ? "encoge" : "da de sí")} {Math.Abs(pct).ToString("0.##", Spanish)} % {way}";
        if (string.Join(" y ", new[] { Shrinks(o.ShrinkLengthPct, "a lo largo"), Shrinks(o.ShrinkWidthPct, "a lo ancho") }.Where(t => t.Length > 0)) is { Length: > 0 } shrinks)
            lines.Add($"La tela {shrinks}: las piezas ya salen con eso contado");
        if (o.SelvedgeMm > 0 && o.Spread != FabricSpread.Tubular) lines.Add($"Sin usar junto al orillo: {CmText(o.SelvedgeMm)}");
        if (o.Pattern.StripeMm > 0) lines.Add($"Rayas a lo largo cada {CmText(o.Pattern.StripeMm)}");
        if (o.Pattern.PlaidMm > 0) lines.Add($"Rayas a través cada {CmText(o.Pattern.PlaidMm)}");
        if (marker.Limits.Values.Count(l => !l.IsDefault) is > 0 and var own) lines.Add(own == 1 ? "1 pieza con permisos propios" : $"{own} piezas con permisos propios");
        foreach (var line in lines) card.Children.Add(Muted(line, 3));
        var change = ActionButton("Cambiar…", () => Execute("mkFabric"));
        change.HorizontalAlignment = HorizontalAlignment.Right;
        change.Margin = new Thickness(0, 8, 0, 0);
        card.Children.Add(change);
        return card;
    }

    private MarkerFabricWindow NewFabricWindow() => new(editor.Document, () => settings.Fabrics, fabric =>
    {
        settings.Fabrics = StoredFabrics.With(settings.Fabrics, fabric);
        if (!smokeTest) settings.Save();
    }, name =>
    {
        settings.Fabrics = StoredFabrics.Without(settings.Fabrics, name);
        if (!smokeTest) settings.Save();
    }, marker =>
    {
        if (editor.TryExecute(new GebeCAD.Core.Commands.SetGuestsCommand(StoredFabrics.ForFabric(editor.Document, marker), "Tela y permisos")) is { } error) return error;
        MarkerArea.ResetSelection();
        MarkerArea.FitToFabric();
        return null;
    }) { Owner = this };

    /// <summary>Partir la pieza elegida: por dónde y con cuánta costura.</summary>
    private void SplitPiece()
    {
        if (NewSplitWindow() is not { } window) return;
        window.ShowDialog();
    }

    private MarkerSplitWindow? NewSplitWindow()
    {
        var doc = editor.Document;
        if (MarkerArea.Selected.Count != 1)
        {
            ShowMessage("Elige la pieza que quieres partir, una sola.");
            return null;
        }
        var p = doc.Marker.Placements[MarkerArea.Selected[0]];
        if (p.Instance.Part is not null || p.Folded)
        {
            ShowMessage(p.Folded ? "Una pieza puesta en el doblez no se puede partir. Ábrela antes." : "Esta pieza ya está partida. Júntala antes para partirla por otro sitio.");
            return null;
        }
        return new MarkerSplitWindow(doc, p, doc.ForMarkers.PieceOf(p.Instance.PieceId).SeamMm.DefaultIfEmpty(10).Max(), MarkerArea.SplitSelected) { Owner = this };
    }

    private void ApplyMarkerOrder(TextBox widthBox, List<(int Model, List<TextBox> Boxes)> sizeBoxes, List<(int PieceId, TextBox Box)> copyBoxes)
    {
        if (!TryRead(widthBox, out var width)) return;
        var draft = editor.Document.Marker with { FabricWidthMm = width };
        foreach (var (model, boxes) in sizeBoxes)
        {
            var quantities = new int[boxes.Count];
            for (var i = 0; i < boxes.Count; i++)
            {
                if (int.TryParse(boxes[i].Text.Trim(), NumberStyles.Integer, Spanish, out quantities[i])) continue;
                ShowMessage("Las cantidades por talla deben ser números enteros, por ejemplo 2.");
                boxes[i].Focus();
                return;
            }
            draft = draft.WithQuantities(model, quantities);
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
        // Las de los otros modelos salen siempre de su patrón.
        foreach (var (piece, count) in draft.PieceCopies.Where(c => c.Key >= GuestModel.Step)) copies[piece] = count;
        draft = draft with { PieceCopies = copies };
        // Se quitan de la tela las piezas que la nueva orden ya no pide.
        var required = MarkerGeometry.RequiredInstances(editor.Document, draft).ToHashSet();
        draft = draft with { Placements = draft.Placements.Where(p => required.Contains(p.Instance)).ToArray() };
        MarkerArea.Focus();
        // La tela es la misma en todas las marcadas de ese tejido: su ancho, también.
        Run(editor.Document.MarkersOf(draft.Fabric).Count > 1 ? new GebeCAD.Core.Commands.SetGuestsCommand(StoredFabrics.ForFabric(editor.Document, draft), "Orden de marcada") : new SetMarkerCommand(draft, "Orden de marcada"));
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
        var draft = doc.Marker with { FabricWidthMm = 1500, SizeQuantities = Enumerable.Range(0, doc.CutSizes.Count).Select(k => k == doc.CutSizes.BaseIndex ? 2 : k == doc.CutSizes.BaseIndex + 1 ? 1 : 0).ToArray() };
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
