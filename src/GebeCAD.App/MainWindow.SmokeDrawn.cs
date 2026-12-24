using System.Windows.Input;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// Prueba de humo de la 0.53: lo que se escribe a medias no hace olvidar lo que ya está marcado, y lo que se ve dibujado es lo que sale, igual con
/// «Aplicar» que con un clic. También que la caja de datos solo enseñe lo que se usa, y el trazo con líneas que se cruzan.
/// </summary>
public partial class MainWindow
{
    /// <param name="Pick">Los clics con los que la herramienta queda a medias.</param>
    /// <param name="Typed">Lo que se escribe entonces.</param>
    /// <param name="Mouse">Dónde está el ratón mientras se escribe, y dónde se hace el clic.</param>
    /// <param name="Ready">Cómo se deja la caja antes de empezar (opciones).</param>
    private sealed record HalfDone(string Id, Action Pick, (int Index, string Text)[] Typed, Vec2 Mouse, Action<ToolInputs>? Ready = null);

    private void RunDrawnSmokeTest(Func<string, string?> shot)
    {
        void Expect(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException($"{message} «{MessageText.Text}»");
        }
        PatternDocument Doc() => editor.Document;
        Vec2 S(Vec2 at) => Surface.View.WorldToScreen(at);
        void Render()
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        }
        void Move(Vec2 at)
        {
            Surface.SimulateMove(S(at));
            OnDataChanged();
        }
        void ClickAt(Vec2 at)
        {
            Surface.SimulateMove(S(at));
            Surface.Simulate(MouseButton.Left, true, S(at));
            Surface.Simulate(MouseButton.Left, false, S(at));
        }
        void Click(double x, double y) => ClickAt(new Vec2(x, y));
        void Must(ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Picture(string name)
        {
            Render();
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        void Box(string name)
        {
            OnDataChanged();
            Render();
            if (shot(name) is { } path) SaveElementImage(ToolInputsBox, path);
        }
        Vec2 Middle(int line)
        {
            var poly = Doc().LinePolyline(Doc().FindLine(line)!);
            return Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point;
        }
        // Una herramienta como recién cogida, sin nada escrito ni marcado de antes.
        ToolInputs Fresh(string id)
        {
            var tool = tools[id];
            tool.Leave();
            var inputs = tool.Inputs!;
            var clean = blank[id];
            clean.Values.CopyTo(inputs.Values, 0);
            clean.Options.CopyTo(inputs.Options, 0);
            inputs.MoreOpen = false;
            SetValueMode(false);
            Execute("select");
            Execute(id);
            return inputs;
        }

        var saved = editor.Document;
        var start = GbcSerializer.Serialize(ReviewPattern());
        var wrong = new List<string>();
        // Se apunta y se sigue: así salen todos los fallos de una vez.
        void Try(Action part)
        {
            try
            {
                part();
            }
            catch (Exception e)
            {
                wrong.Add(e is InvalidOperationException ? e.Message : e.ToString());
            }
        }
        // El patrón como texto, sin el ruido del último decimal.
        string State() => System.Text.RegularExpressions.Regex.Replace(Same(GbcSerializer.Serialize(Doc())), @"-?\d+\.\d+(E-?\d+)?",
            m => (Math.Round(double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture), 5) + 0.0).ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture));
        static string Difference(string one, string other)
        {
            var (a, b) = (one.Split('\n'), other.Split('\n'));
            var at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i], -1);
            return at < 0 ? $"{a.Length} y {b.Length} líneas" : $"línea {at}, «{a[at].Trim()}» y «{b[at].Trim()}»";
        }
        editor.Reset(GbcSerializer.Deserialize(start));
        var before = State();

        // ── Lo escrito a medias ─────────────────────────────────────────
        var dart = ReviewPattern().Pieces[0].Darts[0];
        Vec2 Apex() => Doc().FindPoint(dart.ApexPointId)!.Position;
        HalfDone[] cases =
        [
            new("rectangle", () => Click(500, -150), [(0, "4"), (1, "3")], new(560, -90)),
            new("rectangle", () => Click(500, -150), [(0, "4")], new(440, -90)),
            new("line", () => Click(500, -150), [(2, "4")], new(560, -90)),
            new("line", () => Click(500, -150), [(0, "4"), (1, "30")], new(560, -90)),
            new("curve2", () => { Click(500, -150); Click(600, -150); }, [(4, "3")], new(560, -120)),
            new("curve2", () => { Click(500, -150); Click(600, -150); }, [(5, "3")], new(560, -170), i => i.Values[2] = "1"),
            new("offsetLine", () => Click(75, -200), [(1, "3")], new(160, -230)),
            new("drillRow", () => Click(60, 250), [(4, "8")], new(150, 300)),
            new("move", () => Click(150, -100), [(0, "2")], new(200, -50)),
            new("moveLine", () => Click(75, -100), [(1, "2")], new(200, -50)),
            new("moveLine", () => Click(75, -100), [(2, "2")], new(200, -50)),
            new("copyLine", () => Click(75, -100), [(1, "2")], new(200, -50)),
            new("rotateLine", () => Click(20, -100), [(0, "30")], new(200, -30)),
            new("rotateLine", () => Click(20, -100), [(1, "2")], new(200, -30)),
            new("setRotate", () => { Click(250, -180); Click(520, -100); }, [(0, "45")], new(600, -60)),
            new("movePiece", () => Click(100, 250), [(0, "5")], new(160, 300)),
            new("rotatePiece", () => Click(100, 250), [(0, "30")], new(230, 60)),
            new("changeLength", () => Click(450, -160), [(0, "2")], new(520, -230)),
            new("adjustDart", () => ClickAt(Apex()), [(1, "8")], new(125, 60)),
            new("diamondDart", () => { Click(330 + 130, 250); Click(330 + 130, 290); }, [(2, "4")], new(330 + 150, 200)),
            new("arc", () => { Click(500, -150); Click(560, -150); }, [(0, "4"), (1, "90")], new(560, -60), i => i.SelectOption(1)),
            new("transferDart", () => { ClickAt(Middle(dart.LegALineId)); Click(250, 97.5); }, [(3, "9")], new(180, 140), i => i.Options[2] = true),
            new("seamSpan", () => Click(243, 40), [(2, "3")], new(252, 110)),
            new("walk", () => { Click(260, 180); Click(340, 0); }, [(0, "12")], new(230, 220), i => i.Values[3] = "3"),
            new("parallel", () => Click(130, 415), [(0, "2")], new(145, 470)),
            new("parallel", () => Click(130, 415), [(1, "2")], new(145, 470)),
            new("moveParallel", () => Click(75, -100), [(0, "2")], new(90, -40)),
            new("roundCorner", () => Click(150, -100), [(0, "2")], new(180, -140)),
            new("perpendicular", () => Click(75, -100), [(0, "4")], new(90, -40)),
            new("tangent", () => Click(330, -90), [(0, "4")], new(400, -60)),
            new("blend", () => Click(300, -103), [(0, "2")], new(230, -120)),
            new("dart", () => Click(0, 150), [(0, "2")], new(90, 160)),
            new("dart", () => Click(0, 150), [(0, "2"), (1, "8")], new(90, 160)),
            new("dartFullness", () => { Click(0, 150); Click(90, 155); Click(251, 110); }, [(0, "2")], new(-40, 190)),
            new("dartFullness", () => { Click(0, 150); Click(90, 155); Click(251, 110); }, [(1, "20")], new(-40, 190)),
            new("dartSeries", () => Click(0, 150), [(2, "6")], new(90, 160)),
            new("slash", () => { Click(0, 200); Click(257, 160); }, [(1, "2")], new(120, 260)),
            new("reshapeCurve", () => { Click(200, 245); tools["reshapeCurve"].Finish(); Click(200, 245); }, [(1, "-1")], new(230, 260)),
        ];
        foreach (var c in cases)
        {
            Preview.Recorder = null;
            Try(() => Check(c));
        }
        void Check(HalfDone c)
        {
            var name = $"{c.Id} con «{string.Join(" y ", c.Typed.Select(t => t.Text))}»";
            // Deja la herramienta a medias, con el ratón en su sitio y lo escrito en la caja.
            void Prepare()
            {
                editor.Reset(GbcSerializer.Deserialize(start));
                Surface.FitToDocument();
                var inputs = Fresh(c.Id);
                c.Ready?.Invoke(inputs);
                c.Pick();
                Expect(State() == before, $"{name}: los primeros clics ya cambian el patrón.");
                Move(c.Mouse);
                Render();
                foreach (var (index, text) in c.Typed)
                {
                    Expect(inputs.Needs(index), $"{name}: la caja no enseña el dato {index}.");
                    dataBox!.SetValue(index, text);
                }
                Expect(inputs.HasTyped || c.Typed.All(t => inputs.Values[t.Index] == t.Text), $"{name}: no se ha escrito.");
            }

            Prepare();
            var known = Doc().Points.Select(p => p.Position).ToList();
            Preview.Recorder = [];
            Render();
            var drawn = Preview.Recorder;
            Preview.Recorder = null;
            Expect(CommitValues(true), $"{name}: «Aplicar» no lo hace.");
            var applied = State();
            Expect(applied != before, $"{name}: «Aplicar» no cambia nada.");
            foreach (var p in Doc().Points.Select(p => p.Position).Where(p => !known.Any(k => k.DistanceTo(p) < 0.01)))
                Expect(drawn.Any(d => Polyline.Closest(d, p).Distance < 0.6), $"{name}: sale un punto en {p} donde no se veía nada.");

            Prepare();
            ClickAt(c.Mouse);
            Expect(State() == applied, $"{name}: con un clic no sale lo mismo que con «Aplicar»: {Difference(applied, State())}.");
        }

        // Y lo mismo al azar, en todas las herramientas que piden algún dato: clics cualesquiera, algo escrito, y se compara «Aplicar» con un clic.
        void Everywhere()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var model = GbcSerializer.Deserialize(start);
            var known = model.Points.Select(p => p.Position).ToList();
            foreach (var id in GebeCAD.Core.Ui.CommandCatalog.All.Where(c => c.Kind == GebeCAD.Core.Ui.UiCommandKind.Tool).Select(c => c.Id).Where(id => tools[id].Inputs is { Values.Length: > 0 }))
            {
                var (tried, compared) = (0, 0);
                var notes = new List<string>();
                // Las que hacen una pieza nueva la dejan a un lado, a la derecha de todo; las de un punto solo enseñan su marca.
                var aside = id is "strip" or "facing" or "fusible";
                // Unir piezas enseña el contorno nuevo, no las líneas de dentro.
                var outline = id is "joinPieces";
                var dots = id is "point" or "markPoint";
                for (var seed = 1; seed <= 16; seed++)
                {
                    var random = new Random(seed * 977 + id.Length * 31 + id[0]);
                    Vec2 Somewhere()
                    {
                        var what = random.Next(10);
                        if (what < 3) return known[random.Next(known.Count)];
                        if (what < 8) return Polyline.AtDistance(model.LinePolyline(model.Lines[random.Next(model.Lines.Count)]) is var poly ? poly : [], Polyline.Length(poly) * random.NextDouble()).Point;
                        return new Vec2(random.Next(20, 580), random.Next(20, 400));
                    }
                    // En un borde de una pieza o en una pata de la pinza: ahí empieza casi todo lo que no es dibujar.
                    Vec2 OnPiece()
                    {
                        var piece = model.Pieces[random.Next(model.Pieces.Count)];
                        var edges = piece.Edges.Select(e => e.LineId).Concat(piece.Darts.SelectMany(d => new[] { d.LegALineId, d.LegBLineId })).ToArray();
                        var edge = model.LinePolyline(model.FindLine(edges[random.Next(edges.Length)])!);
                        return Polyline.AtDistance(edge, Polyline.Length(edge) * (0.1 + 0.8 * random.NextDouble())).Point;
                    }
                    var onPiece = seed % 2 == 0;
                    var clicks = Enumerable.Range(0, random.Next(4)).Select(_ => onPiece ? OnPiece() : Somewhere()).ToArray();
                    var mouse = seed % 4 is 0 or 1 ? OnPiece() : new Vec2(random.Next(-40, 640), random.Next(-220, 460));
                    var finish = seed % 3 == 0;
                    var (pick, way, text) = (random.Next(100), random.Next(100), random.Next(3) switch { 0 => "2", 1 => "3,5", _ => "12" });
                    var did = "";
                    bool Prepare(bool type = true, bool draw = false)
                    {
                        editor.Reset(GbcSerializer.Deserialize(start));
                        Surface.FitToDocument();
                        var inputs = Fresh(id);
                        did = "";
                        if (seed > 5)
                            for (var i = 0; i < inputs.Values.Length; i++)
                                if (inputs.ItemsOf(i) is { } items && items().Count > 1) did += $"[{inputs.Labels[i]}]={inputs.Values[i] = (way % items().Count).ToString(System.Globalization.CultureInfo.InvariantCulture)} ";
                        var version = Doc().Version;
                        foreach (var at in clicks) ClickAt(at);
                        did += string.Join(" ", clicks.Select(at => $"clic {at.X:0},{at.Y:0}")) + $" ratón {mouse.X:0},{mouse.Y:0} ";
                        if (finish && tools[id].UsesFinish)
                        {
                            tools[id].Finish();
                            did += "Intro ";
                        }
                        if (Doc().Version != version || currentTool != id) return false;
                        Move(mouse);
                        if (draw) Render();
                        var fields = Enumerable.Range(0, inputs.Values.Length).Where(i => inputs.Needs(i) && inputs.ItemsOf(i) is null).ToArray();
                        if (fields.Length == 0) return false;
                        var field = fields[pick % fields.Length];
                        if (type) dataBox!.SetValue(field, text);
                        did += $"[{inputs.Labels[field]}]={text}";
                        return true;
                    }
                    try
                    {
                        if (!Prepare(draw: true)) continue;
                        tried++;
                        Preview.Marks.Clear();
                        Preview.Recorder = [];
                        Render();
                        var drawn = Preview.Recorder;
                        if (dots) drawn.AddRange(Preview.Marks.Select(m => (IReadOnlyList<Vec2>)[m]));
                        Preview.Recorder = null;
                        CommitValues(true);
                        foreach (System.Windows.Window window in OwnedWindows) window.Close();
                        var applied = State();
                        void Seen(string how)
                        {
                            if (aside || outline) return;
                            var places = Doc().Points.Select(p => p.Position).Where(p => !known.Any(k => k.DistanceTo(p) < 0.01)).ToList();
                            if (places.Where(p => !drawn.Any(d => Polyline.Closest(d, p).Distance < 0.6)).ToList() is { Count: > 0 } unseen)
                                notes.Add($"{how} salen {unseen.Count} de {places.Count} puntos donde no se veía nada, como {unseen[0].X:0},{unseen[0].Y:0} · {did}");
                        }
                        // Lo escrito tiene que notarse: si con un clic sale lo mismo que sin escribirlo, no se le hace caso.
                        void Counts(string clicked)
                        {
                            if (clicked == before || !Prepare(type: false)) return;
                            ClickAt(mouse);
                            foreach (System.Windows.Window window in OwnedWindows) window.Close();
                            if (State() == clicked) Console.WriteLine($"Repaso ignora: {id} · {did}");
                        }
                        if (applied == before)
                        {
                            // «Aplicar» todavía no podía: que no haya olvidado nada, y el clic hace lo que se veía.
                            ClickAt(mouse);
                            foreach (System.Windows.Window window in OwnedWindows) window.Close();
                            var after = State();
                            if (!Prepare()) continue;
                            ClickAt(mouse);
                            foreach (System.Windows.Window window in OwnedWindows) window.Close();
                            if (State() != before)
                            {
                                compared++;
                                Seen("con un clic");
                            }
                            Counts(after);
                            if (!Prepare()) continue;
                            ClickAt(mouse);
                            if (State() != after) notes.Add($"un «Aplicar» sin efecto cambia lo que sale después: {Difference(State(), after)} · {did}");
                            continue;
                        }
                        Seen("con «Aplicar»");
                        if (!Prepare()) continue;
                        ClickAt(mouse);
                        foreach (System.Windows.Window window in OwnedWindows) window.Close();
                        var clicked = State();
                        compared++;
                        Counts(clicked);
                        // Si no sale nada, es de las que primero se eligen cosas y luego se aplican: ahí el clic elige otra.
                        if (clicked != before && clicked != applied && id != "lineName" && !aside) notes.Add($"con un clic no sale lo mismo: {Difference(applied, clicked)} · {did}");
                    }
                    catch (Exception e)
                    {
                        notes.Add($"{e.GetType().Name} {e.Message} · {did}");
                    }
                    Preview.Recorder = null;
                }
                Console.WriteLine($"Repaso escrito: {id}, {tried} veces, {compared} comparadas, {notes.Count} distintas, {clock.Elapsed.TotalSeconds:0} s");
                wrong.AddRange(notes.Take(4).Select(note => $"{id}: {note}"));
            }
        }
        Try(Everywhere);

        void Uneven()
        {
            // Paralela desigual: la distancia escrita es la del punto que está esperando.
            editor.Reset(GbcSerializer.Deserialize(start));
            Surface.FitToDocument();
            Fresh("offsetUneven");
            Click(330, -90);
            Click(250, -180);
            dataBox!.SetValue(0, "1");
            Click(300, -230);
            Click(450, -160);
            dataBox.SetValue(0, "2");
            CommitValues(true);
            CommitValues(true);
            var uneven = Doc().LinePolyline(Doc().Lines[^1]);
            Expect(uneven.Min(p => p.DistanceTo(new Vec2(250, -180))) is > 9.5 and < 10.6 && uneven.Min(p => p.DistanceTo(new Vec2(450, -160))) is > 18.5 and < 21, "Paralela desigual: no respeta lo escrito.");
        }
        Try(Uneven);

        void Shapes()
        {
            // ── Rectángulo y curva, como se ven ─────────────────────────────
            editor.Reset(new PatternDocument());
            Must(Construct.Rectangle(new Vec2(0, 0), 300, 200));
            Surface.FitToDocument();
            Fresh("rectangle");
            Click(60, 40);
            Move(new Vec2(150, 120));
            dataBox!.SetValue(0, "18");
            dataBox.SetValue(1, "10");
            Picture("rectangulo-escrito.png");
            Box("caja-rectangulo.png");
            Expect(!dataBox.IsShown(DataField.Dist) && dataBox.IsShown(DataField.X) && dataBox.IsShown(DataField.Y), "Rectángulo: la caja tiene que enseñar solo X e Y.");
            Fresh("curve2");
            Click(40, 60);
            Box("caja-curva-1.png");
            Click(260, 60);
            Move(new Vec2(90, 160));
            Picture("curva-libre.png");
            Box("caja-curva-2.png");
            tools["curve2"].Leave();
        }
        Try(Shapes);

        void Trace()
        {
            // ── Trazo: líneas que se cruzan, de dos piezas ──────────────────
            editor.Reset(GbcSerializer.Deserialize(start));
            Must(Construct.Line((null, new Vec2(-30, 120)), (null, new Vec2(300, 135))));
            Must(Construct.Line((null, new Vec2(650, -200)), (null, new Vec2(920, -200))));
            var pieces = Doc().Pieces.Count;
            Surface.FitToDocument();
            var trace = Fresh("trace");
            Box("caja-trazo.png");
            // El delantero, de esa línea para arriba: la línea, el costado, la sisa, el hombro, el escote y el centro.
            Click(120, 126.8);
            Click(257, 155);
            Picture("trazo-a-medias.png");
            Click(200, 245);
            Click(130, 415);
            Click(45, 372);
            Click(0, 250);
            Picture("trazo-contorno.png");
            Expect(tools["trace"].Hint.Contains("contorno cerrado"), $"Trazo: no se cierra. {tools["trace"].Hint}");
            tools["trace"].Finish();
            Click(95, 210);
            tools["trace"].Finish();
            Move(new Vec2(780, 150));
            Picture("trazo-colocar.png");
            var mold = Doc().Pieces.Take(pieces).Select(p => (Polygon.SignedArea(Doc().PieceSewLine(p)), p.Edges.Count)).ToArray();
            Click(780, 150);
            Expect(Doc().Pieces.Count == pieces + 1, "Trazo: no creó la pieza.");
            Expect(Doc().Pieces.Take(pieces).Select(p => (Polygon.SignedArea(Doc().PieceSewLine(p)), p.Edges.Count)).SequenceEqual(mold), "Trazo: ha cambiado el molde.");
            var made = Doc().Pieces[^1];
            Expect(made.Edges.Count == 6 && made.Internals.Count == 1, $"Trazo: tiene {made.Edges.Count} lados y {made.Internals.Count} líneas de dentro.");
            var cut = Doc().PieceCutLine(made);
            Expect(Math.Abs((cut.Min(p => p.X) + cut.Max(p => p.X)) / 2 - 780) < 1 && Math.Abs((cut.Min(p => p.Y) + cut.Max(p => p.Y)) / 2 - 150) < 1, "Trazo: no quedó donde se hizo clic.");
            Picture("trazo-hecho.png");
            trace.Options[0] = false;
        }
        Try(Trace);

        void Boxes()
        {
            // ── La caja, en todas ────────────────────────────────────
            foreach (var id in blank.Keys)
            {
                Fresh(id);
                Box($"caja-{id}.png");
                foreach (var field in DataEntry.Fields)
                    Expect(!dataBox!.IsShown(field) || tools[id].Inputs!.IndexOf(field) >= 0 || tools[id] is ILineMeasureTool, $"{id}: la caja enseña {field} y no lo usa.");
            }
            var circle = Fresh("circle");
            circle.Values[1] = "2";
            OnDataChanged();
            dataBox!.Sync();
            Expect(!dataBox.IsShown(DataField.Dist) && !dataBox.IsShown(3), "Círculo por tres puntos: la caja enseña el tamaño o el taladro.");
            circle.Values[1] = "0";
            var turn = Fresh("rotatePiece");
            Expect(!dataBox!.IsShown(3), "Girar pieza: «Alinear» tiene que ir en «Más opciones».");
            turn.MoreOpen = true;
            dataBox.Sync();
            Expect(dataBox.IsShown(3) && dataBox.IsShown(DataField.Dist), "Girar pieza: «Más opciones» no enseña lo plegado.");
            Box("caja-mas-opciones.png");
            turn.MoreOpen = false;
        }
        Try(Boxes);

        // Cada herramienta, como viene de fábrica.
        foreach (var id in blank.Keys) Fresh(id);
        SetValueMode(false);
        Execute("select");
        editor.Reset(saved);
        Surface.FitToDocument();
        if (wrong.Count > 0) throw new InvalidOperationException($"Lo que se ve es lo que sale, {wrong.Count} fallos:\n{string.Join("\n", wrong)}");
    }

    /// <summary>Cómo viene cada caja de fábrica, para dejarla así entre prueba y prueba.</summary>
    private readonly Dictionary<string, (string[] Values, bool[] Options)> blank = [];

    private void RememberBlankInputs()
    {
        foreach (var (id, tool) in tools)
            if (tool.Inputs is { } inputs) blank[id] = ([.. inputs.Values], [.. inputs.Options]);
    }
}
