using System.Numerics;
using AirportSim;
using Xunit;
using Xunit.Abstractions;

namespace AirportSim.Tests;

public class DrivingTests(ITestOutputHelper log)
{
    static bool Paved(Vector2 p)
    {   // the same rectangles that the game paves. The body may hang over the edge a little, but not into the terminal.
        if (p.X is > 0 and < Layout.W && p.Y is > 0 and < Layout.H) return false;
        bool In(float a, float b, float c, float d) => p.X > a - 0.8f && p.X < c + 0.8f && p.Y > b - 0.8f && p.Y < d + 0.8f;
        return In(-12, -80, 172, 0) || In(-30, 1, -9, 40) || In(-9, -8, -1, 52) || In(161, -8, 169, 52) || In(-9, -8, 169, 0);
    }
    static DriveSpace Space() { var s = new DriveSpace { Open = Paved }; foreach (var m in Driving.Masts(4)) s.Posts.Add((m, 1.15f)); return s; }

    static Driver Trip(Driver d, Vector2 from, Vector2 to, DriveSpace space)
    {
        d.Go(Driving.Lane(from, to), to, Driving.Facing(to), space); return d;
    }

    public static TheoryData<VehicleKind, int> Jobs() { var t = new TheoryData<VehicleKind, int>(); foreach (var k in Enum.GetValues<VehicleKind>()) for (int s = 0; s < 4; s++) t.Add(k, s); return t; }

    [Theory, MemberData(nameof(Jobs))]
    public void Vehicles_drive_to_a_stand_and_back_without_hitting_a_pole_or_leaving_the_paving(VehicleKind kind, int stand)
    {
        var shape = VehicleShape.Of(kind); var space = Space(); var d = new Driver(shape); float x = Layout.StandX(stand);
        // The depot is full of other vehicles, so it has to fit between two of them.
        int bay = (int)kind * 3 + stand; var home = Driving.Bay(bay);
        for (int n = 0; n < 10; n++) if (n != bay) for (float e = -3; e < 5; e += 1.6f) space.Posts.Add((Driving.Bay(n) - new Vector2(e, 0), VehicleShape.FuelTruck.Half));
        Vector2[] stops = kind switch { VehicleKind.FuelTruck => [new(x - 12, -23)], VehicleKind.BagCart => [new(x - 5.5f, -40), new(60, -1.8f), new(x - 5.5f, -20), new(-2, 20), new(162, 34.5f)], _ => [new(x, -7.5f)] };
        d.Put(home, new(-1, 0)); var at = home;
        foreach (var to in stops.Append(home))
        {
            Trip(d, at, to, space); at = to;
            log.WriteLine($"{kind} to {to}: {d.Left:F0} m, clear {d.Clear}");
            Assert.True(d.Clear, $"No clear way to {to}");
            for (int i = 1; i < d.Path.Count; i++)
            {
                Assert.True(space.Fits(shape, d.Path[i]) || i < 8, $"Hits something at {d.Path[i].At} on the way to {to}");
                float gap = Vector2.Distance(d.Path[i].At, d.Path[i - 1].At), turn = MathF.Abs(d.Path[i].Angle - d.Path[i - 1].Angle);
                Assert.True(turn <= gap / shape.Turn * 1.15f + 0.03f, $"Turns on the spot at {d.Path[i].At}: {turn} in {gap} m");
            }
            for (int i = 0; i < 2000 && d.Left > 0.01f; i++) d.Advance(0.1f, 1);
            Assert.True(Vector2.Distance(d.Middle, to) < 0.3f, $"Stopped at {d.Middle}, not {to}");
        }
    }

    [Fact]
    public void A_called_off_trip_turns_round_without_a_jump()
    {
        var d = new Driver(VehicleShape.FuelTruck); var space = Space(); d.Put(new(-12, 6), new(1, 0)); Trip(d, new(-12, 6), new(128, -23), space);
        for (int i = 0; i < 60; i++) d.Advance(0.1f, 1);
        var was = d.Middle; 
        d.Go(Driving.Lane(was, new(8, -23)), new Vector2(8, -23), Driving.Facing(new(8, -23)), space, cut: true);
        for (int i = 0; i < 2000 && d.Left > 0.01f; i++) { d.Advance(0.05f, 1); Assert.True(Vector2.Distance(was, d.Middle) < 1.6f, $"Jumped from {was} to {d.Middle}"); was = d.Middle; }
        Assert.True(Vector2.Distance(d.Middle, new(8, -23)) < 0.3f, $"Ended at {d.Middle}");
    }

