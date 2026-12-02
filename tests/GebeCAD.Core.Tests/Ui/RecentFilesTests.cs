using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class RecentFilesTests
{
    [Fact]
    public void Add_PutsItFirst() => Assert.Equal([@"C:\b.gbc", @"C:\a.gbc"], RecentFiles.Add([@"C:\a.gbc"], @"C:\b.gbc"));

    [Fact]
    public void Add_ToNull_StartsTheList() => Assert.Equal([@"C:\a.gbc"], RecentFiles.Add(null, @"C:\a.gbc"));

    [Fact]
    public void Add_Existing_MovesItUp_IgnoringCase() =>
        Assert.Equal([@"C:\A.gbc", @"C:\b.gbc"], RecentFiles.Add([@"C:\b.gbc", @"C:\a.gbc"], @"C:\A.gbc"));

    [Fact]
    public void Add_KeepsAtMostEight()
    {
        var list = Enumerable.Range(1, 8).Select(i => $@"C:\{i}.gbc").ToArray();
        var result = RecentFiles.Add(list, @"C:\9.gbc");
        Assert.Equal(RecentFiles.Max, result.Length);
        Assert.Equal(@"C:\9.gbc", result[0]);
        Assert.DoesNotContain(@"C:\8.gbc", result);
    }

    [Fact]
    public void Remove_ForgetsAMissingFile() => Assert.Equal([@"C:\a.gbc"], RecentFiles.Remove([@"C:\a.gbc", @"C:\gone.gbc"], @"C:\GONE.gbc"));

    [Fact]
    public void Add_IgnoresBlankEntries() => Assert.Equal([@"C:\a.gbc"], RecentFiles.Add(["", "  ", @"C:\a.gbc"], "  "));
}
