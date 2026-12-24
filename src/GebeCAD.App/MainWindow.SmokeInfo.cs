using System.Windows.Input;
using GebeCAD.App.Tools;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.37: datos de punto, línea y pieza con sus flechas, copiar números y datos en el dibujo.</summary>
public partial class MainWindow
{
    private void RunInfoSmokeTest(Func<string, string?> shot)
    {
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) throw new InvalidOperationException(error);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"{what} {MessageText.Text}");
        }
        void Picture(string name)
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(double x, double y, MouseButton button = MouseButton.Left)
        {
            Surface.Simulate(button, true, S(x, y));
            Surface.Simulate(button, false, S(x, y));
        }
        PatternDocument Doc() => editor.Document;
        PointEntity At(double x, double y) => Doc().Points.First(p => p.Position.DistanceTo(new Vec2(x, y)) < 0.05);

        var saved = Doc();
        SetValueMode(false);
        editor.Reset(new PatternDocument());
        var ids = new List<int>();
        foreach (var (name, x) in new[] { ("Delantero", 0.0), ("Espalda", 300.0) })
        {
            var rect = Construct.Rectangle(new Vec2(x, 0), 200, 300);
            Must(rect);
            var piece = new CreatePieceCommand(rect.CreatedLineIds, name);
            Must(piece);
            ids.Add(piece.CreatedId);
        }
        Must(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Enumerable.Repeat(new Vec2(5, 0), Doc().Sizes.StepCount).ToArray())));
        Surface.FitToDocument();
        Surface.View.ZoomAt(new Vec2(Surface.ActualWidth / 2, Surface.ActualHeight / 2), 0.8);

        // Punto: se elige, se cambian sus datos y la flecha los guarda y pasa al siguiente, en el sentido del reloj.
        Execute("pointInfo");
        Click(200, 0);
        var panel = infoPanel ?? throw new InvalidOperationException("Datos del punto: no salió el panel.");
        panel.Set("name", "Costado");
        panel.Set("number", "12");
        panel.Set("rule", "2");
        panel.Set("notch", "2");
        panel.Set("attributes", "NZ");
        Picture("datos-punto.png");
        Expect(panel.Go(1), "Datos del punto: no se pudo pasar al siguiente.");
        Expect(At(200, 0).Name == "Costado" && Doc().InfoOfPoint(At(200, 0).Id) == new PointInfo(12, "NZ") && Doc().RuleNumberOf(At(200, 0).Id) == 3 && Doc().FindPiece(ids[0])!.Notches.Count == 1,
            "Datos del punto: no se guardaron todos.");
        Expect(editor.SelectedPoint?.Id == At(0, 0).Id, "Datos del punto: la flecha no pasó al siguiente.");
        // Un número repetido no deja pasar.
        panel.Set("number", "12");
        Expect(!panel.Go(1), "Datos del punto: dejó repetir el número en la pieza.");
        panel.Set("number", "13");
        Expect(panel.Save(), "Datos del punto: no guardó.");
        editor.Undo.Undo();
        Expect(Doc().InfoOfPoint(At(0, 0).Id).Number is null, "Datos del punto: no se deshizo.");

        // Línea.
        Execute("lineInfo");
        Click(100, 0);
        infoPanel!.Set("name", "BAJO");
        infoPanel.Set("seam", "3");
        Picture("datos-linea.png");
        infoPanel.Go(1);
        var hem = Doc().FindPiece(ids[0])!.Edges.First(e => Doc().FindLine(e.LineId)!.Name == "BAJO").LineId;
        Expect(InfoEdits.ReadLine(Doc(), hem).SeamMm == 30 && editor.SelectedLine is { } now && now.Id != hem, "Datos de la línea: no se guardaron o no pasó a la siguiente.");

        // Pieza, desde el botón derecho.
        Execute("select");
        Click(100, 60);
        Click(100, 60, MouseButton.Right);
        RunCanvasMenu("info");
        Expect(currentTool == "pieceInfo", "Botón derecho › datos: no se abrió el panel de la pieza.");
        infoPanel!.Set("category", "CUERPO");
        infoPanel.Set("description", "Delantero recto");
        Picture("datos-pieza.png");
        infoPanel.Go(1);
        Expect(Doc().InfoOfPiece(ids[0]) with { Touched = null } == new PieceInfo("CUERPO", "Delantero recto") && editor.SelectedPiece?.Id == ids[1], "Datos de la pieza: no se guardaron o no pasó a la siguiente.");

        // Copiar números de una pieza a otra, y verlos en el dibujo.
        Execute("copyPointNumbers");
        tools["copyPointNumbers"].Inputs!.Options[0] = true;
        Click(200, 0);
        Click(500, 0);
        tools["copyPointNumbers"].Inputs!.Options[0] = false;
        Expect(Doc().InfoOfPoint(At(500, 0).Id).Number == 12, "Copiar números: no llegó a la otra pieza.");
        Execute("showInfo");
        var show = tools["showInfo"].Inputs!;
        for (var i = 0; i < show.Options.Length; i++) show.Options[i] = true;
        BuildToolInputs(show);
        Picture("datos-dibujo.png");
        for (var i = 0; i < show.Options.Length; i++) show.Options[i] = false;

        // Texto por una línea y colores (0.54).
        Execute("textOnLine");
        var words = tools["textOnLine"].Inputs!;
        (words.Values[2], words.Values[3]) = ("{pieza} · COSTURA", "1");
        Click(200, 150);
        words.Values[1] = "4";
        Surface.SimulateMove(S(100, 0));
        Picture("texto-linea-antes.png");
        Click(100, 0);
        Expect(Doc().FindPiece(ids[0])!.Style.LineTexts is [{ Text: "{pieza} · COSTURA", HeightMm: 10 }, { Text: "DOBLEZ" }], $"Texto por una línea: no se puso. {MessageText.Text}");
        settings.PieceFill = GebeCAD.Core.Ui.PieceFillMode.Piece;
        settings.NotchColors = new() { [2] = "#D9534F" };
        ShowColors(settings);
        SaveDialogScreenshot(new ColorsWindow(settings, Doc, c => Run(c), () => ShowColors(settings)) { Owner = this }, shot("ventana-colores.png"));
        editor.SelectPiece(ids[1]);
        Picture("piezas-de-color.png");
        (settings.PieceFill, settings.NotchColors) = (GebeCAD.Core.Ui.PieceFillMode.None, []);
        ShowColors(settings);
        words.Values[0] = "1";
        Click(100, 0);
        Expect(Doc().FindPiece(ids[0])!.Style.LineTexts.Count == 1, "Quitar el texto de una línea: sigue.");
        (words.Values[0], words.Values[1], words.Values[2], words.Values[3]) = ("0", "0", "COSTURA", "0,8");
        SaveDialogScreenshot(new PhrasesWindow(settings.TextPhrases) { Owner = this }, shot("ventana-frases.png"));

        Execute("select");
        Expect(infoPanel is null, "Datos: el panel no se cerró al cambiar de herramienta.");
        editor.Reset(saved);
        Surface.FitToDocument();
        UpdateLayout();
    }
}