    [Fact]
    public void A_fire_truck_backs_into_its_station()
    {
        var d = new Driver(VehicleShape.FireTruck); d.Put(new(40, -110), new(1, 0));
        d.Go([new(40, -110), new(-62, -76)], new Vector2(-62, -40), [new(0, -1)], new DriveSpace(), backIn: true);
        for (int i = 0; i < 3000 && d.Left > 0.01f; i++) d.Advance(0.1f, 1);
        Assert.True(Vector2.Distance(d.Middle, new(-62, -40)) < 0.3f); Assert.True(d.Now.Face.Y < -0.99f);
    }

    [Fact]
    public void Looking_only_nearby_gives_the_same_gaps_as_checking_every_vehicle()
    {
        var r = new Random(5); var all = new List<Vehicle>(); var traffic = new Traffic(); int slowed = 0;
        for (int i = 0; i < 300; i++) all.Add(new Vehicle { Pos = new(r.NextSingle() * 180 - 20, r.NextSingle() * 24 - 12), Face = r.Next(2) == 0 ? new(1, 0) : new(0, 1) });
        foreach (var v in all) if (r.Next(5) > 0) v.Route.Add(new(500, 0));
        for (int t = 0; t < 50; t++)
        {
            traffic.Gather(all);
            for (int n = all.Count - 1; n >= 0; n--)
            {
                var v = all[n]; float slow = 1; foreach (var o in all) if (o != v && Traffic.Behind(v, o, v.Face) is < 1 and var p) { slow = p; break; }
                Assert.Equal(slow, traffic.Pace(all, n, v.Face)); if (slow < 1) slowed++;
                v.Pos += v.Face * (0.8f * slow); traffic.Moved(n, v.Pos);
            }
        }
        Assert.True(slowed > 100);
    }

    [Fact]
    public void Vehicles_that_follow_each_other_keep_apart()
    {
        List<Driver> all = [new(VehicleShape.FuelTruck), new(VehicleShape.BagCart), new(VehicleShape.Tug)]; var way = new RightOfWay();
        for (int i = 0; i < 3; i++) { all[i].Put(new(-i * 9, 0), new(1, 0)); all[i].Go([all[i].Now.At, new(200 - i * 9, 0)], null, [], new DriveSpace()); }
        for (int t = 0; t < 600; t++)
        {   // the first one crawls
            way.Decide(0.05f, all, []); for (int i = 0; i < 3; i++) all[i].Advance(0.05f, i == 0 ? t / 1200f : 1);
            for (int i = 0; i < 2; i++) Assert.True(all[i].Middle.X - all[i + 1].Middle.X > (i == 0 ? 6.5f : 5), $"Too close at step {t}: {all[i].Middle.X} and {all[i + 1].Middle.X}");
        }
        Assert.True(all[2].Middle.X > 60);
    }

    [Fact]
    public void Planning_on_another_core_never_makes_a_vehicle_jump()
    {
        var d = new Driver(VehicleShape.BagCart); var space = Space(); d.Put(Driving.Bay(0), new(-1, 0)); var clock = System.Diagnostics.Stopwatch.StartNew(); var was = d.Middle; var at = Driving.Bay(0);
        Vector2[] stops = [new(14.5f, -40), new(60, -1.8f), new(134.5f, -20), new(162, 34.5f)];
        foreach (var to in stops)
        {
            d.Go(Driving.Lane(at, to), to, Driving.Facing(to), space, cut: true, aside: true);
            for (int i = 0; i < 100; i++) { d.Advance(0.05f, 1); Assert.True(Vector2.Distance(was, d.Middle) < 2.2f); was = d.Middle; if (i % 10 == 0) Thread.Sleep(3); }
            at = d.Middle;
        }
        for (int i = 0; i < 4000 && d.Left > 0.01f; i++)
        {
            d.Advance(0.05f, 1); Assert.True(Vector2.Distance(was, d.Middle) < 2.2f); was = d.Middle;
            if (d.Left > 1e9f) { Thread.Sleep(5); if (clock.Elapsed.TotalSeconds < 60) i--; }      // still planning, which can wait for a free core while other tests run
        }
        Assert.True(Vector2.Distance(d.Middle, stops[^1]) < 0.3f, $"Stopped at {d.Middle}");
    }

