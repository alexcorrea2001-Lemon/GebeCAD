using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// 0.37.2: repaso de todas las operaciones de dibujo, piezas, costuras, confección y tallas. Cada una se hace sobre las mismas dos piezas con
/// curvas y tallas dibujadas de pie, tumbadas, en espejo y con las líneas al revés: tiene que salir lo mismo en las cuatro, en todas las tallas, sin
/// restos sueltos, igual al guardar y abrir, y deshacerse del todo.
/// </summary>
public class ToolReviewTests
{
    private static readonly string[] Ways = ["de pie", "tumbado", "espejo", "al revés"];

    private sealed class Table
    {
        public readonly PatternDocument Doc = new();
        public readonly UndoStack Stack;
        public readonly string How;
        public readonly Affine2 T;
        public readonly int[] L1, L2, P1, P2, R, Rp, Cp;
        public readonly int A, B, C;

        public Table(string how)
        {
            Stack = new UndoStack(Doc);
            How = how;
            T = how switch
            {
                "tumbado" => Affine2.Rotation(Vec2.Zero, -Math.PI / 2),
                "espejo" => Affine2.Reflection(Vec2.Zero, new Vec2(0, 1)),
                _ => Affine2.Identity,
            };
            (A, L1, P1) = Piece("Delantero", 0);
            (B, L2, P2) = Piece("Espalda", 340);
            (R, Rp) = Draw([new(0, -200), new(150, -200), new(150, -100), new(0, -100)], [[0, 1], [1, 2], [2, 3], [3, 0]]);
            (var c, Cp) = Draw([new(250, -180), new(330, -90), new(450, -160)], [[0, 1, 2]]);
            C = c[0];
        }

        public bool Backwards => How == "al revés";

        private (int[] Lines, int[] Points) Draw(Vec2[] p, int[][] lines)
        {
            if (Backwards) lines = [.. lines.Select(l => l.Reverse().ToArray())];
            var draw = AddGeometryCommand.WithCorners([.. p.Select(T.Apply)],
                [.. lines.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], "Dibujo");
            Stack.Execute(draw);
            return ([.. draw.CreatedLineIds], [.. draw.CreatedPointIds]);
        }

        private (int Piece, int[] Lines, int[] Points) Piece(string name, double x)
        {
            // Cintura 0, costado 1, sisa 2, hombro 3, escote 4, centro 5 y una línea por dentro 6.
            Vec2[] p = [new(0, 0), new(120, 4), new(240, 15), new(260, 180), new(200, 245), new(190, 400), new(70, 430), new(45, 372), new(0, 350), new(40, 200), new(150, 220)];
            var (lines, points) = Draw([.. p.Select(q => q + new Vec2(x, 0))], [[0, 1, 2], [2, 3], [3, 4, 5], [5, 6], [6, 7, 8], [8, 0], [9, 10]]);
            Stack.Execute(PieceEdits.CreateTrace(Doc, [.. lines.Take(6)], [lines[6]], null, 10, name));
            var piece = Doc.Pieces[^1].Id;
            Stack.Execute(new SetGrainCommand(piece, At(x + 20, 60), At(x + 20, 300)));
            foreach (var i in new[] { 2, 3, 4, 5, 6 }) Stack.Execute(new SetGradeCommand(points[i], Each(new Vec2(p[i].X / 25, p[i].Y / 45))));
            Stack.Execute(new AddNotchCommand(piece, lines[1], Along(lines[1], 60)));
            Stack.Execute(new AddNotchCommand(piece, lines[2], Along(lines[2], 65)));
            Stack.Execute(new AddDrillCommand(piece, At(x + 180, 330), 3));
            return (piece, lines, points);
        }

        public Vec2 At(double x, double y) => T.Apply(new Vec2(x, y));
        public Vec2 V(double x, double y) => T.Linear(new Vec2(x, y));
        public Vec2[] Each(Vec2 step) => [.. Enumerable.Repeat(T.Linear(step), Doc.Sizes.StepCount)];
        public double[] Each(double step) => [.. Enumerable.Repeat(step, Doc.Sizes.StepCount)];

        /// <summary>Grados: en el espejo giran al revés.</summary>
        public double Deg(double degrees) => How == "espejo" ? -degrees : degrees;

        /// <summary>El principio de la línea tal como se pensó de pie.</summary>
        public bool First(bool start) => start != Backwards;

        public double Along(int line, double mm) => Backwards ? Doc.LineLength(Doc.LineOf(line)) - mm : mm;

        /// <summary>Horizontal de pie es vertical tumbado.</summary>
        public bool Flat(bool horizontal) => horizontal != (How == "tumbado");

        public LineEntity Line(int id) => Doc.LineOf(id);

        public int Edge(int piece, int line) => Doc.PieceOf(piece).EdgeIndexOf(line);
    }

    private static readonly PieceNaming Named = new("Nueva", false);

