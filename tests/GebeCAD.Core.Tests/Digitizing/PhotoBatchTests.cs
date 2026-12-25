using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>1.1.1: varias fotos a la vez. Las de las mismas piezas se juntan solas; las demás ponen cada una las suyas.</summary>
public class PhotoBatchTests
{
    private static readonly CameraGuess Camera = new(1290.0 / 1600, 0.02);

    // Hacer y buscar los papeles de una foto tarda: se hace una vez para todas las pruebas.
    private static readonly Lazy<PhotoImage> FacingA = new(() => PhotoTests.Shot(PhotoTests.Scene())), FacingB = new(() => PhotoTests.Shot(PhotoTests.Scene(-5, 7, 4, turn: -38))),
        FacingC = new(() => PhotoTests.Shot(PhotoTests.Scene(3, 3, -3, turn: -20))), Front = new(() => PhotoTests.Shot(Of(PhotoSample.Front(), new Vec2(-110, -230), true))),
        Loose = new(() => PhotoTests.Shot(Of(PhotoSample.Front(), new Vec2(-110, -230), false)));

    private static PhotoSample Of((Vec2[] Outline, (Vec2, Vec2)[] Pencil) piece, Vec2 at, bool sheet)
    {
        var placed = PhotoSample.Placed(piece, at);
        var sample = new PhotoSample { HeightMm = 800, Over = new Vec2(20, 0) }.With(placed.Outline, placed.Pencil);
        return sheet ? sample.WithSheet(new Vec2(-275, 0)) : sample;
    }

    private static PhotoBatch Read(params PhotoImage[] photos)
    {
        var batch = new PhotoBatch();
        Add(batch, photos);
        return batch;
    }

    private static PhotoEntry[] Add(PhotoBatch batch, params PhotoImage[] photos)
    {
        PhotoEntry[] added = [.. photos.Select((p, i) => batch.Add($"Foto {batch.Entries.Count + 1}", p, Camera, new PhotoScale.Sheet(PaperSize.A4)))];
        batch.Read(added, new HashSet<string> { "Pieza 2" });
        return added;
    }

    [Fact]
    public void Las_fotos_de_las_mismas_piezas_se_juntan_solas_y_las_otras_ponen_las_suyas()
    {
        var done = new List<int>();
        var batch = new PhotoBatch();
        foreach (var photo in new[] { FacingA, Front, FacingB }) batch.Add("Foto", photo.Value, Camera, new PhotoScale.Sheet(PaperSize.A4));
        batch.Read(batch.Entries, new HashSet<string> { "Pieza 2" }, n =>
        {
            lock (done) done.Add(n);
        });
        var (facing, front, again) = (batch.Entries[0], batch.Entries[1], batch.Entries[2]);
        Assert.Equal([1, 2, 3], done.Order());
        Assert.Same(again, facing.Helper);
        Assert.Same(facing, again.Helps);
        Assert.True(facing.Session.UsesBoth);
        Assert.Null(facing.Session.Problem);
        Assert.Null(front.Helper);
        // Los nombres no se repiten entre fotos ni con los que ya hay en el patrón; la que ayuda enseña los de la otra.
        Assert.Equal(["Pieza 1", "Pieza 3"], batch.Requests().Select(r => r.Request.Name));
        Assert.Equal("Pieza 1", again.Session.Pieces.Single().Name);

        // Todas entran de una vez, sin montarse.
        var doc = new PatternDocument();
        PhotoPattern.Create([.. batch.Requests().Select(r => r.Request)]).Do(doc);
        var cuts = doc.Pieces.Select(p => doc.PieceCutLine(p)).ToArray();
        Assert.Equal(2, cuts.Length);
        Assert.True(cuts[0].Max(p => p.X) + 40 < cuts[1].Min(p => p.X));
    }

    [Fact]
    public void Se_pueden_separar_y_volver_a_juntar_a_mano()
    {
        var batch = Read(FacingA.Value, FacingB.Value, Front.Value);
        var (one, two, front) = (batch.Entries[0], batch.Entries[1], batch.Entries[2]);
        batch.Separate(two, new HashSet<string>());
        Assert.Null(one.Helper);
        Assert.Null(two.Helps);
        Assert.False(one.Session.UsesBoth);
        Assert.Equal(3, batch.Requests().Count);
        Assert.Equal(3, batch.Requests().Select(r => r.Request.Name).Distinct().Count());
        // Lo que se ha dicho a mano no se olvida al volver a leer.
        batch.Read([one, two], new HashSet<string>());
        Assert.Null(two.Helps);

        Assert.Contains("mismas piezas", batch.Join(one, front, new HashSet<string>()));
        Assert.Null(one.Helper);
        Assert.Equal(3, batch.Requests().Count);
        Assert.Null(batch.Join(one, two, new HashSet<string>()));
        Assert.Same(one, two.Helps);
        Assert.Equal(2, batch.Requests().Count);
    }

