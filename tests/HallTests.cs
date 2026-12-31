using System.Numerics;
using AirportSim;
using Xunit;

/// <summary>Terminals that players shape: rooms, walls, doors, furniture, and what the airport makes of them.</summary>
public class HallTests
{
    static Hall Draw(params (string kind, int x0, int y0, int x1, int y1)[] rooms) { var h = new Hall(); foreach (var r in rooms) Assert.Null(h.Paint(r.kind, r.x0, r.y0, r.x1, r.y1)); return h; }
    static Aerodrome Field() { var a = Aerodrome.NewExecutive("Port Merrow", "PMR"); for (int x = 53; x <= 80; x++) a.Ground[Grounds.At(x, 25)] = Cover.Road; a.GroundVersion++; a.Money = 100_000; return a; }
    static void Finish(Aerodrome a) { double end = a.Now + 5000; while (a.Jobs.Count > 0) { a.Step(); Assert.True(a.Now < end); } }

    [Fact]
    public void Walls_stand_where_rooms_differ()
    {
        var h = Draw(("lounge", 100, 100, 109, 105), ("kitchen", 110, 100, 113, 103)); Assert.Equal(76, h.Area); Assert.Equal(2, h.Rooms.Count);
        Assert.True(h.Wall(110, 101, 3)); Assert.False(h.Wall(105, 103, 0)); Assert.True(h.Wall(100, 100, 0)); Assert.True(h.Wall(100, 106, 0)); Assert.True(h.Wall(110, 104, 0));
        // Started inside a lounge it grows, started outside it's a new one.
        Assert.Null(h.Paint("lounge", 105, 105, 109, 108)); Assert.Equal(2, h.Rooms.Count); Assert.Null(h.Paint("lounge", 100, 106, 104, 108)); Assert.Equal(3, h.Rooms.Count);
        Assert.NotNull(h.Copy().Paint("lounge", 130, 100, 135, 105)); Assert.NotNull(h.Copy().Paint("lounge", 100, 90, 100, 95));
    }

    [Fact]
    public void Doors_and_furniture_need_their_place()
    {
        var h = Draw(("lounge", 100, 100, 109, 105), ("kitchen", 110, 100, 113, 103));
        Assert.NotNull(h.Put("door", 105, 103, 0)); Assert.Null(h.Put("door", 110, 101, 3)); Assert.NotNull(h.Put("door", 110, 101, 3)); Assert.NotNull(h.Put("car", 110, 102, 3)); Assert.Null(h.Put("car", 112, 100, 0));
        Assert.NotNull(h.Put("stove", 102, 102, 0)); Assert.NotNull(h.Put("armchair", 109, 101, 0)); Assert.NotNull(h.Put("desk", 100, 100, 0)); Assert.Null(h.Put("desk", 100, 100, 2)); Assert.NotNull(h.Put("armchair", 101, 100, 0)); Assert.NotNull(h.Put("sofa", 109, 105, 0));
        // Take the kitchen away: its door now leads outside, and the car door had only the kitchen to lead to.
        Assert.Null(h.Erase(110, 100, 113, 103)); Assert.Equal(["door", "desk"], h.Fittings.Select(f => f.Kind)); Assert.Single(h.Rooms); Assert.Equal((100, 100, 10, 6), (h.X, h.Y, h.W, h.H));
        Assert.NotNull(h.Copy().Erase(104, 100, 105, 105)); Assert.Null(h.Paint("hall", 104, 100, 105, 105)); Assert.Equal(2, h.Rooms.Count(r => r.Kind == "lounge"));
    }

    [Fact]
    public void Ready_made_terminals_work_all_ways_round()
    {
        for (int rot = 0; rot < 4; rot++)
        {
            var a = Aerodrome.NewExecutive("Port Merrow", "PMR"); int w = rot % 2 == 0 ? 5 : 2, h = 7 - w; var g = a.Ground;
            for (int x = 71; x <= 71 + 1 + w; x++) for (int y = 20; y <= 20 + 1 + h; y++) if (x == 71 || x == 72 + w || y == 20 || y == 21 + h) if (rot switch { 0 => y == 21 + h, 1 => x == 71, 2 => y == 20, _ => x == 72 + w }) g[Grounds.At(x, y)] = Cover.Road;
            // Join that road to the public one, far from the building.
            var end = rot switch { 0 => (77, 23), 1 => (71, 26), 2 => (77, 20), _ => (74, 26) }; for (int y = end.Item2; y < Grounds.PublicRoad; y++) g[Grounds.At(end.Item1, y)] = Cover.Road;
            var t = HallDesigns.Place(900, 72, 21, rot, HallDesigns.Extras); Assert.Null(a.CantPlace(t)); g.Things.Add(t); a.GroundVersion++;
            Assert.True(a.TerminalOpen, $"{rot}: {a.Report!.Closed}"); Assert.True(a.BuiltComfort == 4, $"{rot}: " + string.Join(", ", a.MissingFor(4).Select(n => $"{n.Text} ({n.Detail})"))); Assert.NotNull(a.Report!.Car);
        }
    }

