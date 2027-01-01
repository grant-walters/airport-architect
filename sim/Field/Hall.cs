using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>What a part of a terminal can be for. Costs are for each square metre, on top of the plain floor.</summary>
public sealed record RoomDef(string Id, string Name, float Cost, float Hours, string Help);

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

public sealed record BasicNeed(int Area, int Seats, int Kitchen = 0);
public sealed record RoomsNeed(int Rooms, int Area);

/// <summary>Every number about private terminals that players shape themselves, from data/terminal.json. All of them are guesses.</summary>
public sealed record HallPlan(int FloorCost, float FloorHours, float FloorUpkeep, float RoadWithin, float ToiletWithin, float KitchenWithin, float SpacePerGuest, float LookEach, float LookMost,
    BasicNeed Basic, BasicNeed Comfortable, BasicNeed Premium, RoomsNeed Luxury, List<RoomDef> Rooms, List<FittingDef> Fittings)
{
    static readonly HallPlan plan = DataFile.Read<HallPlan>("terminal.json")[0];
    public static HallPlan Now => plan;
    public static RoomDef Room(string id) => plan.Rooms.Find(r => r.Id == id)!;
    public static FittingDef Fitting(string id) => plan.Fittings.Find(f => f.Id == id)!;
}

/// <summary>A part of the terminal with walls round it.</summary>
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
/// The inside of a terminal, on squares of one metre that are counted from the corner of the airport's land. Every square belongs to a room or is plain
/// floor. Walls are never stored: there is one wherever two different rooms meet, and all the way round the outside. Doors are the holes in them.
/// </summary>
public sealed class Hall
{
    public const byte Open = 1;
    public int X, Y, W, H, NextFitting = 1;
    /// <summary>Row by row: 0 outside, 1 plain floor, or the id of a room.</summary>
    public byte[] Squares = [];
    public List<HallRoom> Rooms = []; public List<Fitting> Fittings = [];

    public static Vector2 Corner(int x, int y) => new(Grounds.X0 + x, Grounds.Y0 + y);
    public static Vector2 Mid(int x, int y) => new(Grounds.X0 + x + 0.5f, Grounds.Y0 + y + 0.5f);
    public static (int x, int y) SquareOf(Vector2 p) => ((int)MathF.Floor(p.X - Grounds.X0), (int)MathF.Floor(p.Y - Grounds.Y0));

    public byte this[int x, int y] => x >= X && y >= Y && x < X + W && y < Y + H ? Squares[(y - Y) * W + x - X] : (byte)0;
    [JsonIgnore] public int Area => Squares.Count(s => s != 0);
    [JsonIgnore] public bool Empty => W == 0;
    public int AreaOf(int room) => Squares.Count(s => s == room);
    public HallRoom? Room(int id) => Rooms.Find(r => r.Id == id);
    public string KindAt(int x, int y) => this[x, y] switch { 0 => "", Open => "hall", var r => Room(r)!.Kind };
    public Fitting? At(int x, int y) => Fittings.Find(f => f.Covers(x, y));
    public Fitting? DoorAt(int x, int y, int side) => Fittings.Find(f => f.Def.Door && f.X == x && f.Y == y && f.Rot == side);
    /// <summary>Whether a wall stands on the north (0) or west (3) side of a square.</summary>
    public bool Wall(int x, int y, int side) => this[x, y] != (side == 0 ? this[x, y - 1] : this[x - 1, y]);
    /// <summary>Whether a door leads outside.</summary>
    public bool Outer(Fitting door) { var (a, b) = door.Sides; return this[a.x, a.y] == 0 || this[b.x, b.y] == 0; }
    public int RoomOf(Fitting f) => this[f.X, f.Y];

    public Hall Copy() { var h = (Hall)MemberwiseClone(); h.Squares = [.. Squares]; h.Rooms = [.. Rooms]; h.Fittings = [.. Fittings.Select(f => f.Copy())]; return h; }

    // ---- Changing it. Each of these gives the reason if it can't be done, and may then leave a half-changed plan, so try it on a copy. ----