    [Fact]
    public void Una_foto_repetida_no_pone_otra_vez_las_piezas()
    {
        var batch = Read(FacingA.Value, FacingB.Value);
        var third = Add(batch, FacingC.Value)[0];
        Assert.Same(batch.Entries[0], third.Repeats);
        Assert.Single(batch.Requests());
        // Si no lo era, se dice y entra.
        batch.Separate(third, new HashSet<string>());
        Assert.Null(third.Repeats);
        Assert.Equal(2, batch.Requests().Count);
    }

    [Fact]
    public void Al_juntarse_con_una_que_llega_despues_no_se_pierde_el_nombre()
    {
        var batch = Read(Front.Value, FacingA.Value);
        batch.Entries[1].Session.Pieces[0].Name = "Vista";
        var late = Add(batch, FacingB.Value)[0];
        Assert.Same(batch.Entries[1], late.Helps);
        Assert.Equal(["Pieza 1", "Vista"], batch.Requests().Select(r => r.Request.Name));
        Assert.Equal("Vista", late.Session.Pieces[0].Name);

        // Si la primera pasa a medirse de otra forma, ya no van juntas: la otra repite sus piezas y se llama de otra manera.
        var main = batch.Entries[1];
        main.Scale = new PhotoScale.Known(new Vec2(100, 100), new Vec2(700, 100), 400);
        batch.Read([main], new HashSet<string>());
        Assert.Null(main.Helper);
        Assert.Null(late.Helps);
        string[] names = [.. batch.Entries.SelectMany(e => e.Session.Pieces).Select(p => p.Name)];
        Assert.Equal(names.Length, names.Distinct().Count());
    }

    [Fact]
    public void La_misma_foto_dos_veces_no_estropea_las_medidas()
    {
        var alone = Read(FacingA.Value).Entries[0].Session.Pieces[0];
        var twice = Read(FacingA.Value, PhotoTests.Shot(PhotoTests.Scene()));
        Assert.Single(twice.Requests());
        var piece = twice.Entries[0].Session.Pieces[0];
        Assert.Equal(alone.Sides.Count, piece.Sides.Count);
        foreach (var (a, b) in alone.Sides.Zip(piece.Sides)) Assert.Equal(a.LengthMm, b.LengthMm, 1.5);
    }

    [Fact]
    public void Lo_arreglado_a_mano_no_se_pierde_al_anadir_fotos()
    {
        var batch = Read(FacingA.Value);
        var one = batch.Entries[0];
        var piece = one.Session.Pieces[0];
        var to = piece.PointsOf(0)[0] + new Vec2(5, 5);
        one.Session.Do(() => piece.MovePoint(0, 0, to));
        piece.Name = "Vista";
        var two = Add(batch, FacingB.Value)[0];
        Assert.Same(piece, one.Session.Pieces[0]);
        Assert.True(piece.PointsOf(0)[0].NearlyEquals(to));
        Assert.Same(one, two.Repeats);
        Assert.Equal("Vista", Assert.Single(batch.Requests()).Request.Name);
    }

    [Fact]
    public void Una_foto_que_falla_no_para_a_las_demas_y_quitar_una_suelta_a_su_pareja()
    {
        var batch = Read(Loose.Value, FacingA.Value, FacingB.Value);
        Assert.False(batch.Entries[0].Session.HasScale);
        Assert.Contains("folio", batch.Entries[0].Session.Problem);
        Assert.Single(batch.Requests());

        var two = batch.Entries[2];
        var alone = batch.Remove(batch.Entries[1]);
        Assert.Equal([two], alone);
        batch.Read(alone, new HashSet<string>());
        Assert.Null(two.Helps);
        Assert.Same(two, Assert.Single(batch.Requests()).Entry);
        // Al quitar la que ayudaba, la otra se vuelve a leer sola.
        var one = Add(batch, FacingA.Value)[0];
        Assert.Same(two, one.Helps);
        Assert.Equal([two], batch.Remove(one));
        batch.Read([two], new HashSet<string>());
        Assert.False(two.Session.UsesBoth);
        Assert.Null(two.Session.Problem);
    }
}