    [Fact]
    public void Each_level_asks_for_its_rooms()
    {
        var a = Field(); int Level(params string[] with) => a.Judge(HallDesigns.Place(0, 75, 23, 0, with).Hall!).Level;
        Assert.Equal(1, Level()); Assert.Equal(1, Level("seats")); Assert.Equal(2, Level("seats", "kitchen")); Assert.Equal(3, Level("seats", "kitchen", "quiet")); Assert.Equal(3, Level("seats", "kitchen", "quiet", "rooms", "catering")); Assert.Equal(4, Level(HallDesigns.Extras));
    }

    [Fact]
    public void The_checklist_says_what_is_wrong()
    {
        var a = Field(); var h = HallDesigns.Place(0, 75, 23, 0, HallDesigns.Extras).Hall!; string Why(Action<Hall> spoil, string need) { var c = h.Copy(); spoil(c); var n = a.Judge(c).Needs.Find(n => n.Text.StartsWith(need) && !n.Done); Assert.NotNull(n); return n.Detail; }
        Assert.Equal("closed", Why(c => c.Fittings.Find(f => f.Kind == "desk")!.Shut = true, "Host desk"));
        Assert.Contains("needs a stove", Why(c => c.Take(c.Fittings.Find(f => f.Kind == "stove")!.Id), "Kitchen"));
        Assert.Equal("people pass through it", Why(c => { int q = c.Rooms.Find(r => r.Kind == "quiet")!.Id; for (int x = c.X; x < c.X + c.W; x++) if (c[x, c.Y] == q && c.Put("door", x, c.Y, 0) is null) return; }, "Quiet"));
        Assert.Contains("within 20 m", Why(c => c.Shift(0, -40), "Door to the road"));
        // A row of furniture right across the lounge keeps guests from the desk.
        var walled = new Hall(); walled.Paint("lounge", 680, 212, 687, 219); walled.Put("door", 682, 212, 0); walled.Put("door", 682, 220, 0); walled.Put("desk", 686, 212, 2); for (int y = 212; y <= 213; y++) walled.Put("plant", 685, y, 0); walled.Put("plant", 686, 214, 0); walled.Put("plant", 687, 214, 0);
        Assert.Equal("can't be reached", a.Judge(walled).Needs.Find(n => n.Text == "Host desk")!.Detail);
    }

