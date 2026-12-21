using System.Windows.Input;
using ICommand = GebeCAD.Core.Commands.ICommand;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.24 Pinzas según el libro: trazar la pinza con el eje paralelo al hilo, su salida, anularla, la pinza de doble
    /// punta y las de refrenado, con clics simulados. Trabaja en un documento nuevo.
    /// </summary>
    private void RunDartBookSmokeTest(Func<string, string?> shot)
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        void Must(ICommand c)
        {
            if (editor.TryExecute(c) is { } error) Fail(error);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(Vec2 at)
        {
            Surface.Simulate(MouseButton.Left, true, at);
            Surface.Simulate(MouseButton.Left, false, at);
        }

        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        Must(Construct.Rectangle(new Vec2(0, 0), 300, 400));
        var create = new CreatePieceCommand(editor.Document.Lines.Select(l => l.Id).ToArray(), "Delantero");
        Must(create);
        var id = create.CreatedId;
        // Pieza de pie, como en el libro: hilo vertical (desde la 0.27 sale horizontal por defecto).
        Must(new SetGrainCommand(id, new Vec2(150, 80), new Vec2(150, 320)));
        PieceEntity P() => editor.Document.FindPiece(id)!;
        Surface.FitToDocument();
        UpdateLayout();

        // Trazar: profundidad 2 cm, largo 10 cm; el ratón va torcido pero el eje sale paralelo al hilo.
        Execute("dart");
        tools["dart"].Inputs!.Values[0] = "2";
        tools["dart"].Inputs!.Values[1] = "10";
        Click(S(150, 400));
        Click(S(175, 330));
        if (P().Darts.Count != 1) Fail($"Pinza del libro: no se creó. {MessageText.Text}");
        var shape = DartGeometry.Shape(editor.Document, P(), P().Darts[0]);
        if (!shape.Apex.NearlyEquals(new Vec2(150, 300), 1e-6)) Fail($"Pinza del libro: el eje no es paralelo al hilo ({shape.Apex}).");
        if (!P().Drills.Any(d => d.Position.NearlyEquals(shape.Apex, 1e-6))) Fail("Pinza del libro: el taladro no está en el vértice.");
        tools["dart"].Inputs!.Values[0] = "";
        tools["dart"].Inputs!.Values[1] = "";

        // Salida: clic en una pata; quedan dos líneas hasta el pico, por encima de la cintura.
        Execute("dartCap");
        Click(S(145, 350));
        if (P().Internals.Count != 2) Fail($"Salida de pinza: no se dibujó. {MessageText.Text}");
        if (!P().Internals.SelectMany(i => editor.Document.LinePolyline(editor.Document.FindLine(i.LineId)!)).Any(q => q.Y > 400.5))
            Fail("Salida de pinza: no hay pico por encima de la cintura.");
        if (shot("pinza-salida.png") is { } capShot) SaveScreenshot(capShot);

        // Anular: clic en la pinza y en la esquina costado-cintura (300, 400).
        Execute("removeDart");
        Click(S(155, 350));
        Click(S(300, 400));
        if (P().Darts.Count != 0 || P().Internals.Count != 0) Fail($"Anular pinza: la pinza sigue. {MessageText.Text}");
        if (!editor.Document.PieceSewLine(P()).Any(q => q.NearlyEquals(new Vec2(280, 400), 1e-6))) Fail("Anular pinza: el ancho no se quitó en el costado.");

        // Doble punta: vaciado 3 cm, 12 cm arriba y 10 abajo, clic en el centro.
        Execute("diamondDart");
        tools["diamondDart"].Inputs!.Values[1] = "12";
        tools["diamondDart"].Inputs!.Values[2] = "10";
        Click(S(150, 200));
        if (P().Internals.Count != 4) Fail($"Pinza de doble punta: no se creó. {MessageText.Text}");
        tools["diamondDart"].Inputs!.Values[1] = "";
        tools["diamondDart"].Inputs!.Values[2] = "";

        // Refrenado: 3 pinzas de 0,5 cm y 4 cm de largo en el borde de abajo.
        Execute("dartSeries");
        tools["dartSeries"].Inputs!.Values[2] = "4";
        Click(S(150, 0));
        if (P().Darts.Count != 3) Fail($"Pinzas de refrenado: no se crearon tres. {MessageText.Text}");
        tools["dartSeries"].Inputs!.Values[2] = "";
        if (shot("pinzas-libro.png") is { } path) SaveScreenshot(path);
        Execute("select");
        editor.Reset(saved);
    }
}
