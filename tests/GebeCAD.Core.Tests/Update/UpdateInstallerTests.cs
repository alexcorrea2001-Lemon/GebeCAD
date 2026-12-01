using System.IO.Compression;
using GebeCAD.Core.Update;

namespace GebeCAD.Core.Tests.Update;

public sealed class UpdateInstallerTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("gebecad-root").FullName;
    private readonly string zipDir = Directory.CreateTempSubdirectory("gebecad-zip").FullName;
    private readonly InstallLayout layout;

    public UpdateInstallerTests()
    {
        layout = new InstallLayout(root);
        Directory.CreateDirectory(Path.Combine(root, "versions", "0.1.0"));
        File.WriteAllText(Path.Combine(root, "versions", "0.1.0", "GebeCAD.App.exe"), "old");
        File.WriteAllText(layout.CurrentFile, "0.1.0");
    }

    public void Dispose()
    {
        Directory.Delete(root, true);
        Directory.Delete(zipDir, true);
    }

    private string Zip(params (string name, string content)[] entries)
    {
        var path = Path.Combine(zipDir, Guid.NewGuid() + ".zip");
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            using var w = new StreamWriter(z.CreateEntry(name).Open());
            w.Write(content);
        }
        return path;
    }

    private string GoodZip(string v) => Zip(
        ("GebeCAD.exe", "launcher"),
        ("current.txt", v),
        ($"versions/{v}/GebeCAD.App.exe", "new"),
        ($"versions/{v}/sub/data.txt", "data"));

    [Fact]
    public void Install_SwitchesCurrent_KeepsPrevious()
    {
        UpdateInstaller.Install(layout, GoodZip("0.2.0"), new AppVersion(0, 2, 0));
        Assert.Equal(new AppVersion(0, 2, 0), layout.ReadCurrent());
        Assert.Equal(new AppVersion(0, 1, 0), layout.ReadPrevious());
        Assert.Equal("new", File.ReadAllText(layout.AppExe(new AppVersion(0, 2, 0))));
        Assert.True(File.Exists(Path.Combine(layout.VersionDir(new AppVersion(0, 2, 0)), "sub", "data.txt")));
        Assert.Equal("old", File.ReadAllText(layout.AppExe(new AppVersion(0, 1, 0))));
        Assert.False(File.Exists(Path.Combine(root, "GebeCAD.exe")), "el lanzador no se actualiza");
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, 9)]
    public void Install_OlderOrSame_Throws(int a, int b, int c)
    {
        var v = new AppVersion(a, b, c);
        Assert.Throws<InvalidOperationException>(() => UpdateInstaller.Install(layout, GoodZip(v.ToString()), v));
        Assert.Equal(new AppVersion(0, 1, 0), layout.ReadCurrent());
    }

    [Fact]
    public void Extract_RejectsPathTraversal()
    {
        var zip = Zip(("versions/0.2.0/GebeCAD.App.exe", "new"), ("versions/0.2.0/../../evil.txt", "x"));
        Assert.Throws<InvalidDataException>(() => UpdateInstaller.Install(layout, zip, new AppVersion(0, 2, 0)));
        Assert.False(File.Exists(Path.Combine(root, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(root, "versions", "evil.txt")));
        Assert.False(Directory.Exists(layout.VersionDir(new AppVersion(0, 2, 0))));
        Assert.False(Directory.Exists(layout.VersionDir(new AppVersion(0, 2, 0)) + ".partial"));
        Assert.Equal(new AppVersion(0, 1, 0), layout.ReadCurrent());
    }

    [Fact]
    public void Extract_RejectsBackslashTraversal()
    {
        var zip = Zip(("versions/0.2.0/GebeCAD.App.exe", "new"), ("versions/0.2.0/..\\..\\evil.txt", "x"));
        Assert.Throws<InvalidDataException>(() => UpdateInstaller.Install(layout, zip, new AppVersion(0, 2, 0)));
        Assert.False(File.Exists(Path.Combine(root, "evil.txt")));
        Assert.Equal(new AppVersion(0, 1, 0), layout.ReadCurrent());
    }

    [Fact]
    public void Install_MissingExe_Throws_AndNoCurrentChange()
    {
        var zip = Zip(("versions/0.2.0/other.dll", "x"));
        Assert.Throws<InvalidDataException>(() => UpdateInstaller.Install(layout, zip, new AppVersion(0, 2, 0)));
        Assert.Equal(new AppVersion(0, 1, 0), layout.ReadCurrent());
        Assert.False(Directory.Exists(layout.VersionDir(new AppVersion(0, 2, 0))));
    }

    [Fact]
    public void Install_ZipForOtherVersion_Throws()
    {
        Assert.Throws<InvalidDataException>(() => UpdateInstaller.Install(layout, GoodZip("0.3.0"), new AppVersion(0, 2, 0)));
        Assert.Equal(new AppVersion(0, 1, 0), layout.ReadCurrent());
    }

    [Fact]
    public void Install_CorruptZip_Throws_AndNoCurrentChange()
    {
        var path = Path.Combine(zipDir, "bad.zip");
        File.WriteAllText(path, "no es un zip");
        Assert.ThrowsAny<Exception>(() => UpdateInstaller.Install(layout, path, new AppVersion(0, 2, 0)));
        Assert.Equal(new AppVersion(0, 1, 0), layout.ReadCurrent());
    }

    [Fact]
    public void Install_Twice_RemovesOlderThanPrevious()
    {
        UpdateInstaller.Install(layout, GoodZip("0.2.0"), new AppVersion(0, 2, 0));
        UpdateInstaller.Install(layout, GoodZip("0.3.0"), new AppVersion(0, 3, 0));
        Assert.Equal(new AppVersion(0, 2, 0), layout.ReadPrevious());
        Assert.False(Directory.Exists(layout.VersionDir(new AppVersion(0, 1, 0))));
        Assert.True(Directory.Exists(layout.VersionDir(new AppVersion(0, 2, 0))));
    }

    [Fact]
    public void Install_LeftoverPartial_IsReplaced()
    {
        var partial = layout.VersionDir(new AppVersion(0, 2, 0)) + ".partial";
        Directory.CreateDirectory(partial);
        File.WriteAllText(Path.Combine(partial, "junk"), "x");
        UpdateInstaller.Install(layout, GoodZip("0.2.0"), new AppVersion(0, 2, 0));
        Assert.False(File.Exists(Path.Combine(layout.VersionDir(new AppVersion(0, 2, 0)), "junk")));
    }

    [Fact]
    public void Layout_FromAppDirectory_FindsRoot()
    {
        var appDir = layout.VersionDir(new AppVersion(0, 1, 0));
        Assert.Equal(Path.GetFullPath(root), InstallLayout.FromAppDirectory(appDir)!.Root);
        Assert.Equal(Path.GetFullPath(root), InstallLayout.FromAppDirectory(appDir + Path.DirectorySeparatorChar)!.Root);
    }

    [Fact]
    public void Layout_FromAppDirectory_NotInstalled_Null() => Assert.Null(InstallLayout.FromAppDirectory(zipDir));

    [Fact]
    public void Layout_ReadCurrent_Garbage_Null()
    {
        File.WriteAllText(layout.CurrentFile, "basura");
        Assert.Null(layout.ReadCurrent());
    }
}
