using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// 0.37.1: repaso de todas las pinzas en un delantero con cintura, sisa y escote curvos y con tallas, dibujado de pie, tumbado, en espejo y con
/// las líneas al revés. En cada operación se mide lo que tiene que cumplirse siempre.
/// </summary>
public class DartReviewTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly List<string> wrong = [];
    private Affine2 t = Affine2.Identity;
    private int piece;
    private int waist, side, armhole, shoulder, neck;

    public DartReviewTests() => stack = new UndoStack(doc);

    private PieceEntity P => doc.PieceOf(piece);

    private Vec2 At(double x, double y) => t.Apply(new Vec2(x, y));

    private DartShape Shape(int i, PatternDocument? d = null) => DartGeometry.Shape(d ?? doc, (d ?? doc).PieceOf(piece), (d ?? doc).PieceOf(piece).Darts[i]);

    private double Area => AreaOf(doc);

    /// <summary>Tras girar partes de la pieza el ancho depende de lo larga que sea la pinza en cada talla.</summary>
    private bool turned;

    /// <summary>Puntas distintas: dos pinzas que comparten la punta llevan un solo taladro.</summary>
    private int Tips
    {
        get
        {
            var tips = new List<Vec2>();
            for (var i = 0; i < P.Darts.Count; i++)
                if (!tips.Any(q => q.DistanceTo(Shape(i).Apex) < 0.05)) tips.Add(Shape(i).Apex);
            return tips.Count;
        }
    }

    private double AreaOf(PatternDocument d) => Math.Abs(Polygon.SignedArea(d.PieceSewLine(d.PieceOf(piece))));

    private double RimOf(PatternDocument d)
    {
        var p = d.PieceOf(piece);
        var legs = p.Darts.SelectMany(x => new[] { x.LegALineId, x.LegBLineId }).ToHashSet();
        return p.Edges.Where(e => !legs.Contains(e.LineId)).Sum(e => d.LineLength(d.LineOf(e.LineId)));
    }

    private IReadOnlyList<(double Area, double Rim)> Sizes() =>
        [.. Enumerable.Range(0, doc.Sizes.Count).Select(k => doc.ForSize(k)).Select(d => (AreaOf(d), RimOf(d)))];

    /// <summary>Lo que mide el contorno sin las patas de las pinzas.</summary>
    private double Rim => RimOf(doc);

    private void Bodice(string how, bool graded)
    {
        t = how switch
        {
            "tumbado" => Affine2.Rotation(Vec2.Zero, -Math.PI / 2),
            "espejo" => Affine2.Reflection(Vec2.Zero, new Vec2(0, 1)),
            _ => Affine2.Identity,
        };
        // Cintura, costado, sisa, hombro, escote y centro.
        Vec2[] p = [new(0, 0), new(120, 4), new(240, 15), new(260, 180), new(200, 245), new(190, 400), new(70, 430), new(45, 372), new(0, 350)];
        int[][] lines = [[0, 1, 2], [2, 3], [3, 4, 5], [5, 6], [6, 7, 8], [8, 0]];
        if (how == "al revés") lines = [.. lines.Select(l => l.Reverse().ToArray())];
        var draw = AddGeometryCommand.WithCorners([.. p.Select(t.Apply)],
            [.. lines.Select(l => (l.Length == 2 ? LineKind.Straight : LineKind.Curve, l.Select(VertexRef.New).ToArray(), Array.Empty<int>()))], "Delantero");
        stack.Execute(draw);
        (waist, side, armhole, shoulder, neck) = (draw.CreatedLineIds[0], draw.CreatedLineIds[1], draw.CreatedLineIds[2], draw.CreatedLineIds[3], draw.CreatedLineIds[4]);
        var create = new CreatePieceCommand(draw.CreatedLineIds, "Delantero", 10);
        stack.Execute(create);
        piece = create.CreatedId;
        stack.Execute(new SetGrainCommand(piece, At(30, 60), At(30, 300)));
        if (!graded) return;
        void Grade(int i, double x, double y) => stack.Execute(new SetGradeCommand(draw.CreatedPointIds[i], [.. Enumerable.Repeat(t.Linear(new Vec2(x, y)), doc.Sizes.StepCount)]));
        Grade(1, 5, 0);
        Grade(2, 10, 0);
        Grade(3, 10, 4);
        Grade(4, 7, 6);
        Grade(5, 5, 9);
        Grade(6, 2, 10);
        Grade(7, 1, 9);
        Grade(8, 0, 8);
    }

    private void Say(string step, bool ok, string what)
    {
        if (!ok) wrong.Add($"{step}: {what}");
    }

    private void Near(string step, string what, double expected, double actual, double tolerance = 0.05) =>
        Say(step, Math.Abs(expected - actual) <= tolerance, $"{what}: tenía que ser {expected:0.###} y es {actual:0.###}");

    /// <summary>Hace la operación, mide y la deshace; el documento tiene que quedar idéntico.</summary>
    private void Do(string step, Func<ICommand> make, Action measure, bool keep = false, bool turns = false)
    {
        // En todas las tallas: la pinza mide lo mismo o, si se gira la pieza, no cambian ni la tela ni el contorno.
        var sizes = turns ? Sizes() : null;
        var before = GbcSerializer.Serialize(doc);
        try
        {
            stack.Execute(make());
        }
        catch (ArgumentException e)
        {
            wrong.Add($"{step}: no se pudo: {e.Message}");
            return;
        }
        try
        {
            turned |= turns;
            Always(step, sizes);
            measure();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            wrong.Add($"{step}: al medir: {e.Message}");
        }
        if (turns && !keep) turned = false;
        var after = GbcSerializer.Serialize(doc);
        stack.Undo();
        // El contador de identificadores no vuelve atrás: el resto tiene que ser idéntico.
        Say(step, Same(before, GbcSerializer.Serialize(doc)), "al deshacer no queda como estaba");
        stack.Redo();
        Say(step, Same(after, GbcSerializer.Serialize(doc)), "al rehacer no queda igual");
        if (!keep) stack.Undo();
    }

    private static bool Same(string a, string b)
    {
        static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\"nextId\": \\d+", "");
        return Clean(a) == Clean(b);
    }

    /// <summary>Lo que se cumple siempre, se haga lo que se haga.</summary>
    private void Always(string step, IReadOnlyList<(double Area, double Rim)>? sizes)
    {
        for (var i = 0; i < P.Darts.Count; i++)
        {
            Say(step, DartGeometry.Problem(doc, P, P.Darts[i]) is null, $"pinza {i + 1} no válida: {DartGeometry.Problem(doc, P, P.Darts[i])}");
            var s = Shape(i);
            Say(step, P.Drills.Any(h => h.Position.DistanceTo(s.Apex) < 0.05), $"pinza {i + 1}: el taladro no está en la punta");
            foreach (var (leg, mouth, name) in new[] { (P.Darts[i].LegALineId, s.MouthA, "A"), (P.Darts[i].LegBLineId, s.MouthB, "B") })
                Say(step, P.Notches.Any(n => n.LineId == leg && Polyline.AtDistance(doc.LinePolyline(doc.LineOf(leg)), n.AlongMm).Point.DistanceTo(mouth) < 0.05), $"pinza {i + 1}: el piquete {name} no está en la boca");
        }
        Say(step, P.Drills.Count == Tips + Darts.FoldedDarts(doc, P).Count, $"hay {P.Drills.Count} taladros para {P.Darts.Count} pinzas");
        // Ni puntos ni líneas sueltos.
        var used = doc.Lines.SelectMany(l => l.PointIds).ToHashSet();
        Say(step, doc.Points.All(q => used.Contains(q.Id)), $"quedan {doc.Points.Count(q => !used.Contains(q.Id))} puntos sueltos");
        var mine = P.Edges.Select(e => e.LineId).Concat(P.Internals.Select(i => i.LineId)).ToHashSet();
        Say(step, doc.Lines.All(l => mine.Contains(l.Id)), "quedan líneas sueltas");
        // El corte rodea la costura con su margen.
        var cut = doc.PieceCutLine(P);
        Say(step, Math.Abs(Polygon.SignedArea(cut)) > Area, "la línea de corte no rodea la pieza");
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Say(step, back.PieceOf(piece).Darts.SequenceEqual(P.Darts), "al guardar y abrir cambian las pinzas");
        if (sizes is not null)
        {
            var now = Sizes();
            for (var k = 0; k < sizes.Count; k++)
            {
                Near(step, $"talla {doc.Sizes.Names[k]}, tela", sizes[k].Area, now[k].Area, sizes[k].Area * 0.0015);
                Near(step, $"talla {doc.Sizes.Names[k]}, contorno", sizes[k].Rim, now[k].Rim, 0.6);
            }
        }
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var sized = doc.ForSize(k);
            for (var i = 0; i < P.Darts.Count; i++)
            {
                if (DartGeometry.Problem(sized, sized.PieceOf(piece), P.Darts[i]) is { } problem)
                {
                    wrong.Add($"{step}: talla {doc.Sizes.Names[k]}, pinza {i + 1}: {problem}");
                    continue;
                }
                if (turned) continue;
                var (now, s) = (Shape(i), Shape(i, sized));
                Near(step, $"talla {doc.Sizes.Names[k]}, ancho de la pinza {i + 1}", now.MouthMm, s.MouthMm, 1);
                Near(step, $"talla {doc.Sizes.Names[k]}, largo de la pinza {i + 1}", now.LengthMm, s.LengthMm, 1);
            }
        }
    }

    private int LineAt(double x, double y) => P.Edges.Where(e => !P.Darts.Any(d => d.LegALineId == e.LineId || d.LegBLineId == e.LineId))
        .MinBy(e => Polyline.Closest(doc.LinePolyline(doc.LineOf(e.LineId)), At(x, y)).Distance).LineId;

    [Theory]
    [InlineData("de pie", false)]
    [InlineData("tumbado", false)]
    [InlineData("espejo", false)]
    [InlineData("al revés", false)]
    [InlineData("de pie", true)]
    [InlineData("al revés", true)]
    public void Todas_las_pinzas(string how, bool graded)
    {
        Bodice(how, graded);
        var (area, rim) = (Area, Rim);
        var (ancho, largo) = (30.0, 120.0);
        ICommand New(DartAxis axis, DartPress press = DartPress.TowardA, double back = 0) =>
            Darts.Create(doc, piece, waist, At(120, 4), At(118, 130), ancho, largo, back, press, true, axis);

        foreach (var axis in Enum.GetValues<DartAxis>())
            foreach (var press in Enum.GetValues<DartPress>())
                Do($"Pinza {axis} {press}", () => New(axis, press), () =>
                {
                    var s = Shape(0);
                    Near("Pinza " + axis, "ancho", ancho, s.MouthMm, 0.2);
                    Near("Pinza " + axis, "largo", largo, s.LengthMm, 0.3);
                    Near("Pinza " + axis, "contorno sin la boca", rim - ancho, Rim, 0.3);
                });
        Do("Pinza con retroceso", () => New(DartAxis.Square, back: 20), () => Near("Pinza con retroceso", "largo", largo - 20, Shape(0).LengthMm, 0.3));

        Do("Pinza", () => New(DartAxis.Square), () => { }, keep: true);
        if (P.Darts.Count == 0)
        {
            Assert.Fail(string.Join("\n", wrong));
            return;
        }
        var start = Shape(0);
        (area, rim) = (Area, Rim);

        Do("Ancho 5", () => Darts.Adjust(doc, piece, 0, 50, null), () =>
        {
            Near("Ancho 5", "ancho", 50, Shape(0).MouthMm);
            Near("Ancho 5", "largo", start.LengthMm, Shape(0).LengthMm);
        });
        Do("Largo 9", () => Darts.Adjust(doc, piece, 0, null, 90), () =>
        {
            Near("Largo 9", "ancho", start.MouthMm, Shape(0).MouthMm);
            Near("Largo 9", "largo", 90, Shape(0).LengthMm);
        });
        foreach (var leg in Enum.GetValues<DartSide>())
        {
            Do($"Ancho 5 por {leg}", () => Darts.Resize(doc, piece, 0, 50, leg, null), () => Near($"Ancho 5 por {leg}", "ancho", 50, Shape(0).MouthMm));
            Do($"Ancho 5 por {leg} cortando", () => Darts.Resize(doc, piece, 0, 50, leg, At(130, 415)), () =>
            {
                Near($"Ancho 5 por {leg} cortando", "ancho", 50, Shape(0).MouthMm);
                Near($"Ancho 5 por {leg} cortando", "contorno", rim, Rim, 0.3);
            });
        }
        foreach (var mode in Enum.GetValues<DartEqualize>().Where(m => m != DartEqualize.None))
            Do($"Igualar {mode}", () => Darts.Equalize(doc, piece, 0, mode), () => Near($"Igualar {mode}", "diferencia de las patas", 0, Shape(0).Apex.DistanceTo(Shape(0).MouthA) - Shape(0).Apex.DistanceTo(Shape(0).MouthB), 0.001));

        // Trasladar: entera y la mitad, a cada borde y a una esquina. La tela no cambia y el contorno mide lo mismo.
        foreach (var (name, x, y) in new[] { ("costado", 250.0, 100.0), ("hombro", 130.0, 415.0), ("sisa", 201.0, 240.0), ("escote", 44.0, 370.0), ("centro", 0.0, 200.0), ("esquina hombro-sisa", 190.0, 400.0), ("esquina costado-cintura", 240.0, 15.0) })
            foreach (var percent in new[] { 100.0, 50.0 })
            {
                var step = $"Trasladar {percent} % a {name}";
                Do(step, () => Darts.Transfer(doc, piece, 0, LineAt(x, y), At(x, y), percent), () =>
                {
                    Say(step, P.Darts.Count == (percent == 100 ? 1 : 2), $"quedan {P.Darts.Count} pinzas");
                    Near(step, "tela", area, Area, area * 0.0005);
                    Near(step, "contorno", rim, Rim, 0.5);
                    Near(step, "suma de ángulos", start.AngleRad, Enumerable.Range(0, P.Darts.Count).Sum(i => Shape(i).AngleRad), 0.002);
                }, turns: true);
            }
        // Girando en otro sitio que la punta la tela cambia; lo que no cambia es el contorno.
        turned = true;
        var sizesBefore = Sizes();
        Do("Trasladar con punto de giro y largo", () => Darts.Transfer(doc, piece, 0, LineAt(130, 415), At(130, 415), 100, start.Apex + (start.Apex - start.MouthCenter).Normalized() * 60, 90), () =>
        {
            Near("Trasladar con punto de giro y largo", "largo", 90, Shape(0).LengthMm, 0.1);
            foreach (var (was, now) in sizesBefore.Zip(Sizes())) Near("Trasladar con punto de giro y largo", "contorno en cada talla", was.Rim, now.Rim, 0.6);
        });
        turned = false;

        // Repartir en la cintura, y volver a juntar por los dos caminos.
        Do("Repartir en una", () => Darts.Spread(doc, piece, 0, [At(60, 1)], 15), () =>
        {
            Near("Repartir en una", "suma de anchos", start.MouthMm, Shape(0).MouthMm + Shape(1).MouthMm, 0.1);
            Near("Repartir en una", "tela", area, Area, area * 0.001);
            Near("Repartir en una", "contorno", rim, Rim, 0.5);
        }, keep: true);
        if (P.Darts.Count == 2)
        {
            Do("Juntar en la misma línea", () => Darts.Combine(doc, piece, 1, 0, rotate: false), () =>
            {
                Say("Juntar en la misma línea", P.Darts.Count == 1, $"quedan {P.Darts.Count} pinzas");
                Near("Juntar en la misma línea", "ancho", start.MouthMm, Shape(0).MouthMm, 0.1);
                Near("Juntar en la misma línea", "tela", area, Area, area * 0.001);
            });
            Do("Trasladar la segunda", () => Darts.Transfer(doc, piece, 1, LineAt(0, 200), At(0, 200), 100), () => { }, turns: true);
            stack.Undo();
        }
        Do("Repartir en dos", () => Darts.Spread(doc, piece, 0, [At(60, 1), At(190, 10)], 20), () =>
        {
            Say("Repartir en dos", P.Darts.Count == 3, $"quedan {P.Darts.Count} pinzas");
            Near("Repartir en dos", "suma de anchos", start.MouthMm, Enumerable.Range(0, P.Darts.Count).Sum(i => Shape(i).MouthMm), 0.2);
        });
        Do("Mitad al costado", () => Darts.Transfer(doc, piece, 0, LineAt(250, 100), At(250, 100), 50), () => { }, keep: true, turns: true);
        if (P.Darts.Count == 2)
        {
            Do("Juntar girando", () => Darts.Combine(doc, piece, 1, 0, rotate: true), () =>
            {
                Say("Juntar girando", P.Darts.Count == 1, $"quedan {P.Darts.Count} pinzas");
                Near("Juntar girando", "ancho", start.MouthMm, Shape(0).MouthMm, 0.3);
                Near("Juntar girando", "tela", area, Area, area * 0.001);
            }, turns: true);
            stack.Undo();
            turned = false;
        }

        // Cerrar y abrir, y la salida: el pico, con la pinza doblada, cae en el borde.
        Do("Igualar para cerrar", () => Darts.Equalize(doc, piece, 0, DartEqualize.Shorter), () => { }, keep: true);
        var even = Shape(0);
        foreach (var press in Enum.GetValues<DartPress>())
        {
            Do($"Cerrar {press}", () => Darts.Fold(doc, piece, 0, press, true, true, true, 1), () =>
            {
                Say($"Cerrar {press}", P.Darts.Count == 0 && Darts.FoldedDarts(doc, P).Count == 1, "no quedó cerrada");
                Peak($"Cerrar {press}", doc.PointOf(Darts.FoldedDarts(doc, P)[0].PeakPointId).Position, even, press);
            }, keep: true);
            Do($"Abrir {press}", () => Darts.Unfold(doc, piece, even.Apex), () =>
            {
                Say($"Abrir {press}", P.Darts.Count == 1 && P.Internals.Count == 0, "no se abrió");
                Near($"Abrir {press}", "ancho", even.MouthMm, Shape(0).MouthMm);
            });
            stack.Undo();
        }
        Do("Salida", () => Darts.Cap(doc, piece, 0), () =>
        {
            Say("Salida", P.Internals.Count == 2, "no se dibujó");
            var tip = P.Internals.SelectMany(i => doc.LineOf(i.LineId).PointIds).GroupBy(x => x).First(g => g.Count() == 2).Key;
            Peak("Salida", doc.PointOf(tip).Position, even, P.Darts[0].Press);
        });
        stack.Undo();

        Do("Quitar en la esquina", () => Darts.Remove(doc, piece, 0, doc.Points.MinBy(q => q.Position.DistanceTo(At(240, 15)))!.Id), () =>
            Say("Quitar en la esquina", P.Darts.Count == 0 && P.Notches.Count == 0, "quedan la pinza o sus marcas"));
        stack.Undo();

        (area, rim) = (Area, Rim);
        // Se abre girando desde el otro borde: en cada talla, lo que pida su largo.
        turned = true;
        Do("Con holgura", () => Darts.WithFullness(doc, piece, At(120, 4), At(122, 150), At(130, 415), 30, null, false), () =>
        {
            Near("Con holgura", "ancho", 30, Shape(0).MouthMm, 0.1);
            Near("Con holgura", "contorno", rim, Rim, 0.5);
            Say("Con holgura", Area > area, "no gana tela");
        });
        turned = false;
        foreach (var axis in new[] { DartAxis.Square })
            Do("Varias en el escote", () => Darts.Series(doc, piece, neck, 3, 5, 40, axis, true), () =>
            {
                Say("Varias en el escote", P.Darts.Count == 3, $"quedan {P.Darts.Count}");
                for (var i = 0; i < P.Darts.Count; i++)
                {
                    Near("Varias en el escote", $"ancho {i + 1}", 5, Shape(i).MouthMm, 0.2);
                    Near("Varias en el escote", $"largo {i + 1}", 40, Shape(i).LengthMm, 0.5);
                }
            });
        // Desde marcas: dos piquetes y un taladro.
        var poly = doc.LinePolyline(doc.LineOf(waist));
        var mid = Polyline.Closest(poly, At(120, 4)).Along;
        stack.Execute(new AddNotchCommand(piece, waist, mid - 15));
        stack.Execute(new AddNotchCommand(piece, waist, mid + 15));
        stack.Execute(new AddDrillCommand(piece, At(115, 120), 3));
        Do("Desde marcas", () => Darts.FromMarks(doc, piece, At(115, 120), DartEqualize.None, DartPress.TowardA), () =>
        {
            Near("Desde marcas", "ancho", 30, Shape(0).MouthMm, 0.3);
            Say("Desde marcas", P.Notches.Count == 2, $"quedan {P.Notches.Count} piquetes");
        });
        Assert.True(wrong.Count == 0, $"{how}{(graded ? ", con tallas" : "")}: {wrong.Count} fallos\n" + string.Join("\n", wrong.Distinct().Take(60)));
    }

    /// <summary>Con la pinza doblada hacia esa pata, el pico cae en el borde: a un lado de la pata, su reflejo está en la línea.</summary>
    private void Peak(string step, Vec2 peak, DartShape s, DartPress press)
    {
        var toward = press == DartPress.TowardA ? s.MouthA : s.MouthB;
        var folded = Affine2.Reflection(s.Apex, toward).Apply(peak);
        var legs = P.Darts.SelectMany(d => new[] { d.LegALineId, d.LegBLineId }).ToHashSet();
        var gap = P.Edges.Where(e => !legs.Contains(e.LineId)).Min(e => Polyline.Closest(doc.LinePolyline(doc.LineOf(e.LineId)), folded).Distance);
        Near(step, "el pico doblado, hasta el borde", 0, gap, 0.05);
    }

    /// <summary>Con las patas desiguales se igualan antes, en vez de no poder, y se avisa.</summary>
    [Theory]
    [InlineData("trasladar")]
    [InlineData("cerrar")]
    public void Con_patas_desiguales_se_igualan_antes(string what)
    {
        Bodice("de pie", false);
        stack.Execute(Darts.Create(doc, piece, waist, At(120, 4), At(150, 130), 40, 120, 0, DartPress.TowardA, true, DartAxis.Free));
        var before = Shape(0);
        Assert.True(Math.Abs(before.Apex.DistanceTo(before.MouthA) - before.Apex.DistanceTo(before.MouthB)) > 1);
        var command = what == "trasladar" ? Darts.Transfer(doc, piece, 0, LineAt(250, 100), At(250, 100), 100)
            : Darts.Fold(doc, piece, 0, DartPress.TowardA, true, true, true, 1);
        stack.Execute(command);
        var note = ((SequenceCommand)command).Steps.OfType<ApplyEditCommand>().First().Batch!.Note;
        Assert.Contains("se han igualado sus patas", note);
        if (what == "cerrar")
        {
            Assert.Single(Darts.FoldedDarts(doc, P));
            return;
        }
        Assert.Null(DartGeometry.Problem(doc, P, Assert.Single(P.Darts)));
        stack.Undo();
        Assert.Equal(before, Shape(0));
    }

    /// <summary>Quitar la pinza sin más: el borde pasa recto y la pieza gana la tela que se llevaba.</summary>
    [Fact]
    public void Quitar_sin_mas_deja_el_borde_recto()
    {
        Bodice("de pie", false);
        var (area, edges) = (Area, P.Edges.Count);
        stack.Execute(Darts.Create(doc, piece, waist, At(120, 4), At(120, 130), 30, 120, 0, DartPress.TowardA, true, DartAxis.Square));
        Assert.True(Area < area - 1000);
        stack.Execute(Darts.Delete(doc, piece, 0));
        Assert.Empty(P.Darts);
        Assert.Empty(P.Notches);
        Assert.Empty(P.Drills);
        Assert.Equal(area, Area, 30.0);
        // El borde vuelve a ser una sola línea, sin puntos sueltos donde estaba la pinza.
        Assert.Equal(edges, P.Edges.Count);
        Assert.DoesNotContain(doc.Points, q => Math.Abs(q.Position.X - 105) < 0.5 || Math.Abs(q.Position.X - 135) < 0.5);
        stack.Undo();
        Assert.Single(P.Darts);
        Assert.Throws<ArgumentException>(() => Darts.Delete(doc, piece, 3));
    }

    /// <summary>La pinza de doble punta puede ir en la dirección que se diga, no solo al hilo.</summary>
    [Fact]
    public void Doble_punta_en_la_direccion_que_se_diga()
    {
        Bodice("de pie", false);
        stack.Execute(Darts.Diamond(doc, piece, At(120, 200), 20, 60, 40, marks: true, new Vec2(1, 0)));
        var points = P.Internals.SelectMany(i => doc.LineOf(i.LineId).PointIds).Distinct().Select(id => doc.PointOf(id).Position).ToArray();
        Assert.Equal(4, points.Length);
        foreach (var q in new[] { new Vec2(180, 200), new Vec2(80, 200), new Vec2(120, 210), new Vec2(120, 190) })
            Assert.Contains(points, x => x.NearlyEquals(q, 1e-6));
    }

    /// <summary>El borde es casi paralelo al hilo: se explica qué elegir, y a escuadra sale.</summary>
    [Fact]
    public void Si_el_hilo_va_a_lo_largo_del_borde_lo_dice()
    {
        Bodice("de pie", false);
        var e = Assert.Throws<ArgumentException>(() => Darts.AxisDirection(P, new Vec2(0, 1), DartAxis.Grain));
        Assert.Contains("A escuadra con el borde", e.Message);
        Assert.True(Darts.AxisDirection(P, new Vec2(0, 1), DartAxis.Square).NearlyEquals(new Vec2(-1, 0), 1e-9));
    }
}
