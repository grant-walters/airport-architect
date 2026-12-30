using System.Numerics;

namespace AirportSim;

public enum Move : byte
{
    None,       // slot unused
    Still,      // standing or sitting, never pushed
    Follow,     // following a route map
    Point,      // walking straight to a point
    Scripted,   // walking through a machine, a door or across the apron: no collisions
}

/// <summary>
/// Moves every person. Positions are read from one set of arrays and written to another, so the
/// work can be split over all processor cores and still give the same result every time.
///
/// Two shortcuts keep big crowds cheap without changing where anyone ends up, to the last bit: walkers
/// remember what the route map said until they leave the tile, and the positions of everyone nearby are
/// copied next to each other, so looking at neighbours is one short read per row.
/// </summary>
public sealed class Crowd
{
    public readonly int Capacity;
    public float[] X, Y;            // where they are
    public float[] PrevX, PrevY;    // where they were a tick ago, for smooth drawing
    float[] nx, ny;
    public readonly float[] Speed, FaceX, FaceY, Pace;
    public readonly Move[] Mode;
    public readonly bool[] Arrived, Hidden, Hurry;
    public readonly FlowField?[] Field;
    public readonly Vector2[] Target;
    /// <summary>One more stop after Target for scripted walks.</summary>
    public readonly Vector2[] Then;
    public readonly bool[] HasThen;
    /// <summary>Standing people slow others down less than their number suggests, but do get in the way.</summary>
    public int High { get; private set; }
    public int Count { get; private set; }
    readonly Stack<int> free = new();

