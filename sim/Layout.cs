using System.Numerics;

namespace AirportSim;

public enum Tile : byte { Ground, Floor, Wall, Door, Pavement }

public enum Kind : byte { CheckIn, Security, ExitLane, Toilet, Food, Seats, Gate, SortRoom, Claim, Sign }

public enum Zone : byte { None, Landside, Airside, Leak }

public enum BeltDir : byte { None, North, East, South, West }

/// <summary>What an object is, separate from how it looks, so decoration can come later.</summary>
/// <param name="QueueWidth">How many tiles wide its line is. 0 means it has no line.</param>
/// <param name="MaxServers">Most people it can handle at once with every position staffed.</param>
public record ObjectDef(Kind Kind, string Name, int W, int H, int Cost, float WagePerHour,
    int QueueWidth, int QueueDepth, int MaxServers, string Help);

public sealed class PlacedObject
{
    public int Id { get; init; }
    public Kind Kind { get; init; }
    public int Floor { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    /// <summary>Quarter turns clockwise. At 0 the public side faces south, toward the curb.</summary>
    public int Rot { get; init; }
    public bool Open { get; set; } = true;
    /// <summary>For gates: which aircraft stand it serves.</summary>
    public int Stand { get; set; } = -1;
    /// <summary>For sort rooms: how many people are sorting.</summary>
    public int Workers { get; set; } = 1;
    /// <summary>The tiles it was built over, row by row, so that taking it away puts the wall back.</summary>
    public Tile[]? Under { get; init; }

    public PlacedObject Copy() => new()
    {
        Id = Id, Kind = Kind, Floor = Floor, X = X, Y = Y, Rot = Rot, Open = Open, Stand = Stand, Workers = Workers, Under = Under
    };

    public ObjectDef Def => Catalog.Get(Kind);
    public int W => Rot % 2 == 0 ? Def.W : Def.H;
    public int H => Rot % 2 == 0 ? Def.H : Def.W;
    public Vector2 Center => new(X + W / 2f, Y + H / 2f);

    /// <summary>Turns a point in the object's own space (public side south) into world space.</summary>
    public Vector2 ToWorld(float lx, float ly)
    {
        float w = Def.W, h = Def.H;
        return (Rot & 3) switch
        {
            0 => new(X + lx, Y + ly),
            1 => new(X + h - ly, Y + lx),
            2 => new(X + w - lx, Y + h - ly),
            _ => new(X + ly, Y + w - lx),
        };
    }

    public (int x, int y) ToTile(int lx, int ly)
    {
        var p = ToWorld(lx + 0.5f, ly + 0.5f);
        return ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));
    }

    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H;
}

public static class Catalog
{
    static readonly ObjectDef[] Defs =
    [
        new(Kind.CheckIn, "Check-in desk", 2, 2, 1200, 24, 2, 12, 1,
            "Takes bags. Run a belt from the tile behind it to a sorting room."),
        new(Kind.Security, "Security lane", 3, 5, 6000, 60, 3, 22, 1,
            "Screens about 150 people an hour. Build it into a wall between the public and secure areas."),
        new(Kind.ExitLane, "Exit lane", 2, 3, 1500, 18, 0, 0, 1,
            "One-way door from the secure area back to the public area. Arrivals need it."),
        new(Kind.Toilet, "Toilets", 5, 4, 2500, 6, 2, 8, 8, "Eight cubicles."),
        new(Kind.Food, "Food stall", 4, 3, 3000, 30, 4, 8, 2,
            "Earns the most past security, where people have time to spare."),
        new(Kind.Seats, "Seats", 4, 1, 200, 0, 0, 0, 4, "Four seats. People like sitting near their gate."),
        new(Kind.Gate, "Gate", 5, 2, 4000, 30, 3, 14, 2,
            "Goes in any outside wall, with open ground beyond it. Each gate serves one stand, and people walk from it to the plane."),
        new(Kind.SortRoom, "Sorting room", 6, 5, 5000, 22, 0, 0, 4,
            "Belts end here. Must touch the west, north or east edge so carts can reach it."),
        new(Kind.Claim, "Baggage claim", 8, 5, 4500, 10, 0, 0, 1,
            "Arriving bags come out here. Must touch the west, north or east edge."),
        new(Kind.Sign, "Sign", 1, 1, 80, 0, 0, 0, 0,
            "People who can't see where they are going or a sign walk slower."),
    ];
    public static IReadOnlyList<ObjectDef> All => Defs;
    public static ObjectDef Get(Kind k) => Defs[(int)k];
    public static int TileCost(Tile t) => t switch { Tile.Floor => 4, Tile.Wall => 20, Tile.Door => 120, _ => 0 };
    public const int PathCost = 2;
    public const int BeltCost = 60;
    public const int CleanerCost = 300;
    public const int StandCost = 7000, CarParkCost = 5000, LongRunwayCost = 40000, FireStationCost = 21000, FireTruckCost = 8000;
    public static int VehicleCost(VehicleKind k) => k switch
    {
        VehicleKind.FuelTruck => 5000, VehicleKind.BagCart => 2500, _ => 4000
    };
}

