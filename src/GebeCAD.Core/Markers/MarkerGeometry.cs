using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Markers;

/// <summary>Datos de la marcada (0.21). Capas y tela total solo con orden de producción.</summary>
public sealed record MarkerStats(double LengthMm, double EfficiencyPct, int Garments, double PerGarmentMm, int? Plies, double? TotalFabricMm, IReadOnlyList<string> Warnings);

/// <summary>Cálculos de la marcada: piezas pedidas, formas colocadas, solapes, largo, aprovechamiento y arrimado.</summary>
public static partial class MarkerGeometry
{
    private const double Tol = 0.01;

    /// <summary>
    /// Cuántas de esa pieza lleva cada prenda en esta marcada: las escritas o, si no se han cambiado, las del modelo (ninguna si es de otro tejido).
    /// Las piezas sin tejido van con el primero, para no olvidarlas.
    /// </summary>
    public static int CopiesOf(PatternDocument doc, Marker m, int pieceId)
    {
        if (m.PieceCopies.TryGetValue(pieceId, out var written)) return written;
        if (!doc.ForMarkers.Carries(pieceId)) return 0;
        if (MarkerBook.IsOurs(pieceId) && doc.Model.Fabrics.Count == 0) return 1;
        return m.Fabric.Length == 0 || doc.ForMarkers.FabricOf(pieceId) == m.Fabric ? doc.ForMarkers.CutOf(pieceId)?.Quantity ?? 1 : 0;
    }

    /// <summary>
    /// Todas las piezas que hay que colocar: pieza × talla × copias. Con la tela en dos hojas (0.43), la mitad; las partidas, en sus dos partes.
    /// </summary>
    public static IReadOnlyList<MarkerInstance> RequiredInstances(PatternDocument doc, Marker m)
    {
        var list = new List<MarkerInstance>();
        var placed = m.Options.PerPlacement == 1 ? null : ValidPlacements(doc, m).ToLookup(p => (p.Instance.PieceId, p.Instance.SizeIndex));
        foreach (var model in doc.ForMarkers.Models)
        foreach (var piece in model.Doc.PiecesOnTable)
        {
            var id = model.IdOf(piece.Id);
            var copies = CopiesOf(doc, m, id);
            if (copies == 0) continue;
            for (var k = 0; k < model.Doc.CutSizes.Count; k++)
                if (GebeCAD.Core.Production.Cutting.CutsInSize(model.Doc, piece.Id, k, model.Variant))
                    foreach (var c in CopiesToPlace(doc, m, id, m.QuantityOf(model.Number, k) * copies, placed is null ? [] : [.. placed[(id, k)]]))
                    {
                        var instance = new MarkerInstance(id, k, c);
                        if (m.Splits.Count > 0 && m.Splits.TryGetValue(instance, out var part))
                        {
                            list.Add(instance with { Part = part });
                            list.Add(instance with { Part = part with { Second = true } });
                        }
                        else list.Add(instance);
                    }
        }
        return list;
    }

    /// <summary>Los modelos que tienen alguna pieza en esta marcada. El nuestro va siempre.</summary>
    public static IReadOnlyList<MarkerModel> ModelsIn(PatternDocument doc, Marker m) =>
        [.. doc.ForMarkers.Models.Where(x => x.Number == 0 || (m.Quantities(x.Number).Any(q => q > 0) && x.Doc.PiecesOnTable.Any(p => CopiesOf(doc, m, x.IdOf(p.Id)) > 0)))];

    /// <summary>Piezas pedidas que aún no están colocadas (la bandeja).</summary>
    public static IReadOnlyList<MarkerInstance> Unplaced(PatternDocument doc, Marker m)
    {
        var placed = ValidPlacements(doc, m).Select(p => p.Instance).ToHashSet();
        return RequiredInstances(doc, m).Where(i => !placed.Contains(i)).ToArray();
    }

    /// <summary>Colocaciones cuya pieza y talla siguen existiendo (las demás se ignoran).</summary>
    public static IReadOnlyList<Placement> ValidPlacements(PatternDocument doc, Marker m) =>
        m.Placements.Where(p => Exists(doc, p)).ToArray();

