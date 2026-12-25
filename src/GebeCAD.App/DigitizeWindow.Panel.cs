using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using static GebeCAD.App.DialogParts;
using Ellipse = System.Windows.Shapes.Ellipse;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace GebeCAD.App;

/// <summary>Lo que se ve alrededor de la foto: la franja de arriba, la lista de lados, el principio y los avisos.</summary>
internal sealed partial class DigitizeWindow
{
    private void Refresh()
    {
        strip.Children.Clear();
        options.Children.Clear();
        welcome.Visibility = HasPhoto ? Visibility.Collapsed : Visibility.Visible;
        (canvas.SheetVisible, canvas.SheetName) = (way == 0, $"Folio {paper.Name}");
        var found = session?.Pieces.Count ?? 0;
        var chosen = session?.Pieces.Count(p => p.Included) ?? 0;
        keepPhoto.Visibility = chosen > 0 ? Visibility.Visible : Visibility.Collapsed;
        create.IsEnabled = session?.HasScale == true;
        create.Content = chosen > 1 ? $"Crear las {chosen} piezas" : chosen == 1 ? "Crear la pieza" : "Poner la foto de fondo";
        create.Visibility = HasPhoto ? Visibility.Visible : Visibility.Collapsed;
        panel.Visibility = legend.Visibility = found > 0 ? Visibility.Visible : Visibility.Collapsed;
        fix.Visibility = found > 0 && pick == Pick.None ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (button, can) in new[] { (undoButton, session?.CanUndo == true), (redoButton, session?.CanRedo == true) }) (button.IsEnabled, button.Opacity) = (can, can ? 1 : 0.38);
        if (!HasPhoto) return;
        strip.Children.Add(TopStrip());
        if (WayHelp() is { } help) strip.Children.Add(help);
        if (found == 0) return;
        if (found > 1) options.Children.Add(PiecesList());
        if (canvas.Selected is { } s)
        {
            var piece = session!.Pieces[s.Piece];
            options.Children.Add(PieceHeader(s.Piece, piece));
            if (!piece.Included) return;
            options.Children.Add(SidesTable(piece, s.Side));
            options.Children.Add(GrainRow(piece));
        }
    }

    // ---------- Franja de arriba ----------

    private WrapPanel TopStrip()
    {
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(PhotoCard(first!, "Cambiar", ChoosePhotos, second is null ? "La foto que se ve" : "La foto que se ve, corregida con la otra"));
        if (second is not null)
            row.Children.Add(PhotoCard(second, "Quitar", () =>
            {
                second = null;
                _ = Read(fit: false);
            }, session?.UsesBoth == true ? "Las medidas salen de las dos" : "No se está usando", used: session?.UsesBoth == true));
        else if (way == 0) row.Children.Add(AddCard());
        row.Children.Add(new Border { Width = 1, Height = 40, Background = Res("CardBorderBrush"), Margin = new Thickness(6, 0, 18, 8) });

        RadioButton Option(string text, string icon, int value, string tip)
        {
            var o = PlotWindow.Picked(text, icon, null);
            (o.Padding, o.IsChecked, o.ToolTip, o.Height) = (new Thickness(9, 4, 11, 4), way == value, tip, 40);
            o.Checked += (_, _) =>
            {
                way = value;
                if (ScaleNow() is not null) _ = Read(fit: true);
                else
                {
                    StopPicking();
                    Refresh();
                    create.IsEnabled = false;
                }
            };
            return o;
        }
        row.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 2),
            Children =
            {
                Option("Folio", "IconSheetBeside", 0, "El tamaño sale del folio que hay al lado de las piezas"), Option("Medida", "IconKnownLength", 1, "El tamaño sale de una medida que sabes"),
                Option("Escaneo", "IconScan", 2, "El papel se ha escaneado: el tamaño sale de su resolución"),
            },
        });
        row.Children.Add(WayOptions());
        return row;
    }

    /// <summary>Una foto en pequeño, su nombre y qué se puede hacer con ella.</summary>
    private static StackPanel PhotoCard(PhotoFile file, string action, Action does, string tip, bool used = true)
    {
        var name = new TextBlock { Text = file.Name, FontWeight = FontWeights.SemiBold, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 104, ToolTip = file.Name, HorizontalAlignment = HorizontalAlignment.Left };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 8), ToolTip = tip, Opacity = used ? 1 : 0.55,
            Children =
            {
                new Border { Width = 56, Height = 42, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 9, 0), Background = new ImageBrush(file.Thumb) { Stretch = Stretch.UniformToFill } },
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, Link(action, does) } },
            },
        };
    }

    /// <summary>El hueco de la segunda foto.</summary>
    private Button AddCard()
    {
        var hole = new Grid
        {
            Width = 56, Height = 42, Margin = new Thickness(0, 0, 9, 0),
            Children =
            {
                new Rectangle { RadiusX = 5, RadiusY = 5, Stroke = Res("AccentBrush"), StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 4, 3 } },
                new TextBlock { Text = "+", FontSize = 20, Foreground = Res("AccentTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -3, 0, 0) },
            },
        };
        var words = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new TextBlock { Text = "Añadir otra foto", FontWeight = FontWeights.SemiBold, FontSize = 12.5, Foreground = Res("AccentTextBrush") }, new TextBlock { Text = "El doble de precisión", FontSize = 11.5, Foreground = Res("MutedTextBrush") } },
        };
        var b = new Button
        {
            Style = RowStyle, Focusable = true, Tag = "second", Margin = new Thickness(-10, -6, 4, 2), Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { hole, words } },
            ToolTip = "Otra foto de las mismas piezas, moviendo el folio y girando un poco el papel. Con las piezas que hemos probado, el error baja de 1 mm a medio milímetro de media, y de 5 a 1,5 mm en el peor sitio.",
        };
        AutomationProperties.SetName(b, "Añadir otra foto");
        b.Click += (_, _) => AddPhoto();
        return b;
    }

    /// <summary>Lo que hay que decir de esa manera de saber el tamaño.</summary>
    private StackPanel WayOptions()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 40, Margin = new Thickness(0, 0, 0, 8) };
        switch (way)
        {
            case 0:
                var sizes = new ComboBox { Width = 84, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Tamaño del folio" };
                foreach (var s in PaperSize.All) sizes.Items.Add(s.Name);
                sizes.SelectedItem = paper.Name;
                sizes.SelectionChanged += (_, _) =>
                {
                    paper = PaperSize.All[sizes.SelectedIndex];
                    _ = Read(fit: false);
                };
                row.Children.Add(sizes);
                row.Children.Add(Small("Marcar sus esquinas", () => StartPicking(Pick.Sheet, "Pulsa las cuatro esquinas del folio, una detrás de otra."), "sheet", "Si no lo encuentra solo, o lo ha confundido con otra cosa"));
                break;
            case 1:
                row.Children.Add(Small(known is null ? "Marcar los dos puntos" : "Marcarlos otra vez", () => StartPicking(Pick.Known, "Pulsa los dos puntos de los que sabes la medida."), "mark"));
                if (known is not null) Written("known", Units.Symbol, knownText, t => knownText = t, "Lo que hay entre los dos puntos");
                break;
            default:
                Written("dpi", "puntos por pulgada", dpiText, t => dpiText = t, "La resolución que se eligió al escanear: 150, 200, 300…");
                break;
        }
        foreach (FrameworkElement e in row.Children) (e.VerticalAlignment, e.Margin) = (VerticalAlignment.Center, new Thickness(0, 0, 8, 0));
        return row;

        void Written(string tag, string unit, string text, Action<string> set, string tip)
        {
            var box = Box(text, 74);
            (box.Tag, box.ToolTip) = (tag, tip);
            void Apply()
            {
                set(box.Text.Trim());
                if (ScaleNow() is null) Note(message, tag == "dpi" ? "Escribe la resolución con un número, por ejemplo 200." : $"Escribe la medida en {Units.Symbol}.", error: true);
                else _ = Read(fit: true);
            }
            OnEnter(box, Apply);
            row.Children.Add(box);
            row.Children.Add(new TextBlock { Text = unit, Foreground = Res("MutedTextBrush"), FontSize = 12.5 });
            row.Children.Add(Small("Aplicar", Apply, tag + "Apply"));
        }
    }

    /// <summary>Con folio no hace falta explicar nada; con lo demás, sí.</summary>
    private TextBlock? WayHelp() => way switch
    {
        1 => Words("La foto tiene que estar hecha recta, desde arriba. Marca dos puntos y escribe cuánto hay entre ellos."),
        2 => Words("Si el papel es blanco sobre blanco no se encuentra el borde, pero la foto queda a su tamaño para calcarla."),
        _ => null,
    };

    // ---------- Panel de la derecha ----------

    private static Style RowStyle => (Style)Application.Current.FindResource("PanelRowButton");

    private static TextBlock Words(string text) => new() { Text = text, FontSize = 12.5, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, LineHeight = 18, Margin = new Thickness(0, 0, 0, 8) };

    private static TextBlock Warn(string text) => new() { Text = text, FontSize = 12.5, Foreground = Res("WarnBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };

    private static Button Small(string text, Action action, string? tag = null, string? tip = null)
    {
        var b = Btn(text, action, tip);
        (b.Padding, b.Tag, b.Margin) = (new Thickness(10, 4, 10, 4), tag, new Thickness(0, 0, 6, 6));
        return b;
    }

    /// <summary>Orden pequeña que se lee como texto.</summary>
    private static Button Link(string text, Action action, string? tag = null)
    {
        var b = new Button { Style = RowStyle, Focusable = true, Tag = tag, Margin = new Thickness(-10, -5, 0, -6), HorizontalAlignment = HorizontalAlignment.Left, Content = new TextBlock { Text = text, FontSize = 12.5, Foreground = Res("AccentTextBrush") } };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => action();
        return b;
    }

    private static void OnEnter(TextBox box, Action apply) => box.KeyDown += (_, e) =>
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        apply();
    };

    private StackPanel PiecesList()
    {
        var list = new StackPanel { Margin = new Thickness(-10, -6, -6, 14) };
        for (var i = 0; i < session!.Pieces.Count; i++)
        {
            var (index, piece) = (i, session.Pieces[i]);
            var on = new CheckBox { IsChecked = piece.Included, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -4, 8, -4), MinWidth = 0, ToolTip = "Crear esta pieza" };
            on.Click += (_, _) =>
            {
                var wanted = on.IsChecked == true;
                (canvas.Selected, canvas.Grabbed) = ((index, Longest(piece)), null);
                Change(() => piece.Included = wanted);
            };
            var points = new TextBlock { Text = piece.Preview is { } made ? $"{made.PointCount} puntos" : "", FontSize = 12, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(points, Dock.Right);
            var row = new Button
            {
                Style = RowStyle, Focusable = true, Tag = canvas.Selected?.Piece == index ? "on" : null,
                Content = new DockPanel { Children = { on, points, new TextBlock { Text = piece.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } } },
            };
            AutomationProperties.SetName(row, piece.Name);
            row.Click += (_, _) => Choose(index, Longest(piece));
            list.Children.Add(row);
        }
        return list;
    }

    /// <summary>El nombre de la pieza y lo que sale de ella, en una frase.</summary>
    private StackPanel PieceHeader(int index, DigitizedPiece piece)
    {
        var name = Box(piece.Name);
        (name.Tag, name.FontSize, name.FontWeight, name.ToolTip, name.Margin) = ("name" + index, 16, FontWeights.SemiBold, "Nombre de la pieza", new Thickness(0, 0, 0, 9));
        AutomationProperties.SetName(name, "Nombre de la pieza");
        name.TextChanged += (_, _) =>
        {
            piece.Name = name.Text;
            canvas.InvalidateVisual();
        };
        var part = new StackPanel { Margin = new Thickness(0, 0, 4, 10), Children = { name } };
        if (!piece.Included)
        {
            part.Children.Add(Words("Esta pieza no se va a crear."));
            return part;
        }
        if (piece.Preview is { } made)
        {
            var area = Math.Abs(Polygon.SignedArea(made.Cut)) / 100;
            var sides = made.Sides.Count(s => s.Points.Count > 0);
            part.Children.Add(Words($"{sides} lados con {made.PointCount} puntos. Con el margen ocupa {area:0} cm²."));
            foreach (var (which, says) in PhotoPreview.Refusals(made.Refused, i => $"{Units.Format(piece.Margins[i])} {Units.Symbol}"))
            {
                part.Children.Add(Warn(says));
                var links = new WrapPanel();
                foreach (var side in which)
                {
                    var link = Link(which.Length == 1 ? $"Ver el lado {side + 1}" : $"Lado {side + 1}", () => Choose(index, side), "refused" + side);
                    link.Margin = new Thickness(-10, -3, 14, -4);
                    links.Children.Add(link);
                }
                part.Children.Add(links);
            }
            if (made.Refused.Count > 0) part.Children.Add(new Border { Height = 10 });
        }
        else part.Children.Add(Warn("Esta pieza no se puede crear así. Deshaz el último cambio o quita la esquina que sobra."));
        if (piece.CutOff) part.Children.Add(Warn("Esta pieza se sale de la foto."));
        if (piece.Smoothed.Count > 0) part.Children.Add(Words(piece.Smoothed.Count == 1 ? "Círculo naranja: el borde tenía ahí un bulto (un reflejo o un trozo de celo) y se ha quitado. Míralo." : "Círculos naranjas: el borde tenía ahí bultos (reflejos o trozos de celo) y se han quitado. Míralos."));
        if (piece.Marks.Count > 0) part.Children.Add(Proposal(piece));
        if (piece.Notches.Count > 0) part.Children.Add(Words(piece.Notches.Count == 1 ? "Lleva un piquete (raya naranja del borde). Con un clic encima se quita." : $"Lleva {piece.Notches.Count} piquetes (rayas naranjas del borde). Con un clic encima se quitan."));
        return part;
    }

    /// <summary>Las rayitas a lápiz que parecen piquetes: se ponen todas, ninguna, o una a una en el dibujo.</summary>
    private Border Proposal(DigitizedPiece piece)
    {
        var many = piece.Marks.Count > 1;
        return new Border
        {
            Background = Res("AccentSoftBrush"), CornerRadius = new CornerRadius(7), Padding = new Thickness(12, 9, 8, 5), Margin = new Thickness(0, 0, 0, 10),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = many ? $"{piece.Marks.Count} rayitas a lápiz parecen piquetes" : "Una rayita a lápiz parece un piquete", FontWeight = FontWeights.SemiBold, FontSize = 12.5, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = many ? "Son los círculos naranjas a rayas. Pulsa en uno para poner solo ese." : "Es el círculo naranja a rayas.", FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 7) },
                    new WrapPanel { Children = { Small(many ? "Ponerlas todas" : "Ponerla", () => Change(piece.AcceptMarks), "marks"), Small("No son piquetes", () => Change(piece.DropMarks), "dropMarks") } },
                },
            },
        };
    }

    private static Grid Columns(params UIElement[] cells)
    {
        var grid = new Grid();
        foreach (var w in new[] { new GridLength(28), new GridLength(28), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(56) }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    /// <summary>Los lados, numerados como en la foto, con lo que miden. Debajo del elegido, lo que se puede cambiar de él.</summary>
    private StackPanel SidesTable(DigitizedPiece piece, int chosen)
    {
        TextBlock Head(string text, string tip, bool left = false) => new() { Text = text, FontSize = 11.5, Foreground = Res("MutedTextBrush"), HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, ToolTip = tip };
        TextBlock Cell(string text, bool strong = false) => new() { Text = text, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal };
        var head = Columns(Head("Lado", "El número que lleva en la foto", left: true), new Border(), Head($"Borde ({Units.Symbol})", "Lo que mide el borde del papel: es lo que sale con la cinta"),
            Head($"Costura ({Units.Symbol})", "Lo que mide la línea por la que se cose, que es la del patrón"), Head("Puntos", "Los que lleva la línea, contando sus dos esquinas"));
        head.Margin = new Thickness(10, 0, 10, 5);
        var list = new StackPanel { Margin = new Thickness(-10, 0, -6, 12), Children = { head } };
        var made = piece.Preview;
        for (var i = 0; i < piece.Sides.Count; i++)
        {
            var (side, line, on) = (i, piece.Sides[i], i == chosen);
            var ball = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left, Background = on ? PhotoCanvas.Chosen : made?.Refused.Contains(i) == true ? Res("ErrorBrush") : Res("CardBorderBrush"),
                Child = new TextBlock { Text = $"{i + 1}", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = on || made?.Refused.Contains(i) == true ? Brushes.White : Res("TextBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var tip = made?.Sides[i].Points.Count == 0;
            var shape = PlotWindow.Glyph(line.IsStraight ? "IconLine" : "IconCurve", 16, 1.3);
            shape.HorizontalAlignment = HorizontalAlignment.Left;
            var row = new Button
            {
                Style = RowStyle, Focusable = true, Tag = on ? "on" : null, ToolTip = tip ? "La punta de una esquina: sin costura" : line.IsStraight ? "Recto" : "Curvo",
                Content = Columns(ball, shape, Cell(Units.Format(line.LengthMm), on), Cell(made is null ? "" : tip ? "—" : Units.Format(made.Sides[i].LengthMm), on), Cell(made is null || tip ? "" : $"{made.Sides[i].Points.Count}")),
            };
            AutomationProperties.SetName(row, $"Lado {i + 1}: {Units.Format(line.LengthMm)} {Units.Symbol}");
            row.Click += (_, _) => Choose(canvas.Selected!.Value.Piece, side);
            list.Children.Add(row);
            if (on) list.Children.Add(SideEditor(piece, i));
        }
        return list;
    }

    private Border SideEditor(DigitizedPiece piece, int side)
    {
        var part = new StackPanel();
        var line = piece.Sides[side];

        TextBox Value(string tag, double? mm, Action<double> set, string button, string caption, Button? more = null)
        {
            var box = Box(mm is { } v ? Units.Format(v) : "", 72);
            box.Tag = tag;
            AutomationProperties.SetName(box, caption);
            void Apply()
            {
                if (!Units.TryParse(box.Text, out var value)) Note(message, $"Escribe la medida en {Units.Symbol}.", error: true);
                else Change(() => set(value));
            }
            OnEnter(box, Apply);
            var press = Small(button, Apply, tag + "Apply");
            press.Margin = new Thickness(8, 0, 6, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, press } };
            if (more is not null)
            {
                more.Margin = new Thickness(0);
                row.Children.Add(more);
            }
            part.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 0, 6), Children = { Caption(caption), row } });
            return box;
        }

        TextBox margin = null!;
        margin = Value("margin", piece.Margins[side], mm => piece.SetMargin(side, mm, false), "Solo aquí", $"Margen que ya lleva el papel ({Units.Symbol})", Small("En todos", () =>
        {
            if (!Units.TryParse(margin.Text, out var mm)) Note(message, $"Escribe el margen en {Units.Symbol}.", error: true);
            else Change(() => piece.SetMargin(side, mm, true));
        }, "marginAll"));
        var gone = piece.Preview?.Sides[side].Points.Count == 0;
        if (line.Drawn is not null)
        {
            part.Children.Add(Words("La costura la has puesto tú a mano. Al cambiar el margen se mueve el corte."));
            part.Children.Add(Link("Volver a la de la foto", () => Change(() => piece.Forget(side)), "forget"));
            part.Children.Add(new Border { Height = 12 });
        }
        else part.Children.Add(Words(gone ? "Es la punta de una esquina: la costura pasa del lado de antes al de después." : line.Seam is not null ? "La costura va por encima de tu raya de lápiz." : piece.Margins[side] > 0 ? "La costura va a esa distancia del borde del papel." : "No se ve la raya de la costura. Si el papel lleva margen, escríbelo."));

        var straight = new CheckBox { Content = "Es recto", IsChecked = line.IsStraight, Margin = new Thickness(0, 0, 0, 0) };
        straight.Click += (_, _) =>
        {
            var wanted = straight.IsChecked == true;
            Change(() => piece.SetStraight(side, wanted));
        };
        var fold = new CheckBox { Content = "Va al doblez de la tela (es media pieza)", IsChecked = piece.FoldSide == side, IsEnabled = line.IsStraight, Margin = new Thickness(0, 0, 0, 8), ToolTip = "La otra mitad se hace sola, como con «Pieza simétrica»" };
        fold.Click += (_, _) =>
        {
            int? wanted = fold.IsChecked == true ? side : null;
            Change(() => piece.FoldSide = wanted);
        };
        // Solo un lado corto puede ser la punta de una esquina. Si es más corto que su margen, ya se trata así solo.
        if (line.IsTip || (!gone && line.LengthMm < 45))
        {
            var tip = new CheckBox { Content = "Es la punta de una esquina, no un lado", IsChecked = line.IsTip, ToolTip = "La esquina está rota, doblada o cortada en punta: la costura pasa de largo" };
            tip.Click += (_, _) =>
            {
                var wanted = tip.IsChecked == true;
                Change(() => piece.SetTip(side, wanted));
            };
            part.Children.Add(tip);
        }
        if (!gone)
        {
            part.Children.Add(straight);
            part.Children.Add(fold);
        }
        part.Children.Add(new WrapPanel
        {
            Margin = new Thickness(0, 0, 0, 4),
            Children =
            {
                Small("Quitar una esquina", () =>
                {
                    // De las dos esquinas del lado, se quita la que menos gira.
                    var join = Turn(piece, side) <= Turn(piece, (side + piece.Sides.Count - 1) % piece.Sides.Count) ? side : (side + piece.Sides.Count - 1) % piece.Sides.Count;
                    Change(() => canvas.Selected = (canvas.Selected!.Value.Piece, piece.Join(join)));
                }, "join", "Junta este lado con el de al lado por la esquina que menos gira"),
                Small("Poner una esquina", () => StartPicking(Pick.Corner, "Pulsa en el lado elegido, donde va la esquina."), "split"),
            },
        });
        var real = Value("real", null, mm => session!.Adjust(piece, side, mm), "Ajustar", $"Con la cinta, el borde mide ({Units.Symbol})");
        real.ToolTip = "Escribe lo que mide de verdad y toda la foto se ajusta a esa medida";
        return new Border { BorderBrush = PhotoCanvas.Chosen, BorderThickness = new Thickness(2, 0, 0, 0), Margin = new Thickness(19, 4, 0, 8), Padding = new Thickness(17, 6, 0, 0), Child = part };
    }

    /// <summary>Cuánto gira el borde entre ese lado y el siguiente (grados).</summary>
    private static double Turn(DigitizedPiece piece, int side)
    {
        var (a, b) = (piece.Sides[side].Points, piece.Sides[(side + 1) % piece.Sides.Count].Points);
        var (u, v) = (a[^1] - a[^2], b[1] - b[0]);
        return Math.Abs(Math.Atan2(u.Cross(v), u.Dot(v))) * 180 / Math.PI;
    }

    private StackPanel GrainRow(DigitizedPiece piece)
    {
        var row = new WrapPanel { Children = { Small(piece.Grain is null ? "Marcar la flecha del hilo" : "Marcar el hilo otra vez", () => StartPicking(Pick.Grain, "Pulsa donde empieza la flecha del hilo y luego en su punta."), "grain") } };
        if (piece.Grain is not null)
            row.Children.Add(Small("Quitar", () => Change(() => piece.Grain = null)));
        return new StackPanel { Children = { row, Words(piece.Grain is null ? "Sin marcarla, el hilo queda horizontal tal como está la foto." : "La pieza se girará para que el hilo quede horizontal.") } };
    }

    // ---------- Encima del tapete ----------

    private static Border Floating(UIElement child) => new()
    {
        Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(2), Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Bottom, Child = child,
    };

    private Border ZoomPill()
    {
        Button One(string text, Action<Button> action, string tip)
        {
            var b = new Button { Content = new TextBlock { Text = text, FontSize = 13, TextAlignment = TextAlignment.Center, MinWidth = 12 }, Style = RowStyle, Focusable = true, ToolTip = tip };
            AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => action(b);
            return b;
        }
        var pill = Floating(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                One("Quitar la foto", b =>
                {
                    ShowPhoto(!canvas.PhotoVisible);
                    ((TextBlock)b.Content).Text = canvas.PhotoVisible ? "Quitar la foto" : "Ver la foto";
                }, "Ver solo las piezas, o con la foto debajo"),
                One("−", _ => canvas.Zoom(1 / 1.3), "Alejar"), One("+", _ => canvas.Zoom(1.3), "Acercar"), One("Encajar", _ => canvas.Fit(), "Ver las piezas enteras. También con doble clic fuera de ellas"),
            },
        });
        pill.HorizontalAlignment = HorizontalAlignment.Right;
        return pill;
    }

    /// <summary>Lo que se arregla a mano (1.1.0): deshacer, enderezar un trozo y los piquetes.</summary>
    private Border FixPill()
    {
        Button One(UIElement content, Action action, string name, string tag, string tip)
        {
            var b = new Button { Content = content, Style = RowStyle, Focusable = true, Tag = tag, ToolTip = tip };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => action();
            return b;
        }
        TextBlock Glyph(string code) => new() { Style = (Style)Application.Current.FindResource("GlyphOnly"), Text = code };
        StackPanel Words(string icon, string text)
        {
            var picture = PlotWindow.Glyph(icon, 16, 1.4);
            picture.Margin = new Thickness(0, 0, 7, 0);
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { picture, new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center } } };
        }
        undoButton = One(Glyph("\uE7A7"), () => Step(() => session!.Undo()), "Deshacer", "undo", "Deshacer (Ctrl+Z)");
        redoButton = One(Glyph("\uE7A6"), () => Step(() => session!.Redo()), "Rehacer", "redo", "Rehacer (Ctrl+Y)");
        var pill = Floating(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                undoButton, redoButton,
                new Border { Width = 1, Margin = new Thickness(4, 5, 4, 5), Background = Res("CardBorderBrush") },
                One(Words("IconSmoothLine", "Enderezar trozo"), () => StartPicking(Pick.Bridge, "Pulsa en el borde a un lado del trozo malo y luego al otro lado: lo de en medio queda seguido."), "Enderezar trozo", "bridge", "Para un doblez, una rotura o una esquina de más: lo que hay entre los dos clics queda recto, o en curva suave"),
                One(Words("IconNotch", "Piquetes"), () => StartPicking(Pick.Notch, "Pulsa en el borde donde va cada piquete. En uno que ya está, se quita."), "Piquetes", "notch", "Poner o quitar piquetes"),
            },
        });
        (pill.HorizontalAlignment, pill.VerticalAlignment, pill.Margin, pill.Visibility) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(12, 24, 12, 12), Visibility.Collapsed);
        return pill;
    }

    /// <summary>Qué es cada cosa del dibujo.</summary>
    private static Border Legend()
    {
        StackPanel One(UIElement mark, string text, string tip) => new()
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), ToolTip = tip,
            Children = { mark, new TextBlock { Text = text, FontSize = 12, Foreground = Brushes.White, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } },
        };
        Ellipse Ball(Brush fill, Brush ring, double size, double thick = 2.4) => new() { Width = size, Height = size, Fill = fill, Stroke = ring, StrokeThickness = thick, VerticalAlignment = VerticalAlignment.Center };
        Border Bar(Brush ink, double thick) => new() { Width = 18, Height = 5, Background = Brushes.White, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Child = new Border { Height = thick, Background = ink, VerticalAlignment = VerticalAlignment.Center } };
        return new Border
        {
            Background = CuttingMat.Solid(0xA0101A18), CornerRadius = new CornerRadius(7), Padding = new Thickness(12, 7, 0, 7), Margin = new Thickness(12, 12, 262, 12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Child = new WrapPanel
            {
                Children =
                {
                    One(Bar(PhotoCanvas.Seam, 2.4), "Costura", "La línea del patrón. Sigue tu raya de lápiz si se ve"), One(Bar(PhotoCanvas.Ink, 1.6), "Corte", "La costura con su margen"),
                    One(Ball(Brushes.White, PhotoCanvas.Seam, 12), "Esquina", "Punto donde se juntan dos lados"), One(Ball(PhotoCanvas.Seam, Brushes.White, 9, 1.2), "Punto de curva", "Los justos para que la curva siga el papel"),
                    One(new Border { Width = 3, Height = 12, Background = PhotoCanvas.Chosen, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center }, "Piquete", "Cortado en el papel, o puesto a mano"),
                },
            },
        };
    }

    private static Border Busy() => new()
    {
        Background = CuttingMat.Solid(0x8C0E1614), Visibility = Visibility.Collapsed,
        Child = new Border
        {
            Background = Res("CardBrush"), CornerRadius = new CornerRadius(9), Padding = new Thickness(26, 18, 26, 20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Width = 290,
                Children =
                {
                    new TextBlock { Text = "Leyendo la foto…", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) },
                    new TextBlock { Text = "Busca el papel, sus esquinas y la raya de la costura.", FontSize = 12.5, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) },
                    new ProgressBar { IsIndeterminate = true, Height = 5 },
                },
            },
        },
    };

    /// <summary>Lo que se ve antes de elegir la foto: cómo hacerla.</summary>
    private Grid Welcome()
    {
        UIElement Tip(string number, string title, string text) => new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Res("AccentSoftBrush"), Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top, Child = new TextBlock { Text = number, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } },
                new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14 }, new TextBlock { Text = text, FontSize = 12.5, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) } } },
            },
        };
        const double width = 408;
        var open = PrimaryBtn("Elegir la foto…", ChoosePhotos);
        (open.HorizontalAlignment, open.Padding, open.IsDefault, open.Margin) = (HorizontalAlignment.Stretch, new Thickness(20, 8, 20, 8), false, new Thickness(0, 8, 0, 8));
        var steps = new Border
        {
            Width = width, HorizontalAlignment = HorizontalAlignment.Right, Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(30, 20, 30, 20),
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = "Del patrón de papel a la pantalla", FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) },
                    new TextBlock { Text = "Una foto con el móvil, y la pieza entra a su tamaño real con sus puntos, sus curvas y su margen.", FontSize = 13, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, LineHeight = 19, Margin = new Thickness(0, 0, 0, 20) },
                    Tip("1", "Pon un folio A4 al lado", "Entero, separado de las piezas y sin nada encima. De él sale el tamaño."),
                    Tip("2", "Deja el papel bien plano", "Pon algo de peso en las puntas y en los dobleces, sin tapar el borde."),
                    Tip("3", "Haz la foto desde arriba", "Sobre algo más oscuro que el papel y sin reflejos."),
                    Tip("4", "Mejor, haz dos", "En la segunda, mueve el folio y gira un poco el papel: el doble de precisión."),
                    open,
                    new TextBlock { Text = "También puedes soltar las fotos aquí.", FontSize = 12.5, Foreground = Res("MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center },
                },
            },
        };
        return new Grid { Children = { new PhotoGuide { RightCover = width }, steps } };
    }
}
