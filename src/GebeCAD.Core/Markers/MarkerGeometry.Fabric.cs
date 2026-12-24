using System.Runtime.CompilerServices;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Markers;

/// <summary>Lo que se le permite de verdad a una pieza: lo suyo o, si no dice nada, lo de la tela.</summary>
public readonly record struct PiecePermits(bool HalfTurn, bool Flip, double MaxTiltDeg, double ExtraGapMm);

/// <summary>
/// La tela y sus reglas (0.43), como en AccuMark: cómo se tiende y cuántas piezas salen de cada una colocada, media pieza en el doblez, el sentido de las
/// prendas, los permisos de cada pieza, partir piezas y casar rayas y cuadros.
/// </summary>
public static partial class MarkerGeometry
{
    // ---------- Permisos y sentido ----------

    public static PiecePermits PermitsOf(Marker m, int pieceId)
    {
        var (o, own) = (m.Options, m.Limits.GetValueOrDefault(pieceId));
        return new PiecePermits(own?.HalfTurn ?? o.Rotate180Allowed, own?.Flip ?? o.FlipAllowed, own?.MaxTiltDeg ?? o.MaxTiltDeg, own?.ExtraGapMm ?? 0);
    }

    /// <summary>De qué prenda de su talla es esa pieza (desde 0).</summary>
    public static int GarmentOf(PatternDocument doc, Marker m, MarkerInstance instance)
    {
        var per = Math.Max(1, CopiesOf(doc, m, instance.PieceId));
        return instance.Copy * (m.Options.PerPlacement == 2 && IsShared(doc, m, instance.PieceId) ? 2 : 1) / per;
    }

    /// <summary>¿Sale ya con media vuelta al cogerla de la bandeja? Según el sentido que lleve su prenda.</summary>
    public static bool StartsRotated(PatternDocument doc, Marker m, MarkerInstance instance) => m.Options.Bundling switch
    {
        Bundling.AlternateGarments => BundleOf(doc, m, instance) % 2 == 1,
        Bundling.AlternateSizes => (Before(doc, m, instance).Sum(x => m.Quantities(x.Number).Count(q => q > 0)) + m.Quantities(MarkerBook.ModelOf(instance)).Take(instance.SizeIndex).Count(q => q > 0)) % 2 == 1,
        _ => false,
    };

    /// <summary>Los modelos que van delante del suyo.</summary>
    private static IEnumerable<MarkerModel> Before(PatternDocument doc, Marker m, MarkerInstance instance) =>
        MarkerBook.ModelOf(instance) is > 0 and var own ? ModelsIn(doc, m).TakeWhile(x => x.Number != own) : [];

    /// <summary>Qué prenda de la marcada es, contando todas desde 0: las de cada modelo, talla a talla.</summary>
    public static int BundleOf(PatternDocument doc, Marker m, MarkerInstance instance) =>
        Before(doc, m, instance).Sum(x => m.Quantities(x.Number).Sum()) + m.Quantities(MarkerBook.ModelOf(instance)).Take(instance.SizeIndex).Sum() + GarmentOf(doc, m, instance);

    /// <summary>Qué prendas de la marcada salen de esa pieza colocada, contando desde 0: una o, con la tela en dos hojas, dos. Seguidas en toda la marcada o empezando en cada modelo.</summary>
    public static IReadOnlyList<int> GarmentsOf(PatternDocument doc, Marker m, Placement p, bool perModel)
    {
        var instance = p.Instance;
        var before = BundleOf(doc, m, instance) - GarmentOf(doc, m, instance) - (perModel ? Before(doc, m, instance).Sum(x => m.Quantities(x.Number).Sum()) : 0);
        var per = Math.Max(1, CopiesOf(doc, m, instance.PieceId));
        var each = m.Options.PerPlacement == 2 && !p.Folded && IsShared(doc, m, instance.PieceId) ? 2 : 1;
        // Con las cuentas impares, de la última sale una de más: no es de ninguna prenda.
        var last = Math.Max(1, m.QuantityOf(MarkerBook.ModelOf(instance), instance.SizeIndex)) - 1;
        return [.. Enumerable.Range(0, each).Select(i => (instance.Copy * each + i) / per).Select(g => before + Math.Min(g, last)).Distinct()];
    }

    // ---------- Dos hojas ----------

    /// <summary>
    /// Con la tela en dos hojas, de cada pieza colocada salen una del derecho y otra del revés. ¿Valen las dos? Sí en un par, si la tela es igual por las
    /// dos caras o si la pieza es simétrica. Si no, sobra una y hay que colocarlas todas.
    /// </summary>
    private static bool IsShared(PatternDocument doc, Marker m, int pieceId)
    {
        var permits = PermitsOf(m, pieceId);
        return doc.ForMarkers.CutOf(pieceId) is { Pairs: true } || permits.Flip || IsSymmetric(doc, pieceId, permits.HalfTurn);
    }

