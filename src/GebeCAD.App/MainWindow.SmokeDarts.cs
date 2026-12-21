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
    /// 0.16 Pinzas: crear, trasladar y ajustar una pinza con clics simulados, y comprobar el tejado del margen.
    /// Trabaja en un documento nuevo.
    /// </summary>
    private void RunDartsSmokeTest(Func<string, string?> shot)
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

        // Crear: boca 2 cm, clic en el borde de arriba y clic en el ápice.
        Execute("dart");
        tools["dart"].Inputs!.Values[0] = "2";
        Click(S(150, 400));
        Click(S(150, 300));
        if (P().Darts.Count != 1 || P().Edges.Count != 7) Fail($"Pinza: no se creó. {MessageText.Text}");
        var shape = DartGeometry.Shape(editor.Document, P(), P().Darts[0]);
        if (Math.Abs(shape.MouthMm - 20) > 1e-6 || !shape.Apex.NearlyEquals(new Vec2(150, 300), 1e-6)) Fail("Pinza: boca o ápice no son los pedidos.");
        var peak = editor.Document.PieceCutLine(P()).Where(p => Math.Abs(p.X - 150) < 12).MaxBy(p => p.Y);
        if (peak.Y <= 410 + 1e-6) Fail("Pinza: el margen no tiene tejado sobre la boca.");
        if (shot("pinza-creada.png") is { } created) SaveScreenshot(created);

        // Trasladar: clic en la pinza y clic en el costado derecho.
        Execute("transferDart");
        Click(S(145, 350));
        Click(S(300, 200));
        if (P().Darts.Count != 1 || DartGeometry.Problem(editor.Document, P(), P().Darts[0]) is { } problem)
            Fail($"Trasladar pinza: no quedó una pinza válida. {MessageText.Text}");
        shape = DartGeometry.Shape(editor.Document, P(), P().Darts[0]);
        if (!shape.MouthA.NearlyEquals(new Vec2(300, 200), 1e-6) && !shape.MouthB.NearlyEquals(new Vec2(300, 200), 1e-6))
            Fail("Trasladar pinza: la boca nueva no está donde se hizo clic.");

        // Panel: con pinzas, el perímetro de costura avisa de que cuenta las patas.
        UpdateLayout();
        if (!PieceInfoText.Text.Contains("con las patas de las pinzas", StringComparison.Ordinal)) Fail($"Panel: no explica el perímetro de costura con pinzas. «{PieceInfoText.Text}»");

        // Trasladar con «%» detrás del número: la mitad de la pinza vuelve arriba.
        tools["transferDart"].Inputs!.Values[0] = "50 %";
        Execute("transferDart");
        Click(S(225, 250));
        Click(S(60, 400));
        if (P().Darts.Count != 2) Fail($"Trasladar pinza con «50 %»: no quedaron dos pinzas. {MessageText.Text}");
        editor.Undo.Undo();
        tools["transferDart"].Inputs!.Values[0] = "";

        // Ajustar: boca 3 cm. El clic elige la pinza (vista previa) y «Aplicar» la cambia (0.17 #36).
        Execute("adjustDart");
        tools["adjustDart"].Inputs!.Values[0] = "3";
        var mouthBefore = DartGeometry.Shape(editor.Document, P(), P().Darts[0]).MouthMm;
        Click(S(225, 250));
        if (Math.Abs(DartGeometry.Shape(editor.Document, P(), P().Darts[0]).MouthMm - mouthBefore) > 1e-6) Fail("Ajustar pinza cambió la pinza sin «Aplicar».");
        tools["adjustDart"].Submit();
        if (Math.Abs(DartGeometry.Shape(editor.Document, P(), P().Darts[0]).MouthMm - 30) > 1e-6) Fail($"Ajustar pinza: la boca no es 3 cm. {MessageText.Text}");
        tools["adjustDart"].Inputs!.Values[0] = "";
        tools["dart"].Inputs!.Values[0] = "";
        if (shot("pinzas.png") is { } path) SaveScreenshot(path);
        Execute("select");
        editor.Reset(saved);
    }
}
