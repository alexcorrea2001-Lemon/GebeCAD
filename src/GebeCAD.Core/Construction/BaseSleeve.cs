using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Cómo queda la manga: cuanto más alta la copa, más ajustada. El número es la parte de la sisa que mide de alto.</summary>
public enum SleeveFit
{
    Fitted = 3,
    Normal = 4,
    Flat = 5,
}

/// <summary>Piquete de la sisa: a qué distancia de la axila está en cada talla, su número y su inclinación.</summary>
public sealed record ArmholeNotch(IReadOnlyList<double> Along, int Type, double AngleDeg);

/// <summary>Lo que mide la sisa de cada lado, en cada talla, y sus piquetes.</summary>
public sealed record ArmholeMeasure(IReadOnlyList<double> Front, IReadOnlyList<double> Back, IReadOnlyList<ArmholeNotch> FrontNotches, IReadOnlyList<ArmholeNotch> BackNotches);

/// <summary>Medidas de la manga. Sin puño, el que guarda la proporción del dibujo del libro. Los saltos: lo que crece en cada talla.</summary>
public sealed record BaseSleeveOptions(SleeveFit Fit, double LengthMm)
{
    public double? CuffMm { get; init; }
    public double LengthStepMm { get; init; }
    public double CuffStepMm { get; init; }
    public double SeamMm { get; init; } = PieceEntity.DefaultSeamMm;

    /// <summary>Número del piquete del hombro.</summary>
    public int NotchType { get; init; } = 1;
}

/// <summary>El trazado, con el origen en el punto 3 (el centro, a la altura de la axila) y el delantero a la izquierda. <c>Marks</c>: los puntos con su número del libro.</summary>
public sealed record SleeveShape(double CapHeight, double Width, IReadOnlyDictionary<int, Vec2> Marks, IReadOnlyList<Vec2> Cap);

/// <summary>0.48: manga base a la medida de la sisa, con el trazado y los piquetes de «Patronaje industrial textil» (pp. 301 a 303).</summary>
public static class BaseSleeve
{
    /// <summary>Lo que puede medir de más la copa que la sisa, como mucho, según el libro.</summary>
    public const double MaxEaseMm = 35;

    /// <summary>Puño respecto al ancho de la manga: el de su dibujo.</summary>
    public const double CuffShare = 0.72;

    /// <summary>De esta medida para abajo es manga corta: no llega al codo.</summary>
    private const double ShortMm = 400;

    private const int Samples = 16;

    /// <summary>
    /// Puntos con los que se dibuja la copa, de los de <see cref="SleeveShape.Cap"/>: con estos once bien puestos no se separa ni un milímetro del
    /// trazado en ninguno de los tres tipos, y con pocos puntos se retoca mejor.
    /// </summary>
    private static readonly int[] CapPoints = [0, 6, 13, 30, 36, 41, 48, 58, 72, 85, 96];

    private const double CurveToleranceMm = 1;

    public static SleeveShape Shape(double armholeMm, SleeveFit fit, double lengthMm, double? cuffMm)
    {
        var height = armholeMm / (int)fit;
        var half = Math.Sqrt(armholeMm * armholeMm / 4 - height * height);
        var tenth = armholeMm / 10;
        var cuff = cuffMm ?? half * 2 * CuffShare;
        var p = new Dictionary<int, Vec2>
        {
            [1] = new(0, height), [2] = new(0, height - lengthMm), [3] = Vec2.Zero, [4] = new(0, height - lengthMm / 2 - 30), [5] = new(half, height), [6] = new(-half, height),
            [7] = new(half, 0), [8] = new(-half, 0), [9] = new(tenth, height), [10] = new(-tenth - 20, height), [11] = new(-tenth - 20, 0),
            [18] = new(cuff / 2, height - lengthMm), [19] = new(-cuff / 2, height - lengthMm),
        };
        p[12] = (p[8] + p[11]) * 0.5;
        p[13] = p[12] + (p[10] - p[12]) * (1 / 3.0);
        p[14] = p[12] + (p[10] - p[12]) * (2 / 3.0);
        p[15] = p[7] - new Vec2(tenth / 2, 0);
        var down = (p[15] - p[9]).Normalized();
        p[17] = p[9] + down * tenth;
        p[16] = p[15] - down * tenth;
        // «Trazar la curva según dibujo»: cada curva sale siguiendo una recta y llega siguiendo la otra.
        var cap = new List<Vec2> { p[8] };
        void Bend(int from, int corner, int to)
        {
            for (var i = 1; i <= Samples; i++)
            {
                var t = i / (double)Samples;
                cap.Add(i == Samples ? p[to] : p[from] * ((1 - t) * (1 - t)) + p[corner] * (2 * t * (1 - t)) + p[to] * (t * t));
            }
        }
        void Straight(int from, int to)
        {
            for (var i = 1; i <= Samples; i++) cap.Add(i == Samples ? p[to] : p[from] + (p[to] - p[from]) * (i / (double)Samples));
        }
        Bend(8, 12, 13);
        Straight(13, 14);
        Bend(14, 10, 1);
        Bend(1, 9, 17);
        Straight(17, 16);
        Bend(16, 15, 7);
        return new SleeveShape(height, half * 2, p, cap);
    }

