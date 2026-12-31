using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>What covers one 9 metre tile. Runways are <see cref="Strip"/>s and not in here.</summary>
public enum Cover : byte { Grass, DirtTaxiway, Taxiway, Road }

public enum ThingKind { TieDown, Hangar, Pump, CarPark, Bench, Shed, JetStand, LargeStand, JetHangar, Terminal, FuelDepot }

/// <summary>What a kind of building costs and needs. The list lives in data/field-things.json.</summary>
/// <param name="Hours">Builder hours: two builders finish in half this many hours.</param>
/// <param name="Crew">Most builders who can work on it at once.</param>
/// <param name="Needs">What must touch its open side: "taxiway", "road" or nothing.</param>
/// <param name="Stage">The stage in which it can first be built.</param>
public sealed record ThingDef(ThingKind Kind, string Name, int W, int H, int Cost, float Hours, int Crew, float Upkeep, string Needs, string Help, int Stage = 1)
{
    static readonly Dictionary<ThingKind, ThingDef> all = DataFile.Read<ThingDef>("field-things.json").ToDictionary(d => d.Kind);
    public static ThingDef Get(ThingKind k) => all[k];
    public static IEnumerable<ThingDef> All => all.Values;
}

/// <summary>How a plane behaves and pays at a small airfield. The list lives in data/field-planes.json.</summary>
/// <param name="Speed">Speed at which it lands and lifts off, in metres a second.</param>
/// <param name="Wind">The strongest wind it lands and takes off in, in knots.</param>
/// <param name="Local">Share of local pilots who own one.</param>
/// <param name="Size">0 for small planes, 1 and 2 for private planes that need a jet stand or a large one.</param>
/// <param name="Expects">The comfort its guests expect, from 0 to 4.</param>
/// <param name="Calls">Its share of private flights, once it comes.</param>
/// <param name="Tank">How much of a fuel truck's tank it takes.</param>
public sealed record FieldPlane(string Id, float Speed, bool Paved, float LandingFee, float FuelProfit, float FuelMinutes, float Local, float Visitor,
    int Size = 0, int Expects = 0, float Calls = 0, float Night = 0, float Rent = 0, float Tank = 0, bool Jet = false, float Wind = 99)
{
    static readonly List<FieldPlane> all = DataFile.Read<FieldPlane>("field-planes.json");
    public static IReadOnlyList<FieldPlane> All => all;
    public static FieldPlane Get(string id) => all.Find(p => p.Id == id)!;
    [JsonIgnore] public AircraftType Type => AircraftType.Get(Id);

    /// <summary>Runway sections used up from touchdown to walking pace.</summary>
    public int RollSections(bool paved) => (int)MathF.Ceiling(Speed * Speed / (2 * (paved ? FieldTuning.PavedBrake : FieldTuning.DirtBrake)) / Grounds.Cell);
    public int TakeoffSections(bool paved) => (int)MathF.Ceiling(Speed * Speed / (2 * (paved ? FieldTuning.PavedPull : FieldTuning.DirtPull)) / Grounds.Cell) + 2;
    /// <summary>The shortest runway it can use, in sections of 9 metres.</summary>
    public int NeedsSections(bool paved) => Math.Max(FieldTuning.TouchdownSection + RollSections(paved) + 1, TakeoffSections(paved));
}

