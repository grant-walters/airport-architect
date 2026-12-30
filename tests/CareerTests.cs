using AirportSim;
using Xunit;

static class Careers
{
    public static Career New(int seed = 1, int stage = 1, GameMode mode = GameMode.Campaign, Rules? rules = null) => Career.New("Test Field", "tst", mode, rules, stage, seed);
}

public class CampaignTests
{
    /// <summary>A sensible beginner must be able to reach the regional stage without going broke.</summary>
    [Theory, InlineData(1), InlineData(7)]
    public void The_automatic_player_reaches_the_regional_stage(int seed)
    {
        var c = Careers.New(seed);
        while (c.Stage == 1 && c.Day <= 14) AutoPlayer.PlayDay(c);
        Assert.Equal(2, c.Stage);
        Assert.False(c.Rescued);
        bool airline = false;
        for (int d = 0; d < 4 && !airline; d++) airline = AutoPlayer.PlayDay(c).sim.Flights.Any(f => !f.Plan.Private);
        Assert.True(airline, "no airline flew in the first four regional days");
    }
}

public class PrivateFieldTests
{
    [Fact]
    public void Private_passengers_need_no_security_and_everyone_leaves()
    {
        var c = Careers.New(3);
        foreach (var o in c.Offers.ToList()) c.Accept(o);
        Assert.DoesNotContain(new SiteMap(c.Layout).Check(c.Plan()), i => i.Blocks);
        var sim = c.StartDay();
        while (!sim.Finished && sim.Minute < 26 * 60) sim.Step();
        Assert.True(sim.Finished);
        Assert.Equal(0, sim.PeopleInside);
        Assert.All(sim.Flights, f => Assert.Equal(f.Expected, f.Boarded + f.Missed));
    }

    [Fact]
    public void Building_a_terminal_does_not_lock_private_pilots_out()
    {
        var c = Careers.New(3);
        foreach (var o in c.Offers.ToList()) c.Accept(o);
        Presets.UseBuilding(c.Layout, Presets.SmallTerminal());
        Assert.DoesNotContain(new SiteMap(c.Layout).Check(c.Plan()), i => i.Blocks);
        var sim = c.StartDay();
        while (!sim.Finished && sim.Minute < 26 * 60) sim.Step();
        Assert.True(sim.Finished); Assert.Equal(0, sim.TotalMissed);
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void Busy_mixed_days_end_without_collisions(int seed)
    {
        // Big and small planes packed onto four stands, all day.
        var rng = new Random(seed); var plan = new List<FlightPlan>(); string[] types = [.. AircraftType.All.Keys];
        for (int s = 0; s < 4; s++)
            for (int t = 7 * 60 + s * 7; t < 15 * 60;)
            {
                var type = AircraftType.Get(types[rng.Next(types.Length)]); t += type.Turnaround + 6;
                plan.Add(new(100 + plan.Count, type.Private ? "local-pilots" : "buddy-air", "Dry Creek", type.Id, t, s));
            }
        var sim = new Simulation(Presets.Thoughtful(), plan, seed);
        while (!sim.Finished && sim.Minute < 26 * 60)
        {
            sim.Step();
            for (int i = 0; i < sim.Planes.Count; i++)
                for (int j = i + 1; j < sim.Planes.Count; j++)
                {
                    var (a, b) = (sim.Planes[i], sim.Planes[j]);
                    float size = (a.Flight.Plan.Private ? 9 : 18) + (b.Flight.Plan.Private ? 9 : 18);
                    if (a.Height < 5 && b.Height < 5) Assert.True(System.Numerics.Vector2.Distance(a.Pos, b.Pos) > size, $"{a.Flight.Plan.Aircraft} {a.Flight.Phase} {a.Pos} and {b.Flight.Plan.Aircraft} {b.Flight.Phase} {b.Pos} at {Planner.Clock(sim.Minute)}");
                }
        }
        Assert.True(sim.Finished);
    }
}

public class OfferTests
{
    [Fact]
    public void Offers_that_do_not_fit_say_why()
    {
        var c = Careers.New();
        var o = c.Offers[0] with { Id = 900, Aircraft = "tylero-939" };
        Assert.Contains("longer runway", c.CantAccept(o));
        c.Layout.LongRunway = true;
        Assert.Contains("fire station", c.CantAccept(o));
        c.Layout.FireStation = new(-62, -40); c.Layout.FireTrucks = 2;
        c.Contracts.Clear();
        Assert.Null(c.CantAccept(o));
    }

