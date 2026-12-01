using System.Diagnostics;
using System.Runtime.InteropServices;
using GebeCAD.Core.Update;

namespace GebeCAD.Launcher;

/// <summary>
/// GebeCAD.exe: abre la versión activa (current.txt). Si se mantiene pulsada Mayús al abrirlo,
/// o si la versión activa falta, abre la anterior (previous.txt).
/// </summary>
internal static partial class Program
{
    private const int VK_SHIFT = 0x10;
    private const uint MB_ICONERROR = 0x10;

    [STAThread]
    private static int Main(string[] args)
    {
        var layout = new InstallLayout(AppContext.BaseDirectory);
        var wantPrevious = OperatingSystem.IsWindows() && (GetKeyState(VK_SHIFT) & 0x8000) != 0;

        var exe = Pick(layout, wantPrevious);
        if (exe is null)
        {
            Error("No se encuentra el programa GEBECAD en esta carpeta.\n\nDescarga de nuevo el .zip oficial desde GitHub y descomprímelo completo.");
            return 1;
        }

        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
            foreach (var a in args) start.ArgumentList.Add(a);
            Process.Start(start);
            return 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            Error($"No se ha podido abrir GEBECAD.\n\n{ex.Message}");
            return 1;
        }
    }

    private static string? Pick(InstallLayout layout, bool wantPrevious)
    {
        var current = layout.ReadCurrent();
        var previous = layout.ReadPrevious();
        AppVersion?[] order = wantPrevious ? [previous, current] : [current, previous];
        foreach (var v in order)
            if (v is { } version && File.Exists(layout.AppExe(version))) return layout.AppExe(version);
        return null;
    }

    private static void Error(string message)
    {
        if (OperatingSystem.IsWindows()) MessageBoxW(IntPtr.Zero, message, "GEBECAD", MB_ICONERROR);
        else Console.Error.WriteLine(message);
    }

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int virtualKey);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
