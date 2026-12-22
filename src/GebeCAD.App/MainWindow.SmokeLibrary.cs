using System.IO;
using GebeCAD.Core.Commands;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la 0.39: «Mis patrones» con una carpeta de verdad: buscar, crear carpeta, traer piezas, abrir y una carpeta que no está.</summary>
public partial class MainWindow
{
    private void RunLibrarySmokeTest(Func<string, string?> shot)
    {
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"Mis patrones: {what} {MessageText.Text}");
        }
        void Settle(LibraryWindow window)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            do Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            while (window.IsBusy && clock.Elapsed.TotalSeconds < 20);
            Expect(!window.IsBusy, "no termina de leer.");
        }
        LibraryWindow Opened()
        {
            var window = NewLibraryWindow();
            window.Show();
            Settle(window);
            return window;
        }
        void Picture(LibraryWindow window, string name)
        {
            if (shot(name) is { } path) SaveWindowImage(window, path);
        }

        var (saved, savedPath, savedFolder) = (editor.Document, filePath, settings.PatternFolder);
        var root = Path.Combine(Path.GetTempPath(), "gebecad-humo-patrones");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        try
        {
            foreach (var (folder, name, reference, description, categories) in new[]
                     {
                         ("Verano 2027/Lola", "Blusa lino", "313", "Blusa con tapeta", new[] { "DELANTERO", "ESPALDA" }),
                         ("Verano 2027/Lola", "Vestido Nora", "320", "Vestido entallado", ["DELANTERO", "ESPALDA"]),
                         ("Verano 2027/Taller Pérez", "Camisa rayas", "118", "", ["CUERPO", "MANGA"]),
                         ("Invierno 2026/Lola", "Abrigo sastre", "207", "Abrigo largo", ["CUERPO", "MANGA"]),
                         ("", "Prueba", "", "", ["", ""]),
                     })
            {
                var doc = ReviewPattern();
                var undo = new UndoStack(doc);
                undo.Execute(new SetModelCommand(GarmentModel.Empty with { Reference = reference, Description = description }));
                undo.Execute(new ApplyEditCommand("x", d =>
                {
                    var b = new EditBatch();
                    for (var i = 0; i < 2; i++) b.PieceInfos[d.Pieces[i].Id] = new PieceInfo(categories[i], categories[i] == "MANGA" ? "Con vuelta" : "");
                    return b;
                }));
                var path = Path.Combine([root, .. folder.Split('/', StringSplitOptions.RemoveEmptyEntries)]);
                Directory.CreateDirectory(path);
                GbcSerializer.Save(doc, Path.Combine(path, name + ".gbc"));
            }
            File.WriteAllText(Path.Combine(root, "Roto.gbc"), "{");

            // Sin carpeta elegida, la pregunta.
            settings.PatternFolder = null;
            var window = Opened();
            Picture(window, "patrones-inicio.png");
            window.Close();

            settings.PatternFolder = root;
            window = Opened();
            Expect(window.Listed.Length == 6 && window.FolderList.Length == 6, $"salen {window.Listed.Length} proyectos y {window.FolderList.Length} carpetas.");
            window.PickFile("Blusa lino");
            Settle(window);
            Picture(window, "patrones.png");
            window.SetView(list: true, save: false);
            Settle(window);
            Expect(window.Listed.Length == 6 && window.ChosenFile?.Name == "Blusa lino", "al verlos como lista se pierde el elegido.");
            Picture(window, "patrones-lista.png");
            window.SetView(list: false, save: false);
            Settle(window);
            window.Type("manga vuelta");
            Expect(window.Listed.SequenceEqual(["Abrigo sastre", "Camisa rayas"]), "la búsqueda no encuentra las mangas.");
            window.PickFolder("Verano 2027");
            Expect(window.Listed.SequenceEqual(["Camisa rayas"]), "no busca solo en la carpeta elegida.");
            window.PickFile("Camisa rayas");
            Settle(window);
            Expect(window.MarkedCount == 1, "la pieza que coincide no sale marcada.");
            Picture(window, "patrones-buscar.png");
            window.NewFolder("Marca nueva");
            Settle(window);
            Expect(Directory.Exists(Path.Combine(root, "Verano 2027", "Marca nueva")) && window.FolderList.Contains("Verano 2027/Marca nueva"), "no creó la carpeta. " + window.Says);
            window.NewFolder("..");
            Expect(window.Says.Contains("punto", StringComparison.Ordinal), "dejó crear una carpeta con mal nombre.");

            // Traer la pieza, con el nombre del modelo delante, a un proyecto con otras tallas.
            window.PickFolder("");
            window.PickFile("Camisa rayas");
            Settle(window);
            editor.Reset(new PatternDocument(new SizeTable(["38", "40", "42"], 1)));
            window.Bring(withModel: true);
            Follow(window);
            Expect(editor.Document.Pieces.Count == 1 && editor.Document.Pieces[0].Name == "118 Espalda", "no trajo la pieza.");
            GbcSerializer.Deserialize(GbcSerializer.Serialize(editor.Document));

            // En oscuro también se tiene que leer.
            Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Dark);
            window = Opened();
            window.Type("manga");
            Settle(window);
            window.PickFile("Camisa rayas");
            Settle(window);
            Picture(window, "patrones-oscuro.png");
            window.Close();
            Chrome.ThemeManager.Apply(GebeCAD.Core.Ui.AppTheme.Light);

            // Una carpeta que ya no está no da error: lo dice y deja elegir otra.
            settings.PatternFolder = Path.Combine(root, "no está");
            window = Opened();
            Expect(window.Listed.Length == 0, "enseña proyectos de una carpeta que no está.");
            window.Close();
        }
        finally
        {
            settings.PatternFolder = savedFolder;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
        editor.Reset(saved);
        filePath = savedPath;
        Surface.FitToDocument();
        UpdateLayout();
    }
}