    /// <summary>La sisa escrita: mide lo mismo en todas las tallas.</summary>
    public static ArmholeMeasure Typed(PatternDocument doc, double frontMm, double backMm) =>
        Checked(new ArmholeMeasure([.. Enumerable.Repeat(frontMm, doc.Sizes.Count)], [.. Enumerable.Repeat(backMm, doc.Sizes.Count)], [], []));

    /// <summary>La sisa medida en el patrón: las líneas del delantero y las de la espalda, cada una con sus piquetes contados desde la axila.</summary>
    public static ArmholeMeasure Measure(PatternDocument doc, IReadOnlyList<int> front, IReadOnlyList<int> back, bool otherEnd = false)
    {
        if (front.Count == 0) throw new ArgumentException("Elige la sisa del delantero.");
        if (back.Count == 0) throw new ArgumentException("Elige la sisa de la espalda.");
        if (front.Intersect(back).Any()) throw new ArgumentException("La sisa del delantero y la de la espalda tienen que ser líneas distintas.");
        var (f, fn) = Side(doc, front, otherEnd);
        var (b, bn) = Side(doc, back, otherEnd);
        return Checked(new ArmholeMeasure(f, b, fn, bn));
    }

    private static ArmholeMeasure Checked(ArmholeMeasure m) =>
        m.Front.Concat(m.Back).All(x => double.IsFinite(x) && x is >= 50 and <= 1000) ? m : throw new ArgumentException("Cada lado de la sisa tiene que medir entre 5 y 100 cm.");

    /// <summary>Dónde está la axila en esas líneas (la otra punta es la del hombro).</summary>
    public static Vec2 Underarm(PatternDocument doc, IReadOnlyList<int> lineIds, bool otherEnd = false)
    {
        var parts = CurveReshape.Parts(doc, lineIds);
        var walk = Walked(doc, parts);
        return UnderarmFirst(doc, parts, walk) != otherEnd ? walk[0][0] : walk[^1][^1];
    }

    private static IReadOnlyList<Vec2>[] Walked(PatternDocument doc, IReadOnlyList<CurvePart> parts) =>
        [.. parts.Select(p => doc.LinePolyline(doc.LineOf(p.LineId)) is var poly && p.Reversed ? (IReadOnlyList<Vec2>)[.. poly.Reverse()] : poly)];

    /// <summary>
    /// ¿Empiezan por la axila? Es la punta por la que la sisa va más atravesada al hilo; en el hombro va casi con él. Así da igual cómo esté colocada la pieza.
    /// </summary>
    private static bool UnderarmFirst(PatternDocument doc, IReadOnlyList<CurvePart> parts, IReadOnlyList<Vec2>[] walk)
    {
        double Across(CurvePart part, IReadOnlyList<Vec2> poly, bool start)
        {
            // La dirección del primer tramo, no la del punto justo: en la punta puede haber una esquina de nada.
            var length = Polyline.Length(poly);
            var reach = Math.Min(15, length / 4);
            var way = start ? Polyline.AtDistance(poly, reach).Point - poly[0] : poly[^1] - Polyline.AtDistance(poly, length - reach).Point;
            var grain = doc.Pieces.FirstOrDefault(p => p.UsesLine(part.LineId)) is { } piece ? piece.GrainEnd - piece.GrainStart : new Vec2(0, 1);
            var (w, g) = (way.Normalized(), grain.Normalized());
            return Math.Abs(w.X * g.Y - w.Y * g.X);
        }
        var (first, last) = (Across(parts[0], walk[0], true), Across(parts[^1], walk[^1], false));
        return Math.Abs(first - last) > 0.1 ? first > last : walk[0][0].Y <= walk[^1][^1].Y;
    }