    /// <summary>
    /// Makes a rectangle into a room, and builds floor where there was none. Started inside a room of the same kind, it makes that room larger.
    /// </summary>
    public string? Paint(string kind, int x0, int y0, int x1, int y1)
    {
        int l = Math.Min(x0, x1), t = Math.Min(y0, y1), w = Math.Abs(x1 - x0) + 1, h = Math.Abs(y1 - y0) + 1; byte id = Open; if (l < 0 || t < 0) return "Outside your land.";
        if (kind != "hall")
        {
            if (this[x0, y0] > Open && Room(this[x0, y0])!.Kind == kind) id = this[x0, y0];
            else if (w == 1 && h == 1) return this[x0, y0] == Open ? Fill(kind, x0, y0) : "Drag to make a room.";
            else if (w < 2 || h < 2) return "A room is at least 2 metres wide.";
            else if (NewRoom(kind) is var made && made > 0) id = (byte)made; else return "There are too many rooms.";
        }
        Reach(l, t, l + w, t + h); for (int y = t; y < t + h; y++) for (int x = l; x < l + w; x++) Squares[(y - Y) * W + x - X] = id;
        return Tidy();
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
    /// <summary>Makes a whole stretch of plain floor into a room.</summary>
    string? Fill(string kind, int x, int y) { int id = NewRoom(kind); if (id == 0) return "There are too many rooms."; foreach (int i in Patch((y - Y) * W + x - X)) Squares[i] = (byte)id; return Tidy(); }
    int NewRoom(string kind) { for (int id = Open + 1; id < 250; id++) if (Room(id) is null) { Rooms.Add(new(id, kind)); return id; } return 0; }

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
        int room = this[x, y]; if (room == 0) return "Must be inside the terminal."; if (d.In is { } where && !where.Contains(KindAt(x, y))) return $"Needs a {string.Join(" or ", where.Take(2).Select(k => HallPlan.Room(k).Name.ToLowerInvariant()))}.";
        for (int j = y; j < y + f.H; j++) for (int i = x; i < x + f.W; i++)
        {
            if (this[i, j] == 0) return "Must be inside the terminal."; if (this[i, j] != room) return "Blocked by a wall."; if (Fittings.Find(o => o.Id != ignore && o.Covers(i, j)) is { } o) return $"Blocked by the {o.Def.Name.ToLowerInvariant()}.";
            if (Fittings.Exists(o => o.Def.Door && (o.Sides.Item1 == (i, j) || o.Sides.Item2 == (i, j)))) return "It would block a door.";
        }
        if (d.Front && !f.Before().Any(s => this[s.x, s.y] == room)) return "The front is blocked. R rotates it.";
        return null;
    }
    public string? Put(string kind, int x, int y, int rot) { if (CantPut(kind, x, y, rot) is { } no) return no; Fittings.Add(new() { Id = NextFitting++, Kind = kind, X = x, Y = y, Rot = rot }); return null; }
    public string? PutAgain(Fitting f, int x, int y, int rot) { if (CantPut(f.Kind, x, y, rot, f.Id) is { } no) return no; f = Fittings.Find(o => o.Id == f.Id)!; (f.X, f.Y, f.Rot) = (x, y, rot); return null; }
    public string? Take(int id) => Fittings.RemoveAll(f => f.Id == id) > 0 ? null : "There is nothing here.";

    /// <summary>Makes sure that the box of squares holds this area.</summary>
    void Reach(int l, int t, int r, int b)
    {
        if (W > 0) { l = Math.Min(l, X); t = Math.Min(t, Y); r = Math.Max(r, X + W); b = Math.Max(b, Y + H); }
        if ((l, t, r - l, b - t) == (X, Y, W, H)) return; var s = new byte[(r - l) * (b - t)]; for (int y = Y; y < Y + H; y++) for (int x = X; x < X + W; x++) s[(y - t) * (r - l) + x - l] = this[x, y];
        (X, Y, W, H, Squares) = (l, t, r - l, b - t, s);
    }
    /// <summary>All squares of the same room or floor that hang together with this one.</summary>
    List<int> Patch(int from, bool any = false)
    {
        var list = new List<int> { from }; var seen = new bool[Squares.Length]; seen[from] = true; byte id = Squares[from];
        for (int n = 0; n < list.Count; n++) { int x = list[n] % W, y = list[n] / W; To(x > 0, list[n] - 1); To(x < W - 1, list[n] + 1); To(y > 0, list[n] - W); To(y < H - 1, list[n] + W); }
        return list;
        void To(bool on, int i) { if (!on || seen[i] || (any ? Squares[i] == 0 : Squares[i] != id)) return; seen[i] = true; list.Add(i); }
    }

