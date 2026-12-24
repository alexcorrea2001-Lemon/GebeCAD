using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.App;

public partial class MainWindow
{
    /// <summary>
    /// 0.42: la marcada con su barra. Dos tejidos, bajar prendas, arrimar con el teclado numérico, girar con límites, unir, zona mala, copiar otra
    /// marcada, ventana estrecha y modo oscuro.
    /// </summary>
    private void RunMarkerPlacingSmokeTest(Func<string, string?> shot)
    {
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Marcada: " + what);
        }
        void Settle()
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            UpdateLayout();
        }
        void Picture(string name)
        {
            Settle();
            toast.Hide();
            Settle();
            if (shot(name) is { } path) SaveScreenshot(path);
        }
        void Must(GebeCAD.Core.Commands.ICommand command)
        {
            if (editor.TryExecute(command) is { } error) Expect(false, error);
        }
        Marker Now() => editor.Document.Marker;
        int Pending() => MarkerGeometry.Unplaced(editor.Document, Now()).Count;
        int Wrong() => MarkerGeometry.Issues(editor.Document, Now()).Count;

        var (saved, width, savedBump) = (editor.Document, Width, MarkerArea.AutoBump);
        editor.Reset(ReviewPattern());
        foreach (var (x, y, w, h, name) in new[] { (900.0, 0.0, 200.0, 380.0, "Forro delantero"), (1200, 0, 420, 60, "Cinturilla") })
        {
            var rect = Construct.Rectangle(new Vec2(x, y), w, h);
            Must(rect);
            Must(new CreatePieceCommand(rect.CreatedLineIds, name));
        }
        var ids = editor.Document.Pieces.ToDictionary(p => p.Name, p => p.Id);
        Must(new SetModelCommand(new GarmentModel("313", "Blusa con tapeta", [new Fabric("Principal", 1400), new Fabric("Forro", 1200)], new Dictionary<int, PieceCut>
        {
            [ids["Delantero"]] = new("Principal", 2, true, null), [ids["Espalda"]] = new("Principal", 2, true, null),
            [ids["Cinturilla"]] = new("Principal", 1, false, null), [ids["Forro delantero"]] = new("Forro", 2, true, null),
        }, [])));
        MarkerModeButton.IsChecked = true;
        Settle();
        Expect(ReferenceEquals(RibbonBodyHost.Content, markerBar.Body), "arriba sigue el menú de dibujar.");
        Expect(markerBar.Fabrics.SequenceEqual(["Principal", "Forro"]), "no hay una pestaña por tejido.");
        foreach (var tab in GebeCAD.Core.Ui.MarkerLayout.Tabs)
        {
            markerBar.SelectedTab = tab.Name;
            Settle();
            Expect(markerBar.Fits && markerBar.AllNamed, $"en la barra, {markerBar.Room}, y {(markerBar.AllNamed ? "se leen todos los nombres" : "hay nombres que no se leen")}.");
        }
        markerBar.SelectedTab = "Colocar";
        Settle();
        MarkerBars(shot);
        Must(new SetMarkerCommand(Now() with { SizeQuantities = [0, 1, 1, 1, 0] }, "Prendas"));
        Expect(Pending() == 15, $"se piden {Pending()} piezas y son 15.");
        Picture("marcada-bandeja.png");

        Execute("mkGarment");
        Expect(Pending() == 10 && Wrong() == 0, "no se bajó una prenda, o se montan sus piezas.");
        Execute("mkAllDown");
        Expect(Pending() == 0 && Wrong() == 0, "no se bajaron todas, o se montan.");
        var before = MarkerGeometry.Length(editor.Document, Now());
        MarkerArea.SelectAll();
        Expect(MarkerArea.PressKey(Key.NumPad1, ModifierKeys.None), "la tecla 1 no hace nada.");
        var after = MarkerGeometry.Length(editor.Document, Now());
        Expect(after < before && Wrong() == 0, $"al arrimar todo pasa de {before:0} a {after:0} con {Wrong()} en rojo.");
        MarkerArea.FitToFabric();
        Picture("marcada-arrimada.png");

        // Límites: girar 90° no se puede hasta que se enciende «Saltar los límites».
        MarkerArea.Choose([Now().Placements[0].Instance], add: false);
        Execute("mkLeft90");
        Expect(Now().Placements[0].TiltDeg == 0, "giró 90° una tela que no lo permite.");
        Execute("mkOverride");
        Execute("mkLeft90");
        Expect(Now().Placements[0].TiltDeg == 90 && Wrong() > 0, "con «Saltar los límites» no giró, o no lo señala.");
        editor.Undo.Undo();
        Execute("mkOverride");

        // Elegir con un rectángulo, unir y mover como una sola.
        MarkerArea.Choose([], add: false);
        MarkerArea.ChooseInside(new Vec2(-10, -10), new Vec2(100000, Now().FabricWidthMm + 10));
        Expect(MarkerArea.Selected.Count == 15, "el rectángulo no elige todas.");
        MarkerArea.Choose([Now().Placements[^1].Instance, Now().Placements[^2].Instance], add: false);
        Execute("mkGroup");
        MarkerArea.Choose([Now().Placements[^1].Instance], add: false);
        Expect(MarkerArea.Selected.Count == 2, "las unidas no se eligen juntas.");
        var at = Now().Placements[^2].Offset;
        MarkerArea.PressKey(Key.Right, ModifierKeys.Shift);
        Expect(Math.Abs(Now().Placements[^2].Offset.X - at.X - 10 * MarkerArea.StepMm) < 0.01, "la flecha no mueve a las dos.");

        // Con el ratón: arrastrar una pieza suelta, y elegir varias con un rectángulo.
        Point Screen(double x, double y)
        {
            var p = MarkerArea.View.WorldToScreen(new Vec2(x, y));
            return new Point(p.X, p.Y);
        }
        MarkerArea.AutoBump = false;
        var loose = Now().Placements[0];
        var middle = Middle(loose);
        MarkerArea.Press(Screen(middle.X, middle.Y), add: false);
        MarkerArea.Release();
        Expect(MarkerArea.Selected.SequenceEqual([0]) && Now().Placements[0] == loose, "un clic no elige la pieza, o la mueve.");
        MarkerArea.Press(Screen(middle.X, middle.Y), add: false);
        MarkerArea.Drag(Screen(middle.X + 1000, middle.Y));
        MarkerArea.Drag(Screen(middle.X + 3000, middle.Y + 100));
        Expect(MarkerArea.IsHolding, "al arrastrar no se lleva la pieza.");
        MarkerArea.Release();
        Expect(!MarkerArea.IsHolding && Now().Placements[0].Offset.DistanceTo(loose.Offset + new Vec2(3000, 100)) < 0.5, "la pieza no quedó donde se soltó.");
        editor.Undo.Undo();
        MarkerArea.Press(Screen(-60, -60), add: false);
        MarkerArea.Drag(Screen(5000, Now().FabricWidthMm + 60));
        MarkerArea.Release();
        Expect(MarkerArea.Selected.Count == 15, $"con el rectángulo se eligen {MarkerArea.Selected.Count} y son 15.");
        MarkerArea.AutoBump = true;
        Vec2 Middle(Placement p)
        {
            var (min, max) = MarkerGeometry.BoxOf(editor.Document, Now(), [p]);
            return (min + max) * 0.5;
        }

        // Zona mala: se ve, se escribe y las piezas la respetan.
        Execute("mkFlaw");
        Expect(MarkerArea.DrawingFlaw, "no se puede marcar una zona mala.");
        var end = MarkerGeometry.Length(editor.Document, Now());
        MarkerArea.AddFlaw(new Vec2(end + 60, 300), new Vec2(end + 260, 700));
        MarkerArea.FitToFabric();
        Picture("marcada-zona.png");
        MarkerArea.AddFlaw(new Vec2(100, 100), new Vec2(200, 200));
        Expect(Wrong() > 0, "una pieza encima de una zona mala no sale en rojo.");
        editor.Undo.Undo();

        // El forro tiene la suya, y copiar otra marcada la hace de una vez.
        ShowMarkerOf("Forro");
        Settle();
        Expect(Now().Fabric == "Forro" && Pending() == 6 && Now().FabricWidthMm == 1200, "el forro no tiene su marcada.");
        Execute("mkAllDown");
        MarkerArea.SelectAll();
        MarkerArea.Slide(-1, -1);
        Expect(editor.Document.MarkerOf("Principal").Placements.Count == 15, "al hacer la del forro se perdió la otra.");
        MarkerArea.FitToFabric();
        Picture("marcada-forro.png");
        var other = GbcSerializer.Deserialize(GbcSerializer.Serialize(editor.Document));
        Execute("mkClear");
        Expect(Now().Placements.Count == 0, "no se vació la tela.");
        var copy = NewCopyMarkerWindow();
        copy.ShowActivated = false;
        copy.Show();
        Expect(copy.AddFrom(other, "Blusa del año pasado") == 2, "no salen las marcadas del otro patrón.");
        copy.UpdateLayout();
        if (shot("marcada-copiar.png") is { } c) SaveWindowImage(copy, c);
        copy.Accept();
        Expect(copy.Result is { Marker.Fabric: "Forro" }, "no se eligió la marcada del forro.");
        CopyFrom(copy.Result!);
        Expect(Pending() == 0 && Wrong() == 0, "la copia no quedó igual.");

        // 0.43: alinear, las de la derecha y partir.
        MarkerArea.Choose([Now().Placements[0].Instance], add: false);
        MarkerArea.Choose([Now().Placements[1].Instance], add: true);
        Execute("mkAlignTop");
        var tops = Now().Placements.Take(2).Select(p => MarkerGeometry.BoxOf(editor.Document, Now(), [p]).Max.Y).ToArray();
        Expect(Math.Abs(tops[0] - tops[1]) < 0.01, "no alinea por arriba.");
        editor.Undo.Undo();
        MarkerArea.Choose([Now().Placements[0].Instance], add: false);
        Execute("mkRightOf");
        Expect(MarkerArea.Selected.Count > 0 && !MarkerArea.Selected.Contains(0), "no elige las de la derecha.");
        MarkerArea.Choose([Now().Placements[0].Instance], add: false);
        var splitter = NewSplitWindow()!;
        splitter.ShowActivated = false;
        splitter.Show();
        splitter.Type("nada", "1");
        Expect(splitter.Says.Length > 0 && !splitter.Apply(), "deja partir sin decir por dónde.");
        splitter.Type("40 %", "1");
        splitter.UpdateLayout();
        if (shot("marcada-partir.png") is { } sp) SaveWindowImage(splitter, sp);
        Expect(splitter.Apply(), "no partió la pieza. " + splitter.Says);
        splitter.Close();
        Expect(Now().Placements.Count == 7 && Now().Splits.Count == 1 && Pending() == 0, "al partir no salen dos partes.");
        MarkerArea.FitToFabric();
        Picture("marcada-partida.png");
        Execute("mkJoin");
        Expect(Now().Placements.Count == 6 && Now().Splits.Count == 0 && Pending() == 0, "al juntar no vuelve a estar entera.");
        Execute("mkRepeat");
        Expect(Now().Placements.Count == 12 && Pending() == 0, "no repitió la marcada.");
        editor.Undo.Undo();

        // Tela y permisos: enfrentada, con rayas que casan y permisos por pieza.
        ShowMarkerOf("Principal");
        var level = Construct.Rectangle(new Vec2(-400, 0), 10, 10);
        Must(level);
        var frontPiece = editor.Document.FindPiece(ids["Delantero"])!;
        var inner = frontPiece.Internals[0].LineId;
        Must(new SetOrderCommand(ProductionOrder.CreateDefault(editor.Document) with { Match = MatchKind.Stripes, MatchLines = [new MatchLine(ids["Delantero"], frontPiece.Edges[^1].LineId)] }));
        Expect(inner > 0, "el delantero no tiene línea de dentro.");
        var cloth = NewFabricWindow();
        cloth.ShowActivated = false;
        cloth.Show();
        cloth.Use(FabricSpread.FaceToFace, Bundling.AlternateGarments, "cuatro", "8");
        Expect(cloth.Says.Contains("número") && !cloth.Apply(), "deja guardar una raya que no es un número.");
        cloth.Use(FabricSpread.FaceToFace, Bundling.AlternateGarments, "6", "8");
        cloth.Pieces[0].Gap.Text = "0,5";
        cloth.Pieces[0].Flip.SelectedIndex = 2;
        cloth.UpdateLayout();
        if (shot("marcada-tela.png") is { } fb) SaveWindowImage(cloth, fb);
        Expect(cloth.Count.Contains("salen dos"), "no cuenta las dos hojas: " + cloth.Count);
        Expect(cloth.Apply(), "no guardó la tela. " + cloth.Says);
        cloth.Close();
        Expect(Now().Options is { Spread: FabricSpread.FaceToFace, Pattern.PlaidMm: 80 } && Now().Limits.Count == 1 && Now().Placements.Count < 15 && Pending() == 0, "la tela no quedó como se eligió.");
        Execute("mkClear");
        Execute("mkAllDown");
        MarkerArea.SelectAll();
        MarkerArea.PressKey(Key.NumPad1, ModifierKeys.None);
        MarkerArea.PressKey(Key.NumPad4, ModifierKeys.None);
        Expect(Wrong() == 0, "arrimadas, no casan: " + string.Join("; ", MarkerGeometry.Issues(editor.Document, Now()).Values.Distinct()));
        MarkerArea.FitToFabric();
        Picture("marcada-rayas.png");
        Execute("mkOnlyMarks");
        Expect(MarkerArea.OnlyMarks, "no enseña solo el casado.");
        Picture("marcada-solo-casado.png");
        Execute("mkOnlyMarks");

        // 0.44: se coloca sola, con las rayas y los permisos puestos, y se compacta.
        var alone = NewAutoWindow();
        alone.ShowActivated = false;
        alone.Show();
        void Search(double seconds)
        {
            alone.Use(TimeSpan.FromSeconds(seconds), keepPlaced: false);
            _ = alone.Run();
            var limit = DateTime.UtcNow.AddSeconds(90);
            while (alone.Working && DateTime.UtcNow < limit)
            {
                System.Threading.Thread.Sleep(15);
                Settle();
            }
            Expect(!alone.Working && alone.Best is not null, "la colocación automática no acaba. " + alone.Says);
            alone.UpdateLayout();
        }
        Search(4);
        Expect(MarkerGeometry.Issues(editor.Document, alone.Best!).Count == 0 && MarkerGeometry.Unplaced(editor.Document, alone.Best!).Count == 0, "sola deja piezas en rojo o sin colocar.");
        if (shot("marcada-sola-ventana.png") is { } al) SaveWindowImage(alone, al);
        alone.Accept();
        Expect(Now() == alone.Best && Wrong() == 0, "la marcada no quedó como la que se veía. " + alone.Says);
        Picture("marcada-sola.png");
        Execute("mkRepeat");
        var longBefore = MarkerGeometry.Length(editor.Document, Now());
        Execute("mkCompact");
        Expect(MarkerGeometry.Length(editor.Document, Now()) <= longBefore + 0.01 && Wrong() == 0, "al compactar se alarga o se estropea.");
        // Compactar es otro paso solo si ha apretado algo: se deshace hasta antes de repetir.
        while (Now().Placements.Count > alone.Best!.Placements.Count) editor.Undo.Undo();
        // Tela doblada, con un canesú dibujado por la mitad y puesto en el doblez.
        var half = Construct.Rectangle(new Vec2(1800, 0), 260, 90);
        Must(half);
        Must(PieceEdits.CreateTrace(editor.Document, half.CreatedLineIds, [], half.CreatedLineIds[0], 10, "Canesú", mirrored: true));
        var yoke = editor.Document.Pieces[^1].Id;
        Must(new SetModelCommand(editor.Document.Model with { Cuts = new Dictionary<int, PieceCut>(editor.Document.Model.Cuts) { [yoke] = new("Principal", 1, false, null) } }));
        cloth = NewFabricWindow();
        cloth.Use(FabricSpread.Folded, Bundling.SameWay, "", "");
        Expect(cloth.Apply(), "no guardó la tela doblada. " + cloth.Says);
        Execute("mkClear");
        Execute("mkAllDown");
        MarkerArea.Choose([.. Now().Placements.Select(p => p.Instance).Where(i => i.PieceId == yoke)], add: false);
        MarkerArea.PressKey(Key.D, ModifierKeys.None);
        Expect(Now().Placements.Count(p => p.Folded) == Now().Placements.Count(p => p.Instance.PieceId == yoke) && Now().Placements.Any(p => p.Folded), "el canesú no se puso en el doblez. " + MessageText.Text);
        Expect(Wrong() == 0, "en el doblez se montan: " + string.Join("; ", MarkerGeometry.Issues(editor.Document, Now()).Values.Distinct()));
        MarkerArea.FitToFabric();
        Picture("marcada-doblez.png");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        alone = NewAutoWindow();
        alone.ShowActivated = false;
        alone.Show();
        Search(3);
        Expect(alone.Best!.Placements.Count(p => p.Folded) == 3 && MarkerGeometry.Issues(editor.Document, alone.Best).Count == 0, $"las del doblez no siguen en él: {alone.Best.Placements.Count(p => p.Folded)} dobladas; {string.Join("; ", MarkerGeometry.Issues(editor.Document, alone.Best).Select(i => $"{alone.Best.Placements[i.Key]}: {i.Value}"))}.");
        if (shot("marcada-sola-oscuro.png") is { } ad) SaveWindowImage(alone, ad);
        alone.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        cloth = NewFabricWindow();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        cloth.ShowActivated = false;
        cloth.Show();
        cloth.Use(FabricSpread.Folded, Bundling.SameWay, "", "");
        cloth.UpdateLayout();
        if (shot("marcada-tela-oscuro.png") is { } fd) SaveWindowImage(cloth, fd);
        cloth.Close();
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);

        // En oscuro y con la ventana estrecha.
        ShowMarkerOf("Principal");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        Picture("marcada-oscuro.png");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        Width = MinWidth;
        Settle();
        foreach (var tab in GebeCAD.Core.Ui.MarkerLayout.Tabs)
        {
            markerBar.SelectedTab = tab.Name;
            Settle();
            Expect(markerBar.Fits && markerBar.AllNamed, $"con la ventana estrecha, {markerBar.Room}, y {(markerBar.AllNamed ? "se leen todos los nombres" : "hay nombres que no se leen")}.");
        }
        markerBar.SelectedTab = "Colocar";
        Picture("marcada-estrecha.png");
        Width = width;
        PatternModeButton.IsChecked = true;
        Settle();
        Expect(ReferenceEquals(RibbonBodyHost.Content, ribbon.Body), "al volver al patrón no sale su menú.");
        MarkerArea.AutoBump = savedBump;
        editor.Reset(saved);
    }
}
