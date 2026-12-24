using System.Windows.Input;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>
/// Con la mano rápida (0.52.2): hacer clic y salir corriendo es un clic, no un arrastre, y dos clics seguidos son dos clics donde no hay nada
/// que terminar.
/// </summary>
public partial class MainWindow
{
    private void CheckQuickHand(List<string> wrong)
    {
        const int quick = 100, slow = 600;
        var start = GbcSerializer.Serialize(ReviewPattern());
        Vec2 S(Vec2 mm) => Surface.View.WorldToScreen(mm);
        void Begin(string id)
        {
            editor.Reset(GbcSerializer.Deserialize(start));
            Execute("select");
            Execute(id);
        }
        void Tap(Vec2 at, int count = 1)
        {
            Surface.SimulateMove(at);
            Surface.Simulate(MouseButton.Left, true, at, count);
            Surface.Simulate(MouseButton.Left, false, at, heldMs: quick);
        }
        // Pulsar en un sitio y soltar en otro, con el ratón ya en marcha.
        void Sweep(Vec2 from, Vec2 to, int heldMs)
        {
            Surface.SimulateMove(from);
            Surface.Simulate(MouseButton.Left, true, from);
            Surface.SimulateMove(from + (to - from) * 0.3);
            Surface.SimulateMove(to);
            Surface.Simulate(MouseButton.Left, false, to, heldMs: heldMs);
        }
        (string Doc, string Hint) Now() => (GbcSerializer.Serialize(editor.Document), tools[currentTool].Hint);
        Dictionary<int, double> Lengths() => editor.Document.Lines.ToDictionary(l => l.Id, l => Polyline.Length(editor.Document.LinePolyline(l)) * Surface.View.PixelsPerMm);

        editor.Reset(GbcSerializer.Deserialize(start));
        Surface.FitToDocument();
        var line = editor.Document.LinePolyline(editor.Document.Lines[0]);
        Vec2[] places = [new(-40, -100), editor.Document.Points[0].Position, (line[0] + line[1]) * 0.5];

        var (swept, tiny) = (new List<string>(), new List<string>());
        foreach (var id in tools.Keys)
            foreach (var place in places)
            {
                var (at, away) = (S(place), S(place) + new Vec2(60, 34));
                Begin(id);
                Tap(at);
                Surface.SimulateMove(away);
                var (tapped, lines) = (Now(), Lengths());
                Begin(id);
                Sweep(at, away, quick);
                if (Now() != tapped && !swept.Contains(id)) swept.Add(id);
                // Un doble clic con el pulso de cualquiera no deja una línea minúscula.
                Begin(id);
                Tap(at);
                Tap(at + new Vec2(2, 1), 2);
                if (Lengths().Any(l => l.Value < 6 && !lines.ContainsKey(l.Key)) && !tiny.Contains(id)) tiny.Add(id);
            }
        if (swept.Count > 0)
        {
            Console.WriteLine($"Mano rápida: hacer clic y salir corriendo no es un clic en {string.Join(", ", swept)}");
            wrong.Add($"hacer clic y salir corriendo no es un clic en {swept.Count} herramientas");
        }
        if (tiny.Count > 0) wrong.Add($"un doble clic deja líneas minúsculas en {string.Join(", ", tiny)}");

        // «Línea»: clic, salir corriendo y clic donde acaba. Una sola línea, entera.
        Begin("line");
        var before = Lengths().Count;
        var (a, b) = (S(new Vec2(-300, -100)), S(new Vec2(-200, -200)));
        Sweep(a, a + (b - a) * 0.3, quick);
        Sweep(b, b + new Vec2(40, 10), quick);
        if (Lengths().Count != before + 1 || Math.Abs(Lengths().Values.Last() - a.DistanceTo(b)) > 1) wrong.Add($"línea con la mano rápida: salen {Lengths().Count - before}");
        // Arrastrando de verdad se sigue pudiendo.
        Sweep(S(new Vec2(-300, -200)), S(new Vec2(-200, -100)), slow);
        if (Lengths().Count != before + 2) wrong.Add("«Línea» ya no se puede hacer arrastrando");

        // «Ocultar líneas»: dos clics seguidos donde se cruzan esas dos.
        Execute("hideLines");
        var cross = S(new Vec2(-250, -150));
        Tap(cross);
        Tap(cross, 2);
        if (editor.Document.HiddenLines.Count != 2) wrong.Add($"dos clics seguidos con «Ocultar líneas» ocultan {editor.Document.HiddenLines.Count}");
        editor.Document.ShowHiddenLines();

        // Un punto: con la mano rápida se elige y no se mueve; arrastrándolo, se mueve.
        Begin("select");
        var point = editor.Document.Points[0];
        var home = point.Position;
        Sweep(S(home), S(home) + new Vec2(50, 20), quick);
        if (editor.Document.FindPoint(point.Id)!.Position != home || editor.SelectedPointId != point.Id) wrong.Add("elegir un punto con la mano rápida lo mueve");
        Sweep(S(home), S(home) + new Vec2(50, 20), slow);
        if (editor.Document.FindPoint(point.Id)!.Position == home) wrong.Add("un punto ya no se puede arrastrar");
        // Un clic y, seguido, pulsar y arrastrar.
        Begin("select");
        Tap(S(home));
        Surface.Simulate(MouseButton.Left, true, S(home), 2);
        Surface.SimulateMove(S(home) + new Vec2(50, 20));
        Surface.Simulate(MouseButton.Left, false, S(home) + new Vec2(50, 20), heldMs: slow);
        if (editor.Document.FindPoint(point.Id)!.Position == home) wrong.Add("tras un clic, arrastrar enseguida no hace nada");

        // El botón de la herramienta, dos veces seguidas: se pone y se quita.
        Execute("select");
        ribbon.Click("hideLines");
        ribbon.Click("hideLines");
        if (currentTool != "select") wrong.Add("pulsar dos veces seguidas el botón de una herramienta no la deja");
    }
}
