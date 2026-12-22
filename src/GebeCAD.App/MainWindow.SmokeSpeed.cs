using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>
/// Rapidez (0.37.2): un proyecto grande (24 piezas con curvas, pinzas, piquetes y cinco tallas) y lo que tarda cada cosa que se hace
/// con el ratón. Escribe los tiempos y falla si algo se vuelve a poner lento.
/// </summary>
public partial class MainWindow
{
    private void RunSpeedSmokeTest()
    {
        var byKind = new Dictionary<string, (int Times, double Ms)>();
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            var watch = Stopwatch.StartNew();
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
            var (times, ms) = byKind.GetValueOrDefault(command.GetType().Name + " " + command.Description);
            byKind[command.GetType().Name + " " + command.Description] = (times + 1, ms + watch.Elapsed.TotalMilliseconds);
        }
        var slow = new List<string>();
        void Time(string what, int times, double limitMs, Action<int> run)
        {
            var first = Stopwatch.StartNew();
            run(-1);
            first.Stop();
            GC.Collect();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var each = new List<double>();
            for (var i = 0; i < times; i++)
            {
                var watch = Stopwatch.StartNew();
                run(i);
                each.Add(watch.Elapsed.TotalMilliseconds);
            }
            bytes = (GC.GetAllocatedBytesForCurrentThread() - bytes) / times;
            each.Sort();
            var middle = each[each.Count / 2];
            Console.WriteLine($"Tiempo {what}: {middle:0.0} ms (peor {each[^1]:0.0}), {bytes / 1024.0:0} KB, la primera vez {first.Elapsed.TotalMilliseconds:0}");
            if (middle > limitMs) slow.Add($"{what}: {middle:0.0} ms, máximo {limitMs:0}");
        }
        void Frame()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        }
        Vec2 S(Vec2 p) => Surface.View.WorldToScreen(p);

        var saved = editor.Document;
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        var clock = Stopwatch.StartNew();
        for (var n = 0; n < 24; n++)
        {
            var by = new Vec2(n % 6 * 330, n / 6 * 500);
            Vec2[] p = [new(0, 0), new(60, 1), new(120, 4), new(180, 9), new(240, 15), new(260, 180), new(225, 205), new(200, 245), new(191, 320), new(190, 400), new(70, 430), new(62, 395), new(45, 372), new(0, 350)];
            int[][] lines = [[0, 1, 2, 3, 4], [4, 5], [5, 6, 7, 8, 9], [9, 10], [10, 11, 12, 13], [13, 0]];
            var draw = AddGeometryCommand.WithCorners([.. p.Select(q => q + by)],
                [.. lines.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], "Pieza");
            Must(draw);
            var create = new CreatePieceCommand(draw.CreatedLineIds, $"Pieza {n + 1}", 10);
            Must(create);
            foreach (var i in new[] { 4, 5, 7, 9, 10, 12, 13 })
                Must(new SetGradeCommand(draw.CreatedPointIds[i], [.. Enumerable.Repeat(new Vec2(p[i].X / 25, p[i].Y / 45), editor.Document.Sizes.StepCount)]));
            Must(Darts.Create(editor.Document, create.CreatedId, draw.CreatedLineIds[0], new Vec2(120, 4) + by, new Vec2(120, 120) + by, 25, 110, 0, DartPress.TowardA, true, DartAxis.Square));
        }
        Console.WriteLine($"Tiempo crear el proyecto: {clock.ElapsedMilliseconds} ms, {editor.Document.Points.Count} puntos y {editor.Document.Lines.Count} líneas");
        void Breakdown(string tag)
        {
            var some = editor.Document.Pieces[3].Id;
        for (var k = 0; k < 3; k++)
        {
            var watch = Stopwatch.StartNew();
            var step = new List<string>();
            void Lap(string what)
            {
                step.Add($"{what} {watch.Elapsed.TotalMilliseconds:0.0}");
                watch.Restart();
            }
            var move = new KeepGrainInside(PieceMoves.Move(editor.Document, some, new Vec2(1, 0)));
            move.Do(editor.Document);
            Lap("hacer");
            Title = "x" + k;
            Lap("título");
            FileNameText.Text = "x" + k;
            Lap("nombre");
            UpdatePanels();
            Lap("paneles");
            CommandStateChanged?.Invoke();
            Lap("cinta");
            UpdateHint();
            Lap("guía");
            Surface.InvalidateVisual();
            Lap("lienzo");
            CommandManager.InvalidateRequerySuggested();
            Lap("órdenes");
            move.Undo(editor.Document);
            Lap("deshacer");
            Must(PieceMoves.Move(editor.Document, some, new Vec2(1, 0)));
            Lap("de verdad");
            Console.WriteLine($"Tiempo (desglose) {tag}: {string.Join(", ", step)}");
        }
        }
        Breakdown("al crear");
        foreach (var (kind, (times, ms)) in byKind) Console.WriteLine($"Tiempo (crear) {kind}: {ms / times:0.0} ms cada uno, {times} veces");
        byKind.Clear();
        Surface.FitToDocument();
        Execute("select");
        Frame();

        var from = S(new Vec2(-20, 200));
        Vec2 Path(int i) => from + new Vec2(i % 60 * 9 + 10, i * 7 % 90);
        void Mouse(int i)
        {
            Surface.SimulateMove(Path(Math.Max(i, 0)));
            Frame();
        }

        Breakdown("con seleccionar");
        Mouse(0);
        Breakdown("tras el ratón");
        foreach (var nest in new[] { false, true })
        {
            Surface.ShowGrading = nest;
            var tag = nest ? " con todas las tallas" : "";
            Time("mover el ratón" + tag, 60, 1000, Mouse);
            Time("acercar y alejar" + tag, 20, 1000, i =>
            {
                Surface.ZoomCentered(i % 2 == 0 ? 1.2 : 1 / 1.2);
                Frame();
            });
            Surface.FitToDocument();
            Time("elegir una pieza" + tag, 20, 1000, i =>
            {
                editor.SelectPiece(editor.Document.Pieces[(i + 1) % 24].Id);
                Frame();
            });
            var moved = editor.Document.Pieces[3].Id;
            Time("mover una pieza" + tag, 10, 1000, i =>
            {
                Must(PieceMoves.Move(editor.Document, moved, new Vec2(1, 0)));
                Frame();
            });
            Time("deshacer" + tag, 10, 1000, i =>
            {
                editor.Undo.Undo();
                Frame();
            });
            Breakdown("tras mover");
            editor.ClearSelection();
        }
        foreach (var (kind, (times, ms)) in byKind) Console.WriteLine($"Tiempo (mover) {kind}: {ms / times:0.0} ms cada uno, {times} veces");
        Surface.ShowGrading = false;

        // Las vistas previas que se calculan enteras con cada movimiento del ratón.
        Vec2 In(double x, double y) => S(new Vec2(660 + x, y));
        void Click(Vec2 at)
        {
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        foreach (var (id, clicks) in new (string, Vec2[])[]
        {
            ("line", [In(-20, -20)]), ("dart", [In(250, 100)]), ("transferDart", [In(118, 60)]), ("adjustDart", [In(120, 114)]), ("moveParallel", [In(0, 200)]), ("movePiece", []),
            ("addPoint", []), ("notch", []), ("parallel", [In(0, 200)]), ("cutPiece", []), ("pleat", []), ("move", []), ("roundCorner", []), ("walk", []), ("slash", [In(255, 120)]), ("drill", []),
        })
        {
            if (!tools.ContainsKey(id)) continue;
            Execute(id);
            foreach (var c in clicks) Click(c);
            Time($"ratón con «{id}»", 30, 1000, i =>
            {
                Surface.SimulateMove(In(255, 110) + new Vec2(-0.35, 0.2) * Math.Max(i, 0));
                Frame();
            });
            tools[id].Cancel();
        }
        Execute("select");
        Time("cambiar de herramienta", 20, 1000, i =>
        {
            Execute(i % 2 == 0 ? "line" : "adjustDart");
            Frame();
        });
        Execute("select");
        var some = editor.Document.Pieces[3].Id;
        editor.SelectPiece(some);
        Time("(parte) copiar el documento", 10, 1000, _ => editor.Document.CloneForPreview());
        Time("(parte) mover la pieza, solo el cálculo", 10, 1000, _ =>
        {
            var copy = editor.Document.CloneForPreview();
            new KeepGrainInside(PieceMoves.Move(copy, some, new Vec2(1, 0))).Do(copy);
        });
        Time("(parte) paneles", 10, 1000, _ => UpdatePanels());
        Time("(parte) botones de la cinta", 10, 1000, _ => CommandStateChanged?.Invoke());
        Time("(parte) guía", 10, 1000, _ => UpdateHint());
        Time("(parte) todo lo que se pone al día", 10, 1000, _ => OnEditorChanged());
        Time("(parte) colocar la ventana", 10, 1000, _ => { InvalidateMeasure(); UpdateLayout(); });
        Time("(parte) pintar el patrón", 10, 1000, _ => { Surface.InvalidateVisual(); UpdateLayout(); });
        Breakdown("final");
        double Paint(System.Windows.Media.Visual what)
        {
            var watch = Stopwatch.StartNew();
            new RenderTargetBitmap((int)Surface.ActualWidth, (int)Surface.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32).Render(what);
            return watch.Elapsed.TotalMilliseconds;
        }
        foreach (var skip in new[] { "nada", "rejilla", "piezas", "líneas", "puntos", "textos", "" })
        {
            Surface.Skip = skip;
            Surface.InvalidateVisual();
            UpdateLayout();
            Paint(Surface);
            Console.WriteLine($"Tiempo (trazar) sin {skip}: {Paint(Surface):0.0} ms");
        }
        Surface.InvalidateVisual();
        UpdateLayout();
        Surface.ProfilePattern = true;
        Surface.InvalidateVisual();
        UpdateLayout();
        Surface.ProfilePattern = false;
        Time("copia de seguridad", 5, 1000, _ => GbcSerializer.Serialize(editor.Document));
        Time("pintar la ventana entera (sin tarjeta gráfica)", 5, 5000, _ =>
        {
            var image = new RenderTargetBitmap((int)Surface.ActualWidth, (int)Surface.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(Surface);
        });

        editor.Reset(saved);
        Surface.FitToDocument();
        Execute("select");
        if (slow.Count > 0) throw new InvalidOperationException("Va lento: " + string.Join("; ", slow));
    }
}