    /// <summary>
    /// Línea de corte de la pieza en su talla, girada para que su hilo vaya a lo largo de la tela (hacia +X) y con la
    /// esquina inferior izquierda en (0, 0).
    /// </summary>
    public static IReadOnlyList<Vec2> InstanceShape(PatternDocument doc, Marker m, MarkerInstance instance)
    {
        return ShapeOf(doc, m, new Placement(instance, Vec2.Zero, false, false));
    }

    /// <summary>Cómo pasa la pieza del patrón a su sitio de partida en la marcada: hilo a lo largo y esquina en (0, 0). Con su contorno ya allí y lo que ocupa.</summary>
    private static (Vec2[] Shape, Affine2 Map, Vec2 Size) InstanceMap(PatternDocument doc, MarkerInstance instance, PieceRetouch? with = null)
    {
        // Se piden muchas veces seguidas: se guardan hasta que cambia algo.
        var saved = Known.Of(doc);
        if (saved.Shapes.TryGetValue((instance.PieceId, instance.SizeIndex, with), out var ready)) return ready;
        var (sized, piece) = doc.ForMarkers.Sized(instance, with);
        var cut = sized.PieceCutLine(piece);
        var g = sized.FacingOf(piece); // el hilo, o la recta de sus dos puntos F
        var angle = g.Length > 1e-9 ? -Math.Atan2(g.Y, g.X) : 0;
        var turn = Math.Abs(angle) < 1e-12 ? Affine2.Identity : Affine2.Rotation(Vec2.Zero, angle);
        var (min, max) = Bounds([.. cut.Select(turn.Apply)]);
        var map = turn.Then(Affine2.Translation(min * -1));
        return saved.Shapes[(instance.PieceId, instance.SizeIndex, with)] = ([.. cut.Select(map.Apply)], map, max - min);
    }

    /// <summary>
    /// Del patrón (en su talla) a donde está colocada la pieza en la tela, con su giro y su volteo. Lleva lo que va dentro de la pieza (0.41):
    /// piquetes, taladros, hilo y líneas.
    /// </summary>
    public static Affine2 PlacedMap(PatternDocument doc, Marker m, Placement p)
    {
        var posed = Posed(doc, m, p);
        return posed.First.Then(posed.Onto);
    }

    /// <summary>Sentido del hilo de la pieza colocada (grados): 0 = a lo largo, 180 = al revés (girada), más lo que vaya inclinada.</summary>
    public static double GrainAngle(PatternDocument doc, Placement p) => (p.Rotated180 ? 180 : 0) + p.TiltDeg;

    public static IReadOnlyList<Vec2> PlacedShape(PatternDocument doc, Marker m, Placement p) => ShapeOf(doc, m, p);

    private static Vec2[] ShapeOf(PatternDocument doc, Marker m, Placement p)
    {
        var (own, _, _, _, onto) = Posed(doc, m, p);
        var shape = new Vec2[own.Length];
        for (var i = 0; i < shape.Length; i++) shape[i] = onto.Apply(own[i]);
        return shape;
    }

    /// <summary>
    /// Pieza a borde: distancia de la pieza colocada a cada borde de la marcada (orillo de abajo y de arriba,
    /// inicio y final de la marcada).
    /// </summary>
    public static (double Bottom, double Top, double Start, double End) EdgeDistances(PatternDocument doc, Marker m, int index)
    {
        var shape = PlacedShape(doc, m, m.Placements[index]);
        return (shape.Min(v => v.Y), m.LayWidthMm - shape.Max(v => v.Y), shape.Min(v => v.X), Length(doc, m) - shape.Max(v => v.X));
    }

    /// <summary>Pieza a pieza en la marcada: la pieza colocada más cercana y a qué distancia (null si no hay otra).</summary>
    public static (int Index, double Distance)? NearestPiece(PatternDocument doc, Marker m, int index)
    {
        var shape = ShapeOf(doc, m, m.Placements[index]);
        var around = Bounds(shape);
        (int Index, double Distance)? best = null;
        // Primero las que pueden estar más cerca; en cuanto el recuadro de la siguiente queda más lejos que la mejor, ya está.
        foreach (var (i, other, atLeast) in m.Placements.Select((p, i) => (p, i)).Where(x => x.i != index && Exists(doc, x.p))
            .Select(x => (x.i, Shape: ShapeOf(doc, m, x.p))).Select(x => (x.i, x.Shape, AtLeast: Stretches.Between(around, Bounds(x.Shape)))).OrderBy(x => x.AtLeast).ThenBy(x => x.i))
        {
            if (best is { } so && atLeast > so.Distance) break;
            var d = GebeCAD.Core.Construction.Measurements.Closest(shape, true, other, true).Distance;
            if (best is null || d < best.Value.Distance || (d == best.Value.Distance && i < best.Value.Index)) best = (i, d);
        }
        return best;
    }

