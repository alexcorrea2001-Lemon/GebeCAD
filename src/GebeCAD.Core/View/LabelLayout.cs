using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.View;

/// <summary>
/// Coloca los nombres de los puntos en pantalla sin que se pisen: prueba cuatro posiciones alrededor
/// del punto y, si ninguna está libre, no lo muestra. Las etiquetas importantes (punto seleccionado o
/// bajo el cursor) se colocan primero y siempre se muestran.
/// </summary>
public static class LabelLayout
{
    private const double Gap = 6;
    private const double Pad = 3;

    /// <param name="Anchor">Posición del punto en pantalla (píxeles).</param>
    /// <param name="Width">Ancho del texto.</param>
    /// <param name="Height">Alto del texto.</param>
    /// <param name="Important">Se muestra siempre.</param>
    public readonly record struct Request(Vec2 Anchor, double Width, double Height, bool Important);

    /// <summary>Etiqueta colocada: <see cref="Index"/> es su posición en la lista pedida; X e Y, la esquina superior izquierda del texto.</summary>
    public readonly record struct Placed(int Index, double X, double Y, double Width, double Height);

    public static List<Placed> Place(IReadOnlyList<Request> requests)
    {
        var placed = new List<Placed>(requests.Count);
        // Rejilla de celdas para comprobar solapes solo con las etiquetas cercanas (rápido con muchos puntos).
        var grid = new Dictionary<(int, int), List<Placed>>();
        var order = Enumerable.Range(0, requests.Count).OrderByDescending(i => requests[i].Important);
        foreach (var i in order)
        {
            var r = requests[i];
            Placed? chosen = null;
            foreach (var (x, y) in Candidates(r))
            {
                var c = new Placed(i, x, y, r.Width, r.Height);
                if (!Cells(c).Any(k => grid.TryGetValue(k, out var near) && near.Any(p => Overlap(p, c))))
                {
                    chosen = c;
                    break;
                }
            }
            if (chosen is null && r.Important)
            {
                var (x, y) = Candidates(r).First();
                chosen = new Placed(i, x, y, r.Width, r.Height);
            }
            if (chosen is not { } done) continue;
            placed.Add(done);
            foreach (var k in Cells(done))
            {
                if (!grid.TryGetValue(k, out var list)) grid[k] = list = [];
                list.Add(done);
            }
        }
        return placed;
    }

    private static IEnumerable<(double X, double Y)> Candidates(Request r)
    {
        var a = r.Anchor;
        yield return (a.X + Gap + 2, a.Y - r.Height - Gap);   // arriba a la derecha
        yield return (a.X + Gap + 2, a.Y + Gap);              // abajo a la derecha
        yield return (a.X - Gap - 2 - r.Width, a.Y - r.Height - Gap); // arriba a la izquierda
        yield return (a.X - Gap - 2 - r.Width, a.Y + Gap);    // abajo a la izquierda
    }

    private const double CellPx = 64;

    private static IEnumerable<(int, int)> Cells(Placed p)
    {
        int x0 = (int)Math.Floor((p.X - Pad) / CellPx), x1 = (int)Math.Floor((p.X + p.Width + Pad) / CellPx);
        int y0 = (int)Math.Floor((p.Y - Pad) / CellPx), y1 = (int)Math.Floor((p.Y + p.Height + Pad) / CellPx);
        for (var x = x0; x <= x1; x++)
            for (var y = y0; y <= y1; y++)
                yield return (x, y);
    }

    // Incluye el pequeño fondo que se dibuja alrededor del texto.
    private static bool Overlap(Placed a, Placed b) =>
        a.X - Pad < b.X + b.Width + Pad && b.X - Pad < a.X + a.Width + Pad &&
        a.Y - Pad < b.Y + b.Height + Pad && b.Y - Pad < a.Y + a.Height + Pad;
}