    [Fact]
    public void Contracts_never_overlap_on_a_stand()
    {
        var c = Careers.New(5);
        for (int d = 0; d < 6; d++)
        {
            foreach (var o in c.Offers.ToList()) c.Accept(o);
            foreach (var x in c.Contracts.ToList()) { c.Move(x, 15); c.UseStand(x, 1 - x.Stand); }
            c.Day++; Invoke(c);
        }
        Assert.DoesNotContain(Planner.Clashes(c.Plan()), s => s.Contains("before"));
        static void Invoke(Career c) => typeof(Career).GetMethod("NewOffers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(c, null);
    }

    [Fact]
    public void An_offer_can_be_countered_once()
    {
        var c = Careers.New();
        var o = c.Offers[0];
        c.CounterOffer(o, Counter.MoreMoney);
        Assert.Contains("already answered", c.CounterOffer(c.Offers[0], Counter.Later).answer);
    }
}

public class MoneyTests
{
    [Fact]
    public void Building_costs_money_and_undoing_gives_it_back()
    {
        var c = Careers.New(); float before = c.Money; var old = c.Layout.Copy();
        c.Layout.LongRunway = true;
        Assert.Equal(before - Catalog.LongRunwayCost, c.Money);
        c.Layout = old; Assert.Equal(before, c.Money);
    }

    [Fact]
    public void Dropping_a_grant_returns_its_advance()
    {
        var c = Careers.New(); float before = c.Money; var g = c.OpenGrants.First(g => g.Advance > 0);
        c.TakeGrant(g); Assert.Equal(before + g.Advance, c.Money);
        c.DropGrant(g); Assert.Equal(before, c.Money);
    }

    [Fact]
    public void Debt_leads_to_one_rescue_and_then_bankruptcy()
    {
        var c = Careers.New(); c.Contracts.Clear();
        foreach (var o in c.Offers.Take(1).ToList()) c.Accept(o);
        for (int d = 0; d < 3; d++) { c.Funds -= 60_000; Day(c); }
        Assert.True(c.Rescued); Assert.False(c.Bankrupt); Assert.True(c.Money >= 0);
        for (int d = 0; d < 3; d++) { c.Funds -= 60_000; Day(c); }
        Assert.True(c.Bankrupt);
        static void Day(Career c) { var s = c.StartDay(); while (!s.Finished) s.Step(); c.FinishDay(s); }
    }

    [Theory]
    [InlineData("Tylero", "municipal", "Tylero Municipal Airport"), InlineData("Tylero", "field", "Tylero Field"), InlineData("Tylero Regional", "", "Tylero Regional")]
    [InlineData("Tylero Regional Airport", "municipal", "Tylero Municipal Airport"), InlineData("Fieldstone ", "field", "Fieldstone Field"), InlineData("Tylero", "unknown", "Tylero")]
    [InlineData(" ", "field", "")]
    public void A_title_is_never_doubled(string typed, string title, string shown) => Assert.Equal(shown, AirportTitle.Full(typed, title));

