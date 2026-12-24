using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.31: esquinas del margen, cuña, tabla de costuras y costura por corte.</summary>
public partial class MainWindow
{
    private void RunSeamsSmokeTest(Func<string, string?> shot)
    {
        void Fail(string message) => throw new InvalidOperationException($"{message} {MessageText.Text}");
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) Fail(error);
        }
        void Picture(string name)
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(double x, double y)
        {
            Surface.Simulate(MouseButton.Left, true, S(x, y));
            Surface.Simulate(MouseButton.Left, false, S(x, y));
        }
        PatternDocument Doc() => editor.Document;
        double Area(int k) => Math.Abs(Polygon.SignedArea(Doc().PieceCutLine(Doc().Pieces[k])));
        bool Has(int k, double x, double y) => Doc().PieceCutLine(Doc().Pieces[k]).Any(p => p.NearlyEquals(new Vec2(x, y), 0.6));
        void Expect(bool ok, string what)
        {
            if (!ok) Fail(what);
        }
        int[] Piece(double x, double y, string name)
        {
            var rect = Construct.Rectangle(new Vec2(x, y), 160, 100);
            Must(rect);
            Must(new CreatePieceCommand(rect.CreatedLineIds, name, 20));
            return [.. rect.CreatedLineIds];
        }

        var saved = Doc();
        editor.Reset(new PatternDocument());
        SetValueMode(false);
        var lines = Piece(0, 0, "Delantero");
        Piece(260, 0, "Espalda");
        Surface.FitToDocument();
        const double full = 200 * 140;

        Execute("seamCorner");
        var corner = tools["seamCorner"].Inputs!;
        void Shape(int k, string size = "", string second = "") => Named(GebeCAD.App.Tools.CornerNames.List[k].Name, size, second);
        void Named(string name, string size = "", string second = "")
        {
            corner.Values[0] = $"{Array.FindIndex(GebeCAD.App.Tools.CornerNames.List, x => x.Name == name)}";
            corner.Values[1] = size;
            corner.Values[2] = second;
        }
        // Una de cada en la esquina de abajo a la derecha, y se deshace.
        Shape(1);
        Click(160, 0);
        Expect(Math.Abs(Area(0) - (full - 200)) < 1, $"Biselada: área {Area(0):0}.");
        editor.Undo.Undo();
        Shape(2, "1,5");
        Click(160, 0);
        Expect(Area(0) < full - 100, "Inglete: no recortó la esquina.");
        editor.Undo.Undo();
        Shape(2);
        Click(160, 0);
        Surface.SimulateMove(S(170, -10));
        Picture("esquina-inglete.png");
        Click(170, -10);
        Expect(Area(0) < full - 100, "Inglete con el ratón: no recortó la esquina.");
        editor.Undo.Undo();
        Shape(3, "2", "2");
        Click(160, 0);
        Expect(Area(0) < full - 100, "Doble inglete: no recortó la esquina.");
        editor.Undo.Undo();
        Shape(4, "2", "1");
        Click(160, 0);
        Click(100, 0);
        Expect(Math.Abs(Area(0) - (full + 200)) < 1, $"Pestaña: área {Area(0):0}.");
        editor.Undo.Undo();
        Shape(5, "2");
        Click(160, 0);
        Click(100, 0);
        Expect(Math.Abs(Area(0) - (full + 200)) < 1, $"Prolongación: área {Area(0):0}.");
        editor.Undo.Undo();
        Named("Vuelta (espejo en las dos puntas)");
        Click(80, 0);
        Expect(Doc().Pieces[0].Style.Corners.Count == 2, "Vuelta: no puso las dos esquinas.");
        editor.Undo.Undo();
        Named("Casar con otra pieza");
        Click(160, 0);
        Click(160, 60);
        Click(260, 0);
        Click(260, 60);
        Expect(Doc().Pieces[1].Style.Corners is [{ Kind: CornerKind.MatchSeam }], "Casar con otra pieza: no se puso.");
        editor.Undo.Undo();

        // Las tres de la 0.54: sobre, espejo recortado y escalón inclinado.
        Named("Sobre", "1");
        Click(160, 0);
        Expect(Doc().Pieces[0].Style.Corners is [{ Kind: CornerKind.Envelope, SizeMm: 10 }], "Sobre: no se puso.");
        editor.Undo.Undo();
        Named("Espejo recortado", "1");
        Click(160, 0);
        Surface.SimulateMove(S(100, 0));
        Picture("esquina-espejo-recortado.png");
        Click(100, 0);
        Expect(Has(0, 170, -20) && Has(0, 170, 0), "Espejo recortado: no se quedó en 1 cm.");
        editor.Undo.Undo();
        Must(LineEdits.Split(Doc(), lines[0], true, 80));
        Named("Escalón inclinado", "4");
        corner.Values[5] = "3";
        Click(80, 0);
        Surface.SimulateMove(S(120, 0));
        Picture("esquina-escalon-inclinado.png");
        Click(120, 0);
        Expect(Has(0, 80, -20) && Has(0, 110, -40), "Escalón inclinado: no sube en 3 cm.");
        corner.Values[5] = "";
        editor.Undo.Undo();
        editor.Undo.Undo();

        // Hueco de dentro con su margen: se ve antes, se hace con un clic y se quita.
        Must(Construct.Rectangle(new Vec2(300, 30), 80, 40));
        Execute("hole");
        tools["hole"].Inputs!.Values[1] = "0,5";
        Surface.SimulateMove(S(340, 50));
        Picture("hueco-antes.png");
        Click(340, 50);
        Expect(Doc().HolesOf(Doc().Pieces[1]) is [{ SeamMm: 5 }] && Doc().Pieces[1].Internals.Count == 4, "Hueco: no se hizo.");
        editor.SelectPiece(Doc().Pieces[1].Id);
        Surface.SimulateMove(S(340, 160));
        Picture("hueco.png");
        tools["hole"].Inputs!.Values[0] = "1";
        Click(340, 50);
        Expect(Doc().HolesOf(Doc().Pieces[1]).Count == 0, "Quitar hueco: sigue.");
        (tools["hole"].Inputs!.Values[0], tools["hole"].Inputs!.Values[1]) = ("0", "1");
        for (var i = 0; i < 3; i++) editor.Undo.Undo();
        Execute("seamCorner");

        // Escalón: el costado de arriba lleva 4 cm.
        Must(LineEdits.Split(Doc(), lines[1], true, 40));
        Named("Escalón a escuadra", "4");
        Click(160, 40);
        Click(160, 80);
        Expect(Has(0, 180, 40) && Has(0, 200, 40), "Escalón: el corte no cambia a escuadra.");
        // Marco en toda la espalda y piquetes en las del delantero.
        Named("Marco");
        corner.Options[0] = true;
        Click(340, 0);
        Expect(Doc().Pieces[1].Style.Corners.Count == 4, $"Marco en toda la pieza: {Doc().Pieces[1].Style.Corners.Count} esquinas.");
        corner.Options[0] = false;
        Shape(1);
        corner.Values[3] = "2";
        Click(0, 0);
        corner.Values[3] = "1";
        Shape(0);
        Click(160, 0);
        corner.Values[3] = "0";
        Expect(Doc().CornerNotches(Doc().Pieces[0]).Count == 4, $"Piquetes de esquina: {Doc().CornerNotches(Doc().Pieces[0]).Count}.");

        // Cuña en el lado de arriba: 2 cm a la izquierda, 5 cm a la derecha.
        Execute("seam");
        var seam = tools["seam"].Inputs!;
        (seam.Values[0], seam.Values[2]) = ("2", "5");
        Click(20, 100);
        Expect(Doc().Pieces[0].Style.Tapers is [{ StartMm: 50, EndMm: 20 }], "Margen en cuña: no quedó de 5 a 2.");
        (seam.Values[0], seam.Values[2]) = ("1", "");
        Execute("seamCorner");
        editor.SelectPiece(Doc().Pieces[0].Id);
        Picture("esquinas.png");

        // Margen en un tramo con Ini y Fin escritos.
        Execute("seamSpan");
        var span = tools["seamSpan"].Inputs!;
        (span.Values[0], span.Values[1], span.Values[2]) = ("3", "2", "4");
        Click(340, 100);
        Expect(Doc().Pieces[1].Edges.Count == 6 && Doc().Pieces[1].SeamMm.Contains(30), "Margen en un tramo con Ini y Fin: no se puso.");
        editor.Undo.Undo();
        (span.Values[0], span.Values[1], span.Values[2]) = ("2", "", "");

        // Ver margen: oculto, visible, sin esquinas y con ellas.
        Execute("seamView");
        Click(340, 50);
        Expect(Doc().Pieces[1].Style.Hidden, "Ocultar margen: no se ocultó.");
        Click(340, 50);
        tools["seamView"].Inputs!.Values[0] = "1";
        Click(340, 50);
        Expect(!Doc().Pieces[1].Style.Hidden && Math.Abs(Area(1) - full) < 1, "Quitar esquinas: siguen puestas.");
        Click(340, 50);
        Expect(Area(1) < full - 1000, "Volver a poner las esquinas: no salieron.");
        tools["seamView"].Inputs!.Values[0] = "0";

        // Tabla de costuras.
        Must(LineNames.Set(Doc(), lines[0], "BAJO"));
        var table = new SeamTableWindow(Doc().SeamTable, ["BAJO", "COSTADO"]) { Owner = this };
        SaveDialogScreenshot(table, shot("tabla-costuras.png"));
        SaveSeamTable([new SeamRow("BAJO", 40)], applyNow: true);
        Expect(Math.Abs(Doc().Pieces[0].SeamMm[0] - 40) < 1e-6, "Tabla de costuras: el bajo no tiene 4 cm.");
        editor.Undo.Undo();
        Expect(Doc().SeamTable.Count == 0 && Math.Abs(Doc().Pieces[0].SeamMm[0] - 20) < 1e-6, "Deshacer la tabla de costuras no la quitó de una vez.");

        // Costura por corte: el corte queda donde estaba el dibujo.
        Execute("seamSwap");
        tools["seamSwap"].Inputs!.Values[1] = "1";
        Must(new SetSeamViewCommand(Doc().Pieces[1].Id, true, false));
        Surface.SimulateMove(S(340, 50));
        Picture("costura-por-corte.png");
        Click(340, 50);
        Expect(Math.Abs(Area(1) - 16000) < 1 && Math.Abs(Math.Abs(Polygon.SignedArea(Doc().PieceSewLine(Doc().Pieces[1]))) - 140 * 80) < 1, $"Costura por corte: el corte mide {Area(1):0}.");
        tools["seamSwap"].Inputs!.Values[1] = "";
        // Copia sin costura (0.54): la pieza no cambia.
        var had = Doc().Pieces.Count;
        tools["seamSwap"].Inputs!.Values[0] = "2";
        Click(340, 50);
        tools["seamSwap"].Inputs!.Values[0] = "0";
        Expect(Doc().Pieces.Count == had + 1 && Doc().Pieces[^1].SeamMm.All(x => x == 0), "Copia sin costura: no salió.");
        Surface.FitToDocument();
        Picture("copia-sin-costura.png");
        Shape(0);
        Execute("select");
        editor.Reset(saved);
    }
}
