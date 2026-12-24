using System.Globalization;
using System.Windows;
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
    private readonly Marker marker;
    private readonly Func<Marker, string?> apply;
    private readonly TextBlock message = Message();
    private readonly FabricPicture picture = new() { Height = 150 };
    private readonly List<PieceRow> rows = [];
    private readonly ToggleButton doubled, halfTurn, flip;
    private readonly TextBox gap, selvedge, tilt, shrinkLength, shrinkWidth, stripe, stripeAt, plaid, plaidAt, code, plies, longest;
    private readonly ComboBox category = new() { IsEditable = true };
    private readonly TextBlock count = new() { FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap };
    private bool ready;
    private FabricSpread spread;
    private Bundling bundling;

    public MarkerFabricWindow(PatternDocument doc, IReadOnlyList<MarkerCategory> categories, Action<MarkerCategory> saveCategory, Func<Marker, string?> apply)
    {
        (this.doc, marker, this.apply) = (doc, doc.Marker, apply);
        var o = marker.Options;
        (spread, bundling) = (o.Spread, o.Bundling);
        Setup(this, $"Tela y permisos: marcada de {marker.Fabric}", Math.Min(1060, SystemParameters.WorkArea.Width - 30));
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
        code = Box(o.Code);
        plies = Box(o.MaxPlies?.ToString(Es) ?? "", 70);
        longest = Box(o.MaxSpreadMm is { } most ? Units.Format(most) : "", 70);

        var left = new StackPanel { Children = { SpreadPart(), BundlingPart(), AllowPart(), LimitsPart(categories, saveCategory) } };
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
        Content = new DockPanel { Children = { foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = columns } } };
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
        return Card(new StackPanel { Children = { Heading("Cómo se tiende la tela"), spreadChoice, doubled } });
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

    private Border LimitsPart(IReadOnlyList<MarkerCategory> categories, Action<MarkerCategory> saveCategory)
    {
        var suggest = Btn("Sugerir", () => code.Text = MarkerGeometry.SuggestCode(doc, marker, DateTime.Now), "Referencia, tejido, ancho, tallas y fecha");
        suggest.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(suggest, Dock.Right);
        foreach (var c in categories) category.Items.Add(c.Name);
        category.Text = marker.Options.Category;
        category.SelectionChanged += (_, _) =>
        {
            if (category.SelectedItem is not string n || categories.FirstOrDefault(c => c.Name == n) is not { } known) return;
            plies.Text = known.MaxPlies?.ToString(Es) ?? "";
            longest.Text = known.MaxSpreadMm is { } l ? Units.Format(l) : "";
        };
        var save = Btn("Recordar para esta tela", () =>
        {
            var (made, error) = Read();
            if (made is not null && made.Options.Category.Length == 0) error = "Escribe qué tela es, por ejemplo «Punto fino» o «Vaquero».";
            if (error is null) saveCategory(new MarkerCategory { Name = made!.Options.Category, MaxPlies = made.Options.MaxPlies, MaxSpreadMm = made.Options.MaxSpreadMm });
            Note(message, error ?? $"«{made!.Options.Category}» guardada en este ordenador.", error is not null);
        }, "Guarda estas capas y este largo con ese nombre, en este ordenador");
        save.HorizontalAlignment = HorizontalAlignment.Left;
        save.VerticalAlignment = VerticalAlignment.Bottom;
        save.Margin = new Thickness(0, 0, 0, 8);
        return Card(new StackPanel
        {
            Children =
            {
                Heading("Tendido y código"),
                new StackPanel { Orientation = Orientation.Horizontal, Children = { Field("Tipo de tela", category, 128), Field("Hojas como mucho", plies, 118), Field($"Largo máximo ({Units.Symbol})", longest, 118) } },
                save,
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
                System.Windows.Automation.AutomationProperties.SetName(box, $"{piece.Name}: {what}");
                return box;
            }
            TextBox Number(string text, string what, string tip)
            {
                var box = Box(text);
                (box.Margin, box.VerticalAlignment, box.ToolTip) = (new Thickness(4, 0, 0, 0), VerticalAlignment.Center, tip);
                System.Windows.Automation.AutomationProperties.SetName(box, $"{piece.Name}: {what}");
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
            else error ??= "Las hojas como mucho tienen que ser un número entero.";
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
        var made = marker with { Settings = settings, Limits = limits };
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

    /// <summary>Guarda. Las piezas que con esta tela ya no hacen falta se quitan, y las dobladas se abren si ya no hay doblez.</summary>
    internal bool Apply()
    {
        var (made, error) = Read();
        if (made is not null)
        {
            made = made with { Placements = [.. made.Placements.Select(p => p.Folded && !MarkerGeometry.CanFold(doc, made, p.Instance) ? p with { Folded = false } : p)] };
            var needed = MarkerGeometry.RequiredInstances(doc, made).ToHashSet();
            made = made with { Placements = [.. made.Placements.Where(p => needed.Contains(p.Instance))] };
            error = apply(made);
        }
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
