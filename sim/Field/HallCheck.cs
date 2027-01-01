using System.Numerics;

namespace AirportSim;

/// <summary>One line of the checklist beside a terminal.</summary>
/// <param name="Missing">What guests say when it isn't there, to go after "There was".</param>
public sealed record HallNeed(int Level, string Text, string Detail, bool Done, string Missing);

/// <summary>What a terminal is good for: the checklist, the comfort level it reaches, and how many guests each room holds.</summary>
/// <param name="Holds">How many guests each room has both seats and space for.</param>
/// <param name="Chairs">How many can sit in each room, however tight it is.</param>
/// <param name="Closed">Why no guests can use it at all, or null.</param>
/// <param name="Spots">A free square in the middle of each room's seats.</param>
/// <param name="Spacious">Private rooms with space to spare. Who waits there finds more comfort.</param>
/// <param name="Curb">The road tile where cars stop.</param>
/// <param name="Car">The covered car door, if there is one and its driver is at work.</param>
public sealed record HallReport(List<HallNeed> Needs, int Level, Dictionary<int, int> Holds, string? Closed, Dictionary<int, int> Spots, int Curb, Fitting? Car, HallMap? Map, HashSet<int> Spacious, Dictionary<int, int> Chairs)
{
    public bool Usable => Closed is null; public int Seats { get; } = Chairs.Values.Sum();
}

/// <summary>
/// Where people can walk in and just around a terminal, in squares of one metre. It is made for one question and thrown away, which is quick:
/// a terminal and its surroundings are a few thousand squares.
/// </summary>
public sealed class HallMap
{
    /// <summary>How far round the terminal it reaches. Two airfield tiles.</summary>
    const int Margin = 18;
    readonly Hall hall; readonly int x0, y0, w, h; readonly bool[] open, north, west, home, outdoors;

