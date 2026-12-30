using System.Collections.Concurrent;
using System.Numerics;

namespace AirportSim;

/// <summary>
/// One shared route map. For every tile it stores the walking distance to the goal and the
/// farthest point on the way there that can be reached in a straight line. Everyone heading to
/// the same place reads the same map, so ten thousand people cost no more to route than ten.
///
/// The map spreads outward from the goal and can pause at any tile. What it has settled by then is
/// final, so a map for one person's short walk stops at that person and only carries on if asked
/// about somewhere farther away.
/// </summary>
public sealed class FlowField
{
    readonly NavGrid nav;
    readonly NavGrid.Terrain ground;
    readonly float[] dist;
    readonly int[] way;
    bool[]? done;               // null once the whole map is settled
    (int tile, float dist)[] heap = new (int, float)[256];
    int size;
    readonly Lock busy = new();

    /// <summary>The whole map. Asking for it finishes it.</summary>
    public float[] Dist { get { Settle(-1); return dist; } }
    public int[] Way { get { Settle(-1); return way; } }

    public bool Reaches(int tile) => !float.IsPositiveInfinity(DistFrom(tile));
    /// <summary>Walking distance from a tile, or infinity.</summary>
    public float DistFrom(int tile) { if (Pending(tile)) Settle(tile); return dist[tile]; }
    /// <summary>The tile to walk straight toward, or -1 when there is no way.</summary>
    public int WayFrom(int tile) { if (Pending(tile)) Settle(tile); return way[tile]; }
    bool Pending(int tile) => Volatile.Read(ref done) is { } d && !Volatile.Read(ref d[tile]);

    internal FlowField(NavGrid grid, IEnumerable<int> goals)
    {
        nav = grid; ground = grid.Shape;
        int n = grid.W * grid.H;
        dist = new float[n]; way = new int[n]; done = new bool[n];
        Array.Fill(dist, float.PositiveInfinity);
        Array.Fill(way, -1);
        foreach (int g in goals)
            if (g >= 0 && grid.Walk[g]) { dist[g] = 0; way[g] = g; Push(g, 0); }
    }

    /// <summary>Carries on until this tile is final, or to the end for -1. Safe from several cores at once.</summary>
    void Settle(int until)
    {
        if (Volatile.Read(ref done) is null) return;
        lock (busy)
        {
            if (this.done is not { } done || until >= 0 && done[until]) return;
            int W = nav.W;
            var steps = ground.Steps;
            ReadOnlySpan<int> move = [1, -1, W, -W, W + 1, -W + 1, W - 1, -W - 1];
            while (size > 0)
            {
                int t = Pop();
                if (done[t]) continue;
                int tx = t % W, ty = t / W;
                uint can = steps[t];
                // The tile was given its neighbour's straight-line target without checking. Check now.
                if (way[t] != t && !nav.Clear(t, way[t], ground))
                {
                    float best = float.PositiveInfinity; int bestN = -1;
                    for (uint m = can; m != 0; m &= m - 1)
                    {
                        int k = BitOperations.TrailingZeroCount(m), n = t + move[k];
                        if (!done[n]) continue;
                        float d = dist[n] + (k < 4 ? 1f : 1.41421f);
                        if (d < best) { best = d; bestN = n; }
                    }
                    if (bestN >= 0) { dist[t] = best; way[t] = bestN; }
                }
                int target = way[t];
                float ax = target % W, ay = target / W, ad = dist[target];
                for (uint m = can; m != 0; m &= m - 1)
                {
                    int k = BitOperations.TrailingZeroCount(m), n = t + move[k];
                    if (done[n]) continue;
                    float ox = tx + NavGrid.Dx[k] - ax, oy = ty + NavGrid.Dy[k] - ay;
                    float d = ad + MathF.Sqrt(ox * ox + oy * oy);
                    if (d < dist[n] - 1e-4f) { dist[n] = d; way[n] = target; Push(n, d); }
                }
                Volatile.Write(ref done[t], true);
                if (t == until) return;
            }
            heap = [];
            Volatile.Write(ref this.done, null);
        }
    }