    [Fact]
    public void A_drawn_terminal_is_built_and_guests_walk_through_its_doors()
    {
        // An L with the lounge round the corner, so nobody can walk straight.
        var a = Field(); a.Ground[Grounds.At(72, 15)] = Cover.Taxiway; for (int x = 73; x <= 80; x++) a.Ground[Grounds.At(x, 15)] = Cover.Taxiway; a.Ground.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.JetStand, X = 73, Y = 16 });
        var h = new Hall(); void Do(string? no) => Assert.Null(no); Do(h.Paint("hall", 680, 200, 683, 218)); Do(h.Paint("lounge", 684, 200, 695, 206)); Do(h.Put("door", 684, 203, 3)); Do(h.Put("door", 681, 219, 0)); Do(h.Put("door", 681, 200, 0));
        Do(h.Put("desk", 690, 200, 2)); Do(h.Put("drinks", 693, 200, 2)); Do(h.Put("toilet", 693, 205, 0)); for (int x = 685; x < 691; x++) Do(h.Put("armchair", x, 206, 0));
        Do(a.OrderHall(h)); Assert.Null(a.Terminal); Finish(a); Assert.True(a.TerminalOpen, a.Report?.Closed); Assert.Equal(1, a.BuiltComfort); Assert.Equal(6, a.Seats);
        var p = new ExecutivePlayer(a) { OnlyDesk = true }; int inside = 0; var last = new Dictionary<Party, (int x, int y)>(); double end = a.Now + 1440 * 3; h = a.Terminal!.Hall!;
        while (a.Now < end)
        {
            a.Step(); p.Think();
            foreach (var g in a.Parties.Where(g => g.State is PartyState.Entering or PartyState.Exiting or PartyState.ToPlane))
            {
                var at = Hall.SquareOf(g.Pos); if (h[at.x, at.y] != 0) { inside++; Assert.Null(h.At(at.x, at.y)); }
                if (last.TryGetValue(g, out var was) && was != at && Math.Abs(was.x - at.x) + Math.Abs(was.y - at.y) == 1)
                {
                    int x = Math.Max(was.x, at.x), y = Math.Max(was.y, at.y), side = was.x == at.x ? 0 : 3; Assert.True(!h.Wall(x, y, side) || h.DoorAt(x, y, side) is not null, $"through the wall at {x - h.X}, {y - h.Y}");
                }
                last[g] = at;
            }
        }
        Assert.True(inside > 100, $"{inside}"); Assert.True(a.JetFlights >= 4);
    }

    [Fact]
    public void Changing_a_terminal_costs_only_what_is_new()
    {
        var a = Field(); Assert.Null(a.OrderHall(HallDesigns.Place(0, 75, 23, 0).Hall!)); Assert.NotNull(a.OrderHall(HallDesigns.Place(0, 60, 23, 0).Hall!)); Finish(a); var h = a.Terminal!.Hall!.Copy(); Assert.NotNull(a.OrderHall(h));
        float had = a.Money; var chair = h.Fittings.Find(f => f.Kind == "armchair")!; h.Take(chair.Id); Assert.Null(a.OrderHall(h)); Assert.Equal(had, a.Money); a.SetOpen(a.Terminal.Hall!.Fittings.Find(f => f.Kind == "desk")!, false); Finish(a);
        Assert.Equal(7, a.Seats); Assert.True(a.Terminal.Hall!.Fittings.Find(f => f.Kind == "desk")!.Shut); Assert.True(a.Books.Sum(b => b.Sums[(int)MoneyKind.Returned]) >= chair.Def.Cost * FieldTuning.SellShare - 0.1f);
        Assert.Null(a.OrderMove(a.Terminal.Id, 74, 22, 0)); Finish(a); Assert.Equal((74, 22), (a.Terminal.X, a.Terminal.Y));
        Assert.Null(a.CantRemove(a.Terminal)); Assert.Null(a.OrderRemove(a.Terminal)); Finish(a); Assert.Null(a.Terminal);
    }

    [Fact]
    public void Turning_four_times_changes_nothing()
    {
        var h = HallDesigns.Make(HallDesigns.Extras); var t = h.Turned(); Assert.Equal(h.Area, t.Area); foreach (var f in t.Fittings) Assert.Null(t.CantPut(f.Kind, f.X, f.Y, f.Rot, f.Id)); t = t.Turned().Turned().Turned();
        Assert.Equal(h.Squares, t.Squares); Assert.Equal(h.Fittings.Select(f => (f.X, f.Y, f.Rot)), t.Fittings.Select(f => (f.X, f.Y, f.Rot)));
    }

    /// <summary>What a save from before custom terminals looks like: names of rooms and no shape.</summary>
    [Fact]
    public void Old_saves_keep_their_terminal()
    {
        var a = Field(); var t = HallDesigns.Place(a.NextId++, 75, 23, 0); t.Hall = null; (t.X, t.Y) = (75, 23); t.Rooms = ["seats", "kitchen", "quiet"]; t.Shut = ["kitchen"]; a.Ground.Things.Add(t);
        a.Jobs.Add(new Work { Id = a.NextId++, Kind = JobKind.Room, Room = "rooms", Cost = 9000, Hours = 24, HoursLeft = 12 }); a.CrowdedUntil = 0; float had = a.Money;
        var b = Aerodrome.Load(a.Save()); Assert.True(b.TerminalOpen, b.Report?.Closed); Assert.Equal(1, b.BuiltComfort); b.SetOpen(b.Terminal!.Hall!.Fittings.Find(f => f.Kind == "stove")!, true); Assert.Equal(3, b.BuiltComfort);
        Assert.Empty(b.Jobs); Assert.Equal(had + 4500, b.Money); Assert.Null(b.Terminal.Rooms); Assert.Equal(b.Terminal.Hall!.Squares, Aerodrome.Load(b.Save()).Terminal!.Hall!.Squares);
    }
}