    private sealed class Known
    {
        public int Version = -1;
        public readonly Dictionary<int, (bool Along, bool Across)> Symmetry = [];
        public readonly Dictionary<(int Piece, int Size, PieceRetouch? With), (Vec2[] Shape, Affine2 Map, Vec2 Size)> Shapes = [];

        /// <summary>Lo de ese patrón, tal como está ahora.</summary>
        public static Known Of(PatternDocument doc)
        {
            var saved = known.GetOrCreateValue(doc);
            if (saved.Version == doc.Version) return saved;
            saved.Symmetry.Clear();
            saved.Shapes.Clear();
            saved.Version = doc.Version;
            return saved;
        }
    }

    private static readonly ConditionalWeakTable<PatternDocument, Known> known = [];

    /// <summary>¿Es igual que su reflejo? Se mira en la talla base y con el hilo a lo largo; reflejada de principio a fin, solo si se puede dar media vuelta.</summary>
    private static bool IsSymmetric(PatternDocument doc, int pieceId, bool halfTurn)
    {
        var saved = Known.Of(doc);
        if (!saved.Symmetry.TryGetValue(pieceId, out var is_))
        {
            var shape = InstanceMap(doc, new MarkerInstance(pieceId, doc.ForMarkers.SizesOf(pieceId).BaseIndex, 0)).Shape;
            var size = Bounds(shape).Max;
            Vec2[] closed = [.. shape, shape[0]];
            bool Same(Func<Vec2, Vec2> mirror) => shape.All(v => Polyline.Closest(closed, mirror(v)).Distance < 0.5);
            is_ = (Same(v => new Vec2(v.X, size.Y - v.Y)), Same(v => new Vec2(size.X - v.X, v.Y)));
            saved.Symmetry[pieceId] = is_;
        }
        return is_.Along || (halfTurn && is_.Across);
    }

    /// <summary>Números de copia que hay que colocar de una pieza en una talla: los que ya están y, hasta completar, los primeros libres.</summary>
    private static IEnumerable<int> CopiesToPlace(PatternDocument doc, Marker m, int pieceId, int need, IReadOnlyList<Placement> placed)
    {
        if (m.Options.PerPlacement == 1 || !IsShared(doc, m, pieceId)) return Enumerable.Range(0, need);
        // De una doblada sale una; de las demás, dos.
        var folded = Math.Min(need, placed.Count(p => p.Folded));
        var count = folded + (need - folded + 1) / 2;
        var there = placed.Select(p => p.Instance.Copy).Where(c => c < need).Distinct().Order().Take(count).ToArray();
        return there.Concat(Enumerable.Range(0, need).Except(there).Take(count - there.Length)).Order();
    }

    /// <summary>Piezas de las que, con la tela en dos hojas, una de cada dos sale del revés y no vale.</summary>
    private static IEnumerable<string> Wasted(PatternDocument doc, Marker m) => m.Options.PerPlacement == 1 ? [] :
        ModelsIn(doc, m).SelectMany(x => x.Doc.PiecesOnTable.Where(p => CopiesOf(doc, m, x.IdOf(p.Id)) > 0 && !IsShared(doc, m, x.IdOf(p.Id))).Select(p => p.Name));

    // ---------- Media pieza en el doblez ----------

    /// <summary>A qué altura va el lomo de la pieza tal como entra en la tela, o null si no tiene o no va a lo largo del hilo.</summary>
    private static double? FoldAt(PatternDocument sized, PieceEntity piece, Affine2 map)
    {
        foreach (var i in piece.Internals.Where(i => i.Fold))
        {
            if (sized.FindLine(i.LineId) is not { } line) continue;
            var points = sized.LinePolyline(line);
            var (a, b) = (map.Apply(points[0]), map.Apply(points[^1]));
            if (Math.Abs(b.X - a.X) > 1 && Math.Abs(b.Y - a.Y) <= Math.Abs(b.X - a.X) * 0.01) return (a.Y + b.Y) / 2;
        }
        return null;
    }

    /// <summary>¿Se puede poner media en el doblez? Hace falta que la tela tenga doblez y que la pieza tenga línea de lomo a lo largo del hilo.</summary>
    public static bool CanFold(PatternDocument doc, Marker m, MarkerInstance instance)
    {
        if (m.Options.Spread is not (FabricSpread.Folded or FabricSpread.Tubular) || instance.Part is not null) return false;
        if (!doc.ForMarkers.Exists(instance)) return false;
        var (sized, piece) = doc.ForMarkers.Sized(instance);
        return FoldAt(sized, piece, InstanceMap(doc, instance).Map) is not null;
    }