    // A four-way heap that treats ties the way .NET's PriorityQueue does. The order of ties decides which
    // of two equally short routes people take, so replacing this with another queue would change the game.
    void Push(int tile, float d)
    {
        if (size == heap.Length) Array.Resize(ref heap, size * 2);
        int i = size++;
        while (i > 0)
        {
            int up = (i - 1) >> 2;
            if (!(d < heap[up].dist)) break;
            heap[i] = heap[up]; i = up;
        }
        heap[i] = (tile, d);
    }

    int Pop()
    {
        var h = heap;
        int top = h[0].tile;
        if (--size == 0) return top;
        var last = h[size];
        int i = 0;
        for (int c; (c = (i << 2) + 1) < size;)
        {
            int least = c;
            for (int end = Math.Min(c + 4, size); ++c < end;) if (h[c].dist < h[least].dist) least = c;
            if (last.dist <= h[least].dist) break;
            h[i] = h[least]; i = least;
        }
        h[i] = last;
        return top;
    }

    /// <summary>
    /// Whether building or removing something on these tiles leaves this map exactly as it is. The search
    /// only ever looks at tiles it reached and their neighbours, so a change farther away can't matter.
    /// </summary>
    internal bool Unaffected(List<int> changed)
    {
        foreach (int t in changed)
            for (int y = Math.Max(0, t / nav.W - 1); y <= Math.Min(nav.H - 1, t / nav.W + 1); y++)
                for (int x = Math.Max(0, t % nav.W - 1); x <= Math.Min(nav.W - 1, t % nav.W + 1); x++)
                    if (Reaches(y * nav.W + x)) return false;
        return true;
    }
}

/// <summary>Walkable tiles and route maps for one storey of any size.</summary>
public sealed class NavGrid(int w, int h)
{
    public readonly int W = w, H = h;
    public readonly bool[] Walk = new bool[w * h];
    internal static readonly int[] Dx = [1, -1, 0, 0, 1, 1, -1, -1], Dy = [0, 0, 1, -1, 1, -1, 1, -1];

    /// <summary>Facts about the walkable tiles that every route map needs.</summary>
    internal sealed class Terrain
    {
        public required bool[] Walk;
        /// <summary>Which of a tile's eight neighbours can be stepped to, one bit each in the order of Dx and Dy. Corners can't be cut.</summary>
        public required byte[] Steps;
        /// <summary>How many open tiles in a row start here going east, and going south. The second is stored column by column.</summary>
        public required ushort[] OpenEast, OpenSouth;
    }

    Terrain? known;

    /// <summary>Worked out once and shared by every route map until a tile changes.</summary>
    internal Terrain Shape
    {
        get
        {
            if (Volatile.Read(ref known) is { } was && was.Walk.AsSpan().SequenceEqual(Walk)) return was;
            var steps = new byte[W * H];
            var east = new ushort[W * H]; var south = new ushort[W * H];
            for (int y = H - 1; y >= 0; y--)
                for (int x = W - 1; x >= 0; x--)
                {
                    int t = y * W + x;
                    if (Walk[t])
                    {
                        east[t] = (ushort)(1 + (x < W - 1 ? east[t + 1] : 0));
                        south[x * H + y] = (ushort)(1 + (y < H - 1 ? south[x * H + y + 1] : 0));
                    }
                    for (int k = 0; k < 8; k++)
                        if (CanWalk(x + Dx[k], y + Dy[k]) && (k < 4 || CanWalk(x + Dx[k], y) && CanWalk(x, y + Dy[k]))) steps[t] |= (byte)(1 << k);
                }
            var now = new Terrain { Walk = (bool[])Walk.Clone(), Steps = steps, OpenEast = east, OpenSouth = south };
            Volatile.Write(ref known, now);
            return now;
        }
    }