    private static IEnumerable<(string Name, Func<Table, ICommand> Make)> Operations()
    {
        // ---------- Dibujar ----------
        yield return ("Punto en línea", t => Construct.PointOnLine(t.Doc, t.Line(t.C), t.First(true), 50));
        yield return ("Punto en línea al 30 %", t => Construct.PointOnLinePercent(t.Doc, t.Line(t.L1[2]), t.First(true), 30));
        yield return ("Paralela", t => Construct.Parallel(t.Doc, t.Line(t.C), 20, t.At(330, 0)));
        yield return ("Tres paralelas", t => Construct.Parallels(t.Doc, t.Line(t.L1[2]), 15, t.At(400, 245), 3));
        yield return ("Perpendicular", t => Construct.Perpendicular(t.Doc, t.Line(t.L1[0]), t.At(120, 4), null, 80, t.At(120, 100)));
        yield return ("Línea con desplazamiento", t => Construct.OffsetLine((t.P1[2], t.At(240, 15), null), t.At(300, -40)));
        yield return ("Curva de dos puntos", t => Construct.Curve2Points((t.Rp[1], t.At(150, -200)), (null, t.At(230, -120)), t.Deg(20)));
        yield return ("Arco por tres puntos", t => Construct.ArcThrough((null, t.At(0, -50)), (null, t.At(50, -20)), (null, t.At(100, -50))));
        yield return ("Arco con centro", t => Construct.ArcStartCenter((null, t.At(0, -50)), t.At(50, -50), t.Deg(120)));
        yield return ("Círculo en la pieza", t => Circles.Create(t.Doc, t.At(150, 320), 15, false, CircleCenter.Drill, 3));
        yield return ("Copiar línea", t => LineEdits.Copy(t.Doc, t.L1[2], t.V(80, 10)));
        yield return ("Copiar línea tres veces", t => LineEdits.CopyMany(t.Doc, t.C, t.V(0, 30), 3));
        yield return ("Línea espejo", t => LineEdits.Mirror(t.Doc, t.C, t.R[1]));
        yield return ("Empalme", t => LineEdits.Blend(t.Doc, t.C, t.Along(t.C, 100), 20, t.At(450, -100)));

        // ---------- Modificar líneas ----------
        yield return ("Mover paralelo la cintura", t => LineEdits.MoveParallel(t.Doc, t.L1[0], 12, t.At(120, -50)));
        yield return ("Mover paralelo el costado", t => LineEdits.MoveParallel(t.Doc, t.L1[1], 10, t.At(400, 100)));
        yield return ("Mover paralelo el escote", t => LineEdits.MoveParallel(t.Doc, t.L1[4], 8, t.At(0, 450)));
        yield return ("Mover paralelas dos", t => LineEdits.MoveParallelMany(t.Doc, [t.L1[1], t.L1[2]], 10, t.At(400, 100)));
        yield return ("Mover línea suelta", t => LineEdits.Translate(t.Doc, t.C, t.V(10, 25)));
        yield return ("Mover el costado", t => LineEdits.Translate(t.Doc, t.L1[1], t.V(8, 3)));
        yield return ("Mover la sisa con sus vecinas", t => LineEdits.MoveAnchored(t.Doc, t.L1[2], t.V(6, 6), 30));
        yield return ("Girar línea", t => LineEdits.Rotate(t.Doc, t.C, t.First(true), t.Deg(12)));
        yield return ("Girar el hombro por un punto", t => LineEdits.RotateAbout(t.Doc, t.L1[3], t.At(130, 415), t.Deg(4)));
        yield return ("Fijar y girar", t => LineEdits.SetAndRotate(t.Doc, t.C, t.At(250, -180), t.At(260, -170), t.Deg(15)));
        yield return ("Hacer paralela", t => LineEdits.MakeParallel(t.Doc, t.L1[3], t.R[0], t.First(true)));
        yield return ("Hacer paralela y separar", t => LineEdits.MakeParallelToAxis(t.Doc, t.L1[3], t.Flat(true), t.First(true), 0));
        yield return ("Alargar", t => LineEdits.ChangeLength(t.Doc, t.C, t.First(true), LengthMode.Add, 20));
        yield return ("Largo total de un lado", t => LineEdits.ChangeLength(t.Doc, t.L1[1], t.First(true), LengthMode.Total, 180));
        yield return ("Acortar una curva", t => LineEdits.ChangeLength(t.Doc, t.L1[2], t.First(false), LengthMode.Add, -25));
        yield return ("Cortar línea suelta", t => LineEdits.Split(t.Doc, t.C, t.First(true), 60));
        yield return ("Cortar la sisa", t => LineEdits.Split(t.Doc, t.L1[2], t.First(true), 100));
        yield return ("Cortar el costado por la mitad", t => LineEdits.SplitPercent(t.Doc, t.L1[1], t.First(true), 50));
        yield return ("Cortar por un punto", t => LineEdits.SplitAtPoint(t.Doc, t.L1[2], t.P1[4]));
        yield return ("Unir líneas", t => LineEdits.Join(t.Doc, [t.R[0], t.R[1], t.R[2]]));
        yield return ("Unir dos lados de la pieza", t => LineEdits.Join(t.Doc, [t.L1[1], t.L1[2]]));
        yield return ("Añadir punto", t => LineEdits.InsertPoint(t.Doc, t.L1[2], t.Along(t.L1[2], 60)));
        yield return ("Quitar punto", t => LineEdits.RemovePoint(t.Doc, t.L1[2], t.P1[4]));
        yield return ("Esquina o curva", t => LineEdits.ToggleCorner(t.Doc, t.L1[2], t.P1[4]));
        yield return ("Suavizar", t => LineEdits.Smooth(t.Doc, t.L1[2], null, null));
        yield return ("Aplanar un trozo", t => LineEdits.Flatten(t.Doc, t.L1[2], t.Backwards ? t.Along(t.L1[2], 80) : 10, t.Backwards ? t.Along(t.L1[2], 10) : 80, false));
        yield return ("Paralela desigual", t => LineEdits.OffsetUneven(t.Doc, t.L1[0], [(t.P1[0], 5), (t.P1[2], 15)], false, false));
        yield return ("Redondear esquina", t => LineEdits.RoundCorner(t.Doc, t.Rp[2], 20));
        yield return ("Redondear esquina de la pieza", t => LineEdits.RoundCorner(t.Doc, t.P1[2], 12));

        // ---------- Puntos ----------
        yield return ("Mover puntos", t => PointMovesOf(t, [t.P1[2], t.P1[3]], t.V(6, 2)));
        yield return ("Mover punto por su línea", t => PointMoves.Slide(t.Doc, t.P1[4], t.L1[2], t.Along(t.L1[2], 80)));
        yield return ("Mover punto suave", t => PointMoves.Smooth(t.Doc, t.P1[4], t.V(8, 5), null, null));
        yield return ("Mover una esquina suave", t => PointMoves.Smooth(t.Doc, t.P1[3], t.V(5, 5), null, null));

        // ---------- Piquetes y taladros ----------
        yield return ("Piquete", t => new AddNotchCommand(t.A, t.L1[4], t.Along(t.L1[4], 30)));
        yield return ("Piquete en la mitad de la esquina", t => new AddNotchCommand(t.A, t.L1[1], t.Along(t.L1[1], 0), bisector: true));
        yield return ("Repartir piquetes", t => Spread.OnLine(t.Doc, t.L1[2], SpreadKind.Notch, [.. new[] { 40.0, 80, 120 }.Select(m => t.Along(t.L1[2], m))], 1));
        yield return ("Repartir taladros", t => Spread.Drills(t.Doc, t.At(50, 100), t.At(200, 120), SpreadEnds.Both, 4, null, 3));

        // ---------- Piezas ----------
        yield return ("Mover pieza", t => PieceMoves.Move(t.Doc, t.A, t.V(-50, 20)));
        yield return ("Girar pieza", t => PieceMoves.Rotate(t.Doc, t.A, t.Deg(33), t.At(100, 200)));
        yield return ("Invertir pieza", t => PieceMoves.Flip(t.Doc, t.A, t.Flat(true), !t.Flat(true)));
        yield return ("Invertir sobre una línea", t => PiecePlacing.FlipAbout(t.Doc, t.A, t.L1[5]));
        yield return ("Colocar por punto y línea", t => PieceMoves.PlaceOnto(t.Doc, t.A, t.P1[2], t.L1[1], t.Rp[1], t.R[1]));
        yield return ("Casar bordes", t => PieceMoves.MatchEdge(t.Doc, t.B, t.L2[5], t.L1[1], t.At(240, 15)));
        yield return ("Desdoblar", t => PieceEdits.Unfold(t.Doc, t.A, t.L1[5]));
        yield return ("Pieza espejo", t => PieceEdits.Mirror(t.Doc, t.A, t.L1[5]));
        yield return ("Cortar pieza", t => PieceMaking.Split(t.Doc, t.A, CutPath.Through([t.At(0, 120), t.At(250, 110)]), 10, false, "Arriba", "Abajo", false));
        yield return ("Cortar pieza en quiebro", t => PieceMaking.Split(t.Doc, t.A, CutPath.Through([t.At(-5, 120), t.At(120, 150), t.At(258, 110)]), 10, true, "Arriba", "Abajo", false));
        yield return ("Cortar pieza por su línea", t => PieceMaking.Split(t.Doc, t.A, CutPath.Along(t.L1[6]), 10, false, "Arriba", "Abajo", false));
        yield return ("Vista", t => PieceMaking.Facing(t.Doc, t.A, CutPath.Through([t.At(-5, 300), t.At(250, 290)]), t.At(100, 380), 10, Named));
        yield return ("Doblar pieza", t => PieceMaking.Fold(t.Doc, t.A, CutPath.Through([t.At(-5, 150), t.At(258, 150)]), t.At(100, 50), true, true, 10));
        yield return ("Unir piezas", t => PieceMaking.Join(t.Doc, t.A, t.L1[1], t.B, t.L2[1], false, true, Named));
        yield return ("Encoger", t => Shrinkage.Percent(t.Doc, [t.A], t.Flat(true) ? 5 : -3, t.Flat(true) ? -3 : 5));
        yield return ("Encoger en medida", t => Shrinkage.Linear(t.Doc, [t.A], t.Flat(true) ? 10 : -5, t.Flat(true) ? -5 : 10));

        // ---------- Plegar (0.38) ----------
        yield return ("Plegar por una línea", t => Folding.ByLine(t.Doc, t.A, t.L1[6], t.At(100, 60)));
        yield return ("Plegar por el hilo", t => Folding.ByGrain(t.Doc, t.A, t.At(200, 200)));
        yield return ("Plegar línea con línea", t => Folding.LineToLine(t.Doc, t.A, t.L1[5], t.L1[1], t.At(230, 100)));
        yield return ("Plegar punto con punto", t => Folding.MatchPoints(t.Doc, t.A, new(t.At(0, 0), t.P1[0]), new(t.At(240, 15), t.P1[2])));
        yield return ("Plegar por dos puntos", t => Folding.ByEdge(t.Doc, t.A, new(t.At(0, 350), t.P1[8]), new(t.At(240, 15), t.P1[2]), t.At(150, 350)));
        yield return ("Plegar una pinza", t => new SequenceCommand("Plegar",
            d => Darts.Create(d, t.A, t.L1[0], t.At(120, 4), t.At(120, 130), 30, 110, 0, DartPress.TowardA, true, DartAxis.Square), d => Folding.Dart(d, t.A, 0)));
        yield return ("Plegar un pliegue", t => Folding.Pleats(t.Doc, t.A, [new(t.At(90, 60)), new(t.At(120, 60))]));
        yield return ("Plegar dos pliegues", t => Folding.Pleats(t.Doc, t.A, [new(t.At(60, 60)), new(t.At(80, 60)), new(t.At(170, 60)), new(t.At(150, 60))]));
        yield return ("Desplegar con línea", t => new SequenceCommand("Desplegar",
            d => Folding.ByEdge(d, t.A, new(t.At(0, 350), t.P1[8]), new(t.At(240, 15), t.P1[2]), t.At(150, 350)), d => Folding.Unfold(d, t.A, true)));

        // ---------- Costuras ----------
        yield return ("Margen de un lado", t => new SetSeamCommand(t.A, t.Edge(t.A, t.L1[1]), 25));
        yield return ("Margen en cuña", t => new SetSeamTaperCommand(t.A, t.L1[1], t.Backwards ? 25 : 5, t.Backwards ? 5 : 25));
        yield return ("Margen en un tramo", t => PieceEdits.SeamOnSpan(t.Doc, t.A, t.L1[1], t.Backwards ? t.Along(t.L1[1], 120) : 40, t.Backwards ? t.Along(t.L1[1], 40) : 120, 20));
        foreach (var (kind, size, size2) in new[] { (CornerKind.Slant, 0.0, 0.0), (CornerKind.Miter, 4, 0), (CornerKind.DoubleMiter, 5, 5), (CornerKind.Tab, 15, 0), (CornerKind.Extension, 15, 0), (CornerKind.Mirrored, 0, 0), (CornerKind.Frame, 0, 0), (CornerKind.Squared, 0, 0), (CornerKind.Envelope, 5, 0) })
            yield return ($"Esquina {kind}", t => SeamEdits.Corner(t.Doc, t.A, t.P1[2], kind, size, size2, SeamCorner.UsesLine(kind) ? t.L1[1] : 0, CornerNotch.Perpendicular));
        yield return ("Vuelta del margen", t => SeamEdits.Turnback(t.Doc, t.A, t.L1[1], CornerNotch.None, 1));
        yield return ("Escalón a escuadra", t => SeamEdits.Step(t.Doc, t.A, t.P1[2], CornerKind.PerpendicularStep, t.L1[1], 25, t.L1[1], CornerNotch.None, 1));
        yield return ("Casar esquinas", t => SeamEdits.Match(t.Doc, t.A, t.P1[2], t.L1[1], t.B, t.P2[2], t.L2[1], true, CornerNotch.None, 1));
        yield return ("Lo dibujado es el corte", t => SeamEdits.DrawnIsCut(t.Doc, t.A, 10));

        yield return ("Dibujar el corte", t => SeamEdits.DrawTheCut(t.Doc, t.A));

        // ---------- Pliegues, fruncidos y holgura ----------
        foreach (var kind in Enum.GetValues<PleatKind>())
        {
            yield return ($"Pliegue {kind} de borde a borde", t => Pleats.Create(t.Doc, t.A, t.At(120, 4), t.At(120, 417.5), kind, PleatReach.EdgeToEdge, 10, null, null, PleatSide.TowardFixed, false));
            yield return ($"Pliegue {kind} a un punto", t => Pleats.Create(t.Doc, t.A, t.At(0, 100), t.At(130, 100), kind, PleatReach.ToPoint, 10, null, null, PleatSide.TowardFixed, false));
        }
        yield return ("Pliegue solo marcado", t => Pleats.Create(t.Doc, t.A, t.At(120, 4), t.At(120, 417.5), PleatKind.Knife, PleatReach.EdgeToEdge, 10, null, null, PleatSide.TowardFixed, true));
        yield return ("Fruncido", t => Gathers.Create(t.Doc, t.A, t.At(0, 0), t.At(240, 15), 320, 240, null, null, false, true));
        yield return ("Fruncido en abanico", t => Gathers.Create(t.Doc, t.A, t.At(0, 0), t.At(240, 15), 320, 240, null, null, true, false));
        yield return ("Holgura gradual", t => Ease.Apply(t.Doc, [new EasePiece(t.A, t.L1[0], [t.L1[1]], null, null)], 20, EaseMode.Gradual));
        yield return ("Holgura igual", t => Ease.Apply(t.Doc, [new EasePiece(t.A, null, [t.L1[1]], null, null)], 20, EaseMode.Uniform));
        yield return ("Cortar y abrir", t => Fullness.Slash(t.Doc, [t.A], [(t.At(120, 4), t.At(120, 417.5))], 20, 20, t.At(30, 200), false));
        yield return ("Cortar y abrir en cuña", t => Fullness.Slash(t.Doc, [t.A], [(t.At(120, 417.5), t.At(120, 4))], 0, 30, t.At(30, 200), false));
        yield return ("Holgura en línea", t => Fullness.Along(t.Doc, t.A, t.L1[0], t.L1[3], t.L1[5], 20, null, null));

        // ---------- Pinzas (el repaso entero está en DartReviewTests) ----------
        yield return ("Pinza", t => Darts.Create(t.Doc, t.A, t.L1[0], t.At(120, 4), t.At(120, 130), 30, 110, 0, DartPress.TowardA, true, DartAxis.Square));

        // ---------- Tallas ----------
        yield return ("Copiar regla", t => GradeEdits.Copy(t.Doc, t.P1[3], [t.P1[8]], GradePart.Both, false, false));
        yield return ("Punto escalado", t => GradeEdits.AddGradePoint(t.Doc, t.L1[0], t.P1[1]));
        yield return ("Igualar largo", t => AutoGrade.MatchLine(t.Doc, t.L1[1], t.P1[3], [t.L2[2]], t.Flat(false)));
        yield return ("Mantener ángulo de la esquina", t => AutoGrade.KeepAngleEdge(t.Doc, t.P1[8], t.P1[0], t.P1[2], t.Flat(true) ? GradeWay.X : GradeWay.Y, null));
        yield return ("Paralela en tallas", t => AutoGrade.Parallel(t.Doc, t.P1[3], t.P1[2], GradeWay.Length, t.Each(5.0)));
        yield return ("Distancia fija", t => AutoGrade.AlongLine(t.Doc, t.P1[4], t.L1[2], t.P1[3], null));
        yield return ("Hasta el contorno", t => AutoGrade.ToContour(t.Doc, t.P1[10], t.Flat(true)));
        yield return ("Por desplazamiento", t => AutoGrade.Offset(t.Doc, t.A, t.P1[2], t.Each(t.How == "espejo" ? 5.0 : 3.0), t.Each(t.How == "espejo" ? 3.0 : 5.0)));
    }

