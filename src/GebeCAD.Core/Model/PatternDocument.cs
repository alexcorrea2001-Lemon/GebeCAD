using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Documento de patronaje. Solo se modifica mediante comandos o el serializador,
/// para que todo cambio sea deshacible y validado.
/// </summary>
public sealed partial class PatternDocument
{
    private readonly List<PointEntity> points = [];
    private readonly List<LineEntity> lines = [];
    private readonly List<PieceEntity> pieces = [];
    private readonly Dictionary<int, PointEntity> pointIndex = [];
    private readonly Dictionary<int, LineEntity> lineIndex = [];
    private readonly Dictionary<int, PieceEntity> pieceIndex = [];

    // Geometría derivada guardada para no recalcularla en cada repintado. Se vacía con cualquier cambio.
    private readonly Dictionary<int, IReadOnlyList<Vec2>> linePolylines = [];
    private readonly Dictionary<int, IReadOnlyList<Vec2>> sewLines = [];
    private readonly Dictionary<int, IReadOnlyList<Vec2>> cutLines = [];
    private readonly Dictionary<int, PatternDocument> sizeCopies = [];

    /// <summary>Lo calculado que sigue valiendo de un cambio a otro (0.37.2).</summary>
    private GeometryCache geometry = new();

    public IReadOnlyList<PointEntity> Points => points;
    public IReadOnlyList<LineEntity> Lines => lines;
    public IReadOnlyList<PieceEntity> Pieces => pieces;

    /// <summary>Siguiente identificador libre. Nunca retrocede, así los ids no se reutilizan.</summary>
    public int NextId { get; internal set; } = 1;


    private GradeRule[] gradeRules = [];

    /// <summary>Biblioteca de reglas de escalado con número, ordenadas por número.</summary>
    public IReadOnlyList<GradeRule> GradeRules => gradeRules;

    internal void SetGradeRules(IReadOnlyList<GradeRule> rules)
    {
        gradeRules = rules.OrderBy(r => r.Number).ToArray();
        Version++;
    }

    private Dictionary<int, int> pointRules = [];

    /// <summary>Puntos enlazados a una regla de la biblioteca (punto → número de regla).</summary>
    public IReadOnlyDictionary<int, int> PointRules => pointRules;

    internal void SetPointRule(int pointId, int? number)
    {
        if (number is int n) pointRules[pointId] = n;
        else pointRules.Remove(pointId);
        Version++;
    }

    /// <summary>Número de la regla que lleva el punto (enlazado, con escalado y la regla existe), o null.</summary>
    public int? RuleNumberOf(int pointId) =>
        pointRules.TryGetValue(pointId, out var n) && FindPoint(pointId)?.Grade is not null && gradeRules.Any(r => r.Number == n) ? n : null;

    /// <summary>Regla de la biblioteca que lleva el punto, o null.</summary>
    public GradeRule? RuleOf(PointEntity point) =>
        RuleNumberOf(point.Id) is int n ? gradeRules.First(r => r.Number == n) : null;

    /// <summary>
    /// Tallas alteradas: en las que el punto no está donde lo pondría su regla (porque se retocó a mano). Vacío si no
    /// lleva regla o la sigue tal cual.
    /// </summary>
    public IReadOnlyList<string> AlteredSizes(int pointId)
    {
        if (RuleOf(PointOf(pointId)) is not { } rule || rule.Steps.Count != Sizes.StepCount) return [];
        var mine = Grading.ToTotals(GradeNumbersOf(pointId)!, Sizes);
        var theirs = Grading.ToTotals(rule.Steps, Sizes);
        return Enumerable.Range(0, Sizes.Count).Where(k => !mine[k].NearlyEquals(theirs[k], 1e-6)).Select(k => Sizes.Names[k]).ToArray();
    }

    private GebeCAD.Core.Production.GarmentModel model = GebeCAD.Core.Production.GarmentModel.Empty;

    /// <summary>Modelo (ficha de la prenda): tejidos, cómo se corta cada pieza y costuras por talla.</summary>
    public GebeCAD.Core.Production.GarmentModel Model => model;

    internal void SetModel(GebeCAD.Core.Production.GarmentModel m)
    {
        model = m;
        sizeCopies.Clear();
        retouched.Clear();
        Version++;
    }

    private GebeCAD.Core.Production.ProductionOrder? order;

    /// <summary>Orden de producción del proyecto, o null si aún no hay.</summary>
    public GebeCAD.Core.Production.ProductionOrder? Order => order;

    internal void SetOrder(GebeCAD.Core.Production.ProductionOrder? o)
    {
        order = o;
        Version++;
    }

    private HashSet<int> storedPieces = [];

    /// <summary>Piezas guardadas aparte («Enviar al menú»): fuera de la mesa, de la marcada y de la orden.</summary>
    public IReadOnlySet<int> StoredPieces => storedPieces;

    public bool IsStored(int pieceId) => storedPieces.Contains(pieceId);

    internal void SetStored(IEnumerable<int> ids)
    {
        storedPieces = [.. ids];
        Version++;
    }

    /// <summary>Piezas que están en la mesa (las que no se han guardado aparte).</summary>
    public IEnumerable<PieceEntity> PiecesOnTable => pieces.Where(p => !storedPieces.Contains(p.Id));

    private (int Version, IReadOnlySet<int> Lines, IReadOnlySet<int> Points)? hidden;

    /// <summary>
    /// Líneas y puntos que no se ven: los que solo son de piezas guardadas aparte (las líneas que también usa una pieza de
    /// la mesa se siguen viendo) y, desde la 0.48, las líneas ocultas y las piezas que no se están viendo.
    /// </summary>
    public (IReadOnlySet<int> Lines, IReadOnlySet<int> Points) HiddenGeometry()
    {
        if (hidden is { } h && h.Version == Version) return (h.Lines, h.Points);
        var (lines, points) = storedPieces.Count == 0 && hiddenLines.Count == 0 && !OthersHidden ? (new HashSet<int>(), new HashSet<int>())
            : Only(p => storedPieces.Contains(p.Id) || (OthersHidden && IsOutOfFocus(p.Id)));
        hidden = (Version, lines, points);
        return (lines, points);
    }