/// <summary>One storey. The prototype only builds on the ground, but floors exist from the start.</summary>
public sealed class FloorPlan(int w, int h)
{
    public Tile[] Tiles = new Tile[w * h];
    public BeltDir[] Belts = new BeltDir[w * h];
    public FloorPlan Copy(int cw, int ch) => new(cw, ch) { Tiles = [.. Tiles], Belts = [.. Belts] };
}

/// <summary>An area looked after by cleaners.</summary>
public sealed record CleaningZone(int Id, int Floor, int X, int Y, int W, int H, int Cleaners);

/// <summary>Everything the player built. Holds no moving parts, so copying it gives us undo and saving.</summary>
public sealed class Layout
{
    public const int W = 160, H = 64, PavementY = 56, StandCount = 4;   // StandCount is the most there is room for
    public static float StandX(int stand) => 20 + stand * 40;

    public List<FloorPlan> Floors = [new FloorPlan(W, H)];
    public List<PlacedObject> Objects = [];
    public List<CleaningZone> Zones = [];
    public int FuelTrucks = 1, BagCarts = 2, Tugs = 1;
    // The airfield round the terminal
    public int Stands = StandCount, CarParks = 4, FireTrucks = 2;
    public bool LongRunway = true;
    /// <summary>Middle of the fire station, or null when there is none.</summary>
    public Vector2? FireStation = new Vector2(-62, -40);
    public int NextId = 1;

    public Layout()
    {
        for (int y = PavementY; y < H; y++)
            for (int x = 0; x < W; x++) Floors[0].Tiles[y * W + x] = Tile.Pavement;
    }

