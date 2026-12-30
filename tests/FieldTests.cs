using System.Numerics;
using AirportSim;
using Xunit;

/// <summary>The first stage: requests, leases, planes on a dirt strip, builders and money.</summary>
public class FieldTests
{
    static Aerodrome New(int seed = 1) => Aerodrome.New("Port Merrow", "PMR", seed);
    static void Until(Aerodrome a, double minute, FieldPlayer? p = null, Action? each = null) { while (a.Now < minute) { a.Step(); p?.Think(); each?.Invoke(); } }
    static IEnumerable<int> Row(int x0, int x1, int y) => Enumerable.Range(x0, x1 - x0 + 1).Select(x => Grounds.At(x, y));
    static IEnumerable<int> Col(int x, int y0, int y1) => Enumerable.Range(y0, y1 - y0 + 1).Select(y => Grounds.At(x, y));
    static List<int> FirstTaxiway => [.. Row(50, 71, 15), .. Col(71, 12, 14)];
    static Trip FirstVisitor(Aerodrome a) { while (!a.Asking.Any(t => t.Visitor && a.Clashes(t).Count == 0)) a.Step(); return a.Asking.First(t => t.Visitor && a.Clashes(t).Count == 0); }

    [Fact]
    public void Starts_as_the_design_says()
    {
        var a = New();
        Assert.Equal(6000, a.Money); Assert.Equal(4, a.Ground.Things.Count(t => t.Kind == ThingKind.TieDown)); Assert.Single(a.Ground.Things, t => t.Kind == ThingKind.Pump);
        Assert.Equal(2, a.Locals.Count()); Assert.Single(a.Trucks); Assert.Single(a.Ground.Strips); Assert.False(a.Ground.Strips[0].AllPaved);
        Assert.DoesNotContain(a.Alerts(), x => x.Bad); Assert.Equal(2, a.Alerts().Count);     // only the two pilots who want to lease Assert.All(a.Ground.Things, t => Assert.Null(a.Ground.Lacks(t)));
        Assert.Null(a.Ground.Strips[0].CantUse(FieldPlane.Get("guzzy-127"))); Assert.Null(a.Ground.Strips[0].CantUse(FieldPlane.Get("guzzy-tacoma"))); Assert.NotNull(a.Ground.Strips[0].CantUse(FieldPlane.Get("bybelcraft-jack-air")));
    }

    [Fact]
    public void A_landing_pays_at_once_and_rolls_back_along_the_runway()
    {
        var a = New(); var t = FirstVisitor(a); Assert.Null(a.Approve(t)); Assert.Equal(TripState.Booked, t.State);
        while (!t.Moves[0].Started) a.Step();
        var c = a.Crafts.Find(c => c.Trip == t.Id)!; while (c.State == CraftState.Circling) a.Step();
        float before = a.Today.Sums[(int)MoneyKind.Landing]; while (c.Height > 0) a.Step();
        Assert.Equal(before + t.Type.LandingFee, a.Today.Sums[(int)MoneyKind.Landing]);
        float furthest = c.Pos.X; while (c.Strip != 0) { a.Step(); furthest = MathF.Max(furthest, c.Pos.X); }
        Assert.True(furthest - c.Pos.X > 80, "it should have come back along the runway");
        while (c.State is not CraftState.Parked) a.Step();
        Assert.Equal(t.Spot, c.At); int takeoffs = a.Today.Takeoffs; float landing = a.Today.Sums[(int)MoneyKind.Landing];
        while (t.State != TripState.Over) a.Step();
        Assert.True(a.Today.Takeoffs > takeoffs || a.Day > 1); if (a.Day == 1) Assert.Equal(landing + (a.Today.Landings - 1) * 0, a.Today.Sums[(int)MoneyKind.Landing]);
    }

    [Fact]
    public void A_taxiway_frees_the_runway_sooner()
    {
        var a = New(); var t = FirstVisitor(a); double before = t.Moves[0].Takes;
        Assert.Null(a.OrderSurface(FirstTaxiway, Cover.DirtTaxiway)); Assert.Null(a.Approve(t)); a.Decline(t);
        while (a.Jobs.Count > 0) a.Step();
        var u = FirstVisitor(a); Assert.True(u.Moves[0].Takes < before || u.Plane != t.Plane, $"{u.Moves[0].Takes} against {before}");
        Assert.InRange(u.Moves[0].Takes, 5, 10);
    }

