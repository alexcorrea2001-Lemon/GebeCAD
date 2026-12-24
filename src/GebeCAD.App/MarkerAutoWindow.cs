using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>
/// «Colocar sola» (0.44): cuánto tiempo busca y qué coloca. Mientras busca se ve la mejor que lleva; se puede parar cuando se quiera. La marcada de
/// verdad no cambia hasta que se acepta.
/// </summary>
internal sealed class MarkerAutoWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private readonly PatternDocument doc;
    private readonly Marker marker;
    private readonly Func<Marker, string?> apply;
    private readonly Border picture = new() { Height = 380 };
    private readonly TextBlock length = new() { FontSize = 26, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock used = new() { FontSize = 13, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar bar = new() { Height = 6, Maximum = 1, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Hidden };
    private readonly TextBlock message = Message();
    private readonly TextBox minutes = Box("10", 60);
    private readonly ToggleButton onFold;
    private readonly StackPanel options = new() { Width = 270 };
    private readonly Button start, accept;
    private readonly bool hadAll;
    private readonly double before;
    private TimeSpan time = TimeSpan.FromMinutes(1);
    private bool keep, written;
    private CancellationTokenSource? stop;
    private Marker? best;

    public MarkerAutoWindow(PatternDocument doc, Func<Marker, string?> apply)
    {
        (this.doc, marker, this.apply) = (doc, doc.Marker, apply);
        Setup(this, $"Colocar sola: marcada de {marker.Fabric}", Math.Min(1000, SystemParameters.WorkArea.Width - 40));
        var placed = MarkerGeometry.ValidPlacements(doc, marker).Count;
        hadAll = placed > 0 && MarkerGeometry.Unplaced(doc, marker).Count == 0 && MarkerGeometry.Issues(doc, marker).Count == 0;
        before = MarkerGeometry.Length(doc, marker);

        onFold = new ToggleButton
        {
            Style = (Style)Application.Current.FindResource("PlotChip"), Content = new TextBlock { Text = "Las que tienen lomo, al doblez", TextWrapping = TextWrapping.Wrap },
            IsChecked = marker.Placements.Any(p => p.Folded), ToolTip = "Se colocan por la mitad, en el doblez de la tela. De cada una sale una pieza entera",
        };
        options.Children.Add(TimePart());
        if (placed > 0) options.Children.Add(WhatPart(placed));
        if (MarkerGeometry.RequiredInstances(doc, marker).Any(i => MarkerGeometry.CanFold(doc, marker, i))) options.Children.Add(Card(new StackPanel { Children = { Heading("Doblez"), onFold } }));
        options.Children.Add(Card(new StackPanel { Children = { Heading("Lo que respeta"), Rules() } }));

        start = PrimaryBtn("Empezar", Toggle);
        accept = Btn("Usar esta marcada", Accept, "La marcada queda como la que se ve. Se puede deshacer");
        accept.IsEnabled = false;
        var cancel = Btn("Cancelar", Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Children = { start, accept, cancel } };

        var right = new StackPanel { Children = { Card(new StackPanel { Children = { length, used, bar, new Border { Height = 12 }, picture } }), message, buttons } };
        var columns = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(16) }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } } };
        Grid.SetColumn(right, 2);
        columns.Children.Add(options);
        columns.Children.Add(right);
        Content = new Border { Padding = new Thickness(20, 16, 20, 16), Child = columns };
        Show(marker);
        if (placed == 0)
        {
            length.Text = "La tela está vacía";
            used.Text = $"{MarkerGeometry.RequiredInstances(doc, marker).Count} piezas por colocar.";
        }
        Closed += (_, _) => stop?.Cancel();
    }

    /// <summary>La mejor encontrada hasta ahora (para la prueba de humo).</summary>
    internal Marker? Best => best;
    internal bool Working => stop is not null;
    internal string Says => message.Text;

    /// <summary>Pone el tiempo sin tocar las casillas (prueba de humo).</summary>
    internal void Use(TimeSpan seconds, bool keepPlaced) => (time, written, keep) = (seconds, false, keepPlaced);

    // ---------- Opciones ----------

    private Border TimePart()
    {
        var picks = new UniformGrid { Columns = 2 };
        foreach (var (text, more, span) in new (string, string, TimeSpan?)[]
        {
            ("Rápido", "10 segundos", TimeSpan.FromSeconds(10)), ("Normal", "1 minuto", TimeSpan.FromMinutes(1)), ("A fondo", "5 minutos", TimeSpan.FromMinutes(5)), ("Otro", "Los que escribas", null),
        })
        {
            var pick = PlotWindow.Picked(text, null, more);
            pick.HorizontalContentAlignment = HorizontalAlignment.Left;
            pick.Padding = new Thickness(10, 5, 6, 5);
            pick.IsChecked = span == time;
            pick.Checked += (_, _) =>
            {
                written = span is null;
                minutes.IsEnabled = written;
                if (span is { } fixedTime) time = fixedTime;
                else minutes.Focus();
            };
            picks.Children.Add(pick);
        }
        minutes.IsEnabled = false;
        System.Windows.Automation.AutomationProperties.SetName(minutes, "Minutos");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { minutes, new TextBlock { Text = "minutos", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedTextBrush") } } };
        return Card(new StackPanel { Children = { Heading("Cuánto busca"), picks, row, Hint("Con más tiempo encuentra algo mejor. Puedes pararla cuando quieras y quedarte con la mejor.") } });
    }

    private Border WhatPart(int placed)
    {
        var picks = new UniformGrid { Columns = 1 };
        foreach (var (text, more, value) in new[] { ("Todas", "Empieza de cero", false), ("Solo las de la bandeja", $"{(placed == 1 ? "La que ya está" : $"Las {placed} que ya están")} en la tela no se {(placed == 1 ? "mueve" : "mueven")}", true) })
        {
            var pick = PlotWindow.Picked(text, null, more);
            pick.HorizontalContentAlignment = HorizontalAlignment.Left;
            pick.Padding = new Thickness(10, 5, 6, 5);
            pick.IsChecked = value == keep;
            pick.Checked += (_, _) => keep = value;
            picks.Children.Add(pick);
        }
        return Card(new StackPanel { Children = { Heading("Qué piezas coloca"), picks } });
    }

    /// <summary>Los permisos de la tela en pocas palabras: son los que más cambian lo que se aprovecha.</summary>
    private TextBlock Rules()
    {
        var o = marker.Options;
        var words = $"Media vuelta: {(o.Rotate180Allowed ? "sí" : "no")}. Voltear: {(o.FlipAllowed ? "sí" : "no")}. Inclinar: {(o.MaxTiltDeg > 0 ? "hasta " + MarkerGeometry.Degrees(o.MaxTiltDeg) : "no")}.";
        words += " Y lo demás de «Tela y permisos»: separación, orillo, rayas, zonas malas y piezas unidas.";
        var text = Hint(words);
        text.Margin = new Thickness(0);
        return text;
    }

    // ---------- Buscar ----------

    private void Toggle()
    {
        if (stop is { } running)
        {
            running.Cancel();
            start.IsEnabled = false;
            Note(message, "Parando…");
            return;
        }
        if (written)
        {
            if (!double.TryParse(minutes.Text.Trim().Replace('.', ','), NumberStyles.Float, Es, out var m) || m is <= 0 or > 600)
            {
                Note(message, "Escribe los minutos, por ejemplo 10. Como mucho, 600.", error: true);
                return;
            }
            time = TimeSpan.FromMinutes(m);
        }
        _ = Run();
    }

    internal async Task Run()
    {
        var mine = stop = new CancellationTokenSource();
        var how = new AutoPlacing(time, keep, onFold.IsChecked == true) { Seed = Environment.TickCount & 0xFFFF };
        best = null;
        Main(start);
        (options.IsEnabled, accept.IsEnabled, start.Content, bar.Value, bar.Visibility) = (false, false, "Parar", 0, Visibility.Visible);
        Note(message, "");
        // Con una copia del patrón: mientras busca, esta ventana y la de detrás siguen usando el suyo.
        var copy = doc.CloneApart();
        // Las mejoras llegan muy seguidas al principio: se enseña la última, unas cuantas veces por segundo.
        Marker? latest = null;
        var show = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        show.Tick += (_, _) =>
        {
            if (Interlocked.Exchange(ref latest, null) is { } now) Show(now);
        };
        show.Start();
        try
        {
            var made = await Task.Run(() => MarkerGeometry.PlaceAll(copy, marker, how, m => Interlocked.Exchange(ref latest, m), v => Dispatcher.BeginInvoke(() => bar.Value = v), mine.Token));
            Interlocked.Exchange(ref latest, null);
            best = made.Marker;
            Show(best);
            accept.IsEnabled = best.Placements.Count > 0;
            if (accept.IsEnabled) Main(accept); // ya hay algo que usar
            Finish(made);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            Note(message, "No se ha podido colocar: " + e.Message, error: true);
        }
        finally
        {
            show.Stop();
            stop = null;
            mine.Dispose();
            (options.IsEnabled, start.IsEnabled, start.Content, bar.Visibility) = (true, true, "Buscar otra vez", Visibility.Hidden);
        }
    }

    /// <summary>Cuál es el botón principal ahora mismo: empezar o usar la que ha encontrado.</summary>
    private void Main(Button which)
    {
        foreach (var b in new[] { start, accept })
        {
            if (b == which) b.SetResourceReference(StyleProperty, "AccentButtonStyle");
            else b.ClearValue(StyleProperty);
            (b.IsDefault, b.FontWeight) = (b == which, b == which ? FontWeights.SemiBold : FontWeights.Normal);
        }
    }

    private void Finish(AutoPlaced made)
    {
        var now = MarkerGeometry.Length(doc, made.Marker);
        if (made.TooBig.Count > 0)
        {
            var names = string.Join(", ", made.TooBig.Select(i => doc.ForMarkers.PieceOf(i.PieceId).Name).Distinct());
            Note(message, $"{(made.TooBig.Count == 1 ? "Una pieza no cabe" : $"{made.TooBig.Count} piezas no caben")} en el ancho de la tela tal como se permite ponerlas ({names}). Se quedan en la bandeja.", error: true);
        }
        else if (hadAll && now > before + 0.5) Note(message, $"La que ya tenías mide {Units.Format(now - before)} {Units.Symbol} menos: es mejor quedarte con ella, o buscar más tiempo.", error: true);
        else if (hadAll && before - now > 0.5) Note(message, $"{Units.Format(before - now)} {Units.Symbol} más corta que la que tenías.");
        else if (marker.Options.MaxSpreadMm is { } most && now > most) Note(message, $"Pasa del largo máximo de tendido, {Units.Format(most)} {Units.Symbol}.", error: true);
        else Note(message, "Todas las piezas están colocadas.");
    }

    private void Show(Marker m)
    {
        picture.Child = new MarkerPicture(doc, m);
        length.Text = $"{Units.Format(MarkerGeometry.Length(doc, m))} {Units.Symbol} de largo";
        used.Text = $"Tela aprovechada: {MarkerGeometry.EfficiencyPercent(doc, m).ToString("0.0", Es)} %. {m.Placements.Count} piezas colocadas.";
    }

    internal void Accept()
    {
        if (best is null) return;
        if (apply(best) is { } error) Note(message, error, error: true);
        else Close();
    }
}