    private Dimension[] dimensions = [];

    /// <summary>Cotas dibujadas del proyecto (Medir con «Dejar la cota dibujada»).</summary>
    public IReadOnlyList<Dimension> Dimensions => dimensions;

    internal void SetDimensions(IReadOnlyList<Dimension> list)
    {
        dimensions = list.ToArray();
        Version++;
    }

    /// <summary>
    /// Extremos de la cota en una talla (por defecto la base). Un extremo enlazado sigue a su punto (escalado en
    /// esa talla); si el punto ya no existe, la cota está rota y se usa el sitio guardado.
    /// </summary>
    public (Vec2 Start, Vec2 End, bool Broken) DimensionEnds(Dimension d, int? sizeIndex = null)
    {
        var size = sizeIndex ?? Sizes.BaseIndex;
        var broken = false;
        Vec2 At(DimensionEnd e)
        {
            if (e.PointId is not int id) return e.Position;
            if (FindPoint(id) is { } p) return GradedPosition(p, size);
            broken = true;
            return e.Position;
        }
        var (s, t) = (At(d.Start), At(d.End));
        return (s, t, broken);
    }

    /// <summary>Puntos desde los que una curva se trata como arco (sus puntos de dentro, sin rótulo).</summary>
    public const int ArcLabelMinPoints = 5;

    /// <summary>
    /// Puntos que no se rotulan: los que solo usan las líneas de los pliegues y del hilván de los fruncidos, y los de
    /// dentro de los arcos (salen solos y llenarían el patrón de nombres). Los del contorno y los de otras líneas sí.
    /// </summary>
    public IReadOnlySet<int> QuietPointIds()
    {
        var quiet = new HashSet<int>();
        var marks = pieces.SelectMany(p => p.Pleats.SelectMany(pl => pl.LineIds).Concat(p.Gathers.SelectMany(g => g.BastingLineIds))).ToHashSet();
        if (marks.Count > 0)
        {
            var others = lines.Where(l => !marks.Contains(l.Id)).SelectMany(l => l.PointIds).ToHashSet();
            quiet.UnionWith(lines.Where(l => marks.Contains(l.Id)).SelectMany(l => l.PointIds).Where(id => !others.Contains(id)));
        }
        // Arcos y curvas largas (5 puntos o más): los puntos de dentro que solo usa esa curva no se rotulan.
        var arcs = lines.Where(l => l.Kind == LineKind.Curve && l.PointIds.Count >= ArcLabelMinPoints).ToArray();
        if (arcs.Length > 0)
        {
            var uses = new Dictionary<int, int>();
            foreach (var l in lines)
                foreach (var id in l.PointIds.Distinct())
                    uses[id] = uses.GetValueOrDefault(id) + 1;
            foreach (var l in arcs)
                foreach (var id in l.PointIds.Skip(1).SkipLast(1))
                    if (uses[id] == 1 && id != l.StartPointId && id != l.EndPointId) quiet.Add(id);
        }
        return quiet;
    }

    /// <summary>Lo que mide la cota en una talla (por defecto la base).</summary>
    public double DimensionLength(Dimension d, int? sizeIndex = null)
    {
        var (s, e, _) = DimensionEnds(d, sizeIndex);
        return s.DistanceTo(e);
    }

    /// <summary>¿Alguno de sus puntos escala? (entonces mide distinto en cada talla).</summary>
    public bool DimensionGraded(Dimension d) =>
        new[] { d.Start, d.End }.Any(e => e.PointId is int id && FindPoint(id)?.Grade is not null);

    /// <summary>Cotas con los dos extremos dentro del rectángulo (para elegirlas arrastrando).</summary>
    public IReadOnlyList<int> DimensionsInside(Vec2 min, Vec2 max)
    {
        bool Inside(Vec2 p) => p.X >= min.X && p.X <= max.X && p.Y >= min.Y && p.Y <= max.Y;
        return Enumerable.Range(0, dimensions.Length).Where(i =>
        {
            var (s, e, _) = DimensionEnds(dimensions[i]);
            return Inside(s) && Inside(e);
        }).ToArray();
    }

    /// <summary>Índice de la cota más cercana a <paramref name="worldMm"/> (a menos de <paramref name="toleranceMm"/>), o null.</summary>
    public int? DimensionAt(Vec2 worldMm, double toleranceMm)
    {
        int? best = null;
        var bestDistance = toleranceMm;
        for (var i = 0; i < dimensions.Length; i++)
        {
            var (s, e, _) = DimensionEnds(dimensions[i]);
            var distance = Polyline.Closest([s, e], worldMm).Distance;
            if (distance <= bestDistance) (best, bestDistance) = (i, distance);
        }
        return best;
    }

    /// <summary>Tallas del proyecto.</summary>
    public SizeTable Sizes
    {
        get => sizes;
        internal set
        {
            sizes = value;
            InvalidateGeometry();
        }
    }

    private SizeTable sizes = SizeTable.Default;

    /// <summary>Olvida la geometría guardada; se recalcula al pedirla.</summary>
    internal void InvalidateGeometry()
    {
        Version++;
        linePolylines.Clear();
        sewLines.Clear();
        cutLines.Clear();
        holes.Clear();
        lettered = null;
        sizeCopies.Clear();
        retouched.Clear();
    }

    /// <summary>Posición de un punto en una talla: la base más los incrementos de su regla hasta esa talla.</summary>
    public Vec2 GradedPosition(PointEntity point, int sizeIndex)
    {
        if (sizeIndex >= Sizes.Count && sizeIndex < CutSizes.Count) return ForSize(sizeIndex).FindPoint(point.Id)?.Position ?? point.Position;
        if (sizeIndex < 0 || sizeIndex >= Sizes.Count) throw new ArgumentOutOfRangeException(nameof(sizeIndex));
        if (LetterTotals(point.Id) is { } byLetter) return point.Position + byLetter[sizeIndex];
        if (point.Grade is not { } steps || steps.Count != Sizes.StepCount) return point.Position;
        var delta = Vec2.Zero;
        for (var i = Sizes.BaseIndex; i < sizeIndex; i++) delta += steps[i];
        for (var i = sizeIndex; i < Sizes.BaseIndex; i++) delta -= steps[i];
        return point.Position + delta;
    }