    public bool CanWalk(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && Walk[y * W + x];
    public Vector2 Center(int t) => new(t % W + 0.5f, t / W + 0.5f);
    public int TileOf(float x, float y) =>
        Math.Clamp((int)y, 0, H - 1) * W + Math.Clamp((int)x, 0, W - 1);

    /// <summary>
    /// True if a person can walk straight between two tile centres without clipping a wall. A line that
    /// passes exactly through a corner needs both tiles beside it free.
    ///
    /// A straight line crosses each row in one unbroken stretch, so instead of visiting every tile this asks,
    /// once per row, whether the next wall comes before the stretch ends. Steep lines go by columns instead.
    /// </summary>
    public bool Clear(int a, int b) => Clear(a, b, Shape);

    internal bool Clear(int a, int b, Terrain ground)
    {
        int ax = a % W, ay = a / W, bx = b % W, by = b / W;
        return Math.Abs(bx - ax) >= Math.Abs(by - ay)
            ? Clear(ax, ay, bx, by, ground.OpenEast, W) : Clear(ay, ax, by, bx, ground.OpenSouth, H);
    }

    /// <param name="open">For each tile, how many open tiles follow in the reading direction, itself included.</param>
    static bool Clear(int x0, int y0, int x1, int y1, ushort[] open, int width)
    {
        // Go from top to bottom, and mirror lines that lean left so the sums only deal with one case.
        if (y0 > y1) (x0, y0, x1, y1) = (x1, y1, x0, y0);
        int dx = Math.Abs(x1 - x0), dy = y1 - y0, start = 0;
        bool left = x1 < x0;
        for (int row = 0; row <= dy; row++)
        {
            int end = dx, next = 0;
            if (row < dy)
            {   // where the line leaves this row, and whether that is exactly at a corner
                (end, int rest) = Math.DivRem(dx * (2 * row + 1) + dy, 2 * dy);
                next = rest == 0 ? end - 1 : end;
            }
            int from = left ? x0 - end : x0 + start;
            if (open[(y0 + row) * width + from] <= end - start) return false;
            start = next;
        }
        return true;
    }

    /// <summary>A route map, worked out completely.</summary>
    public FlowField Build(IEnumerable<int> goals) { var f = new FlowField(this, goals); _ = f.Dist; return f; }

    /// <summary>A route map worked out only as far as someone asks.</summary>
    public FlowField BuildAsNeeded(IEnumerable<int> goals) => new(this, goals);

    /// <summary>All tiles connected to the seeds by walking.</summary>
    public bool[] Flood(IEnumerable<int> seeds)
    {
        var seen = new bool[W * H];
        var q = new Queue<int>();
        foreach (int s in seeds) if (Walk[s] && !seen[s]) { seen[s] = true; q.Enqueue(s); }
        while (q.TryDequeue(out int t))
            for (int k = 0; k < 4; k++)
            {
                int nx = t % W + Dx[k], ny = t / W + Dy[k];
                if (CanWalk(nx, ny) && !seen[ny * W + nx]) { seen[ny * W + nx] = true; q.Enqueue(ny * W + nx); }
            }
        return seen;
    }
}

/// <summary>Everything worked out from the layout: zones, lines, route maps, belts and sign cover.</summary>
public sealed class SiteMap
{
    public readonly Layout Layout;
    public readonly NavGrid Nav = new(Layout.W, Layout.H);
    public readonly Zone[] Zones = new Zone[Layout.W * Layout.H];
    public readonly bool[] SeesSign = new bool[Layout.W * Layout.H];
    /// <summary>For each object with a line: where the 1st, 2nd, 3rd... person stands.</summary>
    public readonly Dictionary<int, Vector2[]> QueueSlots = [];
    public readonly Dictionary<int, int[]> Goals = [];
    /// <summary>Belt tiles that lead to a sorting room, nearest first, and which room.</summary>
    public readonly List<int> BeltOrder = [];
    public readonly int[] BeltRoom = new int[Layout.W * Layout.H];
    /// <summary>Object id of whatever stands on the tile, or 0.</summary>
    public readonly int[] ObjectOn = new int[Layout.W * Layout.H];
    readonly ConcurrentDictionary<int, FlowField> fields = [];
    readonly Dictionary<int, PlacedObject> byId = [];
    public PlacedObject? Find(int id) => byId.GetValueOrDefault(id);
    public const int CurbGoal = -1;

