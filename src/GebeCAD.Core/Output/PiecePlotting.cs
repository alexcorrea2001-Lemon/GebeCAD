using System.Globalization;
using System.Text.Json.Serialization;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Output;

/// <summary>Qué tallas se sacan.</summary>
public enum PlotSizes
{
    Base,
    All,
    Chosen,
    Smallest,
    Largest,
    Breaks,
}

/// <summary>Piezas colocadas en el papel, o donde están en la mesa.</summary>
public enum PlotLayout
{
    Arranged,
    OnTable,
}

/// <summary>Cómo van en el papel: como están en la mesa, giradas 90° o como gasten menos.</summary>
public enum PlotTurn
{
    None,
    Quarter,
    LessPaper,
}

public enum PlotTextAt
{
    Center,
    Grain,
}

/// <summary>Qué se escribe en cada pieza.</summary>
[Flags]
public enum PlotData
{
    None = 0,
    Name = 1,
    Size = 2,
    Cut = 4,
    Reference = 8,
    Category = 16,
    Date = 32,
    Measures = 64,
}

/// <summary>Cómo se saca el patrón en papel (0.41). Se recuerda de una vez para otra.</summary>
public sealed record PiecePlot
{
    public const double MinScalePct = 1, MaxScalePct = 500, MinPaperMm = 100, MaxPaperMm = 10_000, MaxGapMm = 500;

    public static PiecePlot Default { get; } = new();

    public PlotSizes Sizes { get; init; } = PlotSizes.Base;

    /// <summary>Las tallas escritas a mano («38-42, 46»), para <see cref="PlotSizes.Chosen"/>. Vacío: todas.</summary>
    public string Chosen { get; init; } = "";

    /// <summary>Las tallas de cada pieza, una encima de otra; si no, cada una aparte.</summary>
    public bool Nested { get; init; }

    public PlotLayout Layout { get; init; } = PlotLayout.Arranged;
    public double PaperWidthMm { get; init; } = 1500;
    public double GapMm { get; init; } = 10;
    public PlotTurn Turn { get; init; } = PlotTurn.LessPaper;
    public double ScaleXPct { get; init; } = 100;
    public double ScaleYPct { get; init; } = 100;

    public bool Sew { get; init; } = true;
    public bool Internals { get; init; } = true;
    public bool Grain { get; init; } = true;
    public bool Notches { get; init; } = true;
    public bool Drills { get; init; } = true;
    public bool Notes { get; init; } = true;
    public bool PointNames { get; init; }
    public bool RuleNumbers { get; init; }

    /// <summary>Con las tallas una encima de otra, une cada punto con el mismo de las demás.</summary>
    public bool JoinGrades { get; init; }

    /// <summary>La talla, escrita por dentro del borde en cada lado (0.54): con varias juntas, se sabe de cuál es cada contorno.</summary>
    public bool SizeOnEdge { get; init; }

    public PlotData Data { get; init; } = PlotData.Name | PlotData.Size | PlotData.Cut;
    public PlotTextAt TextAt { get; init; } = PlotTextAt.Center;

    [JsonIgnore]
    public bool IsRealSize => ScaleXPct == 100 && ScaleYPct == 100;

    /// <summary>Con esas tallas de la tabla. Todas y la base se guardan como tales, para que valgan también en otro patrón con otras tallas.</summary>
    public PiecePlot Choosing(SizeTable table, IEnumerable<int> sizes)
    {
        var chosen = sizes.Where(k => k >= 0 && k < table.Count).Distinct().Order().ToArray();
        if (chosen.Length == 0 || (chosen.Length == 1 && chosen[0] == table.BaseIndex)) return this with { Sizes = PlotSizes.Base, Chosen = "" };
        if (chosen.Length == table.Count) return this with { Sizes = PlotSizes.All, Chosen = "" };
        return this with { Sizes = PlotSizes.Chosen, Chosen = string.Join(Between, chosen.Select(k => table.Names[k])) };
    }

    internal const string Between = ", ";