    /// <summary>Cambia con cada modificación del documento (para saber si una vista previa sigue valiendo).</summary>
    public int Version { get; private set; }

    /// <summary>Copia independiente del documento, para probar una operación sin tocar el original.</summary>
    public PatternDocument CloneForPreview() => CopyForSize(Sizes.BaseIndex, new GeometryCache(geometry));

    /// <summary>
    /// Copia para trabajar en otro hilo (0.44). No comparte lo ya calculado: dos hilos apuntando a la vez en la misma memoria la estropean, y las piezas
    /// salen de vez en cuando con otra forma.
    /// </summary>
    public PatternDocument CloneApart()
    {
        var copy = CopyForSize(Sizes.BaseIndex, new GeometryCache());
        copy.guests = [.. guests.Select(g => g with { Doc = g.Doc.CloneApart() })];
        return copy;
    }

    /// <summary>Copia del documento con un punto en otra posición (vista previa al arrastrar). El documento no cambia.</summary>
    public PatternDocument WithPointAt(int pointId, Vec2 position)
    {
        var copy = CopyForSize(Sizes.BaseIndex, new GeometryCache(geometry));
        copy.PointOf(pointId).Position = position;
        return copy;
    }

    /// <summary>
    /// Documento con los puntos en la talla indicada (para dibujar y medir esa talla). Es de solo lectura:
    /// se guarda y se reutiliza hasta que el documento cambie.
    /// </summary>
    public PatternDocument ForSize(int sizeIndex)
    {
        if (sizeCopies.TryGetValue(sizeIndex, out var cached)) return cached;
        var copy = sizeIndex >= Sizes.Count && sizeIndex < CutSizes.Count ? CopyForSpecial(sizeIndex)
            : CopyForSize(sizeIndex, sizeIndex == Sizes.BaseIndex ? new GeometryCache(geometry) : geometry.ForSize(sizeIndex));
        sizeCopies[sizeIndex] = copy;
        return copy;
    }

    private PatternDocument CopyForSize(int sizeIndex, GeometryCache known)
    {
        var copy = Copied(known, p => GradedPosition(p, sizeIndex), piece => WithSizeSeams(WithSizeDrills(piece, sizeIndex), sizeIndex));
        if (sizeIndex != Sizes.BaseIndex) GradeNotches(copy, sizeIndex);
        return copy;
    }

    private PatternDocument Copied(GeometryCache known, Func<PointEntity, Vec2> position, Func<PieceEntity, PieceEntity> sized)
    {
        var copy = new PatternDocument { Sizes = Sizes, geometry = known };
        foreach (var p in points)
            copy.AddPointDirect(new PointEntity(p.Id, p.Name, position(p)) { Grade = p.Grade });
        foreach (var l in lines) copy.AddLineDirect(l);
        foreach (var piece in pieces) copy.AddPieceDirect(sized(piece));
        (copy.alterations, copy.specialSizes, copy.measures) = (alterations, specialSizes, measures);
        copy.NextId = NextId;
        copy.model = model;
        copy.order = order;
        copy.storedPieces = storedPieces;
        copy.notchTypes = notchTypes;
        copy.markedPoints = markedPoints;
        copy.shrinks = shrinks;
        copy.poses = poses;
        copy.positions = positions;
        copy.anchored = anchored;
        copy.pointInfos = pointInfos;
        copy.pieceInfos = pieceInfos;
        copy.folds = folds;
        copy.seamTable = seamTable;
        copy.markers = markers;
        copy.shownMarker = shownMarker;
        copy.guests = guests;
        copy.dimensions = dimensions;
        copy.gradeRules = gradeRules;
        copy.pointRules = pointRules;
        (copy.focus, copy.othersHidden, copy.hiddenLines) = (focus, othersHidden, hiddenLines);
        (copy.groups, copy.snapshots) = (groups, snapshots);
        copy.mirrorIds = mirrorIds;
        return copy;
    }

    /// <summary>
    /// Pone los piquetes en su sitio de esa talla: el que tiene su regla (0.36), donde ella diga; los demás, en el mismo punto entre los dos de la
    /// línea que lo rodean (0.37.2), como cualquier punto de en medio. Antes se quedaban a la misma distancia del principio de la línea, y las dos
    /// piezas de una costura dejaban de casar en las demás tallas si sus líneas se habían dibujado en sentidos contrarios.
    /// </summary>
    private void GradeNotches(PatternDocument copy, int sizeIndex)
    {
        foreach (var piece in pieces)
        {
            if (piece.Notches.Count == 0) continue;
            var sized = copy.PieceOf(piece.Id);
            var notches = piece.Notches.Select(n =>
            {
                if (n.CrossLineId != 0 || FindLine(n.LineId) is not { } line) return n;
                var length = copy.LineLength(line);
                if (n.Grade is not { } g || g.Steps.Count != Sizes.StepCount) return n with { AlongMm = SamePlace(copy, line, n.AlongMm) };
                var grown = Grading.ToTotals([.. g.Steps.Select(x => new Vec2(x, 0))], Sizes)[sizeIndex].X;
                var along = g.FromEnd ? length - (LineLength(line) - n.AlongMm) - grown : n.AlongMm + grown;
                return n with { AlongMm = Math.Clamp(along, 0, length) };
            }).ToArray();
            if (!notches.SequenceEqual(sized.Notches)) copy.ReplacePiece(copy.geometry.Reuse(piece, sized.WithNotches(notches)));
        }
    }

    /// <summary>Ese sitio de la línea en la otra talla: a la misma parte del camino entre los dos puntos de la línea que tiene a los lados.</summary>
    private double SamePlace(PatternDocument copy, LineEntity line, double along)
    {
        var (mine, theirs) = (LinePolyline(line), copy.LinePolyline(line));
        if (ReferenceEquals(mine, theirs)) return along;
        var (from, to) = (LineGeometry.VertexAlongs(LineVertices(line), line.Corners), LineGeometry.VertexAlongs(copy.LineVertices(line), line.Corners));
        var i = 0;
        while (i < from.Length - 2 && from[i + 1] < along) i++;
        var span = from[i + 1] - from[i];
        return span < 1e-9 ? to[i] : to[i] + (to[i + 1] - to[i]) * Math.Clamp((along - from[i]) / span, 0, 1);
    }

