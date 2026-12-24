using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// «Tela y permisos» de la marcada (0.43): cómo se tiende la tela, hacia dónde van las prendas, qué deja la tela, rayas y cuadros, y lo que se le permite
/// a cada pieza. Lo que se elige se ve al lado, en un trozo de tela dibujado.
/// </summary>
internal sealed class MarkerFabricWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static readonly string[] AsFabric = ["Como la tela", "Sí", "No"];

    /// <summary>Permisos de una pieza, como se ven en la tabla.</summary>
    internal sealed record PieceRow(int PieceId, string Name, ComboBox HalfTurn, ComboBox Flip, TextBox Tilt, TextBox Gap);

    private readonly PatternDocument doc;
    private Marker marker;
    private readonly Func<Marker, string?> apply;
    private readonly Func<IReadOnlyList<StoredFabric>> known;
    private readonly Action<StoredFabric> remember;
    private readonly Action<string> forget;
    private readonly TextBlock message = Message();
    private readonly FabricPicture picture = new() { Height = 150 };
    private readonly List<PieceRow> rows = [];
    private readonly ToggleButton doubled, halfTurn, flip;
    private readonly TextBox width, gap, selvedge, tilt, shrinkLength, shrinkWidth, stripe, stripeAt, plaid, plaidAt, code, plies, longest, perMarker;
    private readonly ComboBox category = new() { IsEditable = true, Width = 210 };
    private readonly Button forgetIt;
    private readonly TextBlock count = new() { FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap };
    private bool ready;
    private FabricSpread spread;
    private Bundling bundling;

    public MarkerFabricWindow(PatternDocument doc, Func<IReadOnlyList<StoredFabric>> known, Action<StoredFabric> remember, Action<string> forget, Func<Marker, string?> apply)
    {
        (this.doc, marker, this.known, this.remember, this.forget, this.apply) = (doc, doc.Marker, known, remember, forget, apply);
        var o = marker.Options;
        (spread, bundling) = (o.Spread, o.Bundling);
        Setup(this, doc.MarkersOf(marker.Fabric).Count > 1 ? $"Tela y permisos: las {doc.MarkersOf(marker.Fabric).Count} marcadas de {marker.Fabric}" : $"Tela y permisos: marcada de {marker.Fabric}", Math.Min(1060, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (860, 480);
        Height = Math.Min(800, SystemParameters.WorkArea.Height - 40);

        TextBox Length(double mm, string tip)
        {
            var box = Box(mm == 0 ? "" : Units.Format(mm), 70);
            box.ToolTip = tip;
            box.TextChanged += (_, _) => Refresh();
            return box;
        }
        doubled = Chip("De cada pieza colocada salen dos", o.Doubled, "Las dos hojas se cortan a la vez: el par sale solo y se colocan la mitad de piezas. Si lo apagas, se colocan todas");
        halfTurn = Chip("Media vuelta", o.Rotate180Allowed, "Tela sin dibujo, pelo ni brillo con dirección: una pieza puede ir cabeza abajo");
        flip = Chip("Voltear", o.FlipAllowed, "Tela igual por las dos caras: una pieza puede ir del revés");
        (gap, selvedge) = (Length(o.GapMm, "Lo que se deja como poco entre dos piezas"), Length(o.SelvedgeMm, "Tela que no se usa junto a cada orillo"));
        tilt = Box(o.MaxTiltDeg == 0 ? "" : o.MaxTiltDeg.ToString("0.##", Es), 70);
        tilt.ToolTip = "Cuánto se puede inclinar una pieza para encajarla mejor. Vacío o 0: el hilo va siempre a lo largo de la tela";
        TextBox Percent(double pct, string way)
        {
            var box = Box(pct == 0 ? "" : pct.ToString("0.##", Es), 70);
            box.ToolTip = $"Lo que encoge la tela {way} después de cortarla, al lavarla o plancharla. Si da de sí, en negativo";
            box.TextChanged += (_, _) => Refresh();
            return box;
        }
        (shrinkLength, shrinkWidth) = (Percent(o.ShrinkLengthPct, "a lo largo"), Percent(o.ShrinkWidthPct, "a lo ancho"));
        (stripe, stripeAt) = (Length(o.Pattern.StripeMm, "Cada cuánto se repite la raya que va a lo largo de la tela. Vacío si no hay"), Length(o.Pattern.StripeOffsetMm, "Desde el borde de abajo hasta la primera raya"));
        (plaid, plaidAt) = (Length(o.Pattern.PlaidMm, "Cada cuánto se repite la raya que va de orillo a orillo. Vacío si no hay"), Length(o.Pattern.PlaidOffsetMm, "Desde el principio de la tela hasta la primera raya"));
        width = Length(marker.FabricWidthMm, "De orillo a orillo, sin contar los orillos");
        code = Box(o.Code);
        perMarker = Box(known().FirstOrDefault(f => f.Name == o.Category)?.MaxGarments?.ToString(Es) ?? "", 70);
        perMarker.ToolTip = "Al repartir una orden, prendas en cada marcada como mucho. Se guarda con la tela";
        plies = Box(o.MaxPlies?.ToString(Es) ?? "", 70);
        longest = Box(o.MaxSpreadMm is { } most ? Units.Format(most) : "", 70);

        var left = new StackPanel { Children = { SpreadPart(), BundlingPart(), AllowPart(), LimitsPart() } };
        var right = new StackPanel { Children = { Card(new StackPanel { Children = { picture, count } }), PatternPart(), PiecesPart() } };
        var columns = new Grid { Margin = new Thickness(20, 16, 14, 0), ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = new GridLength(16) }, new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) } } };
        Grid.SetColumn(right, 2);
        columns.Children.Add(left);
        columns.Children.Add(right);

        var ok = PrimaryBtn("Guardar", () =>
        {
            if (Apply()) Close();
        });
        var cancel = Btn("Cancelar", Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        var foot = new DockPanel { Margin = new Thickness(20, 10, 20, 14) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { ok, cancel } };
        DockPanel.SetDock(buttons, Dock.Right);
        foot.Children.Add(buttons);
        message.Margin = new Thickness(0, 0, 12, 0);
        message.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(message);
        DockPanel.SetDock(foot, Dock.Bottom);
        forgetIt = Btn("Olvidarla", Forget, "La quita de la lista de este ordenador. Las marcadas que la usan no cambian");
        var top = StoredBand();
        DockPanel.SetDock(top, Dock.Top);
        Content = new DockPanel { Children = { top, foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = columns } } };
        ready = true;
        Refresh();
    }

    internal IReadOnlyList<PieceRow> Pieces => rows;
    internal string Says => message.Text;
    internal string Count => count.Text;

    /// <summary>Pone valores como si se escribieran (prueba de humo).</summary>
    internal void Use(FabricSpread way, Bundling direction, string alongEvery, string acrossEvery)
    {
        ((RadioButton)spreadChoice.Children[(int)way]).IsChecked = true;
        ((RadioButton)bundlingChoice.Children[(int)direction]).IsChecked = true;
        (stripe.Text, plaid.Text) = (alongEvery, acrossEvery);
    }

    /// <summary>Escribe lo que encoge la tela (prueba de humo).</summary>
    internal void Shrink(string along, string across) => (shrinkLength.Text, shrinkWidth.Text) = (along, across);

    // ---------- Partes ----------

    private readonly UniformGrid spreadChoice = new() { Columns = 2 }, bundlingChoice = new() { Rows = 1 };

    private ToggleButton Chip(string text, bool on, string tip)
    {
        var chip = new ToggleButton { Style = (Style)Application.Current.FindResource("PlotChip"), Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on, ToolTip = tip };
        chip.Checked += (_, _) => Refresh();
        chip.Unchecked += (_, _) => Refresh();
        return chip;
    }

    private Border SpreadPart()
    {
        foreach (var (text, icon, more, value) in new[]
        {
            ("Abierta", "IconSpreadOpen", "Todas las hojas del derecho", FabricSpread.Open), ("Enfrentada", "IconSpreadFace", "Una del derecho y otra del revés", FabricSpread.FaceToFace),
            ("Doblada a lo largo", "IconSpreadFolded", "Orillo con orillo", FabricSpread.Folded), ("Tubular", "IconSpreadTube", "Punto sin orillos", FabricSpread.Tubular),
        })
        {
            var choice = PlotWindow.Picked(text, icon, more);
            choice.IsChecked = value == spread;
            choice.Checked += (_, _) =>
            {
                spread = value;
                Refresh();
            };
            spreadChoice.Children.Add(choice);
        }
        var wide = Field($"Ancho de la tela ({Units.Symbol})", width, 150);
        wide.HorizontalAlignment = HorizontalAlignment.Left;
        return Card(new StackPanel { Children = { Heading("Cómo se tiende la tela"), wide, spreadChoice, doubled } });
    }

    private Border BundlingPart()
    {
        foreach (var (text, icon, tip, value) in new[]
        {
            ("Todas igual", "IconSameWay", "Todas las prendas en el mismo sentido: telas con pelo o con dibujo", Bundling.SameWay),
            ("Alternas", "IconAlternateWay", "Cada prenda, al revés que la anterior", Bundling.AlternateGarments),
            ("Por tallas", "IconAlternateSizes", "Todas las de una talla en un sentido, y la talla siguiente en el otro", Bundling.AlternateSizes),
        })
        {
            var choice = PlotWindow.Picked(text, icon, null);
            (choice.ToolTip, choice.IsChecked) = (tip, value == bundling);
            choice.HorizontalContentAlignment = HorizontalAlignment.Left;
            choice.Checked += (_, _) =>
            {
                bundling = value;
                Refresh();
            };
            bundlingChoice.Children.Add(choice);
        }
        return Card(new StackPanel { Children = { Heading("Hacia dónde van las prendas"), bundlingChoice } });
    }

    private static StackPanel Fields(params (string Caption, UIElement Box)[] fields)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (caption, box) in fields) row.Children.Add(Field(caption, box, 116));
        return row;
    }

    private Border AllowPart() => Card(new StackPanel
    {
        Children =
        {
            Heading("Lo que deja la tela"),
            new WrapPanel { Children = { halfTurn, flip } },
            Fields(("Inclinar hasta (°)", tilt), ($"Entre piezas ({Units.Symbol})", gap), ($"Junto al orillo ({Units.Symbol})", selvedge)),
            new StackPanel { Orientation = Orientation.Horizontal, Children = { Field("Encoge a lo largo (%)", shrinkLength, 150), Field("Encoge a lo ancho (%)", shrinkWidth, 150) } },
            shrinkSays,
        },
    });

    private readonly TextBlock shrinkSays = Hint("");

    /// <summary>Con un ejemplo, qué se hace con lo que encoge.</summary>
    private void SayShrink(MarkerSettings o)
    {
        var (length, width) = o.Growth;
        shrinkSays.Text = length == 1 && width == 1 ? "Si la tela encoge al lavarla o plancharla, escribe cuánto: las piezas se cortan más grandes para que luego queden a su medida."
            : $"Un trozo de {Units.Format(500)} × {Units.Format(500)} {Units.Symbol} se corta de {Units.Format(500 * length)} de largo por {Units.Format(500 * width)} de ancho, y después se queda en su medida.";
    }

    /// <summary>
    /// Las telas guardadas (0.52): elegir una pone todo lo suyo, y lo que hay en la ventana se puede guardar con su nombre para usarlo en cualquier patrón.
    /// </summary>
    private Border StoredBand()
    {
        FillStored(marker.Options.Category);
        category.SelectionChanged += (_, _) =>
        {
            if (ready && category.SelectedItem is string n && known().FirstOrDefault(c => c.Name == n) is { } f) Load(StoredFabrics.On(doc, Read().Marker ?? marker, f), f.MaxGarments);
        };
        AutomationProperties.SetName(category, "Tela guardada");
        category.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => CanForget()));
        var save = Btn("Guardar esta tela", Remember, "Guarda con ese nombre todo lo de esta ventana, para usarlo en cualquier patrón. Queda en este ordenador");
        (save.Margin, forgetIt.Margin) = (new Thickness(8, 0, 6, 0), new Thickness(0));
        var says = Hint("Elige una tela que ya tengas guardada, o escribe un nombre y guarda esta.");
        (says.Margin, says.VerticalAlignment) = (new Thickness(16, 0, 0, 0), VerticalAlignment.Center);
        var name = new TextBlock { Text = "Tela", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        CanForget();
        return new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 12, 24, 12),
            Child = new DockPanel { Children = { name, category, save, forgetIt, says } },
        };
    }

    private void FillStored(string name)
    {
        var was = ready;
        ready = false;
        category.Items.Clear();
        foreach (var f in known()) category.Items.Add(f.Name);
        category.Text = name;
        ready = was;
    }

    private void CanForget() => forgetIt.Visibility = known().Any(f => f.Name == category.Text.Trim()) ? Visibility.Visible : Visibility.Collapsed;

    internal void Remember()
    {
        var (made, error) = Read();
        int? most = null;
        if (perMarker.Text.Trim().Length > 0)
        {
            if (int.TryParse(perMarker.Text.Trim(), NumberStyles.None, Es, out var n) && n is >= 1 and <= Marker.MaxQuantity) most = n;
            else error ??= "Las prendas de cada marcada tienen que ser un número entero, por ejemplo 6.";
        }
        var stored = made is null ? null : StoredFabrics.From(doc, made, category.Text, most);
        if (stored is not null) error ??= StoredFabrics.Problem(stored);
        if (error is null)
        {
            remember(stored!);
            FillStored(stored!.Name);
            CanForget();
        }
        Note(message, error ?? $"«{stored!.Name}» guardada. Está en la lista de cualquier patrón que abras en este ordenador.", error is not null);
    }

    private void Forget()
    {
        var name = category.Text.Trim();
        forget(name);
        FillStored(name);
        CanForget();
        Note(message, $"«{name}» ya no está en la lista.");
    }

    /// <summary>Pone en la ventana lo de esa marcada.</summary>
    private void Load(Marker now, int? most)
    {
        ready = false;
        var o = now.Options;
        marker = now;
        ((RadioButton)spreadChoice.Children[(int)o.Spread]).IsChecked = true;
        ((RadioButton)bundlingChoice.Children[(int)o.Bundling]).IsChecked = true;
        (spread, bundling) = (o.Spread, o.Bundling);
        (doubled.IsChecked, halfTurn.IsChecked, flip.IsChecked) = (o.Doubled, o.Rotate180Allowed, o.FlipAllowed);
        static string Mm(double mm) => mm == 0 ? "" : Units.Format(mm);
        static string Pct(double pct) => pct == 0 ? "" : pct.ToString("0.##", Es);
        (width.Text, gap.Text, selvedge.Text, tilt.Text) = (Mm(now.FabricWidthMm), Mm(o.GapMm), Mm(o.SelvedgeMm), Pct(o.MaxTiltDeg));
        (shrinkLength.Text, shrinkWidth.Text) = (Pct(o.ShrinkLengthPct), Pct(o.ShrinkWidthPct));
        (stripe.Text, stripeAt.Text, plaid.Text, plaidAt.Text) = (Mm(o.Pattern.StripeMm), Mm(o.Pattern.StripeOffsetMm), Mm(o.Pattern.PlaidMm), Mm(o.Pattern.PlaidOffsetMm));
        (plies.Text, longest.Text, perMarker.Text) = (o.MaxPlies?.ToString(Es) ?? "", o.MaxSpreadMm is { } l ? Units.Format(l) : "", most?.ToString(Es) ?? "");
        foreach (var r in rows)
        {
            var own = now.Limits.GetValueOrDefault(r.PieceId) ?? new PieceLimits();
            static int Three(bool? v) => v is null ? 0 : v.Value ? 1 : 2;
            (r.HalfTurn.SelectedIndex, r.Flip.SelectedIndex) = (Three(own.HalfTurn), Three(own.Flip));
            (r.Tilt.Text, r.Gap.Text) = (own.MaxTiltDeg?.ToString("0.##", Es) ?? "", Mm(own.ExtraGapMm));
        }
        ready = true;
        CanForget();
        Refresh();
    }

    /// <summary>Elige una tela guardada (prueba de humo).</summary>
    internal void Pick(string name) => category.SelectedItem = name;

    /// <summary>Escribe el nombre de la tela (prueba de humo).</summary>
    internal void CallIt(string name) => category.Text = name;

    private Border LimitsPart()
    {
        var suggest = Btn("Sugerir", () => code.Text = MarkerGeometry.SuggestCode(doc, marker, DateTime.Now), "Referencia, tejido, ancho, tallas y fecha");
        suggest.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(suggest, Dock.Right);
        return Card(new StackPanel
        {
            Children =
            {
                Heading("Tendido y código"),
                new StackPanel { Orientation = Orientation.Horizontal, Children = { Field("Capas como mucho", plies, 124), Field($"Largo de la mesa ({Units.Symbol})", longest, 142), Field("Prendas por marcada", perMarker, 134) } },
                Caption("Código de la marcada"),
                new DockPanel { Children = { suggest, code } },
            },
        });
    }

    private Border PatternPart()
    {
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(110) }, new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Auto } } };
        foreach (var (name, every, at, from) in new[] { ("A lo largo", stripe, stripeAt, "abajo"), ("De orillo a orillo", plaid, plaidAt, "el principio") })
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            UIElement[] cells = [label, Field($"Cada ({Units.Symbol})", every, 90), Field($"Desde {from} ({Units.Symbol})", at, 150)];
            for (var i = 0; i < cells.Length; i++)
            {
                Grid.SetRow(cells[i], row);
                Grid.SetColumn(cells[i], i);
                grid.Children.Add(cells[i]);
            }
        }
        var lines = doc.Order?.MatchLines.Count ?? 0;
        return Card(new StackPanel
        {
            Children =
            {
                Heading("Rayas y cuadros"), grid,
                Hint(lines > 0 ? $"Hay {lines} {(lines == 1 ? "línea de casado marcada" : "líneas de casado marcadas")} en las piezas: al arrimarlas, caen en su raya."
                    : "Para que casen, marca en cada pieza la línea que tiene que caer en la raya, con «Línea de casado» (en Patrón, pestaña Tallas)."),
            },
        });
    }

    private Border PiecesPart()
    {
        var table = new Grid();
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(138), new GridLength(138), new GridLength(64), new GridLength(64) }) table.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        void Put(UIElement item, int row, int column)
        {
            Grid.SetRow(item, row);
            Grid.SetColumn(item, column);
            table.Children.Add(item);
        }
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var titles = new[] { "", "Media vuelta", "Voltear", "Inclinar °", $"Hueco {Units.Symbol}" };
        for (var i = 1; i < titles.Length; i++) Put(new TextBlock { Text = titles[i], FontSize = 12, Foreground = Res("MutedTextBrush"), Margin = new Thickness(4, 0, 0, 4) }, 0, i);
        foreach (var (id, piece) in MarkerGeometry.ModelsIn(doc, marker).SelectMany(x => x.Doc.PiecesOnTable.Select(p => (Id: x.IdOf(p.Id), Piece: p))).Where(p => MarkerGeometry.CopiesOf(doc, marker, p.Id) > 0))
        {
            var own = marker.Limits.GetValueOrDefault(id) ?? new PieceLimits();
            ComboBox Three(bool? value, string what)
            {
                var box = new ComboBox { ItemsSource = AsFabric, SelectedIndex = value is null ? 0 : value.Value ? 1 : 2, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(box, $"{piece.Name}: {what}");
                return box;
            }
            TextBox Number(string text, string what, string tip)
            {
                var box = Box(text);
                (box.Margin, box.VerticalAlignment, box.ToolTip) = (new Thickness(4, 0, 0, 0), VerticalAlignment.Center, tip);
                AutomationProperties.SetName(box, $"{piece.Name}: {what}");
                return box;
            }
            var row = new PieceRow(id, piece.Name, Three(own.HalfTurn, "media vuelta"), Three(own.Flip, "voltear"),
                Number(own.MaxTiltDeg?.ToString("0.##", Es) ?? "", "inclinar", "Grados que se puede inclinar. Vacío: como la tela"),
                Number(own.ExtraGapMm == 0 ? "" : Units.Format(own.ExtraGapMm), "hueco", "Hueco a su alrededor, además del que se deja entre piezas. Sirve para cortar mejor cuellos y piezas pequeñas"));
            rows.Add(row);
            var k = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var instance = new MarkerInstance(id, doc.ForMarkers.SizesOf(id).BaseIndex, 0);
            var name = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            name.Children.Add(new TrayPicture(MarkerGeometry.InstanceShape(doc, marker, instance), MarkerBook.ColorOf(instance), 1) { Width = 36, Height = 26, Margin = new Thickness(0, 0, 8, 0) });
            name.Children.Add(new TextBlock { Text = piece.Name, ToolTip = piece.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            Put(name, k, 0);
            Put(row.HalfTurn, k, 1);
            Put(row.Flip, k, 2);
            Put(row.Tilt, k, 3);
            Put(row.Gap, k, 4);
        }
        return Card(new StackPanel { Children = { Heading("Permisos de cada pieza"), rows.Count > 0 ? table : Hint("Esta marcada no lleva ninguna pieza todavía.") } });
    }

    // ---------- Leer y guardar ----------

    private static bool TryDegrees(string text, out double? degrees)
    {
        degrees = null;
        text = text.Trim().TrimEnd('°').Trim();
        if (text.Length == 0) return true;
        if (!double.TryParse(text.Replace('.', ','), NumberStyles.Float, Es, out var v)) return false;
        degrees = v;
        return true;
    }

    /// <summary>La marcada como está escrita, o por qué no vale.</summary>
    private (Marker? Marker, string? Error) Read()
    {
        string? error = null;
        double Length(TextBox box, string what)
        {
            if (box.Text.Trim().Length == 0) return 0;
            if (Units.TryParse(box.Text, out var mm)) return mm;
            error ??= $"{what}: escribe un número, por ejemplo 1,5.";
            return 0;
        }
        double Degrees(TextBox box, string what)
        {
            if (!TryDegrees(box.Text, out var v)) error ??= $"{what}: los grados no son un número.";
            return v ?? 0;
        }
        double Percent(TextBox box)
        {
            var text = box.Text.Trim().TrimEnd('%').Trim();
            if (text.Length == 0) return 0;
            if (double.TryParse(text.Replace('.', ',').Replace('−', '-'), NumberStyles.Float, Es, out var v)) return v;
            error ??= "Lo que encoge la tela es un tanto por ciento, por ejemplo 3.";
            return 0;
        }
        int? most = null;
        if (plies.Text.Trim().Length > 0)
        {
            if (int.TryParse(plies.Text.Trim(), NumberStyles.Integer, Es, out var n)) most = n;
            else error ??= "Las capas como mucho tienen que ser un número entero.";
        }
        var settings = new MarkerSettings(code.Text.Trim(), Length(gap, "Entre piezas"), Length(selvedge, "Junto al orillo"), spread, halfTurn.IsChecked == true, flip.IsChecked == true, category.Text.Trim(), most,
            longest.Text.Trim().Length == 0 ? null : Length(longest, "Largo máximo"))
        {
            Doubled = doubled.IsChecked == true, Bundling = bundling, MaxTiltDeg = Degrees(tilt, "Inclinar"),
            ShrinkLengthPct = Percent(shrinkLength), ShrinkWidthPct = Percent(shrinkWidth),
            Pattern = new FabricPattern(Length(stripe, "Rayas a lo largo"), Length(stripeAt, "Rayas a lo largo"), Length(plaid, "Rayas de orillo a orillo"), Length(plaidAt, "Rayas de orillo a orillo")),
        };
        static bool? Three(ComboBox box) => box.SelectedIndex switch { 1 => true, 2 => false, _ => null };
        var limits = marker.Limits.Where(l => rows.All(r => r.PieceId != l.Key)).ToDictionary(l => l.Key, l => l.Value);
        foreach (var r in rows)
        {
            if (!TryDegrees(r.Tilt.Text, out var degrees)) error ??= $"{r.Name}: los grados no son un número.";
            // El hueco de cada lado tiene su ventana: aquí se conserva.
            var own = new PieceLimits { Sides = marker.Limits.GetValueOrDefault(r.PieceId)?.Sides, HalfTurn = Three(r.HalfTurn), Flip = Three(r.Flip), MaxTiltDeg = degrees, ExtraGapMm = Length(r.Gap, r.Name) };
            if (!own.IsDefault) limits[r.PieceId] = own;
        }
        if (error is not null) return (null, error);
        var made = marker with { FabricWidthMm = Length(width, "Ancho de la tela"), Settings = settings, Limits = limits };
        if (error is not null) return (null, error);
        return made.Validate() is { } why ? (null, why) : (made, null);
    }

    private void Refresh()
    {
        if (!ready) return;
        doubled.Visibility = spread == FabricSpread.Open ? Visibility.Collapsed : Visibility.Visible;
        var (made, error) = Read();
        Note(message, error ?? "", error: true);
        if (made is null) return;
        picture.Show(made);
        SayShrink(made.Options);
        var pieces = MarkerGeometry.RequiredInstances(doc, made).Count;
        count.Text = (made.Options.Spread == FabricSpread.Folded ? $"Doblada queda en {Units.Format(made.LayWidthMm)} {Units.Symbol} de ancho. " : "")
            + $"{(pieces == 1 ? "Se coloca 1 pieza" : $"Se colocan {pieces} piezas")}" + (made.Options.PerPlacement == 2 ? ", y de cada una salen dos." : ".");
    }

    /// <summary>Guarda, en todas las marcadas de ese tejido. Las piezas que con esta tela ya no hacen falta se quitan.</summary>
    internal bool Apply()
    {
        var (made, error) = Read();
        if (made is not null) error = apply(made);
        Note(message, error ?? "", error: true);
        return error is null;
    }
}

/// <summary>Un trozo de la tela como va a quedar: hojas, doblez, rayas y el sentido de las prendas.</summary>
internal sealed class FabricPicture : FrameworkElement
{
    private Marker? marker;

    public void Show(Marker now)
    {
        marker = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (marker is not { } m || ActualWidth < 60 || ActualHeight < 60) return;
        var o = m.Options;
        var (left, top, right, bottom) = (14.0, 24.0, ActualWidth - 18, ActualHeight - 30);
        var k = (bottom - top) / m.LayWidthMm;
        var (line, muted, cloth) = (new Pen(Res("IconBrush"), 1.4), Res("MutedTextBrush"), new SolidColorBrush(Color.FromRgb(0xFD, 0xFC, 0xF8)));
        // La hoja de debajo asoma por arriba: del derecho, o del revés (gris) si va enfrentada.
        if (o.Spread != FabricSpread.Open)
            dc.DrawRectangle(o.Spread == FabricSpread.FaceToFace ? Res("SegmentBackBrush") : cloth, line, new Rect(left + 7, top - 7, right - left, bottom - top));
        var area = new Rect(left, top, right - left, bottom - top);
        dc.DrawRectangle(cloth, line, area);
        dc.PushClip(new RectangleGeometry(area));
        var stripes = new Pen(new SolidColorBrush(Color.FromRgb(0xC4, 0x7F, 0xA8)), 1.2);
        if (o.Pattern.PlaidMm * k > 3) foreach (var x in MarkerGeometry.Lines(o.Pattern.PlaidMm, o.Pattern.PlaidOffsetMm, area.Width / k)) dc.DrawLine(stripes, new Point(left + x * k, top), new Point(left + x * k, bottom));
        if (o.Pattern.StripeMm * k > 3) foreach (var y in MarkerGeometry.Lines(o.Pattern.StripeMm, o.Pattern.StripeOffsetMm, m.LayWidthMm)) dc.DrawLine(stripes, new Point(left, bottom - y * k), new Point(right, bottom - y * k));
        // Cuatro prendas de ejemplo, de dos tallas, con su flecha de sentido.
        var wide = Math.Min(area.Width / 4.6, 92);
        for (var i = 0; i < 4; i++)
        {
            var back = o.Bundling switch { Bundling.AlternateGarments => i % 2 == 1, Bundling.AlternateSizes => i >= 2, _ => false };
            var box = new Rect(left + 12 + i * (wide + 6), top + area.Height * 0.24, wide, area.Height * 0.52);
            dc.DrawRoundedRectangle(MarkerSurface.SizeBrush(i < 2 ? 1 : 3), new Pen(Brushes.DimGray, 1), box, 4, 4);
            var (from, to, y) = (box.Left + 14, box.Right - 14, box.Top + box.Height / 2);
            var arrow = new Pen(Brushes.DimGray, 1.6);
            dc.DrawLine(arrow, new Point(from, y), new Point(to, y));
            var tip = back ? from : to;
            foreach (var way in new[] { -5, 5 }) dc.DrawLine(arrow, new Point(tip, y), new Point(tip + (back ? 7 : -7), y + way));
        }
        dc.Pop();
        void Write(string text, double x, double y)
        {
            var t = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11.5, muted, 1);
            dc.DrawText(t, new Point(x, y));
        }
        var (low, high) = o.Spread switch { FabricSpread.Tubular => ("Doblez", "Doblez"), FabricSpread.Folded => ("Doblez", "Orillos"), _ => ("Orillo", "Orillo") };
        Write(low, left, bottom + 4);
        Write(high, left, o.Spread == FabricSpread.Open ? top - 18 : top - 24);
    }
}