/// <summary>Something that stands on the field. It has an open side, which <see cref="Rot"/> turns: 0 north, 1 east, 2 south, 3 west.</summary>
public sealed partial class Thing
{
    public int Id, X, Y, Rot; public ThingKind Kind;
    /// <summary>The pilot who leases it, or 0.</summary>
    public int Pilot;
    /// <summary>The shed only: it has a front desk, so someone can be hired for it.</summary>
    public bool Desk;
    [JsonIgnore] public ThingDef Def => ThingDef.Get(Kind);
    /// <summary>The terminal only: its shape, rooms and furniture. X and Y are then the first tile it touches, see <see cref="Settled"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Hall? Hall;
    /// <summary>Only in saves from before players shaped their terminals: the names of its rooms, and the ones that were closed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? Rooms, Shut;
    [JsonIgnore] public int W => Hall is { } h ? (h.X + h.W + 8) / 9 - X : Rot % 2 == 0 ? Def.W : Def.H;
    [JsonIgnore] public int H => Hall is { } h ? (h.Y + h.H + 8) / 9 - Y : Rot % 2 == 0 ? Def.H : Def.W;
    [JsonIgnore] public Vector2 Center => Hall is { } h ? Hall.Corner(h.X, h.Y) + new Vector2(h.W, h.H) / 2 : Grounds.Corner(X, Y) + new Vector2(W, H) * Grounds.Cell / 2;
    [JsonIgnore] public int Cost => Hall?.Cost ?? Def.Cost;
    [JsonIgnore] public float Hours => Hall?.Hours ?? Def.Hours;
    [JsonIgnore] public float Upkeep => Hall?.Upkeep ?? Def.Upkeep;
    [JsonIgnore] public Vector2 Front => Grounds.Dir(Rot);
    [JsonIgnore] public bool ForPlanes => Kind is ThingKind.TieDown or ThingKind.Hangar or ThingKind.Pump or ThingKind.JetStand or ThingKind.LargeStand or ThingKind.JetHangar;
    [JsonIgnore] public bool Parks => Kind is ThingKind.TieDown or ThingKind.Hangar or ThingKind.JetStand or ThingKind.LargeStand or ThingKind.JetHangar;
    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H && (Hall is null || Touched[(y - Y) * W + x - X]);
    public IEnumerable<int> Cells() { for (int y = Y; y < Y + H; y++) for (int x = X; x < X + W; x++) if (Covers(x, y)) yield return Grounds.At(x, y); }
    /// <summary>Which tiles have a piece of the terminal on them.</summary>
    bool[] Touched
    {
        get
        {
            if (touched is not null) return touched; var h = Hall!; int w = W; touched = new bool[w * H];
            for (int i = 0; i < h.Squares.Length; i++) if (h.Squares[i] != 0) touched[((h.Y + i / h.W) / 9 - Y) * w + (h.X + i % h.W) / 9 - X] = true;
            return touched;
        }
    }
    bool[]? touched;
    /// <summary>To be called after its hall has changed.</summary>
    public Thing Settled() { if (Hall is { } h) (X, Y, touched) = (h.X / 9, h.Y / 9, null); return this; }
    public Thing With(Hall hall) { var t = (Thing)MemberwiseClone(); t.Hall = hall; return t.Settled(); }
    /// <summary>The same thing somewhere else.</summary>
    public Thing At(int x, int y, int rot)
    {
        var t = Copy(); if (t.Hall is { } h) { for (int i = rot - Rot & 3; i > 0; i--) h = h.Turned(); h.Shift((x - h.X / 9) * 9, (y - h.Y / 9) * 9); t.Hall = h; }
        (t.X, t.Y, t.Rot) = (x, y, rot); return t.Settled();
    }

    /// <summary>The tiles just outside its open side.</summary>
    public IEnumerable<int> FrontCells()
    {
        for (int i = 0; i < (Rot % 2 == 0 ? W : H); i++)
        {
            var (x, y) = Rot switch { 0 => (X + i, Y - 1), 1 => (X + W, Y + i), 2 => (X + i, Y + H), _ => (X - 1, Y + i) };
            if (Grounds.In(x, y)) yield return Grounds.At(x, y);
        }
    }
    public Thing Copy() { var t = (Thing)MemberwiseClone(); t.Hall = Hall?.Copy(); return t; }
}

public enum Closure { Open, From, Nights }

/// <summary>
/// A straight runway, drawn in tiles. Its length is counted in sections, one tile long and as wide as the runway.
/// Planes always land and take off toward higher sections: east, or south for an upright one.
/// </summary>
public sealed partial class Strip
{
    public int Id, X, Y, Length, Wide = 2; public bool Upright;
    /// <summary>One for each section: 1 when it is paved.</summary>
    public byte[] Paved = [];
    public Closure Closed; public double ClosedFrom;
    /// <summary>It has a landing beam, so planes can land in fog.</summary>
    public bool Beam;
    /// <summary>When the last plane that landed got off it.</summary>
    public double LandedAt;

    [JsonIgnore] public int W => Upright ? Wide : Length;
    [JsonIgnore] public int H => Upright ? Length : Wide;
    [JsonIgnore] public Vector2 Along => Upright ? new(0, 1) : new(1, 0);
    [JsonIgnore] public Vector2 Start => Grounds.Corner(X, Y) + (Upright ? new Vector2(Wide * Grounds.Cell / 2, 0) : new Vector2(0, Wide * Grounds.Cell / 2));
    [JsonIgnore] public bool AllPaved => Array.TrueForAll(Paved, p => p == 1);
    [JsonIgnore] public string Name => Upright ? "Runway 18-36" : "Runway 09-27";
    public Vector2 Section(int i) => Start + Along * ((i + 0.5f) * Grounds.Cell);
    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H;
    /// <summary>The runway and one tile beside it, which stays clear of buildings.</summary>
    public bool Near(int x, int y) => x >= X - 1 && y >= Y - 1 && x < X + W + 1 && y < Y + H + 1;
    public IEnumerable<int> SectionCells(int i) { for (int k = 0; k < Wide; k++) yield return Upright ? Grounds.At(X + k, Y + i) : Grounds.At(X + i, Y + k); }
    /// <summary>Tiles beside a section where a taxiway can join. The two ends also have tiles beyond them.</summary>
    public IEnumerable<int> Beside(int i)
    {
        IEnumerable<(int, int)> All()
        {
            if (Upright) { yield return (X - 1, Y + i); yield return (X + Wide, Y + i); } else { yield return (X + i, Y - 1); yield return (X + i, Y + Wide); }
            if (i == 0) for (int k = 0; k < Wide; k++) yield return Upright ? (X + k, Y - 1) : (X - 1, Y + k);
            if (i == Length - 1) for (int k = 0; k < Wide; k++) yield return Upright ? (X + k, Y + Length) : (X + Length, Y + k);
        }
        foreach (var (x, y) in All()) if (Grounds.In(x, y)) yield return Grounds.At(x, y);
    }
    /// <summary>Night work leaves it open for the flying day.</summary>
    public bool ClosedAt(double minute)
    {
        double day = minute % 1440;
        return Closed switch { Closure.From => minute >= ClosedFrom, Closure.Nights => day >= WorkFrom || day < WorkTo, _ => false };
    }
    /// <summary>Why this plane can't use it, or null.</summary>
    public string? CantUse(FieldPlane p)
    {
        if (p.Paved && !AllPaved) return $"The {p.Type.Model} needs a paved runway.";
        int need = p.NeedsSections(AllPaved);
        return Length >= need ? null : $"The {p.Type.Model} needs {need * Grounds.Cell:F0} metres.";
    }
    public Strip Copy() { var s = (Strip)MemberwiseClone(); s.Paved = [.. Paved]; return s; }
}