    [Fact]
    public void Titles_unlock_with_milestones_and_are_saved()
    {
        var c = Career.New("Tylero", "tyl", GameMode.Campaign); Assert.Equal("Tylero Municipal Airport", c.FullName);
        Assert.Equal("", Career.New("Tylero Regional", "tyl", GameMode.Campaign).Title);
        Assert.Equal("municipal field", Open());
        Fly("guzzy-127"); Assert.False(c.JetLanded);
        var news = Fly("guzzy-violation").News; Assert.Equal("municipal field executive", Open());
        Assert.Contains(news, n => n.Contains("Tylero Executive Airport"));
        Assert.DoesNotContain(Fly("guzzy-violation").News, n => n.Contains("Executive"));
        c.Stage = 2; Assert.Equal("municipal field executive regional", Open());
        c.Title = "executive"; var back = SaveFile.LoadCareer(SaveFile.Write(c)).Career;
        Assert.Equal("Tylero Executive Airport", back.FullName); Assert.True(back.JetLanded);

        string Open() => string.Join(' ', AirportTitle.All.Where(c.Unlocked).Select(t => t.Id));
        DayReport Fly(string type)
        {
            c.Contracts.Clear(); c.Offers.Clear();
            var o = new Offer(c.NextId++, "local-pilots", "Dry Creek", type, 10 * 60, 20, 5, 0.5f, c.Day + 1); c.Offers.Add(o);
            Assert.Null(c.Accept(o)); var s = c.StartDay(); while (!s.Finished) s.Step(); return c.FinishDay(s);
        }
    }

    [Fact]
    public void Names_and_codes_are_checked()
    {
        Assert.Null(Career.CheckName("Port Merrow Regional", "pmr"));
        Assert.NotNull(Career.CheckName("", "PMR")); Assert.NotNull(Career.CheckName("Fine", "P1R")); Assert.NotNull(Career.CheckName("Fine", "PMRX"));
    }
}

/// <summary>Traps a playtest found: ways to get stuck, and ways to get rich for nothing.</summary>
public class PlaytestTests
{
    static Simulation Day(Career c, Action<Layout>? change = null, int at = 0)
    {
        var s = c.StartDay();
        while (!s.Finished && s.Minute < 30 * 60)
        {
            s.Step();
            if (change is not null && s.Minute >= at) { var l = s.Layout.Copy(); change(l); s.ApplyLayout(l); change = null; }
        }
        Assert.True(s.Finished);
        return s;
    }
    static Career Regional() { var c = Careers.New(); while (c.Stage == 1 || c.Contracts.Count(x => !x.Terms.Type.Private) < 3) AutoPlayer.PlayDay(c); return c; }

    [Fact]
    public void A_day_without_flights_passes_and_new_offers_come()
    {
        var c = Careers.New(); c.Offers.Clear(); c.Trust["local-pilots"] = 0;
        c.FinishDay(Day(c));
        Assert.Equal(2, c.Day); Assert.NotEmpty(c.Offers);
    }

    [Fact]
    public void Building_and_undoing_does_not_pay()
    {
        var c = Careers.New(); c.Borrow(30_000); foreach (var o in c.Offers.ToList()) c.Accept(o);
        c.TakeGrant(Grant.All.First(g => g.Id == "longer-runway"));
        var before = c.Layout.Copy(); c.Layout.LongRunway = true; c.Layout = before;
        c.FinishDay(Day(c)); Assert.Contains("longer-runway", c.ActiveGrants);
        // Built for real, paid, then sold: the money goes back.
        c.Layout.LongRunway = true; c.FinishDay(Day(c)); Assert.Contains("longer-runway", c.DoneGrants);
        c.Layout.LongRunway = false; var report = c.FinishDay(Day(c));
        Assert.DoesNotContain("longer-runway", c.DoneGrants); Assert.Contains(report.News, n => n.Contains("paid back"));
    }

    [Fact]
    public void An_offer_can_be_handed_back_the_same_morning()
    {
        var c = Careers.New(); var o = c.Offers[0]; float trust = c.Trust["local-pilots"];
        c.Accept(o); c.Cancel(c.Contracts[0]);
        Assert.Contains(o, c.Offers); Assert.Equal(trust, c.Trust["local-pilots"]);
        c.Accept(o); c.FinishDay(Day(c)); trust = c.Trust["local-pilots"];
        c.Cancel(c.Contracts[0]); Assert.True(c.Trust["local-pilots"] < trust);
    }