    /// <summary>¿La pieza sale ya volteada al cogerla de la bandeja? Sí, la segunda de cada par (si se puede voltear y la tela no va en dos hojas).</summary>
    public static bool StartsFlipped(PatternDocument doc, Marker m, MarkerInstance instance) =>
        m.Options.PerPlacement == 1 && PermitsOf(m, instance.PieceId).Flip && doc.ForMarkers.CutOf(instance.PieceId) is { Pairs: true } && instance.Copy % 2 == 1;

    /// <summary>Largo de la marcada: hasta el final de la pieza más alejada.</summary>
    public static double Length(PatternDocument doc, Marker m)
    {
        var placed = ValidPlacements(doc, m);
        return placed.Count == 0 ? 0 : Math.Max(0, placed.Max(p => PlacedShape(doc, m, p).Max(v => v.X)));
    }

    /// <summary>Superficie de las piezas colocadas entre la superficie de tela usada, en %.</summary>
    public static double EfficiencyPercent(PatternDocument doc, Marker m)
    {
        var length = Length(doc, m);
        if (length <= 0) return 0;
        // La tela de los huecos no es pieza.
        var area = ValidPlacements(doc, m).Sum(p => Math.Abs(Polygon.SignedArea(PlacedShape(doc, m, p))) - PlacedHoles(doc, m, p).Sum(h => Math.Abs(Polygon.SignedArea(h))));
        return area / (length * m.LayWidthMm) * 100;
    }

    /// <summary>Los huecos de una pieza colocada (0.54), tal como se cortan en la tela. Partida o en el doblez, no se cuentan.</summary>
    public static IReadOnlyList<Vec2[]> PlacedHoles(PatternDocument doc, Marker m, Placement p)
    {
        var (sized, piece) = doc.ForMarkers.Sized(p);
        if (sized.HolesOf(piece) is not { Count: > 0 } holes) return [];
        var (_, _, first, halves, rest) = Posed(doc, m, p);
        if (halves.Length > 0) return [];
        var map = first.Then(rest);
        return [.. holes.Select(h => h.Cut.Select(map.Apply).ToArray())];
    }

    /// <summary>¿Una de las dos cabe entera en un hueco de la otra? Entonces no se pisan.</summary>
    public static bool OneInsideTheOther(PatternDocument doc, Marker m, (Placement At, IReadOnlyList<Vec2> Shape) a, (Placement At, IReadOnlyList<Vec2> Shape) b) =>
        (HoleAround(doc, m, a.At, [.. b.Shape]) ?? HoleAround(doc, m, b.At, [.. a.Shape])) is not null;

    /// <summary>El hueco de esa pieza en el que cabe entera la otra, o null.</summary>
    private static (Vec2[] Ring, Vec2[] Inside)? HoleAround(PatternDocument doc, Marker m, Placement p, Vec2[] other)
    {
        foreach (var hole in PlacedHoles(doc, m, p))
        {
            Vec2[] ring = [.. hole, hole[0]];
            if (!other.All(v => Polygon.Contains(hole, v) || Polyline.Closest(ring, v).Distance <= Tol)) continue;
            if (hole.Any(v => Polygon.Contains(other, v) && Polyline.Closest([.. other, other[0]], v).Distance > Tol)) continue;
            var crossed = false;
            for (var i = 0; i < other.Length && !crossed; i++)
                for (var j = 0; j < hole.Length && !crossed; j++) crossed = ProperCross(other[i], other[(i + 1) % other.Length], ring[j], ring[j + 1]);
            if (!crossed) return (hole, other);
        }
        return null;
    }