/// <summary>The land and everything finished on it.</summary>
public sealed class Grounds
{
    public const int W = 132, H = 42, Cells = W * H;
    public const float Cell = 9, X0 = -440, Y0 = -240;
    /// <summary>The public road along the south side, which is not yours.</summary>
    public const int PublicRoad = 34;
    public byte[] Covers = new byte[Cells];
    public List<Thing> Things = [];
    public List<Strip> Strips = [];

    public static int At(int x, int y) => y * W + x;
    public static bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public static Vector2 Corner(int x, int y) => new(X0 + x * Cell, Y0 + y * Cell);
    public static Vector2 Mid(int c) => new(X0 + (c % W + 0.5f) * Cell, Y0 + (c / W + 0.5f) * Cell);
    public static (int x, int y) CellOf(Vector2 p) => ((int)MathF.Floor((p.X - X0) / Cell), (int)MathF.Floor((p.Y - Y0) / Cell));
    public static Vector2 Dir(int rot) => rot switch { 0 => new(0, -1), 1 => new(1, 0), 2 => new(0, 1), _ => new(-1, 0) };

    public Cover this[int c] { get => (Cover)Covers[c]; set => Covers[c] = (byte)value; }
    public bool Taxiable(int c) => this[c] is Cover.DirtTaxiway or Cover.Taxiway;
    public Thing? ThingAt(int x, int y) => Things.Find(t => t.Covers(x, y));
    public Strip? StripAt(int x, int y) => Strips.Find(s => s.Covers(x, y));
    public Thing? Find(int id) => Things.Find(t => t.Id == id);

    /// <summary>What this thing still lacks before anyone can use it, or null.</summary>
    public string? Lacks(Thing t) => t.Def.Needs switch
    {
        "taxiway" => t.FrontCells().Any(Taxiable) ? null : "Planes can't reach it. Its open side must touch a taxiway.",
        "road" => t.FrontCells().Any(c => this[c] == Cover.Road) ? null : "Cars can't reach it. Its open side must touch a road.",
        _ => t.Hall is null ? null : HallMap.Judge(t.Hall, this, t.Id).Closed,
    };

    /// <summary>The road tiles that cars from town can get to, counting these as if they were built.</summary>
    public HashSet<int> JoinedRoads(IEnumerable<int>? more = null)
    {
        var all = more?.ToHashSet() ?? []; var found = new HashSet<int>(); var todo = new Stack<int>(); To(At(0, PublicRoad));
        while (todo.TryPop(out int c)) { int x = c % W; if (x > 0) To(c - 1); if (x + 1 < W) To(c + 1); if (c >= W) To(c - W); if (c + W < Cells) To(c + W); }
        return found;
        void To(int c) { if ((this[c] == Cover.Road || all.Contains(c)) && found.Add(c)) todo.Push(c); }
    }

    /// <summary>The field everyone starts with: a dirt strip, four tie-downs, a pump, a shed and a lane to the public road.</summary>
    public static Grounds Start(Func<int> id)
    {
        var g = new Grounds();
        for (int x = 0; x < W; x++) g[At(x, PublicRoad)] = Cover.Road;
        g.Strips.Add(new Strip { Id = id(), X = 42, Y = 10, Length = 40, Paved = new byte[40] });
        for (int y = 12; y <= 14; y++) g[At(43, y)] = Cover.DirtTaxiway;
        for (int x = 40; x <= 49; x++) g[At(x, 15)] = Cover.DirtTaxiway;
        foreach (int x in new[] { 40, 42, 44, 46 }) g.Things.Add(new Thing { Id = id(), Kind = ThingKind.TieDown, X = x, Y = 16 });
        g.Things.Add(new Thing { Id = id(), Kind = ThingKind.Pump, X = 46, Y = 13, Rot = 2 });
        g.Things.Add(new Thing { Id = id(), Kind = ThingKind.Shed, X = 49, Y = 20, Rot = 0 });
        g.Things.Add(new Thing { Id = id(), Kind = ThingKind.CarPark, X = 46, Y = 20, Rot = 2 });
        for (int x = 46; x <= 52; x++) g[At(x, 22)] = Cover.Road;
        for (int y = 22; y < PublicRoad; y++) g[At(52, y)] = Cover.Road;
        return g;
    }
}