    /// <param name="before">The map this one replaces. Route maps the change can't have touched are kept.</param>
    public SiteMap(Layout layout, SiteMap? before = null)
    {
        Layout = layout;
        foreach (var o in layout.Objects) byId.TryAdd(o.Id, o);
        var f = layout.Floors[0];
        for (int i = 0; i < Nav.Walk.Length; i++)
            Nav.Walk[i] = f.Tiles[i] is Tile.Floor or Tile.Door or Tile.Pavement && f.Belts[i] == BeltDir.None;
        foreach (var o in layout.Objects)
            if (o.Kind != Kind.Sign)
                for (int y = o.Y; y < o.Y + o.H; y++)
                    for (int x = o.X; x < o.X + o.W; x++) { Nav.Walk[Layout.At(x, y)] = false; ObjectOn[Layout.At(x, y)] = o.Id; }
        BuildZones();
        BuildQueues();
        BuildGoals();
        BuildBelts();
        BuildSigns();
        if (before is not null) KeepRoutes(before);
    }

    void KeepRoutes(SiteMap before)
    {
        var changed = new List<int>();
        for (int t = 0; t < Nav.Walk.Length; t++) if (Nav.Walk[t] != before.Nav.Walk[t]) changed.Add(t);
        foreach (var (goal, f) in before.fields)
            if (Goals.TryGetValue(goal, out var g) && g.AsSpan().SequenceEqual(before.Goals[goal]) && f.Unaffected(changed)) fields[goal] = f;
    }

    /// <summary>
    /// Public is what the curb reaches. Secure is what lies behind a security lane, and any gate the curb can't reach.
    /// Where the two meet there is a way round security. A gate in the public part is fine for private planes.
    /// </summary>
    void BuildZones()
    {
        var land = Nav.Flood(Enumerable.Range(0, Layout.W).Select(x => Layout.At(x, Layout.PavementY)));
        List<int> lanes = [], gates = [];
        foreach (var o in Layout.Objects)
        {
            if (o.Kind == Kind.Gate) for (int i = 0; i < 5; i++) Add(gates, o.ToTile(i, 2));
            if (o.Kind == Kind.Security) Add(lanes, o.ToTile(1, -1));
        }
        static void Add(List<int> to, (int x, int y) p) { if (Layout.InLot(p.x, p.y)) to.Add(Layout.At(p.x, p.y)); }
        var screened = Nav.Flood(lanes); var air = Nav.Flood(gates);
        for (int i = 0; i < Zones.Length; i++)
            Zones[i] = land[i] ? screened[i] ? Zone.Leak : Zone.Landside : screened[i] || air[i] ? Zone.Airside : Zone.None;
    }

    /// <summary>Which side of security a gate is on.</summary>
    public Zone GateZone(PlacedObject gate) => Goals[gate.Id] is { Length: > 0 } g ? Zones[g[0]] : Zone.None;

    /// <summary>
    /// Lines snake back and forth in a strip behind the station, as wide as the station's queue
    /// width. The strip ends early at a wall, a belt, another object or another line.
    /// </summary>
    void BuildQueues()
    {
        var taken = new HashSet<int>();
        foreach (var o in Layout.Objects)
        {
            var d = o.Def;
            if (d.QueueWidth == 0) continue;
            var slots = new List<Vector2>();
            int first = o.Kind is Kind.Gate or Kind.Food ? 0 : (d.W - d.QueueWidth) / 2;
            if (o.Kind == Kind.Toilet) first = 2;
            for (int row = 0; row < d.QueueDepth; row++)
            {
                bool ok = true;
                for (int c = 0; c < d.QueueWidth && ok; c++)
                {
                    var (x, y) = o.ToTile(first + c, d.H + row);
                    ok = Nav.CanWalk(x, y) && !taken.Contains(Layout.At(x, y)) && Layout[x, y] != Tile.Door
                        && (y < Layout.PavementY);
                }
                if (!ok) break;
                for (int c = 0; c < d.QueueWidth; c++) { var (x, y) = o.ToTile(first + c, d.H + row); taken.Add(Layout.At(x, y)); }
                if (row == 0) continue; // the first row is where people are served
                int per = (int)(d.QueueWidth / 0.72f);
                for (int i = 0; i < per; i++)
                {
                    float t = (i + 0.5f) / per * d.QueueWidth;
                    if (row % 2 == 0) t = d.QueueWidth - t;
                    slots.Add(o.ToWorld(first + t, d.H + row + 0.5f));
                }
            }
            if (slots.Count == 0) slots.Add(o.ToWorld(first + d.QueueWidth / 2f, d.H + 0.5f));
            QueueSlots[o.Id] = [.. slots];
        }
    }

