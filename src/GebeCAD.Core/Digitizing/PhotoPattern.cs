using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Pieza que se quiere sacar de la foto: su nombre, sus lados (el borde del papel, en mm) y el margen que ya lleva cada uno. El borde del papel
/// es la línea de corte y la costura queda por dentro.
/// </summary>
public sealed record PhotoPieceRequest(string Name, IReadOnlyList<TracedSide> Sides, IReadOnlyList<double> SeamsMm)
{
    /// <summary>Lado que va al doblez de la tela (la pieza es media de una simétrica), o null.</summary>
    public int? FoldSide { get; init; }

    /// <summary>Piquetes cortados en el borde.</summary>
    public IReadOnlyList<Vec2> Notches { get; init; } = [];

    /// <summary>La flecha del hilo, de la cola a la punta; la pieza se gira para dejarla horizontal. Null: el hilo de serie.</summary>
    public (Vec2 Start, Vec2 End)? Grain { get; init; }
}

/// <summary>Mete en el patrón las piezas sacadas de una foto (0.50).</summary>
public static class PhotoPattern
{
    private const double GapMm = 50;

    /// <summary>Por cuánto hay que multiplicar para que un lado que sale a <paramref name="measured"/> mida lo que de verdad mide.</summary>
    public static double Correction(double measured, double real)
    {
        if (!(real > 0) || !double.IsFinite(real)) throw new ArgumentException("Escribe lo que mide de verdad ese lado.");
        var factor = real / measured;
        if (factor is < 0.93 or > 1.07)
            throw new ArgumentException($"Se separa mucho de lo que sale en la foto ({measured / 10:0.0} cm). Mira que sea ese lado y que el folio esté bien puesto.");
        return factor;
    }

    /// <summary>Los puntos con los que basta para ese lado. Cuanto más largo, menos se siguen las ondas del papel.</summary>
    public static IReadOnlyList<int> Vertices(TracedSide side, double loose = 1) =>
        CurveFit.Vertices([side.Points], [0, side.Points.Count - 1], Math.Clamp(side.LengthMm * 0.002, 0.4, 1) * loose);

    /// <summary>A dónde va cada pieza: girada según su hilo y a la derecha de lo que ya hay.</summary>
    public static IReadOnlyList<Affine2> Moves(PatternDocument doc, IReadOnlyList<PhotoPieceRequest> requests)
    {
        var used = doc.PiecesOnTable.SelectMany(p => doc.Whole.PieceCutLine(doc.Whole.PieceOf(p.Id))).Concat(doc.Points.Select(p => p.Position)).ToArray();
        var x = used.Length == 0 ? 0 : used.Max(p => p.X) + GapMm;
        var bottom = used.Length == 0 ? 0 : used.Min(p => p.Y);
        var moves = new List<Affine2>();
        foreach (var r in requests)
        {
            var turn = r.Grain is { } g && g.Start.DistanceTo(g.End) > 1 ? Affine2.Rotation(Vec2.Zero, -Math.Atan2(g.End.Y - g.Start.Y, g.End.X - g.Start.X)) : Affine2.Identity;
            var points = r.Sides.SelectMany(s => s.Points).Select(turn.Apply).ToList();
            // La otra mitad también ocupa.
            if (r.FoldSide is { } f && f >= 0 && f < r.Sides.Count)
            {
                var side = r.Sides[f].Points;
                var mirror = Affine2.Reflection(turn.Apply(side[0]), turn.Apply(side[^1]));
                points.AddRange([.. points.Select(mirror.Apply)]);
            }
            var move = turn.Then(Affine2.Translation(new Vec2(x - points.Min(p => p.X), bottom - points.Min(p => p.Y))));
            moves.Add(move);
            x += points.Max(p => p.X) - points.Min(p => p.X) + GapMm;
        }
        return moves;
    }

    public static ICommand Create(IReadOnlyList<PhotoPieceRequest> requests)
    {
        if (requests.Count == 0) throw new ArgumentException("Elige al menos una pieza.");
        IReadOnlyList<Affine2>? moves = null;
        return new SequenceCommand(requests.Count == 1 ? "Pieza desde una foto" : "Piezas desde una foto",
            [.. requests.Select((r, i) => (Func<PatternDocument, ICommand>)(d => One(r, (moves ??= Moves(d, requests))[i])))]);
    }