    public static int At(int x, int y) => y * W + x;
    public static bool InLot(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public Tile this[int x, int y, int f = 0] => Floors[f].Tiles[At(x, y)];
    public PlacedObject? Find(int id) => Objects.Find(o => o.Id == id);
    public PlacedObject? ObjectAt(int x, int y, int f = 0) =>
        Objects.Find(o => o.Floor == f && o.Kind != Kind.Sign && o.Covers(x, y))
        ?? Objects.Find(o => o.Floor == f && o.Covers(x, y));

    public Layout Copy() => new()
    {
        Floors = [.. Floors.Select(f => f.Copy(W, H))],
        Objects = [.. Objects.Select(o => o.Copy())],
        Zones = [.. Zones],
        FuelTrucks = FuelTrucks, BagCarts = BagCarts, Tugs = Tugs, NextId = NextId,
        Stands = Stands, CarParks = CarParks, FireTrucks = FireTrucks, LongRunway = LongRunway, FireStation = FireStation,
    };

    /// <summary>Fire trucks that have a station to work from.</summary>
    public int FireCover => FireStation is null ? 0 : FireTrucks;

    // ---- Editing. Each method returns null when it worked, or the reason it could not. ----

    public string? CanPlace(Kind kind, int x, int y, int rot, int floor = 0)
    {
        var o = new PlacedObject { Kind = kind, X = x, Y = y, Rot = rot, Floor = floor };
        if (kind == Kind.Gate && Objects.Count(g => g.Kind == Kind.Gate) >= Stands) return "Every stand already has a gate.";
        if (kind is Kind.SortRoom or Kind.Claim && x != 0 && y != 0 && x + o.W != W)
            return "This must touch the west, north or east edge so bag carts can reach it.";
        for (int ty = y; ty < y + o.H; ty++)
            for (int tx = x; tx < x + o.W; tx++)
            {
                if (!InLot(tx, ty) || ty >= PavementY) return "That is outside the building area.";
                var t = this[tx, ty, floor];
                if (kind == Kind.Sign)
                {
                    if (t != Tile.Floor) return "Signs hang over floor.";
                    if (Objects.Exists(e => e.Floor == floor && e.Covers(tx, ty))) return "Something is already here.";
                    continue;
                }
                if (t is Tile.Ground or Tile.Pavement) return "Build floor here first.";
                if (t == Tile.Wall && kind is not (Kind.Security or Kind.ExitLane or Kind.Gate or Kind.SortRoom or Kind.Claim))
                    return "A wall is in the way.";
                if (Floors[floor].Belts[At(tx, ty)] != BeltDir.None) return "A belt is in the way.";
                if (Objects.Exists(e => e.Floor == floor && e.Covers(tx, ty))) return "Something is already here.";
            }
        return kind == Kind.Gate ? Outdoors.Blocked(this, o) : null;
    }

    public string? Place(Kind kind, int x, int y, int rot, out PlacedObject? placed, int floor = 0)
    {
        placed = null;
        if (CanPlace(kind, x, y, rot, floor) is { } why) return why;
        var size = new PlacedObject { Kind = kind, Rot = rot & 3 }; int width = size.W;
        var under = Enumerable.Range(0, width * size.H).Select(i => this[x + i % width, y + i / width, floor]).ToArray();
        placed = new PlacedObject { Id = NextId++, Kind = kind, X = x, Y = y, Rot = rot & 3, Floor = floor, Under = Array.TrueForAll(under, t => t == Tile.Floor) ? null : under };
        if (kind == Kind.Gate)
        {
            float cx = placed.Center.X;
            placed.Stand = Enumerable.Range(0, Stands)
                .Where(s => !Objects.Exists(o => o.Kind == Kind.Gate && o.Stand == s))
                .OrderBy(s => MathF.Abs(StandX(s) - cx)).First();
        }
        // Lanes, gates and rooms replace the wall they are built into.
        for (int ty = y; ty < y + placed.H; ty++)
            for (int tx = x; tx < x + placed.W; tx++)
                if (this[tx, ty, floor] != Tile.Floor) Floors[floor].Tiles[At(tx, ty)] = Tile.Floor;
        Objects.Add(placed);
        return null;
    }

    /// <summary>Takes an object away and puts back the wall it was built into.</summary>
    public void Remove(PlacedObject o)
    {
        if (!Objects.Remove(o) || o.Under is not { } under) return;
        for (int i = 0; i < under.Length; i++)
            if (under[i] is Tile.Wall or Tile.Door && this[o.X + i % o.W, o.Y + i / o.W, o.Floor] == Tile.Floor) Floors[o.Floor].Tiles[At(o.X + i % o.W, o.Y + i / o.W)] = under[i];
    }

    /// <summary>Puts an object somewhere else, free of charge. A gate keeps its stand. Changes nothing if it doesn't fit.</summary>
    public string? Move(int id, int x, int y, int rot, out PlacedObject? moved)
    {
        moved = null;
        if (Find(id) is not { } o) return "It is no longer there.";
        if (o.X == x && o.Y == y && o.Rot == (rot & 3)) return "It is already there.";
        var tiles = (Tile[])Floors[o.Floor].Tiles.Clone(); int at = Objects.IndexOf(o);
        Remove(o);
        if (Place(o.Kind, x, y, rot, out moved, o.Floor) is { } why) { Floors[o.Floor].Tiles = tiles; Objects.Insert(at, o); return why; }
        moved!.Open = o.Open; moved.Workers = o.Workers; if (o.Kind == Kind.Gate) moved.Stand = o.Stand;
        return null;
    }

    public bool SetTile(int x, int y, Tile t, int floor = 0)
    {
        if (!InLot(x, y) || y >= PavementY) return false;
        ref var cur = ref Floors[floor].Tiles[At(x, y)];
        if (cur == t) return false;
        bool occupied = Objects.Exists(o => o.Floor == floor && o.Covers(x, y));
        if (occupied && t != Tile.Floor) return false;
        if (t == Tile.Door && Floors[floor].Belts[At(x, y)] != BeltDir.None) return false;
        cur = t;
        if (t is Tile.Ground or Tile.Pavement) Floors[floor].Belts[At(x, y)] = BeltDir.None;
        return true;
    }

    /// <summary>Floor with walls round the edge. Existing doors and floor inside other rooms stay.</summary>
    public void Room(int x0, int y0, int x1, int y1, int floor = 0)
    {
        (x0, x1) = (Math.Min(x0, x1), Math.Max(x0, x1));
        (y0, y1) = (Math.Min(y0, y1), Math.Max(y0, y1));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!InLot(x, y) || y >= PavementY) continue;
                bool edge = x == x0 || y == y0 || x == x1 || y == y1;
                if (edge && this[x, y, floor] == Tile.Door) continue;
                SetTile(x, y, edge ? Tile.Wall : Tile.Floor, floor);
            }
    }

    public bool SetBelt(int x, int y, BeltDir d, int floor = 0)
    {
        if (!InLot(x, y) || y >= PavementY) return false;
        if (this[x, y, floor] is Tile.Ground or Tile.Door or Tile.Pavement) return false;
        if (Objects.Exists(o => o.Floor == floor && o.Kind != Kind.Sign && o.Covers(x, y))) return false;
        ref var b = ref Floors[floor].Belts[At(x, y)];
        if (b == d) return false;
        b = d;
        return true;
    }

        /// <summary>
    /// A fire station can stand anywhere that planes, passengers and traffic don't need. Real airports keep the strip
    /// between a runway and its taxiway clear, but there is just room for one here.
    /// </summary>
    public string? CanPlaceFireStation(Vector2 at)
    {
        float x0 = at.X - 11, x1 = at.X + 11, y0 = at.Y - 12, y1 = at.Y + 8;    // the station and its forecourt
        bool Hits(float ax, float ay, float bx, float by) => x1 > ax && x0 < bx && y1 > ay && y0 < by;
        float link = Airfield.EastLink(LongRunway);
        if (Hits(Airfield.RunwayWest - 38, Airfield.RunwayY - 27, Airfield.RunwayEast(LongRunway) + 48, Airfield.RunwayY + 27)) return "Too close to the runway. A plane's wing would hit it.";
        if (Hits(Airfield.WestLink - 19, Airfield.TaxiwayY - 18, link + 19, Airfield.TaxiwayY + 18)) return "Too close to the taxiway. A plane's wing would hit it.";
        foreach (float x in new[] { Airfield.WestLink, link }) if (Hits(x - 19, Airfield.RunwayY, x + 19, Airfield.TaxiwayY)) return "Planes taxi through here to reach the runway.";
        if (Hits(-12, Airfield.TaxiwayY + 12, StandX(StandCount - 1) + 32, 0)) return "This is where planes park.";
        if (Hits(-10, -8, W + 10, 58)) return "This is the terminal's land and its service road.";
        if (Hits(-32, 0, -8, 42)) return "The ground vehicles park here.";
        if (Hits(-60, 16, -44, 32)) return "The control tower is in the way.";
        if (Hits(-140, 58, 260, 73)) return "The public road is in the way.";
        if (at.Y > 0 && Hits(-12, 0, W + 12, 400)) return "The terminal would stand between the fire trucks and the runway.";
        if (at.X < -300 || at.X > 560 || at.Y < -260 || at.Y > 120) return "That is outside the airport.";
        return null;
    }

    /// <summary>Null if the runway can be made longer, or what stands in its way.</summary>
    public string? CantExtendRunway()
    {
        if (FireStation is not { } s) return null;
        var longer = Copy(); longer.LongRunway = true;
        return longer.CanPlaceFireStation(s) is null ? null : "The fire station stands where the longer runway or its taxiway would go. Move it first.";
    }

    /// <summary>Removes one thing: an object, else a belt, else a wall or door, else floor.</summary>
    public bool Bulldoze(int x, int y, int floor = 0)
    {
        if (!InLot(x, y) || y >= PavementY) return false;
        if (ObjectAt(x, y, floor) is { } o) { Remove(o); return true; }
        ref var b = ref Floors[floor].Belts[At(x, y)];
        if (b != BeltDir.None) { b = BeltDir.None; return true; }
        var t = this[x, y, floor];
        if (t is Tile.Wall or Tile.Door) return SetTile(x, y, Tile.Floor, floor);
        return t is Tile.Floor or Tile.Pavement && SetTile(x, y, Tile.Ground, floor);
    }

    /// <summary>What the whole layout costs. The budget is checked against this, so demolishing refunds in full.</summary>
    public int TotalCost() => Costs().Sum(c => c.Cost);

    /// <summary>The same, split into parts a player can recognize.</summary>
    public List<(string Name, int Cost)> Costs()
    {
        int sum = 0;
        foreach (var f in Floors)
            for (int i = 0; i < f.Tiles.Length; i++)
                sum += (f.Tiles[i] == Tile.Pavement && i < PavementY * W ? Catalog.PathCost : Catalog.TileCost(f.Tiles[i])) + (f.Belts[i] != BeltDir.None ? Catalog.BeltCost : 0);
        return
        [
            ("Building and paths", sum), ("Desks, gates and rooms", Objects.Sum(o => o.Def.Cost)), ("Cleaners' equipment", Zones.Sum(z => z.Cleaners) * Catalog.CleanerCost),
            ("Aircraft stands", (Stands - 1) * Catalog.StandCost), ("Longer runway", LongRunway ? Catalog.LongRunwayCost : 0), ("Car park", CarParks * Catalog.CarParkCost),
            ("Fire station and trucks", FireStation is null ? 0 : Catalog.FireStationCost + FireTrucks * Catalog.FireTruckCost),
            ("Ground vehicles", FuelTrucks * Catalog.VehicleCost(VehicleKind.FuelTruck) + BagCarts * Catalog.VehicleCost(VehicleKind.BagCart) + Tugs * Catalog.VehicleCost(VehicleKind.Tug)),
        ];
    }

    public float WagesPerHour() => Wages().Sum(w => w.PerHour);

    /// <summary>Hourly running costs by kind of work.</summary>
    public List<(string Name, int Count, float PerHour)> Wages() =>
    [
        .. Objects.Where(o => o.Open && o.Def.WagePerHour > 0).GroupBy(o => o.Kind).Select(g => (g.First().Def.Name, g.Count(), g.Sum(o => o.Def.WagePerHour * (o.Kind == Kind.SortRoom ? o.Workers : 1)))),
        ("Cleaners", Zones.Sum(z => z.Cleaners), Zones.Sum(z => z.Cleaners) * Tuning.CleanerWagePerHour),
        ("Fuel trucks", FuelTrucks, FuelTrucks * Tuning.VehicleCostPerHour), ("Bag carts", BagCarts, BagCarts * Tuning.VehicleCostPerHour),
        ("Tugs", Tugs, Tugs * Tuning.VehicleCostPerHour), ("Fire trucks", FireCover, FireCover * Tuning.VehicleCostPerHour),
    ];

    // ---- Changes that need no building work ----

    /// <summary>True when nothing has to be built to get from one to the other. Staff, vehicles and opening hours may differ.</summary>
    public bool SameBuilding(Layout o) => Stands == o.Stands && LongRunway == o.LongRunway && FireStation == o.FireStation && CarParks == o.CarParks
        && Floors.Count == o.Floors.Count && Floors.Zip(o.Floors).All(p => p.First.Tiles.AsSpan().SequenceEqual(p.Second.Tiles) && p.First.Belts.AsSpan().SequenceEqual(p.Second.Belts))
        && Objects.Count == o.Objects.Count && Objects.TrueForAll(a => o.Find(a.Id) is { } b && a.X == b.X && a.Y == b.Y && a.Rot == b.Rot && a.Kind == b.Kind);

    /// <summary>Takes over staffing, vehicles and opening hours from another version of the same airport.</summary>
    public void TakeOrdersFrom(Layout o)
    {
        FuelTrucks = o.FuelTrucks; BagCarts = o.BagCarts; Tugs = o.Tugs; FireTrucks = o.FireTrucks; Zones = [.. o.Zones];
        foreach (var a in Objects) if (o.Find(a.Id) is { } b) { a.Open = b.Open; a.Workers = b.Workers; a.Stand = b.Stand; }
    }
}
