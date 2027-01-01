using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>What a part of a terminal can be for. Giving a room its name costs nothing.</summary>
/// <param name="Floors">The floors it can do with. The first one is the usual. None means that any will do.</param>
/// <param name="Space">How many square metres each guest needs, if guests wait here.</param>
public sealed record RoomDef(string Id, string Name, string Help, List<string>? Floors = null, float Space = 0);

/// <summary>A kind of floor. Costs are for each square metre.</summary>
/// <param name="Look">How much each square metre adds to how pretty the terminal is.</param>
/// <param name="Clean">What cleaning costs for every guest who waits on it.</param>
public sealed record FloorDef(string Id, string Name, float Cost, float Hours, string Help, float Look = 0, float Clean = 0);

/// <summary>Something that stands in a terminal, or a door in one of its walls. Doors are the only ones without a square of their own.</summary>
/// <param name="In">The rooms it may stand in.</param>
/// <param name="Front">Guests or staff use it from the front, so a square there has to be reached.</param>
/// <param name="Staff">Who works there, if anyone. Closing it saves the wage.</param>
/// <param name="Places">Seats: metres right of its middle, metres back from it, and which way one faces, in quarter turns.</param>
/// <param name="Look">How much it adds to how pretty the terminal is.</param>
public sealed record FittingDef(string Id, string Name, int W, int H, int Cost, float Hours, string Help, float Wage = 0, float Upkeep = 0, bool Door = false, bool Outside = false, bool Front = false,
    string Staff = "", List<string>? In = null, List<float[]>? Places = null, int Look = 0)
{
    [JsonIgnore] public int Seats => Places?.Count ?? 0;
}

public sealed record BasicNeed(int Guests, int Kitchen = 0);
public sealed record RoomsNeed(int Rooms, int Area, int Spacious);

/// <summary>Every number about private terminals that players shape themselves, from data/terminal.json. All of them are guesses.</summary>
/// <param name="BuildingCost">For each square metre, with the outside walls and bare concrete. Inner walls are free and only take work.</param>
public sealed record HallPlan(int BuildingCost, float BuildingHours, float BuildingUpkeep, float WallHours, float RoadWithin, float ToiletWithin, float KitchenWithin, float LookEach, float LookMost, float SpaciousSpend,
    BasicNeed Basic, BasicNeed Comfortable, BasicNeed Premium, RoomsNeed Luxury, List<RoomDef> Rooms, List<FloorDef> Floors, List<FittingDef> Fittings)
{
    static readonly HallPlan plan = DataFile.Read<HallPlan>("terminal.json")[0];
    public static HallPlan Now => plan;
    public static RoomDef Room(string id) => plan.Rooms.Find(r => r.Id == id)!;
    /// <summary>Saves keep a floor as its place in the list, so new ones go at the end.</summary>
    public static int Floor(string id) => plan.Floors.FindIndex(f => f.Id == id);
    public static FittingDef Fitting(string id) => plan.Fittings.Find(f => f.Id == id)!;
}

/// <summary>A part of the terminal with walls round it. Without a name of its own it is a hallway.</summary>
public sealed record HallRoom(int Id, string Kind) { [JsonIgnore] public RoomDef Def => HallPlan.Room(Kind); }

