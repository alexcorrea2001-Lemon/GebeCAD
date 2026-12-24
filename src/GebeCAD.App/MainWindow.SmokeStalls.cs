using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;

namespace GebeCAD.App;

/// <summary>Qué estaba pasando dentro de cada parón de la ventana mientras se mueve el ratón (para buscar la causa de los tirones).</summary>
public partial class MainWindow
{
    private sealed record Beat(double At, string What, int Gen0, int Gen1, int Gen2, double PauseMs, int Methods, long Bytes);

    /// <summary>Con un ratón de verdad, ningún aviso puede tardar tanto que se note.</summary>
    private void CheckStalls(List<string> wrong)
    {
        // Uno suelto puede ser el propio ordenador de las pruebas; más de uno, o uno muy largo, es nuestro.
        const double limitMs = 45, tooLongMs = 120;
        editor.Reset(GbcSerializer.Deserialize(GbcSerializer.Serialize(ReviewPattern())));
        Surface.FitToDocument();
        Topmost = true;
        Activate();
        Surface.Focus();
        UpdateLayout();
        foreach (var (id, seconds) in new[] { ("line", 6.0), ("movePiece", 2), ("hideLines", 2), ("select", 2) })
        {
            Execute("select");
            Execute(id);
            if (id is "line" or "movePiece")
            {
                var at = Surface.View.WorldToScreen(id == "line" ? new Vec2(-40, -100) : new Vec2(100, 250));
                Surface.Simulate(MouseButton.Left, true, at);
                Surface.Simulate(MouseButton.Left, false, at);
            }
            var slowest = Stalls($"«{id}»", seconds).Where(ms => ms > limitMs).ToArray();
            if (slowest.Length > 1 || slowest.Any(ms => ms > tooLongMs)) wrong.Add($"con «{id}» atender el ratón tardó {string.Join(", ", slowest.Select(ms => ms.ToString("0")))} ms de una vez");
        }
        Topmost = false;
        Execute("select");
    }

    /// <summary>Mueve el ratón y devuelve lo que tardó en atenderse cada aviso (ms).</summary>
    private double[] Stalls(string what, double seconds)
    {
        var beats = new List<Beat>(20000);
        var clock = Stopwatch.StartNew();
        var name = typeof(DispatcherOperation).GetProperty("Name", BindingFlags.NonPublic | BindingFlags.Instance);
        void Note(string label) => beats.Add(new Beat(clock.Elapsed.TotalMilliseconds, label, GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2),
            GC.GetTotalPauseDuration().TotalMilliseconds, (int)System.Runtime.JitInfo.GetCompiledMethodCount(false), GC.GetTotalAllocatedBytes()));
        string Label(DispatcherOperation op) => $"{name?.GetValue(op)} ({op.Priority})";
        void Started(object sender, DispatcherHookEventArgs e) => Note("empieza " + Label(e.Operation));
        void Ended(object sender, DispatcherHookEventArgs e) => Note("acaba " + Label(e.Operation));
        void Moving(object sender, MouseEventArgs e) => Note("ratón");
        void Moved(object sender, MouseEventArgs e) => Note("ratón atendido");
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => Note("temporizador");
        var a = Surface.PointToScreen(new Point(Surface.ActualWidth * 0.15, Surface.ActualHeight * 0.3));
        var b = Surface.PointToScreen(new Point(Surface.ActualWidth * 0.85, Surface.ActualHeight * 0.85));
        var (w, h) = (SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var loop = new DispatcherFrame();
        var hand = new Thread(() =>
        {
            var own = Stopwatch.StartNew();
            while (own.Elapsed.TotalSeconds < seconds)
            {
                var t = own.Elapsed.TotalSeconds;
                var (x, y) = (a.X + (b.X - a.X) * (0.5 + 0.5 * Math.Sin(t * 5)), a.Y + (b.Y - a.Y) * (0.5 + 0.5 * Math.Cos(t * 7)));
                mouse_event(0x8001, (int)(x * 65535 / w), (int)(y * 65535 / h), 0, UIntPtr.Zero);
                Thread.Sleep(1);
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Send, () => loop.Continue = false);
        }) { IsBackground = true, Priority = ThreadPriority.Highest };
        PreviewMouseMove += Moving;
        AddHandler(MouseMoveEvent, new MouseEventHandler(Moved), true);
        Dispatcher.Hooks.OperationStarted += Started;
        Dispatcher.Hooks.OperationCompleted += Ended;
        timer.Start();
        Note("principio");
        hand.Start();
        Dispatcher.PushFrame(loop);
        Note("final");
        timer.Stop();
        Dispatcher.Hooks.OperationStarted -= Started;
        Dispatcher.Hooks.OperationCompleted -= Ended;
        RemoveHandler(MouseMoveEvent, new MouseEventHandler(Moved));
        PreviewMouseMove -= Moving;

        var (first, last) = (beats[0], beats[^1]);
        Console.WriteLine($"Parones {what}: {beats.Count(x => x.What == "ratón")} avisos en {seconds} s, limpiezas {last.Gen0 - first.Gen0}/{last.Gen1 - first.Gen1}/{last.Gen2 - first.Gen2}, "
            + $"{last.PauseMs - first.PauseMs:0} ms parado limpiando, {last.Methods - first.Methods} métodos compilados, {(last.Bytes - first.Bytes) / 1048576.0 / seconds:0} MB/s");
        // Lo que más tarda entre dos cosas seguidas.
        foreach (var (p, n) in beats.Zip(beats.Skip(1)).OrderByDescending(x => x.Second.At - x.First.At).Take(6).OrderBy(x => x.First.At))
            Console.WriteLine($"Parones   a los {p.At:0} ms, {n.At - p.At:0.0} ms: {p.What} → {n.What} · limpiezas {n.Gen0 - p.Gen0}/{n.Gen1 - p.Gen1}/{n.Gen2 - p.Gen2}, {n.PauseMs - p.PauseMs:0.0} ms, {n.Methods - p.Methods} compilados, {(n.Bytes - p.Bytes) / 1024} KB");
        // Y el reparto del tiempo.
        var spent = new Dictionary<string, (int Times, double Ms)>();
        foreach (var (p, n) in beats.Zip(beats.Skip(1)))
        {
            var key = p.What.StartsWith("empieza") || p.What == "ratón" ? p.What : "(entre medias, tras " + p.What.Split(' ')[0] + ")";
            var (times, ms) = spent.GetValueOrDefault(key);
            spent[key] = (times + 1, ms + n.At - p.At);
        }
        foreach (var (key, (times, ms)) in spent.OrderByDescending(x => x.Value.Ms).Take(10)) Console.WriteLine($"Parones   {key}: {ms:0} ms en {times} veces, {ms / times:0.00} cada una");
        return [.. beats.Zip(beats.Skip(1)).Where(x => x.First.What == "ratón").Select(x => x.Second.At - x.First.At)];
    }
}