    void BuildGoals()
    {
        foreach (var o in Layout.Objects)
        {
            var g = new List<int>();
            var d = o.Def;
            if (d.QueueWidth > 0)
            {
                foreach (var s in QueueSlots[o.Id]) g.Add(Nav.TileOf(s.X, s.Y));
            }
            else if (o.Kind == Kind.ExitLane)
            {
                g.Add(TileOrNone(o.ToTile(0, -1))); g.Add(TileOrNone(o.ToTile(1, -1)));
            }
            else if (o.Kind is Kind.Seats or Kind.Claim)
            {
                for (int i = -1; i <= d.W; i++)
                    for (int j = -1; j <= d.H; j++)
                        if ((i == -1 || j == -1 || i == d.W || j == d.H) && (i == -1 || i == d.W) != (j == -1 || j == d.H))
                            g.Add(TileOrNone(o.ToTile(i, j)));
            }
            Goals[o.Id] = [.. g.Where(t => t >= 0 && Nav.Walk[t]).Distinct()];
        }
        // Everyone leaving is picked up on the east half of the curb, away from drop-offs.
        Goals[CurbGoal] = [.. Enumerable.Range(Layout.W * 5 / 8, Layout.W * 3 / 8 - 6).Select(x => Layout.At(x, 59))];
    }

    static int TileOrNone((int x, int y) p) => Layout.InLot(p.x, p.y) ? Layout.At(p.x, p.y) : -1;

    void BuildBelts()
    {
        var belts = Layout.Floors[0].Belts;
        var q = new Queue<int>();
        for (int i = 0; i < belts.Length; i++)
            if (belts[i] != BeltDir.None && Next(i) is var n && n >= 0 && ObjectOn[n] is var id && id != 0
                && Find(id)!.Kind == Kind.SortRoom) { BeltRoom[i] = id; q.Enqueue(i); }
        while (q.TryDequeue(out int t))
        {
            BeltOrder.Add(t);
            foreach (int p in Around(t))
                if (belts[p] != BeltDir.None && BeltRoom[p] == 0 && Next(p) == t) { BeltRoom[p] = BeltRoom[t]; q.Enqueue(p); }
        }
        IEnumerable<int> Around(int t)
        {
            int x = t % Layout.W, y = t / Layout.W;
            if (x > 0) yield return t - 1;
            if (x < Layout.W - 1) yield return t + 1;
            if (y > 0) yield return t - Layout.W;
            if (y < Layout.H - 1) yield return t + Layout.W;
        }
    }

    /// <summary>The tile a belt feeds into, or -1 at the edge of the map.</summary>
    public int Next(int t)
    {
        int x = t % Layout.W, y = t / Layout.W;
        switch (Layout.Floors[0].Belts[t])
        {
            case BeltDir.North: y--; break;
            case BeltDir.South: y++; break;
            case BeltDir.East: x++; break;
            case BeltDir.West: x--; break;
            default: return -1;
        }
        return Layout.InLot(x, y) ? Layout.At(x, y) : -1;
    }

    /// <summary>The working belt tile behind a check-in desk, or -1 if bags must be carried by hand.</summary>
    public int BeltFor(PlacedObject desk)
    {
        for (int i = 0; i < 2; i++)
        {
            int t = TileOrNone(desk.ToTile(i, -1));
            if (t >= 0 && BeltRoom[t] != 0 && Find(BeltRoom[t]) is { Open: true }) return t;
        }
        return -1;
    }

