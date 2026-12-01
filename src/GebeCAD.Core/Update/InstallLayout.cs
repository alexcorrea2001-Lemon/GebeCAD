namespace GebeCAD.Core.Update;

/// <summary>
/// Carpeta de instalación:
/// <code>
/// GebeCAD.exe              lanzador
/// current.txt              versión activa
/// previous.txt             versión anterior (para volver atrás)
/// versions/&lt;x.y.z&gt;/GebeCAD.App.exe
/// </code>
/// </summary>
public sealed class InstallLayout(string root)
{
    public const string AppExeName = "GebeCAD.App.exe";

    public string Root { get; } = Path.GetFullPath(root);
    public string CurrentFile => Path.Combine(Root, "current.txt");
    public string PreviousFile => Path.Combine(Root, "previous.txt");
    public string VersionsDir => Path.Combine(Root, "versions");

    public string VersionDir(AppVersion v) => Path.Combine(VersionsDir, v.ToString());
    public string AppExe(AppVersion v) => Path.Combine(VersionDir(v), AppExeName);

    public AppVersion? ReadCurrent() => ReadVersion(CurrentFile);
    public AppVersion? ReadPrevious() => ReadVersion(PreviousFile);

    /// <summary>Si la app corre desde versions/&lt;v&gt;/ de una instalación, devuelve esa instalación.</summary>
    public static InstallLayout? FromAppDirectory(string appDirectory)
    {
        var dir = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory)));
        if (dir.Parent is not { Name: "versions" } versions || versions.Parent is null) return null;
        var layout = new InstallLayout(versions.Parent.FullName);
        return File.Exists(layout.CurrentFile) ? layout : null;
    }

    private static AppVersion? ReadVersion(string file)
    {
        try
        {
            return File.Exists(file) && AppVersion.TryParse(File.ReadAllText(file), out var v) ? v : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