    [Fact]
    public void Airliners_under_contract_keep_their_runway_and_fire_cover()
    {
        var c = Regional(); Assert.DoesNotContain(new SiteMap(c.Layout).Check(c.Plan()), i => i.Blocks);
        c.Layout.LongRunway = false; Assert.Contains(new SiteMap(c.Layout).Check(c.Plan()), i => i.Blocks && i.Text.Contains("longer runway"));
        c.Layout.LongRunway = true; c.Layout.FireStation = null; Assert.Contains(new SiteMap(c.Layout).Check(c.Plan()), i => i.Blocks && i.Text.Contains("fire station"));
    }

    [Theory, InlineData("spike-air"), InlineData("bodie-holidays"), InlineData("pluto-airways"), InlineData("buddy-air"), InlineData("maggie-air")]
    public void Every_airline_can_leave_on_time_from_a_good_terminal(string airline)
    {
        foreach (string type in Airline.Get(airline).Aircraft.Distinct())
        {
            int onTime = 0;
            for (int seed = 1; seed <= 5; seed++)
            {
                var sim = new Simulation(Presets.Thoughtful(), [new FlightPlan(1, airline, "Dry Creek", type, 12 * 60, 0, 10, Airline.Get(airline).Turnaround, 1)], seed);
                while (!sim.Finished) sim.Step();
                if (sim.Flights[0].OnTime) onTime++;
            }
            Assert.True(onTime >= 4, $"{airline} {type}: {onTime} of 5 on time");
        }
    }

    [Fact]
    public void Closing_security_in_the_rush_is_noticed_and_blamed_on_the_airport()
    {
        var c = Regional(); int noticed = 0;
        var s = c.StartDay(); int at = c.Plan().First(f => !f.Private).Departs - 40; bool closed = false;
        while (!s.Finished)
        {
            s.Step();
            if (!closed && s.Minute >= at) { closed = true; var l = s.Layout.Copy(); foreach (var o in l.Objects) if (o.Kind == Kind.Security) o.Open = false; s.ApplyLayout(l); }
            if (closed && s.Alerts().Any(a => a.text.Contains("no open security lane"))) noticed++;
        }
        Assert.True(noticed > 100); Assert.True(s.MissedOurFault > s.TotalMissed / 2, $"{s.MissedOurFault} of {s.TotalMissed}");
    }

    [Fact]
    public void Wages_are_paid_for_the_hours_worked()
    {
        var c = Regional(); float all = Day(c).MakeReview().Wages;
        int last = c.Plan().Max(f => f.Departs);
        float closed = Day(c, l => { foreach (var o in l.Objects) o.Open = false; }, last + 10).MakeReview().Wages;
        Assert.True(closed > all * 0.8f, $"{closed} against {all}");
    }
}

public class CareerSaveTests
{
    [Fact]
    public void A_career_loads_unchanged()
    {
        var c = Careers.New(4); AutoPlayer.PlayDay(c);
        string json = SaveFile.Write(c);
        var (back, sim, _, _, lost, _) = SaveFile.LoadCareer(json);
        Assert.Null(sim); Assert.False(lost);
        Assert.Equal(json, SaveFile.Write(back));
        Assert.Equal(c.Money, back.Money); Assert.Equal("TST", back.Code);
    }