    /// <summary>El motivo si algo no vale, o null.</summary>
    public string? Validate()
    {
        static bool In(double v, double min, double max) => double.IsFinite(v) && v >= min && v <= max;
        return !In(PaperWidthMm, MinPaperMm, MaxPaperMm) ? "El ancho del papel debe estar entre 10 y 1000 cm."
            : !In(GapMm, 0, MaxGapMm) ? "La separación entre piezas debe estar entre 0 y 50 cm."
            : !In(ScaleXPct, MinScalePct, MaxScalePct) || !In(ScaleYPct, MinScalePct, MaxScalePct) ? "El tamaño debe estar entre 1 y 500 %."
            : null;
    }

    /// <summary>Lo que no vale (un archivo de ajustes tocado a mano) vuelve a lo de serie.</summary>
    public PiecePlot Normalized()
    {
        var d = Default;
        return this with
        {
            Sizes = Enum.IsDefined(Sizes) ? Sizes : d.Sizes,
            Chosen = Chosen is { Length: <= 200 } ? Chosen : "",
            Layout = Enum.IsDefined(Layout) ? Layout : d.Layout,
            Turn = Enum.IsDefined(Turn) ? Turn : d.Turn,
            TextAt = Enum.IsDefined(TextAt) ? TextAt : d.TextAt,
            PaperWidthMm = (d with { PaperWidthMm = PaperWidthMm }).Validate() is null ? PaperWidthMm : d.PaperWidthMm,
            GapMm = (d with { GapMm = GapMm }).Validate() is null ? GapMm : d.GapMm,
            ScaleXPct = (d with { ScaleXPct = ScaleXPct }).Validate() is null ? ScaleXPct : d.ScaleXPct,
            ScaleYPct = (d with { ScaleYPct = ScaleYPct }).Validate() is null ? ScaleYPct : d.ScaleYPct,
        };
    }
}

/// <summary>Un dibujo colocado en el papel: qué pieza, qué tallas lleva, qué sitio ocupa (mm) y el borde de corte de cada talla, en el mismo orden.</summary>
public sealed record PlotItem(int PieceId, string Name, IReadOnlyList<int> Sizes, Vec2 Min, Vec2 Max, IReadOnlyList<IReadOnlyList<Vec2>> Cuts);

/// <summary>Lo que sale, con el ancho del papel en que se ha colocado (null: están como en la mesa) y los avisos.</summary>
public sealed record PlotResult(PlotSheet Sheet, IReadOnlyList<PlotItem> Items, double? PaperMm, IReadOnlyList<string> Warnings);