    /// <summary>Los taladros que tienen regla (0.46), en su sitio de esa talla.</summary>
    private PieceEntity WithSizeDrills(PieceEntity piece, int sizeIndex) =>
        sizeIndex == Sizes.BaseIndex || piece.Drills.All(d => d.Grade is null || d.Grade.Count != Sizes.StepCount) ? piece
        : piece.WithDrills([.. piece.Drills.Select(d => d.Grade is { } g && g.Count == Sizes.StepCount
            ? d with { Position = d.Position + Grading.ToTotals(g, Sizes)[sizeIndex] } : d)]);

    /// <summary>La pieza con los márgenes de esa talla (las excepciones de costura del modelo); la base, tal cual.</summary>
    private PieceEntity WithSizeSeams(PieceEntity piece, int sizeIndex)
    {
        if (model.SeamExceptions.Count == 0 || sizeIndex == Sizes.BaseIndex) return piece;
        var seams = piece.SeamMm.ToArray();
        var changed = false;
        for (var i = 0; i < seams.Length; i++)
            if (model.SeamFor(Sizes, piece.Id, i, sizeIndex) is double mm && mm != seams[i])
            {
                seams[i] = mm;
                changed = true;
            }
        return changed ? piece.WithSeams(seams) : piece;
    }

    public event Action? Changed;

    public PatternDocument() { }

    /// <summary>Documento nuevo con una tabla de tallas concreta (la de los ajustes del usuario).</summary>
    public PatternDocument(SizeTable sizes) => Sizes = sizes;

    /// <summary>Documento nuevo con la tabla de tallas y la de piquetes de los ajustes del usuario.</summary>
    public PatternDocument(SizeTable sizes, IReadOnlyList<NotchType> notches, IReadOnlyList<SeamRow>? seams = null)
    {
        Sizes = sizes;
        if (seams is not null && SeamRow.Validate(seams) is null) seamTable = seams;
        if (NotchType.Validate(notches) is null) notchTypes = notches;
    }

    public PointEntity? FindPoint(int id) => pointIndex.GetValueOrDefault(id);

    public LineEntity? FindLine(int id) => lineIndex.GetValueOrDefault(id);

    public PieceEntity? FindPiece(int id) => pieceIndex.GetValueOrDefault(id);

    /// <summary>Polilínea de cada tramo del contorno, en el sentido en que la pieza los recorre.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>> PieceEdgePolylines(PieceEntity piece) =>
        piece.Edges.Select(e =>
        {
            var poly = LinePolyline(LineOf(e.LineId));
            return e.Reversed ? (IReadOnlyList<Vec2>)poly.Reverse().ToArray() : poly;
        }).ToArray();

    /// <summary>Línea de costura (contorno) como polígono cerrado.</summary>
    public IReadOnlyList<Vec2> PieceSewLine(PieceEntity piece) =>
        Cached(sewLines, piece, false, () => SeamOutline.SewLine(PieceEdgePolylines(piece)));

    /// <summary>Línea de corte (contorno más el margen de cada tramo) como polígono cerrado.</summary>
    public IReadOnlyList<Vec2> PieceCutLine(PieceEntity piece) =>
        Cached(cutLines, piece, true, () => SeamOutline.Build(PieceEdgePolylines(piece), SeamsOf(piece),
            piece.Darts.Where(d => GebeCAD.Core.Construction.DartGeometry.Problem(this, piece, d) is null)
                .Select(d => new DartFold(piece.EdgeIndexOf(d.LegALineId), d.Press == DartPress.TowardA)).ToArray(),
            piece.Pleats.Select(p => GebeCAD.Core.Construction.Pleats.Fold(this, piece, p)).OfType<SeamFold>().ToArray(),
            TapersOf(piece), CornerShapes(piece)));

    // La pieza es inmutable: solo se reutiliza si es la misma instancia que la del documento.
    private IReadOnlyList<Vec2> Cached(Dictionary<int, IReadOnlyList<Vec2>> cache, PieceEntity piece, bool cut, Func<IReadOnlyList<Vec2>> build)
    {
        var current = ReferenceEquals(FindPiece(piece.Id), piece);
        if (current && cache.TryGetValue(piece.Id, out var hit)) return hit;
        // Una esquina casada con la de otra pieza depende también de la otra: esa se vuelve a calcular con cada cambio.
        var reusable = current && !(cut && piece.Style.Corners.Any(c => c.IsMatch));
        if (reusable && geometry.Find(piece, cut, this) is { } known) return cache[piece.Id] = known;
        var result = build();
        if (current) cache[piece.Id] = result;
        if (reusable) geometry.Keep(piece, cut, this, result);
        return result;
    }