    /// <summary>Índices (en <see cref="Marker.Placements"/>) de las piezas con algún problema (ver <see cref="Issues"/>).</summary>
    public static IReadOnlyList<int> Problems(PatternDocument doc, Marker m) => Issues(doc, m).Keys.Order().ToArray();

    /// <summary>
    /// Problemas de cada pieza colocada, con el motivo: se sale de la tela o del resguardo del orillo, se solapa, está más
    /// cerca de otra que la separación, va girada 180° en una tela de un sentido, o volteada en una tela que no se voltea.
    /// </summary>
    public static IReadOnlyDictionary<int, string> Issues(PatternDocument doc, Marker m)
    {
        var o = m.Options;
        var shapes = new List<(int Index, Vec2[] Shape, Vec2[]? Space)>();
        for (var i = 0; i < m.Placements.Count; i++)
        {
            var p = m.Placements[i];
            if (!Exists(doc, p)) continue;
            shapes.Add((i, ShapeOf(doc, m, p), SpaceShape(doc, m, p)));
        }
        var issues = new Dictionary<int, string>();
        void Add(int i, string why) => issues.TryAdd(i, why);
        foreach (var (i, sh, _) in shapes)
        {
            var p = m.Placements[i];
            var permits = PermitsOf(m, p.Instance.PieceId);
            if (!InsideFabric(sh, m.LayWidthMm, 0, 0)) Add(i, "se sale de la tela");
            else if (!InsideFabric(sh, m.LayWidthMm, o.LowSelvedgeMm, o.HighSelvedgeMm)) Add(i, $"entra en el resguardo del orillo ({Cm(o.SelvedgeMm)})");
            if (m.Flaws.Any(f => Overlaps(sh, f.Outline))) Add(i, "pisa una zona mala de la tela");
            if (p.Folded && (!CanFold(doc, m, p.Instance) || OnFold(doc, m, p) is var right && (right.Flipped != p.Flipped || Math.Abs(right.Offset.Y - p.Offset.Y) > Tol))) Add(i, "es media pieza y no está en el doblez de la tela");
            if (Math.Abs(p.TiltDeg) > permits.MaxTiltDeg + 1e-6)
                Add(i, $"inclinada {Degrees(Math.Abs(p.TiltDeg))}: el hilo no va a lo largo de la tela" + (permits.MaxTiltDeg > 0 ? $" (como mucho, {Degrees(permits.MaxTiltDeg)})" : ""));
            if (!permits.HalfTurn && p.Rotated180 != StartsRotated(doc, m, p.Instance))
                Add(i, o.Bundling == Bundling.SameWay ? "girada 180°: la tela va en un sentido y el hilo queda al revés" : "no va en el sentido de su prenda");
            if (p.Flipped && !permits.Flip && !p.Folded) Add(i, "volteada: no se puede voltear");
            foreach (var mark in MarksOf(doc, m, p))
                if (OffBy(doc, m, p, mark, m.Placements.Take(i).Where(x => Exists(doc, x))) is double off && Math.Abs(off) > MatchTolerance)
                    Add(i, $"no casa la raya {(mark.Along ? "a lo largo" : "a través")}: se va {Cm(Math.Abs(off))}");
        }
        // Con muchas piezas, casi todas las parejas están lejos: con el recuadro basta.
        (Vec2 Min, Vec2 Max)[] boxes = [.. shapes.Select(x => Bounds(x.Space is { } space ? [.. x.Shape, .. space] : x.Shape))];
        for (var a = 0; a < shapes.Count; a++)
            for (var b = a + 1; b < shapes.Count; b++)
            {
                if (Stretches.Between(boxes[a], boxes[b]) > Math.Max(0, GapBetween(shapes[a].Index, shapes[b].Index)) + Tol) continue;
                var (sa, sb) = (shapes[a].Shape, shapes[b].Shape);
                if (Overlaps(sa, sb))
                {
                    // Dentro del hueco de la otra (0.54) no se pisan: solo hay que mirar la separación.
                    var (pa, pb) = (m.Placements[shapes[a].Index], m.Placements[shapes[b].Index]);
                    if ((HoleAround(doc, m, pa, sb) ?? HoleAround(doc, m, pb, sa)) is { } hole)
                    {
                        if (GapBetween(shapes[a].Index, shapes[b].Index) is > 0 and var space && TooClose(hole.Ring, hole.Inside, space))
                        {
                            Add(shapes[a].Index, $"demasiado cerca de otra pieza (separación {Cm(space)})");
                            Add(shapes[b].Index, $"demasiado cerca de otra pieza (separación {Cm(space)})");
                        }
                        continue;
                    }
                    Add(shapes[a].Index, "se solapa con otra pieza");
                    Add(shapes[b].Index, "se solapa con otra pieza");
                }
                else if (GapBetween(shapes[a].Index, shapes[b].Index) is > 0 and var gap && TooClose(sa, sb, gap))
                {
                    var why = $"demasiado cerca de otra pieza (separación {Cm(gap)})";
                    Add(shapes[a].Index, why);
                    Add(shapes[b].Index, why);
                }
                else if ((shapes[a].Space ?? shapes[b].Space) is not null && Sliding.Clash(shapes[a].Space ?? sa, shapes[b].Space ?? sb, GapBetween(shapes[a].Index, shapes[b].Index)))
                {
                    Add(shapes[a].Index, "otra pieza entra en su hueco, o ella en el de otra");
                    Add(shapes[b].Index, "otra pieza entra en su hueco, o ella en el de otra");
                }
            }
        return issues;

        double GapBetween(int a, int b) => o.GapMm + PermitsOf(m, m.Placements[a].Instance.PieceId).ExtraGapMm + PermitsOf(m, m.Placements[b].Instance.PieceId).ExtraGapMm;
    }