    /// <summary>Saving in the middle of a rush must give back exactly the same rush.</summary>
    [Fact]
    public void A_day_in_progress_carries_on_as_if_nothing_happened()
    {
        var c = Careers.New(2, 2, GameMode.Sandbox, new Rules(FreeMoney: true, KeenAirlines: true));
        foreach (var o in c.Offers.Skip(1).ToList()) c.Accept(o);
        Assert.NotEmpty(c.Contracts);
        var start = c.Layout.Copy(); var plan = c.Plan(); var sim = c.StartWholeDay(5 * 60); c.Built = sim.Layout;
        while (sim.Ticks < 200) sim.Step();
        // A flight joins, one is moved, something is built, and one job is still only planned.
        Assert.Null(c.Accept(c.Offers[0] with { Departs = 19 * 60, Aircraft = "guzzy-127" }, sim));
        var late = c.Contracts.OrderBy(x => x.Departs).Last(x => sim.CanDrop(sim.Flights.First(f => !f.Dropped && f.Plan.Contract == x.Terms.Id))); c.Move(late, 10); c.ReplanToday(late, sim);
        while (sim.Ticks < 9000) sim.Step();
        c.Layout.Place(Kind.Security, 41, 15, 0, out _); sim.ApplyLayout(c.Layout);
        while (sim.Ticks < 14000) sim.Step();
        c.Settle(sim);
        var work = new Construction(); c.Layout = c.Layout.Copy(); c.Layout.CarParks++; work.Order(c.Layout, 1);
        var (back, again, _, _, lost, planned) = SaveFile.LoadCareer(SaveFile.Write(c, sim, start, plan, c.EmergenciesToday, work));
        Assert.False(lost); Assert.NotNull(again); Assert.Single(planned.Jobs); Assert.Same(back.Layout, planned.Jobs[0].Target);
        Assert.Equal(sim.Ticks, again.Ticks); back.Built = again.Layout;
        while (!sim.Finished) sim.Step(); while (!again.Finished) again.Step();
        Assert.True(sim.Minute >= 24 * 60);
        Assert.Equal(sim.MakeReview().Result, again.MakeReview().Result);
        Assert.Equal(c.FinishDay(sim).Trust, back.FinishDay(again).Trust);
        Assert.Equal(c.Money, back.Money);
    }

    [Fact]
    public void Other_save_versions_are_refused_clearly() =>
        Assert.Contains("different version", Assert.Throws<InvalidDataException>(() => SaveFile.LoadCareer("{\"Version\":1}")).Message);
}

public class EmergencyTests
{
    static Simulation Run(Layout l, FireKind kind, int flight = 1)
    {
        var sim = new Simulation(l, Planner.StandardDay(), 1); sim.PlanFire(kind, flight);
        while (!sim.Finished && sim.Time < 10300)
        {
            sim.Step();
            if (sim.Ticks % 50 == 0) { sim.Alerts(); foreach (var f in sim.Flights) Assert.NotEmpty(sim.Why(f)); }
        }
        return sim;
    }

    [Theory, InlineData(FireKind.EngineFire), InlineData(FireKind.FuelSpill)]
    public void Fire_trucks_put_it_out_and_the_day_goes_on(FireKind kind)
    {
        var sim = Run(Presets.Thoughtful(), kind);
        Assert.True(sim.Finished); Assert.Equal(FireStage.Done, sim.Emergency!.Stage);
        Assert.True(sim.Emergency.FirstTruckAt > 0); Assert.False(sim.Emergency.Hurt);
        Assert.All(sim.FireTrucks, t => Assert.Equal(TruckState.Ready, t.State));
        Assert.Contains(sim.MakeReview().Lines, l => l.Text.Contains("first truck there"));
    }

    [Fact]
    public void Without_a_station_it_ends_worse()
    {
        var l = Presets.Thoughtful(); float with = Run(l, FireKind.EngineFire).Emergency!.Cost;
        l.FireStation = null;
        var sim = Run(l, FireKind.EngineFire);
        Assert.True(sim.Finished); Assert.True(sim.Emergency!.Hurt); Assert.True(sim.Emergency.Cost > with * 3);
    }