    /// <summary>
    /// La pieza con las curvas tan pegadas al papel como se pueda: si al meter el margen la costura se cruzara (ondas del borde más cerradas que el
    /// margen), se siguen un poco menos. Se prueba en un patrón aparte.
    /// </summary>
    private static SequenceCommand One(PhotoPieceRequest request, Affine2 move)
    {
        foreach (var loose in new[] { 1.0, 1.7, 3, 5 })
        {
            var trial = new PatternDocument();
            One(request, move, loose).Do(trial);
            var sew = trial.PieceSewLine(trial.Pieces[0]);
            if (!PieceCheck.SelfCrossing(sew[0].NearlyEquals(sew[^1]) ? sew : [.. sew, sew[0]])) return One(request, move, loose);
        }
        return One(request, move, 1);
    }

    private static SequenceCommand One(PhotoPieceRequest request, Affine2 move, double loose)
    {
        var name = request.Name.Trim();
        if (PieceEntity.ValidateName(name) is { } bad) throw new ArgumentException(bad);
        var n = request.Sides.Count;
        if (request.SeamsMm.Count != n) throw new ArgumentException("Falta el margen de algún lado.");
        double[] seams = [.. request.SeamsMm.Select((s, i) => i == request.FoldSide ? 0 : s)];
        foreach (var s in seams) if (PieceEntity.ValidateSeam(s) is { } wrong) throw new ArgumentException(wrong);

        // Las esquinas las comparten dos lados; las curvas, con los puntos justos.
        var points = new List<Vec2>();
        var lines = new List<(LineKind, IReadOnlyList<VertexRef>, IReadOnlyCollection<int>)>();
        for (var i = 0; i < n; i++) points.Add(move.Apply(request.Sides[i].Points[0]));
        for (var i = 0; i < n; i++)
        {
            var path = request.Sides[i].Points;
            var middle = new List<int>();
            if (path.Count > 2)
                foreach (var k in Vertices(request.Sides[i], loose))
                    if (k > 0 && k < path.Count - 1)
                    {
                        middle.Add(points.Count);
                        points.Add(move.Apply(path[k]));
                    }
            lines.Add((middle.Count == 0 ? LineKind.Straight : LineKind.Curve, [VertexRef.New(i), .. middle.Select(VertexRef.New), VertexRef.New((i + 1) % n)], []));
        }
        var draw = AddGeometryCommand.WithCorners(points, lines, "Contorno");
        CreatePieceCommand? create = null;
        var steps = new List<Func<PatternDocument, ICommand>>
        {
            _ => draw,
            _ => create = new CreatePieceCommand(draw.CreatedLineIds, name, 0),
        };
        for (var i = 0; i < n; i++)
        {
            var side = i;
            if (seams[side] > 0) steps.Add(d => new SetSeamCommand(create!.CreatedId, d.PieceOf(create.CreatedId).EdgeIndexOf(draw.CreatedLineIds[side]), seams[side]));
        }
        if (seams.Any(s => s > 0)) steps.Add(d => Fitting(name, () => SeamEdits.DrawnIsCut(d, create!.CreatedId, null)));
        if (request.Grain is { } grain) steps.Add(_ => new SetGrainCommand(create!.CreatedId, move.Apply(grain.Start), move.Apply(grain.End)));
        foreach (var at in request.Notches) steps.Add(d => Notch(d, create!.CreatedId, move.Apply(at)));
        if (request.FoldSide is { } fold) steps.Add(d => PieceEdits.MakeMirrored(d, create!.CreatedId, draw.CreatedLineIds[fold], MirrorNotches.None));
        return new SequenceCommand("Pieza desde una foto", [.. steps]);
    }

    private static ICommand Notch(PatternDocument d, int pieceId, Vec2 at)
    {
        var near = d.PieceOf(pieceId).Edges.Select(e => (e.LineId, Hit: Polyline.Closest(d.LinePolyline(d.LineOf(e.LineId)), at))).MinBy(x => x.Hit.Distance);
        return new AddNotchCommand(pieceId, near.LineId, near.Hit.Along);
    }

    /// <summary>Un margen que no cabe se dice con el nombre de la pieza.</summary>
    private static ICommand Fitting(string name, Func<ICommand> make) => new Named(name, make());

    private sealed class Named(string name, ICommand inner) : ICommand
    {
        public string Description => inner.Description;

        public void Do(PatternDocument doc)
        {
            try
            {
                inner.Do(doc);
            }
            catch (ArgumentException e)
            {
                throw new ArgumentException($"«{name}»: {e.Message}");
            }
        }

        public void Undo(PatternDocument doc) => inner.Undo(doc);
    }
}