    public static string Degrees(double angle) => angle.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + "°";

    private static string Cm(double mm) => (mm / 10).ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " cm";

    /// <summary>¿Más cerca que <paramref name="gap"/>? (primero se descarta por la caja).</summary>
    internal static bool TooClose(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b, double gap)
    {
        var (pa, pb) = (a as Vec2[] ?? [.. a], b as Vec2[] ?? [.. b]);
        var (aBox, bBox) = (Bounds(pa), Bounds(pb));
        if (aBox.Max.X + gap <= bBox.Min.X || bBox.Max.X + gap <= aBox.Min.X || aBox.Max.Y + gap <= bBox.Min.Y || bBox.Max.Y + gap <= aBox.Min.Y) return false;
        return Near(pa, pb, aBox, bBox) || Near(pb, pa, bBox, aBox);

        // La distancia más corta entre dos contornos que no se cruzan es siempre de una esquina a un lado. Solo cuentan los que están cerca de la otra pieza.
        bool Near(Vec2[] corners, Vec2[] sides, (Vec2 Min, Vec2 Max) around, (Vec2 Min, Vec2 Max) box)
        {
            var ((from, to), (min, max)) = (around, box);
            var close = corners.Where(v => v.X > min.X - gap && v.X < max.X + gap && v.Y > min.Y - gap && v.Y < max.Y + gap).ToArray();
            if (close.Length == 0) return false;
            for (var i = 0; i < sides.Length; i++)
            {
                var (p, q) = (sides[i], sides[(i + 1) % sides.Length]);
                if (Math.Max(p.X, q.X) < from.X - gap || Math.Min(p.X, q.X) > to.X + gap || Math.Max(p.Y, q.Y) < from.Y - gap || Math.Min(p.Y, q.Y) > to.Y + gap) continue;
                var d = q - p;
                var square = d.Dot(d);
                foreach (var v in close)
                {
                    var t = square < 1e-18 ? 0 : Math.Clamp((v - p).Dot(d) / square, 0, 1);
                    if (v.DistanceTo(p + d * t) < gap - Tol) return true;
                }
            }
            return false;
        }
    }

