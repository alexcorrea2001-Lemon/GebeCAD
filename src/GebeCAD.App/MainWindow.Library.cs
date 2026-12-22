using System.IO;
using Microsoft.Win32;

namespace GebeCAD.App;

/// <summary>«Mis patrones» (0.39): abrir un proyecto de la carpeta de patrones, traer piezas suyas o guardar en ella el de ahora.</summary>
public partial class MainWindow
{
    /// <summary>Carpeta donde se abren «Abrir» y «Guardar como» si el proyecto todavía no está guardado; "" si no hay.</summary>
    private string PatternFolder => settings.PatternFolder is { } folder && Directory.Exists(folder) ? folder : "";

    private LibraryWindow NewLibraryWindow() => new(() => settings.PatternFolder, path =>
    {
        settings.PatternFolder = path;
        if (!smokeTest) settings.Save();
    }, settings.LibraryAsList, list =>
    {
        settings.LibraryAsList = list;
        if (!smokeTest) settings.Save();
    }) { Owner = this };

    private void OpenLibrary()
    {
        var window = NewLibraryWindow();
        window.ShowDialog();
        Follow(window);
    }

    /// <summary>Hace lo que se ha pedido al cerrar la ventana.</summary>
    private void Follow(LibraryWindow window)
    {
        switch (window.Choice)
        {
            case LibraryChoice.Open when window.ChosenFile is { } file:
                if (ConfirmDiscardChanges()) OpenFile(file.Path);
                break;
            case LibraryChoice.Bring when window.ChosenPieces is { } pieces:
                if (markerMode) LeaveMarkerMode();
                PastePiecesText(pieces);
                break;
            case LibraryChoice.SaveHere when window.ChosenFolder is { } folder:
                SaveIn(folder);
                break;
        }
    }

    private void SaveIn(string folder)
    {
        var reference = editor.Document.Model.Reference;
        var dialog = new SaveFileDialog
        {
            Filter = FileFilter,
            DefaultExt = ".gbc",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = folder,
            FileName = filePath is not null ? Path.GetFileName(filePath) : SafeName(reference.Length > 0 ? reference : "Modelo") + ".gbc",
        };
        if (dialog.ShowDialog(this) == true && SaveTo(dialog.FileName)) ShowResult($"Guardado en «{Path.GetDirectoryName(dialog.FileName)}».");
    }
}