/// <summary>
/// A piece of furniture, or a door. X and Y are its north-west square. Its front faces north at <see cref="Rot"/> 0, then east, south and west.
/// A door sits on the north side of its square at 0, and on the west side at 3.
/// </summary>
public sealed class Fitting
{
    public int Id, X, Y, Rot; public string Kind = "";
    /// <summary>Closed to save its wage, and whether someone has already worked there today.</summary>
    public bool Shut, Worked;
    [JsonIgnore] public FittingDef Def => HallPlan.Fitting(Kind);
    [JsonIgnore] public int W => Rot % 2 == 0 ? Def.W : Def.H;
    [JsonIgnore] public int H => Rot % 2 == 0 ? Def.H : Def.W;
    public bool Covers(int x, int y) => !Def.Door && x >= X && y >= Y && x < X + W && y < Y + H;
    public Fitting Copy() => (Fitting)MemberwiseClone();
    [JsonIgnore] public Vector2 Center => Hall.Corner(X, Y) + (Def.Door ? Rot == 0 ? new Vector2(0.5f, 0) : new Vector2(0, 0.5f) : new Vector2(W, H) / 2);
    /// <summary>The squares just before its front.</summary>
    public IEnumerable<(int x, int y)> Before()
    {
        for (int i = 0; i < (Rot % 2 == 0 ? W : H); i++) yield return Rot switch { 0 => (X + i, Y - 1), 1 => (X + W, Y + i), 2 => (X + i, Y + H), _ => (X - 1, Y + i) };
    }
    /// <summary>The squares on both sides of a door. The second is the one it belongs to.</summary>
    public ((int x, int y), (int x, int y)) Sides => Rot == 0 ? ((X, Y - 1), (X, Y)) : ((X - 1, Y), (X, Y));
    /// <summary>Where people sit, and which way they look.</summary>
    public IEnumerable<(Vector2 at, Vector2 face)> Places()
    {
        var f = Grounds.Dir(Rot); var r = new Vector2(-f.Y, f.X);
        foreach (var p in Def.Places ?? []) yield return (Center + r * p[0] - f * p[1], Grounds.Dir(Rot + (int)p[2] & 3));
    }
}

/// <summary>
/// The inside of a terminal, on squares of one metre that are counted from the corner of the airport's land. There is always a wall round the outside.
/// Inner walls stand between two squares. Every part that walls close off is a room with an id of its own, and doors are holes that still close a room off.
/// </summary>
public sealed class Hall
{
    /// <summary>Floor that was just added and isn't part of a room yet. Only there while the plan changes.</summary>
    const byte New = 255;
    public int X, Y, W, H, NextFitting = 1;
    /// <summary>Row by row: 0 outside, or the id of a room.</summary>
    public byte[] Squares = [];
    /// <summary>Row by row: 1 for an inner wall on the north side of a square, 2 on its west side, 3 for both.</summary>
    public byte[] Walls = [];
    /// <summary>Row by row: which floor lies there, as its place in the list of floors. 0 is bare concrete.</summary>
    public byte[] Floors = [];
    public List<HallRoom> Rooms = []; public List<Fitting> Fittings = [];

    public static Vector2 Corner(int x, int y) => new(Grounds.X0 + x, Grounds.Y0 + y);
    public static Vector2 Mid(int x, int y) => new(Grounds.X0 + x + 0.5f, Grounds.Y0 + y + 0.5f);
    public static (int x, int y) SquareOf(Vector2 p) => ((int)MathF.Floor(p.X - Grounds.X0), (int)MathF.Floor(p.Y - Grounds.Y0));

    public byte this[int x, int y] => x >= X && y >= Y && x < X + W && y < Y + H ? Squares[(y - Y) * W + x - X] : (byte)0;
    [JsonIgnore] public int Area => Squares.Count(s => s != 0);
    [JsonIgnore] public bool Empty => W == 0;
    public int AreaOf(int room) => Squares.Count(s => s == room);
    public HallRoom? Room(int id) => Rooms.Find(r => r.Id == id);
    public string KindAt(int x, int y) => this[x, y] is var r and > 0 ? Room(r)?.Kind ?? "hall" : "";
    public int FloorAt(int x, int y) => this[x, y] == 0 ? 0 : Floors[(y - Y) * W + x - X];
    public Fitting? At(int x, int y) => Fittings.Find(f => f.Covers(x, y));
    public Fitting? DoorAt(int x, int y, int side) => Fittings.Find(f => f.Def.Door && f.X == x && f.Y == y && f.Rot == side);
    /// <summary>Whether a wall stands on the north (0) or west (3) side of a square.</summary>
    public bool Wall(int x, int y, int side)
    {
        bool a = this[x, y] != 0, b = (side == 0 ? this[x, y - 1] : this[x - 1, y]) != 0; return a != b || a && (Walls[(y - Y) * W + x - X] & (side == 0 ? 1 : 2)) != 0;
    }
    /// <summary>Whether a wall stands between two squares side by side.</summary>
    public bool Between((int x, int y) a, (int x, int y) b) => Wall(Math.Max(a.x, b.x), Math.Max(a.y, b.y), a.x == b.x ? 0 : 3);
    /// <summary>The squares before a piece that no wall keeps from it.</summary>
    public IEnumerable<(int x, int y)> Before(Fitting f) => f.Before().Where(s => !Between(s, f.Rot switch { 0 => (s.x, s.y + 1), 1 => (s.x - 1, s.y), 2 => (s.x, s.y - 1), _ => (s.x + 1, s.y) }));
    /// <summary>Whether a door leads outside.</summary>
    public bool Outer(Fitting door) { var (a, b) = door.Sides; return this[a.x, a.y] == 0 || this[b.x, b.y] == 0; }
    public int RoomOf(Fitting f) => this[f.X, f.Y];