    [Fact]
    public void Where_the_station_stands_matters()
    {
        Assert.True(FireRoute.ResponseMinutes(new(-62, -40), true) <= Tuning.FireResponseMinutes);
        Assert.True(FireRoute.ResponseMinutes(new(-160, 50), true) > Tuning.FireResponseMinutes);
        Assert.NotNull(new Layout().CanPlaceFireStation(new(80, -40)));
    }
}

public class RunningDayTests
{
    [Fact]
    public void Money_comes_in_as_each_flight_leaves_and_midnight_adds_nothing_twice()
    {
        var c = Careers.New(3); foreach (var o in c.Offers.ToList()) c.Accept(o);
        float before = c.Funds; var sim = c.StartWholeDay(6 * 60); int rises = 0; float last = before;
        while (!sim.Finished)
        {
            int left = sim.Flights.Count(f => f.PushedAt >= 0); sim.Step();
            if (sim.Flights.Count(f => f.PushedAt >= 0) == left) continue;
            c.Settle(sim); if (c.Funds > last) rises++; last = c.Funds;
        }
        Assert.True(rises >= c.Contracts.Count - 1, $"{rises} rises");
        c.Settle(sim); float evening = c.Funds; int handled = c.FlightsHandled; Assert.Equal(before + sim.MakeReview().Result, evening, 0.5f);
        var report = c.FinishDay(sim);
        Assert.Equal(evening - report.Upkeep, c.Funds, 0.5f); Assert.Equal(handled, c.FlightsHandled); Assert.Equal(c.Contracts.Count, handled);
    }

    [Fact]
    public void Staff_cost_nothing_once_the_last_flight_has_gone()
    {
        var c = Careers.New(3); c.Accept(c.Offers[0]); var sim = c.StartWholeDay();
        while (!sim.Settled || sim.Ticks < 100) sim.Step();
        float wages = sim.Totals().Wages; while (!sim.Finished) sim.Step();
        Assert.Equal(wages, sim.Totals().Wages, 0.5f); Assert.InRange(sim.Minute, 24 * 60, 24 * 60 + 5);
    }

    [Fact]
    public void A_plane_that_can_never_leave_does_not_hold_up_the_next_day()
    {
        var c = Careers.New(3); c.Accept(c.Offers[0]); c.Layout.FuelTrucks = 0; var sim = c.StartWholeDay();
        Assert.Contains(sim.Alerts(), a => a.text.Contains("fuel truck"));
        while (!sim.Finished) { sim.Step(); Assert.True(sim.Minute < 29 * 60); }
        Assert.False(sim.Flights[0].OnTime); Assert.True(sim.Totals().DelayCosts > 0);
    }

    [Fact]
    public void Flights_signed_too_late_start_tomorrow()
    {
        var c = Careers.New(3); var sim = c.StartWholeDay(15 * 60); sim.Step();
        var early = c.Offers.First(o => o.Departs < 15 * 60);
        Assert.Null(c.Accept(early, sim)); Assert.Empty(sim.Flights); Assert.Empty(c.Plan());
        Assert.Null(c.Accept(early with { Id = 800, Departs = 19 * 60 }, sim)); Assert.Single(sim.Flights); Assert.Single(c.Plan());
        c.Cancel(c.Contracts[1], sim); Assert.True(sim.Flights[0].Dropped);
        while (!sim.Finished) sim.Step();
        int left = c.Contracts[0].DaysLeft; c.FinishDay(sim); Assert.Equal(left, c.Contracts[0].DaysLeft); Assert.Single(c.Plan());
    }