    [Theory, InlineData(1), InlineData(2), InlineData(5), InlineData(9)]
    public void Planes_never_share_the_runway_or_run_into_each_other(int seed)
    {
        var a = New(seed); var p = new FieldPlayer(a); int landings = 0; double stuck = 0;
        Until(a, 1440 * 7, p, () =>
        {
            if (a.Ticks % 5 != 0) return;
            foreach (var s in a.Ground.Strips)
            {
                Assert.True(a.Crafts.Count(c => c.Strip == s.Id) + a.Trucks.Count(t => t.Strip == s.Id) <= 1);
                Assert.True(a.Crafts.Count(c => c.Height < 1 && c.Moves && s.Covers(Grounds.CellOf(c.Pos).x, Grounds.CellOf(c.Pos).y)) <= 1);
            }
            var moving = a.Crafts.Where(c => c.Moves && c.Height < 1).ToList();
            for (int i = 0; i < moving.Count; i++) for (int k = i + 1; k < moving.Count; k++) Assert.True(Vector2.Distance(moving[i].Pos, moving[k].Pos) > 9, $"day {a.Day} {Planner.Clock(a.Minute)}: {a.Describe(moving[i])} / {a.Describe(moving[k])}");
            stuck = moving.Exists(c => c.Speed == 0 && c.State == CraftState.Taxiing) ? stuck + 0.1 : 0; Assert.True(stuck < 60);
            landings = a.Handled;
        });
        Assert.True(landings > 60, $"only {landings}"); Assert.DoesNotContain(a.Crafts, c => c.Pilot == 0 && c.State == CraftState.Away);
    }

    [Fact]
    public void Same_start_and_choices_give_the_same_days_even_through_a_save()
    {
        Aerodrome a = New(4), b = New(4); var pa = new FieldPlayer(a); var pb = new FieldPlayer(b);
        Until(a, 1440 * 2, pa); Until(b, 1440 * 2, pb); Assert.Equal(a.Save(), b.Save());
        // Without a player from here on, one goes through a save every couple of hours, in the middle of whatever is moving.
        for (int i = 1; i <= 12; i++)
        {
            foreach (var x in new[] { a, b }) foreach (var t in x.Asking.ToList()) x.Approve(t);
            Until(a, 1440 * 2 + i * 107); Until(b, 1440 * 2 + i * 107); Assert.Equal(a.Save(), b.Save()); b = Aerodrome.Load(b.Save());
        }
    }

    [Fact]
    public void Declining_is_free_but_ignoring_is_not()
    {
        var a = New(); var t = FirstVisitor(a); float before = a.Goodwill; a.Decline(t); Assert.Equal(before, a.Goodwill);
        var u = FirstVisitor(a); double asked = a.Now; before = a.Goodwill; while (u.State == TripState.Asking) a.Step();
        Assert.True(a.Goodwill < before); Assert.InRange(a.Now - u.Asked, u.Ahead ? 170 : 29, u.Ahead ? 181 : 31);
    }

    [Fact]
    public void Clashes_are_named_and_another_time_is_found()
    {
        var a = New(); var t = FirstVisitor(a); a.Approve(t); var u = FirstVisitor(a);
        double gap = u.Moves[1].At - u.Moves[0].At; u.Moves[0].At = t.Moves[0].At; u.Moves[1].At = u.Moves[0].At + gap; u.Flex = 200;
        Assert.Contains(a.Clashes(u), c => c.Contains(t.Name)); var o = a.NearestFree(u); Assert.NotNull(o); Assert.NotEqual(t.Moves[0].At, o.First);
        Assert.Contains(u.Name, a.Offer(u)); Assert.Equal(TripState.Booked, u.State); Assert.Equal(o.First, u.Moves[0].At); Assert.Empty(a.Clashes(u));
    }

    [Fact]
    public void Leases_fly_in_and_pay_rent_at_midnight()
    {
        var a = New(); var p = a.Waiting.First(p => !p.WantsHangar); var spot = a.FreeHomes.First();
        Assert.NotNull(a.CantLease(a.Waiting.First(p => p.WantsHangar), spot)); Assert.Null(a.Lease(p, spot)); float rent = a.RentPerDay;
        while (a.Crafts.Find(c => c.Pilot == p.Id) is not { State: CraftState.Parked }) a.Step();
        Assert.Equal(1, a.Day); Assert.Equal(0, a.Today.Sums[(int)MoneyKind.Rent]); Until(a, 1441); Assert.Equal(rent, a.Books[^2].Sums[(int)MoneyKind.Rent]); Assert.Equal(-90, a.Books[^2].Sums[(int)MoneyKind.Wages]);
        Assert.Null(a.Evict(p)); Assert.Equal(0, spot.Pilot); Assert.DoesNotContain(a.Crafts, c => c.Pilot == p.Id);
    }