    private static (double[] Lengths, ArmholeNotch[] Notches) Side(PatternDocument doc, IReadOnlyList<int> lineIds, bool otherEnd)
    {
        var parts = CurveReshape.Parts(doc, lineIds);
        if (UnderarmFirst(doc, parts, Walked(doc, parts)) == otherEnd) parts = [.. parts.Reverse().Select(p => p with { Reversed = !p.Reversed })];
        var sizes = doc.Sizes.Count;
        var lengths = new double[sizes];
        var along = new List<double[]>();
        var look = new List<Notch>();
        for (var k = 0; k < sizes; k++)
        {
            var sized = doc.ForSize(k);
            var (walked, i) = (0.0, 0);
            foreach (var part in parts)
            {
                var length = sized.LineLength(sized.LineOf(part.LineId));
                if (sized.Pieces.FirstOrDefault(p => p.UsesLine(part.LineId)) is { } piece)
                    foreach (var n in piece.Notches.Where(n => n.LineId == part.LineId && !n.Bisector))
                    {
                        if (k == 0) (along, look) = ([.. along, new double[sizes]], [.. look, n]);
                        var here = sized.NotchPosition(n);
                        along[i++][k] = walked + (part.Reversed ? length - here : here);
                    }
                walked += length;
            }
            lengths[k] = walked;
        }
        var own = doc.Sizes.BaseIndex;
        // Los de las puntas son los de la costura del hombro y del costado: no pasan a la manga.
        return (lengths, [.. along.Zip(look).Where(x => x.First[own] > 1 && x.First[own] < lengths[own] - 1).OrderBy(x => x.First[own])
            .Select(x => new ArmholeNotch(x.First, x.Second.Type, x.Second.AngleDeg))]);
    }

    /// <summary>Lo que mide la copa de más que la sisa, en cada talla.</summary>
    public static IReadOnlyList<double> Ease(ArmholeMeasure armhole, SleeveFit fit) =>
        [.. armhole.Front.Zip(armhole.Back, (f, b) => Polyline.Length(Shape(f + b, fit, 600, null).Cap) - f - b)];