    private static Table Again(Func<Table, ICommand> make)
    {
        var t = new Table(Ways[0]);
        t.Stack.Execute(make(t));
        return t;
    }

    private static ICommand PointMovesOf(Table t, int[] points, Vec2 delta) => PointEdits.MovePoints(t.Doc, points, delta);

    [Fact]
    public void Todas_las_operaciones_salen_igual_se_dibuje_como_se_dibuje()
    {
        var wrong = new List<string>();
        var before = Ways.ToDictionary(w => w, w => Picture(new Table(w)));
        foreach (var way in Ways.Skip(1)) wrong.AddRange(Compare("(sin hacer nada)", way, before["de pie"], before[way]));
        foreach (var (name, make) in Operations())
        {
            Dictionary<string, List<Vec2[]>>? expected = null;
            Table? standing = null;
            foreach (var way in Ways)
            {
                var t = new Table(way);
                var clean = Text(t.Doc);
                try
                {
                    t.Stack.Execute(make(t));
                }
                catch (Exception e)
                {
                    wrong.Add($"{name}, {way}: no se pudo: {(e is ArgumentException ? "" : e.GetType().Name + " ")}{e.Message}");
                    continue;
                }
                try
                {
                    var after = Text(t.Doc);
                    if (after == clean) wrong.Add($"{name}, {way}: no ha hecho nada");
                    if (Text(GbcSerializer.Deserialize(GbcSerializer.Serialize(t.Doc))) != after) wrong.Add($"{name}, {way}: al guardar y abrir cambia");
                    wrong.AddRange(Loose(t).Select(x => $"{name}, {way}: {x}"));
                    var picture = Picture(t);
                    if (expected is null) (expected, standing) = (picture, Again(make));
                    else if (PlacedOnScreen(name)) wrong.AddRange(ComparePieces(name, way, standing!, t));
                    else wrong.AddRange(Compare(name, way, expected, picture));
                    t.Stack.Undo();
                    if (Text(t.Doc) != clean) wrong.Add($"{name}, {way}: al deshacer no queda como estaba");
                    t.Stack.Redo();
                    if (Text(t.Doc) != after) wrong.Add($"{name}, {way}: al rehacer no queda igual");
                }
                catch (Exception e)
                {
                    wrong.Add($"{name}, {way}: al mirar: {e.GetType().Name} {e.Message} {string.Join(" < ", (e.StackTrace ?? "").Split('\n').Take(5).Select(l => l.Trim().Split(" in ")[0]))}");
                }
            }
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} fallos:\n" + string.Join("\n", wrong));
    }

