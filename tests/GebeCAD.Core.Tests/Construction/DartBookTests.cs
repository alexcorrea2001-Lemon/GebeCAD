using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// 0.24: pinzas como en el libro «Patronaje industrial textil» (p. 69, 74, 75, 76, 91, 175, 217). Cada prueba
/// reproduce un ejemplo del libro con sus pasos.
/// </summary>
public class DartBookTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public DartBookTests() => stack = new UndoStack(doc);

    private static (LineKind, IReadOnlyList<VertexRef>) S(int a, int b) => (LineKind.Straight, [VertexRef.New(a), VertexRef.New(b)]);

    /// <summary>Pieza con estos puntos (en orden) unidos por rectas; devuelve la pieza y las líneas.</summary>
    private (int Piece, IReadOnlyList<int> Lines) Shape(params Vec2[] pts)
    {
        var add = new AddGeometryCommand(pts, pts.Select((_, i) => S(i, (i + 1) % pts.Length)).ToArray(), "x");
        stack.Execute(add);
        var create = new CreatePieceCommand(add.CreatedLineIds);
        stack.Execute(create);
        stack.Execute(VerticalGrain(doc, create.CreatedId));
        return (create.CreatedId, add.CreatedLineIds);
    }

    /// <summary>Las piezas del libro van dibujadas de pie, con el hilo vertical (desde la 0.27 el hilo sale horizontal).</summary>
    private static SetGrainCommand VerticalGrain(PatternDocument d, int pieceId)
    {
        var sew = d.PieceSewLine(d.PieceOf(pieceId));
        double cx = (sew.Min(p => p.X) + sew.Max(p => p.X)) / 2, minY = sew.Min(p => p.Y), maxY = sew.Max(p => p.Y);
        var h = maxY - minY;
        return new SetGrainCommand(pieceId, new Vec2(cx, minY + 0.2 * h), new Vec2(cx, maxY - 0.2 * h));
    }

    /// <summary>Delantero de falda (p. 69): centro en x = 0, costado en x = 230, cintura recta que sube 1,5 cm al costado.</summary>
    private (int Piece, int Waist) Skirt()
    {
        var (piece, lines) = Shape(new(0, -300), new(230, -300), new(230, 15), new(0, 0));
        return (piece, lines[2]);
    }

    private Vec2 Point(int id) => doc.PointOf(id).Position;

    private bool SewHas(int piece, Vec2 p) => doc.PieceSewLine(doc.PieceOf(piece)).Any(q => q.NearlyEquals(p, 1e-6));

    [Fact]
    public void Trazar_pinza_p69_eje_paralelo_al_hilo_y_profundidad_repartida()
    {
        // Pinza a ½ de la cintura, profundidad 2 cm (1 cm a cada lado del eje), largo 10 cm, eje escuadrado (vertical).
        var (piece, waist) = Skirt();
        stack.Execute(Darts.Create(doc, piece, waist, new Vec2(115, 7.5), new Vec2(115, -50), 20, 100, 0, DartPress.TowardA, marks: true, DartAxis.Grain));
        var p = doc.PieceOf(piece);
        var s = DartGeometry.Shape(doc, p, Assert.Single(p.Darts));
        Assert.True(s.Apex.NearlyEquals(new Vec2(115, -92.5), 1e-6), s.Apex.ToString());
        var mouths = new[] { s.MouthA, s.MouthB }.OrderBy(m => m.X).ToArray();
        Assert.True(mouths[0].NearlyEquals(new Vec2(105, 105 * 15 / 230.0), 1e-6), mouths[0].ToString());
        Assert.True(mouths[1].NearlyEquals(new Vec2(125, 125 * 15 / 230.0), 1e-6), mouths[1].ToString());
        // Marcas (p. 76): piquetes en la boca y taladro en el vértice.
        Assert.Equal(2, p.Notches.Count);
        Assert.True(Assert.Single(p.Drills).Position.NearlyEquals(s.Apex, 1e-6));
        Assert.Null(DartGeometry.Problem(doc, p, p.Darts[0]));
    }

    [Fact]
    public void Trazar_pinza_largo_con_el_raton_sobre_el_eje()
    {
        var (piece, waist) = Skirt();
        // Sin largo escrito: el ratón da el largo (su proyección sobre el eje), no la dirección.
        stack.Execute(Darts.Create(doc, piece, waist, new Vec2(115, 7.5), new Vec2(140, -72.5), 20, null, 0, DartPress.TowardA, false, DartAxis.Grain));
        var p = doc.PieceOf(piece);
        Assert.True(DartGeometry.Shape(doc, p, p.Darts[0]).Apex.NearlyEquals(new Vec2(115, -72.5), 1e-6));
    }

    [Fact]
    public void Trazar_pinza_eje_perpendicular_al_borde()
    {
        var (piece, waist) = Skirt();
        stack.Execute(Darts.Create(doc, piece, waist, new Vec2(115, 7.5), new Vec2(115, -50), 20, 100, 0, DartPress.TowardA, false, DartAxis.Square));
        var p = doc.PieceOf(piece);
        var s = DartGeometry.Shape(doc, p, p.Darts[0]);
        var along = new Vec2(230, 15) * (1 / new Vec2(230, 15).Length);
        Assert.Equal(0, (s.Apex - new Vec2(115, 7.5)).Dot(along), 6);
        Assert.Equal(100, s.Apex.DistanceTo(new Vec2(115, 7.5)), 6);
        Assert.Equal(20, s.MouthMm, 6);
    }

    [Fact]
    public void Igualacion_p74_escuadra_desde_el_lado_corto()
    {
        var (piece, waist) = Skirt();
        stack.Execute(Darts.Create(doc, piece, waist, new Vec2(115, 7.5), new Vec2(115, -50), 20, 100, 0, DartPress.TowardA, false, DartAxis.Grain));
        stack.Execute(Darts.Equalize(doc, piece, 0, DartEqualize.Shorter));
        var p = doc.PieceOf(piece);
        var s = DartGeometry.Shape(doc, p, p.Darts[0]);
        var (a, b) = s.MouthA.X < s.MouthB.X ? (s.MouthA, s.MouthB) : (s.MouthB, s.MouthA);
        // A (lado corto, hacia el centro) no se mueve; B queda escuadrado con A, sobre su pata. La app iguala las patas
        // exactamente; el escuadrado del libro da el mismo punto con una diferencia de centésimas de milímetro.
        Assert.True(a.NearlyEquals(new Vec2(105, 105 * 15 / 230.0), 1e-6), a.ToString());
        Assert.Equal(a.Y, b.Y, 0.05);
        Assert.Equal(115 + 10 * (a.Y + 92.5) / (125 * 15 / 230.0 + 92.5), b.X, 0.05);
        Assert.Equal(s.Apex.DistanceTo(a), s.Apex.DistanceTo(b), 6);
    }

    [Theory]
    [InlineData(DartPress.TowardA)]
    [InlineData(DartPress.TowardB)]
    public void Salida_p75_en_cintura_recta(DartPress press)
    {
        // Pinza 2 × 10 cm en una cintura recta: el pico 4' sale en la bisectriz, a la distancia 0-4 del ápice.
        var (piece, lines) = Shape(new(0, 0), new(200, 0), new(200, 100), new(0, 100));
        stack.Execute(Darts.Create(doc, piece, lines[2], new Vec2(100, 100), new Vec2(100, 0), 20, 100, 0, press, false, DartAxis.Grain));
        var cap = Darts.Cap(doc, piece, 0);
        stack.Execute(cap);
        var tan = 10 / 100.0;
        var cos2 = (1 - tan * tan) / (1 + tan * tan);
        var peak = new Vec2(100, 100 / cos2);
        var p = doc.PieceOf(piece);
        var capLines = p.Internals.Select(i => doc.LinePolyline(doc.LineOf(i.LineId))).ToArray();
        Assert.Equal(2, capLines.Length);
        Assert.All(capLines, l => Assert.Contains(l, q => q.NearlyEquals(peak, 1e-6)));
        Assert.Contains(capLines, l => l.Any(q => q.NearlyEquals(new Vec2(90, 100), 1e-6)));
        Assert.Contains(capLines, l => l.Any(q => q.NearlyEquals(new Vec2(110, 100), 1e-6)));
        stack.Undo();
        Assert.Empty(doc.PieceOf(piece).Internals);
    }

    [Fact]
    public void Salida_p75_carga_hacia_el_lado_de_planchado()
    {
        // Cintura que sube hacia el costado (derecha): planchando hacia el costado el pico sale más alto que hacia el centro.
        Vec2 Peak(DartPress press)
        {
            var d = new PatternDocument();
            var st = new UndoStack(d);
            Vec2[] pts = [new(0, -300), new(230, -300), new(230, 40), new(0, 0)];
            var add = new AddGeometryCommand(pts, pts.Select((_, i) => S(i, (i + 1) % pts.Length)).ToArray(), "x");
            st.Execute(add);
            var create = new CreatePieceCommand(add.CreatedLineIds);
            st.Execute(create);
            st.Execute(VerticalGrain(d, create.CreatedId));
            st.Execute(Darts.Create(d, create.CreatedId, add.CreatedLineIds[2], new Vec2(115, 20), new Vec2(115, -50), 20, 100, 0, press, false, DartAxis.Grain));
            st.Execute(Darts.Equalize(d, create.CreatedId, 0, DartEqualize.Shorter));
            var shape = DartGeometry.Shape(d, d.PieceOf(create.CreatedId), d.PieceOf(create.CreatedId).Darts[0]);
            st.Execute(Darts.Cap(d, create.CreatedId, 0));
            var p = d.PieceOf(create.CreatedId);
            var peak = p.Internals.Select(i => d.LinePolyline(d.LineOf(i.LineId))).SelectMany(l => l)
                .First(q => !q.NearlyEquals(shape.MouthA, 1e-6) && !q.NearlyEquals(shape.MouthB, 1e-6)); // está en las dos líneas
            // 4' está en la bisectriz.
            var bis = (shape.MouthA - shape.Apex) * (1 / shape.MouthA.DistanceTo(shape.Apex)) + (shape.MouthB - shape.Apex) * (1 / shape.MouthB.DistanceTo(shape.Apex));
            Assert.Equal(0, bis.Cross(peak - shape.Apex), 6);
            // Con la pinza cerrada y planchada, 4' cae justo sobre el contorno: 0-4' = 0-4.
            var (side, toward) = shape.MouthA.X > shape.MouthB.X ? (shape.MouthA, shape.MouthB) : (shape.MouthB, shape.MouthA);
            var pressedSide = (press == DartPress.TowardA) == (side == shape.MouthA) ? side : toward;
            var axis = pressedSide - shape.Apex;
            var mid = (shape.MouthA + shape.MouthB) * 0.5;
            var foot = shape.Apex + axis * ((mid - shape.Apex).Dot(axis) / axis.Dot(axis));
            var one = foot + (foot - mid);
            var dir = one - shape.Apex;
            // El trozo de cintura del lado de planchado (recto): de la boca al costado o del centro a la boca.
            var (a, b) = pressedSide.X > 115 ? (pressedSide, new Vec2(230, 40)) : (new Vec2(0, 0), pressedSide);
            var t = (a - shape.Apex).Cross(b - a) / dir.Cross(b - a);
            var hit = shape.Apex + dir * t;
            Assert.Equal(shape.Apex.DistanceTo(hit), shape.Apex.DistanceTo(peak), 6);
            return peak;
        }
        var towardSide = Peak(DartPress.TowardA);
        var towardCenter = Peak(DartPress.TowardB);
        Assert.False(towardSide.NearlyEquals(towardCenter, 0.01));
    }

    [Fact]
    public void Anular_pinza_p91_ancho_al_costado_y_largo_por_el_costado()
    {
        // Rectángulo 20 × 10 cm, pinza de 2 × 8 cm en la cintura (arriba); el punto costado-cintura es (200, 100).
        var (piece, lines) = Shape(new(0, 0), new(200, 0), new(200, 100), new(0, 100));
        stack.Execute(Darts.Create(doc, piece, lines[2], new Vec2(100, 100), new Vec2(100, 0), 20, 80, 0, DartPress.TowardA, true, DartAxis.Grain));
        var corner = doc.Points.Single(q => q.Position.NearlyEquals(new Vec2(200, 100))).Id;
        stack.Execute(Darts.Remove(doc, piece, 0, corner));
        var p = doc.PieceOf(piece);
        Assert.Empty(p.Darts);
        Assert.Empty(p.Notches);
        Assert.Empty(p.Drills);
        Assert.False(SewHas(piece, new Vec2(100, 20)));       // ápice fuera
        Assert.False(SewHas(piece, new Vec2(200, 100)));      // esquina vieja fuera
        Assert.True(SewHas(piece, new Vec2(180, 100)));       // ancho de la pinza quitado en el costado
        Assert.True(SewHas(piece, new Vec2(200, 20)));        // largo de la pinza bajando por el costado
        Assert.Null(doc.FindPoint(corner));
        stack.Undo();
        Assert.Single(doc.PieceOf(piece).Darts);
    }

    [Fact]
    public void Pinza_de_doble_punta_p175()
    {
        // Pinza de entalle: rombo con vértice arriba y abajo, el vaciado repartido a cada lado del eje (hilo).
        var (piece, _) = Shape(new(0, 0), new(200, 0), new(200, 300), new(0, 300));
        stack.Execute(Darts.Diamond(doc, piece, new Vec2(100, 150), 30, 120, 100, marks: true));
        var p = doc.PieceOf(piece);
        Assert.Equal(4, p.Internals.Count);
        var corners = p.Internals.SelectMany(i => doc.LinePolyline(doc.LineOf(i.LineId))).ToArray();
        foreach (var v in new Vec2[] { new(100, 270), new(115, 150), new(100, 50), new(85, 150) })
            Assert.Equal(2, corners.Count(q => q.NearlyEquals(v, 1e-6)));
        Assert.Equal(4, p.Drills.Count);
        stack.Undo();
        Assert.Empty(doc.PieceOf(piece).Internals);
    }

    [Fact]
    public void Pinza_de_doble_punta_fuera_de_la_pieza_no_vale()
    {
        var (piece, _) = Shape(new(0, 0), new(200, 0), new(200, 300), new(0, 300));
        Assert.Throws<ArgumentException>(() => stack.Execute(Darts.Diamond(doc, piece, new Vec2(100, 150), 30, 200, 100, marks: false)));
    }

    [Fact]
    public void Pinzas_de_refrenado_p217_repartidas_por_el_borde()
    {
        var (piece, lines) = Shape(new(0, 0), new(200, 0), new(200, 100), new(0, 100));
        stack.Execute(Darts.Series(doc, piece, lines[2], 3, 5, 40, DartAxis.Square, marks: false));
        var p = doc.PieceOf(piece);
        Assert.Equal(3, p.Darts.Count);
        var shapes = p.Darts.Select(d => DartGeometry.Shape(doc, p, d)).OrderBy(s => s.MouthCenter.X).ToArray();
        Assert.Equal([50.0, 100.0, 150.0], shapes.Select(s => Math.Round(s.MouthCenter.X, 6)));
        Assert.All(shapes, s => Assert.Equal(5, s.MouthMm, 6));
        Assert.All(shapes, s => Assert.Equal(40, s.LengthMm, 6));
        Assert.All(p.Darts, d => Assert.Null(DartGeometry.Problem(doc, p, d)));
        stack.Undo();
        Assert.Empty(doc.PieceOf(piece).Darts);
    }

    [Fact]
    public void La_salida_se_quita_al_cambiar_o_anular_la_pinza()
    {
        // La salida depende de la boca: si la pinza cambia, se borra (se vuelve a hacer con «Salida de pinza»).
        var (piece, lines) = Shape(new(0, 0), new(200, 0), new(200, 100), new(0, 100));
        stack.Execute(Darts.Create(doc, piece, lines[2], new Vec2(100, 100), new Vec2(100, 0), 20, 80, 0, DartPress.TowardA, false, DartAxis.Grain));
        var pointsBefore = doc.Points.Count;
        stack.Execute(Darts.Cap(doc, piece, 0));
        stack.Execute(Darts.Adjust(doc, piece, 0, 30, null));
        Assert.Empty(doc.PieceOf(piece).Internals);
        Assert.Equal(pointsBefore, doc.Points.Count);
        stack.Execute(Darts.Cap(doc, piece, 0));
        stack.Execute(Darts.Cap(doc, piece, 0)); // repetirla no la duplica
        Assert.Equal(2, doc.PieceOf(piece).Internals.Count);
        var corner = doc.Points.Single(q => q.Position.NearlyEquals(new Vec2(200, 100))).Id;
        stack.Execute(Darts.Remove(doc, piece, 0, corner));
        Assert.Empty(doc.PieceOf(piece).Internals);
        Assert.DoesNotContain(doc.Points, q => q.Position.Y > 100.5);
    }
}
