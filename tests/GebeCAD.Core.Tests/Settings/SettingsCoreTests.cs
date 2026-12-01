using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Settings;

public class UnitsTests
{
    [Fact]
    public void Cm_IsDefaultBehaviour()
    {
        var u = LengthUnit.Cm;
        Assert.True(u.TryParse("12,5", out var mm));
        Assert.Equal(125, mm, 9);
        Assert.Equal("12,50", u.Format(125));
        Assert.Equal("cm", u.Symbol);
    }

    [Fact]
    public void Mm_ParsesAndFormatsInMillimetres()
    {
        var u = LengthUnit.Mm;
        Assert.True(u.TryParse("12,5", out var mm));
        Assert.Equal(12.5, mm, 9);
        Assert.Equal("125,0", u.Format(125));
        Assert.Equal("mm", u.Symbol);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1e400")]
    public void Mm_RejectsGarbage(string text) => Assert.False(LengthUnit.Mm.TryParse(text, out _));

    [Fact]
    public void FromCode_Unknown_FallsBackToCm() => Assert.Equal(LengthUnit.Cm, LengthUnit.FromCode("pulgadas"));
}

public class NewDocumentDefaultsTests
{
    [Fact]
    public void NewDocument_WithSizes()
    {
        var doc = new PatternDocument(new SizeTable(["S", "M", "L"], 1));
        Assert.Equal("M", doc.Sizes.BaseName);
    }

    [Fact]
    public void CreatePiece_WithCustomDefaultSeam()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 100, 100);
        stack.Execute(rect);
        var piece = new CreatePieceCommand(rect.CreatedLineIds, seamMm: 15);
        stack.Execute(piece);
        Assert.All(doc.FindPiece(piece.CreatedId)!.SeamMm, s => Assert.Equal(15, s, 9));
    }

    [Fact]
    public void CreatePiece_InvalidDefaultSeam_Throws()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 100, 100);
        stack.Execute(rect);
        Assert.Throws<ArgumentException>(() => stack.Execute(new CreatePieceCommand(rect.CreatedLineIds, seamMm: -1)));
    }
}

public sealed class RecoveryStoreTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("rec").FullName;

    public void Dispose() => Directory.Delete(dir, true);

    private static PatternDocument Sample()
    {
        var doc = new PatternDocument();
        new UndoStack(doc).Execute(new AddPointCommand(new Vec2(1, 2)));
        return doc;
    }

    [Fact]
    public void Write_Then_ListFromOtherSession_Then_Read()
    {
        var mine = new RecoveryStore(dir, "sesion-a");
        mine.Write(Sample(), @"C:\patrones\falda.gbc");
        var other = new RecoveryStore(dir, "sesion-b");
        var found = Assert.Single(other.FindOrphans());
        Assert.Equal(@"C:\patrones\falda.gbc", found.OriginalPath);
        var doc = other.Read(found);
        Assert.Equal(new Vec2(1, 2), Assert.Single(doc.Points).Position);
    }

    [Fact]
    public void OwnSession_IsNotAnOrphan()
    {
        var mine = new RecoveryStore(dir, "sesion-a");
        mine.Write(Sample(), null);
        Assert.Empty(mine.FindOrphans());
    }

    [Fact]
    public void Clear_RemovesOwnFiles()
    {
        var mine = new RecoveryStore(dir, "sesion-a");
        mine.Write(Sample(), null);
        mine.Clear();
        Assert.Empty(new RecoveryStore(dir, "sesion-b").FindOrphans());
    }

    [Fact]
    public void Discard_RemovesOrphan()
    {
        new RecoveryStore(dir, "sesion-a").Write(Sample(), null);
        var other = new RecoveryStore(dir, "sesion-b");
        other.Discard(Assert.Single(other.FindOrphans()));
        Assert.Empty(other.FindOrphans());
    }

    [Fact]
    public void CorruptMeta_IsIgnoredNotThrown()
    {
        File.WriteAllText(Path.Combine(dir, "x.gbc"), "{");
        File.WriteAllText(Path.Combine(dir, "x.json"), "no es json");
        Assert.Empty(new RecoveryStore(dir, "sesion-b").FindOrphans());
    }
}