    /// <summary>La manga hecha pieza. <paramref name="at"/>: la esquina de abajo a la izquierda del rectángulo que ocupa.</summary>
    public static ICommand Create(PatternDocument doc, ArmholeMeasure armhole, Vec2 at, BaseSleeveOptions options, PieceNaming naming)
    {
        if (PieceEntity.ValidateSeam(options.SeamMm) is { } bad) throw new ArgumentException(bad);
        if (options.NotchType < 1 || options.NotchType > doc.NotchTypes.Count) throw new ArgumentException("Ese número de piquete no está en la tabla.");
        var (sizes, own) = (doc.Sizes, doc.Sizes.BaseIndex);
        SleeveShape[] shapes = [.. Enumerable.Range(0, sizes.Count).Select(k =>
        {
            var length = options.LengthMm + (k - own) * options.LengthStepMm;
            var s = Shape(armhole.Front[k] + armhole.Back[k], options.Fit, length, options.CuffMm is double c ? c + (k - own) * options.CuffStepMm : null);
            if (!double.IsFinite(length) || length < s.CapHeight + 20 || length > 2000) throw new ArgumentException($"El largo de manga tiene que ser mayor que el alto de la copa ({s.CapHeight / 10:0.0} cm).".Replace('.', ',').Replace("cm),", "cm)."));
            var cuff = s.Marks[18].X * 2;
            if (!double.IsFinite(cuff) || cuff < 40 || cuff > s.Width * 1.5) throw new ArgumentException("El puño tiene que medir entre 4 cm y vez y media el ancho de la manga.");
            return s;
        })];
        var elbow = shapes[own].Marks is var m && options.LengthMm > ShortMm && m[4].Y < -5 && m[4].Y > m[2].Y + 5;
        var n = shapes[own].Cap.Count;
        // Cada talla crece desde el centro de la línea de la axila.
        var corner = at - new Vec2(-Math.Max(shapes[own].Width, shapes[own].Marks[18].X * 2) / 2, shapes[own].Marks[2].Y);
        Vec2 OnSide(SleeveShape s, int top, int bottom) =>
            s.Marks[top] + (s.Marks[bottom] - s.Marks[top]) * (s.Marks[4].Y / s.Marks[bottom].Y);
        Vec2[][] places = [.. shapes.Select(s => s.Cap.Concat([s.Marks[18], s.Marks[19], OnSide(s, 8, 19), OnSide(s, 7, 18)]).Select(p => p + corner).ToArray())];
        var lines = new GradedLines(places, sizes, CurveToleranceMm);
        lines.Add([.. Enumerable.Range(0, n)], CapPoints, []);
        lines.Add([n - 1, n], [0, 1], []);
        lines.Add([n, n + 1], [0, 1], []);
        lines.Add([n + 1, 0], [0, 1], []);
        if (elbow) lines.Add([n + 2, n + 3], [0, 1], []);
        var draw = lines.Create("Manga");

        // Los de la espalda y el del hombro se cuentan con lo que mide la copa ya dibujada.
        ArmholeNotch[]? made = null;
        ArmholeNotch[] Notches(PatternDocument d)
        {
            if (made is not null) return made;
            double[] cap = [.. Enumerable.Range(0, sizes.Count).Select(k => d.ForSize(k) is var sized ? sized.LineLength(sized.LineOf(draw.CreatedLineIds[0])) : 0)];
            return made = [.. armhole.FrontNotches, new ArmholeNotch([.. cap.Select((c, k) => (armhole.Front[k] + c - armhole.Back[k]) / 2)], options.NotchType, 0),
                .. armhole.BackNotches.Reverse().Select(b => b with { Along = [.. b.Along.Select((a, k) => cap[k] - a)], AngleDeg = -b.AngleDeg })];
        }
        var name = PieceMaking.NameOr(doc, naming, "Manga");
        int Piece(PatternDocument d) => d.Pieces.Last(p => p.UsesLine(draw.CreatedLineIds[0])).Id;
        var steps = new List<Func<PatternDocument, ICommand>>
        {
            _ => draw,
            d => PieceEdits.CreateTrace(d, [.. draw.CreatedLineIds.Take(4)], [.. draw.CreatedLineIds.Skip(4)], null, options.SeamMm, name),
            d => new SetGrainCommand(Piece(d), corner + shapes[own].Marks[2] * 0.75, corner + new Vec2(0, shapes[own].CapHeight * 0.5)),
            d => PieceMaking.FitGrain(d, Piece(d)),
        };
        if (elbow) steps.Add(d => LineNames.Set(d, draw.CreatedLineIds[4], "Codo"));
        for (var i = 0; i < armhole.FrontNotches.Count + armhole.BackNotches.Count + 1; i++)
        {
            var index = i;
            steps.Add(d => Notches(d)[index] is var notch ? new AddNotchCommand(Piece(d), draw.CreatedLineIds[0], notch.Along[own], false, notch.Type, notch.AngleDeg) : null!);
            if (sizes.StepCount > 0)
                steps.Add(d => new GradeNotchCommand(Piece(d), index, new NotchGrade(false, [.. Notches(d)[index].Along.Zip(Notches(d)[index].Along.Skip(1)).Select(p => Math.Round(p.Second - p.First, 6))])));
        }
        if (naming.AddToModel)
        {
            steps.Add(d => PieceMaking.AddToModel(d, Piece(d)));
            // De cada manga se cortan dos, una al revés que la otra.
            steps.Add(d => new SetModelCommand(d.Model.WithCut(Piece(d), d.Model.CutOf(Piece(d))! with { Quantity = 2, Pairs = true })));
        }
        return new SequenceCommand("Manga base", [.. steps]);
    }
}
