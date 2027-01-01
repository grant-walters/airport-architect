using AirportSim;
using Xunit;

/// <summary>Directing planes live, the trial: nobody gets stuck or flies into anybody, orders do what they say, and the usual game stays as it is.</summary>
public class LiveTests
{
    static Aerodrome Make(int seed = 1, int students = 3) { var a = Scenario.Get("live")!.Make("Port Merrow", "PMR", seed, "field"); a.Students = students; return a; }
    static Trip Of(Aerodrome a, Craft c) => a.Trips.First(t => t.Id == c.Trip);
    static void Until(Aerodrome a, Func<bool> done, int most = 400_000) { for (int i = 0; i < most && !done(); i++) a.Step(); Assert.True(done()); }

    [Theory]
    [InlineData(1, LiveStyle.Silent)] [InlineData(2, LiveStyle.Silent)] [InlineData(3, LiveStyle.Everybody)] [InlineData(4, LiveStyle.InOrder)] [InlineData(5, LiveStyle.Thoughtful)] [InlineData(6, LiveStyle.Silent)]
    public void Three_days_run_with_one_plane_on_the_runway_at_a_time_and_everybody_gets_away(int seed, LiveStyle style)
    {
        var a = Make(seed); var p = new LivePlayer(a, style); int flights = 0; var together = new Dictionary<(int, int), int>();
        while (a.Day <= 3)
        {
            a.Step(); p.Think(); Assert.True(a.Crafts.Count(c => c.Strip != 0 && (c.Height <= 0 || c.State is CraftState.Landing or CraftState.Touching)) <= 1);
            // Ways may cross for a moment, but nobody flies inside somebody else.
            var air = a.Crafts.Where(c => c.State is CraftState.Circuit).ToList(); foreach (var x in air) foreach (var y in air) if (x.Id < y.Id) { bool close = System.Numerics.Vector2.Distance(x.Pos, y.Pos) < 12 && Math.Abs(x.Height - y.Height) < 3; together[(x.Id, y.Id)] = close ? together.GetValueOrDefault((x.Id, y.Id)) + 1 : 0; Assert.True(together[(x.Id, y.Id)] < 15, $"day {a.Day} {a.Minute:F0} {x.Flies} and {y.Flies} fly as one"); }
            if (a.Ticks % 50 != 0) continue;
            var ground = a.Crafts.Where(c => c.State is CraftState.Taxiing or CraftState.Holding).ToList(); foreach (var x in ground) foreach (var y in ground) if (x.Id < y.Id) Assert.True(System.Numerics.Vector2.Distance(x.Pos, y.Pos) > 5, $"{x.State} and {y.State} touch");
            if (a.Minute is > 1230 or < 350) Assert.True(a.Crafts.TrueForAll(c => c.State is CraftState.Away or CraftState.Parked or CraftState.Pumping), string.Join("; ", a.Crafts.Where(c => c.State is not (CraftState.Away or CraftState.Parked or CraftState.Pumping)).Select(c => $"day {a.Day} {a.Minute:F0} {c.State} {c.Flies} told {c.Told} {c.Why} {c.Height:F0}")));      // nobody stays out for the night
        }
        foreach (var d in a.LiveDays!) flights += d.Flights; Assert.True(flights > 45, $"{flights} flights");
    }

    [Fact]
    public void One_order_settles_a_pair()
    {
        var a = Make(); Until(a, () => a.Askers.Count() == 2); var two = a.Askers.ToList(); Assert.Null(a.Order(two[0], true)); Assert.Equal(Told.Go, two[0].Told);
        int orders = a.LiveToday.Orders; Until(a, () => two[1].State is CraftState.Landing or CraftState.TakingOff or CraftState.Touching || two[1].Told == Told.Go); Assert.Equal(orders, a.LiveToday.Orders);
    }