    [Fact]
    public void Runway_work_waits_until_no_plane_is_moving()
    {
        var c = Careers.New(3); foreach (var o in c.Offers.ToList()) c.Accept(o);
        var sim = c.StartWholeDay(); while (sim.AirfieldClear) sim.Step();
        var work = new Construction(); var longer = c.Layout.Copy(); longer.LongRunway = true; work.Order(longer, 1);
        Assert.False(work.Step(sim)); Assert.True(work.WaitingForRunway);
        while (!work.Step(sim)) sim.Step();
        Assert.True(sim.AirfieldClear); Assert.True(sim.Layout.LongRunway);
        while (!sim.Finished) sim.Step(); Assert.All(sim.Flights, f => Assert.True(f.OnTime));
    }
}

public class SecurityByGateTests
{
    /// <summary>The small terminal's secure wing for one stand, and a gate for pilots in a hut of its own.</summary>
    static Layout Mixed()
    {
        var l = Presets.SmallTerminal(2);
        l.Remove(l.Objects.First(o => o.Kind == Kind.Gate && o.Stand == 1));
        for (int x = 51; x <= 70; x++) for (int y = 0; y < 17; y++) if (l.ObjectAt(x, y) is null) l.SetTile(x, y, Tile.Floor);
        for (int y = 0; y < 18; y++) if (l.ObjectAt(51, y) is null) l.SetTile(51, y, Tile.Wall);
        foreach (var o in l.Objects.Where(o => o.X > 44 && o.X + o.W > 51 && o.Y < 17).ToList()) l.Remove(o);
        for (int y = 0; y < 18; y++) l.SetTile(51, y, Tile.Wall);
        l.SetTile(60, 17, Tile.Door); l.SetTile(61, 17, Tile.Door);
        Assert.Null(l.Place(Kind.Gate, 58, 0, 0, out var g)); g!.Stand = 1;
        return l;
    }

    [Fact]
    public void One_secure_gate_is_enough_for_airlines_while_pilots_use_the_open_one()
    {
        var l = Mixed(); var map = new SiteMap(l);
        Assert.Equal(Zone.Airside, map.GateZone(l.Objects.First(o => o.Kind == Kind.Gate && o.Stand == 0)));
        Assert.Equal(Zone.Landside, map.GateZone(l.Objects.First(o => o.Kind == Kind.Gate && o.Stand == 1)));
        List<FlightPlan> plan = [new(1, "buddy-air", "Dry Creek", "dixair-27", 9 * 60, 0), new(2, "local-pilots", "Dry Creek", "guzzy-tacoma", 9 * 60 + 10, 1), new(3, "local-pilots", "Dry Creek", "guzzy-tacoma", 11 * 60, 0), new(4, "local-pilots", "Dry Creek", "guzzy-tacoma", 11 * 60 + 10, 1)];
        Assert.DoesNotContain(map.Check(plan), i => i.Blocks);
        var sim = new Simulation(l, plan, 2); while (!sim.Finished && sim.Minute < 14 * 60) sim.Step();
        Assert.True(sim.Finished); Assert.Equal(0, sim.PeopleInside); Assert.Equal(0, sim.TotalMissed); Assert.All(sim.Flights, f => Assert.True(f.OnTime));
        // An airline at the open gate is refused, and told which gate.
        Assert.Contains(map.Check([plan[0] with { Stand = 1 }]), i => i.Blocks && i.Text.Contains("stand 2") && i.Text.Contains("isn't behind security"));
    }

    [Fact]
    public void The_terminal_grant_needs_only_one_secure_gate()
    {
        var c = Careers.New(); c.Layout = Mixed(); var g = Grant.All.First(g => g.Goal == GrantGoal.TerminalReady);
        Assert.Equal(1, c.Progress(g));
    }

    [Fact]
    public void Arrivals_with_no_way_out_are_noticed()
    {
        var l = Presets.SmallTerminal(2); l.Remove(l.Objects.First(o => o.Kind == Kind.ExitLane));
        var sim = new Simulation(l, [new(2, "local-pilots", "Dry Creek", "guzzy-tacoma", 9 * 60, 1)], 2); bool told = false;
        while (!sim.Finished && sim.Minute < 14 * 60) { sim.Step(); told |= sim.Ticks % 50 == 0 && sim.Alerts().Any(a => a.text.Contains("can't get out")); }
        Assert.True(told);
    }
}