    [Fact]
    public void Nobody_flies_after_dark()
    {
        var a = New(3); var p = new FieldPlayer(a);
        Until(a, 1440 * 4, p, () => { if (a.Minute is > FieldTuning.Dusk + 30 or < FieldTuning.Dawn - 30) Assert.DoesNotContain(a.Crafts, c => c.State is CraftState.Landing or CraftState.TakingOff); });
    }

    // ---- Building ----

    static double TimeToBuild(int trucks, Func<Aerodrome, string?> order) { var a = New(); a.Money = 50_000; for (int i = 1; i < trucks; i++) Assert.Null(a.BuyTruck()); Assert.Null(order(a)); double from = a.Now; while (a.Jobs.Count > 0) { a.Step(); Assert.True(a.Now < from + 3000); } return a.Now - from; }

    [Fact]
    public void More_builders_finish_sooner_up_to_the_most_a_job_can_use()
    {
        Func<Aerodrome, string?> hangar = a => a.OrderThing(ThingKind.Hangar, 55, 20, 0), bench = a => a.OrderThing(ThingKind.Bench, 55, 20, 0);
        double one = TimeToBuild(1, hangar), two = TimeToBuild(2, hangar), three = TimeToBuild(3, hangar), five = TimeToBuild(5, hangar);
        Assert.InRange(one, 350, 390); Assert.InRange(two, one * 0.45, one * 0.62); Assert.True(three < two); Assert.InRange(five, three - 3, three + 3);
        Assert.InRange(TimeToBuild(1, bench), 5, 25);
    }

    [Fact]
    public void For_work_indoors_the_truck_stays_outside()
    {
        var a = New(); Assert.Null(a.OrderDesk()); while (a.Trucks[0].State != BuilderState.Working) a.Step();
        var (x, y) = Grounds.CellOf(a.Trucks[0].Pos); Assert.False(a.Shed.Covers(x, y)); Assert.True(a.Trucks[0].WalkLeft > 0); Assert.Equal(0, a.BuildersOn(a.Jobs[0]));
        while (a.Jobs.Count > 0) a.Step(); Assert.True(a.Shed.Desk); Assert.Null(a.Hire(true)); Assert.True(a.AutoLocals);
    }

    [Fact]
    public void Paving_at_night_leaves_the_day_open()
    {
        var a = New(); a.Money = 50_000; a.BuyTruck(); var s = a.Ground.Strips[0]; Assert.Null(a.OrderPaving(s, Closure.Nights)); double done = a.DoneAt(a.Jobs[0].HoursLeft, 8, Closure.Nights, 0); var p = new FieldPlayer(a);
        while (a.Jobs.Exists(j => j.Kind == JobKind.Pave))
        {
            a.Step(); p.Think(); if (a.Minute is > FieldTuning.Dawn and < FieldTuning.Dusk) Assert.False(s.ClosedAt(a.Now));
            if (s.ClosedAt(a.Now)) Assert.DoesNotContain(a.Crafts, c => c.State == CraftState.Landing && c.Height > 0);
            Assert.True(a.Day < 9);
        }
        Assert.True(s.AllPaved); Assert.Equal(Closure.Open, s.Closed); Assert.True(a.Handled > 5); Assert.InRange(a.Now, done - 60, done + 200);
    }

    [Fact]
    public void Closing_the_runway_lists_who_it_hits_and_they_can_be_moved()
    {
        var a = New(); var t = FirstVisitor(a); a.Approve(t); var s = a.Ground.Strips[0];
        var hit = a.Affected(s, a.Now, t.Moves[0].At + 5); Assert.Contains(t, hit); Assert.Empty(a.Affected(s, a.Now, a.Now + 1));
        a.Close(s, Closure.From, a.Now); Assert.True(s.ClosedAt(a.Now)); Assert.Contains(a.Clashes(t), c => c.Contains("closed")); Assert.Contains(a.Alerts(), x => x.Text.Contains("still set to close"));
        float before = a.Goodwill; Assert.Null(a.Cancel(t)); Assert.True(a.Goodwill < before); a.Close(s, Closure.Open); Assert.False(s.ClosedAt(a.Now));
    }

