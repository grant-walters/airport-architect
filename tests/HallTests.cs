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
    public void A_building_is_drawn_first_and_divided_later()
    {
        var h = new Hall(); Assert.NotNull(h.Build(100, 90, 100, 95)); Assert.Null(h.Build(100, 100, 109, 105)); Assert.Equal(60, h.Area); Assert.Single(h.Rooms); Assert.Equal("hall", h.KindAt(100, 100)); Assert.Equal(0, h.FloorAt(100, 100));
        Assert.Equal("Already built.", h.Copy().Build(101, 101, 104, 104)); Assert.NotNull(h.Copy().Build(130, 100, 135, 105));
        // One line from wall to wall closes off a part, half a line doesn't.
        Assert.Null(h.Line(104, 100, 104, 103)); Assert.Single(h.Rooms); Assert.True(h.Wall(104, 102, 3)); Assert.False(h.Wall(104, 104, 3)); Assert.Null(h.Line(104, 103, 104, 120)); Assert.Equal(2, h.Rooms.Count); Assert.NotEqual(h[103, 100], h[104, 100]);
        Assert.NotNull(h.Line(104, 100, 104, 106)); Assert.NotNull(h.Line(200, 100, 210, 100)); Assert.Null(h.Name("lounge", 108, 104)); Assert.Equal("lounge", h.KindAt(104, 100)); Assert.Equal("hall", h.KindAt(103, 100)); Assert.NotNull(h.Name("lounge", 104, 100)); Assert.NotNull(h.Name("lounge", 99, 100));
        // A door doesn't open a room up, taking the wall away does, and then the name spreads.
        Assert.Null(h.Put("door", 104, 102, 3)); Assert.Equal(2, h.Rooms.Count); Assert.NotEqual(h[103, 100], h[104, 100]); Assert.Null(h.Clear(104, 100, 104, 106)); Assert.Single(h.Rooms); Assert.Equal("lounge", h.KindAt(100, 100)); Assert.Empty(h.Fittings); Assert.NotNull(h.Clear(104, 100, 104, 106));
        Assert.Null(h.Box(102, 101, 104, 103)); Assert.Equal(2, h.Rooms.Count); Assert.Equal(9, h.AreaOf(h[103, 102])); Assert.Equal("lounge", h.KindAt(103, 102));
    }

    [Fact]
    public void Extending_a_room_opens_into_it_and_building_beside_it_does_not()
    {
        var h = new Hall(); h.Build(100, 100, 109, 105); h.Name("lounge", 100, 100); h.Lay("tile", 100, 100, 109, 105);
        var wider = h.Copy(); Assert.Null(wider.Build(109, 102, 114, 105)); Assert.Single(wider.Rooms); Assert.Equal("lounge", wider.KindAt(114, 105)); Assert.Equal(1, wider.FloorAt(114, 105)); Assert.Equal(4 * 5 * 30, Hall.Change(h, wider).cost); Assert.Equal(1, wider.FloorAt(109, 105));
        var beside = h.Copy(); Assert.Null(beside.Build(114, 105, 109, 102)); Assert.Equal(2, beside.Rooms.Count); Assert.Equal("hall", beside.KindAt(114, 105)); Assert.Equal(0, beside.FloorAt(114, 105)); Assert.Equal("lounge", beside.KindAt(109, 102)); Assert.True(beside.Wall(110, 103, 3));
    }

    [Fact]
    public void Only_building_floors_and_furniture_cost_money()
    {
        var p = HallPlan.Now; var a = new Hall(); a.Build(100, 100, 109, 105); Assert.Equal(60 * p.BuildingCost, Hall.Change(null, a).cost);
        var b = a.Copy(); b.Line(104, 100, 104, 106); b.Name("lounge", 108, 104); var (cost, hours, _) = Hall.Change(a, b); Assert.Equal(0, cost); Assert.True(hours > 0);
        var c = b.Copy(); c.LayRoom("wood", 108, 104); Assert.Equal(36 * 60, Hall.Change(b, c).cost); Assert.Equal("Already laid.", c.LayRoom("wood", 108, 104)); var d = c.Copy(); d.Lay("tile", 104, 100, 105, 100); Assert.Equal(20, Hall.Change(c, d).cost); Assert.Equal(2 * 60 * FieldTuning.SellShare, Hall.Change(c, d).back);
        Assert.Equal(0, d.FloorAt(100, 100)); Assert.NotNull(d.Put("desk", 101, 105, 0)); Assert.Null(d.Put("desk", 106, 105, 0));
    }

    [Fact]
    public void The_floor_has_to_suit_the_room()
    {
        var a = Field(); var h = HallDesigns.Place(0, 75, 23, 0, HallDesigns.Extras).Hall!; HallNeed Need(Hall x, string text) => a.Judge(x).Needs.Find(n => n.Text.StartsWith(text))!; Assert.Equal(4, a.Judge(h).Level);
        Hall With(string room, string floor) { var c = h.Copy(); int id = c.Rooms.Find(r => r.Kind == room)!.Id, i = Array.IndexOf(c.Squares, (byte)id); Assert.Null(c.LayRoom(floor, c.X + i % c.W, c.Y + i / c.W)); return c; }
        Assert.Equal("needs tile or carpet or wood", Need(With("lounge", "concrete"), "Lounge floor").Detail); Assert.Equal("needs tile", Need(With("kitchen", "wood"), "Kitchen").Detail); Assert.Equal("needs carpet", Need(With("quiet", "tile"), "Quiet").Detail); Assert.False(Need(With("private", "tile"), "2 private").Done); Assert.True(Need(With("private", "carpet"), "2 private").Done); Assert.True(With("lounge", "wood").Look > h.Look);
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

    /// <summary>An airport with a drawn terminal: an L with the lounge round the corner, so nobody can walk straight.</summary>
    static Aerodrome Bent()
    {
        var a = Field(); a.Ground[Grounds.At(72, 15)] = Cover.Taxiway; for (int x = 73; x <= 80; x++) a.Ground[Grounds.At(x, 15)] = Cover.Taxiway; a.Ground.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.JetStand, X = 73, Y = 16 });
        var h = new Hall(); void Do(string? no) => Assert.Null(no); Do(h.Paint("hall", 680, 200, 683, 218)); Do(h.Paint("lounge", 684, 200, 695, 206)); Do(h.Put("door", 684, 203, 3)); Do(h.Put("door", 681, 219, 0)); Do(h.Put("door", 681, 200, 0));
        Do(h.Put("desk", 690, 200, 2)); Do(h.Put("drinks", 693, 200, 2)); Do(h.Put("toilet", 693, 205, 0)); for (int x = 685; x < 691; x++) Do(h.Put("armchair", x, 206, 0));
        Do(a.OrderHall(h)); Assert.Null(a.Terminal); Finish(a); Assert.True(a.TerminalOpen, a.Report?.Closed); Assert.Equal(1, a.BuiltComfort); Assert.Equal(6, a.Seats); return a;
    }
    /// <summary>Checks that nobody goes through a wall or stands in the furniture, and says how many groups are walking inside.</summary>
    static int Walks(Aerodrome a, Dictionary<Party, (int x, int y)> last)
    {
        int inside = 0; var h = a.Terminal!.Hall!;
        foreach (var g in a.Parties.Where(g => g.State is PartyState.Entering or PartyState.Exiting or PartyState.ToPlane))
        {
            var at = Hall.SquareOf(g.Pos); if (h[at.x, at.y] != 0) { inside++; Assert.Null(h.At(at.x, at.y)); }
            if (last.TryGetValue(g, out var was) && was != at && Math.Abs(was.x - at.x) + Math.Abs(was.y - at.y) == 1)
            {
                int x = Math.Max(was.x, at.x), y = Math.Max(was.y, at.y), side = was.x == at.x ? 0 : 3; Assert.True(!h.Wall(x, y, side) || h.DoorAt(x, y, side) is not null, $"through the wall at {x - h.X}, {y - h.Y}");
            }
            last[g] = at;
        }
        return inside;
    }

    [Fact]
    public void Guests_find_a_new_way_when_a_door_moves()
    {
        var a = Bent(); var p = new ExecutivePlayer(a) { OnlyDesk = true }; var last = new Dictionary<Party, (int x, int y)>(); int north = 681; double end = a.Now + 1440 * 4;
        for (int moved = 0; moved < 3;)
        {
            Assert.True(a.Now < end, $"only {moved} times"); var h = a.Terminal!.Hall!;
            if (a.HallJob is null) { var plan = h.Copy(); var door = plan.Fittings.Find(f => f.Def.Door && f.Y == 200 && f.Rot == 0)!; north = north == 681 ? 683 : 681; Assert.Null(plan.PutAgain(door, north, 200, 0)); Assert.Null(a.OrderHall(plan)); }
            // The builders finish just when someone walks out through it.
            bool leaving = a.Parties.Exists(g => g.State == PartyState.ToPlane && Hall.SquareOf(g.Pos) is var at && h[at.x, at.y] != 0 && at.y < 208); a.HallJob!.HoursLeft = leaving ? 0.0001f : 5; a.Step(); if (a.HallJob is null) { moved++; last.Clear(); } p.Think(); Walks(a, last);
        }
    }

    [Fact]
    public void Moving_walls_is_work_even_if_no_room_is_new()
    {
        var a = Field(); a.Ground.Things.Add(HallDesigns.Place(a.NextId++, 75, 23, 0, HallDesigns.Extras)); a.GroundVersion++; var now = a.Terminal!.Hall!; var rooms = now.Rooms.Where(r => r.Kind == "private").ToList(); Assert.NotNull(a.CantBuild(now.Copy()));
        // Drag from one private room across the other: the wall between them goes.
        var h = now.Copy(); int l = h.X + h.W, y = 0; for (int x = h.X + h.W - 1; x >= h.X; x--) for (int j = h.Y; j < h.Y + h.H; j++) if (h.KindAt(x, j) == "private") { l = x; y = j; }
        Assert.Null(h.Paint("private", l, y, l + 7, y - 3)); Assert.Single(h.Rooms, r => r.Kind == "private"); var (cost, hours, back) = Hall.Change(now, h); Assert.True(hours > 0); Assert.Null(a.CantBuild(h));
    }

    [Fact]
    public void Doors_into_a_closed_courtyard_lead_nowhere()
    {
        var a = Field(); var h = Draw(("hall", 676, 200, 695, 219)); Assert.Null(h.Paint("lounge", 676, 200, 695, 209)); Assert.Null(h.Erase(683, 209, 688, 212)); Assert.Null(h.Put("door", 680, 220, 0)); Assert.Null(h.Put("door", 684, 209, 0));
        for (int x = 677; x < 683; x++) Assert.Null(h.Put("armchair", x, 200, 2)); var r = a.Judge(h); Assert.False(r.Usable); Assert.False(r.Needs.Find(n => n.Text == "Door to the planes")!.Done); Assert.Null(h.Put("door", 676, 215, 3)); Assert.False(a.Judge(h).Usable);
        Assert.Null(h.Put("door", 678, 210, 0)); Assert.True(a.Judge(h).Usable);
    }

    [Fact]
    public void Every_old_set_of_rooms_becomes_a_working_terminal()
    {
        for (int set = 0; set < 64; set++)
        {
            var a = Field(); var t = HallDesigns.Place(a.NextId++, 75, 23, 0); t.Hall = null; (t.X, t.Y) = (75, 23); t.Rooms = [.. HallDesigns.Extras.Where((_, i) => (set >> i & 1) != 0)]; a.Ground.Things.Add(t);
            var b = Aerodrome.Load(a.Save()); Assert.True(b.TerminalOpen, $"{string.Join(", ", b.Terminal!.Rooms ?? [])}: {b.Report?.Closed}"); if ((set & 7) == 7) Assert.True(b.BuiltComfort >= 3);
        }
    }

    [Fact]
    public void A_drawn_terminal_is_built_and_guests_walk_through_its_doors()
    {
        var a = Bent();
        var p = new ExecutivePlayer(a) { OnlyDesk = true }; int inside = 0; var last = new Dictionary<Party, (int x, int y)>(); double end = a.Now + 1440 * 3;
        while (a.Now < end)
        {
            a.Step(); p.Think();
            inside += Walks(a, last);
        }
        Assert.True(inside > 100, $"{inside}"); Assert.True(a.JetFlights >= 4);
    }

    /// <summary>A group that waits in this room, without the trouble of flying it in.</summary>
    static Trip Wait(Aerodrome a, int room, int people)
    {
        var t = new Trip { Id = a.NextId++, Name = "Test", Plane = "waltstream-w560", People = people, State = TripState.Booked }; a.Trips.Add(t); a.Parties.Add(new Party { Trip = t.Id, Size = people, State = PartyState.Lounge, Room = room }); return t;
    }

    [Fact]
    public void A_packed_room_is_worse_and_a_spacious_one_is_better()
    {
        var a = Field(); a.Ground.Things.Add(HallDesigns.Place(a.NextId++, 75, 23, 0, "seats", "kitchen", "quiet", "rooms")); a.GroundVersion++; var h = a.Terminal!.Hall!; Assert.Equal(3, a.Comfort); int lounge = h.Rooms.Find(r => r.Kind == "lounge")!.Id, holds = a.Report!.Holds[lounge]; Assert.Empty(a.Report.Spacious);
        Assert.True(a.Report.Chairs[lounge] >= holds); var t = Wait(a, lounge, holds); a.Step(); Assert.False(t.Packed); Assert.Equal("Normal", a.Fullness(lounge)); var u = Wait(a, lounge, 1); a.Step(); Assert.True(t.Packed && u.Packed); Assert.Equal("Packed", a.Fullness(lounge)); Assert.Equal(2, a.Felt(t)); Assert.Equal(3, a.Comfort);
        // One step for space, and never more than that.
        for (int more = 1; more <= 3; more += 2) { var wide = h.Copy(); var own = wide.Rooms.FindLast(r => r.Kind == "private")!; int x = wide.X + wide.W - 1, y = wide.Y; while (wide[x, y] != own.Id) { if (++y == wide.Y + wide.H) { y = wide.Y; x--; } } Assert.Null(wide.Build(x, y, x + more, y + 3)); var r = a.Judge(wide); Assert.Single(r.Spacious); Assert.True(wide.AreaOf(wide[x, y]) >= 20); }
        t.Packed = false; t.Spacious = true; Assert.Equal(4, a.Felt(t));
    }

    [Fact]
    public void A_room_holds_no_more_than_its_space_however_many_chairs_it_has()
    {
        var a = Bent(); var h = a.Terminal!.Hall!; int id = h[690, 203]; for (int y = 202; y <= 204; y++) for (int x = 686; x < 692; x++) if (x != 688) Assert.Null(h.Put("armchair", x, y, 0)); a.GroundVersion++; var r = a.Report!; Assert.True(r.Chairs[id] > r.Holds[id]); Assert.Equal(h.AreaOf(id) / 5, r.Holds[id]);
        // Packed, but everyone sits.
        var t = Wait(a, id, r.Holds[id] + 1); a.Step(); Assert.True(t.Packed); Assert.False(t.NoSeat);
    }

    [Fact]
    public void A_private_room_is_for_one_group()
    {
        var a = Field(); var made = HallDesigns.Place(a.NextId++, 75, 23, 0, "seats", "kitchen", "rooms"); var h = made.Hall!; var own = h.Rooms.Last(r => r.Kind == "private"); int x = h.X + h.W - 1, y = h.Y; while (h[x, y] != own.Id) if (++y == h.Y + h.H) { y = h.Y; x--; } Assert.Null(h.Build(x, y, x + 2, y + 3)); int wide = h[x, y], small = h.Rooms.First(r => r.Kind == "private" && r.Id != wide).Id, lounge = h.Rooms.Find(r => r.Kind == "lounge")!.Id;
        a.Ground.Things.Add(made); a.GroundVersion++; Assert.Contains(wide, a.Report!.Spacious); int Next(int people) { var t = Wait(a, 0, people); var p = a.Parties[^1]; p.Room = a.RoomFor(p); return p.Room; }
        Assert.Equal(wide, Next(2)); Assert.Equal(small, Next(2)); Assert.Equal(lounge, Next(2));
        // When nothing has space for all, they go where most is left and not to the nicest room.
        Wait(a, lounge, a.Report.Holds[lounge] - 2 - 3); Assert.Equal(lounge, Next(4)); var bare = h.Copy(); bare.LayRoom("concrete", x, y); Assert.Empty(a.Judge(bare).Spacious);
    }

    [Fact]
    public void Only_a_group_alone_in_a_working_terminal_feels_the_space_and_carpet_costs_by_its_share()
    {
        var a = Field(); var made = HallDesigns.Place(a.NextId++, 75, 23, 0, "seats", "kitchen", "rooms"); var h = made.Hall!; var own = h.Rooms.Last(r => r.Kind == "private"); int x = h.X + h.W - 1, y = h.Y; while (h[x, y] != own.Id) if (++y == h.Y + h.H) { y = h.Y; x--; } Assert.Null(h.Build(x, y, x + 2, y + 3)); int wide = h[x, y]; a.Ground.Things.Add(made); a.GroundVersion++;
        Trip Come() { var t = Wait(a, wide, 2); var p = a.Parties[^1]; p.State = PartyState.Entering; p.Path = [p.Pos = a.Terminal!.Center]; p.Leg = 0; a.Step(); return t; }
        var first = Come(); Assert.True(first.Spacious); Assert.Equal(a.Comfort + 1, a.Felt(first)); var second = Come(); Assert.False(second.Spacious); Assert.Equal(0, a.Cleaning);
        a.SetOpen(h.Fittings.Find(f => f.Kind == "desk")!, false); Assert.Equal(0, a.Comfort); Assert.Equal(0, a.Felt(first)); a.Parties.Clear();
        int all = h.AreaOf(wide), l = h.X + h.W - 1; while (h[l, y] != wide) l--; Assert.Null(h.Lay("carpet", l, y, l, y)); Come(); Assert.Equal(2 * 4f / all, a.Cleaning, 3);
    }

    [Fact]
    public void A_floor_is_carried_on_only_within_its_room()
    {
        var h = new Hall(); h.Build(100, 100, 109, 103); h.Line(105, 100, 105, 104); h.LayRoom("wood", 100, 100); Assert.Null(h.Build(102, 102, 112, 103)); Assert.Equal(0, h.FloorAt(111, 102)); Assert.Null(h.Build(102, 102, 103, 106)); Assert.Equal(HallPlan.Floor("wood"), h.FloorAt(102, 106));
    }

    [Fact]
    public void A_screen_with_a_door_inside_a_quiet_lounge_leads_nowhere_else()
    {
        var a = Field(); var h = HallDesigns.Place(0, 75, 23, 0, HallDesigns.Extras).Hall!; int q = h.Rooms.Find(r => r.Kind == "quiet")!.Id; for (int y = h.Y + 1; y < h.Y + h.H - 1; y++) for (int x = h.X + 2; x < h.X + h.W; x++) { var c = h.Copy(); int n = c.Fittings.Count; if (c[x, y] == q && c.Line(x, y, x + 1, y) is null && c.Put("door", x, y, 0) is null && c.Fittings.Count == n + 1) { Assert.Equal(4, a.Judge(c).Level); return; } }
        Assert.Fail("no place for it");
    }

    [Fact]
    public void Carpets_cost_cleaning_for_each_guest()
    {
        float Bill(string floor) { var a = Bent(); var h = a.Terminal!.Hall!; h.LayRoom(floor, 690, 203); a.GroundVersion++; var p = new ExecutivePlayer(a) { OnlyDesk = true }; double end = a.Now + 1440; float most = 0; while (a.Now < end) { a.Step(); p.Think(); most = MathF.Max(most, a.Cleaning); } return most; }
        Assert.Equal(0, Bill("tile")); Assert.True(Bill("carpet") > 0);
    }

    [Fact]
    public void A_plan_that_was_not_ordered_is_kept_in_the_save()
    {
        var a = Scenario.Get("terminal")!.Make("Test", "TST", 1, "field"); Assert.DoesNotContain("Sketch", a.Save()); var h = new Hall(); h.Build(1000, 300, 1009, 307); h.Line(1005, 300, 1005, 308); h.Put("door", 1002, 300, 0); a.Sketch = h;
        var again = Aerodrome.Load(a.Save()); Assert.Null(again.Terminal); Assert.Null(again.HallJob); Assert.Equal((0, 0f, 0f), Hall.Change(h, again.Sketch!)); Assert.Equal(h.Rooms.Count, again.Sketch!.Rooms.Count); Assert.Equal(a.Save(), again.Save());
    }

    [Fact]
    public void A_tile_says_why_nothing_can_be_built_there()
    {
        var a = Scenario.Get("terminal")!.Make("Test", "TST", 1, "field"); int road = Enumerable.Range(0, Grounds.Cells).First(c => a.Ground[c] == Cover.Road && c / Grounds.W < Grounds.PublicRoad); Assert.Equal("Blocked by a road.", a.Taken(road % Grounds.W, road / Grounds.W));
        var shed = a.Ground.Things.First(t => t.Kind == ThingKind.Shed); Assert.Equal("Blocked by the", a.Taken(shed.X, shed.Y)![..14]); Assert.Null(a.Taken(shed.X, shed.Y, shed.Id)); Assert.Equal("Outside your land.", a.Taken(-1, 3));
    }

    [Theory]
    [InlineData(4), InlineData(5), InlineData(1005)]
    public void Airports_of_the_live_directing_trial_are_refused_clearly(int version)
    {
        string save = Aerodrome.NewExecutive("Test", "TST", 1).Save(), now = $"{{\"Version\":{Aerodrome.SaveVersion}", theirs = save.Replace(now, $"{{\"Version\":{version}"); Assert.Contains("\"Field\":{", save);
        if (version <= Aerodrome.SaveVersion) Aerodrome.Load(theirs); else Assert.Throws<System.IO.InvalidDataException>(() => Aerodrome.Load(theirs));
        Assert.Contains("live directing trial", Assert.Throws<System.IO.InvalidDataException>(() => Aerodrome.Load(theirs.Replace("\"Field\":{", "\"Field\":{\"Live\":true,"))).Message);
    }

    /// <summary>Saves of the first version with drawn terminals: no walls, no floors, and a wall wherever two rooms meet.</summary>
    [Fact]
    public void Saves_without_walls_get_them()
    {
        var a = Field(); a.Ground.Things.Add(HallDesigns.Place(a.NextId++, 75, 23, 0, HallDesigns.Extras)); var h = a.Terminal!.Hall!; var was = h.Copy(); h.Walls = h.Floors = []; foreach (var f in h.Fittings) f.Kind = f.Kind switch { "concierge" => "desk", "buffet" => "drinks", var k => k };
        // All plain floor had the number 1, even in places that don't touch, and a change was on order.
        int hall = h.Rooms.Find(r => r.Kind == "hall")!.Id; for (int i = 0; i < h.Squares.Length; i++) if (h.Squares[i] == 1) h.Squares[i] = 200; else if (h.Squares[i] == hall) h.Squares[i] = 1; h.Rooms = [.. h.Rooms.Where(r => r.Id != hall).Select(r => r.Id == 1 ? r with { Id = 200 } : r)]; var plan = a.Terminal.Copy(); a.Jobs.Add(new Work { Id = a.NextId++, Kind = JobKind.Hall, Thing = plan, Cost = 10, Hours = 5, HoursLeft = 5 });
        var b = Aerodrome.Load(a.Save().Replace("\"Version\":5", "\"Version\":4")); Assert.Equal(was.Walls, b.HallJob!.Thing!.Hall!.Walls); Assert.Equal(was.Floors, b.HallJob.Thing.Hall.Floors); var now = b.Terminal!.Hall!; Assert.Equal(4, b.BuiltComfort); Assert.Equal(was.Walls, now.Walls); Assert.Equal(was.Floors, now.Floors); Assert.Equal(was.Fittings.Select(f => f.Kind), now.Fittings.Select(f => f.Kind)); Assert.Equal((0f, 0f), (Hall.Change(was, now).cost, Hall.Change(was, now).hours));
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
        Assert.Equal(h.Squares, t.Squares); Assert.Equal(h.Walls, t.Walls); Assert.Equal(h.Floors, t.Floors); Assert.Equal(h.Fittings.Select(f => (f.X, f.Y, f.Rot)), t.Fittings.Select(f => (f.X, f.Y, f.Rot)));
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

    [Fact]
    public void An_order_that_is_taken_up_again_keeps_its_place_and_its_price()
    {
        var a = Field(); a.Money = 50000; Assert.Null(a.OrderHall(HallDesigns.Ready(0).At(75, 23, 0).Hall!)); Assert.Null(a.OrderThing(ThingKind.Bench, 60, 30, 0)); var j = a.HallJob!; float had = a.Money;
        a.Withdraw(j); Assert.True(a.Money > had); a.Resume(j, 0); Assert.Equal(had, a.Money); Assert.Same(j, a.Jobs[0]); a.Resume(j, 0); Assert.Equal(2, a.Jobs.Count);
        // What was ahead of it may be done by the time it comes back.
        foreach (int x in new[] { 62, 64 }) Assert.Null(a.OrderThing(ThingKind.Bench, x, 30, 0)); a.PutAt(j, 2); int[] ahead = [a.Jobs[0].Id, a.Jobs[1].Id]; a.Withdraw(j); Assert.Equal(2, a.Behind(ahead)); a.Jobs.RemoveAt(0); Assert.Equal(1, a.Behind(ahead)); a.Jobs.RemoveAt(0); Assert.Equal(0, a.Behind(ahead)); a.Resume(j, a.Behind(ahead)); Assert.Same(j, a.Jobs[0]);
    }

    [Fact]
    public void A_room_drawn_a_metre_beside_the_building_joins_it()
    {
        var h = Draw(("lounge", 100, 100, 109, 105)); Assert.Equal((110, 101, 115, 104), h.Snug(111, 101, 115, 104)); Assert.Equal((115, 104, 110, 101), h.Snug(115, 104, 111, 101)); Assert.Equal((101, 99, 104, 95), h.Snug(101, 98, 104, 95)); Assert.Equal((101, 106, 104, 109), h.Snug(101, 107, 104, 109));
        Assert.Equal((110, 101, 115, 104), h.Snug(110, 101, 115, 104)); Assert.Equal((112, 101, 115, 104), h.Snug(112, 101, 115, 104)); Assert.Equal((111, 107, 115, 109), h.Snug(111, 107, 115, 109)); Assert.Equal((1, 1, 3, 3), new Hall().Snug(1, 1, 3, 3));
    }
}