    public HallMap(Hall hall, Grounds g, int id)
    {
        this.hall = hall; x0 = Math.Max(0, hall.X - Margin); y0 = Math.Max(0, hall.Y - Margin); w = Math.Min(Grounds.W * 9, hall.X + hall.W + Margin) - x0; h = Math.Min(Grounds.H * 9, hall.Y + hall.H + Margin) - y0;
        open = new bool[w * h]; north = new bool[w * h]; west = new bool[w * h]; home = new bool[w * h]; var mine = new Thing { Kind = ThingKind.Terminal, Hall = hall }.Settled(); var free = new Dictionary<int, bool>();
        for (int i = 0; i < open.Length; i++)
        {
            int x = x0 + i % w, y = y0 + i / w; home[i] = mine.Covers(x / 9, y / 9); north[i] = hall.Wall(x, y, 0); west[i] = hall.Wall(x, y, 3); if (hall[x, y] != 0) { open[i] = true; continue; }
            int tile = Grounds.At(x / 9, y / 9); if (!free.TryGetValue(tile, out bool f)) free[tile] = f = Free(g, x / 9, y / 9, id); open[i] = f;
        }
        foreach (var f in hall.Fittings) if (f.Def.Door) (f.Rot == 0 ? north : west)[At(f.X, f.Y)] = false; else for (int y = f.Y; y < f.Y + f.H; y++) for (int x = f.X; x < f.X + f.W; x++) open[At(x, y)] = false;
        // Closed courtyards lead nowhere, so what counts as outdoors is only what hangs together with the edge of the map.
        outdoors = new bool[w * h]; var list = new List<int>(); void To(int i) { if (open[i] && !outdoors[i] && !Inside(i)) { outdoors[i] = true; list.Add(i); } }
        for (int x = 0; x < w; x++) { To(x); To((h - 1) * w + x); } for (int y = 0; y < h; y++) { To(y * w); To(y * w + w - 1); }
        for (int n = 0; n < list.Count; n++) foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }) if (Step(list[n], dx, dy)) To(list[n] + dy * w + dx);
    }
    static bool Free(Grounds g, int x, int y, int id) => g.StripAt(x, y) is null && (g.ThingAt(x, y) is not { } t || t.Id == id || Walkable(t.Kind));
    public static bool Walkable(ThingKind k) => k is ThingKind.CarPark or ThingKind.Bench or ThingKind.TieDown or ThingKind.JetStand or ThingKind.LargeStand;

    public int At(int x, int y) => x < x0 || y < y0 || x >= x0 + w || y >= y0 + h ? -1 : (y - y0) * w + x - x0;
    public int At((int x, int y) s) => At(s.x, s.y);
    public bool Holds(Vector2 p) => At(Hall.SquareOf(p)) >= 0;
    /// <summary>Whether people who walk over the field's tiles can go on from here.</summary>
    public bool Leaves(int i) => !home[i] && outdoors[i];
    /// <summary>Under the open sky, and not in a closed courtyard.</summary>
    public bool Outdoors(int i) => i >= 0 && outdoors[i];
    public Vector2 Mid(int i) => Hall.Mid(x0 + i % w, y0 + i / w);
    public bool Inside(int i) => hall[x0 + i % w, y0 + i / w] != 0;
    public int RoomAt(int i) => hall[x0 + i % w, y0 + i / w];
    public int Tile(int i) => Grounds.At((x0 + i % w) / 9, (y0 + i / w) / 9);
    public bool Free(int i) => i >= 0 && open[i];
    public IEnumerable<int> All => Enumerable.Range(0, open.Length);

    /// <summary>Whether one can step from a square to the next one, straight. No walls and no furniture in between.</summary>
    bool Step(int i, int dx, int dy)
    {
        int x = i % w + dx, y = i / w + dy; if (x < 0 || y < 0 || x >= w || y >= h) return false; int j = y * w + x; if (!open[j]) return false;
        return dx == 1 ? !west[j] : dx == -1 ? !west[i] : dy == 1 ? !north[j] : !north[i];
    }
    bool Move(int i, int dx, int dy) => dx == 0 || dy == 0 ? Step(i, dx, dy) : Step(i, dx, 0) && Step(i + dx, 0, dy) && Step(i, 0, dy) && Step(i + dy * w, dx, 0);

    /// <summary>How far every square is from the nearest of these, on foot. Infinity where nobody gets to.</summary>
    /// <param name="inside">Only through the building.</param>
    /// <param name="around">Only round the outside of it.</param>
    public float[] Far(IEnumerable<int> from, bool inside = false, bool around = false)
    {
        var look = Search.Begin(open.Length); var far = new float[open.Length]; Array.Fill(far, float.PositiveInfinity); foreach (int s in from) if (Free(s) && (!inside || Inside(s)) && (!around || !Inside(s))) look.Reach(s, 0, -1);
        while (look.Next(out int n)) { far[n] = look.Cost(n); Around(look, n, inside, around); }
        return far;
    }
    void Around(Search look, int n, bool inside, bool around = false)
    {
        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if ((dx != 0 || dy != 0) && Move(n, dx, dy) && (!inside || Inside(n + dy * w + dx)) && (!around || !Inside(n + dy * w + dx))) look.Reach(n + dy * w + dx, look.Cost(n) + (dx != 0 && dy != 0 ? 1.414f : 1), n);
    }

    /// <summary>The shortest way from a square to one that will do, or null. A price can be put on where it ends.</summary>
    public List<int>? Way(int from, Func<int, bool> goal, Func<int, float>? price = null, bool inside = false)
    {
        if (!Free(from)) return null; var look = Search.Begin(open.Length); look.Reach(from, 0, -1); int best = -1; float least = float.PositiveInfinity;
        while (look.Next(out int n)) { if (look.Cost(n) >= least) break; if (goal(n) && look.Cost(n) + (price?.Invoke(n) ?? 0) is var all && all < least) { least = all; best = n; } Around(look, n, inside); }
        return best < 0 ? null : look.WayTo(best);
    }
    /// <summary>A way as points to walk along, without the corners it doesn't need.</summary>
    public List<Vector2> Points(List<int> way)
    {
        var list = new List<Vector2> { Mid(way[0]) };
        for (int i = 0; i < way.Count - 1;) { int k = i + 1; while (k + 1 < way.Count && Clear(way[i], way[k + 1])) k++; list.Add(Mid(way[k])); i = k; }
        return list;
    }
    /// <summary>Whether a straight line between two squares stays clear of walls and furniture.</summary>
    bool Clear(int a, int b)
    {
        Vector2 p = new(a % w, a / w), q = new(b % w, b / w); int n = Math.Max(1, (int)(Vector2.Distance(p, q) * 5)), at = a;
        for (int i = 1; i <= n; i++) { var s = Vector2.Lerp(p, q, i / (float)n); int x = (int)MathF.Floor(s.X + 0.5f), y = (int)MathF.Floor(s.Y + 0.5f), to = y * w + x; if (to == at) continue; if (!Move(at, x - at % w, y - at / w)) return false; at = to; }
        return true;
    }
    /// <summary>The free square nearest to a point, in one room if asked, or -1.</summary>
    public int Near(Vector2 p, int room = -1)
    {
        int best = -1; float least = float.PositiveInfinity; for (int i = 0; i < open.Length; i++) if (open[i] && (room < 0 || RoomAt(i) == room) && Vector2.DistanceSquared(Mid(i), p) is var d && d < least) { least = d; best = i; }
        return best;
    }

    // ---- What the terminal is good for ----

    /// <param name="roads">The road tiles that cars can get to, if that isn't just what there is now.</param>
    public static HallReport Judge(Hall hall, Grounds g, int id, HashSet<int>? roads = null)
    {
        var p = HallPlan.Now; roads ??= g.JoinedRoads(); var needs = new List<HallNeed>(); var holds = new Dictionary<int, int>();
        if (hall.Empty) { var bare = new Hall(); bare.Build(0, 0, 1, 1); return Judge(bare, g, id, roads) with { Closed = "There is nothing inside.", Map = null }; }      // everything is still to do
        var m = new HallMap(hall, g, id); int Outside(Fitting d) { var (a, b) = d.Sides; return m.At(hall[a.x, a.y] == 0 ? a : b); }
        var outer = hall.Fittings.Where(f => f.Def.Door && hall.Outer(f) && m.Outdoors(Outside(f))).ToList();
        int Inner(Fitting d) { var (a, b) = d.Sides; return m.At(hall[a.x, a.y] == 0 ? b : a); }
        var street = m.Far(m.All.Where(i => !m.Inside(i) && roads.Contains(m.Tile(i))), false, true); var entry = outer.Where(d => Outside(d) is >= 0 and var o && street[o] <= p.RoadWithin).MinBy(d => street[Outside(d)]);
        bool loose = entry is null && m.Far(m.All.Where(i => !m.Inside(i) && g[m.Tile(i)] == Cover.Road), false, true) is var near_ && outer.Exists(d => Outside(d) is >= 0 and var o && near_[o] <= p.RoadWithin);
        var reach = m.Far(outer.Where(d => m.Free(Outside(d))).Select(Inner), true);
        bool Works(Fitting f) => !f.Shut && (f.Def.Front ? hall.Before(f).Any(s => m.At(s) is >= 0 and var i && m.RoomAt(i) == hall.RoomOf(f) && reach[i] < 9999) : f.Def.Door || Touched(f));
        bool Touched(Fitting f) { for (int y = f.Y; y < f.Y + f.H; y++) for (int x = f.X; x < f.X + f.W; x++) foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }) if (!f.Covers(x + dx, y + dy) && hall[x + dx, y + dy] == hall.RoomOf(f) && !hall.Between((x, y), (x + dx, y + dy)) && m.At(x + dx, y + dy) is >= 0 and var i && reach[i] < 9999) return true; return false; }
        var working = hall.Fittings.Where(Works).ToList();
        bool Has(HallRoom r, string kind) => working.Exists(f => f.Kind == kind && hall.RoomOf(f) == r.Id);
        int SeatsIn(HallRoom r) => working.Where(f => hall.RoomOf(f) == r.Id).Sum(f => f.Def.Seats);
        // A room holds as many as can sit, and as many as have room to breathe.
        foreach (var r in hall.Rooms) if (r.Def.Space > 0 && Math.Min(SeatsIn(r), (int)(hall.AreaOf(r.Id) / r.Def.Space)) is > 0 and var n) holds[r.Id] = n;
        bool Laid(HallRoom r) { for (int i = 0; i < hall.Squares.Length; i++) if (hall.Squares[i] == r.Id && r.Def.Floors?.Contains(p.Floors[hall.Floors[i]].Id) == false) return false; return true; }
        string Under(HallRoom r) => $"needs {string.Join(" or ", r.Def.Floors!.Select(f => p.Floors[HallPlan.Floor(f)].Name.ToLowerInvariant()))}";
        void Need(int level, string text, bool done, string detail, string missing) => needs.Add(new(level, text, done ? "" : detail, done, missing));
        string Closed(string kind, Func<int, bool> there, string none) => hall.Fittings.Exists(f => f.Kind == kind && there(hall.RoomOf(f))) is false ? none : hall.Fittings.Exists(f => f.Kind == kind && there(hall.RoomOf(f)) && f.Shut) ? "closed" : "can't be reached";

        var lounges = hall.Rooms.Where(r => r.Kind == "lounge").ToList(); int Score(HallRoom r) => (Has(r, "desk") ? 4 : 0) + (Has(r, "drinks") ? 4 : 0) + Math.Min(p.Comfortable.Guests, holds.GetValueOrDefault(r.Id));
        var main = lounges.OrderByDescending(Score).ThenByDescending(r => hall.AreaOf(r.Id)).FirstOrDefault(); int seats = main is null ? 0 : holds.GetValueOrDefault(main.Id), chairs = main is null ? 0 : SeatsIn(main);
        string Seated(int want) => main is null ? "name a room" : chairs >= want ? $"space for {seats}" : chairs == 1 ? "1 seat" : $"{chairs} seats"; bool Main(int r) => r == main?.Id;
        Need(1, "Door to the road", entry is not null, outer.Count == 0 ? "" : loose ? "that road leads nowhere" : $"within {p.RoadWithin:F0} m of a road", "no way in from the road");
        Need(1, "Door to the planes", outer.Count(d => d != entry && m.Free(Outside(d))) > 0, "a second outside door", "no way out to the planes");
        Need(1, $"Lounge for {p.Basic.Guests}", seats >= p.Basic.Guests, Seated(p.Basic.Guests), main is null ? "no proper lounge" : "hardly anywhere to sit"); Need(1, "Lounge floor", main is not null && Laid(main), main is null ? "" : Under(main), "bare concrete on the floor");
        Need(1, "Host desk", main is not null && Has(main, "desk"), Closed("desk", Main, ""), "nobody at the desk"); Need(1, "Coffee bar", main is not null && Has(main, "drinks"), Closed("drinks", Main, ""), "nothing to drink");
        var walk = main is null ? null : m.Far(m.All.Where(i => m.RoomAt(i) == main.Id && reach[i] < 9999), true); bool Near(Fitting f, float most) => walk is not null && hall.Before(f).Any(s => m.At(s) is >= 0 and var i && walk[i] <= most);
        bool toilet = working.Exists(f => f.Kind == "toilet" && Near(f, p.ToiletWithin)); Need(1, "Toilets nearby", toilet, working.Exists(f => f.Kind == "toilet") ? $"within {p.ToiletWithin:F0} m of the lounge" : Closed("toilet", _ => true, ""), "no toilet");
        Need(2, $"Lounge for {p.Comfortable.Guests}", seats >= p.Comfortable.Guests, Seated(p.Comfortable.Guests), "hardly anywhere to sit");
        var kitchens = hall.Rooms.Where(r => r.Kind == "kitchen").ToList(); bool Cooks(HallRoom r) => hall.AreaOf(r.Id) >= p.Comfortable.Kitchen && Laid(r) && Has(r, "stove") && Has(r, "counter") && working.Exists(f => f.Kind == "stove" && hall.RoomOf(f) == r.Id && Near(f, p.KitchenWithin));
        var cook = kitchens.Find(Cooks); var try_ = cook ?? kitchens.FirstOrDefault();
        Need(2, $"Kitchen, {p.Comfortable.Kitchen} m²", cook is not null, try_ is null ? "" : hall.AreaOf(try_.Id) < p.Comfortable.Kitchen ? $"{hall.AreaOf(try_.Id)} m²" : !Has(try_, "stove") ? Closed("stove", r => r == try_.Id, "needs a stove") : !Has(try_, "counter") ? Closed("counter", r => r == try_.Id, "needs a counter") : !Laid(try_) ? Under(try_) : $"within {p.KitchenWithin:F0} m of the lounge", "nothing hot to eat");
        var quiets = hall.Rooms.Where(r => r.Kind == "quiet").ToList(); int Leads(HallRoom r) => hall.Fittings.Where(f => f.Def.Door).Select(f => f.Sides).Select(s => (a: hall[s.Item1.x, s.Item1.y], b: hall[s.Item2.x, s.Item2.y])).Where(s => s.a != s.b && (s.a == r.Id || s.b == r.Id)).Select(s => s.a == r.Id ? s.b : s.a).Distinct().Count();
        string? Short(HallRoom r) => Leads(r) == 0 ? "needs a door" : Leads(r) > 1 ? "people pass through it" : SeatsIn(r) < p.Premium.Guests ? $"{SeatsIn(r)} seats" : holds.GetValueOrDefault(r.Id) < p.Premium.Guests ? $"space for {holds.GetValueOrDefault(r.Id)}" : !Has(r, "concierge") ? Closed("concierge", i => i == r.Id, "needs a concierge") : !Has(r, "buffet") ? Closed("buffet", i => i == r.Id, "needs a buffet") : !Laid(r) ? Under(r) : null;
        Need(3, $"Quiet lounge for {p.Premium.Guests}", quiets.Exists(r => Short(r) is null), quiets.Select(Short).FirstOrDefault() ?? "", "nowhere quiet to wait");
        var own = hall.Rooms.Where(r => r.Kind == "private").ToList(); int fine = own.Count(r => hall.AreaOf(r.Id) >= p.Luxury.Area && Has(r, "table") && Laid(r)); string? Lacks(HallRoom r) => hall.AreaOf(r.Id) < p.Luxury.Area ? $"{hall.AreaOf(r.Id)} m²" : !hall.Fittings.Exists(f => f.Kind == "table" && hall.RoomOf(f) == r.Id) ? "needs a meeting set" : !Has(r, "table") ? "needs a door" : !Laid(r) ? Under(r) : null;
        Need(4, $"{p.Luxury.Rooms} private rooms, {p.Luxury.Area} m²", fine >= p.Luxury.Rooms, own.Select(Lacks).FirstOrDefault(s => s is not null) ?? (fine > 0 ? $"{fine}" : ""), "no private room for a meeting");
        Need(4, "Catering", cook is not null && Has(cook, "catering"), Closed("catering", _ => true, ""), "nothing prepared for the flight"); Need(4, "Covered car door", working.Exists(f => f.Kind == "car" && m.Outdoors(Outside(f)) && reach[Inner(f)] < 9999), Closed("car", _ => true, ""), "a long walk to the plane");
        int top = 0; while (top < ComfortPlan.Top && needs.TrueForAll(n => n.Level > top + 1 || n.Done)) top++;
        string? closed = entry is null ? $"Cars can't reach it. It needs a door within {p.RoadWithin:F0} m of a road{(loose ? " that leads to town" : "")}." : outer.Count < 2 ? "It needs a second outside door, toward the planes." : holds.Count == 0 ? "It needs a room with seats." : null;
        var spots = new Dictionary<int, int>(); foreach (int id_ in holds.Keys)
        {
            var at = working.Where(f => hall.RoomOf(f) == id_ && f.Def.Seats > 0).Select(f => f.Center).Aggregate(Vector2.Zero, (a, b) => a + b) / working.Count(f => hall.RoomOf(f) == id_ && f.Def.Seats > 0);
            spots[id_] = m.All.Where(i => m.RoomAt(i) == id_ && reach[i] < 9999).MinBy(i => Vector2.DistanceSquared(m.Mid(i), at));
        }
        int curb = -1; if (entry is not null) { var out_ = m.Far([Outside(entry)], false, true); curb = m.Tile(m.All.Where(i => !m.Inside(i) && roads.Contains(m.Tile(i))).MinBy(i => out_[i])); }
        return new(needs, top, holds, closed, spots, curb, working.Find(f => f.Kind == "car" && m.Outdoors(Outside(f)) && reach[Inner(f)] < 9999), m, [.. own.Where(r => holds.ContainsKey(r.Id) && Has(r, "table") && Laid(r) && hall.AreaOf(r.Id) >= p.Luxury.Spacious).Select(r => r.Id)], hall.Rooms.Where(r => holds.ContainsKey(r.Id)).ToDictionary(r => r.Id, SeatsIn));
    }
}
