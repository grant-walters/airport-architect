using System.Numerics;

namespace AirportSim;

/// <summary>The open ground round the building, where passengers walk between a gate and their plane.</summary>
public static class Outdoors
{
    const int Margin = 6, W = Layout.W + 2 * Margin, H = Layout.PavementY + Margin;
    static int At(float x, float y) => ((int)MathF.Floor(y) + Margin) * W + (int)MathF.Floor(x) + Margin;
    static Vector2 Place(int t) => new(t % W - Margin + 0.5f, t / W - Margin + 0.5f);

    static NavGrid Ground(Layout l)
    {
        var g = new NavGrid(W, H);
        for (int y = -Margin; y < Layout.PavementY; y++)
            for (int x = -Margin; x < Layout.W + Margin; x++) g.Walk[At(x, y)] = !Layout.InLot(x, y) || l[x, y] == Tile.Ground;
        return g;
    }

    /// <summary>Null if people can walk from this gate to the planes, or what is in the way.</summary>
    public static string? Blocked(Layout l, PlacedObject gate)
    {
        var g = Ground(l); var start = new List<int>();
        for (int i = 0; i < gate.Def.W; i++)
        {
            var (x, y) = gate.ToTile(i, -1);
            if (y >= Layout.PavementY || x < -Margin || x >= Layout.W + Margin || !g.Walk[At(x, y)]) return "The far side of a gate must open onto bare ground, so people can walk out to the plane. R turns it.";
            start.Add(At(x, y));
        }
        return g.Flood(start)[At(0, -2)] ? null : "Nobody could walk from this gate to the planes. The building closes it in.";
    }

    /// <summary>Turning points from just outside a gate to the edge of the apron beside a stand's plane.</summary>
    public static Vector2[] Way(Layout l, PlacedObject gate, int stand)
    {
        var way = Ground(l).Build([At(Layout.StandX(stand) + 6, -2)]);
        var (x, y) = gate.ToTile(2, -1);
        if (x < -Margin || x >= Layout.W + Margin || y >= Layout.PavementY || !way.Reaches(At(x, y))) return [];
        var list = new List<Vector2>();
        for (int t = At(x, y); way.WayFrom(t) != t && list.Count < 60;) { t = way.WayFrom(t); list.Add(Place(t)); }
        return [.. list];
    }
}