    /// <summary>Dobla las piezas elegidas y las lleva al doblez, a la derecha de lo que ya haya allí, o las vuelve a abrir si ya lo estaban.</summary>
    public static Marker Folded(PatternDocument doc, Marker m, IReadOnlyCollection<int> chosen)
    {
        var all = chosen.Where(i => Exists(doc, m.Placements[i])).ToArray();
        var open = all.All(i => m.Placements[i].Folded);
        foreach (var i in all)
        {
            var p = m.Placements[i];
            if (!open && !CanFold(doc, m, p.Instance))
                throw new ArgumentException(m.Options.Spread is FabricSpread.Folded or FabricSpread.Tubular
                    ? $"{doc.ForMarkers.PieceOf(p.Instance.PieceId).Name} no se puede doblar: le hace falta la línea de lomo, y que vaya a lo largo del hilo."
                    : "Para poner una pieza en el doblez, la tela tiene que ir doblada a lo largo o ser tubular. Se elige en «Tela y permisos».");
            var x = BoxOf(doc, m, [p]).Min.X;
            var now = p with { Folded = !open, TiltDeg = open ? p.TiltDeg : 0, Group = 0, Offset = Vec2.Zero };
            var fitted = Fitted(doc, m, [now with { Offset = new Vec2(x, open ? p.Offset.Y : 0) }]);
            if (!open)
            {
                Wall[] shape = [MovingWall(doc, m, fitted[0])];
                Wall[] walls = [.. Walls(doc, m, [.. m.Placements.Where((o, j) => j != i && Exists(doc, o))]), .. FlawWalls(m)];
                var end = walls.Select(w => w.Max.X).DefaultIfEmpty(0).Max() + BoxOf(doc, m, fitted).Max.X + 100;
                if (walls.Any(w => Sliding.Clash(shape[0], w)) && Sliding.Escape(shape, walls, new Vec2(1, 0), end) is double by)
                    fitted = [fitted[0] with { Offset = fitted[0].Offset + new Vec2(by, 0) }];
            }
            m = With(m, [i], fitted);
        }
        return m;
    }

    /// <summary>
    /// Dónde tiene que estar una pieza doblada: contra el doblez de abajo o, girada o volteada en tubular, contra el de arriba. Doblada a lo largo, la
    /// tela solo tiene doblez abajo: con media vuelta se pone la otra mitad, que es igual, para que siga en él.
    /// </summary>
    private static Placement OnFold(PatternDocument doc, Marker m, Placement p)
    {
        if (!p.Folded) return p;
        if (m.Options.Spread == FabricSpread.Folded) p = p with { Flipped = p.Rotated180 };
        var (min, max) = BoxOf(doc, m, [p]);
        return p with { Offset = p.Offset + new Vec2(0, p.Flipped != p.Rotated180 ? m.LayWidthMm - max.Y : -min.Y) };
    }

    // ---------- Contorno ----------

    /// <summary>Se queda con lo que cumple N · p ≤ D.</summary>
    private readonly record struct Half(Vec2 N, double D)
    {
        public double Over(Vec2 v) => v.Dot(N) - D;
    }

    /// <summary>Cómo está colocada una pieza: a su sitio de partida (<c>First</c>), lo que se le quita allí si está partida o doblada, y de ahí a la tela.</summary>
    /// <remarks><c>Shape</c>: el contorno que se corta, en su sitio de partida. <c>Space</c>: con el hueco de cada lado, si lo lleva y no se corta en bloque.</remarks>
    private static (Vec2[] Shape, Vec2[]? Space, Affine2 First, Half[] Halves, Affine2 Onto) Posed(PatternDocument doc, Marker m, Placement p)
    {
        var (outline, first, size) = InstanceMap(doc, p.Instance, p.Retouch);
        var halves = HalvesOf(doc, p, first);
        var rest = Affine2.Identity;
        var shape = halves.Length > 0 ? Clipped(outline, halves) : outline;
        Vec2[]? space = null;
        if (SidesOf(m, p) is { } sides)
        {
            // Con las letras B y Q (0.54), el hueco va solo en ese trozo del borde.
            var (sized, piece) = doc.ForMarkers.Sized(p);
            var only = halves.Length > 0 ? [] : sized.SpacedStretches(piece).Select(s => (first.Apply(s.From), first.Apply(s.To))).ToArray();
            Vec2[] grown = [.. Polygon.Expanded(shape, sides.Start, sides.End, sides.Bottom, sides.Top, only)];
            if (sides.Cut) shape = grown;
            else space = grown;
        }
        if (!ReferenceEquals(shape, outline))
        {
            var box = Bounds(shape);
            (rest, size) = (Affine2.Translation(box.Min * -1), box.Max - box.Min);
        }
        if (p.Flipped) rest = rest.Then(new Affine2(1, 0, 0, -1, new Vec2(0, size.Y)));
        if (p.Rotated180) rest = rest.Then(new Affine2(-1, 0, 0, -1, size));
        if (p.TiltDeg != 0)
        {
            rest = rest.Then(Affine2.Rotation(Vec2.Zero, p.TiltDeg * Math.PI / 180));
            rest = rest.Then(Affine2.Translation(Bounds([.. shape.Select(rest.Apply)]).Min * -1));
        }
        // Lo que encoge va con la tela, no con la pieza: después de girarla.
        if (m.Options is { ShrinkLengthPct: not 0 } or { ShrinkWidthPct: not 0 }) rest = rest.Then(new Affine2(m.Options.Growth.Length, 0, 0, m.Options.Growth.Width, Vec2.Zero));
        return (shape, space, first, halves, rest.Then(Affine2.Translation(p.Offset)));
    }