    [Fact]
    public void A_place_no_plane_can_reach_says_so()
    {
        var a = New(); a.Money = 9000; Assert.Null(a.OrderThing(ThingKind.TieDown, 70, 25, 0)); while (a.Jobs.Count > 0) a.Step();
        Assert.Contains(a.Alerts(), x => x.Text.Contains("must touch a taxiway")); Assert.DoesNotContain(a.Asking, t => a.CantApprove(t) is null && t.Spot == a.Ground.Things[^1].Id);
        Assert.NotNull(a.OrderThing(ThingKind.Hangar, 50, 11, 0)); Assert.NotNull(a.OrderThing(ThingKind.Hangar, 40, 16, 0)); Assert.NotNull(a.OrderThing(ThingKind.Hangar, 131, 20, 0));
    }

    [Fact]
    public void Runways_are_drawn_lengthened_and_have_limits()
    {
        var a = New(); a.Money = 90_000; var s = a.Ground.Strips[0];
        Assert.NotNull(a.OrderStrip(new Strip { X = 60, Y = 20, Length = 10 })); Assert.NotNull(a.OrderStrip(new Strip { X = 60, Y = 9, Length = 30, Upright = false }));
        Assert.Null(a.OrderStrip(new Strip { X = 90, Y = 3, Length = 29, Upright = true })); Assert.Null(a.OrderLonger(s, 5, false)); Assert.Null(a.OrderThing(ThingKind.Bench, 60, 25, 0));
        while (a.Jobs.Count > 0) { a.Step(); foreach (var t in a.Asking.ToList()) a.Approve(t); }
        Assert.Equal(2, a.Ground.Strips.Count); Assert.Equal(45, s.Length); Assert.Equal(45, s.Paved.Length); Assert.Equal(1, a.OrderLonger(s, 3, true) is null ? 1 : 0);
    }

    [Fact]
    public void Calling_work_off_returns_what_is_left()
    {
        var a = New(); a.OrderThing(ThingKind.Hangar, 55, 20, 0); a.Withdraw(a.Jobs[0]); Assert.Equal(6000, a.Money);
        a.OrderThing(ThingKind.Hangar, 55, 20, 0); while (a.Jobs[0].Progress < 0.5f) a.Step(); float before = a.Money; a.Withdraw(a.Jobs[0]); Assert.InRange(a.Money - before, 700, 800);
        while (a.Trucks[0].State != BuilderState.Idle || Vector2.Distance(a.Trucks[0].Pos, a.Shed.Center) > 20) a.Step();
    }

    [Fact]
    public void A_moved_tie_down_takes_its_plane_along()
    {
        var a = New(); var home = a.Ground.Find(a.Locals.First().Home)!; Assert.Null(a.OrderMove(home.Id, 41, 13, 2)); while (a.Jobs.Count > 0) a.Step();
        Assert.Equal((41, 13), (home.X, home.Y)); foreach (var c in a.Crafts.Where(c => c.At == home.Id)) Assert.Equal(home.Center, c.Pos); Assert.Null(a.Ground.Lacks(home));
    }

    [Fact]
    public void The_stage_takes_about_as_long_as_planned()
    {
        var days = new int[6];
        Parallel.For(0, 6, i => { var a = New(i + 1); var p = new FieldPlayer(a); while (a.Day < 20 && !(a.Ticks % 600 == 0 && a.NextStage().All(r => r.Done))) { a.Step(); p.Think(); } days[i] = a.Day; });
        Assert.InRange(days.Average(), 9, 14); Assert.All(days, d => Assert.InRange(d, 8, 16));
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4)]
    public void Somebody_asks_often_enough_to_keep_the_day_interesting(int seed)
    {
        var a = New(seed); var p = new FieldPlayer(a); double worst = 0;
        Until(a, 1440 * 8, p, () => { if (a.Minute > FieldTuning.Dawn + 60 && a.Minute < FieldTuning.Dusk - 160 && !a.Asking.Any()) worst = Math.Max(worst, a.Now - a.LastAsked); });
        Assert.InRange(worst, 0, 150);      // 120 game minutes are one minute of play at 10x
    }

    [Fact]
    public void A_planned_taxiway_can_be_tried_out_without_building_it()
    {
        var a = New(); string before = a.Save(); double now = a.LandingMinutes(), then = a.LandingMinutes(FirstTaxiway);
        Assert.True(then < now, $"{then} against {now}"); Assert.Equal(before, a.Save()); Assert.Equal(now, a.LandingMinutes());
    }

    [Fact]
    public void Buildings_can_be_planned_beside_a_taxiway_that_is_only_ordered()
    {
        var a = New(); var t = new Thing { Kind = ThingKind.Hangar, X = 60, Y = 16 }; Assert.False(a.WillReach(t));
        Assert.Null(a.OrderSurface(FirstTaxiway, Cover.DirtTaxiway)); Assert.True(a.WillReach(t)); Assert.NotNull(a.Ground.Lacks(t));
    }
}