    [Fact]
    public void A_plane_told_to_wait_on_the_ground_stays_until_it_is_cleared()
    {
        var a = Make(1, 0); Until(a, () => a.Crafts.Exists(c => c.State == CraftState.Holding)); var c = a.Crafts.First(c => c.State == CraftState.Holding); Assert.Null(a.Order(c, false));
        for (int i = 0; i < 1000; i++) a.Step(); Assert.Equal(CraftState.Holding, c.State); Assert.Contains("wait", c.Why); Assert.Null(a.Order(c, true)); Until(a, () => c.State == CraftState.TakingOff, 1500);
    }

    [Fact]
    public void A_cleared_plane_goes_around_when_the_runway_is_taken_and_says_why()
    {
        var a = Make(3); string said = ""; Craft? who = null; a.WentAround = (c, text) => { who ??= c; if (said.Length == 0) said = text; }; var p = new LivePlayer(a, LiveStyle.Everybody);
        for (int i = 0; i < 400_000 && who is null; i++) { a.Step(); p.Think(); } Assert.NotNull(who); Assert.Contains("went around:", said); Assert.Equal(CraftState.Circuit, who!.State); Assert.Equal(1, a.LiveToday.GoArounds); Assert.Contains(a.News, n => n.Text == said);
        Until(a, () => who.State != CraftState.Circuit);      // and gets down, or flies home, in the end
    }

    [Fact]
    public void Students_pay_a_little_and_count_for_neither_the_goal_nor_much_goodwill()
    {
        var a = Make(2); var p = new LivePlayer(a, LiveStyle.Thoughtful); while (a.Day == 1) { a.Step(); p.Think(); } var d = a.LiveDays![0];
        Assert.InRange(d.Touches, 20, 80); Assert.InRange(d.StudentGoodwill, 0.5f, LiveTuning.StudentGoodwillDay + 0.01f); Assert.Equal(d.Flights, a.Handled);
        var none = Make(2, 0); var q = new LivePlayer(none, LiveStyle.Thoughtful); while (none.Day == 1) { none.Step(); q.Think(); } Assert.Equal(0, none.LiveDays![0].Touches);
    }

    [Fact]
    public void Choosing_well_beats_taking_turns_and_silence()
    {
        double Lost(LiveStyle style) { double sum = 0; Parallel.For(1, 9, seed => { var a = Make(seed); var p = new LivePlayer(a, style); double mine = 0; while (a.Day == 1) { a.Step(); p.Think(); if (a.Ticks % 50 == 0) foreach (var c in a.Crafts) if (c.Due > 0 && a.Now > c.Due) mine += LivePlayer.Weight(Of(a, c)); } lock (this) sum += mine; }); return sum; }
        double best = Lost(LiveStyle.Thoughtful), turns = Lost(LiveStyle.InOrder), silent = Lost(LiveStyle.Silent); Assert.True(best < turns && turns < silent * 0.85, $"{best:F0} {turns:F0} {silent:F0}");
    }

    [Fact]
    public void A_saved_day_goes_on_the_same_way()
    {
        var a = Make(4); var p = new LivePlayer(a, LiveStyle.Thoughtful); while (a.Minute < 560) { a.Step(); p.Think(); } var b = Aerodrome.Load(a.Save()); Assert.True(b.Live);
        for (int i = 0; i < 4000; i++) { a.Step(); b.Step(); } Assert.Equal(a.Save(), b.Save());
    }

