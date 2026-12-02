using System.IO;

namespace GebeCAD.App;

/// <summary>Prueba de humo de la interfaz nueva (cinta, barra rápida, buscador, pop-up).</summary>
public partial class MainWindow
{
    internal void RunUiSmokeTest(string? shots)
    {
        string? Shot(string name) => shots is null ? null : Path.Combine(shots, name);

        // Teclas del catálogo: M es Rectángulo y X es Mover (como en AccuMark).
        Execute("select");
        if (!LetterKeys.TryGetValue(System.Windows.Input.Key.M, out var m) || m != "rectangle")
            throw new InvalidOperationException("La tecla M no es Rectángulo.");
        if (!LetterKeys.TryGetValue(System.Windows.Input.Key.X, out var x) || x != "move")
            throw new InvalidOperationException("La tecla X no es Mover.");
        if (LetterKeys.ContainsKey(System.Windows.Input.Key.R))
            throw new InvalidOperationException("La tecla R no debe tener herramienta en el patrón.");

        SaveDialogScreenshot(new ShortcutsWindow { Owner = this }, Shot("atajos.png"));
        Execute("select");
    }
}