    /// <summary>Datos de la marcada: largo, aprovechamiento, prendas, consumo y, con la orden, capas y tela total; y avisos.</summary>
    public static MarkerStats Stats(PatternDocument doc, Marker m)
    {
        var length = Length(doc, m);
        var garments = ModelsIn(doc, m).Sum(x => m.Quantities(x.Number).Sum());
        var warnings = new List<string>();
        int? plies = null;
        double? total = null;
        if (doc.Order is { } order && order.TotalGarments(doc) > 0)
        {
            // Si sale del reparto de la orden (0.52), ya dice cuántas veces se corta. Si no, las que hagan falta para que salga todo.
            var need = m.Repeats;
            if (need > 0) warnings.AddRange(OrderPlan.Problems(doc, order, m.Fabric));
            else
                foreach (var model in ModelsIn(doc, m))
                    for (var k = 0; k < model.Doc.CutSizes.Count; k++)
                    {
                        var (name, many) = (model.Doc.CutSizes.Names[k], m.QuantityOf(model.Number, k));
                        var wanted = order.QuantityOf(model.Number, name);
                        if (wanted == 0) continue;
                        if (many == 0) warnings.Add($"La orden pide la talla {name}{(model.Number > 0 ? $" de {model.Name}" : "")} y la marcada no la lleva.");
                        else need = Math.Max(need, (wanted + many - 1) / many);
                    }
            if (need > 0)
            {
                // Enfrentada, cada marcada se corta en parejas de hojas.
                plies = need * PliesPerLay(m.Options);
                total = length * plies;
            }
            if (order.MinEfficiencyPct is { } min && length > 0 && EfficiencyPercent(doc, m) < min)
                warnings.Add($"El aprovechamiento no llega al mínimo de la orden ({min:0.#} %).");
        }
        var o = m.Options;
        if (plies is int pl && o.MaxPlies is int max && pl > max && m.Repeats == 0) warnings.Add($"Hacen falta {pl} capas y el máximo es {max}: reparte la orden en varias marcadas o tiende varias veces.");
        if (o.MaxSpreadMm is double ml && length > ml) warnings.Add($"La marcada mide más que el largo máximo de tendido ({Cm(ml)}).");
        if (Wasted(doc, m).ToArray() is { Length: > 0 } wasted)
            warnings.Add($"{string.Join(", ", wasted)}: con la tela en dos hojas, de cada una que coloques sale otra del revés, que no vale.");
        return new MarkerStats(length, EfficiencyPercent(doc, m), garments, garments > 0 ? length / garments : 0, plies, total, warnings);
    }

    /// <summary>Hojas de tela que se tienden para cortar la marcada una vez.</summary>
    internal static int PliesPerLay(MarkerSettings o) => o.Spread == FabricSpread.FaceToFace && o.PerPlacement == 2 ? 2 : 1;

