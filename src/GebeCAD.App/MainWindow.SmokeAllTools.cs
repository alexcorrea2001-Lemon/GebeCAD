using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>
/// Repaso de todas las herramientas (0.37.2): cada una se usa al azar sobre dos piezas con curvas, pinza, piquetes y tallas: clics en puntos, líneas,
/// piezas y fuera, valores buenos y malos, opciones, Aceptar, Esc y deshacer. Nunca puede fallar el programa ni quedar un patrón roto, y al
/// deshacer todo tiene que volver a como estaba.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] AnyValue = ["", "", "", "1", "2,5", "3", "12", "-3", "0", "0,1", "500", "45", "hola", "50 %", "1/0", "-"];

    /// <summary>Lo que se está haciendo y desde cuándo: si algo se queda colgado, se dice qué era.</summary>
    private string nowDoing = "";
    private long nowSince;

    internal void RunAllToolsSmokeTest()
    {
        using var watchdog = new System.Threading.Timer(_ =>
        {
            var waiting = System.Diagnostics.Stopwatch.GetElapsedTime(System.Threading.Interlocked.Read(ref nowSince));
            if (nowDoing.Length == 0 || waiting.TotalSeconds < 25) return;
            Console.WriteLine($"Repaso FALLO se queda colgado: {nowDoing}");
            Console.Out.Flush();
            Environment.Exit(3);
        }, null, 5000, 5000);
        var saved = editor.Document;
        SetValueMode(false);
        var start = GbcSerializer.Serialize(ReviewPattern());
        var wrong = new System.Collections.ObjectModel.ObservableCollection<string>();
        wrong.CollectionChanged += (_, e) => Console.WriteLine("Repaso FALLO " + e.NewItems![0]);
        var idle = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        UseTheRest(start, wrong);
        foreach (var command in CommandCatalog.All.Where(c => c.Kind == UiCommandKind.Tool))
        {
            var changes = 0;
            for (var seed = 1; seed <= 2 && wrong.Count < 150; seed++) changes += UseAtRandom(command.Id, seed, start, wrong);
            if (changes == 0) idle.Add(command.Id);
            nowDoing = "";
            Console.WriteLine($"Repaso hecho: {command.Id}, {changes} cambios, {GC.GetTotalMemory(false) / 1048576} MB, {clock.Elapsed.TotalSeconds:0} s");
        }
        Console.WriteLine($"Repaso: herramientas que no han cambiado nada: {string.Join(", ", idle)}");
        SetValueMode(false);
        editor.Reset(saved);
        Surface.FitToDocument();
        Execute("select");
        if (wrong.Count > 0) throw new InvalidOperationException($"Repaso de herramientas: {wrong.Count} fallos.");
    }

    /// <summary>Uso normal de las herramientas que no tenían su propia comprobación en la prueba de humo.</summary>
    private void UseTheRest(string start, ICollection<string> wrong)
    {
        PatternDocument Doc() => editor.Document;
        void Click(double x, double y)
        {
            var at = Surface.View.WorldToScreen(new Vec2(x, y));
            Surface.SimulateMove(at);
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }
        void Check(string id, Action use, Func<bool> ok)
        {
            editor.Reset(GbcSerializer.Deserialize(start));
            if (editor.TryExecute(Construct.Line((null, new Vec2(20, -220)), (null, new Vec2(120, -80)))) is { } error) throw new InvalidOperationException(error);
            Surface.FitToDocument();
            ShowResult("");
            Execute(id);
            use();
            if (!ok()) wrong.Add($"{id}: no ha hecho lo suyo. {MessageText.Text}");
            tools[id].Cancel();
        }
        bool Says(string text) => MessageText.Text.Contains(text, StringComparison.OrdinalIgnoreCase);
        bool Has(double x, double y) => Doc().Points.Any(p => p.Position.DistanceTo(new Vec2(x, y)) < 0.05);

        Check("intersection", () => { Click(28, -200); Click(38, -194.8); }, () => Has(20 + 20 / 1.4, -200));
        Check("perimeter", () => Click(100, 250), () => Says("perímetro de costura"));
        Check("perimeter2", () => { Click(260, 180); Click(190, 400); }, () => Says("cm"));
        Check("notchGaps", () => Click(100, 250), () => Says("entre piquetes"));
        Check("measurePieces", () => { Click(100, 250); Click(440, 250); }, () => Says("Pieza a pieza"));
        Check("measureAngle", () => { Click(75, -200); Click(150, -150); }, () => Says("90"));
        Check("grain", () => { Click(150, 100); Click(150, 300); }, () => Doc().Pieces[0].GrainStart.DistanceTo(new Vec2(150, 100)) < 3 && Doc().Pieces[0].GrainEnd.DistanceTo(new Vec2(150, 300)) < 3);
        Check("mirrorLine", () => { Click(150, -150); Click(290, -128); }, () => Has(-30, -90) || Doc().Lines.Count == Doc().Lines.Count(l => l.Kind == LineKind.Straight) + 8);
        Check("movePoints", () =>
        {
            Click(330, -90);
            tools["movePoints"].Inputs!.Values[0] = "1";
            tools["movePoints"].Inputs!.Values[1] = "2";
            tools["movePoints"].Submit();
            tools["movePoints"].Inputs!.Values[0] = tools["movePoints"].Inputs!.Values[1] = "";
        }, () => Has(340, -70));
        Check("alignPoints", () => { Click(0, -200); Click(150, -200); Click(330, -90); tools["alignPoints"].Finish(); }, () => Has(330, -200));
        var before = Math.Abs(Polygon.SignedArea(Doc().PieceSewLine(Doc().Pieces[0])));
        Check("unfold", () => Click(0, 100), () => Math.Abs(Math.Abs(Polygon.SignedArea(Doc().Whole.PieceSewLine(Doc().Whole.Pieces.First(p => p.Name == "Delantero")))) - 2 * before) < 1);
        Check("pieceInfo", () => Click(100, 250), () => infoPanel is not null);
        Check("extractPiece", () => Click(100, 250), () => Says("no hay zonas"));
    }

    /// <summary>Delantero y espalda con curvas, tallas, pinza, piquetes, taladro, texto y una línea por dentro, y unas líneas sueltas.</summary>
    private static PatternDocument ReviewPattern()
    {
        var doc = new PatternDocument();
        var undo = new UndoStack(doc);
        foreach (var (name, x) in new[] { ("Delantero", 0.0), ("Espalda", 340.0) })
        {
            Vec2[] p = [new(0, 0), new(120, 4), new(240, 15), new(260, 180), new(200, 245), new(190, 400), new(70, 430), new(45, 372), new(0, 350), new(40, 200), new(150, 220)];
            int[][] lines = [[0, 1, 2], [2, 3], [3, 4, 5], [5, 6], [6, 7, 8], [8, 0], [9, 10]];
            var draw = AddGeometryCommand.WithCorners([.. p.Select(q => q + new Vec2(x, 0))],
                [.. lines.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], name);
            undo.Execute(draw);
            var ids = draw.CreatedLineIds;
            undo.Execute(PieceEdits.CreateTrace(doc, [.. ids.Take(6)], [ids[6]], null, 10, name));
            var piece = doc.Pieces[^1].Id;
            undo.Execute(new SetGrainCommand(piece, new Vec2(x + 20, 60), new Vec2(x + 20, 300)));
            foreach (var i in new[] { 2, 3, 4, 5, 6 })
                undo.Execute(new SetGradeCommand(draw.CreatedPointIds[i], [.. Enumerable.Repeat(new Vec2(p[i].X / 25, p[i].Y / 45), doc.Sizes.StepCount)]));
            undo.Execute(new AddNotchCommand(piece, ids[1], 60));
            undo.Execute(new AddNotchCommand(piece, ids[2], 90));
            undo.Execute(new AddDrillCommand(piece, new Vec2(x + 180, 330), 3));
            undo.Execute(new AddAnnotationCommand(piece, new Vec2(x + 100, 320), "{pieza} {talla}", 10));
            if (x == 0) undo.Execute(Darts.Create(doc, piece, ids[0], new Vec2(120, 4), new Vec2(120, 130), 30, 110, 0, DartPress.TowardA, true, DartAxis.Square));
        }
        undo.Execute(Construct.Rectangle(new Vec2(0, -200), 150, 100));
        undo.Execute(Construct.Curve([(null, new Vec2(250, -180)), (null, new Vec2(330, -90)), (null, new Vec2(450, -160))]));
        return doc;
    }

    private int UseAtRandom(string id, int seed, string start, ICollection<string> wrong)
    {
        editor.Reset(GbcSerializer.Deserialize(start));
        Surface.FitToDocument();
        var tool = tools[id];
        var values = tool.Inputs?.Values.ToArray();
        var options = tool.Inputs?.Options.ToArray();
        var random = new Random(seed * 1000 + id.Length * 31 + id[0]);
        var log = new List<string>();
        var changes = 0;
        try
        {
            Execute(id);
            for (var i = 0; i < 60; i++)
            {
                System.Threading.Interlocked.Exchange(ref nowSince, System.Diagnostics.Stopwatch.GetTimestamp());
                nowDoing = $"{id}: {string.Join(" / ", log.TakeLast(8))}";
                // «Aceptar» sin nada que aceptar sale de la herramienta (0.52.1): se vuelve a coger.
                if (currentTool != id) Execute(id);
                var doc = editor.Document;
                var version = doc.Version;
                Step(random, tool, log, plain: seed == 1);
                Surface.InvalidateVisual();
                Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                var took = System.Diagnostics.Stopwatch.GetElapsedTime(nowSince).TotalMilliseconds;
                if (took > 250) Console.WriteLine($"Repaso lento: {took:0} ms en {id}: {string.Join(" / ", log.TakeLast(5))}");
                if (editor.Document.Version == version) continue;
                changes++;
                // Repetir una y otra vez algo que copia (desdoblar, espejo) dobla el patrón cada vez: se vuelve atrás.
                while (editor.Document.Lines.Count > 250 && editor.Undo.CanUndo) editor.Undo.Undo();
                if (Broken(editor.Document) is not { } problem) continue;
                wrong.Add($"{id}: {problem} · {string.Join(" / ", log.TakeLast(6))}");
                break;
            }
            while (editor.Undo.CanUndo) editor.Undo.Undo();
            if (Same(start) != Same(GbcSerializer.Serialize(editor.Document))) wrong.Add($"{id}: al deshacer todo no queda como estaba · {string.Join(" / ", log.TakeLast(6))}");
        }
        catch (Exception e)
        {
            var place = (e.StackTrace ?? "").Split('\n').Where(l => l.Contains("GebeCAD")).Take(3).Select(l => l.Trim().Split(" in ")[0]);
            wrong.Add($"{id}: {e.GetType().Name} {e.Message} · {string.Join(" < ", place)} · {string.Join(" / ", log.TakeLast(6))}");
        }
        foreach (System.Windows.Window window in OwnedWindows) window.Close();
        try
        {
            tool.Cancel();
        }
        catch (Exception e)
        {
            wrong.Add($"{id}: al cancelar: {e.Message}");
        }
        if (tool.Inputs is { } inputs && values is not null)
        {
            values.CopyTo(inputs.Values, 0);
            if (options!.Length == inputs.Options.Length) options.CopyTo(inputs.Options, 0);
        }
        SetValueMode(false);
        return changes;
    }

    /// <summary>Un paso cualquiera de los que haría una persona (o un gato en el teclado).</summary>
    private void Step(Random random, Tools.ITool tool, List<string> log, bool plain)
    {
        var doc = editor.Document;
        Vec2 Somewhere()
        {
            var what = random.Next(10);
            if (what < 4 && doc.Points.Count > 0) return doc.Points[random.Next(doc.Points.Count)].Position;
            if (what < 8 && doc.Lines.Count > 0)
            {
                var poly = doc.LinePolyline(doc.Lines[random.Next(doc.Lines.Count)]);
                return Polyline.AtDistance(poly, Polyline.Length(poly) * random.NextDouble()).Point;
            }
            return new Vec2(random.Next(-60, 640), random.Next(-220, 460));
        }
        void Press(MouseButton button, Vec2 at)
        {
            Surface.Simulate(button, true, at);
            Surface.Simulate(button, false, at);
        }
        var place = Somewhere();
        var at = Surface.View.WorldToScreen(place);
        var action = random.Next(plain ? 12 : 20);
        if (action < 9)
        {
            log.Add($"clic {place.X:0},{place.Y:0}");
            Surface.SimulateMove(at);
            Press(MouseButton.Left, at);
        }
        else if (action < 10)
        {
            log.Add($"mover {place.X:0},{place.Y:0}");
            Surface.SimulateMove(at);
        }
        else if (action < 11)
        {
            log.Add("aceptar");
            Press(MouseButton.Right, at);
            RunCanvasMenu("ok");
        }
        else if (action < 12)
        {
            log.Add("arrastrar");
            Surface.Simulate(MouseButton.Left, true, at);
            var to = Surface.View.WorldToScreen(Somewhere());
            Surface.SimulateMove(to);
            Surface.Simulate(MouseButton.Left, false, to);
        }
        else if (action < 15 && tool.Inputs is { } inputs)
        {
            if (inputs.Values.Length > 0)
            {
                var i = random.Next(inputs.Values.Length);
                var value = inputs.ItemsOf(i) is { } items ? random.Next(Math.Max(1, items().Count)).ToString(System.Globalization.CultureInfo.InvariantCulture) : AnyValue[random.Next(AnyValue.Length)];
                log.Add($"[{inputs.Labels[i]}]={value}");
                inputs.Values[i] = value;
            }
        }
        else if (action < 16 && tool.Inputs is { Options.Length: > 0 } choices)
        {
            var i = random.Next(choices.Options.Length);
            if (choices.ExclusiveOptions)
            {
                tool.Cancel();
                choices.SelectOption(i);
            }
            else choices.Options[i] = !choices.Options[i];
            log.Add($"<{choices.OptionTexts[i]}>={choices.Options[i]}");
        }
        else if (action < 17)
        {
            log.Add("aplicar");
            CommitValues(true);
        }
        else if (action < 18)
        {
            log.Add("esc");
            CancelValues();
        }
        else if (action < 19)
        {
            log.Add("deshacer");
            editor.Undo.Undo();
        }
        else
        {
            log.Add("intro");
            tool.Finish();
        }
    }

    private static string Same(string text) => System.Text.RegularExpressions.Regex.Replace(text, "\"nextId\": \\d+", "");

    /// <summary>Qué tiene roto el patrón, o null si está bien.</summary>
    private static string? Broken(PatternDocument doc)
    {
        try
        {
            var text = GbcSerializer.Serialize(doc);
            var again = GbcSerializer.Serialize(GbcSerializer.Deserialize(text));
            if (text != again) return "al guardar y abrir cambia";
        }
        catch (Exception e)
        {
            return $"no se puede guardar y abrir: {e.Message}";
        }
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var sized = doc.ForSize(k);
            foreach (var piece in sized.Pieces)
            {
                try
                {
                    var (sew, cut) = (sized.PieceSewLine(piece), sized.PieceCutLine(piece));
                    if (cut.Any(p => !p.IsFinite) || sew.Any(p => !p.IsFinite)) return $"«{piece.Name}» tiene puntos imposibles en la talla {doc.Sizes.Names[k]}";
                    if (piece.Notches.Any(n => piece.EdgeIndexOf(n.LineId) < 0)) return $"«{piece.Name}» tiene un piquete fuera del contorno";
                }
                catch (Exception e)
                {
                    return $"«{piece.Name}» no se puede dibujar en la talla {doc.Sizes.Names[k]}: {e.Message}";
                }
            }
        }
        return null;
    }
}