    readonly NavGrid nav;
    // The crowd sorted by tile. Tiles in a row follow each other, so three across are one stretch.
    readonly int[] cellStart, cellItems;
    readonly float[] cellX, cellY;
    readonly int[] cellOf;
    // What the route map said on the tile someone is on: the way, and whether it or its end is the goal.
    readonly int[] knownTile;
    readonly float[] knownX, knownY;
    readonly bool[] knownGoal, knownLast;
    bool[]? signs;
    byte[] open = [];
    const float Radius = 0.52f;
    const int Chunk = 256;
    const int SortAlone = 3000;     // below this, one core sorts faster than several
    static readonly ParallelOptions Par = new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };

    public Crowd(NavGrid grid, int capacity)
    {
        nav = grid; Capacity = capacity;
        X = new float[capacity]; Y = new float[capacity];
        PrevX = new float[capacity]; PrevY = new float[capacity];
        nx = new float[capacity]; ny = new float[capacity];
        Speed = new float[capacity]; FaceX = new float[capacity]; FaceY = new float[capacity]; Pace = new float[capacity];
        Mode = new Move[capacity]; Arrived = new bool[capacity]; Hidden = new bool[capacity]; Hurry = new bool[capacity];
        Field = new FlowField?[capacity]; Target = new Vector2[capacity]; Then = new Vector2[capacity]; HasThen = new bool[capacity];
        cellStart = new int[grid.W * grid.H + 1]; cellItems = new int[capacity]; cellOf = new int[capacity];
        cellX = new float[capacity]; cellY = new float[capacity];
        knownTile = new int[capacity]; knownX = new float[capacity]; knownY = new float[capacity]; knownGoal = new bool[capacity]; knownLast = new bool[capacity];
    }

    public void SetSigns(bool[]? s) => signs = s;
    public Vector2 Pos(int i) => new(X[i], Y[i]);
    public int InTile(int t) => cellStart[t + 1] - cellStart[t];

    public int Add(Vector2 p, float speed)
    {
        int i = free.Count > 0 ? free.Pop() : High < Capacity ? High++ : -1;
        if (i < 0) return -1;
        Count++;
        X[i] = PrevX[i] = nx[i] = p.X; Y[i] = PrevY[i] = ny[i] = p.Y;
        Speed[i] = speed; FaceX[i] = 0; FaceY[i] = -1; Pace[i] = 0;
        Mode[i] = Move.Still; Arrived[i] = Hidden[i] = Hurry[i] = HasThen[i] = false; Field[i] = null;
        return i;
    }

    public void Remove(int i)
    {
        Mode[i] = Move.None; Field[i] = null; Count--; free.Push(i);
    }

    public void Follow(int i, FlowField f) { Mode[i] = Move.Follow; Field[i] = f; Arrived[i] = false; knownTile[i] = -1; }
    public void GoTo(int i, Vector2 p) { Mode[i] = Move.Point; Target[i] = p; Arrived[i] = false; }
    public void Script(int i, Vector2 a, Vector2? b = null)
    {
        Mode[i] = Move.Scripted; Target[i] = a; HasThen[i] = b.HasValue; Then[i] = b ?? a; Arrived[i] = false;
    }
    public void Stop(int i) { Mode[i] = Move.Still; Pace[i] = 0; }

    public void Step(float dt)
    {
        BuildCells();
        open = nav.Shape.Steps;
        int n = High;
        if (n <= Chunk) StepRange(0, n, dt);
        else Parallel.For(0, (n + Chunk - 1) / Chunk, Par, c => StepRange(c * Chunk, Math.Min(n, (c + 1) * Chunk), dt));
        (PrevX, X, nx) = (X, nx, PrevX);
        (PrevY, Y, ny) = (Y, ny, PrevY);
    }

    /// <summary>
    /// Sorts the crowd by tile. With many people the map is cut into bands and each core sorts one band.
    /// Everyone on a tile stays in index order, so the result does not depend on how many bands there are.
    /// </summary>
    void BuildCells()
    {
        int n = High, cells = nav.W * nav.H, bands = n < SortAlone ? 1 : Par.MaxDegreeOfParallelism;
        if (bands == 1)
        {
            FindTiles(0, n);
            cellStart[cells] = SortBand(0, cells, n, 0);
            return;
        }
        Parallel.For(0, (n + Chunk - 1) / Chunk, Par, c => FindTiles(c * Chunk, Math.Min(n, (c + 1) * Chunk)));
        int rows = (nav.H + bands - 1) / bands, band = rows * nav.W;
        var first = new int[bands + 1];
        for (int i = 0; i < n; i++) if (cellOf[i] >= 0) first[cellOf[i] / band + 1]++;
        for (int b = 1; b <= bands; b++) first[b] += first[b - 1];
        Parallel.For(0, bands, Par, b => { if (b * band < cells) SortBand(b * band, Math.Min(cells, (b + 1) * band), n, first[b]); });
        cellStart[cells] = first[bands];
    }

    void FindTiles(int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            bool solid = Mode[i] is Move.Still or Move.Follow or Move.Point && !Hidden[i];
            cellOf[i] = solid ? nav.TileOf(X[i], Y[i]) : -1;
        }
    }

    /// <summary>Sorts the people on tiles from..to into places starting at first. Returns the place after the last.</summary>
    int SortBand(int from, int to, int n, int first)
    {
        // Count, then make each entry the end of its tile, then fill from the back, which leaves each entry at its start.
        var start = cellStart.AsSpan(from, to - from);
        start.Clear();
        for (int i = 0; i < n; i++) { int c = cellOf[i] - from; if ((uint)c < (uint)start.Length) start[c]++; }
        for (int c = 0; c < start.Length; c++) start[c] = first += start[c];
        for (int i = n - 1; i >= 0; i--)
        {
            int c = cellOf[i] - from;
            if ((uint)c >= (uint)start.Length) continue;
            int k = --start[c];
            cellItems[k] = i; cellX[k] = X[i]; cellY[k] = Y[i];
        }
        return first;
    }

    void StepRange(int from, int to, float dt)
    {
        for (int i = from; i < to; i++)
        {
            float x = X[i], y = Y[i];
            var mode = Mode[i];
            if (mode is Move.None or Move.Still) { nx[i] = x; ny[i] = y; continue; }
            float speed = Speed[i] * (Hurry[i] ? Tuning.HurryFactor : 1f);
            int tile = cellOf[i];
            float dx, dy;

            if (mode == Move.Scripted)
            {
                dx = Target[i].X - x; dy = Target[i].Y - y;
                float left = MathF.Sqrt(dx * dx + dy * dy), step = speed * dt;
                if (left <= step)
                {
                    nx[i] = Target[i].X; ny[i] = Target[i].Y;
                    if (HasThen[i]) { Target[i] = Then[i]; HasThen[i] = false; } else { Arrived[i] = true; Pace[i] = 0; }
                    continue;
                }
                dx /= left; dy /= left;
                nx[i] = x + dx * step; ny[i] = y + dy * step;
                FaceX[i] = dx; FaceY[i] = dy; Pace[i] = speed;
                continue;
            }

            float remaining = float.MaxValue;
            if (mode == Move.Follow)
            {
                if (knownTile[i] != tile)
                {
                    var f = Field[i]!;
                    int way = f.WayFrom(tile);
                    if (way < 0)
                    {   // pushed or built into a spot with no route: step to any open tile beside us
                        way = Escape(tile, f);
                        if (way < 0) { nx[i] = x; ny[i] = y; Pace[i] = 0; continue; }
                        knownTile[i] = -1; knownGoal[i] = false;
                    }
                    else { knownTile[i] = tile; knownGoal[i] = f.DistFrom(tile) < 0.01f; }
                    knownLast[i] = f.DistFrom(way) < 0.01f;
                    // Each person aims slightly to one side so a crowd fills a corridor's width.
                    float side = ((i * 7919) % 100 / 100f - 0.5f) * 0.6f;
                    knownX[i] = way % nav.W + 0.5f + side; knownY[i] = way / nav.W + 0.5f + side;
                }
                if (knownGoal[i]) Arrived[i] = true;
                bool knowsWay = knownLast[i] || signs is null || signs[tile];
                if (!knowsWay) speed *= Tuning.LostSpeedFactor;
                dx = knownX[i] - x; dy = knownY[i] - y;
            }
            else
            {
                dx = Target[i].X - x; dy = Target[i].Y - y;
                remaining = MathF.Sqrt(dx * dx + dy * dy);
                Arrived[i] = remaining < 0.3f;
            }
            float len = MathF.Sqrt(dx * dx + dy * dy);
            if (len > 1e-3f) { dx /= len; dy /= len; } else { dx = dy = 0; }

            // Look at the tile ahead: a packed one slows us down.
            int ahead = nav.TileOf(x + dx * 0.9f, y + dy * 0.9f);
            int busy = InTile(ahead) - (ahead == tile ? 1 : 0);
            if (busy > 1 && mode == Move.Follow) speed /= 1f + 0.22f * (busy - 1);

            float px = 0, py = 0;
            int cx = tile % nav.W, cy = tile / nav.W;
            int x0 = tile - (cx > 0 ? 1 : 0), x1 = tile + (cx < nav.W - 1 ? 2 : 1);     // this row, from the tile before to past the one after
            int a0 = 0, a1 = 0, b0 = cellStart[x0], b1 = cellStart[x1], c0 = 0, c1 = 0;
            if (cy > 0) { a0 = cellStart[x0 - nav.W]; a1 = cellStart[x1 - nav.W]; }
            if (cy < nav.H - 1) { c0 = cellStart[x0 + nav.W]; c1 = cellStart[x1 + nav.W]; }
            int look = 24;      // in a crush, only the first two dozen count
            for (int row = 0; row < 3; row++)
                for (int k = row == 0 ? a0 : row == 1 ? b0 : c0, end = row == 0 ? a1 : row == 1 ? b1 : c1; k < end && look > 0; k++)
                {
                    float ox = x - cellX[k], oy = y - cellY[k], d2 = ox * ox + oy * oy;
                    if (d2 >= Radius * Radius) { look--; continue; }
                    if (cellItems[k] == i) continue;
                    look--;
                    if (d2 < 1e-5f) { ox = (i & 1) == 0 ? 0.01f : -0.01f; oy = (i & 2) == 0 ? 0.01f : -0.01f; d2 = 2e-4f; }
                    float d = MathF.Sqrt(d2), push = (Radius - d) / Radius / d;
                    px += ox * push; py += oy * push;
                    // Step round people coming the other way, always to the right.
                    if (ox * dx + oy * dy < 0) { px -= dy * 0.25f * push * d; py += dx * 0.25f * push * d; }
                }
            float move = MathF.Min(speed * dt, remaining);
            float weight = mode == Move.Point ? 0.5f : 1.6f;
            float mx = dx * move + px * weight * dt, my = dy * move + py * weight * dt;
            float ml = MathF.Sqrt(mx * mx + my * my), cap = speed * dt * 1.15f;
            if (ml > cap) { mx *= cap / ml; my *= cap / ml; ml = cap; }

            float tx = x + mx, ty = y + my;
            // In the open, with all eight tiles round this one free, no step can reach a wall.
            if ((open[tile] != 255 || ml >= 1) && nav.Walk[tile])
            {
                if (!Free(tx, y)) tx = x;
                if (!Free(tx, ty)) ty = y;
            }
            nx[i] = tx; ny[i] = ty;
            Pace[i] = Pace[i] * 0.7f + ml / dt * 0.3f;
            if (ml > 0.02f)
            {
                FaceX[i] = FaceX[i] * 0.75f + mx / ml * 0.25f;
                FaceY[i] = FaceY[i] * 0.75f + my / ml * 0.25f;
            }
        }
    }

    bool Free(float x, float y) => x >= 0 && y >= 0 && nav.CanWalk((int)x, (int)y);

    int Escape(int tile, FlowField f)
    {
        int cx = tile % nav.W, cy = tile / nav.W, best = -1; float bd = float.PositiveInfinity;
        for (int r = 1; r <= 6 && best < 0; r++)
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                    if (nav.CanWalk(x, y) && f.DistFrom(y * nav.W + x) is var d && d < bd) { bd = d; best = y * nav.W + x; }
        return best;
    }
}
