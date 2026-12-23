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
        Expect(markerBar.Fits && markerBar.Named >= 3, $"la barra no cabe, o solo se leen los nombres de {markerBar.Named} grupos.");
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
            var (min, max) = MarkerGeometry.BoxOf(editor.Document, [p]);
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

        // En oscuro y con la ventana estrecha.
        ShowMarkerOf("Principal");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
        Picture("marcada-oscuro.png");
        Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);
        Width = MinWidth;
        Settle();
        Expect(markerBar.Fits, "con la ventana estrecha la barra no cabe.");
        Picture("marcada-estrecha.png");
        Width = width;
        PatternModeButton.IsChecked = true;
        Settle();
        Expect(ReferenceEquals(RibbonBodyHost.Content, ribbon.Body), "al volver al patrón no sale su menú.");
        MarkerArea.AutoBump = savedBump;
        editor.Reset(saved);
    }
}
