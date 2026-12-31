using System.Numerics;

namespace AirportSim;

/// <summary>A path of tiles drawn by hand: it follows the pointer, dragging back over it takes that part away again, and a shaky hand leaves no stray tiles.</summary>
public sealed class Stroke(int x, int y, Func<IReadOnlyList<int>, bool> free)
{
    /// <summary>How far past the middle of a tile the pointer must be before the path leaves it, in tiles. Half would be the edge.</summary>
    const float Hold = 0.7f;
    /// <summary>A sidestep of one tile that comes back within this many tiles is a wobble, not a wish.</summary>
    const int Wobble = 4;
    readonly List<(int x, int y)> path = [(x, y)];
    public IEnumerable<int> Tiles => path.Select(p => Grounds.At(p.x, p.y));

    /// <param name="at">The pointer, in tiles. Whole numbers are the middles of tiles.</param>
    /// <param name="straight">Only one straight line from the start.</param>
    public void To(Vector2 at, bool straight = false)
    {
        at = Vector2.Clamp(at, Vector2.Zero, new(Grounds.W - 1, Grounds.H - 1));
        if (straight) { var s = path[0]; path.RemoveRange(1, path.Count - 1); if (MathF.Abs(at.X - s.x) >= MathF.Abs(at.Y - s.y)) at.Y = s.y; else at.X = s.x; }
        var from = path[^1]; int Next(float to, int now) => MathF.Abs(to - now) < Hold ? now : (int)MathF.Round(to);
        int dx = Next(at.X, from.x) - from.x, dy = Next(at.Y, from.y) - from.y, nx = Math.Abs(dx), ny = Math.Abs(dy);
        for (int i = 0, j = 0; i < nx || j < ny;)      // the pointer can jump several tiles at once: take the tiles on the line between
        {
            if ((1 + 2 * i) * ny < (1 + 2 * j) * nx || j == ny) i++; else j++;
            Add((from.x + Math.Sign(dx) * i, from.y + Math.Sign(dy) * j));
        }
    }

    void Add((int x, int y) to)
    {
        int old = path.IndexOf(to); if (old >= 0) { path.RemoveRange(old + 1, path.Count - old - 1); return; }
        int near = path.FindIndex(p => Math.Abs(p.x - to.x) + Math.Abs(p.y - to.y) == 1); path.RemoveRange(near + 1, path.Count - near - 1); path.Add(to);      // back beside itself: skip the detour
        int last = path.Count - 1;
        for (int i = Math.Max(0, last - Wobble - 2); i < last; i++)
        {
            var a = path[i]; int d = Math.Abs(a.x - to.x) + Math.Abs(a.y - to.y); if (a.x != to.x && a.y != to.y || d > Wobble || last - i != d + 2) continue;
            var line = Enumerable.Range(1, d).Select(k => (a.x + Math.Sign(to.x - a.x) * k, a.y + Math.Sign(to.y - a.y) * k)).ToList();
            if (free([.. line.Select(p => Grounds.At(p.Item1, p.Item2))])) { path.RemoveRange(i + 1, last - i); foreach (var p in line) Add(p); }
            return;
        }
    }
}