    /// <summary>El hueco de cada lado de esa pieza, o null si no lleva. Por el doblez o por donde está partida, nada.</summary>
    private static SideGaps? SidesOf(Marker m, Placement p)
    {
        if (m.Limits.Count == 0 || m.Limits.GetValueOrDefault(p.Instance.PieceId)?.Sides is not { IsNone: false } sides) return null;
        if (p.Folded) sides = sides with { Bottom = 0 };
        if (p.Instance.Part is { } part)
            sides = (part.Across, part.Second) switch
            {
                (true, false) => sides with { End = 0 },
                (true, true) => sides with { Start = 0 },
                (false, false) => sides with { Top = 0 },
                (false, true) => sides with { Bottom = 0 },
            };
        return sides.IsNone ? null : sides;
    }

    /// <summary>Lo que ocupa una pieza colocada con el hueco de cada lado (0.51), o null si no lleva o si se corta así de grande.</summary>
    public static IReadOnlyList<Vec2>? SpaceOf(PatternDocument doc, Marker m, Placement p) => SpaceShape(doc, m, p);

    private static Vec2[]? SpaceShape(PatternDocument doc, Marker m, Placement p)
    {
        if (SidesOf(m, p) is null or { Cut: true }) return null;
        var posed = Posed(doc, m, p);
        return [.. posed.Space!.Select(posed.Onto.Apply)];
    }

    private static Half[] HalvesOf(PatternDocument doc, Placement p, Affine2 first)
    {
        var list = new List<Half>();
        if (p.Instance.Part is { } part)
        {
            var axis = part.Across ? new Vec2(1, 0) : new Vec2(0, 1);
            // Cada parte lleva su costura más allá del corte.
            list.Add(part.Second ? new Half(axis * -1, -(part.AtMm - part.SeamMm)) : new Half(axis, part.AtMm + part.SeamMm));
        }
        if (p.Folded)
        {
            var (sized, piece) = doc.ForMarkers.Sized(p);
            if (FoldAt(sized, piece, first) is double y) list.Add(new Half(new Vec2(0, -1), -y));
        }
        return [.. list];
    }

    private static Vec2[] Clipped(Vec2[] shape, Half[] halves)
    {
        foreach (var h in halves)
        {
            var kept = new List<Vec2>();
            for (var i = 0; i < shape.Length; i++)
            {
                var (a, b) = (shape[i], shape[(i + 1) % shape.Length]);
                var (da, db) = (h.Over(a), h.Over(b));
                if (da <= 0) kept.Add(a);
                if ((da < 0 && db > 0) || (da > 0 && db < 0)) kept.Add(a + (b - a) * (da / (da - db)));
            }
            if (kept.Count < 3) return shape; // por ahí no queda nada: se deja como estaba
            shape = [.. kept];
        }
        return shape;
    }

    /// <summary>Lo de dentro de una pieza colocada, ya en la tela y sin lo que cae fuera si está partida o doblada: costura, líneas, hilo, piquetes y taladros.</summary>
    public static IReadOnlyList<PlotPath> PlacedPaths(PatternDocument doc, Marker m, Placement p)
    {
        var (sized, piece) = doc.ForMarkers.Sized(p);
        var details = PlotDrawing.Details(sized, piece).ToList();
        var (_, _, first, halves, rest) = Posed(doc, m, p);
        // Cortada en bloque, el contorno de verdad va dentro.
        if (SidesOf(m, p) is { Cut: true }) details.Add(new PlotPath(PlotKind.Internal, sized.PieceCutLine(piece), true));
        if (halves.Length == 0)
        {
            var map = first.Then(rest);
            return [.. details.Select(d => d with { Points = [.. d.Points.Select(map.Apply)] })];
        }
        var list = new List<PlotPath>();
        foreach (var d in details)
        {
            Vec2[] points = [.. d.Points.Select(first.Apply)];
            if (d.Closed) list.Add(d with { Points = [.. Clipped(points, halves).Select(rest.Apply)] });
            else foreach (var run in Runs(points, halves)) list.Add(d with { Points = [.. run.Select(rest.Apply)] });
        }
        return list;
    }

