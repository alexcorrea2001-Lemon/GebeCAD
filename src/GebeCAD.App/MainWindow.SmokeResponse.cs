using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;

namespace GebeCAD.App;

/// <summary>
/// 0.52.1: que la ventana responda. De todas las herramientas se sale (Esc, menú del botón derecho, su propio botón) y el dibujo sigue al
/// ratón aunque el ratón avise mil veces por segundo.
/// </summary>
public partial class MainWindow
{
    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);

    private void RunResponseSmokeTest()
    {
        var saved = editor.Document;
        SetValueMode(false);
        var wrong = new List<string>();
        CheckExits(wrong);
        CheckRealMouse(wrong);
        FindStalls();
        SetValueMode(false);
        editor.Reset(saved);
        Surface.FitToDocument();
        Execute("select");
        if (wrong.Count > 0) throw new InvalidOperationException($"No responde: {string.Join("; ", wrong)}");
    }

    /// <summary>Una tecla, como si se pulsara: donde esté el foco y desde la ventana hacia dentro.</summary>
    private void PressKey(Key key)
    {
        var target = Keyboard.FocusedElement as UIElement ?? Surface;
        foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this)!, Environment.TickCount, key) { RoutedEvent = routed };
            target.RaiseEvent(e);
            if (e.Handled) return;
        }
    }

    private void CheckExits(List<string> wrong)
    {
        var start = GbcSerializer.Serialize(ReviewPattern());
        var stuck = new Dictionary<string, List<string>>();
        void Click(double x, double y)
        {
            var at = Surface.View.WorldToScreen(new Vec2(x, y));
            Surface.SimulateMove(at);
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        foreach (var id in tools.Keys.Where(k => k != "select"))
        {
            void Try(string how, Action leave)
            {
                editor.Reset(GbcSerializer.Deserialize(start));
                Surface.FitToDocument();
                Execute("select");
                Execute(id);
                if (currentTool != id) throw new InvalidOperationException($"No se ha podido elegir «{id}».");
                var said = resultsShown;
                leave();
                // Las que con «Aceptar» hacen algo (guardar una posición) siguen puestas.
                if (currentTool == "select" || resultsShown != said) return;
                if (!stuck.TryGetValue(how, out var list)) stuck[how] = list = [];
                list.Add(id);
            }
            Try("Esc nada más elegirla", () => PressKey(Key.Escape));
            Try("Esc con el foco en un botón", () =>
            {
                QuickBarPanel.Children.OfType<FrameworkElement>().First().Focus();
                PressKey(Key.Escape);
            });
            Try("Esc a medias", () =>
            {
                Click(100, 250);
                Click(260, 180);
                for (var i = 0; i < 6 && currentTool != "select"; i++) PressKey(Key.Escape);
            });
            Try("Cancelar del botón derecho", () => RunCanvasMenu("cancel"));
            Try("Cancelar del botón derecho, a medias", () =>
            {
                Click(100, 250);
                RunCanvasMenu("cancel");
            });
            Try("Aceptar del botón derecho sin nada hecho", () => RunCanvasMenu("ok"));
            Try("volver a pulsar su botón", () =>
            {
                toolSince = 0;
                ribbon.Click(id);
            });
        }
        foreach (var (how, ids) in stuck)
        {
            Console.WriteLine($"Salir: no se sale con «{how}» de {ids.Count} de {tools.Count - 1}: {string.Join(", ", ids)}");
            wrong.Add($"con «{how}» no se sale de {ids.Count} herramientas");
        }
    }

    /// <summary>
    /// Mueve el ratón de verdad (los avisos los manda Windows) y mira cada cuánto pinta la ventana. <paramref name="extraMs"/>: lo que cuesta
    /// de más atender cada posición, para que se parezca a un ordenador más lento que el de las pruebas.
    /// </summary>
    /// <remarks>
    /// WPF no enseña un fotograma hasta que le llega un temporizador de Windows, y Windows solo los da cuando no quedan avisos del ratón por
    /// atender. Si el temporizador no llega, la pantalla está congelada: eso es lo que se mide, porque aquí no hay pantalla que mirar.
    /// </remarks>
    private (int Moves, double PerSecond, double WorstMs) RealMouse(FrameworkElement over, int perSecond, double extraMs, double seconds = 1.5)
    {
        var a = over.PointToScreen(new Point(over.ActualWidth * 0.15, over.ActualHeight * 0.3));
        var b = over.PointToScreen(new Point(over.ActualWidth * 0.85, over.ActualHeight * 0.85));
        var (w, h) = (SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var moves = 0;
        var frames = new List<double>();
        var clock = Stopwatch.StartNew();
        void Moved(object sender, MouseEventArgs e) => moves++;
        var refresh = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
        refresh.Tick += (_, _) => frames.Add(clock.Elapsed.TotalMilliseconds);
        void Slow(Vec2 at)
        {
            var spin = Stopwatch.StartNew();
            while (spin.Elapsed.TotalMilliseconds < extraMs) { }
        }
        over.PreviewMouseMove += Moved;
        Surface.CursorMoved += Slow;
        MarkerArea.CursorMoved += Slow;
        refresh.Start();
        var loop = new DispatcherFrame();
        var hand = new Thread(() =>
        {
            var own = Stopwatch.StartNew();
            for (var i = 0; own.Elapsed.TotalSeconds < seconds; i++)
            {
                var t = i / (double)perSecond;
                while (own.Elapsed.TotalSeconds < t) Thread.SpinWait(50);
                var (x, y) = (a.X + (b.X - a.X) * (0.5 + 0.5 * Math.Sin(t * 5)), a.Y + (b.Y - a.Y) * (0.5 + 0.5 * Math.Cos(t * 7)));
                mouse_event(0x8001, (int)(x * 65535 / w), (int)(y * 65535 / h), 0, UIntPtr.Zero);
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Send, () => loop.Continue = false);
        }) { IsBackground = true };
        hand.Start();
        Dispatcher.PushFrame(loop);
        refresh.Stop();
        over.PreviewMouseMove -= Moved;
        Surface.CursorMoved -= Slow;
        MarkerArea.CursorMoved -= Slow;
        frames.Insert(0, 0);
        frames.Add(clock.Elapsed.TotalMilliseconds);
        return (moves, (frames.Count - 2) / clock.Elapsed.TotalSeconds, frames.Zip(frames.Skip(1), (p, n) => n - p).Max());
    }

    private void CheckRealMouse(List<string> wrong)
    {
        editor.Reset(GbcSerializer.Deserialize(GbcSerializer.Serialize(ReviewPattern())));
        Surface.FitToDocument();
        Topmost = true;
        Activate();
        Surface.Focus();
        UpdateLayout();
        void Measure(string what, FrameworkElement over, int perSecond, double extraMs)
        {
            var (moves, rate, worst) = RealMouse(over, perSecond, extraMs);
            Console.WriteLine($"Ratón de verdad, {what}, {perSecond} avisos/s, {extraMs} ms de más: {moves} atendidos, {rate:0} turnos/s para la pantalla, el parón más largo {worst:0} ms");
            if (moves == 0) wrong.Add($"{what}: la ventana no ha recibido el ratón");
            else if (worst > 120 || rate < 20) wrong.Add($"{what} con {perSecond} avisos/s y {extraMs} ms de más: {rate:0} turnos/s, parón de {worst:0} ms");
        }
        Execute("line");
        var at = Surface.View.WorldToScreen(new Vec2(-40, -100));
        Surface.Simulate(MouseButton.Left, true, at);
        Surface.Simulate(MouseButton.Left, false, at);
        foreach (var (rate, extra) in new[] { (125, 0.0), (1000, 0), (1000, 3), (125, 10) }) Measure("con «Línea» a medias", Surface, rate, extra);
        Execute("hideLines");
        Measure("con «Ocultar líneas»", Surface, 1000, 3);
        Execute("select");
        Measure("con «Seleccionar»", Surface, 1000, 3);
        Topmost = false;
    }
}
