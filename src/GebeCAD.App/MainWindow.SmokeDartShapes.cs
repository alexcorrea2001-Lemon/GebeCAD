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
    /// 0.24 Pinzas: trazar la pinza, su salida, quitarla, la pinza de doble
    /// punta y varias iguales, con clics simulados. Trabaja en un documento nuevo.
    /// </summary>
    private void RunDartShapesSmokeTest(Func<string, string?> shot)
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        void Must(ICommand c)
        {
            if (editor.TryExecute(c) is { } error) Fail(error);
        }
        void Picture(string name)
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            if (shot(name) is { } path) SaveScreenshot(path);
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
        // Pieza de pie: hilo vertical (desde la 0.27 sale horizontal por defecto).
        Must(new SetGrainCommand(id, new Vec2(150, 80), new Vec2(150, 320)));
        PieceEntity P() => editor.Document.FindPiece(id)!;
        Surface.FitToDocument();
        // Un poco más abajo, para que la guía no tape las pinzas en las capturas.
        Surface.View.OffsetPx += new Vec2(0, 60);
        UpdateLayout();

        // Trazar: ancho 2 cm, largo 10 cm; el ratón va torcido pero sale a escuadra.
        Execute("dart");
        tools["dart"].Inputs!.Values[0] = "2";
        tools["dart"].Inputs!.Values[1] = "10";
        Click(S(150, 400));
        Click(S(175, 330));
        if (P().Darts.Count != 1) Fail($"Pinza trazada: no se creó. {MessageText.Text}");
        var shape = DartGeometry.Shape(editor.Document, P(), P().Darts[0]);
        if (!shape.Apex.NearlyEquals(new Vec2(150, 300), 1e-6)) Fail($"Pinza trazada: no sale a escuadra ({shape.Apex}).");
        if (!P().Drills.Any(d => d.Position.NearlyEquals(shape.Apex, 1e-6))) Fail("Pinza trazada: el taladro no está en la punta.");
        tools["dart"].Inputs!.Values[0] = "";
        tools["dart"].Inputs!.Values[1] = "";

        // Mover la punta con el ratón: clic en ella y clic más abajo, aunque sea a un lado.
        Execute("adjustDart");
        Click(S(150, 300));
        Surface.SimulateMove(S(170, 270));
        Picture("pinza-punta.png");
        Click(S(170, 270));
        shape = DartGeometry.Shape(editor.Document, P(), P().Darts[0]);
        if (!shape.Apex.NearlyEquals(new Vec2(150, 270), 0.5) || Math.Abs(shape.MouthMm - 20) > 1e-6) Fail($"Mover la punta: quedó en {shape.Apex}. {MessageText.Text}");
        editor.Undo.Undo();

        // Salida: clic en una pata; quedan dos líneas hasta el pico, por encima de la cintura.
        Execute("dartCap");
        Click(S(145, 350));
        if (P().Internals.Count != 2) Fail($"Salida de pinza: no se dibujó. {MessageText.Text}");
        if (!P().Internals.SelectMany(i => editor.Document.LinePolyline(editor.Document.FindLine(i.LineId)!)).Any(q => q.Y > 400.5))
            Fail("Salida de pinza: no hay pico por encima de la cintura.");
        if (shot("pinza-salida.png") is { } capShot) SaveScreenshot(capShot);

        // Quitar: clic en la pinza y en la esquina del costado (300, 400).
        Execute("removeDart");
        Click(S(155, 350));
        Surface.SimulateMove(S(300, 400));
        Picture("pinza-quitar.png");
        Click(S(300, 400));
        if (P().Darts.Count != 0 || P().Internals.Count != 0) Fail($"Quitar pinza: la pinza sigue. {MessageText.Text}");
        if (!editor.Document.PieceSewLine(P()).Any(q => q.NearlyEquals(new Vec2(280, 400), 1e-6))) Fail("Quitar pinza: el ancho no se quitó en el costado.");

        // Quitar sin más: el borde pasa recto.
        editor.Undo.Undo();
        Execute("removeDart");
        tools["removeDart"].Inputs!.Values[0] = "1";
        Click(S(155, 350));
        tools["removeDart"].Inputs!.Values[0] = "0";
        if (P().Darts.Count != 0 || Math.Abs(Math.Abs(Polygon.SignedArea(editor.Document.PieceSewLine(P()))) - 300 * 400) > 1) Fail($"Quitar pinza sin más: {MessageText.Text}");

        // Todo con el ratón, también el ancho, y con el hilo tumbado: sale a escuadra con el borde.
        Must(new SetGrainCommand(id, new Vec2(60, 200), new Vec2(240, 200)));
        Execute("dart");
        Click(S(150, 400));
        Click(S(165, 280));
        if (P().Darts.Count != 0) Fail("Pinza con el ratón: no esperó al ancho.");
        Surface.SimulateMove(S(168, 340));
        Picture("pinza-ancho-raton.png");
        Click(S(168, 340));
        if (P().Darts.Count != 1) Fail($"Pinza con el ratón: no se creó. {MessageText.Text}");
        shape = DartGeometry.Shape(editor.Document, P(), P().Darts[0]);
        if (Math.Abs(shape.MouthMm - 36) > 1.5 || Math.Abs(shape.Apex.X - 150) > 0.5) Fail($"Pinza con el ratón: ancho {shape.MouthMm:0.0}, punta {shape.Apex}.");
        editor.Undo.Undo();

        // Con el ancho escrito después y «Aplicar».
        Click(S(150, 400));
        Click(S(150, 280));
        tools["dart"].Inputs!.Values[0] = "3";
        tools["dart"].Submit();
        tools["dart"].Inputs!.Values[0] = "";
        if (P().Darts.Count != 1 || Math.Abs(DartGeometry.Shape(editor.Document, P(), P().Darts[0]).MouthMm - 30) > 1e-6) Fail($"Pinza con el ancho al final: {MessageText.Text}");
        editor.Undo.Undo();

        // Siguiendo un hilo que va a lo largo del borde no se puede: lo dice y no se queda a medias.
        tools["dart"].Inputs!.Values[5] = "1";
        Click(S(150, 400));
        tools["dart"].Inputs!.Values[5] = "0";
        if (!MessageText.Text.Contains("A escuadra con el borde", StringComparison.Ordinal)) Fail($"Pinza al hilo: no explica por qué no puede. {MessageText.Text}");
        Must(new SetGrainCommand(id, new Vec2(150, 80), new Vec2(150, 320)));

        // Un texto que no es un número se dice, sin romper nada.
        Execute("dartSeries");
        tools["dartSeries"].Inputs!.Values[1] = "hola";
        Click(S(150, 0));
        Click(S(150, 40));
        tools["dartSeries"].Cancel();
        tools["dartSeries"].Inputs!.Values[1] = "0,5";
        if (P().Darts.Count != 0) Fail("Varias pinzas: hizo algo con un ancho que no es un número.");

        // Doble punta: ancho 3 cm, 12 cm arriba y 10 abajo, clic en el centro.
        Execute("diamondDart");
        tools["diamondDart"].Inputs!.Values[1] = "12";
        tools["diamondDart"].Inputs!.Values[2] = "10";
        Surface.SimulateMove(S(150, 200));
        Picture("pinza-doble-previa.png");
        Click(S(150, 200));
        if (P().Internals.Count != 4) Fail($"Pinza de doble punta: no se creó. {MessageText.Text}");
        tools["diamondDart"].Inputs!.Values[1] = "";
        tools["diamondDart"].Inputs!.Values[2] = "";
        // Los dos largos con el ratón: 8 cm hacia arriba y 5 hacia abajo.
        editor.Undo.Undo();
        Click(S(150, 200));
        Click(S(150, 280));
        Click(S(150, 150));
        if (P().Internals.Count != 4) Fail($"Pinza de doble punta con el ratón: no se creó. {MessageText.Text}");
        var tall = P().Internals.SelectMany(i => editor.Document.LinePolyline(editor.Document.FindLine(i.LineId)!)).ToArray();
        if (Math.Abs(tall.Max(q => q.Y) - 280) > 1 || Math.Abs(tall.Min(q => q.Y) - 150) > 1) Fail("Pinza de doble punta con el ratón: los largos no son los señalados.");

        // Varias: 3 pinzas de 0,5 cm y 4 cm de largo en el borde de abajo.
        Execute("dartSeries");
        tools["dartSeries"].Inputs!.Values[2] = "4";
        Surface.SimulateMove(S(150, 0));
        Picture("pinzas-varias-previa.png");
        Click(S(150, 0));
        if (P().Darts.Count != 3) Fail($"Varias pinzas: no se crearon tres. {MessageText.Text}");
        tools["dartSeries"].Inputs!.Values[2] = "";
        if (shot("pinzas-varias.png") is { } path) SaveScreenshot(path);
        Execute("select");
        editor.Reset(saved);
    }
}
