using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Dar la vuelta a la marcada, líneas de guía, retocar una sola pieza y medir (0.51), como en AccuMark.</summary>
public static partial class MarkerGeometry
{
    // ---------- Dar la vuelta ----------

    /// <summary>
    /// La marcada entera, reflejada: de punta a punta (<paramref name="ends"/>), de orillo a orillo (<paramref name="sides"/>) o las dos cosas, que es media
    /// vuelta. Las líneas de guía van con ella; las zonas malas y las rayas son de la tela y se quedan donde están.
    /// </summary>
    public static Marker Mirrored(PatternDocument doc, Marker m, bool ends, bool sides)
    {
        if (!ends && !sides) return m;
        if (sides && m.Options.Spread == FabricSpread.Folded && m.Placements.Any(p => p.Folded))
            throw new ArgumentException("Hay piezas en el doblez, y con la tela doblada a lo largo solo lo hay abajo: dale la vuelta de punta a punta, o abre antes esas piezas.");
        var (length, width) = (Length(doc, m), m.LayWidthMm);
        var map = new Affine2(ends ? -1 : 1, 0, 0, sides ? -1 : 1, new Vec2(ends ? length : 0, sides ? width : 0));
        // Reflejada de punta a punta es volteada y con media vuelta; con los dos espejos, solo media vuelta.
        Placement Turned(Placement p)
        {
            if (!Exists(doc, p)) return p;
            var now = p with { Flipped = p.Flipped ^ (ends != sides), Rotated180 = p.Rotated180 ^ ends, TiltDeg = ends != sides && p.TiltDeg != 0 ? -p.TiltDeg : p.TiltDeg, Offset = Vec2.Zero };
            return now with { Offset = PlacedMap(doc, m, p).Then(map).Apply(Vec2.Zero) - PlacedMap(doc, m, now).Apply(Vec2.Zero) };
        }
        return m with
        {
            Placements = [.. m.Placements.Select(Turned)],
            Guides = [.. m.Guides.Select(g => g with { From = map.Apply(g.From), To = g.Kind == GuideKind.Free ? map.Apply(g.To) : g.To })],
        };
    }

    // ---------- Líneas de guía ----------

    /// <summary>La mitad de lo que ocupa una línea de guía al arrimar (mm): nada que se note.</summary>
    private const double GuideHalf = 0.01;

    private static IEnumerable<Wall> GuideWalls(Marker m) => m.Guides.Select(g =>
    {
        // La que va a lo largo no acaba: también para las que se pongan más allá.
        var (a, b) = g.Ends(m.LayWidthMm, 1_000_000);
        var side = (b - a).Normalized() is var d ? new Vec2(-d.Y, d.X) * GuideHalf : default;
        return new Wall([a - side, b - side, b + side, a + side], 0);
    });

    /// <summary>¿Queda pieza a los dos lados de la línea? Tocarla no es cruzarla.</summary>
    private static bool Crosses(Vec2[] shape, Wall guide)
    {
        var d = (guide.Shape[1] - guide.Shape[0]).Normalized();
        var side = new Vec2(-d.Y, d.X) * 0.1;
        return Overlaps(shape, guide.Moved(side).Shape) && Overlaps(shape, guide.Moved(side * -1).Shape);
    }

    /// <summary>Con una línea de guía más. Las piezas que cruza van a la bandeja; dice cuántas.</summary>
    public static (Marker Marker, int Gone) WithGuide(PatternDocument doc, Marker m, MarkerGuide guide)
    {
        guide = guide with { Text = guide.Text.Trim() };
        if (guide.Validate(m.LayWidthMm) is { } error) throw new ArgumentException(error);
        var line = GuideWalls(m with { Guides = [guide] }).First();
        var crossed = WithGroups(m, Enumerable.Range(0, m.Placements.Count).Where(i => Exists(doc, m.Placements[i]) && Crosses(ShapeOf(doc, m, m.Placements[i]), line))).ToHashSet();
        return (m with { Guides = [.. m.Guides, guide], Placements = [.. m.Placements.Where((_, i) => !crossed.Contains(i))] }, crossed.Count);
    }

    /// <summary>
    /// Dónde se propone la línea: de orillo a orillo, al final de lo que hay; a lo largo, por la mitad de la tela o, si ya hay una ahí, por la mitad de lo que
    /// queda debajo.
    /// </summary>
    public static double GuideAt(PatternDocument doc, Marker m, GuideKind kind)
    {
        if (kind == GuideKind.Across) return Length(doc, m);
        var low = m.Guides.Where(g => g.Kind == GuideKind.Along).Select(g => g.From.Y).DefaultIfEmpty(m.LayWidthMm).Min();
        return low / 2;
    }

    // ---------- Retocar una pieza ----------