    /// <summary>Rectángulo que abarca todo el patrón, con los márgenes de costura; null si está vacío.</summary>
    public (Vec2 Min, Vec2 Max)? Bounds()
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        void Add(Vec2 p)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        foreach (var p in points) Add(p.Position);
        foreach (var l in lines) foreach (var v in LinePolyline(l)) Add(v);
        foreach (var piece in pieces)
        {
            try
            {
                foreach (var v in PieceCutLine(piece)) Add(v);
                foreach (var v in OtherHalf(piece)) Add(v);
            }
            catch (ArgumentException)
            {
            }
        }
        return minX > maxX ? null : (new Vec2(minX, minY), new Vec2(maxX, maxY));
    }

    /// <summary>Centro del piquete: en la línea de corte, y a su profundidad (hacia dentro; negativa, hacia fuera).</summary>
    public (Vec2 Outer, Vec2 Inner) NotchGeometry(PieceEntity piece, Notch notch)
    {
        var (outer, inward, _) = NotchFrame(piece, notch);
        return (outer, outer + inward * NotchTypeOf(notch).DepthMm);
    }

    /// <summary>Trazos que forman el piquete (la T son dos; los demás, uno), del borde hacia su profundidad.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>> NotchLines(PieceEntity piece, Notch notch)
    {
        var (c, inward, along) = NotchFrame(piece, notch);
        return NotchShapeLines(c, inward, along, NotchTypeOf(notch));
    }

    private static IReadOnlyList<IReadOnlyList<Vec2>> NotchShapeLines(Vec2 c, Vec2 inward, Vec2 along, NotchType t)
    {
        var deep = c + inward * t.DepthMm;
        var edge = along * (t.EdgeMm / 2);
        var inside = along * (t.InsideMm / 2);
        switch (t.Shape)
        {
            case NotchShape.T:
                var across = new Vec2(-inward.Y, inward.X) * (t.InsideMm / 2);
                return [[c, deep], [deep - across, deep + across]];
            case NotchShape.V: return [[c - edge, deep, c + edge]];
            case NotchShape.LeftCheck: return [[c - edge, deep - edge, c + edge]];
            case NotchShape.RightCheck: return [[c - edge, deep + edge, c + edge]];
            case NotchShape.Castle: return [[c - edge, deep - inside, deep + inside, c + edge]];
            case NotchShape.U:
                var u = new List<Vec2> { c - edge };
                for (var k = 0; k <= 12; k++)
                {
                    var a = Math.PI * k / 12;
                    u.Add(c - inside * Math.Cos(a) + inward * (t.DepthMm * (0.5 + 0.5 * Math.Sin(a))));
                }
                u.Add(c + edge);
                return [u];
            default: return [[c, deep]];
        }
    }

    /// <summary>Centro en la línea de corte, dirección hacia dentro (con su inclinación) y dirección del borde.</summary>
    private (Vec2 Center, Vec2 Inward, Vec2 Along) NotchFrame(PieceEntity piece, Notch notch)
    {
        var edgeIndex = piece.EdgeIndexOf(notch.LineId);
        if (edgeIndex < 0) throw new ArgumentException("El piquete no está en el contorno de la pieza.");
        var poly = LinePolyline(LineOf(notch.LineId));
        var at = Math.Clamp(NotchPosition(notch), 0, Polyline.Length(poly));
        var ccw = Polygon.SignedArea(PieceSewLine(piece)) >= 0;
        Vec2 center, inward;
        if (notch.Bisector) (center, inward) = FoldNotch(piece, edgeIndex, at < Polyline.Length(poly) / 2) ?? BisectorNotch(piece, edgeIndex, at < Polyline.Length(poly) / 2);
        else
        {
            var (point, tangent) = Polyline.AtDistance(poly, at);
            if (piece.Edges[edgeIndex].Reversed) tangent = tangent * -1;
            var outward = ccw ? new Vec2(tangent.Y, -tangent.X) : new Vec2(-tangent.Y, tangent.X);
            center = point + outward * SeamAt(piece, edgeIndex, at / Math.Max(Polyline.Length(poly), 1e-9));
            inward = outward * -1;
        }
        // El borde, en el sentido en que se recorre la pieza: así la inclinación va con la pieza al voltearla.
        var along = ccw ? new Vec2(inward.Y, -inward.X) : new Vec2(-inward.Y, inward.X);
        if (notch.AngleDeg != 0)
        {
            var a = notch.AngleDeg * Math.PI / 180;
            inward = inward * Math.Cos(a) + along * Math.Sin(a);
        }
        return (center, inward, along);
    }

    private IReadOnlyList<NotchType> notchTypes = NotchType.Default;

    /// <summary>Tabla de piquetes del documento: el piquete número n es la fila n.</summary>
    public IReadOnlyList<NotchType> NotchTypes => notchTypes;

    internal void SetNotchTypes(IReadOnlyList<NotchType> types)
    {
        notchTypes = types;
        InvalidateGeometry();
    }

    public NotchType NotchTypeOf(Notch notch) => notchTypes[Math.Clamp(notch.Type, 1, notchTypes.Count) - 1];

    /// <summary>Distancia del piquete por su línea: la guardada o, si va en un cruce, la del cruce ahora mismo.</summary>
    public double NotchPosition(Notch notch) =>
        (notch.CrossLineId > 0 && FindLine(notch.LineId) is not null ? CrossAlong(notch.LineId, notch.CrossLineId) : null) ?? notch.AlongMm;

    /// <summary>
    /// Dónde corta una línea (alargada por los dos lados si hace falta) a otra, medido por esta. Si la corta varias veces,
    /// el corte más cercano a la línea sin alargar. Null si no la corta.
    /// </summary>
    public double? CrossAlong(int lineId, int crossLineId)
    {
        if (FindLine(lineId) is not { } line || FindLine(crossLineId) is not { } cross) return null;
        var poly = LinePolyline(line);
        var other = LinePolyline(cross);
        const double far = 100_000;
        Vec2[] extended =
        [
            other[0] - Polyline.AtDistance(other, 0).Tangent.Normalized() * far,
            .. other,
            other[^1] + Polyline.AtDistance(other, Polyline.Length(other)).Tangent.Normalized() * far,
        ];
        var hits = Polyline.Intersections(poly, extended);
        return hits.Count == 0 ? null : Polyline.Closest(poly, hits.MinBy(h => Polyline.Closest(other, h).Distance)).Along;
    }

    /// <summary>Pone al día la distancia guardada de los piquetes en cruce (tras cada cambio, deshacer o rehacer).</summary>
    internal void RefreshCrossNotches()
    {
        foreach (var piece in pieces.Where(p => p.Notches.Any(n => n.CrossLineId > 0)).ToArray())
        {
            var fresh = piece.Notches.Select(n => n with { AlongMm = NotchPosition(n) }).ToArray();
            if (!fresh.SequenceEqual(piece.Notches)) ReplacePiece(piece.WithNotches(fresh));
        }
    }

    private System.Collections.Immutable.ImmutableDictionary<int, Affine2> shrinks = System.Collections.Immutable.ImmutableDictionary<int, Affine2>.Empty;

    /// <summary>
    /// Lo que se ha encogido o estirado una pieza (0.34) desde su tamaño original, con los giros que ha dado desde entonces;
    /// null si está a su tamaño.
    /// </summary>
    public Affine2? ShrinkOf(int pieceId) => shrinks.TryGetValue(pieceId, out var m) && FindPiece(pieceId) is not null ? m : null;

    internal void SetShrink(int pieceId, Affine2? m)
    {
        shrinks = m is { } value ? shrinks.SetItem(pieceId, value) : shrinks.Remove(pieceId);
        Version++;
    }

    private System.Collections.Immutable.ImmutableDictionary<int, Affine2> poses = System.Collections.Immutable.ImmutableDictionary<int, Affine2>.Empty;

    /// <summary>Cómo se ha movido, girado o volteado una pieza desde que se creó (0.35). Sin moverse, la identidad.</summary>
    public Affine2 PoseOf(int pieceId) => poses.TryGetValue(pieceId, out var m) ? m : Affine2.Identity;

    internal void SetPose(int pieceId, Affine2 m)
    {
        poses = m.NearlyEquals(Affine2.Identity, 1e-12) ? poses.Remove(pieceId) : poses.SetItem(pieceId, m);
        Version++;
    }

    private System.Collections.Immutable.ImmutableDictionary<int, PieceFold> folds = System.Collections.Immutable.ImmutableDictionary<int, PieceFold>.Empty;

    /// <summary>Cómo está plegada una pieza (0.38), o null si está extendida. Solo cambia cómo se ve.</summary>
    public PieceFold? FoldOf(int pieceId) => folds.TryGetValue(pieceId, out var fold) && FindPiece(pieceId) is not null ? fold : null;

    internal void SetFold(int pieceId, PieceFold? fold)
    {
        folds = fold is null ? folds.Remove(pieceId) : folds.SetItem(pieceId, fold);
        Version++;
    }

    private SavedPosition[] positions = [];

    /// <summary>Posiciones guardadas (0.35): dónde estaba cada pieza.</summary>
    public IReadOnlyList<SavedPosition> Positions => positions;

    internal void SetPositions(IEnumerable<SavedPosition> list)
    {
        positions = list.ToArray();
        Version++;
    }

    private HashSet<int> anchored = [];

    /// <summary>¿Está anclada (0.35)? No se deja mover, girar ni voltear hasta que se suelte.</summary>
    public bool IsAnchored(int pieceId) => anchored.Contains(pieceId) && FindPiece(pieceId) is not null;

    internal void SetAnchored(IEnumerable<int> ids)
    {
        anchored = [.. ids];
        Version++;
    }

    private System.Collections.Immutable.ImmutableDictionary<int, PointInfo> pointInfos = System.Collections.Immutable.ImmutableDictionary<int, PointInfo>.Empty;
    private System.Collections.Immutable.ImmutableDictionary<int, PieceInfo> pieceInfos = System.Collections.Immutable.ImmutableDictionary<int, PieceInfo>.Empty;

    /// <summary>Número y atributos de un punto (0.37).</summary>
    public PointInfo InfoOfPoint(int pointId) => pointInfos.GetValueOrDefault(pointId, PointInfo.None);

    /// <summary>Categoría y descripción de una pieza (0.37).</summary>
    public PieceInfo InfoOfPiece(int pieceId) => pieceInfos.GetValueOrDefault(pieceId, PieceInfo.None);

    internal void SetInfo(int pointId, PointInfo info)
    {
        // Una letra puede cambiar cómo escala: lo calculado de las tallas ya no vale.
        var letters = InfoOfPoint(pointId).Attributes != info.Attributes;
        pointInfos = info == PointInfo.None ? pointInfos.Remove(pointId) : pointInfos.SetItem(pointId, info);
        if (letters) InvalidateGeometry();
        else Version++;
    }

    internal void SetInfo(int pieceId, PieceInfo info)
    {
        pieceInfos = info == PieceInfo.None ? pieceInfos.Remove(pieceId) : pieceInfos.SetItem(pieceId, info);
        Version++;
    }

    private int[] markedPoints = [];

    /// <summary>Puntos marcados con una X (Marcar punto).</summary>
    public IReadOnlyList<int> MarkedPoints => markedPoints.Length == 0 ? [] : markedPoints.Where(id => FindPoint(id) is not null).ToArray();

    internal void SetMarked(IEnumerable<int> ids)
    {
        markedPoints = ids.Distinct().ToArray();
        Version++;
    }

    /// <summary>X que van con la pieza: las que están dentro o en su borde y no son de ninguna línea.</summary>
    public IReadOnlyList<int> MarksOf(PieceEntity piece)
    {
        if (markedPoints.Length == 0) return [];
        var sew = PieceSewLine(piece);
        var closed = sew.Append(sew[0]).ToArray();
        return MarkedPoints.Where(id => !this.lines.Any(l => l.Uses(id))
            && (Polygon.Contains(sew, PointOf(id).Position) || Polyline.Closest(closed, PointOf(id).Position).Distance <= 0.05)).ToArray();
    }

    /// <summary>
    /// Piquete por la mitad del ángulo en una esquina: sale de la esquina de la línea de corte (donde se cruzan
    /// los márgenes de los dos tramos) y entra hacia la esquina del contorno.
    /// </summary>
    /// <summary>Piquete en la punta del lomo de una pieza simétrica (0.49): va por el lomo, como al verla entera.</summary>
    private (Vec2 Outer, Vec2 Inward)? FoldNotch(PieceEntity piece, int edgeIndex, bool atLineStart)
    {
        if (piece.MirrorLineId == 0 || MirrorAxis(piece) is not { } axis) return null;
        var fold = MirrorEdges(piece);
        var atStart = atLineStart != piece.Edges[edgeIndex].Reversed;
        var n = piece.Edges.Count;
        var next = atStart ? (edgeIndex - 1 + n) % n : (edgeIndex + 1) % n;
        // La esquina es la del lomo: uno de los dos tramos es lomo y el otro no.
        if (fold.Contains(edgeIndex) == fold.Contains(next)) return null;
        var side = fold.Contains(edgeIndex) ? next : edgeIndex;
        var starts = side == edgeIndex ? atStart : !atStart;
        var poly = Polyline.Dedupe(PieceEdgePolylines(piece)[side]);
        var corner = starts ? poly[0] : poly[^1];
        var tangent = starts ? (poly[1] - poly[0]).Normalized() : (poly[^1] - poly[^2]).Normalized();
        var outward = Polygon.SignedArea(PieceSewLine(piece)) >= 0 ? new Vec2(tangent.Y, -tangent.X) : new Vec2(-tangent.Y, tangent.X);
        var u = (axis.B - axis.A).Normalized();
        var along = u.Dot(outward) >= 0 ? u : u * -1;
        var lean = Math.Max(along.Dot(outward), 0.05);
        return (corner + along * (SeamAt(piece, side, starts != piece.Edges[side].Reversed ? 0 : 1) / lean), along * -1);
    }

    private (Vec2 Outer, Vec2 Inward) BisectorNotch(PieceEntity piece, int edgeIndex, bool atLineStart)
    {
        var polys = PieceEdgePolylines(piece).Select(p => Polyline.Dedupe(p)).ToArray();
        var n = polys.Length;
        var atTraversalStart = atLineStart != piece.Edges[edgeIndex].Reversed;
        var (inEdge, outEdge) = atTraversalStart ? ((edgeIndex - 1 + n) % n, edgeIndex) : (edgeIndex, (edgeIndex + 1) % n);
        var a = polys[inEdge];
        var b = polys[outEdge];
        var corner = a[^1];
        var tIn = (a[^1] - a[^2]).Normalized();
        var tOut = (b[1] - b[0]).Normalized();
        var ccw = Polygon.SignedArea(PieceSewLine(piece)) >= 0;
        Vec2 Out(Vec2 t) => ccw ? new Vec2(t.Y, -t.X) : new Vec2(-t.Y, t.X);
        var p1 = corner + Out(tIn) * SeamAt(piece, inEdge, piece.Edges[inEdge].Reversed ? 0 : 1);
        var p2 = corner + Out(tOut) * SeamAt(piece, outEdge, piece.Edges[outEdge].Reversed ? 1 : 0);
        var cross = tIn.X * tOut.Y - tIn.Y * tOut.X;
        Vec2 outer;
        if (Math.Abs(cross) < 1e-9) outer = p1;
        else
        {
            var d = p2 - p1;
            var t = (d.X * tOut.Y - d.Y * tOut.X) / cross;
            outer = p1 + tIn * t;
        }
        var inward = corner - outer;
        if (inward.Length < 1e-9) inward = (Out(tIn) + Out(tOut)) * -1;
        if (inward.Length < 1e-9) inward = Out(tIn) * -1;
        return (outer, inward.Normalized());
    }

    /// <summary>Texto de una anotación con los comodines resueltos: {pieza} = nombre, {talla} = talla base, {corte} = «Cortar 2 · Principal».</summary>
    public string AnnotationText(PieceEntity piece, Annotation annotation, string? sizeName = null)
    {
        var text = annotation.Text.Replace("{pieza}", piece.Name, StringComparison.OrdinalIgnoreCase)
            .Replace("{talla}", sizeName ?? Sizes.BaseName, StringComparison.OrdinalIgnoreCase)
            .Replace("{corte}", GebeCAD.Core.Production.Cutting.Label(this, piece) ?? "", StringComparison.OrdinalIgnoreCase);
        if (!text.Contains("{fruncido", StringComparison.OrdinalIgnoreCase)) return text;
        // Fruncido: el primero de la pieza (lo que mide ahora su tramo y su medida final).
        var gather = piece.Gathers.FirstOrDefault(g => GatherFits(piece, g));
        var (from, to) = gather is null ? ("?", "?")
            : (GebeCAD.Core.Construction.Gathers.Cm(GatherLength(piece, gather)), GebeCAD.Core.Construction.Gathers.Cm(gather.FinalMm));
        return text.Replace("{fruncido_largo}", from, StringComparison.OrdinalIgnoreCase)
            .Replace("{fruncido_final}", to, StringComparison.OrdinalIgnoreCase)
            .Replace("{fruncido}", $"Fruncir de {from} a {to} cm", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lo que mide ahora el tramo del fruncido (de su principio a su final, en el sentido de la pieza).</summary>
    public double GatherLength(PieceEntity piece, Gather gather)
    {
        var polys = PieceEdgePolylines(piece);
        return GebeCAD.Core.Construction.Gathers.GatherPath(this, piece, gather).Sum(i => Polyline.Length(polys[i]));
    }

    /// <summary>Aviso si la línea donde se cose el fruncido ya no mide su medida final (null si mide lo mismo o ya no existe).</summary>
    public string? GatherWarning(PieceEntity piece, Gather gather)
    {
        if (gather.TargetLineId is not int id || FindLine(id) is not { } line) return null;
        var length = LineLength(line);
        return Math.Abs(length - gather.FinalMm) <= 0.5 ? null
            : $"La línea donde se cose mide {GebeCAD.Core.Construction.Gathers.Cm(length)} cm y el fruncido termina en {GebeCAD.Core.Construction.Gathers.Cm(gather.FinalMm)} cm.";
    }

    /// <summary>¿Los dos extremos del fruncido son puntos del contorno de la pieza?</summary>
    public bool GatherFits(PieceEntity piece, Gather gather) =>
        gather.StartPointId != gather.EndPointId
        && new[] { gather.StartPointId, gather.EndPointId }.All(id => piece.Edges.Any(e => FindLine(e.LineId)?.Uses(id) == true));

    /// <summary>La pieza (la más reciente) cuya línea de corte contiene el punto, o null.</summary>
    public PieceEntity? PieceAt(Vec2 p)
    {
        for (var i = pieces.Count - 1; i >= 0; i--)
            if (!storedPieces.Contains(pieces[i].Id) && !IsOutOfFocus(pieces[i].Id) && Polygon.Contains(PieceCutLine(pieces[i]), p)) return pieces[i];
        return null;
    }

    /// <summary>Puntos por los que pasa la línea (sus puntos de definición), en orden.</summary>
    public IReadOnlyList<Vec2> LineVertices(LineEntity line) => line.PointIds.Select(id => PointOf(id).Position).ToArray();

    /// <summary>Polilínea que representa la línea: la recta tal cual o la curva muestreada.</summary>
    public IReadOnlyList<Vec2> LinePolyline(LineEntity line)
    {
        // La línea es inmutable: solo se reutiliza si es la misma instancia que la del documento.
        var current = ReferenceEquals(FindLine(line.Id), line);
        if (current && linePolylines.TryGetValue(line.Id, out var hit)) return hit;
        if (current && geometry.Find(line, this) is { } known) return linePolylines[line.Id] = known;
        var vertices = LineVertices(line);
        var result = LineGeometry.Sample(vertices, line.Corners);
        if (current)
        {
            linePolylines[line.Id] = result;
            geometry.Keep(line, vertices, result);
        }
        return result;
    }

    public double LineLength(LineEntity line) => Polyline.Length(LinePolyline(line));

    internal LineEntity LineOf(int id) =>
        FindLine(id) ?? throw new ArgumentException($"La línea {id} no existe.");

    internal PieceEntity PieceOf(int id) =>
        FindPiece(id) ?? throw new ArgumentException($"La pieza {id} no existe.");

    internal PointEntity PointOf(int id) =>
        FindPoint(id) ?? throw new ArgumentException($"El punto {id} no existe.");

    internal int AllocateId() => NextId++;

    internal void InsertPoint(PointEntity p)
    {
        if (FindPoint(p.Id) is not null || FindLine(p.Id) is not null || FindPiece(p.Id) is not null)
            throw new ArgumentException($"El identificador {p.Id} ya está en uso.");
        AddPointDirect(p);
        if (p.Id >= NextId) NextId = p.Id + 1;
    }

    private void AddPointDirect(PointEntity p)
    {
        points.Add(p);
        pointIndex[p.Id] = p;
        p.Owner = this;
        InvalidateGeometry();
    }

    internal void RemovePoint(int id)
    {
        if (pointIndex.Remove(id, out var p)) p.Owner = null;
        points.RemoveAll(x => x.Id == id);
        InvalidateGeometry();
    }

    internal void InsertLine(LineEntity l)
    {
        if (FindPoint(l.Id) is not null || FindLine(l.Id) is not null || FindPiece(l.Id) is not null)
            throw new ArgumentException($"El identificador {l.Id} ya está en uso.");
        AddLineDirect(l);
        if (l.Id >= NextId) NextId = l.Id + 1;
    }

    private void AddLineDirect(LineEntity l)
    {
        lines.Add(l);
        lineIndex[l.Id] = l;
        InvalidateGeometry();
    }

    internal void RemoveLine(int id)
    {
        lineIndex.Remove(id);
        lines.RemoveAll(l => l.Id == id);
        InvalidateGeometry();
    }

    internal void InsertPiece(PieceEntity p)
    {
        if (FindPoint(p.Id) is not null || FindLine(p.Id) is not null || FindPiece(p.Id) is not null)
            throw new ArgumentException($"El identificador {p.Id} ya está en uso.");
        AddPieceDirect(p);
        SeeNew(p.Id);
        if (p.Id >= NextId) NextId = p.Id + 1;
    }

    private void AddPieceDirect(PieceEntity p)
    {
        // Las piezas del documento siempre dicen su estilo: así deshacer devuelve justo el que tenían.
        if (!p.HasStyle) p = p.WithStyle(SeamStyle.None);
        pieces.Add(p);
        pieceIndex[p.Id] = p;
        InvalidateGeometry();
    }

    internal void RemovePiece(int id)
    {
        pieceIndex.Remove(id);
        pieces.RemoveAll(p => p.Id == id);
        InvalidateGeometry();
    }

    internal void ReplacePiece(PieceEntity p)
    {
        var i = pieces.FindIndex(x => x.Id == p.Id);
        if (i < 0) throw new ArgumentException($"La pieza {p.Id} no existe.");
        // Una versión nueva de la pieza que no dice nada de esquinas ni cuñas conserva las que tenía.
        if (!p.HasStyle) p = p.WithStyle(pieces[i].Style);
        pieces[i] = p;
        pieceIndex[p.Id] = p;
        InvalidateGeometry();
    }

    internal void SetPosition(int id, Vec2 position) => PointOf(id).Position = position;

    internal void ReplaceLine(LineEntity l)
    {
        var i = lines.FindIndex(x => x.Id == l.Id);
        if (i < 0) throw new ArgumentException($"La línea {l.Id} no existe.");
        lines[i] = l;
        lineIndex[l.Id] = l;
        InvalidateGeometry();
    }

    /// <summary>Foto del contenido (para deshacer una edición por lotes exactamente).</summary>
    internal sealed record State(
        (PointEntity Point, Vec2 Position, IReadOnlyList<Vec2>? Grade, string Name)[] Points,
        LineEntity[] Lines, PieceEntity[] Pieces, System.Collections.Immutable.ImmutableDictionary<int, Affine2> Shrinks, System.Collections.Immutable.ImmutableDictionary<int, Affine2> Poses,
        System.Collections.Immutable.ImmutableDictionary<int, PointInfo> PointInfos, System.Collections.Immutable.ImmutableDictionary<int, PieceInfo> PieceInfos,
        System.Collections.Immutable.ImmutableDictionary<int, PieceFold> Folds, IReadOnlyList<Alteration> Alterations);

    internal State CaptureState() =>
        new(points.Select(p => (p, p.Position, p.Grade, p.Name)).ToArray(), lines.ToArray(), pieces.ToArray(), shrinks, poses, pointInfos, pieceInfos, folds, alterations);

    internal void RestoreState(State s)
    {
        foreach (var p in points) p.Owner = null;
        points.Clear();
        pointIndex.Clear();
        foreach (var (p, position, grade, name) in s.Points)
        {
            p.Position = position;
            p.Grade = grade;
            p.Name = name;
            points.Add(p);
            pointIndex[p.Id] = p;
            p.Owner = this;
        }
        lines.Clear();
        lineIndex.Clear();
        foreach (var l in s.Lines)
        {
            lines.Add(l);
            lineIndex[l.Id] = l;
        }
        pieces.Clear();
        pieceIndex.Clear();
        foreach (var p in s.Pieces)
        {
            pieces.Add(p);
            pieceIndex[p.Id] = p;
        }
        shrinks = s.Shrinks;
        poses = s.Poses;
        pointInfos = s.PointInfos;
        pieceInfos = s.PieceInfos;
        folds = s.Folds;
        alterations = s.Alterations;
        InvalidateGeometry();
    }

    internal void RaiseChanged()
    {
        InvalidateGeometry();
        Changed?.Invoke();
    }
}