    /// <summary>Lo que tiene sentido que deje de ser simétrico (sacarla entera) o que no se deje hacer con media pieza.</summary>
    private static readonly string[] EndsMirror = ["Desdoblar"];

    [Fact]
    public void Todas_las_operaciones_respetan_una_pieza_simetrica()
    {
        var wrong = new List<string>();
        foreach (var (name, make) in Operations())
            foreach (var way in Ways)
            {
                var t = new Table(way);
                t.Stack.Execute(PieceEdits.MakeMirrored(t.Doc, t.A, t.L1[5], MirrorNotches.Both));
                var clean = Text(t.Doc);
                var step = "al hacerlo";
                try
                {
                    t.Stack.Execute(make(t));
                    step = "al mirarla entera";
                    var after = Text(t.Doc);
                    foreach (var k in Enumerable.Range(0, t.Doc.Sizes.Count))
                    {
                        var whole = t.Doc.ForSize(k).Whole;
                        foreach (var piece in t.Doc.Pieces.Where(t.Doc.IsMirrored))
                        {
                            var half = t.Doc.ForSize(k).PieceOf(piece.Id);
                            if (t.Doc.ForSize(k).MirrorProblem(half) is { } problem) wrong.Add($"{name}, {way}, talla {k}: {problem}");
                            else if (Math.Abs(Area(whole, piece.Id) - 2 * Area(t.Doc.ForSize(k), piece.Id)) > 20) wrong.Add($"{name}, {way}, talla {k}: «{piece.Name}» entera mide {Area(whole, piece.Id):0}, y dos mitades {2 * Area(t.Doc.ForSize(k), piece.Id):0}");
                        }
                    }
                    if (!t.Doc.Pieces.Any(t.Doc.IsMirrored) && !EndsMirror.Contains(name)) wrong.Add($"{name}, {way}: ya no hay ninguna pieza simétrica");
                    if (Text(GbcSerializer.Deserialize(GbcSerializer.Serialize(t.Doc))) != after) wrong.Add($"{name}, {way}: al guardar y abrir cambia");
                    step = "al deshacer";
                    t.Stack.Undo();
                    if (Text(t.Doc) != clean) wrong.Add($"{name}, {way}: al deshacer no queda como estaba");
                    t.Stack.Redo();
                    if (Text(t.Doc) != after) wrong.Add($"{name}, {way}: al rehacer no queda igual");
                }
                catch (ArgumentException e) when (step == "al hacerlo")
                {
                    if (!e.Message.Contains("simétrica")) wrong.Add($"{name}, {way}: no se pudo: {e.Message}");
                    if (Text(t.Doc) != clean) wrong.Add($"{name}, {way}: no se pudo, y deja algo cambiado");
                }
                catch (Exception e)
                {
                    wrong.Add($"{name}, {way}: {step}: {e.GetType().Name} {e.Message} {string.Join(" < ", (e.StackTrace ?? "").Split('\n').Take(4).Select(l => l.Trim().Split(" in ")[0]))}");
                }
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} fallos:\n" + string.Join("\n", wrong));

        static double Area(PatternDocument doc, int piece) => Math.Abs(Polygon.SignedArea(doc.PieceCutLine(doc.PieceOf(piece))));
    }