    static bool Hit(Driver a, Driver b)
    {
        var space = new DriveSpace(); var f = b.Now.Face; for (float x = b.Shape.Half - b.Shape.Back; x <= b.Shape.Front - b.Shape.Half; x += 0.8f) space.Posts.Add((b.Now.At + f * x, b.Shape.Half - 0.05f));
        return !space.Fits(a.Shape, a.Now);
    }

    [Theory, InlineData(0), InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6), InlineData(7), InlineData(8), InlineData(9)]
    public void Vehicles_give_way_at_a_crossing_and_all_get_through(int seed)
    {
        // From four sides at once, straight on or turning. Even seeds are one from each side, odd ones a jam three deep.
        int deep = seed % 2 == 0 ? 1 : 3;
        var r = new Random(seed); var all = new List<Driver>(); var way = new RightOfWay(); VehicleShape[] kinds = [VehicleShape.FuelTruck, VehicleShape.BagCart, VehicleShape.Tug];
        for (int side = 0; side < 4; side++) for (int k = 0; k < deep; k++)
        {
            Vector2 Turn(Vector2 p, int n) { for (int i = 0; i < n; i++) p = new(-p.Y, p.X); return p; }
            var d = new Driver(kinds[r.Next(3)]); float far = 25 + k * 14 + r.NextSingle() * 4; int to = (side + 1 + r.Next(3)) % 4;
            var from = Turn(new(far, -2), side); var middle = Turn(new(2, -2), side); d.Put(from, Turn(new(-1, 0), side));
            var end = Turn(new(90 + k * 12, 2), to); var turn = Turn(new(2, 2), to);
            d.Go([from, (to - side + 4) % 4 == 2 ? Turn(new(0, -2), side) : new(MathF.Abs(from.X) > MathF.Abs(from.Y) ? turn.X : middle.X, MathF.Abs(from.X) > MathF.Abs(from.Y) ? middle.Y : turn.Y), end], null, [], new DriveSpace()); all.Add(d);
        }
        int hits = 0, t = 0;
        for (; t < 6000 && all.Exists(d => d.Left > 0.1f); t++)
        {
            way.Decide(0.05f, all, []); foreach (var d in all) d.Advance(0.05f, 1);
            for (int i = 0; i < all.Count; i++) for (int j = i + 1; j < all.Count; j++) if (all[i].Left > 0.5f && all[j].Left > 0.5f && Hit(all[i], all[j])) hits++;
        }
        log.WriteLine($"{t * 0.05f:F0} s, touching {hits} steps, gave up {way.GaveUp}");
        Assert.True(t < 6000, "Someone is stuck"); Assert.Equal(0, way.GaveUp); Assert.True(hits <= (deep == 1 ? 0 : 20), $"Touched for {hits} steps");      // in a jam a bumper may brush past another for a moment
    }

    [Fact]
    public void Vehicles_brake_for_people_but_a_crowd_cannot_hold_them_for_ever()
    {
        var d = new Driver(VehicleShape.FuelTruck); var way = new RightOfWay(); List<Driver> all = [d]; d.Put(new(0, 0), new(1, 0)); d.Go([d.Now.At, new(100, 0)], null, [], new DriveSpace());
        float y = -6; float stopped = 0;
        for (int t = 0; t < 400; t++)
        {   // one person walks across in front of it
            if (d.Middle.X > 15) y += 1.3f * 0.05f; Crosser[] who = [new(new(40, y), 0.6f, 8)];
            way.Decide(0.05f, all, who); d.Advance(0.05f, 1); if (d.Speed < 0.2f && t > 40) stopped += 0.05f;
            var space = new DriveSpace(); space.Posts.Add((new(40, y), 0.25f)); Assert.True(space.Fits(d.Shape, d.Now), $"Ran into someone at {d.Middle}");
        }
        Assert.True(d.Middle.X > 60 && stopped < 8, $"Stopped {stopped} s and got to {d.Middle.X}");
        // a line of people that never ends
        d.Put(new(0, 0), new(1, 0)); d.Go([d.Now.At, new(100, 0)], null, [], new DriveSpace()); var line = Enumerable.Range(-5, 11).Select(i => new Crosser(new(40, i), 0.6f, 8)).ToArray(); int steps = 0;
        for (; d.Left > 0.5f && steps < 2000; steps++) { way.Decide(0.05f, all, line); d.Advance(0.05f, 1); }
        Assert.InRange(steps * 0.05f, 12, 45);
    }
}