    /// <summary>Trozos de una línea abierta que quedan dentro.</summary>
    private static IEnumerable<IReadOnlyList<Vec2>> Runs(IReadOnlyList<Vec2> line, Half[] halves)
    {
        var run = new List<Vec2>();
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            var (from, to) = (0.0, 1.0);
            foreach (var h in halves)
            {
                var (da, db) = (h.Over(a), h.Over(b));
                if (da > 0 && db > 0) (from, to) = (1, 0);
                else if (da > 0) from = Math.Max(from, da / (da - db));
                else if (db > 0) to = Math.Min(to, da / (da - db));
            }
            if (from >= to)
            {
                if (run.Count > 1) yield return run;
                run = [];
                continue;
            }
            if (from > 0 || run.Count == 0)
            {
                if (run.Count > 1) yield return run;
                run = [a + (b - a) * from];
            }
            run.Add(a + (b - a) * to);
            if (to < 1)
            {
                yield return run;
                run = [];
            }
        }
        if (run.Count > 1) yield return run;
    }

    /// <summary>« (parte 1)» en las partidas, « (media)» en la del doblez, y nada en las demás.</summary>
    public static string PartName(Placement p) => p.Instance.Part is { } part ? part.Second ? " (parte 2)" : " (parte 1)" : p.Folded ? " (media)" : "";

    /// <summary>Cómo va la tela, o null si va como siempre.</summary>
    public static string? SpreadName(FabricSpread spread) => spread switch
    {
        FabricSpread.FaceToFace => "enfrentada",
        FabricSpread.Folded => "doblada a lo largo",
        FabricSpread.Tubular => "tubular",
        _ => null,
    };

    /// <summary>Dónde caen las rayas entre 0 y <paramref name="end"/>.</summary>
    public static IEnumerable<double> Lines(double repeat, double offset, double end)
    {
        if (repeat <= 0) yield break;
        for (var i = 0L; ; i++)
        {
            var at = offset - Math.Floor(offset / repeat) * repeat + i * repeat;
            if (at > end + 1e-6) yield break;
            yield return at;
        }
    }

    // ---------- Partir ----------

    /// <summary>Lo que mide la pieza tal como entra en la tela.</summary>
    public static Vec2 SizeOf(PatternDocument doc, Placement p) => InstanceMap(doc, p.Instance, p.Retouch).Size;

    /// <summary>
    /// Parte una pieza colocada, a esa distancia de su principio (<paramref name="across"/>) o de su borde de abajo, y añade la costura a los dos lados del
    /// corte. Las dos partes se quedan donde estaba, separadas lo justo para no montarse.
    /// </summary>
    public static Marker SplitPiece(PatternDocument doc, Marker m, int index, bool across, double atMm, double seamMm)
    {
        var p = m.Placements[index];
        if (p.Instance.Part is not null) throw new ArgumentException("Esta pieza ya está partida. Júntala antes para partirla por otro sitio.");
        if (p.Folded) throw new ArgumentException("Una pieza puesta en el doblez no se puede partir. Ábrela antes.");
        if (p.Group > 0) throw new ArgumentException("Esta pieza está unida a otras. Sepárala antes de partirla.");
        if (!double.IsFinite(seamMm) || seamMm < 0 || seamMm > 200) throw new ArgumentException("La costura debe estar entre 0 y 20 cm.");
        var size = SizeOf(doc, p);
        var length = across ? size.X : size.Y;
        if (!double.IsFinite(atMm) || atMm < 5 || atMm > length - 5) throw new ArgumentException($"La pieza mide {Cm(length)} por ahí: escribe una medida que deje algo a los dos lados.");
        var low = new PiecePart(across, atMm, seamMm, false);
        var axis = Oriented(p, across ? new Vec2(1, 0) : new Vec2(0, 1));
        var parts = new[] { low, low with { Second = true } }.Select(part =>
        {
            var now = p with { Instance = p.Instance with { Part = part }, Offset = Vec2.Zero };
            return now with { Offset = SameSpot(doc, m, p, now) + axis * (part.Second ? 2 * seamMm + m.Options.GapMm + 2 * PermitsOf(m, p.Instance.PieceId).ExtraGapMm : 0) };
        }).ToArray();
        var fitted = Fitted(doc, m, parts);
        return m with
        {
            Placements = [.. m.Placements.SelectMany((x, i) => i == index ? fitted : [x])],
            Splits = new Dictionary<MarkerInstance, PiecePart>(m.Splits) { [p.Instance] = low },
        };
    }

    /// <summary>Vuelve a juntar una pieza partida: queda entera donde estaba la parte elegida.</summary>
    public static Marker JoinPiece(PatternDocument doc, Marker m, int index)
    {
        var p = m.Placements[index];
        if (p.Instance.Part is null) throw new ArgumentException("Esta pieza no está partida.");
        var whole = p with { Instance = p.Instance.Whole, Offset = Vec2.Zero, Group = 0 };
        whole = whole with { Offset = SameSpot(doc, m, p, whole) };
        return m with
        {
            Placements = [.. m.Placements.Where((x, i) => i != index && x.Instance.Whole != p.Instance.Whole), Fitted(doc, m, [whole])[0]],
            Splits = m.Splits.Where(s => s.Key != p.Instance.Whole).ToDictionary(s => s.Key, s => s.Value),
        };
    }

    /// <summary>Dónde va <paramref name="now"/> (sin mover) para que cada punto suyo caiga donde caía en <paramref name="before"/>.</summary>
    private static Vec2 SameSpot(PatternDocument doc, Marker m, Placement before, Placement now) => PlacedMap(doc, m, before).Apply(Vec2.Zero) - PlacedMap(doc, m, now).Apply(Vec2.Zero);

    /// <summary>Una dirección de la pieza tal como entra, vista en la tela con su giro y su volteo.</summary>
    private static Vec2 Oriented(Placement p, Vec2 v)
    {
        if (p.Flipped) v = new Vec2(v.X, -v.Y);
        if (p.Rotated180) v *= -1;
        return p.TiltDeg == 0 ? v : Affine2.Rotation(Vec2.Zero, p.TiltDeg * Math.PI / 180).Linear(v);
    }

    // ---------- Casar ----------

    /// <summary>Línea de casado de una pieza colocada: si va a lo largo de la tela (casa a lo ancho), dónde está y su número.</summary>
    public readonly record struct MatchMark(bool Along, double AtMm, int Number, Vec2 From, Vec2 To);

    /// <summary>Lo que puede irse una línea de casado de su raya sin que se note (mm).</summary>
    private const double MatchTolerance = 0.3;

    /// <summary>Líneas de casado de una pieza colocada, las que van a lo largo o a través y tienen raya en la tela.</summary>
    public static IReadOnlyList<MatchMark> MarksOf(PatternDocument doc, Marker m, Placement p)
    {
        var (own, id) = doc.ForMarkers.Of(p.Instance.PieceId);
        if (own.Order is not { MatchLines.Count: > 0 } order || m.Options.Pattern == FabricPattern.None) return [];
        var list = new List<MatchMark>();
        PatternDocument? sized = null;
        foreach (var line in order.MatchLines.Where(l => l.PieceId == id))
        {
            sized ??= doc.ForMarkers.Sized(p).Doc;
            if (sized.FindLine(line.LineId) is not { } entity) continue;
            var points = sized.LinePolyline(entity);
            var map = PlacedMap(doc, m, p);
            var (a, b) = (map.Apply(points[0]), map.Apply(points[^1]));
            var d = b - a;
            if (d.Length < 1) continue;
            var along = Math.Abs(d.Y) < Math.Abs(d.X) * 0.1;
            if (!along && Math.Abs(d.X) >= Math.Abs(d.Y) * 0.1) continue;
            if ((along ? m.Options.Pattern.StripeMm : m.Options.Pattern.PlaidMm) <= 0) continue;
            list.Add(new MatchMark(along, along ? (a.Y + b.Y) / 2 : (a.X + b.X) / 2, line.Number, a, b));
        }
        return list;
    }

    /// <summary>
    /// Lo que hay que mover la pieza (con signo, lo menos posible) para que esa línea case: con la raya de la tela si su número es 0, o con la línea del
    /// mismo número de otra pieza de su prenda, si ya está colocada. Null si no tiene con quién.
    /// </summary>
    private static double? OffBy(PatternDocument doc, Marker m, Placement p, MatchMark mark, IEnumerable<Placement> others)
    {
        var pattern = m.Options.Pattern;
        var (repeat, target) = mark.Along ? (pattern.StripeMm, pattern.StripeOffsetMm) : (pattern.PlaidMm, pattern.PlaidOffsetMm);
        if (mark.Number > 0)
        {
            var garment = GarmentOf(doc, m, p.Instance);
            double? with = null;
            foreach (var o in others)
            {
                if (o.Instance.SizeIndex != p.Instance.SizeIndex || MarkerBook.ModelOf(o.Instance) != MarkerBook.ModelOf(p.Instance) || GarmentOf(doc, m, o.Instance) != garment) continue;
                foreach (var x in MarksOf(doc, m, o))
                    if (x.Along == mark.Along && x.Number == mark.Number) with ??= x.AtMm;
                if (with is not null) break;
            }
            if (with is not double at) return null;
            target = at;
        }
        return -Math.IEEERemainder(mark.AtMm - target, repeat);
    }

    /// <summary>Lo que le falta a un grupo para casar a lo largo (X) y a lo ancho (Y): lo manda la primera pieza que tenga línea.</summary>
    private static (double? X, double? Y) Missing(PatternDocument doc, Marker m, IReadOnlyList<Placement> block, IReadOnlyList<Placement> others)
    {
        double? x = null, y = null;
        if (m.Options.Pattern == FabricPattern.None || !doc.ForMarkers.Models.Any(d => d.Doc.Order is { MatchLines.Count: > 0 })) return (x, y);
        foreach (var p in block)
            foreach (var mark in MarksOf(doc, m, p))
                if (OffBy(doc, m, p, mark, others) is double off)
                {
                    if (mark.Along) y ??= off;
                    else x ??= off;
                }
        return (x, y);
    }

    /// <summary>La pieza o el grupo, en el sitio más cercano en el que casa (si no hay nada que casar, donde está).</summary>
    public static IReadOnlyList<Placement> Snapped(PatternDocument doc, Marker m, IReadOnlyList<Placement> block, IReadOnlyList<Placement> others)
    {
        var (x, y) = Missing(doc, m, block, others);
        if (x is null && y is null) return block;
        if (block.Any(p => p.Folded)) y = null; // en el doblez no se puede mover a lo ancho
        var pattern = m.Options.Pattern;
        var (min, max) = BoxOf(doc, m, block);
        var by = new Vec2(x ?? 0, y ?? 0);
        // Sin salirse: una raya más adentro.
        if (min.X + by.X < -Tol) by += new Vec2(pattern.PlaidMm, 0);
        if (min.Y + by.Y < m.Options.LowSelvedgeMm - Tol) by += new Vec2(0, pattern.StripeMm);
        if (max.Y + by.Y > m.LayWidthMm - m.Options.HighSelvedgeMm + Tol && min.Y + by.Y - pattern.StripeMm >= m.Options.LowSelvedgeMm - Tol) by -= new Vec2(0, pattern.StripeMm);
        return Shift(block, by);
    }

    /// <summary>
    /// Después de arrimar: retrocede lo justo para que case, sin montarse en nada. Si en unas cuantas rayas no hay sitio, se queda arrimada y sale en rojo.
    /// </summary>
    private static IReadOnlyList<Placement> BackToMatch(PatternDocument doc, Marker m, IReadOnlyList<Placement> block, IReadOnlyList<Placement> others, Wall[] walls, int dx, int dy)
    {
        var (x, y) = Missing(doc, m, block, others);
        if (x is null && y is null) return block;
        var pattern = m.Options.Pattern;
        if (block.Any(p => p.Folded)) y = null;
        IEnumerable<double> Steps(double? off, int way, double repeat)
        {
            if (off is not double o) return [0.0];
            if (Math.Abs(o) < 1e-6) o = 0;
            if (way == 0) return Enumerable.Range(0, 9).Select(i => o + (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * repeat).OrderBy(Math.Abs);
            var back = o * -way < 0 ? o - way * repeat : o; // contra la dirección en que se ha arrimado
            return Enumerable.Range(0, 12).Select(i => back - way * i * repeat);
        }
        Wall[] shapes = [.. block.Select(p => MovingWall(doc, m, p))];
        var (min, max) = Box(shapes.Select(s => s.Body));
        double[] ys = [.. Steps(y, dy, pattern.StripeMm)];
        foreach (var (bx, by) in Steps(x, dx, pattern.PlaidMm).SelectMany((a, i) => ys.Select((b, j) => (a, b, i + j))).OrderBy(t => t.Item3).Select(t => (t.a, t.b)))
        {
            if (min.X + bx < -Tol || min.Y + by < m.Options.LowSelvedgeMm - Tol || max.Y + by > m.LayWidthMm - m.Options.HighSelvedgeMm + Tol) continue;
            var step = new Vec2(bx, by);
            if (step == Vec2.Zero) return block;
            if (shapes.Select(s => s.Moved(step)).All(s => walls.All(w => !Sliding.Clash(s, w)))) return Shift(block, step);
        }
        return block;
    }

    private static Wall MovingWall(PatternDocument doc, Marker m, Placement p) => WallOf(doc, m, p, 0);

    private static Wall StandingWall(PatternDocument doc, Marker m, Placement p) => WallOf(doc, m, p, m.Options.GapMm);

    private static Wall WallOf(PatternDocument doc, Marker m, Placement p, double gap)
    {
        var posed = Posed(doc, m, p);
        Vec2[] shape = [.. posed.Shape.Select(posed.Onto.Apply)];
        gap += PermitsOf(m, p.Instance.PieceId).ExtraGapMm;
        return posed.Space is { } space ? new Wall([.. space.Select(posed.Onto.Apply)], gap, shape) : new Wall(shape, gap);
    }

    // ---------- Alinear, abrir un hueco y repetir ----------

    /// <summary>
    /// Alinea lo elegido con la primera pieza: por la izquierda o la derecha (<paramref name="dx"/>) o por abajo o arriba (<paramref name="dy"/>). El orden
    /// de <paramref name="chosen"/> cuenta: la primera no se mueve.
    /// </summary>
    public static Marker Aligned(PatternDocument doc, Marker m, IReadOnlyList<int> chosen, int dx, int dy)
    {
        if (chosen.Count < 2) throw new ArgumentException("Elige dos piezas o más. Se alinean con la primera que elijas.");
        var first = WithGroups(m, [chosen[0]]);
        var target = BoxOf(doc, m, first.Select(i => m.Placements[i]));
        foreach (var unit in Units(doc, m, chosen.Where(i => !first.Contains(i))))
        {
            Placement[] block = [.. unit.Select(i => m.Placements[i])];
            var box = BoxOf(doc, m, block);
            var by = new Vec2(dx < 0 ? target.Min.X - box.Min.X : dx > 0 ? target.Max.X - box.Max.X : 0, dy < 0 ? target.Min.Y - box.Min.Y : dy > 0 ? target.Max.Y - box.Max.Y : 0);
            m = With(m, unit, Fitted(doc, m, Shift(block, by)));
        }
        return m;
    }

    /// <summary>Las piezas que quedan a la derecha de una, para moverlas juntas y abrir un hueco.</summary>
    public static IReadOnlyList<int> RightOf(PatternDocument doc, Marker m, int index)
    {
        var edge = BoxOf(doc, m, [m.Placements[index]]).Max.X;
        return [.. Enumerable.Range(0, m.Placements.Count).Where(i => i != index && Exists(doc, m.Placements[i]) && BoxOf(doc, m, [m.Placements[i]]) is var b && (b.Min.X + b.Max.X) / 2 > edge)];
    }

    /// <summary>La misma marcada otra vez detrás, con el doble de prendas. Con rayas a través, se corre hasta que vuelven a caer igual, y si hay zonas malas, hasta que no pisa ninguna.</summary>
    public static Marker Repeated(PatternDocument doc, Marker m)
    {
        var placed = ValidPlacements(doc, m);
        if (placed.Count == 0) throw new ArgumentException("Todavía no hay nada colocado que repetir.");
        var by = Length(doc, m) + m.Options.GapMm;
        if (m.Options.Pattern.PlaidMm > 0) by = Math.Ceiling(by / m.Options.Pattern.PlaidMm - 1e-9) * m.Options.Pattern.PlaidMm;
        if (m.Flaws.Count > 0)
        {
            Vec2[][] shapes = [.. placed.Select(p => ShapeOf(doc, m, p))];
            bool Hits(double x) => shapes.Any(s => m.Flaws.Any(f => Overlaps([.. s.Select(v => v + new Vec2(x, 0))], f.Outline)));
            var end = m.Flaws.Max(f => f.Max.X) + 1;
            while (by < end && Hits(by)) by += m.Options.Pattern.PlaidMm > 0 ? m.Options.Pattern.PlaidMm : 10;
        }
        var groups = placed.Max(p => p.Group);
        MarkerInstance Next(MarkerInstance i) => i with { Copy = i.Copy + m.QuantityOf(MarkerBook.ModelOf(i), i.SizeIndex) * CopiesOf(doc, m, i.PieceId) };
        var splits = new Dictionary<MarkerInstance, PiecePart>(m.Splits);
        foreach (var (whole, part) in m.Splits) splits[Next(whole)] = part;
        return m with
        {
            SizeQuantities = [.. m.SizeQuantities.Select(q => q * 2)],
            GuestQuantities = m.GuestQuantities.ToDictionary(g => g.Key, g => (IReadOnlyList<int>)[.. g.Value.Select(q => q * 2)]),
            Placements = [.. m.Placements, .. placed.Select(p => p with { Instance = Next(p.Instance), Offset = p.Offset + new Vec2(by, 0), Group = p.Group == 0 ? 0 : p.Group + groups })],
            Splits = splits,
        };
    }
}