    void BuildSigns()
    {
        int r = (int)Tuning.SignRange;
        var ground = Nav.Shape;
        foreach (var o in Layout.Objects)
        {
            if (o.Kind != Kind.Sign) continue;
            int at = Layout.At(o.X, o.Y);
            if (!Nav.Walk[at]) continue;
            for (int y = Math.Max(0, o.Y - r); y <= Math.Min(Layout.H - 1, o.Y + r); y++)
                for (int x = Math.Max(0, o.X - r); x <= Math.Min(Layout.W - 1, o.X + r); x++)
                {
                    int t = Layout.At(x, y);
                    if (SeesSign[t] || !Nav.Walk[t]) continue;
                    if ((x - o.X) * (x - o.X) + (y - o.Y) * (y - o.Y) <= r * r && Nav.Clear(t, at, ground)) SeesSign[t] = true;
                }
        }
    }

    /// <summary>Route map to an object, or to the pickup curb. Built the first time someone needs it.</summary>
    public FlowField Field(int goal) => fields.GetOrAdd(goal, g => Nav.Build(Goals.GetValueOrDefault(g) ?? []));

    /// <summary>Builds the route maps everybody will want, using all processor cores.</summary>
    public void Prebuild() => Parallel.ForEach(Goals.Keys, g => Field(g));

    /// <summary>What stops these flights from working, and what is merely unwise.</summary>
    public List<Issue> Check(IReadOnlyCollection<FlightPlan> plan)
    {
        var list = Check([.. plan.Where(f => !f.Private).Select(f => f.Stand).Distinct()], [.. plan.Where(f => f.Private).Select(f => f.Stand).Distinct()]);
        // Undo and selling can take away what planes under contract depend on.
        if (!Layout.LongRunway && plan.FirstOrDefault(f => f.Type.LongRunway) is { } big) list.Insert(0, new(true, $"The {big.Type.Name} under contract needs a longer runway.", null));
        if (plan.MaxBy(f => f.Type.FireRating) is { } most && most.Type.FireRating > Layout.FireCover) list.Insert(0, new(true, $"The {most.Type.Name} under contract needs a fire station with {(most.Type.FireRating == 1 ? "a truck" : most.Type.FireRating + " trucks")}.", null));
        return list;
    }