    /// <summary>Ponen la pieza nueva a la derecha de la pantalla, o llaman «de arriba» a la que queda arriba: ahí solo se mira que sean las mismas piezas.</summary>
    private static bool PlacedOnScreen(string name) => name.StartsWith("Cortar pieza", StringComparison.Ordinal) || name is "Vista";

    private static IEnumerable<string> ComparePieces(string name, string way, Table a, Table b)
    {
        for (var k = 0; k < a.Doc.Sizes.Count; k++)
        {
            static double[] Of(PatternDocument d) => [.. d.Pieces.SelectMany(p => new[] { Math.Abs(Polygon.SignedArea(d.PieceSewLine(p))) / 100, Math.Abs(Polygon.SignedArea(d.PieceCutLine(p))) / 100, Polygon.Perimeter(d.PieceSewLine(p)), p.Notches.Count, p.Drills.Count }).Order()];
            var (x, y) = (Of(a.Doc.ForSize(k)), Of(b.Doc.ForSize(k)));
            if (x.Length != y.Length || x.Zip(y).Any(v => Math.Abs(v.First - v.Second) > 0.5))
            {
                yield return $"{name}, {way}: talla {a.Doc.Sizes.Names[k]}: las piezas no son las mismas: {string.Join(" ", x.Select(v => $"{v:0.0}"))} | {string.Join(" ", y.Select(v => $"{v:0.0}"))}";
                yield break;
            }
        }
    }