    public Hall Copy() { var h = (Hall)MemberwiseClone(); h.Squares = [.. Squares]; h.Walls = [.. Walls]; h.Floors = [.. Floors]; h.Rooms = [.. Rooms]; h.Fittings = [.. Fittings.Select(f => f.Copy())]; return h; }

    // ---- Changing it. Each of these gives the reason if it can't be done, and may then leave a half-changed plan, so try it on a copy. ----

    /// <summary>
    /// Adds a rectangle to the building. Started inside a room, it makes that room larger and carries its floor on. Started outside, the new part is closed off from what was there.
    /// </summary>
    public string? Build(int x0, int y0, int x1, int y1)
    {
        int l = Math.Min(x0, x1), t = Math.Min(y0, y1), w = Math.Abs(x1 - x0) + 1, h = Math.Abs(y1 - y0) + 1, from = this[x0, y0]; if (l < 0 || t < 0) return "Outside your land."; if (from == 0 && (w < 2 || h < 2)) return "At least 2 m wide.";
        byte floor = (byte)FloorAt(x0, y0); Reach(l, t, l + w, t + h); int n = 0; var fresh = new List<(int x, int y)>(); for (int y = t; y < t + h; y++) for (int x = l; x < l + w; x++) if (this[x, y] == 0) { int i = Index(x, y); Squares[i] = New; Floors[i] = floor; Walls[i] = 0; n++; fresh.Add((x, y)); }
        if (n == 0) return "Already built.";
        for (int y = t; y <= t + h; y++) for (int x = l; x <= l + w; x++) foreach (int side in (ReadOnlySpan<int>)[0, 3])
        {
            int a = this[x, y], b = side == 0 ? this[x, y - 1] : this[x - 1, y]; if (a == 0 || b == 0 || (a == New) == (b == New)) continue; int old = a == New ? b : a; Set(x, y, side, old != from);
        }
        if (Tidy() is { } no) return no; if (floor != 0) foreach (var (x, y) in fresh) if (this[x, y] != this[x0, y0]) Floors[Index(x, y)] = 0; return null;
    }
    int Index(int x, int y) => (y - Y) * W + x - X;
    void Set(int x, int y, int side, bool on) { int i = Index(x, y), bit = side == 0 ? 1 : 2; Walls[i] = (byte)(on ? Walls[i] | bit : Walls[i] & ~bit); }
    /// <summary>Whether both sides of this edge are inside the building, so that an inner wall can stand there.</summary>
    bool Between(int x, int y, int side) => this[x, y] != 0 && (side == 0 ? this[x, y - 1] : this[x - 1, y]) != 0;
    /// <summary>Puts up or takes down an inner wall. False if there can't be one, or nothing changes.</summary>
    bool Turn(int x, int y, int side, bool on) { if (this[x, y] == 0 || (side == 0 ? this[x, y - 1] : this[x - 1, y]) == 0 || Wall(x, y, side) == on) return false; Set(x, y, side, on); return true; }

