using System.Collections.Concurrent;
using System.Numerics;

namespace AirportSim;

/// <summary>
/// One shared route map. For every tile it stores the walking distance to the goal and the
/// farthest point on the way there that can be reached in a straight line. Everyone heading to
/// the same place reads the same map, so ten thousand people cost no more to route than ten.
/// </summary>
public sealed class FlowField
{
    public required float[] Dist;
    public required int[] Way;
    public bool Reaches(int tile) => !float.IsPositiveInfinity(Dist[tile]);
}

/// <summary>Walkable tiles and route maps for one storey of any size.</summary>
public sealed class NavGrid(int w, int h)
{
    public readonly int W = w, H = h;
    public readonly bool[] Walk = new bool[w * h];
    static readonly int[] Dx = [1, -1, 0, 0, 1, 1, -1, -1], Dy = [0, 0, 1, -1, 1, -1, 1, -1];

    public bool CanWalk(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && Walk[y * W + x];
    public Vector2 Center(int t) => new(t % W + 0.5f, t / W + 0.5f);
    public int TileOf(float x, float y) =>
        Math.Clamp((int)y, 0, H - 1) * W + Math.Clamp((int)x, 0, W - 1);

    /// <summary>True if a person can walk straight between two tile centres without clipping a wall.</summary>
    public bool Clear(int a, int b)
    {
        int x = a % W, y = a / W, x1 = b % W, y1 = b / W;
        int dx = Math.Abs(x1 - x), dy = Math.Abs(y1 - y), sx = Math.Sign(x1 - x), sy = Math.Sign(y1 - y);
        int err = dx - dy; dx *= 2; dy *= 2;
        for (int n = (dx + dy) / 2; ; n--)
        {
            if (!Walk[y * W + x]) return false;
            if (n <= 0) return true;
            if (err > 0) { x += sx; err -= dy; }
            else if (err < 0) { y += sy; err += dx; }
            else
            {   // exactly through a corner: both neighbours must be free
                if (!Walk[y * W + x + sx] || !Walk[(y + sy) * W + x]) return false;
                x += sx; y += sy; err += dx - dy; n--;
            }
        }
    }

    public FlowField Build(IEnumerable<int> goals)
    {
        var dist = new float[W * H];
        var way = new int[W * H];
        Array.Fill(dist, float.PositiveInfinity);
        Array.Fill(way, -1);
        var done = new bool[W * H];
        var open = new PriorityQueue<int, float>(1024);
        foreach (int g in goals)
            if (g >= 0 && Walk[g]) { dist[g] = 0; way[g] = g; open.Enqueue(g, 0); }

        while (open.TryDequeue(out int t, out _))
        {
            if (done[t]) continue;
            done[t] = true;
            int tx = t % W, ty = t / W;
            // The tile was given its neighbour's straight-line target without checking. Check now.
            if (way[t] != t && !Clear(t, way[t]))
            {
                float best = float.PositiveInfinity; int bestN = -1;
                for (int k = 0; k < 8; k++)
                {
                    int nx = tx + Dx[k], ny = ty + Dy[k];
                    if (!CanWalk(nx, ny) || !done[ny * W + nx]) continue;
                    if (k >= 4 && (!CanWalk(nx, ty) || !CanWalk(tx, ny))) continue;
                    float d = dist[ny * W + nx] + (k < 4 ? 1f : 1.41421f);
                    if (d < best) { best = d; bestN = ny * W + nx; }
                }
                if (bestN >= 0) { dist[t] = best; way[t] = bestN; }
            }
            int target = way[t];
            float ax = target % W, ay = target / W, ad = dist[target];
            for (int k = 0; k < 8; k++)
            {
                int nx = tx + Dx[k], ny = ty + Dy[k];
                if (!CanWalk(nx, ny)) continue;
                int n = ny * W + nx;
                if (done[n]) continue;
                if (k >= 4 && (!CanWalk(nx, ty) || !CanWalk(tx, ny))) continue;
                float d = ad + MathF.Sqrt((nx - ax) * (nx - ax) + (ny - ay) * (ny - ay));
                if (d < dist[n] - 1e-4f) { dist[n] = d; way[n] = target; open.Enqueue(n, d); }
            }
        }
        return new FlowField { Dist = dist, Way = way };
    }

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
    public const int CurbGoal = -1;

    public SiteMap(Layout layout)
    {
        Layout = layout;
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
    }

    void BuildZones()
    {
        var land = Nav.Flood(Enumerable.Range(0, Layout.W).Select(x => Layout.At(x, Layout.PavementY)));
        var seeds = new List<int>();
        foreach (var o in Layout.Objects)
        {
            if (o.Kind == Kind.Gate) for (int i = 0; i < 5; i++) Add(o.ToTile(i, 2));
            if (o.Kind == Kind.Security) Add(o.ToTile(1, -1));
        }
        void Add((int x, int y) p) { if (Layout.InLot(p.x, p.y)) seeds.Add(Layout.At(p.x, p.y)); }
        var air = Nav.Flood(seeds);
        for (int i = 0; i < Zones.Length; i++)
            Zones[i] = land[i] && air[i] ? Zone.Leak : land[i] ? Zone.Landside : air[i] ? Zone.Airside : Zone.None;
    }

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
                && Layout.Find(id)!.Kind == Kind.SortRoom) { BeltRoom[i] = id; q.Enqueue(i); }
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
            if (t >= 0 && BeltRoom[t] != 0 && Layout.Find(BeltRoom[t]) is { Open: true }) return t;
        }
        return -1;
    }

    void BuildSigns()
    {
        int r = (int)Tuning.SignRange;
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
                    if ((x - o.X) * (x - o.X) + (y - o.Y) * (y - o.Y) <= r * r && Nav.Clear(t, at)) SeesSign[t] = true;
                }
        }
    }

    /// <summary>Route map to an object, or to the pickup curb. Built the first time someone needs it.</summary>
    public FlowField Field(int goal) => fields.GetOrAdd(goal, g => Nav.Build(Goals.GetValueOrDefault(g) ?? []));

    /// <summary>Builds the route maps everybody will want, using all processor cores.</summary>
    public void Prebuild() => Parallel.ForEach(Goals.Keys, g => Field(g));

    /// <summary>What stops the airport from opening (errors) and what will hurt (warnings).</summary>
    /// <summary>Airline passengers must be screened. So must everyone else, once the building has a security lane.</summary>
    public static bool NeedsSecurity(Layout l, IEnumerable<FlightPlan> plan) => l.Objects.Exists(o => o.Kind == Kind.Security) || plan.Any(f => !f.Private);

    /// <summary>What stops the airport opening for this plan, and what is merely unwise.</summary>
    public List<Issue> Check(IReadOnlyCollection<FlightPlan> plan)
    {
        int[] stands = [.. plan.Select(f => f.Stand).Distinct()];
        var list = NeedsSecurity(Layout, plan) ? Check(stands, plan.Any(f => !f.Private)) : CheckPrivate(stands);
        // Undo and selling can take away what planes under contract depend on.
        if (!Layout.LongRunway && plan.FirstOrDefault(f => f.Type.LongRunway) is { } big) list.Insert(0, new(true, $"The {big.Type.Name} under contract needs a longer runway.", null));
        if (plan.MaxBy(f => f.Type.FireRating) is { } most && most.Type.FireRating > Layout.FireCover) list.Insert(0, new(true, $"The {most.Type.Name} under contract needs a fire station with {(most.Type.FireRating == 1 ? "a truck" : most.Type.FireRating + " trucks")}.", null));
        return list;
    }

    /// <param name="airlines">False when only private planes fly, which need no check-in, bags or tugs.</param>
    public List<Issue> Check(IReadOnlyCollection<int> standsUsed, bool airlines = true)
    {
        var list = new List<Issue>();
        var objs = Layout.Objects.Where(o => o.Open).ToList();
        void Err(string s, Vector2? at = null) => list.Add(new(true, s, at));
        void Warn(string s, Vector2? at = null) => list.Add(new(false, s, at));
        bool Any(Kind k) => objs.Exists(o => o.Kind == k);
        Zone ZoneAt((int x, int y) p) => Layout.InLot(p.x, p.y) ? Zones[Layout.At(p.x, p.y)] : Zone.None;
        Zone GoalZone(PlacedObject o) => Goals[o.Id] is { Length: > 0 } g ? Zones[g[0]] : Zone.None;

        int leak = Array.IndexOf(Zones, Zone.Leak);
        if (leak >= 0 && Any(Kind.Security))
        {
            int door = Enumerable.Range(0, Zones.Length).FirstOrDefault(i => Zones[i] == Zone.Leak && Layout.Floors[0].Tiles[i] == Tile.Door, leak);
            Err("People can reach the gates without going through security. Close the gap with a wall.", Nav.Center(door));
        }
        if (airlines && !Any(Kind.CheckIn)) Err("There is no open check-in desk.");
        if (!Any(Kind.Security)) Err("There is no open security lane.");
        if (!Any(Kind.ExitLane)) Err("Arrivals need an exit lane from the secure area to the public area.");
        if (airlines && !Any(Kind.Claim)) Err("Arrivals need a baggage claim.");
        if (airlines && !Any(Kind.SortRoom)) Err("Bags need a sorting room.");
        foreach (int s in standsUsed.Order())
            if (s >= Layout.Stands) Err($"Stand {s + 1} has flights but hasn't been built.", new(Layout.StandX(s), 1));
            else if (!objs.Exists(o => o.Kind == Kind.Gate && o.Stand == s)) Err($"Stand {s + 1} has flights but no open gate.", new(Layout.StandX(s), 1));
        if (leak < 0)
            foreach (var o in objs)
                switch (o.Kind)
                {
                    case Kind.CheckIn when GoalZone(o) != Zone.Landside:
                        Err("This check-in desk can't be reached from the curb. Is there a door?", o.Center); break;
                    case Kind.Security when GoalZone(o) != Zone.Landside:
                        Err("The line for this security lane can't be reached from the curb.", o.Center); break;
                    case Kind.Security when ZoneAt(o.ToTile(1, -1)) != Zone.Airside:
                        Err("This security lane is blocked on the far side.", o.Center); break;
                    case Kind.ExitLane when GoalZone(o) != Zone.Airside:
                        Err("This exit lane can't be reached from the secure area. Try rotating it.", o.Center); break;
                    case Kind.ExitLane when ZoneAt(o.ToTile(0, 3)) != Zone.Landside:
                        Err("This exit lane doesn't lead to the public area. Try rotating it.", o.Center); break;
                    case Kind.Claim when GoalZone(o) != Zone.Landside:
                        Err("Baggage claim must be reachable from the public area.", o.Center); break;
                    case Kind.Gate when objs.Find(l => l.Kind == Kind.Security && Goals[o.Id].Length > 0) is { } lane
                            && ZoneAt(lane.ToTile(1, -1)) == Zone.Airside && !Field(o.Id).Reaches(TileOrNone(lane.ToTile(1, -1))):
                        Err("This gate can't be reached from security.", o.Center); break;
                    case Kind.CheckIn when BeltFor(o) < 0:
                        Warn("This desk has no belt to a sorting room, so staff carry each bag. That is slower.", o.Center); break;
                }
        if (!objs.Exists(o => o.Kind == Kind.Toilet && GoalZone(o) == Zone.Airside)) Warn("There are no toilets past security.");
        if (!objs.Exists(o => o.Kind == Kind.Food && GoalZone(o) == Zone.Airside)) Warn("There is no food past security, where people have time to spend.");
        if (Layout.FuelTrucks == 0) Err("Planes need at least one fuel truck.");
        if (airlines && Layout.BagCarts == 0) Err("Bags need at least one cart.");
        if (airlines && Layout.Tugs == 0) Err("Planes need at least one tug to push them back.");
        return list;
    }

    List<Issue> CheckPrivate(IReadOnlyCollection<int> standsUsed)
    {
        var list = new List<Issue>();
        foreach (int s in standsUsed.Order())
        {
            var gate = Layout.Objects.Find(o => o.Open && o.Kind == Kind.Gate && o.Stand == s);
            var at = new Vector2(Layout.StandX(s), 1);
            if (s >= Layout.Stands) list.Add(new(true, $"Stand {s + 1} has flights but hasn't been built.", at));
            else if (gate is null) list.Add(new(true, $"Stand {s + 1} has flights but no open gate.", at));
            else if (Goals[gate.Id] is not { Length: > 0 } g || Zones[g[0]] != Zone.Leak) list.Add(new(true, $"The gate for stand {s + 1} can't be reached from the curb. Is there a door?", gate.Center));
        }
        if (!Layout.Objects.Exists(o => o.Open && o.Kind == Kind.Toilet)) list.Add(new(false, "There are no toilets.", null));
        if (Layout.FuelTrucks == 0) list.Add(new(true, "Planes need at least one fuel truck.", null));
        return list;
    }
}

public sealed record Issue(bool Blocks, string Text, Vector2? At);
