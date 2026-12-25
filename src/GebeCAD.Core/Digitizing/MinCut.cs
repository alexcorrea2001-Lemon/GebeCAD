namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Reparte los píxeles dudosos entre papel y suelo de la forma más barata (corte mínimo de un grafo, 1.1.0): cada píxel tira hacia un lado y
/// separar dos vecinos cuesta, menos donde la foto cambia de golpe. Es el método de Boykov y Kolmogorov, con dos árboles que crecen hasta tocarse.
/// </summary>
internal sealed class MinCut
{
    /// <summary>Vecinos: este, oeste, sur, norte y las cuatro diagonales. El contrario de cada uno es el de al lado (d ^ 1).</summary>
    public const int Ways = 8;

    private const sbyte Free = -1, Root = -2, Lost = -3;
    private readonly int[] neighbor;
    private readonly float[] cap, pull;
    private readonly sbyte[] parent;
    private readonly byte[] tree;
    private readonly int[] stamp, depth;
    private readonly bool[] waiting;
    private readonly Queue<int> active = new();
    private readonly Queue<int> orphans = new();
    private int time;

    /// <param name="pull">Hacia dónde tira cada píxel: más de cero, papel; menos, suelo.</param>
    /// <param name="neighbor">El píxel vecino en cada dirección (8 por píxel), o −1.</param>
    /// <param name="cap">Lo que cuesta separarse de ese vecino.</param>
    public MinCut(float[] pull, int[] neighbor, float[] cap)
    {
        (this.pull, this.neighbor, this.cap) = (pull, neighbor, cap);
        var n = pull.Length;
        (parent, tree, stamp, depth, waiting) = (new sbyte[n], new byte[n], new int[n], new int[n], new bool[n]);
        Array.Fill(parent, Free);
    }

    /// <summary>Qué píxeles son papel.</summary>
    public bool[] Solve()
    {
        for (var i = 0; i < pull.Length; i++)
        {
            if (pull[i] == 0) continue;
            (tree[i], parent[i], depth[i]) = (pull[i] > 0 ? (byte)1 : (byte)2, Root, 1);
            Wake(i);
        }
        var current = -1;
        while (true)
        {
            var i = current;
            current = -1;
            if (i < 0 || tree[i] == 0)
            {
                i = -1;
                while (active.TryDequeue(out var next))
                {
                    waiting[next] = false;
                    if (tree[next] == 0) continue;
                    i = next;
                    break;
                }
                if (i < 0) break;
            }
            var (from, way) = Grow(i);
            time++;
            if (from < 0) continue;
            current = i;
            Push(from, way);
            while (orphans.TryDequeue(out var o)) Adopt(o);
        }
        return Array.ConvertAll(tree, t => t == 1);
    }

    private void Wake(int i)
    {
        if (waiting[i]) return;
        waiting[i] = true;
        active.Enqueue(i);
    }

    /// <summary>Extiende el árbol desde ese píxel. Si toca el otro árbol, devuelve por dónde: un píxel del papel y hacia dónde está el del suelo.</summary>
    private (int From, int Way) Grow(int i)
    {
        var mine = tree[i];
        for (var d = 0; d < Ways; d++)
        {
            var j = neighbor[(i * Ways) + d];
            if (j < 0) continue;
            if ((mine == 1 ? cap[(i * Ways) + d] : cap[(j * Ways) + (d ^ 1)]) <= 0) continue;
            if (tree[j] == 0)
            {
                (tree[j], parent[j], stamp[j], depth[j]) = (mine, (sbyte)(d ^ 1), stamp[i], depth[i] + 1);
                Wake(j);
            }
            else if (tree[j] != mine) return mine == 1 ? (i, d) : (j, d ^ 1);
            else if (stamp[j] <= stamp[i] && depth[j] > depth[i]) (parent[j], stamp[j], depth[j]) = ((sbyte)(d ^ 1), stamp[i], depth[i] + 1);
        }
        return (-1, 0);
    }

    /// <summary>Gasta lo que quepa por el camino que une los dos árboles.</summary>
    private void Push(int from, int way)
    {
        var to = neighbor[(from * Ways) + way];
        var least = cap[(from * Ways) + way];
        for (var x = from; ;)
        {
            var p = parent[x];
            if (p == Root)
            {
                least = Math.Min(least, pull[x]);
                break;
            }
            var up = neighbor[(x * Ways) + p];
            least = Math.Min(least, cap[(up * Ways) + (p ^ 1)]);
            x = up;
        }
        for (var x = to; ;)
        {
            var p = parent[x];
            if (p == Root)
            {
                least = Math.Min(least, -pull[x]);
                break;
            }
            least = Math.Min(least, cap[(x * Ways) + p]);
            x = neighbor[(x * Ways) + p];
        }
        cap[(from * Ways) + way] -= least;
        cap[(to * Ways) + (way ^ 1)] += least;
        for (var x = from; ;)
        {
            var p = parent[x];
            if (p == Root)
            {
                if ((pull[x] -= least) <= 0) Lose(x);
                break;
            }
            var up = neighbor[(x * Ways) + p];
            cap[(x * Ways) + p] += least;
            if ((cap[(up * Ways) + (p ^ 1)] -= least) <= 0) Lose(x);
            x = up;
        }
        for (var x = to; ;)
        {
            var p = parent[x];
            if (p == Root)
            {
                if ((pull[x] += least) >= 0) Lose(x);
                break;
            }
            var up = neighbor[(x * Ways) + p];
            cap[(up * Ways) + (p ^ 1)] += least;
            if ((cap[(x * Ways) + p] -= least) <= 0) Lose(x);
            x = up;
        }
    }

    private void Lose(int i)
    {
        parent[i] = Lost;
        orphans.Enqueue(i);
    }

    /// <summary>Busca otro padre para un píxel que se ha quedado suelto; si no hay, lo deja libre.</summary>
    private void Adopt(int i)
    {
        var mine = tree[i];
        var (best, nearest) = (-1, int.MaxValue);
        for (var d = 0; d < Ways; d++)
        {
            var j = neighbor[(i * Ways) + d];
            if (j < 0 || tree[j] != mine || parent[j] < Root || (mine == 1 ? cap[(j * Ways) + (d ^ 1)] : cap[(i * Ways) + d]) <= 0) continue;
            // ¿Llega hasta su raíz?
            var steps = 0;
            var x = j;
            while (true)
            {
                if (stamp[x] == time)
                {
                    steps += depth[x];
                    break;
                }
                steps++;
                var p = parent[x];
                if (p == Root)
                {
                    (stamp[x], depth[x]) = (time, 1);
                    break;
                }
                if (p == Lost)
                {
                    steps = int.MaxValue;
                    break;
                }
                x = neighbor[(x * Ways) + p];
            }
            if (steps == int.MaxValue) continue;
            if (steps < nearest) (best, nearest) = (d, steps);
            for (x = j; stamp[x] != time; x = neighbor[(x * Ways) + parent[x]]) (stamp[x], depth[x]) = (time, steps--);
        }
        if (best >= 0)
        {
            (parent[i], stamp[i], depth[i]) = ((sbyte)best, time, nearest + 1);
            return;
        }
        for (var d = 0; d < Ways; d++)
        {
            var j = neighbor[(i * Ways) + d];
            if (j < 0 || tree[j] != mine) continue;
            if ((mine == 1 ? cap[(j * Ways) + (d ^ 1)] : cap[(i * Ways) + d]) > 0) Wake(j);
            if (parent[j] == (d ^ 1)) Lose(j);
        }
        (tree[i], parent[i]) = (0, Free);
    }
}