    /// <summary>
    /// Security is judged gate by gate. Airline passengers must be screened, so their gates have to be behind a
    /// security lane. Private passengers may use any gate they can walk to.
    /// </summary>
    /// <param name="airline">Stands used by airline flights.</param>
    /// <param name="visitors">Stands used by private planes. They may overlap.</param>
    public List<Issue> Check(IReadOnlyCollection<int> airline, IReadOnlyCollection<int> visitors)
    {
        var list = new List<Issue>();
        var objs = Layout.Objects.Where(o => o.Open).ToList();
        void Err(string s, Vector2? at = null) => list.Add(new(true, s, at));
        void Warn(string s, Vector2? at = null) => list.Add(new(false, s, at));
        void Say(bool blocks, string s, Vector2? at = null) => list.Add(new(blocks, s, at));
        bool Any(Kind k) => objs.Exists(o => o.Kind == k);
        Zone ZoneAt((int x, int y) p) => Layout.InLot(p.x, p.y) ? Zones[Layout.At(p.x, p.y)] : Zone.None;
        Zone GoalZone(PlacedObject o) => Goals[o.Id] is { Length: > 0 } g ? Zones[g[0]] : Zone.None;
        static bool Public(Zone z) => z is Zone.Landside or Zone.Leak;

        bool airlines = airline.Count > 0, screening = airlines;
        var lanes = objs.Where(o => o.Kind == Kind.Security && ZoneAt(o.ToTile(1, -1)) != Zone.None).ToList();
        foreach (int s in airline.Union(visitors).Order())
        {
            var at = new Vector2(Layout.StandX(s), 1);
            if (s >= Layout.Stands) { Err($"Stand {s + 1} has flights but hasn't been built.", at); continue; }
            if (objs.Find(o => o.Kind == Kind.Gate && o.Stand == s) is not { } gate) { Err($"Stand {s + 1} has flights but no open gate.", at); continue; }
            var zone = GateZone(gate);
            if (zone == Zone.Leak && airline.Contains(s))
            {
                int door = Enumerable.Range(0, Zones.Length).FirstOrDefault(i => Zones[i] == Zone.Leak && Layout.Floors[0].Tiles[i] == Tile.Door, -1);
                Err($"People can walk round security to the gate for stand {s + 1}, which has airline flights. Close the gap with a wall, or use that stand for private planes.", door < 0 ? gate.Center : Nav.Center(door));
            }
            else if (zone == Zone.Landside && airline.Contains(s)) Err($"The gate for stand {s + 1} has airline flights but isn't behind security. Wall it off, with a security lane as the way in, or use that stand for private planes.", gate.Center);
            else if (zone is Zone.Airside or Zone.None)
            {
                screening = true;
                if (Any(Kind.Security) && !lanes.Exists(l => { var (x, y) = l.ToTile(1, -1); return Field(gate.Id).Reaches(Layout.At(x, y)); })) Err($"The gate for stand {s + 1} can't be reached from security.", gate.Center);
                else if (!Any(Kind.Security) && !airline.Contains(s)) Err($"The gate for stand {s + 1} can't be reached from the curb. Is there a door?", gate.Center);
            }
        }
        if (airlines && !Any(Kind.CheckIn)) Err("There is no open check-in desk.");
        if (airlines && !Any(Kind.Security)) Err("There is no open security lane.");
        if (screening && (Any(Kind.Security) || airlines) && !Any(Kind.ExitLane)) Err("Arrivals need an exit lane from the secure area to the public area.");
        if (airlines && !Any(Kind.Claim)) Err("Arrivals need a baggage claim.");
        if (airlines && !Any(Kind.SortRoom)) Err("Bags need a sorting room.");
        // A lane or desk nobody depends on yet is only a warning, so half-built terminals don't cry wolf.
        foreach (var o in objs)
            switch (o.Kind)
            {
                case Kind.CheckIn when !Public(GoalZone(o)):
                    Say(airlines, "This check-in desk can't be reached from the curb. Is there a door?", o.Center); break;
                case Kind.Security when !Public(GoalZone(o)):
                    Say(screening, "The line for this security lane can't be reached from the curb.", o.Center); break;
                case Kind.Security when ZoneAt(o.ToTile(1, -1)) == Zone.None:
                    Say(screening, "This security lane is blocked on the far side.", o.Center); break;
                case Kind.Security when ZoneAt(o.ToTile(1, -1)) == Zone.Leak:
                    Warn("People can walk round this security lane, so nothing behind it counts as secure.", o.Center); break;
                case Kind.ExitLane when GoalZone(o) is not (Zone.Airside or Zone.Leak):
                    Say(screening, "This exit lane can't be reached from the secure area. Try rotating it.", o.Center); break;
                case Kind.ExitLane when !Public(ZoneAt(o.ToTile(0, 3))):
                    Say(screening, "This exit lane doesn't lead to the public area. Try rotating it.", o.Center); break;
                case Kind.Claim when !Public(GoalZone(o)):
                    Say(airlines, "Baggage claim must be reachable from the public area.", o.Center); break;
                case Kind.CheckIn when BeltFor(o) < 0:
                    Warn("This desk has no belt to a sorting room, so staff carry each bag. That is slower.", o.Center); break;
            }
        if (screening)
        {
            if (!objs.Exists(o => o.Kind == Kind.Toilet && GoalZone(o) is Zone.Airside or Zone.Leak)) Warn("There are no toilets past security.");
            if (!objs.Exists(o => o.Kind == Kind.Food && GoalZone(o) is Zone.Airside or Zone.Leak)) Warn("There is no food past security, where people have time to spend.");
        }
        else if (!Any(Kind.Toilet)) Warn("There are no toilets.");
        if (Layout.FuelTrucks == 0) Err("Planes need at least one fuel truck.");
        if (airlines && Layout.BagCarts == 0) Err("Bags need at least one cart.");
        if (airlines && Layout.Tugs == 0) Err("Planes need at least one tug to push them back.");
        return list;
    }
}

public sealed record Issue(bool Blocks, string Text, Vector2? At);