    /// <summary>
    /// Hace un arreglo solo a esas piezas de la marcada, para que quepan o para una prenda concreta. El patrón no cambia. Con cero se le quita. Cada una se
    /// queda en su sitio.
    /// </summary>
    public static Marker Retouched(PatternDocument doc, Marker m, IReadOnlyCollection<int> chosen, string alteration, double amountMm)
    {
        if (!double.IsFinite(amountMm) || Math.Abs(amountMm) > SpecialSizes.MaxAmountMm) throw new ArgumentException($"Escribe cuánto, hasta {Cm(SpecialSizes.MaxAmountMm)}.");
        foreach (var i in chosen.Where(i => Exists(doc, m.Placements[i])))
        {
            var p = m.Placements[i];
            var (own, id) = doc.ForMarkers.Of(p.Instance.PieceId);
            var name = own.PieceOf(id).Name;
            if (own.Alterations.FirstOrDefault(a => a.Name == alteration) is not { } rule) throw new ArgumentException($"El patrón de {name} no tiene ningún arreglo que se llame «{alteration}».");
            if (!own.PieceOf(id).Edges.SelectMany(e => own.LineOf(e.LineId).PointIds).Any(rule.Points.ContainsKey)) throw new ArgumentException($"«{alteration}» no mueve ningún punto de {name}.");
            if (p.Instance.Part is not null) throw new ArgumentException($"{name} está partida. Júntala antes de retocarla.");
            var amounts = new Dictionary<string, double>(p.Retouch?.Amounts ?? new Dictionary<string, double>()) { [alteration] = amountMm };
            if (amountMm == 0) amounts.Remove(alteration);
            var (min, max) = BoxOf(doc, m, [p]);
            var now = p with { Retouch = amounts.Count == 0 ? null : new PieceRetouch(amounts) };
            // Por la izquierda no se mueve: crece hacia donde hay sitio. A lo ancho, centrada donde estaba.
            var (low, high) = BoxOf(doc, m, [now]);
            m = With(m, [i], Fitted(doc, m, [now with { Offset = now.Offset + new Vec2(min.X - low.X, (min.Y + max.Y - low.Y - high.Y) / 2) }]));
        }
        return m;
    }

    /// <summary>Los arreglos que mueven algún punto de esa pieza.</summary>
    public static IReadOnlyList<string> RetouchesFor(PatternDocument doc, int pieceId)
    {
        var (own, id) = doc.ForMarkers.Of(pieceId);
        if (own.Alterations.Count == 0 || own.FindPiece(id) is not { } piece) return [];
        var points = piece.Edges.SelectMany(e => own.LineOf(e.LineId).PointIds).ToHashSet();
        return [.. own.Alterations.Where(a => a.Points.Keys.Any(points.Contains)).Select(a => a.Name)];
    }

    // ---------- Medir ----------

    /// <summary>
    /// El punto al que se engancha al medir: la esquina de una pieza que esté a mano, si no, el borde de una pieza, el de la tela o una línea de guía, y si no
    /// hay nada cerca, el mismo sitio.
    /// </summary>
    public static Vec2 SnapPoint(PatternDocument doc, Marker m, Vec2 at, double toleranceMm)
    {
        var shapes = ValidPlacements(doc, m).Select(p => ShapeOf(doc, m, p)).Where(s =>
        {
            var (min, max) = Bounds(s);
            return at.X > min.X - toleranceMm && at.X < max.X + toleranceMm && at.Y > min.Y - toleranceMm && at.Y < max.Y + toleranceMm;
        }).ToArray();
        (Vec2 At, double Far)? best = null;
        void Try(Vec2 v)
        {
            var far = v.DistanceTo(at);
            if (far <= toleranceMm && (best is null || far < best.Value.Far)) best = (v, far);
        }
        // Las esquinas de verdad: los puntos de en medio de una curva no lo son.
        foreach (var s in shapes)
            for (var i = 0; i < s.Length; i++)
            {
                var (a, b) = (s[i] - s[(i + s.Length - 1) % s.Length], s[(i + 1) % s.Length] - s[i]);
                if (Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b))) > 0.2) Try(s[i]);
            }
        if (best is { } corner) return corner.At;
        foreach (var s in shapes) Try(Polyline.Closest([.. s, s[0]], at).Point);
        if (at.X >= -toleranceMm)
            foreach (var y in new[] { 0, m.LayWidthMm }) Try(new Vec2(Math.Max(at.X, 0), y));
        if (at.Y >= -toleranceMm && at.Y <= m.LayWidthMm + toleranceMm) Try(new Vec2(0, Math.Clamp(at.Y, 0, m.LayWidthMm)));
        foreach (var g in m.Guides) Try(Polyline.Closest(g.Ends(m.LayWidthMm, 1_000_000) is var (a, b) ? [a, b] : [], at).Point);
        return best?.At ?? at;
    }

    /// <summary>Lo que hay entre dos piezas colocadas por donde más cerca están, y de dónde a dónde.</summary>
    public static (double Distance, Vec2 From, Vec2 To) Between(PatternDocument doc, Marker m, int one, int other) =>
        Measurements.Closest(ShapeOf(doc, m, m.Placements[one]), true, ShapeOf(doc, m, m.Placements[other]), true);
}