    /// <summary>After a change of shape: rooms cut in two become two rooms, and doors without a wall and furniture without a floor go.</summary>
    string? Tidy()
    {
        int first = Array.FindIndex(Squares, s => s != 0); if (first < 0) { (X, Y, W, H, Squares) = (0, 0, 0, 0, []); Rooms.Clear(); Fittings.Clear(); return null; }
        if (Patch(first, true).Count < Area) return "The terminal must stay in one piece.";
        var kept = new HashSet<int>(); var done = new bool[Squares.Length];
        for (int i = 0; i < Squares.Length; i++)
        {
            if (Squares[i] <= Open || done[i]) continue; var patch = Patch(i); int id = Squares[i]; if (!kept.Add(id)) { id = NewRoom(Room(id)!.Kind); if (id == 0) return "There are too many rooms."; kept.Add(id); }
            foreach (int k in patch) { done[k] = true; Squares[k] = (byte)id; }
        }
        Rooms.RemoveAll(r => !kept.Contains(r.Id));
        int l = W, t = H, r = 0, b = 0; for (int i = 0; i < Squares.Length; i++) if (Squares[i] != 0) { l = Math.Min(l, i % W); r = Math.Max(r, i % W + 1); t = Math.Min(t, i / W); b = Math.Max(b, i / W + 1); }
        if ((l, t, r, b) != (0, 0, W, H)) { var s = new byte[(r - l) * (b - t)]; for (int y = t; y < b; y++) Array.Copy(Squares, y * W + l, s, (y - t) * (r - l), r - l); (X, Y, W, H, Squares) = (X + l, Y + t, r - l, b - t, s); }
        // Each piece has to fit where it is, as if it were placed again. Doors go first, since furniture makes way for them.
        var all = Fittings.OrderByDescending(f => f.Def.Door).ToList(); Fittings = []; foreach (var f in all) if (CantPut(f.Kind, f.X, f.Y, f.Rot) is null) Fittings.Add(f);
        Fittings.Sort((a, c) => a.Id.CompareTo(c.Id)); return null;
    }

    public void Shift(int dx, int dy) { X += dx; Y += dy; foreach (var f in Fittings) { f.X += dx; f.Y += dy; } }
    /// <summary>The same terminal a quarter turn clockwise, with its north-west corner where it was.</summary>
    public Hall Turned()
    {
        var h = Copy(); (h.W, h.H) = (H, W); for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) h.Squares[x * H + H - 1 - y] = Squares[y * W + x];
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
            string a = was.KindAt(x, y), c = now.KindAt(x, y); if (a == c) continue;
            if (a.Length == 0) { cost += p.FloorCost; hours += p.FloorHours; } if (c.Length == 0) { back += p.FloorCost * FieldTuning.SellShare; hours += p.FloorHours / 4; continue; }
            var d = HallPlan.Room(c); cost += d.Cost; hours += a.Length == 0 ? d.Hours : MathF.Max(d.Hours, p.FloorHours / 4);
        }
        // Walls between rooms that both plans have take some work to put up or pull down. New floor comes with its walls.
        if (!was.Empty) for (int y = t; y < b; y++) for (int x = l; x < r; x++) foreach (int side in (ReadOnlySpan<int>)[0, 3])
            if (now.Wall(x, y, side) != was.Wall(x, y, side) && was[x, y] != 0 && now[x, y] != 0 && (side == 0 ? was[x, y - 1] != 0 && now[x, y - 1] != 0 : was[x - 1, y] != 0 && now[x - 1, y] != 0)) hours += p.FloorHours / 2;
        foreach (var f in now.Fittings) { if (was.Fittings.Find(o => o.Id == f.Id && o.Kind == f.Kind) is not { } old) { cost += f.Def.Cost; hours += f.Def.Hours; } else if ((old.X, old.Y, old.Rot) != (f.X, f.Y, f.Rot)) hours += f.Def.Hours / 2; }
        foreach (var f in was.Fittings) if (!now.Fittings.Exists(o => o.Id == f.Id && o.Kind == f.Kind)) { back += f.Def.Cost * FieldTuning.SellShare; hours += f.Def.Hours / 4; }
        return ((int)MathF.Round(cost), hours, MathF.Round(back));
    }
    [JsonIgnore] public int Cost => Change(null, this).cost;
    [JsonIgnore] public float Hours => Change(null, this).hours;
    [JsonIgnore] public float Upkeep => Area * HallPlan.Now.FloorUpkeep + Fittings.Sum(f => f.Def.Upkeep);
    [JsonIgnore] public float Wages => Fittings.Where(f => !f.Shut || f.Worked).Sum(f => f.Def.Wage);
}