    private static string Text(PatternDocument doc) => System.Text.RegularExpressions.Regex.Replace(GbcSerializer.Serialize(doc), "\"nextId\": \\d+", "");

    /// <summary>Restos: puntos que no son de ninguna línea y piquetes que se salen de la suya.</summary>
    private static IEnumerable<string> Loose(Table t)
    {
        var used = t.Doc.Lines.SelectMany(l => l.PointIds).ToHashSet();
        var start = new Table(t.How).Doc.Points.Select(p => p.Id).ToHashSet();
        var left = t.Doc.Points.Count(p => !used.Contains(p.Id) && start.Contains(p.Id));
        if (left > 0) yield return $"quedan {left} puntos sueltos";
        foreach (var piece in t.Doc.Pieces)
            foreach (var n in piece.Notches)
                if (t.Doc.FindLine(n.LineId) is not { } line || !piece.UsesLine(n.LineId)) yield return $"{piece.Name}: un piquete no está en el contorno";
                else if (n.AlongMm < -0.01 || n.AlongMm > t.Doc.LineLength(line) + 0.01) yield return $"{piece.Name}: un piquete se sale de su línea";
    }

    /// <summary>Todo lo que se ve, en todas las tallas, puesto de pie: contornos, cortes, piquetes, taladros y líneas.</summary>
    private static Dictionary<string, List<Vec2[]>> Picture(Table t)
    {
        var back = t.T.Inverse();
        var seen = new Dictionary<string, List<Vec2[]>>();
        void Add(string what, IEnumerable<Vec2> points)
        {
            if (!seen.TryGetValue(what, out var list)) seen[what] = list = [];
            list.Add([.. points.Select(back.Apply)]);
        }
        for (var k = 0; k < t.Doc.Sizes.Count; k++)
        {
            var doc = t.Doc.ForSize(k);
            var size = $"talla {t.Doc.Sizes.Names[k]}";
            foreach (var p in doc.Pieces)
            {
                var (sew, cut) = (doc.PieceSewLine(p), doc.PieceCutLine(p));
                Add($"{size}, costura de {p.Name}", sew.Append(sew[0]));
                Add($"{size}, corte de {p.Name}", cut.Append(cut[0]));
                foreach (var n in p.Notches) Add($"{size}, piquetes de {p.Name}", [doc.NotchGeometry(p, n).Outer]);
                foreach (var d in p.Drills) Add($"{size}, taladros de {p.Name}", [d.Position]);
                Add($"{size}, hilo de {p.Name}", [p.GrainStart, p.GrainEnd]);
                if (doc.FoldOf(p.Id) is null) continue;
                // Plegada: tiene que verse, y verse igual.
                var folded = FoldedView.Of(doc, p);
                Add($"{size}, {p.Name} se ve plegada", [new Vec2(folded is null ? 1000 : 0, 0)]);
                foreach (var l in folded?.Lines ?? []) if (l.Part is not FoldedPart.Notch) Add($"{size}, {p.Name} plegada: {l.Part}", l.Points);
                foreach (var f in folded?.FoldLines ?? []) Add($"{size}, {p.Name}: dobleces", [f.A, f.B]);
            }
            foreach (var l in doc.Lines) Add($"{size}, líneas", doc.LinePolyline(l));
        }
        return seen;
    }

