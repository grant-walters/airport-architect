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
    static Trip FirstVisitor(Aerodrome a) { while (!a.Asking.Any(t => t.Visitor && a.Clashes(t).Count == 0)) a.Step(); var v = a.Asking.First(t => t.Visitor && a.Clashes(t).Count == 0); v.Care = Care.Nothing; return v; }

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
        var a = New(); var t = FirstVisitor(a); double before = t.Moves[0].Lead + t.Moves[0].Takes;
        Assert.Null(a.OrderSurface(FirstTaxiway, Cover.DirtTaxiway)); Assert.Null(a.Approve(t)); a.Decline(t);
        while (a.Jobs.Count > 0) a.Step();
        var u = FirstVisitor(a); Assert.True(u.Moves[0].Lead + u.Moves[0].Takes < before || u.Plane != t.Plane, $"{u.Moves[0].Takes} against {before}");
        Assert.InRange(u.Moves[0].Takes, 2, 6);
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
        var u = FirstVisitor(a); double given = u.Deadline - u.Asked; before = a.Goodwill; while (u.State == TripState.Asking) a.Step();
        Assert.True(a.Goodwill < before); Assert.InRange(a.Now - u.Asked, given - 1, given + 1);
    }

    [Fact]
    public void Clashes_are_named_and_another_time_is_found()
    {
        var a = New(); var t = FirstVisitor(a); a.Approve(t); var u = FirstVisitor(a);
        double gap = u.Moves[1].At - u.Moves[0].At; if (t.Moves[0].Started) { t = Visit(a, a.Now + 150, a.Now + 240); t.Moves[0].At = Math.Ceiling(t.Moves[0].At / 5) * 5; Assert.Null(a.Approve(t)); } u.Moves[0].At = t.Moves[0].At; u.Moves[1].At = u.Moves[0].At + gap; u.Flex = 200;
        Assert.Contains(a.Clashes(u), c => c.Contains(t.Name)); var o = a.NearestFree(u); Assert.NotNull(o); Assert.NotEqual(t.Moves[0].At, o.First);
        u.Limit = 3; Assert.True(a.Propose(u, o.First, o.Second).yes); Assert.Equal(TripState.Booked, u.State); Assert.Equal(o.First, u.Moves[0].At); Assert.Empty(a.Clashes(u));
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
        a.Close(s, Closure.From, a.Now); Assert.True(s.ClosedAt(a.Now)); Assert.Contains(a.Clashes(t), c => c.Contains("closed")); Assert.Contains(a.Alerts(), x => x.Text.Contains("no work is planned"));
        float before = a.Goodwill; Assert.Null(a.Cancel(t)); Assert.True(a.Goodwill < before); a.Close(s, Closure.Open); Assert.False(s.ClosedAt(a.Now));
    }

    [Fact]
    public void A_place_no_plane_can_reach_says_so()
    {
        var a = New(); a.Money = 9000; Assert.Null(a.OrderThing(ThingKind.TieDown, 70, 25, 0)); while (a.Jobs.Count > 0) a.Step();
        Assert.Contains(a.Alerts(), x => x.Text.Contains("No taxiway access")); Assert.DoesNotContain(a.Asking, t => a.CantApprove(t) is null && t.Spot == a.Ground.Things[^1].Id);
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
        a.OrderThing(ThingKind.Hangar, 55, 20, 0); while (a.Jobs[0].Progress < 0.5f) a.Step(); float before = a.Money; a.Withdraw(a.Jobs[0]); Assert.InRange(a.Money - before, 535, 615);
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
        Assert.InRange(days.Average(), 5.5, 9);      // higher rents make it a little shorter, which is fine
        Assert.All(days, d => Assert.InRange(d, 5, 10));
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

    // ---- Tight schedules, on a field like one a player built ----

    static string Where(Craft c) => $"plane {c.Id} {c.State} at {c.Pos} going {c.Heading:F1} at {c.Speed:F1} m/s, route {string.Join(' ', c.Route.Select(r => r < Grounds.Cells ? $"{r % Grounds.W},{r / Grounds.W}" : "runway"))}, now {c.Along}, lets {string.Join(' ', c.Lets.Select(g => $"{g.To}@{g.At}-{g.Until}"))}";
    static void NoCrashes(Aerodrome a)
    {
        var moving = a.Crafts.Where(c => c.Moves && c.Height < 1).ToList();
        for (int i = 0; i < moving.Count; i++) for (int k = i + 1; k < moving.Count; k++) Assert.True(Vector2.Distance(moving[i].Pos, moving[k].Pos) > 8.9f, $"{Planner.Clock(a.Minute)}: {Where(moving[i])} / {Where(moving[k])}");
        foreach (var s in a.Ground.Strips) Assert.True(a.Crafts.Count(c => c.Strip == s.Id) <= 1);
        foreach (var c in a.Crafts.Where(c => c.State == CraftState.TakingOff && c.Speed < 1)) if (a.Ground.Strips.Find(s => s.Id == c.Strip) is { } from) Assert.False(from.DarkAt(a.Minute + 15) && from.DarkAt(a.Minute - 15), Where(c));
    }

    [Fact]
    public void A_taxiing_plane_does_not_hold_up_everyone_else()
    {
        var a = TightRun.Field(); var trips = TightRun.Book(a, 16, 16); Assert.Equal(16, trips.Count); var done = new Dictionary<Slot, double>();
        while (a.Day == 1) { a.Step(); if (a.Ticks % 5 == 0) NoCrashes(a); foreach (var m in trips.SelectMany(t => t.Moves)) if (m.Done && !done.ContainsKey(m)) done[m] = a.Now - m.At; }
        Assert.Equal(32, done.Count); Assert.InRange(done.Values.Average(), 0, 4); Assert.InRange(done.Values.Max(), 0, 9);      // before planes made way for each other: 10.5 and 65
        // The bars in the schedule are as long as the runway really was taken.
        foreach (var m in trips.SelectMany(t => t.Moves)) Assert.InRange(m.To - m.From - m.Lead - m.Takes, -2.5, 1);
    }

    [Fact]
    public void Planes_never_wait_for_each_other_in_a_circle()
    {
        Parallel.For(0, 60, n =>
        {
            // Odd corners, loops and dead ends, and flights at random moments, far too many of them.
            var dice = new Random(n); var a = TightRun.Field(); a.Ground.Strips[0].Paved = [.. Enumerable.Repeat((byte)(n % 2), 40)];
            for (int i = 0; i < 3; i++) { int x = 44 + dice.Next(34); for (int y = 12; y < 15; y++) if (a.Ground.ThingAt(x, y) is null) a.Ground[Grounds.At(x, y)] = Cover.DirtTaxiway; }
            for (int i = 0; i < 4; i++) { int x = 62 + i * 3; if (dice.Next(2) == 0) a.Ground.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.TieDown, X = x, Y = 16 }); if (dice.Next(2) == 0 && a.Ground.Taxiable(Grounds.At(x, 15)) && !a.Ground.Taxiable(Grounds.At(x, 14)) && !a.Ground.Taxiable(Grounds.At(x + 1, 14)) && !a.Ground.Taxiable(Grounds.At(x, 13)) && !a.Ground.Taxiable(Grounds.At(x + 1, 13))) a.Ground.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.TieDown, X = x, Y = 13, Rot = 2 }); }
            for (int i = 0; i < 60; i++)
            {
                double land = 420 + dice.Next(600); var t = new Trip { Id = a.NextId++, Name = $"V{i}", Plane = dice.Next(4) == 0 ? "guzzy-tacoma" : "guzzy-127", WantsFuel = dice.Next(2) == 0, Deadline = 1e9 };
                t.Moves.Add(new Slot { Landing = true, At = land }); t.Moves.Add(new Slot { At = land + 30 + dice.Next(60) }); a.Trips.Add(t); if (a.Approve(t) is not null) a.Trips.Remove(t);
            }
            var still = new Dictionary<int, double>();
            while (a.Day == 1)
            {
                a.Step(); if (a.Ticks % 5 != 0) continue; NoCrashes(a);
                foreach (var c in a.Crafts) { bool stands = c.State == CraftState.Taxiing && c.Speed < 0.05f; still[c.Id] = stands ? still.GetValueOrDefault(c.Id) + 0.5 : 0; Assert.True(still[c.Id] < 240, $"field {n}, {Planner.Clock(a.Minute)}: {a.Describe(c)} {string.Join(" / ", a.Crafts.Where(x => x.State is not (CraftState.Parked or CraftState.Away)).Select(x => Where(x) + $", strip {x.Strip}, {x.Why}"))}"); }
            }
            Assert.True(a.Handled > 40, $"field {n}: {a.Handled}"); Assert.DoesNotContain(a.Crafts, c => c.State is CraftState.Taxiing or CraftState.Holding);
        });
    }

    // ---- Asking people to come at another time ----

    [Fact]
    public void Asking_someone_to_move_never_loses_the_flight()
    {
        var a = New(); var t = FirstVisitor(a); Assert.Null(a.Approve(t)); double land = t.Moves[0].At, leave = t.Moves[1].At; t.Flex = 20; t.Limit = 1;       // 35 minutes at most
        Assert.Equal(1, a.Chance(t, land + 10, leave + 10)); double maybe = a.Chance(t, land + 60, leave + 60); Assert.InRange(maybe, 0.05, 0.95); Assert.True(a.Chance(t, land + 30, leave + 30) > maybe);
        var (yes, words) = a.Propose(t, land + 60, leave + 60); Assert.False(yes); Assert.Contains("keeps the time", words); Assert.Equal((TripState.Booked, land, leave), (t.State, t.Moves[0].At, t.Moves[1].At));
        Assert.Equal(0, a.Chance(t, land + 60, leave + 60)); Assert.True(a.Propose(t, land + 30, leave + 30).yes); Assert.Equal(land + 30, t.Moves[0].At); Assert.Equal(1, a.Chance(t, land - 30, leave - 30));     // counted from what they first asked
        // Only the takeoff, and only as far as the stay allows.
        Assert.True(a.Propose(t, land + 30, leave + 20).yes); Assert.Equal((land + 30, leave + 20), (t.Moves[0].At, t.Moves[1].At)); Assert.NotNull(a.CantPropose(t, land + 30, land + 40));
        a.Propose(t, land + 55, leave + 55); Assert.Equal(TripState.Booked, t.State); Assert.NotNull(a.CantPropose(t, land, leave));     // two noes is enough
    }

    [Fact]
    public void Someone_who_only_asked_gives_you_two_tries()
    {
        var a = New(); var t = FirstVisitor(a); t.Flex = 10; t.Limit = 0.4; double land = t.Moves[0].At, leave = t.Moves[1].At;
        Assert.False(a.Propose(t, land + 40, leave + 40).yes); Assert.Equal((TripState.Asking, land), (t.State, t.Moves[0].At)); Assert.False(a.Propose(t, land + 30, leave + 30).yes); Assert.Equal(TripState.Over, t.State);
    }

    [Fact]
    public void Closing_the_runway_can_ask_people_to_come_later_but_never_drops_them()
    {
        var a = New(); var t = FirstVisitor(a); a.Approve(t); t.Limit = 0.4; string words = a.Postpone(t, t.Moves[0].At + 90); Assert.Equal(TripState.Booked, t.State); Assert.Contains(t.Name, words);
    }

    [Fact]
    public void The_morning_is_busy_but_not_a_flood()
    {
        var early = new List<int>(); for (int seed = 1; seed <= 6; seed++) { var a = New(seed); var p = new FieldPlayer(a); while (a.Day < 6) { int before = a.Today.Requests; double hour = a.Minute; a.Step(); p.Think(); if (hour < 7 * 60 && a.Minute >= 7 * 60) early.Add(a.Today.Requests); } }
        Assert.InRange(early.Average(), 1, 4.5); Assert.InRange(early.Max(), 2, 8);
    }

    [Fact]
    public void Jobs_can_be_put_anywhere_in_line()
    {
        var a = New(); a.Money = 9000; foreach (int x in new[] { 60, 64, 68 }) Assert.Null(a.OrderThing(ThingKind.Bench, x, 25, 0)); var j = a.Jobs[2]; a.PutAt(j, 1); Assert.Equal(1, a.Jobs.IndexOf(j)); a.PutAt(j, 0); Assert.Equal(0, a.Jobs.IndexOf(j)); a.PutAt(j, 9); Assert.Equal(2, a.Jobs.IndexOf(j)); Assert.Equal(3, a.Jobs.Count);
    }

    [Fact]
    public void A_game_saved_in_build_7_carries_on()
    {
        using var zip = new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "data", "field-build-7.json.gz")), System.IO.Compression.CompressionMode.Decompress); string json = new StreamReader(zip).ReadToEnd();
        var a = Aerodrome.Load(json); Assert.Equal(4, a.Day); Assert.Contains(a.Pilots, p => p.WantsHangar && p.Rent >= 130); Assert.Contains(a.Trips, t => t.State == TripState.Booked && t.Moves.Exists(m => m.Landing && m.Lead > 0)); int before = a.Handled; var t = a.Trips.First(t => t.State == TripState.Booked && !t.Moves.Exists(m => m.Started || m.Done) && t.Next!.At > a.Now + 60);
        a.Propose(t, t.Moves[0].At + 5, t.Moves[^1].At + 5); Assert.Equal(TripState.Booked, t.State); var p = new FieldPlayer(a);
        while (a.Day < 6) { a.Step(); p.Think(); if (a.Ticks % 5 == 0) NoCrashes(a); } Assert.True(a.Handled > before + 15);
    }

    // ---- Flights that are called off late ----

    /// <summary>A local's flight that is booked by hand, with the plane and pilot at home.</summary>
    static Trip LocalFlight(Aerodrome a, Pilot p, double off)
    {
        var t = new Trip { Id = a.NextId++, Pilot = p.Id, Name = p.Name, Plane = p.Plane, Spot = p.Home, Deadline = 1e9 }; t.Moves.Add(new Slot { At = off }); t.Moves.Add(new Slot { Landing = true, At = off + 60 });
        a.Trips.Add(t); Assert.Null(a.Approve(t)); return t;
    }
    static (Aerodrome a, Pilot p, Trip t) AlmostOff()
    {
        var a = New(); a.Coming.Clear(); var p = a.Locals.First(); var t = LocalFlight(a, p, 600);
        Until(a, 580, null, () => { foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); }); Assert.Equal(t.Id, a.Crafts.Find(c => c.Pilot == p.Id)!.Trip); return (a, p, t);
    }
    static void FliesAgain(Aerodrome a, Pilot p)
    {
        var again = LocalFlight(a, a.Pilots.Find(x => x.Id == p.Id)!, Math.Ceiling(a.Now / 5) * 5 + 90); int before = a.Handled; Until(a, again.Moves[1].At + 40, null, () => { foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); });
        Assert.Equal(before + 2, a.Handled); Until(a, a.Now + 60, null, () => { foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); }); Assert.Empty(a.Parties); Assert.Empty(a.Cars); Assert.True(a.Quiet);
    }

    [Theory, InlineData(0), InlineData(12), InlineData(16)]
    public void A_pilot_whose_flight_was_cancelled_late_flies_again(int later)
    {
        var (a, p, t) = AlmostOff(); Until(a, a.Now + later); Assert.Null(a.Cancel(t)); Assert.DoesNotContain(a.Crafts, c => c.Trip == t.Id); FliesAgain(a, p);
    }

    [Fact]
    public void A_pilot_who_gave_up_at_a_closed_runway_flies_again()
    {
        var (a, p, t) = AlmostOff(); a.Close(a.Ground.Strips[0], Closure.From); while (t.State == TripState.Booked) a.Step(); a.Close(a.Ground.Strips[0], Closure.Open); FliesAgain(a, p);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void An_older_save_with_a_stuck_pilot_is_put_right(bool gone)
    {
        var (a, p, t) = AlmostOff(); Until(a, 596); t.State = TripState.Over; if (gone) a.Trips.Remove(t); Assert.NotEmpty(a.Parties);      // what a late cancellation used to leave behind
        a = Aerodrome.Load(a.Save()); FliesAgain(a, p);
    }

    // ---- Parking places that are about to go, or are kept longer ----

    [Fact]
    public void Nobody_can_count_on_a_tie_down_that_is_being_taken_away()
    {
        var a = New(); a.Trips.Clear(); var free = a.FreeHomes.Where(h => h.Kind == ThingKind.TieDown).ToList(); var p = a.Waiting.First(p => !p.WantsHangar); Assert.Null(a.CantLease(p, free[0]));
        foreach (var h in free) Assert.Null(a.OrderRemove(h)); Assert.Contains("being removed", a.CantLease(p, free[0])); Assert.NotNull(a.Lease(p, free[0])); Assert.Empty(a.FreeHomes);
        var v = Visit(a, 600, 660); Assert.NotNull(a.CantApprove(v)); a.Withdraw(a.Jobs.Last()); Assert.Null(a.CantApprove(v));
    }

    static Trip Visit(Aerodrome a, double land, double leave)
    {
        var t = new Trip { Id = a.NextId++, Name = $"V{a.NextId}", Deadline = 1e9, Limit = 9, Refused = 10, Flex = 200 }; t.Moves.Add(new Slot { Landing = true, At = land }); t.Moves.Add(new Slot { At = leave }); a.Trips.Add(t); return t;
    }

    [Fact]
    public void A_visitor_cannot_outstay_the_next_booking_unless_there_is_another_spot()
    {
        var a = New(); a.Coming.Clear(); a.Trips.Clear(); var free = a.FreeHomes.Where(h => h.Kind == ThingKind.TieDown).ToList(); foreach (var h in free.Skip(1)) a.Ground.Things.Remove(h);
        var first = Visit(a, 600, 660); var second = Visit(a, 720, 780); Assert.Null(a.Approve(first)); Assert.Null(a.Approve(second)); while (!first.Moves[0].Done || a.Now < 612) a.Step();
        Assert.Contains(second.Name, a.CantPropose(first, 600, 780)); Assert.False(a.Propose(first, 600, 780).yes); Assert.Equal(660, first.Moves[1].At); Assert.Null(a.CantPropose(first, 600, 690));
        a.Ground.Things.Add(free[1]); Assert.True(a.Propose(first, 600, 780).yes); Assert.Equal(780, first.Moves[1].At); Assert.Equal(free[1].Id, second.Spot); Assert.Equal(free[0].Id, first.Spot);
    }

    [Fact]
    public void A_plane_caught_by_the_dark_at_the_runway_waits_for_morning()
    {
        var a = TightRun.Field(); a.Coming.Clear(); a.Trips.Clear(); var v = Visit(a, 1000, 1090); Assert.Null(a.Approve(v)); void Quietly() { foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); }
        while (!a.Crafts.Exists(c => c.Trip == v.Id && c.State == CraftState.Holding)) { a.Step(); Quietly(); Assert.Equal(1, a.Day); if (a.Crafts.Exists(c => c.Trip == v.Id && c.State == CraftState.Taxiing) && v.Moves[1].Started) a.Close(a.Ground.Strips[0], Closure.From); }
        Until(a, 1300, null, Quietly); a.Close(a.Ground.Strips[0], Closure.Open); Until(a, 1400, null, Quietly); Assert.False(v.Moves[1].Done); Assert.True(a.Quiet); Assert.Contains("morning", a.Crafts.Find(c => c.Trip == v.Id)!.Why);
        Until(a, 1440 + FieldTuning.Dawn + 30, null, Quietly); Assert.True(v.Moves[1].Done); Assert.True(v.Moves[1].From % 1440 > FieldTuning.Dawn - 11);
    }

    [Theory, InlineData(30), InlineData(22), InlineData(21)]
    public void People_go_home_when_their_flight_is_moved_to_tomorrow_and_come_back(int before)
    {
        var a = New(); a.Coming.Clear(); var p = a.Locals.First(); var t = LocalFlight(a, p, 1000); t.Limit = 1e9; t.Refused = 2e9; void Quietly() { foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); }
        Until(a, 1000 - before, null, Quietly); Assert.NotEmpty(a.Parties); Assert.True(a.Propose(t, 1440 + 480, 1440 + 540).yes); Until(a, 1300, null, Quietly); Assert.Empty(a.Parties); Assert.Empty(a.Cars); Assert.True(a.Quiet);
        Until(a, 1440 + 600, null, Quietly); Assert.True(t.Moves.All(m => m.Done)); Assert.InRange(t.Moves[0].From, 1440 + 475, 1440 + 495);
    }

    [Fact]
    public void People_wait_aboard_when_their_flight_moves_a_little()
    {
        var (a, _, t) = AlmostOff(); t.Limit = 1e9; t.Refused = 2e9; int came = a.Parties.Count(x => x.Trip == t.Id); Assert.Equal(1, came); Assert.True(a.Propose(t, 620, 690).yes); Assert.DoesNotContain(a.Parties, x => x.Trip == t.Id && x.State == PartyState.Leaving);
        while (!t.Moves[0].Done) a.Step(); Assert.InRange(t.Moves[0].From, 615, 635);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void A_truck_waiting_for_the_runway_lets_the_plane_off_it(bool shutIn)
    {
        var a = New(); foreach (int c in FirstTaxiway) a.Ground[c] = Cover.Taxiway; a.GroundVersion++; var t = FirstVisitor(a); Assert.Null(a.Approve(t)); a.Coming.Clear();
        Craft? P() => a.Crafts.Find(c => c.Trip == t.Id && c.State == CraftState.Taxiing && c.Strip != 0 && !t.Moves[1].Started);
        while (P() is null) { a.Step(); Assert.True(a.Now < t.Moves[0].At + 60); }
        var plane = P()!; int off = plane.Route.First(n => n < Grounds.Cells && a.Ground.StripAt(n % Grounds.W, n / Grounds.W) is null); var at = Grounds.Mid(off); var strip = a.Ground.Strips[0];
        if (shutIn) for (int dx = -1; dx <= 1; dx += 2) a.Ground.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.Bench, X = off % Grounds.W + dx, Y = off / Grounds.W });
        var truck = new Truck { Id = a.NextId++, State = BuilderState.Driving, Pos = at, Path = [at with { Y = strip.Start.Y }, at with { Y = strip.Start.Y - 40 }] }; a.Trucks.Add(truck);
        double from = a.Now; bool waited = false; float least = 99; while (plane.State == CraftState.Taxiing) { a.Step(); waited |= truck.Waits; if (truck.Waits) least = MathF.Min(least, Vector2.Distance(truck.Pos, plane.Pos)); Assert.True(a.Now < from + 30, $"the plane is stuck, {plane.Why}"); }
        Assert.True(waited); Assert.Equal(0, plane.Strip); if (!shutIn) Assert.True(least > 6, $"{least} m apart");
        while (truck.State == BuilderState.Driving && truck.Leg < 2) { a.Step(); Assert.True(a.Now < from + 60, "the truck is stuck"); }
    }

    /// <summary>An airfield where visitors have one tie-down between them, and anyone they ask will agree to anything.</summary>
    static (Aerodrome a, Trip first) OneSpot(double land, double leave)
    {
        var a = New(); a.Coming.Clear(); a.Trips.Clear(); foreach (var h in a.FreeHomes.Where(h => h.Kind == ThingKind.TieDown).Skip(1).ToList()) a.Ground.Things.Remove(h);
        var first = Visit(a, land, leave); Assert.Null(a.Approve(first)); return (a, first);
    }
    static Trip Easy(Trip t) { t.Limit = 1e9; t.Refused = 2e9; return t; }

    [Fact]
    public void A_full_tie_down_says_when_it_comes_free()
    {
        var (a, first) = OneSpot(600, 660); var v = Easy(Visit(a, 650, 780));
        string why = a.CantApprove(v)!; Assert.Contains($"before 11:00, when {first.Name} takes off", why); Assert.Contains("From 11:20", why); Assert.Contains(why, a.Clashes(v));
        Assert.Contains("before 11:00", a.CantPropose(v, 655, 780)); Assert.Null(a.CantPropose(v, 660, 780)); Assert.NotNull(a.Tight(v, 660, 780)); Assert.NotNull(a.Tight(v, 675, 780)); Assert.Null(a.Tight(v, 680, 780));
        // Here only leaving earlier helps
        var early = Easy(Visit(a, 480, 620)); why = a.CantApprove(early)!; Assert.Contains($"until 10:00, when {first.Name} lands", why); Assert.Contains("until 10:00", a.CantPropose(early, 480, 605)); Assert.Null(a.CantPropose(early, 480, 595)); Assert.Contains(first.Name, a.Tight(early, 480, 595)); Assert.Null(a.Tight(early, 480, 590));
    }

    [Fact]
    public void A_tie_down_can_be_booked_tightly_with_a_warning()
    {
        var (a, first) = OneSpot(600, 660); var v = Visit(a, 670, 780); Assert.Null(a.CantApprove(v)); Assert.StartsWith("Tight", Assert.Single(a.Clashes(v))); Assert.Contains(first.Name, a.Tight(v)); Assert.True(a.NearestFree(v)!.First >= 680);
        Assert.Null(a.Approve(v)); Assert.Equal(first.Spot, v.Spot); Easy(first); Assert.NotNull(a.CantPropose(first, 600, 675)); Assert.Null(a.CantPropose(first, 600, 665));
        float good = a.Goodwill; Until(a, 700, null, () => { foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); }); Assert.True(first.Moves[1].Done); Assert.True(v.Moves[0].Done); Assert.True(v.Moves[0].SpotWait <= FieldTuning.SpotPatience);
    }

    /// <summary>With one taxiway for everyone, a plane that waits for a tie-down must never be in the way of the one that has to leave it.</summary>
    [Theory, InlineData(12, false), InlineData(30, false), InlineData(12, true), InlineData(80, false)]
    public void A_late_plane_and_the_one_waiting_for_its_tie_down_both_get_through(int late, bool putOff)
    {
        // First on its own, to see that nobody holds it back later
        double alone = LeavesAt(late, putOff, false), both = LeavesAt(late, putOff, true); Assert.True(both < alone + 2, $"it left at {alone:F0} alone, but at {both:F0} with someone waiting");
    }
    static double LeavesAt(int late, bool putOff, bool waiting)
    {
        var (a, first) = OneSpot(600, 660); var v = Visit(a, 670, 780); if (waiting) Assert.Null(a.Approve(v)); else a.Trips.Remove(v); Party? kept = null; float was = a.Goodwill; HashSet<int> outWay = [], inWay = [];
        void Each()
        {
            foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear();
            if (a.Now < 660 + late) { if (a.Parties.Find(p => p.Trip == first.Id && a.Now > 640) is { } p) { kept = p; a.Parties.Remove(p); } }
            else if (kept is not null) { if (!a.Parties.Exists(p => p.Trip == first.Id)) { kept.State = PartyState.Aboard; a.Parties.Add(kept); } kept = null; if (putOff) first.Moves[1].At = 690; }
            var (one, two) = (a.Crafts.Find(c => c.Trip == first.Id), a.Crafts.Find(c => c.Trip == v.Id));
            if (one is { State: CraftState.Taxiing } && first.Moves[0].Done) outWay.UnionWith(one.Route); if (two is { State: CraftState.Taxiing or CraftState.Landing } && !v.Moves[1].Started) inWay.UnionWith(two.Route);
            if (one is { At: not 0 } && first.Moves[0].Done && two is not null) { Assert.Equal(CraftState.Circling, two.State); if (a.Now > 671) Assert.Contains("still on its tie-down", two.Why); }
        }
        Until(a, 850, null, Each); Assert.True(first.Moves[1].Done, "the first never left"); if (!waiting) return first.Moves[1].From; Assert.Equal(TripState.Over, v.State); Assert.True(a.Goodwill < was + 1);
        if (late > 60) { Assert.False(v.Moves[0].Done); Assert.Equal("couldn't land", v.Off); return first.Moves[1].From; }
        Assert.True(v.Moves[0].Done && v.Moves[1].Done); Assert.NotEmpty(outWay.Intersect(inWay)); Assert.InRange(v.Moves[0].SpotWait, 0.1, late + 25); Assert.DoesNotContain(a.Crafts, c => c.Trip == first.Id || c.Trip == v.Id); return first.Moves[1].From;
    }

    [Fact]
    public void A_plane_at_the_pump_keeps_its_tie_down()
    {
        var (a, first) = OneSpot(600, 630); first.WantsFuel = true; var v = Visit(a, 630, 780); Assert.Null(a.Approve(v)); bool atPump = false, said = false;
        Until(a, 850, null, () =>
        {
            foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); if (a.Now is > 590 and < 600) first.Moves[0].At = 612;
            var (one, two) = (a.Crafts.Find(c => c.Trip == first.Id), a.Crafts.Find(c => c.Trip == v.Id)); atPump |= one?.State == CraftState.Pumping; said |= two?.Why.Contains("still needs its tie-down") == true;
            Assert.NotEqual("its parking place is taken", one?.Why); if (one is { State: CraftState.Pumping or CraftState.Parked } && two is not null) Assert.Equal(CraftState.Circling, two.State);
        });
        Assert.True(atPump); Assert.True(said); Assert.Equal(TripState.Over, first.State); Assert.Equal(TripState.Over, v.State); Assert.True(first.Moves[1].Done && v.Moves[1].Done);
    }

    static void Alone(Aerodrome a) { foreach (var x in a.Asking.ToList()) a.Decline(x); a.Coming.Clear(); }

    [Fact]
    public void A_visit_can_be_booked_on_a_tie_down_that_is_still_being_built()
    {
        foreach (bool built in new[] { true, false })
        {
            var (a, first) = OneSpot(480, 900); a.Money = 50000; var v = Visit(a, 600, 700); Assert.NotNull(a.CantApprove(v));
            Assert.Null(a.OrderThing(ThingKind.TieDown, 54, 13, 2)); var job = a.Jobs[^1]; if (!a.WillReach(job.Thing!)) { a.Withdraw(job); Assert.Null(a.OrderThing(ThingKind.TieDown, a.Ground.Find(first.Spot)!.X + 2, a.Ground.Find(first.Spot)!.Y, a.Ground.Find(first.Spot)!.Rot)); job = a.Jobs[^1]; }
            Assert.Null(a.CantApprove(v)); Assert.Contains("still being built", Assert.Single(a.Clashes(v))); Assert.Null(a.Approve(v)); Assert.Equal(job.Thing!.Id, v.Spot); if (!built) job.HoursLeft = job.Hours = 500;
            float was = a.Goodwill; Until(a, 720, null, () => Alone(a));
            if (built) { Assert.True(v.Moves[0].Done); Assert.True(v.Moves[1].Done || v.Moves[1].Started); Assert.Equal(0, v.Moves[0].SpotWait, 1); }
            else { Assert.False(v.Moves[0].Done); Assert.Equal("couldn't land", v.Off); Assert.True(a.Goodwill < was - 2); }
        }
    }

    [Fact]
    public void Calling_off_a_promised_tie_down_finds_another_or_says_so()
    {
        var (a, first) = OneSpot(480, 580); a.Money = 50000; var v = Visit(a, 560, 700); var home = a.Ground.Find(first.Spot)!; Assert.Null(a.OrderThing(ThingKind.TieDown, home.X + 2, home.Y, home.Rot)); Assert.Null(a.Approve(v)); int news = a.News.Count;
        a.Withdraw(a.Jobs[^1]); Assert.Contains(a.News.Skip(news), n => n.Text.Contains("nowhere to park"));
    }

    [Fact]
    public void Builders_only_lengthen_a_runway_that_is_closed()
    {
        var a = New(); a.Money = 90000; var s = a.Ground.Strips[0]; Assert.Null(a.OrderLonger(s, 8, false)); Assert.Equal(Closure.Nights, s.Closed); int was = s.Length; var job = a.Jobs[^1];
        Until(a, 1130, null, () => { Alone(a); if (!s.ClosedAt(a.Now)) Assert.Equal(0, a.BuildersOn(job)); }); Assert.Equal(job.Hours, job.HoursLeft);
        Until(a, 1440 + 400, null, () => Alone(a)); Assert.Equal(was + 8, s.Length); Assert.Equal(Closure.Open, s.Closed);
    }

    [Fact]
    public void A_runway_can_be_built_paved_and_a_paved_one_grows_paved()
    {
        var a = New(); a.Money = 200000; var made = new Strip { X = 90, Y = 3, Length = 29, Upright = true }; Assert.Null(a.OrderStrip(made, true)); Assert.Equal(made.Wide * 29 * (FieldTuning.DirtRunwayCost + FieldTuning.PavedRunwayCost), a.Jobs[^1].Cost);
        a.Jobs[^1].HoursLeft = 0.1f; for (int i = 0; i < 20000 && a.Jobs.Count > 0; i++) a.Step(); var s = a.Ground.Strips[^1]; Assert.True(s.AllPaved); Assert.True(Aerodrome.Longer(s, 4, false).AllPaved);
    }

    [Fact]
    public void Pilots_mind_different_things_when_they_are_moved()
    {
        var a = New(); var t = Visit(a, 700, 800); t.Limit = -1; t.Refused = FieldTuning.MoveNever; t.AgreedTo = FieldTuning.MoveSure; t.Flex = 25; double Ask(Care c, double f, double e) { t.Care = c; return a.Chance(t, 700 + f, 800 + e); }
        Assert.True(Ask(Care.First, 0, 60) > Ask(Care.First, 40, 40)); Assert.True(Ask(Care.Last, -60, -60) > Ask(Care.Last, 0, 40)); Assert.True(Ask(Care.Length, 60, 60) > Ask(Care.Length, 40, 0)); Assert.True(Ask(Care.Length, 60, 60) > Ask(Care.Nothing, 60, 60));
        t.Care = Care.Length; Assert.Contains("1 h 40 min", a.Cares(t)); Assert.Equal("2 h", Aerodrome.Span(120));
    }

    [Fact]
    public void Requests_further_out_leave_more_time_and_the_desk_answers_at_once()
    {
        var a = New(); var seen = new HashSet<int>(); Until(a, 1440 * 3, null, () => { foreach (var t in a.Asking) if (seen.Add(t.Id)) Assert.Equal(Math.Clamp((t.Moves[0].At - t.Asked) * 0.75, 30, 240), t.Deadline - t.Asked, 3); }); Assert.True(seen.Count > 10);
        a.Shed.Desk = true; a.Hire(true); a.AutoVisitors = true; int booked = 0; Until(a, 1440 * 5, null, () => { Assert.DoesNotContain(a.Asking, t => a.Clashes(t).Count == 0 && a.Now > t.Asked + 0.3); booked = Math.Max(booked, a.Trips.Count(t => t.State == TripState.Booked)); }); Assert.True(booked > 0);
    }

    [Fact]
    public void A_booked_visitor_can_switch_to_another_tie_down()
    {
        var a = New(); var spots = a.Ground.Things.Where(x => x.Kind == ThingKind.TieDown && x.Pilot == 0).ToList(); Assert.True(spots.Count >= 2);
        var t = Easy(Visit(a, 600, 700)); Assert.Null(a.Approve(t)); var u = Easy(Visit(a, 640, 760)); Assert.Null(a.Approve(u)); Assert.NotEqual(t.Spot, u.Spot);
        var (mine, other) = (a.Ground.Find(t.Spot)!, a.Ground.Find(u.Spot)!); Assert.Contains(u.Name, a.CantPark(t, other)); Assert.NotNull(a.Park(t, other)); Assert.Equal(mine.Id, t.Spot);      // both at once
        var v = Easy(Visit(a, 780, 860)); Assert.Null(a.Approve(v)); var to = a.Ground.Find(v.Spot == mine.Id ? other.Id : mine.Id)!; Assert.Null(a.Park(v, to)); Assert.Equal(to.Id, v.Spot);
        v.Limit = 100; Assert.True(a.Propose(v, 785, 860).Item1); Assert.Equal(to.Id, v.Spot);      // a new time keeps the choice
        Assert.Contains("Leased", a.CantPark(v, a.Ground.Things.First(x => x.Kind == ThingKind.TieDown && x.Pilot != 0))); Assert.NotNull(a.CantPark(v, a.Ground.Things.First(x => x.Kind == ThingKind.Pump)));
        while (!v.Moves[0].Done) a.Step(); Assert.Contains("parked", a.CantPark(v, other)); Assert.Equal(to.Id, a.Crafts.Find(c => c.Trip == v.Id)!.Dest is > 0 and var d ? d : v.Spot);
    }

    [Fact]
    public void A_tight_spot_picked_by_hand_is_warned_about_and_kept()
    {
        var a = New(); var spots = a.Ground.Things.Where(x => x.Kind == ThingKind.TieDown && x.Pilot == 0).ToList(); var t = Easy(Visit(a, 600, 700)); Assert.Null(a.Approve(t)); var mine = a.Ground.Find(t.Spot)!;
        var u = Easy(Visit(a, 705, 800)); Assert.Null(a.Approve(u)); Assert.NotEqual(mine.Id, u.Spot); Assert.Null(a.Tight(u)); Assert.Contains(t.Name, a.TightAt(u, mine)); Assert.Contains("another", a.TightAt(u, mine));
        Assert.Null(a.Park(u, mine)); Assert.Contains(t.Name, a.Tight(u)); Assert.True(a.Propose(u, 710, 800).Item1); Assert.Equal(mine.Id, u.Spot); Assert.Contains(t.Name, a.Tight(u));      // a new time keeps it
        Assert.True(a.Propose(u, 660, 760).Item1); Assert.NotEqual(mine.Id, u.Spot); Assert.Null(a.Tight(u));      // unless it no longer fits
        a.Money = 5000; Assert.Null(a.OrderThing(ThingKind.TieDown, 55, 16, 0)); var site = a.Jobs[^1].Thing!; if (a.CantPark(u, site) is null) { Assert.Contains("being built", a.TightAt(u, site)); Assert.Null(a.Park(u, site)); Assert.Contains("being built", a.Tight(u)); }
    }
}