    [Fact]
    public void The_timetable_field_is_the_same_but_books()
    {
        var a = Scenario.Get("timetable")!.Make("Port Merrow", "PMR", 1, "field"); var b = Make(); Assert.False(a.Live); Assert.Equal(a.Money, b.Money); Assert.Equal(a.Locals.Count(), b.Locals.Count()); Assert.Equal(a.Ground.Things.Count, b.Ground.Things.Count);
        for (int i = 0; i < 30_000; i++) a.Step(); Assert.DoesNotContain(a.Crafts, c => c.State == CraftState.Circuit); Assert.DoesNotContain("LiveDays", a.Save());
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void A_plane_told_to_wait_and_forgotten_still_gets_away_before_night(int seed)
    {
        var a = Make(seed); var p = new LivePlayer(a, LiveStyle.Thoughtful); while (a.Minute < 900) { a.Step(); p.Think(); } var told = new HashSet<int>();
        while (a.Day == 1) { a.Step(); p.Think(); foreach (var c in a.Crafts) if (c.State == CraftState.Holding && told.Add(c.Trip)) a.Order(c, false); if (a.Minute > 1230) Assert.DoesNotContain(a.Crafts, c => c.State is CraftState.Holding or CraftState.Circuit); }
        Assert.NotEmpty(told); Assert.InRange(a.LiveDays![0].Worst, 5, 120);
    }

    [Fact]
    public void A_wait_ends_with_its_flight_and_an_idle_plane_takes_no_orders()
    {
        var a = Make(1); var p = new LivePlayer(a, LiveStyle.Silent); int idle = 0;
        while (a.Day <= 4) { a.Step(); p.Think(); if (a.Ticks % 50 != 0) continue; foreach (var c in a.Crafts) { if (a.CanOrder(c) && c.Due > 0 && c.State == CraftState.Parked) a.Order(c, false); if (c.State == CraftState.Parked && !a.Trips.Exists(t => t.Craft == c.Id && t.State == TripState.Booked)) { idle++; Assert.False(a.CanOrder(c)); Assert.NotEqual(Told.Wait, c.Told); Assert.Equal(0, c.Due); } } }
        Assert.True(idle > 0);
    }

    [Fact]
    public void A_closed_runway_takes_no_clearances()
    {
        var a = Make(2); Until(a, () => a.Crafts.Exists(c => c.State == CraftState.Circuit && a.CanOrder(c))); var c = a.Crafts.First(c => c.State == CraftState.Circuit && a.CanOrder(c));
        a.Ground.Strips[0].Closed = Closure.From; a.Ground.Strips[0].ClosedFrom = a.Now - 1; Assert.Equal("The runway is closed.", a.Order(c, true)); Assert.NotEqual(Told.Go, c.Told); Assert.Contains("closed", a.Describe(c));
    }

    [Fact]
    public void Planes_at_a_runway_that_closes_go_back_for_the_night()
    {
        var a = Make(1); var p = new LivePlayer(a, LiveStyle.Thoughtful); while (a.Minute < 900 || !a.Crafts.Exists(c => c.State == CraftState.Holding)) { a.Step(); p.Think(); }
        a.Ground.Strips[0].Closed = Closure.From; a.Ground.Strips[0].ClosedFrom = a.Now - 1; while (a.Day == 1) { a.Step(); p.Think(); } Assert.DoesNotContain(a.Crafts, c => c.State is CraftState.Holding or CraftState.Taxiing);
    }

    [Fact]
    public void Live_saves_are_refused_by_builds_that_cannot_direct_live()
    {
        string live = Make().Save(), plain = Scenario.Get("timetable")!.Make("Port Merrow", "PMR", 1, "field").Save(), mark = $"\"Version\":{Aerodrome.LiveVersions + Aerodrome.SaveVersion}";
        Assert.Contains(mark, live); Assert.Contains($"\"Version\":{Aerodrome.SaveVersion},", plain); Assert.True(Aerodrome.Load(live).Live);
        Assert.True(Aerodrome.Load(live.Replace(mark, "\"Version\":4")).Live);      // from live trial 1
        Assert.Throws<InvalidDataException>(() => Aerodrome.Load(live.Replace(mark, $"\"Version\":{Aerodrome.LiveVersions + Aerodrome.SaveVersion + 1}")));
        Assert.Throws<InvalidDataException>(() => Aerodrome.Load(live.Replace("\"Live\":true,", "")));      // what a build that doesn't know the field sees
    }
}
