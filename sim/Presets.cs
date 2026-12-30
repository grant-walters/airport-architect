namespace AirportSim;

/// <summary>Ready-made airports: somewhere to start, and test cases for whether layout matters.</summary>
public static class Presets
{
    static void Must(string? why) { if (why is not null) throw new InvalidOperationException(why); }
    static PlacedObject Put(Layout l, Kind k, int x, int y, int rot = 0) { Must(l.Place(k, x, y, rot, out var o)); return o!; }
    static void Belt(Layout l, int x0, int x1, int y, BeltDir d) { for (int x = Math.Min(x0, x1); x <= Math.Max(x0, x1); x++) if (!l.SetBelt(x, y, d)) throw new InvalidOperationException($"belt {x},{y}"); }
    static void BeltV(Layout l, int x, int y0, int y1, BeltDir d) { for (int y = Math.Min(y0, y1); y <= Math.Max(y0, y1); y++) if (!l.SetBelt(x, y, d)) throw new InvalidOperationException($"belt {x},{y}"); }
    static void Doors(Layout l, int y, params int[] xs) { foreach (int x in xs) { l.SetTile(x, y, Tile.Door); l.SetTile(x + 1, y, Tile.Door); } }

    public static Layout Empty() => new();

    static void Path(Layout l, int x0, int y0, int x1, int y1) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) if (l[x, y] == Tile.Ground) l.SetTile(x, y, Tile.Pavement); }
    static Layout Bare(int stands, bool longRunway) => new() { Stands = stands, LongRunway = longRunway, FireStation = null, FireTrucks = 1, CarParks = 1, BagCarts = 0, Tugs = 0 };

    /// <summary>Where a campaign starts: a small office with two gates for people who fly themselves.</summary>
    public static Layout Office()
    {
        var l = Bare(2, false);
        l.Room(14, 0, 64, 11);
        Doors(l, 11, 39);
        Path(l, 38, 12, 41, 55);
        Put(l, Kind.Gate, 18, 0); Put(l, Kind.Gate, 58, 0);
        Put(l, Kind.Seats, 30, 4);
        return l;
    }

    /// <summary>The least an airline needs: one belt, one security lane, and a gate at each stand.</summary>
    public static Layout SmallTerminal(int stands = 2)
    {
        var l = Bare(stands, true);
        int east = 70 + Math.Max(0, stands - 2) * 40;
        l.BagCarts = 2; l.Tugs = 1; l.FireStation = new(-62, -40); l.FireTrucks = 1;
        l.Room(0, 0, east, 17);         // secure area
        l.Room(0, 17, 70, 42);          // public hall
        Doors(l, 42, 30, 38);
        Path(l, 28, 43, 41, 55);
        for (int s = 0; s < stands; s++) Put(l, Kind.Gate, (int)Layout.StandX(s) - 2, 0);
        for (int s = 2; s < stands; s++) { Put(l, Kind.Seats, (int)Layout.StandX(s) - 15, 5); Put(l, Kind.Seats, (int)Layout.StandX(s) + 5, 5); }
        Put(l, Kind.SortRoom, 0, 25);
        for (int i = 0; i < 3; i++) Put(l, Kind.CheckIn, 11 + i * 4, 29);
        Belt(l, 20, 6, 28, BeltDir.West);
        Put(l, Kind.Security, 36, 15);
        Put(l, Kind.ExitLane, 12, 16);
        Put(l, Kind.Claim, 0, 34);
        Put(l, Kind.Toilet, 46, 12); Put(l, Kind.Food, 53, 12);
        for (int i = 0; i < 2; i++) { Put(l, Kind.Seats, 5, 4 + i * 3); Put(l, Kind.Seats, 25, 4 + i * 3); Put(l, Kind.Seats, 46, 4 + i * 3); Put(l, Kind.Seats, 64, 4 + i * 3); }
        Put(l, Kind.Sign, 32, 24); Put(l, Kind.Sign, 34, 9);
        l.Zones.Add(new(l.NextId++, 0, 1, 1, east - 1, 41, 1));
        return l;
    }

    /// <summary>Swaps the building for a ready-made one and keeps the vehicles and airfield.</summary>
    public static void UseBuilding(Layout l, Layout from)
    {
        var c = from.Copy();
        l.Floors = c.Floors; l.Zones = c.Zones; l.NextId = Math.Max(l.NextId, c.NextId) + 1;
        l.Objects = c.Objects;
        l.BagCarts = Math.Max(l.BagCarts, c.BagCarts); l.Tugs = Math.Max(l.Tugs, c.Tugs); l.FuelTrucks = Math.Max(l.FuelTrucks, c.FuelTrucks);
    }

    /// <summary>
    /// The terminal a new player starts with. It works, but it is too small for the morning rush,
    /// so there is always something to find and fix.
    /// </summary>
    public static Layout Starter()
    {
        var l = new Layout { FuelTrucks = 1, BagCarts = 2, Tugs = 1 };
        l.Room(0, 0, 159, 24);          // secure area
        l.Room(0, 24, 159, 55);         // public hall
        Doors(l, 55, 30, 42, 60, 110, 130);
        foreach (int s in new[] { 0, 1, 2, 3 }) Put(l, Kind.Gate, (int)Layout.StandX(s) - 2, 0);
        // Check-in along the west, belt behind it running to the sorting room.
        for (int i = 0; i < 4; i++) Put(l, Kind.CheckIn, 12 + i * 4, 37);
        Put(l, Kind.SortRoom, 0, 33);
        Belt(l, 25, 6, 36, BeltDir.West);
        // Security in the middle of the dividing wall.
        for (int i = 0; i < 2; i++) Put(l, Kind.Security, 60 + i * 5, 22);
        Put(l, Kind.ExitLane, 112, 23);
        Put(l, Kind.Claim, 152, 32);
        Put(l, Kind.Toilet, 90, 17, 0);
        Put(l, Kind.Food, 74, 17, 0);
        foreach (int s in new[] { 0, 1, 2, 3 })
            for (int i = 0; i < 4; i++) Put(l, Kind.Seats, Math.Clamp((int)Layout.StandX(s) - 12 + (i % 2) * 5 , 2, 150), 6 + i / 2 * 3);
        Put(l, Kind.Sign, 46, 34); Put(l, Kind.Sign, 80, 12); Put(l, Kind.Sign, 118, 12); Put(l, Kind.Sign, 118, 36);
        l.Zones.Add(new(1, 0, 1, 1, 158, 23, 1));
        return l;
    }

    /// <summary>The equipment both comparison terminals share.</summary>
    static void SameKit(Layout l) { l.FuelTrucks = 2; l.BagCarts = 4; l.Tugs = 2; }

    /// <summary>A terminal planned around the walk: short routes, room for lines, quiet seating, signs.</summary>
    public static Layout Thoughtful()
    {
        var l = new Layout(); SameKit(l);
        l.Room(0, 0, 159, 26);
        l.Room(0, 26, 159, 55);
        Doors(l, 55, 20, 28, 36, 44, 52, 110, 118, 126);
        foreach (int s in new[] { 0, 1, 2, 3 }) Put(l, Kind.Gate, (int)Layout.StandX(s) - 2, 0);
        for (int i = 0; i < 8; i++) Put(l, Kind.CheckIn, 12 + i * 4, 38);
        Put(l, Kind.SortRoom, 0, 34).Workers = 2;
        Belt(l, 41, 6, 37, BeltDir.West);
        for (int i = 0; i < 5; i++) Put(l, Kind.Security, 52 + i * 5, 24);
        Put(l, Kind.ExitLane, 122, 25); Put(l, Kind.ExitLane, 126, 25);
        Put(l, Kind.Claim, 152, 32);
        Put(l, Kind.Toilet, 44, 20); Put(l, Kind.Toilet, 96, 20);
        Put(l, Kind.Food, 82, 21); Put(l, Kind.Food, 88, 21); Put(l, Kind.Food, 36, 21);
        foreach (int s in new[] { 0, 1, 2, 3 })
        {
            int x = (int)Layout.StandX(s);
            for (int row = 0; row < 3; row++)
            {
                Put(l, Kind.Seats, Math.Max(1, x - 15), 4 + row * 3); Put(l, Kind.Seats, Math.Max(6, x - 9), 4 + row * 3);
                Put(l, Kind.Seats, x + 5, 4 + row * 3); Put(l, Kind.Seats, x + 10, 4 + row * 3);
            }
        }
        // Low walls between gate areas keep the noise of one crowd away from the next.
        foreach (int x in new[] { 40, 80, 120 }) for (int y = 1; y < 11; y++) l.SetTile(x, y, Tile.Wall);
        foreach (int x in new[] { 24, 48, 66, 90, 106, 134 }) Put(l, Kind.Sign, x, 14);
        foreach (int x in new[] { 30, 48, 64, 84, 104, 124, 140 }) Put(l, Kind.Sign, x, 34);
        l.Zones.Add(new(1, 0, 1, 1, 78, 25, 1)); l.Zones.Add(new(2, 0, 80, 1, 78, 25, 1));
        return l;
    }

    /// <summary>The same equipment dropped into two big halls without thinking about where people walk.</summary>
    public static Layout OpenBox()
    {
        var l = new Layout(); SameKit(l);
        l.Room(0, 0, 159, 28);
        l.Room(0, 28, 159, 55);
        Doors(l, 55, 30, 50, 70, 90);
        foreach (int s in new[] { 0, 1, 2, 3 }) Put(l, Kind.Gate, (int)Layout.StandX(s) - 2, 0);
        for (int i = 0; i < 8; i++) Put(l, Kind.CheckIn, 10 + i * 4, 42);
        Put(l, Kind.SortRoom, 0, 38).Workers = 2;
        Belt(l, 39, 6, 41, BeltDir.West);
        for (int i = 0; i < 5; i++) Put(l, Kind.Security, 130 + i * 5, 26);
        Put(l, Kind.ExitLane, 4, 27); Put(l, Kind.ExitLane, 8, 27);
        Put(l, Kind.Claim, 152, 40);
        Put(l, Kind.Toilet, 1, 20); Put(l, Kind.Toilet, 8, 20);
        for (int i = 0; i < 3; i++) Put(l, Kind.Food, 16 + i * 6, 20);
        for (int i = 0; i < 48; i++) Put(l, Kind.Seats, 60 + i % 8 * 6, 10 + i / 8 * 2);
        return l;
    }
}