    private static IEnumerable<string> Compare(string name, string way, Dictionary<string, List<Vec2[]>> expected, Dictionary<string, List<Vec2[]>> actual)
    {
        var said = 0;
        foreach (var what in expected.Keys.Union(actual.Keys))
        {
            if (said >= 3) yield break;
            var (a, b) = (expected.GetValueOrDefault(what) ?? [], actual.GetValueOrDefault(what) ?? []);
            if (a.Count != b.Count)
            {
                said++;
                yield return $"{name}, {way}: {what}: de pie hay {a.Count} y así {b.Count}";
                continue;
            }
            var far = Math.Max(Away(a, b), Away(b, a));
            // Al cerrar una pinza, una décima en su ancho se nota tres veces más en la otra punta de la pieza.
            if (far <= (name == "Plegar una pinza" ? 0.6 : 0.25)) continue;
            said++;
            yield return $"{name}, {way}: {what}: se aparta {far:0.00} mm";
        }
    }

    /// <summary>Lo más lejos que queda un punto de un dibujo del otro dibujo.</summary>
    private static double Away(List<Vec2[]> a, List<Vec2[]> b) =>
        a.SelectMany(x => x).Select(p => b.Min(l => l.Length == 1 ? l[0].DistanceTo(p) : Polyline.Closest(l, p).Distance)).DefaultIfEmpty(0).Max();

