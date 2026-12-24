using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.IO;

/// <summary>0.39: la carpeta de los patrones, con sus subcarpetas, y buscar en ella por nombre, categoría y descripción.</summary>
public sealed class PatternLibraryTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gebecad-patrones-" + Guid.NewGuid().ToString("N"));

    public PatternLibraryTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static PatternDocument Pattern(string reference, string description, params (string Name, string Category, string Description)[] pieces)
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var x = 0.0;
        foreach (var (name, category, text) in pieces)
        {
            var rect = Construct.Rectangle(new Vec2(x, 0), 100, 200);
            stack.Execute(rect);
            var piece = new CreatePieceCommand(rect.CreatedLineIds, name, 10);
            stack.Execute(piece);
            stack.Execute(new ApplyEditCommand("x", _ =>
            {
                var b = new EditBatch();
                b.PieceInfos[piece.CreatedId] = new PieceInfo(category, text);
                return b;
            }));
            x += 200;
        }
        stack.Execute(new SetModelCommand(GarmentModel.Empty with { Reference = reference, Description = description }));
        return doc;
    }

    private string Put(string relative, PatternDocument doc)
    {
        var path = Path.Combine([root, .. relative.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        GbcSerializer.Save(doc, path);
        return path;
    }

    private PatternLibrary Fill()
    {
        Put("Verano 2027/Lola/Camisa.gbc", Pattern("313", "Camisa de lino", ("Delantero", "CUERPO", "Con tapeta"), ("Manga", "MANGA", "Corta, con vuelta")));
        Put("Verano 2027/Lola/Falda.gbc", Pattern("207", "Falda evasé", ("Delantero falda", "CUERPO", ""), ("Cinturilla", "CINTURA", "Al bies")));
        Put("Invierno 2026/Taller Pérez/Abrigo.gbc", Pattern("", "", ("Manga sastre", "MANGA", "Dos hojas")));
        Put("Prueba.gbc", Pattern("", ""));
        return PatternLibrary.Read(root);
    }

    private static string[] Names(IEnumerable<LibraryHit> hits) => [.. hits.Select(h => h.File.Name).Order()];

    [Fact]
    public void Lee_la_carpeta_con_sus_subcarpetas_y_lo_que_hay_en_cada_proyecto()
    {
        var library = Fill();
        Assert.Equal(["", "Invierno 2026", "Invierno 2026/Taller Pérez", "Verano 2027", "Verano 2027/Lola"], library.Folders);
        Assert.Equal(4, library.Files.Count);
        var shirt = library.Files.Single(f => f.Name == "Camisa");
        Assert.Equal(("Verano 2027/Lola", "313", "Camisa de lino"), (shirt.Folder, shirt.Reference, shirt.Description));
        Assert.Null(shirt.Problem);
        Assert.Equal([("Delantero", "CUERPO", "Con tapeta"), ("Manga", "MANGA", "Corta, con vuelta")], shirt.Pieces.Select(p => (p.Name, p.Category, p.Description)));
        Assert.Equal(["CINTURA", "CUERPO", "MANGA"], library.Categories);
    }

    [Theory]
    [InlineData("camisa", "Camisa")]
    [InlineData("MANGA", "Abrigo,Camisa")]
    [InlineData("tapeta", "Camisa")]
    [InlineData("evase", "Falda")]
    [InlineData("perez", "Abrigo")]
    [InlineData("207", "Falda")]
    [InlineData("lola manga", "Camisa")]
    [InlineData("lola nada", "")]
    [InlineData("", "Abrigo,Camisa,Falda,Prueba")]
    public void Busca_por_nombre_categoria_descripcion_y_carpeta(string text, string expected) =>
        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries), Names(Fill().Find(text)));

    /// <summary>Como en AccuMark: «*» es cualquier texto y «?» una letra, y tiene que cuadrar el nombre o una palabra entera.</summary>
    [Theory]
    [InlineData("cam*", "Camisa")]
    [InlineData("*da", "Falda")]
    [InlineData("?alda", "Falda")]
    [InlineData("3??", "Camisa")]
    [InlineData("am*", "")]
    [InlineData("*", "Abrigo,Camisa,Falda,Prueba")]
    public void Busca_con_comodines(string text, string expected) =>
        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries), Names(Fill().Find(text)));

    [Fact]
    public void Busca_solo_en_una_carpeta_y_en_las_de_dentro()
    {
        var library = Fill();
        Assert.Equal(["Camisa", "Falda"], Names(library.Find("", folder: "Verano 2027")));
        Assert.Equal(["Abrigo"], Names(library.Find("manga", folder: "Invierno 2026")));
        Assert.Empty(library.Find("", folder: "Verano"));
    }

    [Fact]
    public void Dice_que_piezas_son_las_que_coinciden()
    {
        var library = Fill();
        string[] Pieces(string text, string? category = null) => [.. library.Find(text, category: category).SelectMany(h => h.Pieces).Select(p => p.Name).Order()];
        Assert.Equal(["Manga", "Manga sastre"], Pieces("manga"));
        Assert.Equal(["Manga"], Pieces("camisa corta"));
        // Si lo que coincide es el proyecto, no se señala ninguna pieza.
        Assert.Empty(Pieces("camisa"));
        Assert.Equal(["Manga", "Manga sastre"], Pieces("", "manga"));
        Assert.Equal(["Manga"], Pieces("lola", "MANGA"));
        Assert.Empty(library.Find("bies", category: "MANGA"));
    }

    [Fact]
    public void Un_archivo_roto_sale_en_la_lista_y_no_estropea_lo_demas()
    {
        Fill();
        File.WriteAllText(Path.Combine(root, "Roto.gbc"), "{ esto no es");
        File.WriteAllText(Path.Combine(root, "Otro.gbc"), "[1, 2]");
        File.WriteAllText(Path.Combine(root, "nota.txt"), "hola");
        File.WriteAllText(Path.Combine(root, "Camisa.gbc.bak"), "x");
        var library = PatternLibrary.Read(root);
        Assert.Equal(6, library.Files.Count);
        Assert.Equal(["Otro", "Roto"], library.Files.Where(f => f.Problem is not null).Select(f => f.Name).Order());
        Assert.Equal(["Roto"], Names(library.Find("roto")));
    }

    /// <summary>Al volver a leer, solo se abren los archivos que han cambiado.</summary>
    [Fact]
    public void Al_volver_a_leer_reutiliza_lo_que_no_ha_cambiado()
    {
        var first = Fill();
        var path = Put("Prueba.gbc", Pattern("99", "Cambiado", ("Vista", "", "")));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        File.Delete(Path.Combine(root, "Verano 2027", "Lola", "Falda.gbc"));
        var second = PatternLibrary.Read(root, first);
        Assert.Same(first.Files.Single(f => f.Name == "Camisa"), second.Files.Single(f => f.Name == "Camisa"));
        Assert.Equal("99", second.Files.Single(f => f.Name == "Prueba").Reference);
        Assert.DoesNotContain(second.Files, f => f.Name == "Falda");
    }

    [Fact]
    public void Una_carpeta_que_no_esta_avisa() => Assert.Throws<ArgumentException>(() => PatternLibrary.Read(Path.Combine(root, "no existe")));

    [Fact]
    public void Carpeta_nueva_dentro_de_otra()
    {
        Assert.Equal("Verano 2027", PatternLibrary.CreateFolder(root, "", " Verano 2027 "));
        Assert.Equal("Verano 2027/Lola", PatternLibrary.CreateFolder(root, "Verano 2027", "Lola"));
        Assert.True(Directory.Exists(Path.Combine(root, "Verano 2027", "Lola")));
        Assert.Contains("ya hay", Assert.Throws<ArgumentException>(() => PatternLibrary.CreateFolder(root, "", "verano 2027")).Message);
    }

    /// <summary>El nombre no puede llevar a otra carpeta ni ser uno que Windows no admite.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("C:")]
    [InlineData("¿qué?")]
    [InlineData("CON")]
    [InlineData("lpt1.txt")]
    [InlineData("punto.")]
    public void Nombres_de_carpeta_que_no_valen(string name)
    {
        Assert.Throws<ArgumentException>(() => PatternLibrary.CreateFolder(root, "", name));
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public void No_se_sale_de_la_carpeta() =>
        Assert.Throws<ArgumentException>(() => PatternLibrary.CreateFolder(root, "../..", "Fuera"));

    [Fact]
    public void Cada_nivel_tiene_su_uso()
    {
        Assert.Equal("temporada", PatternLibrary.LevelName(""));
        Assert.Equal("cliente o marca", PatternLibrary.LevelName("Verano 2027"));
        Assert.Equal("modelo", PatternLibrary.LevelName("Verano 2027/Lola"));
        Assert.Null(PatternLibrary.LevelName("Verano 2027/Lola/Camisa"));
    }

    // ---------- Traer piezas de otro proyecto ----------

    [Fact]
    public void Traer_piezas_con_el_nombre_del_modelo_delante()
    {
        var source = Pattern("313", "", ("Delantero", "CUERPO", "Con tapeta"), ("Manga", "MANGA", ""));
        var clean = GbcSerializer.Serialize(source);
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        stack.Execute(PieceClipboard.Paste(doc, PatternLibrary.Take(source, [source.Pieces[0].Id], "313"), Vec2.Zero));
        var piece = Assert.Single(doc.Pieces);
        Assert.Equal("313 Delantero", piece.Name);
        Assert.Equal(new PieceInfo("CUERPO", "Con tapeta"), doc.InfoOfPiece(piece.Id) with { Touched = null });
        Assert.Equal(clean, GbcSerializer.Serialize(source));
        stack.Undo();
        stack.Execute(PieceClipboard.Paste(doc, PatternLibrary.Take(source, [.. source.Pieces.Select(p => p.Id)], null), Vec2.Zero));
        Assert.Equal(["Delantero", "Manga"], doc.Pieces.Select(p => p.Name));
    }

    /// <summary>
    /// De un proyecto con otras tallas: la pieza llega en la talla base de aquí y con los saltos de las tallas que se llaman igual. Antes llegaba con
    /// los saltos del otro proyecto, y al guardarlo el archivo ya no se podía abrir.
    /// </summary>
    [Fact]
    public void Traer_una_pieza_de_un_proyecto_con_otras_tallas()
    {
        var source = Pattern("", "", ("Delantero", "", ""));
        var stack = new UndoStack(source);
        stack.Execute(new SetSizeTableCommand(["36", "38", "40", "42", "44", "46"], 2));
        var right = source.Points.Where(p => p.Position.X > 50).Select(p => p.Id).ToArray();
        foreach (var id in right) stack.Execute(new SetGradeCommand(id, [new(1, 0), new(2, 0), new(3, 0), new(4, 0), new(5, 0)]));
        var line = source.Pieces[0].Edges[0].LineId;
        stack.Execute(new AddNotchCommand(source.Pieces[0].Id, line, 30));

        var doc = new PatternDocument(new SizeTable(["38", "40", "42"], 0));
        new UndoStack(doc).Execute(PieceClipboard.Paste(doc, PieceClipboard.Copy(source, [source.Pieces[0].Id]), Vec2.Zero));
        double Width(PatternDocument d) => d.PieceSewLine(d.Pieces[0]).Max(p => p.X) - d.PieceSewLine(d.Pieces[0]).Min(p => p.X);
        Assert.Equal([98.0, 100, 103], Enumerable.Range(0, 3).Select(k => Math.Round(Width(doc.ForSize(k)), 6)));
        Assert.All(doc.Points.Where(p => p.Grade is not null), p => Assert.Equal(2, p.Grade!.Count));
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(103, Width(opened.ForSize(2)), 6);
    }
}