/// <summary>Prepara las piezas del patrón para sacarlas en papel: en las tallas elegidas, colocadas y con lo que se quiera dibujar y escribir.</summary>
public static class PiecePlotting
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Un dibujo sin colocar: la pieza en una o varias tallas, ya a su tamaño, como está en la mesa y girada 90°.</summary>
    private sealed record Drawing(PieceEntity Piece, IReadOnlyList<int> Sizes, Shape Straight, Shape Turned)
    {
        /// <summary>Sitio que se le guarda en el papel. Girada, los nombres de los puntos caen de otra manera: se cuenta lo que ocupe más.</summary>
        public Vec2 Room => new(Math.Max(Straight.Size.X, Turned.Size.Y), Math.Max(Straight.Size.Y, Turned.Size.X));
    }

    private sealed record Shape(PlotSheet Sheet, Vec2 Min, Vec2 Size);

    /// <summary>Las piezas en un rollo del ancho pedido (o como están en la mesa).</summary>
    /// <param name="only">Piezas que se sacan; null, todas las de la mesa.</param>
    /// <param name="stacks">Punto en el que se apilan las tallas de cada pieza, si se ha elegido.</param>
    public static PlotResult Build(PatternDocument doc, PiecePlot plot, DateTime when, IReadOnlyCollection<int>? only = null, IReadOnlyDictionary<int, int>? stacks = null)
    {
        var (drawings, warnings) = Drawings(doc, plot, when, only, stacks);
        return Place(doc, plot, drawings, warnings, plot.PaperWidthMm);
    }

    /// <summary>
    /// Las piezas para hojas sueltas que se pegan. El ancho del papel no lo pone el usuario: se prueban anchos de una, dos, tres… filas de hojas y se
    /// queda la colocación que gasta menos hojas.
    /// </summary>
    public static PlotResult BuildForSheets(PatternDocument doc, PiecePlot plot, DateTime when, PaperPage page, IReadOnlyCollection<int>? only = null, IReadOnlyDictionary<int, int>? stacks = null)
    {
        var (drawings, warnings) = Drawings(doc, plot, when, only, stacks);
        if (drawings.Count == 0) return new PlotResult(new PlotSheet([], []), [], null, warnings);
        if (OnTable(plot, drawings)) return Place(doc, plot, drawings, warnings, double.MaxValue);
        var step = page.HeightMm - PaperPage.FooterMm - PaperPage.OverlapMm;
        if (step <= 10) throw new ArgumentException("La hoja es demasiado pequeña.");
        // Con menos filas que esto no cabría alguna pieza; con más que la suma de todas no se gana nada.
        double Least(Drawing d) => plot.Turn switch { PlotTurn.None => d.Room.Y, PlotTurn.Quarter => d.Room.X, _ => Math.Min(d.Room.X, d.Room.Y) };
        double Width(int rows) => rows * step + PaperPage.OverlapMm - 2 * PaperPage.AirMm;
        var first = 1;
        while (Width(first) < drawings.Max(Least) && first < 200) first++;
        (PlotResult Result, int Sheets)? best = null;
        for (var rows = first; rows < first + 12; rows++)
        {
            var result = Place(doc, plot, drawings, warnings, Width(rows));
            var sheets = PrintTiles.For(result.Sheet, page).Count;
            if (best is null || sheets < best.Value.Sheets) best = (result, sheets);
            if (Width(rows) > drawings.Sum(d => Math.Max(d.Room.X, d.Room.Y) + plot.GapMm)) break;
        }
        return best!.Value.Result;
    }

    /// <summary>Tallas que pide el ajuste, por orden de la tabla. Avisa (excepción) si se escribió una que no está.</summary>
    public static IReadOnlyList<int> SizesOf(PatternDocument doc, PiecePlot plot)
    {
        var all = Enumerable.Range(0, doc.CutSizes.Count).ToArray();
        switch (plot.Sizes)
        {
            case PlotSizes.Base: return [doc.CutSizes.BaseIndex];
            case PlotSizes.Smallest: return [0];
            case PlotSizes.Largest: return [doc.Sizes.Count - 1];
            case PlotSizes.Breaks: return SizeView.Breaks.Visible(doc);
            case PlotSizes.Chosen:
                // Primero, nombres tal cual (los hay con guion o con espacio); si no, lo escrito a mano: «38-42, 46».
                var exact = plot.Chosen.Split(PiecePlot.Between).Select(n => GarmentModel.IndexOf(doc.CutSizes, n)).ToArray();
                if (exact.All(k => k >= 0)) return [.. exact.Distinct().Order()];
                var (sizes, error) = Cutting.ParseSizes(doc.CutSizes, plot.Chosen);
                if (error is not null) throw new ArgumentException(error);
                return sizes is null ? all : [.. sizes.Select(n => GarmentModel.IndexOf(doc.CutSizes, n))];
            default: return all;
        }
    }

    /// <summary>La mesa solo vale si de cada pieza sale un dibujo: con las tallas aparte se montarían.</summary>
    private static bool OnTable(PiecePlot plot, IReadOnlyList<Drawing> drawings) =>
        plot.Layout == PlotLayout.OnTable && drawings.Select(d => d.Piece.Id).Distinct().Count() == drawings.Count;

    // ---------- Dibujos ----------

    private static (IReadOnlyList<Drawing> Drawings, List<string> Warnings) Drawings(PatternDocument doc, PiecePlot plot, DateTime when, IReadOnlyCollection<int>? only, IReadOnlyDictionary<int, int>? stacks)
    {
        if (plot.Validate() is { } error) throw new ArgumentException(error);
        var sizes = SizesOf(doc, plot);
        var drawings = new List<Drawing>();
        var warnings = new List<string>();
        foreach (var piece in doc.PiecesOnTable)
        {
            if (only is not null && !only.Contains(piece.Id)) continue;
            var cut = sizes.Where(k => Cutting.CutsInSize(doc, piece.Id, k)).ToArray();
            if (cut.Length == 0)
            {
                warnings.Add($"«{piece.Name}» no sale: el modelo no la corta en {(sizes.Count == 1 ? "la talla " : "las tallas ")}{Cutting.SizesText(doc.CutSizes, [.. sizes.Select(k => doc.CutSizes.Names[k])])}.");
                continue;
            }
            try
            {
                var stack = SizeView.StackPoint(doc, piece, stacks is not null && stacks.TryGetValue(piece.Id, out var at) ? at : null);
                foreach (var group in plot.Nested ? [cut] : cut.Select(k => new[] { k }).ToArray())
                    drawings.Add(new Drawing(piece, group, Draw(doc, piece, group, plot, when, stack, false), Draw(doc, piece, group, plot, when, stack, true)));
            }
            catch (ArgumentException ex)
            {
                warnings.Add($"«{piece.Name}» no sale: {ex.Message}");
            }
        }
        return (drawings, warnings);
    }

    private static Shape Draw(PatternDocument doc, PieceEntity piece, IReadOnlyList<int> sizes, PiecePlot plot, DateTime when, int? stack, bool turned)
    {
        var scale = new Affine2(plot.ScaleXPct / 100, 0, 0, plot.ScaleYPct / 100, Vec2.Zero);
        var map = turned ? scale.Then(new Affine2(0, -1, 1, 0, Vec2.Zero)) : scale;
        var paths = new List<PlotPath>();
        var texts = new List<PlotText>();
        // Los textos, una sola vez. Los de la pieza, en la talla más pequeña, para que no los cruce el borde de ninguna; los propios, en la base.
        IReadOnlyList<Vec2>? inner = null;
        (Vec2 From, Vec2 To) grain = default;
        var main = sizes.Contains(doc.CutSizes.BaseIndex) ? doc.CutSizes.BaseIndex : sizes[0];
        foreach (var k in sizes)
        {
            var sized = doc.ForSize(k).Whole;
            var graded = sized.PieceOf(piece.Id);
            var place = (stack is int point && sizes.Count > 1 ? SizeView.StackMap(doc, piece, point, k) : Affine2.Identity).Then(map);
            void Add(PlotPath p) => paths.Add(p with { Points = p.Points.Select(place.Apply).ToArray() });
            Add(new PlotPath(PlotKind.Cut, sized.PieceCutLine(graded), true));
            foreach (var p in PlotDrawing.Details(sized, graded))
                if (Wanted(plot, p.Kind)) Add(p);
            if (k == sizes[0])
            {
                inner = sized.PieceSewLine(graded).Select(place.Apply).ToArray();
                grain = (place.Apply(graded.GrainStart), place.Apply(graded.GrainEnd));
            }
            if (plot.SizeOnEdge) SizeLabels(sized, graded, place, k, sizes.ToList().IndexOf(k), sizes.Count);
            if (k != main) continue;
            if (plot.Notes)
                foreach (var a in graded.Annotations)
                {
                    var name = sizes.Count == 1 ? doc.CutSizes.Names[k] : Names(doc, sizes);
                    var angle = a.AngleDeg + (turned ? 90 : 0);
                    texts.Add(new PlotText(place.Apply(a.Position), sized.AnnotationText(graded, a, name), a.HeightMm * Math.Min(plot.ScaleXPct, plot.ScaleYPct) / 100, PieceEntity.NormalizeAngle(angle)));
                }
            if (plot.Notes)
                foreach (var t in LineTexts.Of(graded))
                {
                    var written = sized.AnnotationText(graded, new Annotation(default, t.Text, t.HeightMm, 0), sizes.Count == 1 ? doc.CutSizes.Names[k] : Names(doc, sizes));
                    var height = t.HeightMm * Math.Min(plot.ScaleXPct, plot.ScaleYPct) / 100;
                    var letters = LineTexts.Place(sized, graded, t, [.. written.Select(_ => t.HeightMm * PlotText.LetterWidth)]);
                    for (var i = 0; i < letters.Count; i++)
                        if (written[i] != ' ') texts.Add(new PlotText(place.Apply(letters[i].At), written[i].ToString(), height, PieceEntity.NormalizeAngle(letters[i].AngleDeg + (turned ? 90 : 0))));
                }
            foreach (var id in PointsOf(sized, graded))
            {
                var at = place.Apply(sized.PointOf(id).Position);
                if (plot.PointNames) texts.Add(new PlotText(at + new Vec2(5, 4), sized.PointOf(id).Name, 3.5));
                if (plot.RuleNumbers && doc.RuleNumberOf(id) is int rule) texts.Add(new PlotText(at + new Vec2(5, -4), $"R{rule}", 3.5));
            }
        }
        if (plot.JoinGrades && sizes.Count > 1)
            foreach (var id in PointsOf(doc.Whole, doc.Whole.PieceOf(piece.Id)))
            {
                var track = sizes.Select(k => map.Apply((stack is int point ? SizeView.StackMap(doc, piece, point, k) : Affine2.Identity).Apply(doc.ForSize(k).Whole.PointOf(id).Position))).ToArray();
                if (track.Any(p => !p.NearlyEquals(track[0], 1e-6))) paths.Add(new PlotPath(PlotKind.Guide, track, false));
            }
        // En cada lado, las tallas una detrás de otra para que no se pisen.
        void SizeLabels(PatternDocument sized, PieceEntity graded, Affine2 place, int size, int order, int count)
        {
            const double height = 3.5, air = 1.2;
            var name = doc.CutSizes.Names[size];
            double[] widths = [.. name.Select(_ => height * PlotText.LetterWidth)];
            var step = widths.Sum() + 6;
            var inward = Polygon.SignedArea(sized.PieceSewLine(graded)) >= 0 ? 1 : -1;
            var fold = sized.MirrorEdges(graded);
            for (var i = 0; i < graded.Edges.Count; i++)
            {
                if (fold.Contains(i)) continue;
                var edge = sized.LinePolyline(sized.FindLine(graded.Edges[i].LineId)!);
                var length = Polyline.Length(edge);
                if (length < step * count + 10) continue;
                // Pegada por dentro a la línea de corte, si cabe en el margen; si no, a la de costura.
                var seam = graded.SeamMm[i];
                var side = inward * (graded.Edges[i].Reversed ? -1 : 1);
                var inMargin = seam >= height + 2 * air;
                var letters = TextOnLine.Place(edge, widths, height, 0.5 + (order - (count - 1) / 2.0) * step / length, inMargin ? seam - height - air : air, inMargin ? -side : side);
                for (var c = 0; c < letters.Count; c++)
                    texts.Add(new PlotText(place.Apply(letters[c].At), name[c].ToString(), height, PieceEntity.NormalizeAngle(letters[c].AngleDeg + (turned ? 90 : 0))));
            }
        }
        var lines = Lines(doc, piece, sizes, plot, when);
        texts.AddRange(PlotDrawing.Label(inner!, lines, plot.TextAt == PlotTextAt.Grain ? grain : null, plot.Grain ? grain : null));
        var sheet = new PlotSheet(paths, texts);
        var (min, max) = sheet.Bounds;
        return new Shape(sheet, min, max - min);
    }

    private static bool Wanted(PiecePlot plot, PlotKind kind) => kind switch
    {
        PlotKind.Sew => plot.Sew,
        PlotKind.Internal => plot.Internals,
        PlotKind.Grain => plot.Grain,
        PlotKind.Notch => plot.Notches,
        PlotKind.Drill => plot.Drills,
        _ => true,
    };

    private static IEnumerable<int> PointsOf(PatternDocument doc, PieceEntity piece) => piece.Edges.SelectMany(e => doc.LineOf(e.LineId).PointIds).Distinct();

    private static string Names(PatternDocument doc, IReadOnlyList<int> sizes) => Cutting.SizesText(doc.CutSizes, [.. sizes.Select(k => doc.CutSizes.Names[k])]);

    /// <summary>Lo que se escribe en la pieza, de arriba abajo, con el alto de cada línea.</summary>
    private static IReadOnlyList<(string Text, double HeightMm)> Lines(PatternDocument doc, PieceEntity piece, IReadOnlyList<int> sizes, PiecePlot plot, DateTime when)
    {
        var lines = new List<(string, double)>();
        void Add(PlotData what, double height, params string?[] parts)
        {
            var text = string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
            if (plot.Data.HasFlag(what) && text.Length > 0) lines.Add((text, height));
        }
        var info = doc.InfoOfPiece(piece.Id);
        Add(PlotData.Reference, 7, doc.Model.Reference, doc.Model.Description);
        Add(PlotData.Name, 12, piece.Name);
        Add(PlotData.Size, 7, (sizes.Count == 1 ? "Talla " : "Tallas ") + Names(doc, sizes));
        Add(PlotData.Cut, 7, Cutting.Label(doc, piece));
        Add(PlotData.Category, 7, info.Category, info.Description);
        if (plot.Data.HasFlag(PlotData.Measures))
        {
            var k = sizes.Contains(doc.CutSizes.BaseIndex) ? doc.CutSizes.BaseIndex : sizes[0];
            var cut = doc.ForSize(k).Whole.PieceCutLine(doc.ForSize(k).Whole.PieceOf(piece.Id));
            Add(PlotData.Measures, 5, sizes.Count > 1 ? $"Talla {doc.CutSizes.Names[k]}" : null, $"Área {(Math.Abs(Polygon.SignedArea(cut)) / 100).ToString("#,0", Es)} cm²",
                $"Contorno {(Polygon.Perimeter(cut) / 10).ToString("0.#", Es)} cm");
        }
        Add(PlotData.Date, 5, when.ToString("dd/MM/yyyy", Es));
        return lines;
    }

    // ---------- Papel ----------

    private static PlotResult Place(PatternDocument doc, PiecePlot plot, IReadOnlyList<Drawing> drawings, List<string> known, double paperMm)
    {
        var warnings = known.ToList();
        var paths = new List<PlotPath>();
        var texts = new List<PlotText>();
        var items = new List<PlotItem>();
        void Put(Drawing d, Shape shape, Vec2 by)
        {
            var moved = shape.Sheet.Paths.Select(p => p with { Points = p.Points.Select(v => v + by).ToArray() }).ToArray();
            paths.AddRange(moved);
            texts.AddRange(shape.Sheet.Texts.Select(t => t with { At = t.At + by }));
            items.Add(new PlotItem(d.Piece.Id, d.Piece.Name, d.Sizes, shape.Min + by, shape.Min + shape.Size + by, [.. moved.Where(p => p.Kind == PlotKind.Cut).Select(p => p.Points)]));
        }
        if (OnTable(plot, drawings))
        {
            foreach (var d in drawings) Put(d, d.Straight, Vec2.Zero);
            return new PlotResult(new PlotSheet(paths, texts), items, null, warnings);
        }
        var places = PaperLayout.Arrange([.. drawings.Select(d => d.Room)], paperMm, plot.GapMm, plot.Turn);
        for (var i = 0; i < drawings.Count; i++)
        {
            var shape = places[i].Turned ? drawings[i].Turned : drawings[i].Straight;
            Put(drawings[i], shape, places[i].At - shape.Min);
            if (shape.Size.Y > paperMm + 1e-6)
                warnings.Add($"«{drawings[i].Piece.Name}» talla {Names(doc, drawings[i].Sizes)} mide {(shape.Size.Y / 10).ToString("0.#", Es)} cm de ancho y el papel, {(paperMm / 10).ToString("0.#", Es)}: no cabe.");
        }
        return new PlotResult(new PlotSheet(paths, texts), items, paperMm, warnings);
    }
}