    /// <summary>Las capas que pide la orden: «15 capas (Azul 10, Rojo 5)». En blanco, si la marcada no sale de repartir una.</summary>
    public static string PliesText(Marker m)
    {
        var (es, each) = (System.Globalization.CultureInfo.GetCultureInfo("es-ES"), PliesPerLay(m.Options));
        if (m.Repeats == 0) return "";
        var colors = m.Times.Where(t => t.Key.Length > 0).Select(t => $"{t.Key} {(t.Value * each).ToString("#,0", es)}").ToArray();
        var plies = m.Repeats * each;
        return $"{plies.ToString("#,0", es)} {(plies == 1 ? "capa" : "capas")}" + (colors.Length == 1 && m.Times.Count == 1 ? $" en {m.Times.First().Key}" : colors.Length > 0 ? $" ({string.Join(", ", colors)})" : "");
    }

    /// <summary>
    /// Código sugerido: referencia del modelo, tejido de la orden, ancho (cm), tallas con su cantidad y fecha (aammdd).
    /// Ej.: «CH-12 Principal 150 38x3 40x5 261217».
    /// </summary>
    public static string SuggestCode(PatternDocument doc, Marker m, DateTime date)
    {
        var parts = new List<string>();
        if (doc.Model.Reference.Length > 0) parts.Add(doc.Model.Reference);
        if ((doc.Model.Fabrics.Count > 1 || m.Number > 1) && m.Fabric.Length > 0) parts.Add(doc.NameOf(m.Key));
        else if (doc.Order is { } order && order.Fabric.Length > 0) parts.Add(order.Fabric);
        parts.Add((m.FabricWidthMm / 10).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        foreach (var model in ModelsIn(doc, m))
        {
            if (model.Number > 0) parts.Add(model.Name);
            for (var k = 0; k < model.Doc.CutSizes.Count; k++)
                if (m.QuantityOf(model.Number, k) > 0) parts.Add($"{model.Doc.CutSizes.Names[k]}x{m.QuantityOf(model.Number, k)}");
        }
        parts.Add(date.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture));
        return string.Join(" ", parts);
    }

    /// <summary>
    /// Desplaza la pieza hacia la izquierda hasta que toca otra pieza, una zona mala o el inicio de la tela. Si está encima de otra, sale hacia la
    /// derecha justo hasta tocarla.
    /// </summary>
    public static Placement BumpLeft(PatternDocument doc, Marker m, Placement candidate) =>
        SlideBlock(doc, m, [candidate], [.. ValidPlacements(doc, m).Where(p => p.Instance != candidate.Instance)], -1, 0)[0];

    internal static bool InsideFabric(Vec2[] s, double width, double low, double high) =>
        s.All(v => v.X >= -Tol && v.Y >= low - Tol && v.Y <= width - high + Tol);

    /// <summary>Dos contornos se solapan si se cruzan o uno tiene un trozo claramente dentro del otro. Tocarse no cuenta.</summary>
    public static bool Overlaps(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        var (pa, pb) = (a as Vec2[] ?? [.. a], b as Vec2[] ?? [.. b]);
        var ((aMin, aMax), (bMin, bMax)) = (Bounds(pa), Bounds(pb));
        if (aMax.X <= bMin.X || bMax.X <= aMin.X || aMax.Y <= bMin.Y || bMax.Y <= aMin.Y) return false;
        // Montarse, solo pueden donde coinciden sus recuadros: en piezas que se rozan es una franja con muy pocos puntos.
        var (min, max) = (new Vec2(Math.Max(aMin.X, bMin.X), Math.Max(aMin.Y, bMin.Y)), new Vec2(Math.Min(aMax.X, bMax.X), Math.Min(aMax.Y, bMax.Y)));
        var (ra, rb) = (new Strip(pa, min, max), new Strip(pb, min, max));
        foreach (var v in pa)
            if (rb.Deep(v)) return true;
        foreach (var v in pb)
            if (ra.Deep(v)) return true;
        foreach (var (p1, p2) in ra.Near)
            foreach (var (q1, q2) in rb.Near)
                if (ProperCross(p1, p2, q1, q2)) return true;
        // Piezas alineadas (dos rectángulos iguales, uno corrido): sus lados van por encima de los de la otra y no hay esquinas dentro ni cruces limpios.
        return GoesInside(ra, rb) || GoesInside(rb, ra) || rb.Deep(InnerPoint(pa)) || ra.Deep(InnerPoint(pb));
    }

    internal static (Vec2 Min, Vec2 Max) Bounds(Vec2[] s)
    {
        var (x1, y1, x2, y2) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var v in s)
        {
            if (v.X < x1) x1 = v.X;
            if (v.X > x2) x2 = v.X;
            if (v.Y < y1) y1 = v.Y;
            if (v.Y > y2) y2 = v.Y;
        }
        return (new Vec2(x1, y1), new Vec2(x2, y2));
    }

    /// <summary>Lo que hay que mirar de una pieza para saber si otra se le monta en ese recuadro: los lados que pasan por él y los que están a su altura.</summary>
    private sealed class Strip
    {
        private readonly Vec2 min, max;
        private readonly List<(Vec2 P, Vec2 Q)> rows = [];

        public Strip(Vec2[] shape, Vec2 min, Vec2 max)
        {
            (this.min, this.max) = (min, max);
            for (var i = 0; i < shape.Length; i++)
            {
                var (p, q) = (shape[i], shape[i + 1 == shape.Length ? 0 : i + 1]);
                if (Math.Max(p.Y, q.Y) < min.Y - Tol || Math.Min(p.Y, q.Y) > max.Y + Tol) continue;
                rows.Add((p, q));
                if (Math.Max(p.X, q.X) >= min.X - Tol && Math.Min(p.X, q.X) <= max.X + Tol) Near.Add((p, q));
            }
        }

        public List<(Vec2 P, Vec2 Q)> Near { get; } = [];