    /// <summary>Al alargar una línea por un lado, el piquete se queda donde estaba, se dibujara en el sentido que se dibujara.</summary>
    [Theory]
    [InlineData("de pie")]
    [InlineData("al revés")]
    public void El_piquete_se_queda_en_su_sitio_al_cambiar_la_linea(string how)
    {
        var t = new Table(how);
        Vec2 Notch() => Polyline.AtDistance(t.Doc.LinePolyline(t.Line(t.L1[1])), t.Doc.PieceOf(t.A).Notches.First(n => n.LineId == t.L1[1]).AlongMm).Point;
        var at = Notch();
        t.Stack.Execute(LineEdits.MoveParallel(t.Doc, t.L1[0], 12, t.At(120, -50)));
        Assert.True(Notch().DistanceTo(at) < 0.2, $"se ha ido {Notch().DistanceTo(at):0.00} mm");
        t.Stack.Undo();
        Assert.Equal(at, Notch());
        // Si se mueve la línea entera, el piquete va con ella.
        t.Stack.Execute(LineEdits.Translate(t.Doc, t.L1[1], new Vec2(8, 3)));
        Assert.True(Notch().DistanceTo(at + new Vec2(8, 3)) < 1e-6);
    }

    /// <summary>«Solo marcar» respeta «el otro lado» y sus líneas llegan al borde aunque esté en cuesta, en todas las tallas.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pliegue_solo_marcado_llega_al_borde_y_va_al_lado_que_se_diga(bool towardGrain)
    {
        var t = new Table("de pie");
        t.Stack.Execute(Pleats.Create(t.Doc, t.A, t.At(120, 4), t.At(120, 417.5), PleatKind.Knife, PleatReach.EdgeToEdge, 10, null, null, PleatSide.TowardFixed, true, openSide: towardGrain ? t.At(20, 200) : null));
        var pleat = Assert.Single(t.Doc.PieceOf(t.A).Pleats);
        for (var k = 0; k < t.Doc.Sizes.Count; k++)
        {
            var d = t.Doc.ForSize(k);
            var sew = d.PieceSewLine(d.PieceOf(t.A));
            foreach (var v in pleat.LineIds.SelectMany(id => d.LineVertices(d.LineOf(id))))
                Assert.True(Polyline.Closest([.. sew, sew[0]], v).Distance < 1.5, $"talla {k}: a {Polyline.Closest([.. sew, sew[0]], v).Distance:0.00} mm del borde");
        }
        var second = t.Doc.LineVertices(t.Doc.LineOf(pleat.LineIds[^1]))[0];
        Assert.Equal(towardGrain ? 100 : 140, second.X, 0.5);
    }

    /// <summary>
    /// Cortar por una línea que va por encima del borde no parte nada: antes salía una pieza sin tela y el archivo guardado no se podía volver a abrir.
    /// </summary>
    [Fact]
    public void Cortar_por_encima_del_borde_avisa()
    {
        var t = new Table("de pie");
        var before = Text(t.Doc);
        // De punta a punta del centro, que es recto.
        var e = Assert.Throws<ArgumentException>(() => t.Stack.Execute(PieceMaking.Split(t.Doc, t.A, CutPath.Through([t.At(0, 100), t.At(0, 200)]), 10, false, null, null, false)));
        Assert.Contains("por dentro", e.Message);
        Assert.Equal(before, Text(t.Doc));
    }

    /// <summary>Un proyecto con dos rectas entre los mismos puntos se abre: rechazarlo era perder el trabajo.</summary>
    [Fact]
    public void Un_archivo_con_una_recta_repetida_se_abre()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var draw = Construct.Rectangle(Vec2.Zero, 100, 50);
        stack.Execute(draw);
        var line = doc.LineOf(draw.CreatedLineIds[0]);
        stack.Execute(new ApplyEditCommand("Repetida", d =>
        {
            var batch = new EditBatch();
            batch.AddedLines.Add(new LineEntity(batch.NewId(d), [line.EndPointId, line.StartPointId], LineKind.Straight, null));
            return batch;
        }));
        Assert.Equal(5, GbcSerializer.Deserialize(GbcSerializer.Serialize(doc)).Lines.Count);
    }
}
