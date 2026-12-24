using System.IO;
using System.Windows.Input;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Prueba de humo de Modificar líneas y puntos (0.12).</summary>
public partial class MainWindow
{
    internal void RunModifySmokeTest(string? shots)
    {
        string? Shot(string name) => shots is null ? null : Path.Combine(shots, name);
        void Must(GebeCAD.Core.Commands.ICommand c)
        {
            if (editor.TryExecute(c) is { } error) throw new InvalidOperationException(error);
        }
        void Fail(string what) => throw new InvalidOperationException(what);
        Vec2 Screen(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(MouseButton b, Vec2 at)
        {
            Surface.Simulate(b, true, at);
            Surface.Simulate(b, false, at);
        }
        void Render()
        {
            UpdateLayout();
            Surface.InvalidateVisual();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        }
        double SideLength(double x) => editor.Document.LineLength(editor.Document.Lines.First(l =>
            editor.Document.LineVertices(l).All(p => Math.Abs(p.X - x) < 1e-6)));

        Execute("select");
        Must(GebeCAD.Core.Construction.Construct.Rectangle(new Vec2(1000, 0), 200, 300));
        Surface.FitToDocument();
        Render();

        // Línea con desplazamiento X/Y (0.17 #17): desde el bajo, 3 cm a la izquierda (con un menos) y 5 cm arriba.
        var before17 = editor.Document.Lines.Count;
        Execute("offsetLine");
        Click(MouseButton.Left, Screen(1050, 0));
        var offset = tools["offsetLine"].Inputs!;
        offset.Values[0] = "-3";
        offset.Values[1] = "5";
        tools["offsetLine"].Submit();
        if (editor.Document.Lines.Count != before17 + 2) Fail($"Línea con desplazamiento: {editor.Document.Lines.Count - before17} líneas nuevas (se esperaban 2: la nueva y el bajo partido). {MessageText.Text}");
        if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(1020, 50), 1e-6))) Fail("Línea con desplazamiento: el final no está en ΔX −3, ΔY 5.");
        editor.Undo.Undo();
        (offset.Values[0], offset.Values[1]) = ("", "");
        if (editor.Document.Lines.Count != before17) Fail("Línea con desplazamiento no se deshizo de una vez.");

        // Cota dibujada (0.17 #19): medir de esquina a esquina la deja en el lienzo; «Borrar cotas» las quita.
        Execute("measure");
        Click(MouseButton.Left, Screen(1000, 0));
        Click(MouseButton.Left, Screen(1200, 0));
        if (editor.Document.Dimensions.Count != 1) Fail($"Medir no dejó la cota dibujada. {MessageText.Text}");
        if (Math.Abs(editor.Document.DimensionLength(editor.Document.Dimensions[0]) - 200) > 1e-6) Fail("La cota no mide 20 cm.");
        Render();
        if (Shot("cota.png") is { } dimensionShot) SaveScreenshot(dimensionShot);
        // Elegir la cota con Seleccionar y Supr la quita (0.17 #13).
        Execute("select");
        editor.SelectDimensions([0], add: false);
        if (!CanDelete) Fail("Con una cota elegida no se puede borrar.");
        Delete_Executed(this, null!);
        if (editor.Document.Dimensions.Count != 0) Fail("Supr no quitó la cota elegida.");
        editor.Undo.Undo();
        Execute("clearDimensions");
        if (editor.Document.Dimensions.Count != 0) Fail("«Borrar cotas» no las quitó.");

        // Curva 2 puntos (0.17 #20): clic en el inicio, 10 cm a 0° con 2 cm de flecha y «Aplicar».
        var linesBefore20 = editor.Document.Lines.Count;
        Execute("curve2");
        Click(MouseButton.Left, Screen(1300, 0));
        var curve2 = tools["curve2"].Inputs!;
        (curve2.Values[0], curve2.Values[1]) = ("10", "0");
        tools["curve2"].Submit();
        (curve2.Values[2], curve2.Values[5]) = ("1", "2");
        tools["curve2"].Submit();
        if (editor.Document.Lines.Count != linesBefore20 + 1) Fail($"Curva 2 puntos no creó la curva. {MessageText.Text}");
        var made = editor.Document.Lines[^1];
        if (made.Kind != LineKind.Curve || !editor.Document.LinePolyline(made).Any(p => p.NearlyEquals(new Vec2(1350, 20), 1e-6))) Fail("Curva 2 puntos: la flecha no es de 2 cm.");
        editor.Undo.Undo();
        curve2.Values[2] = "0";
        // Libre (0.53): pasa por donde se haga clic, aunque no sea por el centro.
        Click(MouseButton.Left, Screen(1300, 0));
        Click(MouseButton.Left, Screen(1400, 0));
        Click(MouseButton.Left, Screen(1320, 50));
        if (editor.Document.Lines.Count != linesBefore20 + 1 || !editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(1320, 50), 1))) Fail($"Curva libre: no pasa por el clic. {MessageText.Text}");
        editor.Undo.Undo();

        // Entre líneas (0.17 #9): del bajo al borde de arriba, 30 cm.
        Execute("measureLines");
        Click(MouseButton.Left, Screen(1100, 0));
        Click(MouseButton.Left, Screen(1100, 300));
        if (!MessageText.Text.Contains("30,00")) Fail($"Entre líneas no midió 30 cm: «{MessageText.Text}».");

        // Cortar a la mitad con el pop-up (botón Mitad).
        var lines = editor.Document.Lines.Count;
        Execute("splitLine");
        var over = Screen(1060, 0);
        OnPopupRequested(over, Surface.View.ScreenToWorld(over));
        if (!Values.IsOpen) Fail("El pop-up de Cortar línea no se abrió sobre la línea.");
        Render();
        if (Shot("modificar-cortar.png") is { } cutShot) SaveScreenshot(cutShot);
        if (!Values.Half()) Fail("El botón Mitad no cortó la línea.");
        SetValueMode(false);
        if (editor.Document.Lines.Count != lines + 1) Fail("Cortar línea no creó la segunda línea.");
        if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(1100, 0), 1e-6))) Fail("El corte no está a la mitad.");

        // Unir las dos mitades: clic en cada una y clic derecho.
        Execute("joinLines");
        Click(MouseButton.Left, Screen(1050, 0));
        Click(MouseButton.Left, Screen(1150, 0));
        Click(MouseButton.Right, Screen(1150, 0));
        RunCanvasMenu("ok");
        if (editor.Document.Lines.Count != lines) Fail($"Unir líneas dejó {editor.Document.Lines.Count} líneas (se esperaban {lines}).");

        // Subir el bajo 3 cm con Mover paralelo: los costados se acortan.
        Execute("moveParallel");
        tools["moveParallel"].Inputs!.Values[0] = "3";
        Click(MouseButton.Left, Screen(1100, 0));
        Click(MouseButton.Left, Screen(1100, 100));
        if (Math.Abs(SideLength(1000) - 270) > 1e-6 || Math.Abs(SideLength(1200) - 270) > 1e-6)
            Fail($"Mover paralelo dejó los costados en {SideLength(1000):0.###} y {SideLength(1200):0.###} mm (se esperaban 270).");

        // Esquina / curva sobre el punto del medio de una curva.
        var curve = GebeCAD.Core.Construction.Construct.Curve([(null, new Vec2(1300, 0)), (null, new Vec2(1350, 80)), (null, new Vec2(1420, 20))]);
        Must(curve);
        Surface.FitToDocument();
        Render();
        Execute("toggleCorner");
        var middle = Screen(1350, 80);
        Surface.Tool!.OnMouseMove(middle, Surface.View.ScreenToWorld(middle));
        Click(MouseButton.Left, middle);
        if (!editor.Document.FindLine(curve.CreatedLineIds[0])!.IsCorner(1)) Fail("Esquina / curva no cambió el punto.");
        Surface.Tool!.OnMouseMove(middle, Surface.View.ScreenToWorld(middle));
        Render();
        if (Shot("modificar-curva.png") is { } curveShot) SaveScreenshot(curveShot);

        // Reducir puntos en una curva casi recta de 30 puntos.
        var wavy = GebeCAD.Core.Construction.Construct.Curve(Enumerable.Range(0, 30)
            .Select(i => ((int?)null, new Vec2(1000 + i * 10, -200 + Math.Sin(i) * 0.05))).ToArray());
        Must(wavy);
        Surface.FitToDocument();
        Render();
        Execute("reducePoints");
        Click(MouseButton.Left, Screen(1145, -200));
        var reduced = editor.Document.FindLine(wavy.CreatedLineIds[0])!;
        if (reduced.PointIds.Count >= 30) Fail("Reducir puntos no quitó ningún punto.");
        if (!MessageText.Text.Contains("quitado", StringComparison.Ordinal)) Fail($"Reducir puntos no avisó: «{MessageText.Text}».");

        // Añadir punto con un clic en el costado izquierdo.
        var left = editor.Document.Lines.First(l => editor.Document.LineVertices(l).All(p => Math.Abs(p.X - 1000) < 1e-6));
        Execute("addPoint");
        Click(MouseButton.Left, Screen(1000, 150));
        if (editor.Document.FindLine(left.Id)!.PointIds.Count != 3) Fail("Añadir punto no añadió el punto a la línea.");

        // Girar con el cursor: eje en el inicio y clic hacia arriba.
        var arm = GebeCAD.Core.Construction.Construct.Line((null, new Vec2(1500, 400)), (null, new Vec2(1600, 400)));
        Must(arm);
        Surface.FitToDocument();
        Render();
        Execute("rotateLine");
        Click(MouseButton.Left, Screen(1510, 400));
        Surface.Tool!.OnMouseMove(Screen(1500, 480), Surface.View.ScreenToWorld(Screen(1500, 480)));
        Render();
        Click(MouseButton.Left, Screen(1500, 480));
        var armEnd = editor.Document.FindPoint(editor.Document.FindLine(arm.CreatedLineIds[0])!.EndPointId)!.Position;
        if (!armEnd.NearlyEquals(new Vec2(1500, 500), 0.5)) Fail($"Girar con el cursor dejó el extremo en {armEnd}.");

        // Combinaciones de teclas de AccuMark.
        if (ComboText(Key.F9, ModifierKeys.Control) is not { } join || !ComboKeys.TryGetValue(join, out var joinId) || joinId != "joinLines")
            Fail("Ctrl+F9 no lleva a Unir líneas.");
        if (ComboText(Key.D7, ModifierKeys.Alt) is not { } alt7 || !ComboKeys.TryGetValue(alt7, out var lineId) || lineId != "line")
            Fail("Alt+7 no lleva a Línea.");

        // Cinta de Modificar.
        ribbon.SelectedTab = "Modificar";
        Execute("splitLine");
        UpdateLayout();
        if (Shot("modificar-cinta.png") is { } ribbonShot) SaveElementImage(RibbonBorder, ribbonShot);
        if (!ribbon.IsButtonEnabled("undo")) Fail("Deshacer está en gris aunque hay cambios.");

        // Deshacer en gris sin nada que deshacer.
        // Las pruebas anteriores dejan valores escritos (con el pop-up): aquí se prueba el modo ratón.
        foreach (var id in new[] { "line", "rectangle", "parallel", "pointOnLine", "move", "copyLine", "changeLength" })
        {
            if (tools[id].Inputs is not { } inputs) continue;
            for (var i = 0; i < inputs.Values.Length; i++)
                inputs.Values[i] = inputs.ItemsOf(i) is null ? "" : "0";
            for (var i = 0; i < inputs.Options.Length; i++) inputs.Options[i] = id == "move" && i == 1; // «Mover juntos» viene marcada
        }
        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        ribbon.SelectedTab = "Modificar";
        if (ribbon.IsButtonEnabled("undo") || ribbon.IsButtonEnabled("redo")) Fail("Deshacer o Rehacer no están en gris con un documento nuevo.");
        editor.Reset(saved);
        Execute("select");

        // Piezas (0.13): crear trazo en lomo, cortar y unir.
        var half = new GebeCAD.Core.Commands.AddGeometryCommand(
            [new(2000, 0), new(2150, 0), new(2140, 300), new(2000, 300)],
            [
                (LineKind.Straight, [GebeCAD.Core.Commands.VertexRef.New(3), GebeCAD.Core.Commands.VertexRef.New(0)]),
                (LineKind.Straight, [GebeCAD.Core.Commands.VertexRef.New(0), GebeCAD.Core.Commands.VertexRef.New(1)]),
                (LineKind.Straight, [GebeCAD.Core.Commands.VertexRef.New(1), GebeCAD.Core.Commands.VertexRef.New(2)]),
                (LineKind.Straight, [GebeCAD.Core.Commands.VertexRef.New(2), GebeCAD.Core.Commands.VertexRef.New(3)]),
            ], "falda");
        Must(half);
        Surface.FitToDocument();
        Render();
        var pieces = editor.Document.Pieces.Count;
        Execute("trace");
        tools["trace"].Inputs!.Options[0] = true;
        Click(MouseButton.Left, Screen(2000, 200));
        Click(MouseButton.Left, Screen(2075, 0));
        Click(MouseButton.Left, Screen(2145, 150));
        Click(MouseButton.Left, Screen(2070, 300));
        Click(MouseButton.Right, Screen(2070, 300));
        RunCanvasMenu("ok");
        Click(MouseButton.Right, Screen(2070, 300));
        RunCanvasMenu("ok");
        // Se deja encima de su dibujo y se quita el dibujo: la pieza tiene sus propias líneas (0.53).
        Click(MouseButton.Left, Screen(2000, 150));
        foreach (var id in half.CreatedLineIds) Must(new GebeCAD.Core.Commands.DeleteLineCommand(id));
        tools["trace"].Inputs!.Options[0] = false;
        if (editor.Document.Pieces.Count != pieces + 1) Fail($"Crear trazo en lomo no creó la pieza: {MessageText.Text}");
        var skirt = editor.Document.Pieces[^1];
        if (!editor.Document.IsMirrored(skirt) || editor.Document.Whole.FindPiece(skirt.Id)!.Edges.Count != 6) Fail($"La pieza en lomo tiene {skirt.Edges.Count} tramos y {skirt.Internals.Count} internas.");
        Surface.FitToDocument();
        Render();
        if (Shot("pieza-lomo.png") is { } foldShot) SaveScreenshot(foldShot);

        Must(GebeCAD.Core.Construction.Construct.Line((null, new Vec2(1800, 150)), (null, new Vec2(2200, 150))));
        Render();
        Execute("cutPiece");
        Click(MouseButton.Left, Screen(2050, 230));
        Click(MouseButton.Left, Screen(2190, 150));
        if (editor.Document.Pieces.Count != pieces + 2) Fail($"Cortar pieza no dejó dos piezas: {MessageText.Text}");
        Render();
        if (Shot("pieza-cortada.png") is { } cutPieceShot) SaveScreenshot(cutPieceShot);
        Execute("joinPieces");
        Click(MouseButton.Left, Screen(2050, 230));
        Click(MouseButton.Left, Screen(2050, 70));
        if (editor.Document.Pieces.Count != pieces + 1) Fail($"Unir piezas no las unió: {MessageText.Text}");
        Execute("select");

        RunToolsSmokeTest(name => Shot(name));
        RunFinishSmokeTest(name => Shot(name));
        RunDartsSmokeTest(name => Shot(name));
        RunDartShapesSmokeTest(name => Shot(name));
        RunThemeSmokeTest(name => Shot(name));
        RunDataBoxSmokeTest(name => Shot(name));
        RunDrawnSmokeTest(name => Shot(name));
        RunMarksSmokeTest(name => Shot(name));
        RunLinesSmokeTest(name => Shot(name));
        RunSeamsSmokeTest(name => Shot(name));
        RunDartMovesSmokeTest(name => Shot(name));
        RunFullnessSmokeTest(name => Shot(name));
        RunPiecesSmokeTest(name => Shot(name));
        RunPlacingSmokeTest(name => Shot(name));
        RunLineChainSmokeTest(name => Shot(name));
        RunProductionSmokeTest(name => Shot(name));
        RunWorkAreaSmokeTest(name => Shot(name));
        RunOutputSmokeTest(name => Shot(name));
        RunMarkerPlacingSmokeTest(name => Shot(name));
        RunMarkerModelsSmokeTest(name => Shot(name));
        RunOrderSmokeTest(name => Shot(name));
        RunSewingSmokeTest(name => Shot(name));
        RunVerifySmokeTest(name => Shot(name));
        RunGradingSmokeTest(name => Shot(name));
        RunSpecialSizesSmokeTest(name => Shot(name));
        RunNestSmokeTest(name => Shot(name));
        RunSewnSmokeTest(name => Shot(name));
        RunViewSmokeTest(name => Shot(name));
        RunMirrorSmokeTest(name => Shot(name));
        RunPhotoSmokeTest(name => Shot(name));
        RunInfoSmokeTest(name => Shot(name));
        RunFoldSmokeTest(name => Shot(name));
        RunLibrarySmokeTest(name => Shot(name));
        RunSpeedSmokeTest();
        RunResponseSmokeTest();

        // Avisos con el diseño de la app (0.12.1).
        const string notes = """
            **Modificar líneas y puntos**: la pestaña Modificar trae las herramientas para corregir un trazo ya dibujado.

            - **Líneas con esquinas y curvas**: cada punto intermedio de una línea es esquina o curva.
            - **Mover paralelo**: desplaza una línea una distancia exacta; los costados quedan rectos.
            - **Cambiar largo**: alarga o acorta por el extremo que elijas.
            - **Cortar línea**: a una distancia, a un porcentaje o con el botón **Mitad**.
            - **Unir líneas**: elige las líneas seguidas y clic derecho; la forma no cambia.
            - **Reducir puntos**: quita los puntos que sobran sin mover la línea más de 0,5 mm.
            - **Teclas de AccuMark**: Mayús+F6 Rectángulo, Alt+7 Línea, Alt+8 Curva, Ctrl+F4 Paralela, Ctrl+F9 Unir líneas.
            - **Deshacer y Rehacer en gris** cuando no hay nada que deshacer.
            """;
        var update = Update.UpdateService.UpdateDialog(this, "0.12.1", App.CurrentVersion.ToString(), notes);
        if (update.Choice != 0) Fail("Cerrar el aviso de actualización no equivale a «Más tarde».");
        SaveDialogScreenshot(update, Shot("aviso-actualizar.png"));
        var save = SaveChangesDialog();
        if (save.Choice != 2) Fail("Cerrar el aviso de guardar no equivale a «Cancelar».");
        SaveDialogScreenshot(save, Shot("aviso-guardar.png"));
        SaveDialogScreenshot(AboutDialog(), Shot("acerca.png"));
    }

    /// <summary>
    /// 0.13.1: cada herramienta revisada se usa como lo haría alguien sin experiencia (clics y arrastres
    /// simulados) y se comprueba el resultado. Trabaja en un documento nuevo.
    /// </summary>
    private void RunToolsSmokeTest(Func<string, string?> shot)
    {
        void Fail(string what) => throw new InvalidOperationException(what);
        void Must(GebeCAD.Core.Commands.ICommand c)
        {
            if (editor.TryExecute(c) is { } error) Fail(error);
        }
        Vec2 S(double x, double y) => Surface.View.WorldToScreen(new Vec2(x, y));
        void Click(Vec2 at, MouseButton b = MouseButton.Left)
        {
            Surface.Simulate(b, true, at);
            Surface.Simulate(b, false, at);
        }
        void DragTo(Vec2 from, Vec2 to)
        {
            Surface.Simulate(MouseButton.Left, true, from);
            Surface.SimulateMove(from + (to - from) * 0.5);
            Surface.SimulateMove(to);
            Surface.Simulate(MouseButton.Left, false, to);
        }
        LineEntity? LineAt(params Vec2[] ends) => editor.Document.Lines.FirstOrDefault(l =>
        {
            var v = editor.Document.LineVertices(l);
            return v.Count == ends.Length && ((v[0].NearlyEquals(ends[0], 0.5) && v[^1].NearlyEquals(ends[^1], 0.5))
                || (v[0].NearlyEquals(ends[^1], 0.5) && v[^1].NearlyEquals(ends[0], 0.5)));
        });

        // Las pruebas anteriores dejan valores escritos (con el pop-up): aquí se prueba el modo ratón.
        foreach (var id in new[] { "line", "rectangle", "parallel", "pointOnLine", "move", "copyLine", "changeLength" })
        {
            if (tools[id].Inputs is not { } inputs) continue;
            for (var i = 0; i < inputs.Values.Length; i++)
                inputs.Values[i] = inputs.ItemsOf(i) is null ? "" : "0";
            for (var i = 0; i < inputs.Options.Length; i++) inputs.Options[i] = id == "move" && i == 1; // «Mover juntos» viene marcada
        }
        var saved = editor.Document;
        editor.Reset(new PatternDocument());
        Must(GebeCAD.Core.Construction.Construct.Rectangle(new Vec2(0, 0), 100, 80));
        Must(GebeCAD.Core.Construction.Construct.Line((null, new Vec2(-200, -150)), (null, new Vec2(250, 200))));
        Surface.FitToDocument();
        UpdateLayout();

        // Línea arrastrando: una sola línea, sin encadenar.
        Execute("line");
        var lines = editor.Document.Lines.Count;
        DragTo(S(150, 0), S(200, 50));
        Click(S(220, -50));
        if (editor.Document.Lines.Count != lines + 1) Fail($"Línea arrastrando: {editor.Document.Lines.Count - lines} líneas nuevas (se esperaba 1).");
        if (LineAt(new Vec2(150, 0), new Vec2(200, 50)) is null) Fail("La línea arrastrada no va de donde se pulsó a donde se soltó.");
        tools["line"].Cancel();

        // Línea que empieza en mitad de otra: esa línea se parte y las dos comparten el punto.
        Must(GebeCAD.Core.Construction.Construct.Line((null, new Vec2(400, -300)), (null, new Vec2(500, -300))));
        var beforeTouch = editor.Document.Lines.Count;
        Execute("line");
        Click(S(450, -300));
        Click(S(450, -380));
        if (editor.Document.Lines.Count != beforeTouch + 2) Fail($"Línea desde mitad de otra: {editor.Document.Lines.Count - beforeTouch} líneas nuevas (se esperaban 2: la nueva y la mitad partida).");
        if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(450, -300)) && editor.Document.Lines.Count(l => l.Uses(p.Id)) == 3))
            Fail("La línea que empieza en mitad de otra no comparte el punto con ella.");
        tools["line"].Cancel();
        editor.Undo.Undo();
        editor.Undo.Undo();
        if (editor.Document.Lines.Count != beforeTouch - 1) Fail("Deshacer no quitó la línea desde mitad de otra de una vez.");

        // Rectángulo con dos esquinas.
        Execute("rectangle");
        lines = editor.Document.Lines.Count;
        Click(S(-150, 0));
        Click(S(-100, 60));
        if (editor.Document.Lines.Count != lines + 4 || LineAt(new Vec2(-150, 0), new Vec2(-100, 0)) is null) Fail("El rectángulo con dos esquinas no se creó bien.");

        // Paralela: dos clics crean una; el tercero no apila otra encima.
        Execute("parallel");
        lines = editor.Document.Lines.Count;
        Click(S(50, 0));
        Click(S(50, -20));
        Click(S(50, -20));
        if (editor.Document.Lines.Count != lines + 1) Fail($"Paralela creó {editor.Document.Lines.Count - lines} líneas (se esperaba 1).");
        if (LineAt(new Vec2(0, -20), new Vec2(100, -20)) is null) Fail("La paralela con el ratón no quedó a 2 cm.");

        // Punto en línea sin valor: donde se hace clic.
        Execute("pointOnLine");
        Click(S(30, 80));
        if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(30, 80), 1.5))) Fail("Punto en línea no puso el punto donde se hizo clic.");

        // Punto en línea con «Número de puntos» = 3 y sin distancia: reparte la línea en 4 partes iguales.
        tools["pointOnLine"].Inputs!.Values[1] = "3";
        Click(S(60, 0));
        foreach (var x in new[] { 25.0, 50.0, 75.0 })
            if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(x, 0), 0.01))) Fail($"3 puntos en línea: falta el de x = {x / 10} cm.");
        tools["pointOnLine"].Inputs!.Values[1] = "";

        // Paralela con 2 copias a 1 cm: quedan a 1 y a 2 cm, en un solo paso de deshacer.
        Execute("parallel");
        tools["parallel"].Inputs!.Values[0] = "1";
        tools["parallel"].Inputs!.Values[1] = "2";
        lines = editor.Document.Lines.Count;
        Click(S(0, 40));
        Click(S(-5, 40));
        if (LineAt(new Vec2(-10, 0), new Vec2(-10, 80)) is null || LineAt(new Vec2(-20, 0), new Vec2(-20, 80)) is null)
            Fail("Paralela con 2 copias no las dejó a 1 y 2 cm.");
        editor.Undo.Undo();
        if (editor.Document.Lines.Count != lines) Fail("Deshacer no quitó las 2 paralelas de una vez.");
        tools["parallel"].Inputs!.Values[0] = "";
        tools["parallel"].Inputs!.Values[1] = "";

        // Línea con longitud y ángulo escritos: 5 cm a 90° desde la horizontal.
        Execute("line");
        tools["line"].Inputs!.Values[0] = "5";
        tools["line"].Inputs!.Values[1] = "90";
        Click(S(300, 0));
        Click(S(330, 10));
        if (LineAt(new Vec2(300, 0), new Vec2(300, 50)) is null) Fail("La línea con ángulo 90° y 5 cm no salió vertical de 5 cm.");
        tools["line"].Inputs!.Values[0] = "";
        tools["line"].Inputs!.Values[1] = "";
        tools["line"].Cancel();

        // Mover punto: clic en el punto y clic en el destino.
        Execute("move");
        Click(S(100, 80));
        Surface.Tool!.OnMouseMove(S(110, 95), Surface.View.ScreenToWorld(S(110, 95)));
        Click(S(110, 95));
        if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(110, 95), 1.5))) Fail("Mover punto no llevó el punto al destino.");

        // Mover punto arrastrándolo: mientras se arrastra, el punto ya está elegido (se ve la vista previa).
        Execute("move");
        Surface.Simulate(MouseButton.Left, true, S(110, 95));
        Surface.SimulateMove(S(115, 100));
        Surface.SimulateMove(S(120, 105));
        if (!guide.StepText.Contains("donde va", StringComparison.Ordinal)) Fail($"Al arrastrar un punto no se ve la vista previa: «{guide.StepText}».");
        Surface.Simulate(MouseButton.Left, false, S(120, 105));
        if (!editor.Document.Points.Any(p => p.Position.NearlyEquals(new Vec2(120, 105), 1.5))) Fail("Mover punto arrastrando no lo dejó donde se soltó.");
        Surface.Simulate(MouseButton.Left, true, S(120, 105));
        Surface.SimulateMove(S(115, 100));
        Surface.SimulateMove(S(110, 95));
        Surface.Simulate(MouseButton.Left, false, S(110, 95));

        // Copiar línea arrastrándola.
        Execute("copyLine");
        lines = editor.Document.Lines.Count;
        DragTo(S(0, 40), S(-30, 40));
        if (editor.Document.Lines.Count != lines + 1 || LineAt(new Vec2(-30, 0), new Vec2(-30, 80)) is null) Fail("Copiar línea arrastrando no dejó la copia donde se soltó.");

        // Cambiar largo con el ratón: el bajo pasa a medir 150 mm.
        Execute("changeLength");
        Click(S(95, 0));
        Click(S(150, 0));
        if (LineAt(new Vec2(0, 0), new Vec2(150, 0)) is null) Fail("Cambiar largo con el ratón no llevó el extremo al clic.");

        // Avisos visibles: Quitar punto sobre un extremo explica qué pasa.
        Execute("removePoint");
        Click(S(0, 0));
        if (string.IsNullOrEmpty(toast.Text)) Fail("El aviso de Quitar punto no se ve.");
        UpdateLayout();
        var guideHeight = GuideHost.ActualHeight;
        Surface.InvalidateVisual();
        UpdateLayout();
        if (shot("aviso-guia.png") is { } alertShot) SaveScreenshot(alertShot);
        Click(S(400, 400));
        UpdateLayout();
        if (Math.Abs(GuideHost.ActualHeight - guideHeight) > 0.5) Fail("La guía cambia de alto al salir o quitarse el aviso.");

        // Medir: clic en una línea dice su largo.
        Execute("measure");
        Click(S(-30, 40));
        if (!MessageText.Text.Contains("Largo de la línea", StringComparison.Ordinal)) Fail($"Medir una línea no dio su largo: «{MessageText.Text}».");

        // Seleccionar un área y borrarla de una vez.
        Execute("select");
        lines = editor.Document.Lines.Count;
        DragTo(S(-40, -10), S(-20, 90));
        if (!editor.HasMultiSelection) Fail("El rectángulo de selección no eligió nada.");

        // Escalado de varios puntos a la vez (0.15.1): sale la tarjeta y la regla se pone en todos de una vez.
        var chosen = editor.SelectedPoints.ToArray();
        if (chosen.Length < 2) Fail($"El rectángulo eligió {chosen.Length} puntos (se esperaban 2).");
        UpdateLayout();
        if (MultiGradeBox.Visibility != System.Windows.Visibility.Visible) Fail("Con varios puntos elegidos no sale «Escalado de N puntos».");
        var gradesBefore = chosen.Select(id => editor.Document.FindPoint(id)!.Grade).ToArray();
        foreach (var (dx, dy) in gradeBoxes)
        {
            dx.Text = Units.Format(5);
            dy.Text = Units.Format(0);
        }
        ApplyGrade();
        if (!chosen.All(id => editor.Document.FindPoint(id)!.Grade is { } g && Math.Abs(g[0].X - 5) < 1e-6))
            Fail("«Aplicar regla» no puso la regla en todos los puntos elegidos.");
        editor.Undo.Undo();
        if (chosen.Where((id, i) => !ReferenceEquals(editor.Document.FindPoint(id)!.Grade, gradesBefore[i])).Any())
            Fail("Deshacer no quitó la regla de todos los puntos de una vez.");
        // Totales desde la base (0.18 #5): escribir +2 cm en cada talla grande y −2 en cada pequeña da saltos de ±2 junto a la base.
        settings.GradeTotals = true;
        RefreshGradePanels(force: true);
        var sizes18 = editor.Document.Sizes;
        if (gradeBoxes.Count != sizes18.Count - 1) Fail($"Con totales salen {gradeBoxes.Count} filas (se esperaban {sizes18.Count - 1}).");
        var rowSizes = Enumerable.Range(0, sizes18.Count).Where(k => k != sizes18.BaseIndex).ToArray();
        for (var i = 0; i < gradeBoxes.Count; i++)
        {
            gradeBoxes[i].Dx.Text = Units.Format(rowSizes[i] < sizes18.BaseIndex ? -20 : 20);
            gradeBoxes[i].Dy.Text = Units.Format(0);
        }
        ApplyGrade();
        var g18 = editor.Document.FindPoint(chosen[0])!.Grade!;
        if (Math.Abs(GebeCAD.Core.Model.Grading.ToTotals(g18, sizes18)[^1].X - 20) > 1e-6) Fail("Con totales, la talla más grande no quedó a +2 cm.");
        editor.Undo.Undo();
        settings.GradeTotals = false;
        // Regla con número (0.18 #7) puesta en los puntos y retocada: sale como talla alterada.
        Must(new GebeCAD.Core.Commands.SaveGradeRuleCommand(new GebeCAD.Core.Model.GradeRule(7, "Prueba", Enumerable.Repeat(new Vec2(10, 0), sizes18.StepCount).ToArray())));
        Must(GebeCAD.Core.Commands.GradeRules.Assign(editor.Document, chosen, 7));
        if (editor.Document.RuleNumberOf(chosen[0]) != 7) Fail("La regla 7 no quedó en el punto.");
        Must(new GebeCAD.Core.Commands.SetGradeCommand(chosen[0], [.. Enumerable.Repeat(new Vec2(10, 0), sizes18.StepCount - 1), new Vec2(15, 0)]));
        if (editor.Document.AlteredSizes(chosen[0]).Count != 1) Fail("El retoque no salió como talla alterada.");
        RefreshGradePanels(force: true);
        editor.Undo.Undo();
        editor.Undo.Undo();
        editor.Undo.Undo();
        editor.TogglePoint(chosen[0]);
        if (editor.SelectedPoints.Contains(chosen[0])) Fail("Ctrl+clic no quitó el punto de lo elegido.");
        editor.TogglePoint(chosen[0]);
        if (!editor.SelectedPoints.Contains(chosen[0])) Fail("Ctrl+clic no volvió a sumar el punto.");

        Delete_Executed(this, null!);
        if (editor.Document.Lines.Count != lines - 1 || LineAt(new Vec2(-30, 0), new Vec2(-30, 80)) is not null) Fail("Supr no borró lo elegido con el rectángulo.");
        editor.Undo.Undo();
        if (editor.Document.Lines.Count != lines) Fail("Deshacer no devolvió lo borrado.");

        // Colocar piezas (0.14): mover arrastrando, invertir y realinear hilo.
        lines = editor.Document.Lines.Count;
        var pieceCmd = new GebeCAD.Core.Commands.CreatePieceCommand(editor.Document.Lines
            .Where(l => editor.Document.LineVertices(l).All(p => p.X >= -150 - 1e-6 && p.X <= -100 + 1e-6 && p.Y >= -1e-6 && p.Y <= 60 + 1e-6))
            .Select(l => l.Id).ToArray(), "Prueba");
        Must(pieceCmd);
        Execute("movePiece");
        DragTo(S(-125, 30), S(-125, -70));
        var placed = editor.Document.FindPiece(pieceCmd.CreatedId)!;
        if (editor.Document.PieceSewLine(placed).Max(p => p.Y) > -40 + 1e-6) Fail("Mover pieza arrastrando no la dejó donde se soltó.");
        if (editor.Document.Lines.Count != lines) Fail("Mover una pieza que no comparte nada no debe copiar líneas.");
        Execute("flipPiece");
        Click(S(-125, -70));
        Execute("alignGrain");
        Must(new GebeCAD.Core.Commands.SetGrainCommand(placed.Id, new Vec2(-140, -95), new Vec2(-110, -50)));
        Click(S(-125, -70));
        placed = editor.Document.FindPiece(pieceCmd.CreatedId)!;
        if (Math.Abs(placed.GrainStart.Y - placed.GrainEnd.Y) > 1e-6) Fail($"Realinear hilo no lo dejó horizontal (0.27: por defecto): {MessageText.Text}");
        Surface.FitToDocument();
        UpdateLayout();
        if (shot("colocar.png") is { } placeShot) SaveScreenshot(placeShot);

        editor.Reset(saved);
        Surface.FitToDocument();
        Execute("select");
    }
}
