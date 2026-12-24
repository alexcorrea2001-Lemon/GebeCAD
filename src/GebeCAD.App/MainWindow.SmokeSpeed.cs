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

        Mouse(0);
        Console.WriteLine($"Tiempo nivel de la tarjeta gráfica: {System.Windows.Media.RenderCapability.Tier >> 16}");
        foreach (var nest in new[] { false, true })
        {
            Surface.ShowGrading = nest;
            var tag = nest ? " con todas las tallas" : "";
            Time("mover el ratón" + tag, 60, 12, Mouse);
            Time("acercar y alejar" + tag, 20, 200, i =>
            {
                Surface.ZoomCentered(i % 2 == 0 ? 1.2 : 1 / 1.2);
                Frame();
            });
            Surface.FitToDocument();
            Time("elegir una pieza" + tag, 20, 200, i =>
            {
                editor.SelectPiece(editor.Document.Pieces[(i + 1) % 24].Id);
                Frame();
            });
            var moved = editor.Document.Pieces[3].Id;
            Time("mover una pieza" + tag, 10, 200, i =>
            {
                Must(PieceMoves.Move(editor.Document, moved, new Vec2(1, 0)));
                Frame();
            });
            Time("deshacer" + tag, 10, 200, i =>
            {
                editor.Undo.Undo();
                Frame();
            });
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
            Time($"ratón con «{id}»", 30, 20, i =>
            {
                Surface.SimulateMove(In(255, 110) + new Vec2(-0.35, 0.2) * Math.Max(i, 0));
                Frame();
            });
            tools[id].Cancel();
        }
        Execute("select");
        Time("cambiar de herramienta", 20, 200, i =>
        {
            Execute(i % 2 == 0 ? "line" : "adjustDart");
            Frame();
        });
        Execute("select");
        var some = editor.Document.Pieces[3].Id;
        editor.SelectPiece(some);
        Time("preparar el dibujo", 10, 40, _ => { Surface.InvalidateVisual(); UpdateLayout(); });
        Time("copia de seguridad", 5, 50, _ => GbcSerializer.Serialize(editor.Document));
        Time("pintar la ventana entera (sin tarjeta gráfica)", 5, 5000, _ =>
        {
            var image = new RenderTargetBitmap((int)Surface.ActualWidth, (int)Surface.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(Surface);
        });

        // Muy de cerca, la imagen guardada no crece con el patrón entero.
        for (var i = 0; i < 12; i++) Surface.ZoomCentered(1.25);
        Frame();
        var seen = Surface.PatternBounds;
        Console.WriteLine($"Tiempo: de cerca, la imagen del patrón es de {seen.Width:0} × {seen.Height:0} y se ven {Surface.ActualWidth:0} × {Surface.ActualHeight:0}");
        if (seen.Width > Surface.ActualWidth + 2 || seen.Height > Surface.ActualHeight + 2) slow.Add($"la imagen guardada del patrón ocupa {seen.Width:0} × {seen.Height:0}");
        Surface.FitToDocument();
        Frame();

        // Lo que se hace a cada rato fuera del dibujo.
        Time("cambiar de pestaña", 20, 60, i =>
        {
            ribbon.SelectedTab = i % 2 == 0 ? "Modificar" : "Pieza";
            Frame();
        });
        Execute("line");
        Time("clic con «Línea»", 20, 60, i =>
        {
            Click(In(-100 - i * 3, -60 - i % 2 * 40));
            Frame();
        });
        Execute("select");
        editor.SelectPiece(editor.Document.Pieces[3].Id);
        Time("menú del botón derecho", 10, 100, _ =>
        {
            menuItems = GebeCAD.Core.Ui.CanvasMenu.Items(MenuContext());
            var menu = BuildCanvasMenu();
            menu.IsOpen = true;
            Frame();
            menu.IsOpen = false;
        });
        editor.ClearSelection();

        // La marcada con muchas piezas: 24 piezas, pares y cinco tallas.
        Must(new SetModelCommand(new GebeCAD.Core.Production.GarmentModel("1", "Prueba", [new GebeCAD.Core.Production.Fabric("Principal", 1500)],
            editor.Document.Pieces.ToDictionary(p => p.Id, _ => new GebeCAD.Core.Production.PieceCut("Principal", 2, true, null)), [])));
        MarkerModeButton.IsChecked = true;
        Frame();
        Must(new SetMarkerCommand(editor.Document.Marker with { SizeQuantities = [.. Enumerable.Repeat(1, editor.Document.Sizes.Count)] }, "Prendas"));
        clock.Restart();
        Execute("mkAllDown");
        MarkerArea.FitToFabric();
        Frame();
        Console.WriteLine($"Tiempo bajar todas a la tela: {clock.ElapsedMilliseconds} ms, {editor.Document.Marker.Placements.Count} piezas");
        System.Windows.Point On(int i, double dx, double dy)
        {
            var c = Polygon.Centroid(GebeCAD.Core.Markers.MarkerGeometry.PlacedShape(editor.Document, editor.Document.Marker, editor.Document.Marker.Placements[i]));
            var s = MarkerArea.View.WorldToScreen(c);
            return new(s.X + dx, s.Y + dy);
        }
        Time("marcada: elegir una pieza", 5, 100, i =>
        {
            MarkerArea.Press(On(i + 1, 0, 0), false);
            MarkerArea.Release();
            Frame();
        });
        Time("marcada: pasar el ratón", 10, 20, i =>
        {
            MarkerArea.Drag(On(2, i, i));
            Frame();
        });
        // Con la mano rápida se elige y no se mueve.
        var still = editor.Document.Marker.Placements[6];
        MarkerArea.Press(On(6, 0, 0), false);
        MarkerArea.Drag(On(6, 40, 15));
        MarkerArea.Release(100);
        Frame();
        if (editor.Document.Marker.Placements[6] != still || !MarkerArea.Selected.Contains(6)) slow.Add("en la marcada, elegir una pieza con la mano rápida la mueve");
        MarkerArea.Press(On(4, 0, 0), false);
        Time("marcada: arrastrar una pieza", 10, 20, i =>
        {
            MarkerArea.Drag(On(4, 10 + i * 5, i * 2));
            Frame();
        });
        MarkerArea.Release();
        Time("marcada: acercar y alejar", 6, 60, i =>
        {
            MarkerArea.View.ZoomAt(new Vec2(300, 200), i % 2 == 0 ? 1.2 : 1 / 1.2);
            MarkerArea.InvalidateVisual();
            Frame();
        });
        PatternModeButton.IsChecked = true;

        editor.Reset(saved);
        Surface.FitToDocument();
        Execute("select");
        if (slow.Count > 0) throw new InvalidOperationException("Va lento: " + string.Join("; ", slow));
    }
}