    /// <summary>Puts up a straight wall between two corners of squares. What is outside the building is left out.</summary>
    public string? Line(int x0, int y0, int x1, int y1)
    {
        bool any = false; bool flat = Math.Abs(x1 - x0) >= Math.Abs(y1 - y0); int n = 0; if (flat) for (int x = Math.Min(x0, x1); x < Math.Max(x0, x1); x++) { any |= Between(x, y0, 0); n += Turn(x, y0, 0, true) ? 1 : 0; } else for (int y = Math.Min(y0, y1); y < Math.Max(y0, y1); y++) { any |= Between(x0, y, 3); n += Turn(x0, y, 3, true) ? 1 : 0; }
        return n > 0 ? Tidy() : any ? "There is a wall already." : "Walls go inside the building.";
    }
    /// <summary>Puts walls round a rectangle of squares.</summary>
    public string? Box(int x0, int y0, int x1, int y1)
    {
        int l = Math.Min(x0, x1), t = Math.Min(y0, y1), r = Math.Max(x0, x1) + 1, b = Math.Max(y0, y1) + 1, n = 0; bool any = Enumerable.Range(l, r - l).Any(x => Between(x, t, 0) || Between(x, b, 0)) || Enumerable.Range(t, b - t).Any(y => Between(l, y, 3) || Between(r, y, 3)); for (int x = l; x < r; x++) n += (Turn(x, t, 0, true) ? 1 : 0) + (Turn(x, b, 0, true) ? 1 : 0); for (int y = t; y < b; y++) n += (Turn(l, y, 3, true) ? 1 : 0) + (Turn(r, y, 3, true) ? 1 : 0);
        return n > 0 ? Tidy() : any ? "There is a wall already." : "Walls go inside the building.";
    }
    /// <summary>Takes down the inner walls in and on a rectangle between two corners of squares, or on a line.</summary>
    public string? Clear(int x0, int y0, int x1, int y1)
    {
        int l = Math.Min(x0, x1), t = Math.Min(y0, y1), r = Math.Max(x0, x1), b = Math.Max(y0, y1), n = 0; for (int y = t; y <= b; y++) for (int x = l; x <= r; x++) n += (x < r && Turn(x, y, 0, false) ? 1 : 0) + (y < b && Turn(x, y, 3, false) ? 1 : 0);
        return n > 0 ? Tidy() : "No inner wall here.";
    }
    /// <summary>The straight piece of inner wall that this edge is part of, up to where another wall meets it, or null. Given as two corners.</summary>
    public (int x0, int y0, int x1, int y1)? Run(int x, int y, int side)
    {
        bool In(int a, int b) => this[a, b] != 0 && Inner(a, b, side); if (!In(x, y)) return null; bool flat = side == 0; int lo = flat ? x : y, hi = lo + 1;
        bool Crossed(int at) => flat ? Wall(at, y, 3) || Wall(at, y - 1, 3) : Wall(x, at, 0) || Wall(x - 1, at, 0);
        while (!Crossed(lo) && In(flat ? lo - 1 : x, flat ? y : lo - 1)) lo--; while (!Crossed(hi) && In(flat ? hi : x, flat ? y : hi)) hi++; return flat ? (lo, y, hi, y) : (x, lo, x, hi);
    }
    /// <summary>Says what the room round this square is for. Furniture that doesn't belong in it goes.</summary>
    public string? Name(string kind, int x, int y)
    {
        int id = this[x, y], i = Rooms.FindIndex(r => r.Id == id); if (id == 0 || i < 0) return "Click inside the terminal."; if (Rooms[i].Kind == kind) return $"Already a {HallPlan.Room(kind).Name.ToLowerInvariant()}."; Rooms[i] = new(id, kind); return Tidy();
    }
    /// <summary>Lays a floor on every square of a rectangle that is inside.</summary>
    public string? Lay(string floor, int x0, int y0, int x1, int y1)
    {
        bool any = false, changed = false; byte f = (byte)HallPlan.Floor(floor); for (int y = Math.Min(y0, y1); y <= Math.Max(y0, y1); y++) for (int x = Math.Min(x0, x1); x <= Math.Max(x0, x1); x++) if (this[x, y] != 0) { any = true; int i = Index(x, y); changed |= Floors[i] != f; Floors[i] = f; }
        return changed ? null : any ? "Already laid." : "Must be inside the terminal.";
    }
    /// <summary>Lays a floor in the whole room round this square.</summary>
    public string? LayRoom(string floor, int x, int y)
    {
        int id = this[x, y]; if (id == 0) return "Must be inside the terminal."; byte f = (byte)HallPlan.Floor(floor); bool changed = false; for (int i = 0; i < Squares.Length; i++) if (Squares[i] == id) { changed |= Floors[i] != f; Floors[i] = f; }
        return changed ? null : "Already laid.";
    }
    /// <summary>All of it at once: a rectangle with walls round it, a name and its usual floor. For ready-made designs.</summary>
    public string? Paint(string kind, int x0, int y0, int x1, int y1)
    {
        if (x1 < x0) (x0, x1) = (x1, x0); if (y1 < y0) (y0, y1) = (y1, y0); bool full = true; for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) full &= this[x, y] != 0;
        if (!full) { int was = this[x0, y0]; if (was != 0) Box(x0, y0, x1, y1); if (Build(x0, y0, x1, y1) is { } no) return no; } Box(x0, y0, x1, y1);
        if (x1 > x0 && y1 > y0) Clear(x0 + 1, y0 + 1, x1, y1); for (int x = x0 + 1; x <= x1; x++) Turn(x, y0, 3, false); for (int y = y0 + 1; y <= y1; y++) Turn(x0, y, 0, false); if (Tidy() is { } cut) return cut;
        if (KindAt(x0, y0) != kind && Name(kind, x0, y0) is { } bad) return bad; Lay(HallPlan.Room(kind).Floors?[0] ?? "tile", x0, y0, x1, y1); return null;
    }
    /// <summary>A stretch that was drawn one metre beside the building, made one metre larger so that it joins. Any other stretch stays as it is.</summary>
    public (int x0, int y0, int x1, int y1) Snug(int x0, int y0, int x1, int y1)
    {
        if (Empty || Joins(x0, y0, x1, y1)) return (x0, y0, x1, y1); int w = x1 < x0 ? -1 : 1, h = y1 < y0 ? -1 : 1;
        foreach (var o in new[] { (x0 - w, y0, x1, y1), (x0, y0, x1 + w, y1), (x0, y0 - h, x1, y1), (x0, y0, x1, y1 + h) }) if (Joins(o.Item1, o.Item2, o.Item3, o.Item4)) return o;
        return (x0, y0, x1, y1);
    }
    /// <summary>Whether this stretch lies on the building or right beside it.</summary>
    bool Joins(int x0, int y0, int x1, int y1)
    {
        int l = Math.Min(x0, x1), r = Math.Max(x0, x1), t = Math.Min(y0, y1), b = Math.Max(y0, y1);
        for (int y = Math.Max(Y, t - 1); y <= Math.Min(Y + H - 1, b + 1); y++) for (int x = Math.Max(X, l - 1); x <= Math.Min(X + W - 1, r + 1); x++) if (this[x, y] != 0 && (x >= l && x <= r || y >= t && y <= b)) return true;
        return false;
    }
    int NewRoom(string kind) { for (int id = 1; id < 250; id++) if (Room(id) is null) { Rooms.Add(new(id, kind)); return id; } return 0; }

    /// <summary>Takes floor away, and everything on it.</summary>
    public string? Erase(int x0, int y0, int x1, int y1)
    {
        bool any = false; for (int y = Math.Max(Y, Math.Min(y0, y1)); y <= Math.Min(Y + H - 1, Math.Max(y0, y1)); y++) for (int x = Math.Max(X, Math.Min(x0, x1)); x <= Math.Min(X + W - 1, Math.Max(x0, x1)); x++) { any |= this[x, y] != 0; Squares[(y - Y) * W + x - X] = 0; }
        return any ? Tidy() : "There is nothing here.";
    }

    public string? CantPut(string kind, int x, int y, int rot, int ignore = 0)
    {
        var f = new Fitting { Kind = kind, X = x, Y = y, Rot = rot }; var d = f.Def; string a = d.Name[0] is 'A' ? "an" : "a";
        if (d.Door)
        {
            if (!Wall(x, y, rot)) return "Doors go in a wall."; if (Fittings.Exists(o => o.Id != ignore && o.Def.Door && o.X == x && o.Y == y && o.Rot == rot)) return "There is a door here.";
            if (d.Outside && !Outer(f)) return "Needs an outside wall."; var (p, q) = f.Sides; return (At(p.x, p.y) ?? At(q.x, q.y)) is { } by ? $"Blocked by the {by.Def.Name.ToLowerInvariant()}." : null;
        }
        int room = this[x, y]; if (room == 0) return "Must be inside the terminal."; if (d.In is { } where && !where.Contains(KindAt(x, y))) return $"{(KindAt(x, y) == "hall" ? "Name the room first" : "Needs another room")}: {string.Join(" or ", where.Take(2).Select(k => HallPlan.Room(k).Name.ToLowerInvariant()))}.";
        for (int j = y; j < y + f.H; j++) for (int i = x; i < x + f.W; i++)
        {
            if (this[i, j] == 0) return "Must be inside the terminal."; if (this[i, j] != room || i > x && Wall(i, j, 3) || j > y && Wall(i, j, 0)) return "Blocked by a wall."; if (Fittings.Find(o => o.Id != ignore && o.Covers(i, j)) is { } o) return $"Blocked by the {o.Def.Name.ToLowerInvariant()}.";
            if (Fittings.Exists(o => o.Def.Door && (o.Sides.Item1 == (i, j) || o.Sides.Item2 == (i, j)))) return "It would block a door.";
        }
        if (d.Front && !Before(f).Any(s => this[s.x, s.y] == room)) return "The front is blocked. R rotates it.";
        return null;
    }
    public string? Put(string kind, int x, int y, int rot) { if (CantPut(kind, x, y, rot) is { } no) return no; Fittings.Add(new() { Id = NextFitting++, Kind = kind, X = x, Y = y, Rot = rot }); return null; }
    public string? PutAgain(Fitting f, int x, int y, int rot) { if (CantPut(f.Kind, x, y, rot, f.Id) is { } no) return no; f = Fittings.Find(o => o.Id == f.Id)!; (f.X, f.Y, f.Rot) = (x, y, rot); return null; }
    public string? Take(int id) => Fittings.RemoveAll(f => f.Id == id) > 0 ? null : "There is nothing here.";

    /// <summary>Makes sure that the box of squares holds this area.</summary>
    void Reach(int l, int t, int r, int b)
    {
        if (W > 0) { l = Math.Min(l, X); t = Math.Min(t, Y); r = Math.Max(r, X + W); b = Math.Max(b, Y + H); }
        if ((l, t, r - l, b - t) != (X, Y, W, H)) Frame(l, t, r - l, b - t);
    }
    /// <summary>The same squares in another box. What is outside of it is gone.</summary>
    void Frame(int l, int t, int w, int h)
    {
        byte[] Moved(byte[] old) { var s = new byte[w * h]; for (int y = Math.Max(t, Y); y < Math.Min(t + h, Y + H); y++) for (int x = Math.Max(l, X); x < Math.Min(l + w, X + W); x++) s[(y - t) * w + x - l] = old[(y - Y) * W + x - X]; return s; }
        (Squares, Walls, Floors) = (Moved(Squares), Moved(Walls), Moved(Floors)); (X, Y, W, H) = (l, t, w, h);
    }
    /// <summary>All squares that one gets to from this one without going through a wall, or all that hang together with walls and all.</summary>
    List<int> Patch(int from, bool any = false)
    {
        var list = new List<int> { from }; var seen = new bool[Squares.Length]; seen[from] = true;
        for (int n = 0; n < list.Count; n++) { int i = list[n], x = i % W, y = i / W; To(x > 0, i - 1, i, 2); To(x < W - 1, i + 1, i + 1, 2); To(y > 0, i - W, i, 1); To(y < H - 1, i + W, i + W, 1); }
        return list;
        void To(bool on, int i, int wall, int bit) { if (!on || seen[i] || Squares[i] == 0 || !any && (Walls[wall] & bit) != 0) return; seen[i] = true; list.Add(i); }
    }

    /// <summary>
    /// After a change of shape: finds the rooms again. A room that was cut in two becomes two of its kind. Where rooms have become one, the largest that has
    /// a name keeps it. Doors without a wall and furniture without a place go.
    /// </summary>
    string? Tidy()
    {
        int first = Array.FindIndex(Squares, s => s != 0); if (first < 0) { (X, Y, W, H, Squares, Walls, Floors) = (0, 0, 0, 0, [], [], []); Rooms.Clear(); Fittings.Clear(); return null; }
        if (Patch(first, true).Count < Area) return "The terminal must stay in one piece.";
        for (int i = 0; i < Squares.Length; i++) { if (Squares[i] == 0) { Walls[i] = Floors[i] = 0; continue; } if (i < W || Squares[i - W] == 0) Walls[i] &= 2; if (i % W == 0 || Squares[i - 1] == 0) Walls[i] &= 1; }
        var parts = new List<List<int>>(); var done = new bool[Squares.Length]; for (int i = 0; i < Squares.Length; i++) if (Squares[i] != 0 && !done[i]) { var part = Patch(i); foreach (int k in part) done[k] = true; parts.Add(part); }
        var kept = new HashSet<int>(); var made = new byte[Squares.Length];
        foreach (var part in parts.OrderByDescending(p => p.Count))
        {
            int best = part.Select(i => (int)Squares[i]).Where(i => i != New && Room(i) is not null).GroupBy(i => i).OrderBy(g => Room(g.Key)!.Kind == "hall").ThenByDescending(g => g.Count()).FirstOrDefault()?.Key ?? 0, id = best;
            if (id == 0 || kept.Contains(id)) id = NewRoom(Room(best)?.Kind ?? "hall"); if (id == 0) return "There are too many rooms."; kept.Add(id); foreach (int i in part) made[i] = (byte)id;
        }
        Squares = made; Rooms.RemoveAll(r => !kept.Contains(r.Id));
        int l = W, t = H, r = 0, b = 0; for (int i = 0; i < Squares.Length; i++) if (Squares[i] != 0) { l = Math.Min(l, i % W); r = Math.Max(r, i % W + 1); t = Math.Min(t, i / W); b = Math.Max(b, i / W + 1); }
        if ((l, t, r, b) != (0, 0, W, H)) Frame(X + l, Y + t, r - l, b - t);
        // Each piece has to fit where it is, as if it were placed again. Doors go first, since furniture makes way for them.
        var all = Fittings.OrderByDescending(f => f.Def.Door).ToList(); Fittings = []; foreach (var f in all) if (CantPut(f.Kind, f.X, f.Y, f.Rot) is null) Fittings.Add(f);
        Fittings.Sort((a, c) => a.Id.CompareTo(c.Id)); return null;
    }

    /// <summary>Saves from the first version with drawn terminals stored no walls: there was one wherever two rooms met. Each room also gets its usual floor.</summary>
    public void Modernize()
    {
        if (Empty || Walls.Length == Squares.Length) return; Walls = new byte[Squares.Length]; Floors = new byte[Squares.Length];
        for (int y = Y; y < Y + H; y++) for (int x = X; x < X + W; x++)
        {
            int id = this[x, y]; if (id == 0) continue; if (this[x, y - 1] is not 0 and var n && n != id) Set(x, y, 0, true); if (this[x - 1, y] is not 0 and var w && w != id) Set(x, y, 3, true);
            Floors[Index(x, y)] = (byte)HallPlan.Floor(HallPlan.Room(KindAt(x, y)).Floors?[0] ?? "tile");
        }
        foreach (var f in Fittings) if (!f.Def.Door && KindAt(f.X, f.Y) == "quiet") f.Kind = f.Kind switch { "desk" => "concierge", "drinks" => "buffet", var k => k };
        Tidy();
    }

    public void Shift(int dx, int dy) { X += dx; Y += dy; foreach (var f in Fittings) { f.X += dx; f.Y += dy; } }
    /// <summary>The same terminal a quarter turn clockwise, with its north-west corner where it was.</summary>
    public Hall Turned()
    {
        var h = Copy(); (h.W, h.H) = (H, W); h.Walls = new byte[Walls.Length];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            int i = y * W + x, to = x * H + H - 1 - y; h.Squares[to] = Squares[i]; h.Floors[to] = Floors[i]; if ((Walls[i] & 2) != 0) h.Walls[to] |= 1; if ((Walls[i] & 1) != 0) h.Walls[to + 1] |= 2;
        }
        foreach (var f in h.Fittings)
        {
            int x = f.X - X, y = f.Y - Y;
            if (f.Def.Door) (f.X, f.Y, f.Rot) = f.Rot == 0 ? (X + H - y, Y + x, 3) : (X + H - 1 - y, Y + x, 0); else (f.X, f.Y, f.Rot) = (X + H - y - f.H, Y + x, f.Rot + 1 & 3);
        }
        return h;
    }

    // ---- What it costs ----

    /// <summary>What it costs to turn one plan into another, how many builder hours that takes, and what comes back for what is taken out.</summary>
    public static (int cost, float hours, float back) Change(Hall? was, Hall now)
    {
        var p = HallPlan.Now; float cost = 0, hours = 0, back = 0; was ??= new(); int l = Math.Min(now.X, was.Empty ? now.X : was.X), t = Math.Min(now.Y, was.Empty ? now.Y : was.Y), r = Math.Max(now.X + now.W, was.X + was.W), b = Math.Max(now.Y + now.H, was.Y + was.H);
        for (int y = t; y < b; y++) for (int x = l; x < r; x++)
        {
            string a = was.KindAt(x, y), c = now.KindAt(x, y); int f = was.FloorAt(x, y), g = now.FloorAt(x, y); if (a.Length == 0 && c.Length == 0) continue;
            if (a.Length == 0) { cost += p.BuildingCost; hours += p.BuildingHours; } else if (c.Length == 0) { back += p.BuildingCost * FieldTuning.SellShare; hours += p.BuildingHours / 4; } else if (a != c) hours += p.BuildingHours / 16;
            if (f != g) { cost += p.Floors[g].Cost; back += p.Floors[f].Cost * FieldTuning.SellShare; hours += p.Floors[g].Hours; }
            // Inner walls are free and only take work.
            foreach (int side in (ReadOnlySpan<int>)[0, 3]) if (c.Length > 0 && now.Inner(x, y, side) != (a.Length > 0 && was.Inner(x, y, side))) hours += p.WallHours;
        }
        foreach (var f in now.Fittings) { if (was.Fittings.Find(o => o.Id == f.Id && o.Kind == f.Kind) is not { } old) { cost += f.Def.Cost; hours += f.Def.Hours; } else if ((old.X, old.Y, old.Rot) != (f.X, f.Y, f.Rot)) hours += f.Def.Hours / 2; }
        foreach (var f in was.Fittings) if (!now.Fittings.Exists(o => o.Id == f.Id && o.Kind == f.Kind)) { back += f.Def.Cost * FieldTuning.SellShare; hours += f.Def.Hours / 4; }
        return ((int)MathF.Round(cost), hours, MathF.Round(back));
    }
    /// <summary>Whether an inner wall stands on this side of a square.</summary>
    bool Inner(int x, int y, int side) => (Walls[Index(x, y)] & (side == 0 ? 1 : 2)) != 0;
    [JsonIgnore] public int Cost => Change(null, this).cost;
    [JsonIgnore] public float Hours => Change(null, this).hours;
    [JsonIgnore] public float Upkeep => Area * HallPlan.Now.BuildingUpkeep + Fittings.Sum(f => f.Def.Upkeep);
    /// <summary>How pretty it is, from plants and floors.</summary>
    [JsonIgnore] public float Look => Fittings.Sum(f => f.Def.Look) + Floors.Sum(f => HallPlan.Now.Floors[f].Look);
    [JsonIgnore] public float Wages => Fittings.Where(f => !f.Shut || f.Worked).Sum(f => f.Def.Wage);
}