        /// <summary>¿Está dentro de la pieza, claramente (no pegado al borde)?</summary>
        public bool Deep(Vec2 v)
        {
            if (v.X < min.X || v.X > max.X || v.Y < min.Y || v.Y > max.Y) return false;
            var inside = false;
            foreach (var (p, q) in rows)
                if ((p.Y > v.Y) != (q.Y > v.Y) && v.X < p.X + (q.X - p.X) * (v.Y - p.Y) / (q.Y - p.Y)) inside = !inside;
            if (!inside) return false;
            foreach (var (p, q) in Near)
            {
                var d = q - p;
                var square = d.Dot(d);
                var t = square < 1e-18 ? 0 : Math.Clamp((v - p).Dot(d) / square, 0, 1);
                if (v.DistanceTo(p + d * t) <= Tol) return false;
            }
            return true;
        }
    }

    /// <summary>¿Algún trozo de los lados de una pieza, entre los sitios donde toca a <paramref name="b"/>, va por dentro de ella?</summary>
    private static bool GoesInside(Strip a, Strip b)
    {
        var cuts = new List<double>();
        foreach (var (p, end) in a.Near)
        {
            var d = end - p;
            var length = d.Length;
            if (length < Tol) continue;
            cuts.Clear();
            cuts.Add(0);
            cuts.Add(1);
            var (lowX, highX, lowY, highY) = (Math.Min(p.X, end.X) - Tol, Math.Max(p.X, end.X) + Tol, Math.Min(p.Y, end.Y) - Tol, Math.Max(p.Y, end.Y) + Tol);
            foreach (var (q, next) in b.Near)
            {
                if (Math.Max(q.X, next.X) < lowX || Math.Min(q.X, next.X) > highX || Math.Max(q.Y, next.Y) < lowY || Math.Min(q.Y, next.Y) > highY) continue;
                if ((q - p).Dot(d) / (length * length) is > 0 and < 1 and var at && (p + d * at).DistanceTo(q) < Tol) cuts.Add(at);
                var s = next - q;
                var den = d.Cross(s);
                if (Math.Abs(den) < 1e-12 * Math.Max(1, length * s.Length)) continue;
                var (t, u) = ((q - p).Cross(s) / den, (q - p).Cross(d) / den);
                if (t is > 0 and < 1 && u is >= -1e-9 and <= 1 + 1e-9) cuts.Add(t);
            }
            cuts.Sort();
            for (var k = 1; k < cuts.Count; k++)
                if ((cuts[k] - cuts[k - 1]) * length > 4 * Tol && b.Deep(p + d * ((cuts[k] + cuts[k - 1]) / 2))) return true;
        }
        return false;
    }

    /// <summary>Un sitio de dentro de la pieza, lejos de su borde: el medio del tramo más ancho a varias alturas.</summary>
    private static Vec2 InnerPoint(Vec2[] poly)
    {
        var (low, high) = (Bounds(poly).Min.Y, Bounds(poly).Max.Y);
        var (best, width) = (poly[0], 0.0);
        foreach (var part in new[] { 0.5, 0.27, 0.73 })
        {
            var y = low + (high - low) * part;
            var xs = new List<double>();
            for (var i = 0; i < poly.Length; i++)
            {
                var (p, q) = (poly[i], poly[(i + 1) % poly.Length]);
                if ((p.Y > y) != (q.Y > y)) xs.Add(p.X + (q.X - p.X) * (y - p.Y) / (q.Y - p.Y));
            }
            xs.Sort();
            for (var i = 1; i < xs.Count; i += 2)
                if (xs[i] - xs[i - 1] > width) (best, width) = (new Vec2((xs[i] + xs[i - 1]) / 2, y), xs[i] - xs[i - 1]);
        }
        return best;
    }

    private static bool ProperCross(Vec2 p, Vec2 p2, Vec2 q, Vec2 q2)
    {
        var r = p2 - p;
        var s = q2 - q;
        var denom = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(denom) < 1e-12 * Math.Max(1, r.Length * s.Length)) return false;
        var qp = q - p;
        var t = (qp.X * s.Y - qp.Y * s.X) / denom;
        var u = (qp.X * r.Y - qp.Y * r.X) / denom;
        const double eps = 1e-6;
        return t > eps && t < 1 - eps && u > eps && u < 1 - eps;
    }
}
