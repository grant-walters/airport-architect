using System.Numerics;
using AirportSim;
using Xunit;

/// <summary>The second stage: private jets, comfort, short notice, fuel trucks, jet hangars and lights.</summary>
public class ExecutiveTests
{
    static Aerodrome New(int seed = 1) => Aerodrome.NewExecutive("Port Merrow", "PMR", seed);
    static IEnumerable<int> Row(int x0, int x1, int y) => Enumerable.Range(x0, x1 - x0 + 1).Select(x => Grounds.At(x, y));
    static Thing Put(Aerodrome a, ThingKind k, int x, int y, int rot = 0) { var t = new Thing { Id = a.NextId++, Kind = k, X = x, Y = y, Rot = rot }; a.Ground.Things.Add(t); return t; }
    /// <summary>With everything a jet needs already standing, and a terminal with these rooms.</summary>
    static Aerodrome Ready(int seed, params string[] rooms)
    {
        var a = New(seed); foreach (int c in Row(72, 94, 15)) a.Ground[c] = Cover.Taxiway; foreach (int c in Row(53, 80, 25)) a.Ground[c] = Cover.Road; for (int y = 12; y <= 14; y++) a.Ground[Grounds.At(94, y)] = Cover.Taxiway;
        var s = a.Ground.Strips[0]; s.Length = FieldPlane.Get("waltstream-w560").NeedsSections(true); s.Paved = [.. Enumerable.Repeat((byte)1, s.Length)];
        Put(a, ThingKind.JetStand, 73, 16); Put(a, ThingKind.JetStand, 76, 16); Put(a, ThingKind.JetStand, 79, 16); Put(a, ThingKind.JetHangar, 85, 16); Put(a, ThingKind.LargeStand, 91, 16);
        a.Ground.Things.Add(HallDesigns.Place(a.NextId++, 75, 23, 0, rooms)); a.GroundVersion++; a.BuyFuelTruck(Put(a, ThingKind.FuelDepot, 70, 23, 2)); return a;
    }
    static readonly string[] all = HallDesigns.Extras;
    static FieldPlane Jack => FieldPlane.Get("bybelcraft-jack-air"); static FieldPlane Violation => FieldPlane.Get("guzzy-violation"); static FieldPlane Big => FieldPlane.Get("waltstream-w560");

    [Fact]
    public void Starts_like_a_finished_first_stage()
    {
        var a = New(); Assert.Equal(2, a.Stage); Assert.True(a.Ground.Strips[0].AllPaved); Assert.All(a.Ground.Things, t => Assert.Null(a.Ground.Lacks(t))); Assert.True(a.Locals.Count() >= 5);
        Assert.Equal(0, a.Comfort); Assert.All(Aerodrome.Jets, p => Assert.False(a.Wish(p).Comes)); Assert.DoesNotContain(a.JetCalls, c => c.Pilot == 0);
        Assert.Equal(1, Aerodrome.New("Port Merrow", "PMR", 1).Stage);
    }

    [Fact]
    public void Comfort_decides_who_comes_and_says_what_is_missing()
    {
        var a = Ready(1); Assert.Equal(1, a.Comfort); Assert.True(a.Wish(Jack).Comes); Assert.True(a.Wish(Violation) is { Comes: true, Curious: true }); Assert.Contains("comfort", Assert.Single(a.Wish(Big).Lacks));
        void Have(params string[] rooms) { a.Ground.Things.Remove(a.Terminal!); a.Ground.Things.Add(HallDesigns.Place(a.NextId++, 75, 23, 0, rooms)); a.GroundVersion++; }
        Have("kitchen", "seats"); Assert.Equal(2, a.Comfort); Assert.False(a.Wish(Violation).Curious);
        Have("kitchen", "seats", "quiet"); Assert.Equal(3, a.Comfort); Assert.True(a.Wish(Big).Curious);
        a.SetOpen(a.Terminal!.Hall!.Fittings.First(f => f.Kind == "stove"), false); Assert.Equal(1, a.Comfort); Assert.Equal("nothing hot to eat", a.Misses(2));
        Have(all); Assert.Equal(ComfortPlan.Top, a.Comfort);
        a.CrowdedUntil = a.Now + 10; Assert.Equal(ComfortPlan.Top - 1, a.Comfort); Assert.Equal("nowhere left to sit", a.Misses(ComfortPlan.Top));
    }

    [Fact]
    public void The_terminal_stays_open_while_builders_change_it()
    {
        var a = Ready(1); a.Money = 20000; var home = a.Terminal!; var plan = HallDesigns.Upgrade(home, "kitchen"); var (cost, _, back) = Hall.Change(home.Hall, plan); Assert.Equal(0, back); Assert.Null(a.OrderHall(plan)); Assert.Equal(20000 - cost, a.Money);
        Assert.NotNull(a.OrderHall(HallDesigns.Upgrade(home, "seats"))); Assert.True(a.TerminalOpen); while (a.Jobs.Count > 0) { a.Step(); Assert.True(a.Now < 4000); }
        Assert.Contains(home.Hall!.Rooms, r => r.Kind == "kitchen"); Assert.Null(a.OrderHall(HallDesigns.Upgrade(home, "seats"))); while (a.Jobs.Count > 0) { a.Step(); Assert.True(a.Now < 6000); }
        Assert.Equal(2, a.Comfort);
    }

    [Fact]
    public void A_visit_lands_is_fueled_waits_and_is_reviewed()
    {
        var a = Ready(1, all); bool lounge = false, filling = false, ride = false; Trip? t = null; float before = 0;
        while (t is not { State: TripState.Over } || !t.Moves[1].Done)
        {
            a.Step(); Assert.True(a.Now < 1440 * 4, "no jet came and left again"); foreach (var x in a.Impatient.ToList()) a.LetWait(x);
            if (t is null && a.Asking.FirstOrDefault(x => x.Jet && x.Visitor && x.WantsFuel && a.Clashes(x).Count == 0) is { } y && a.Approve(y) is null) { t = y; before = a.Today.Sums[(int)MoneyKind.Fuel]; }
            if (t is null) continue; lounge |= a.InLounge > 0; ride |= a.Rides.Count > 0; filling |= a.FuelTrucks.Exists(f => f.State == FuelState.Filling);
        }
        Assert.True(lounge && filling && ride, $"lounge {lounge}, fuel {filling}, car {ride}"); var note = Assert.Single(a.Reviews); Assert.Equal(t.Name, note.Name); Assert.InRange(note.Stars, 4, 5); Assert.Equal(2, a.JetFlights);
    }

    [Fact]
    public void An_impatient_jet_can_go_first_and_others_move()
    {
        int seen = 0;
        for (int seed = 1; seed <= 3 && seen < 2; seed++)
        {
            var a = Ready(seed, all); var p = new FieldPlayer(a);
            while (a.Now < 1440 * 6 && seen < 2)
            {
                a.Step(); p.Think();
                foreach (var t in a.Impatient.ToList())
                {
                    var others = a.InFrontOf(t); Assert.NotEmpty(others); Assert.True(t.Next!.At > t.Wanted); float liked = a.Goodwill;
                    if (a.LetFirst(t) is { } no) { Assert.True(t.Next.At > t.Wanted, no); a.LetWait(t); continue; }
                    seen++; Assert.Equal(t.Wanted, t.Next.At); Assert.True(a.Goodwill < liked); Assert.All(others, o => Assert.True(o.move.At > t.Wanted)); Assert.DoesNotContain(t, a.Impatient);
                }
            }
        }
        Assert.True(seen >= 2);
    }

    [Fact]
    public void A_jet_hangar_holds_three_or_one_big_and_one_small()
    {
        var a = Ready(1, all); var h = a.Ground.Things.First(t => t.Kind == ThingKind.JetHangar); int id = 9000; Pilot Own(FieldPlane p, int bay) { var o = new Pilot { Id = id++, Name = "Someone", Plane = p.Id, Home = h.Id, Bay = bay }; a.Pilots.Add(o); return o; }
        int first = a.FreeBay(h, Big); Assert.InRange(first, 0, 1); Own(Big, first); Assert.Equal(-1, a.FreeBay(h, Big)); int left = a.FreeBay(h, Violation); Assert.InRange(left, 0, 2); Own(Violation, left); Assert.Equal(-1, a.FreeBay(h, Jack));
    }

    [Fact]
    public void Lights_stretch_the_day()
    {
        var a = Ready(1); var s = a.Ground.Strips[0]; int dusk = a.Dusk; Assert.True(s.DarkAt(21 * 60)); a.Money = 50000; Assert.Null(a.OrderLights(s)); while (a.Jobs.Count > 0) { a.Step(); Assert.True(a.Now < 4000); }
        Assert.True(s.Lit); Assert.True(a.Dusk > dusk); Assert.False(s.DarkAt(21 * 60)); Assert.NotNull(a.CantLight(s));
    }

    [Theory, InlineData(1), InlineData(2), InlineData(4)]
    public void Jets_never_share_the_runway_or_run_into_each_other(int seed)
    {
        var a = Ready(seed, all); var p = new ExecutivePlayer(a) { OnlyDesk = true }; double stuck = 0; int jets = 0; a.Ground.Strips[0].Lit = true;
        while (a.Now < 1440 * 6)
        {
            a.Step(); p.Think(); if (a.Ticks % 5 != 0) continue;
            foreach (var c in a.Crafts.Where(c => c.State == CraftState.TakingOff && c.Speed < 1)) if (a.Ground.Strips.Find(s => s.Id == c.Strip) is { } from) Assert.False(from.DarkAt(a.Minute + 15) && from.DarkAt(a.Minute - 15), $"day {a.Day} {a.Minute}");
            foreach (var s in a.Ground.Strips) Assert.True(a.Crafts.Count(c => c.Strip == s.Id) + a.Trucks.Count(t => t.Strip == s.Id) <= 1);
            foreach (var c in a.Crafts) { if (c.Moves && c.Type.Size > 0) jets++; foreach (var d in a.Crafts) if (c.Id < d.Id && c.Height <= 0 && d.Height <= 0 && (c.Moves || d.Moves) && Vector2.Distance(c.Pos, d.Pos) < 7) Assert.Fail($"{Planner.Clock(a.Minute)} {c.Plane} {c.State} at {c.Pos} touches {d.Plane} {d.State} at {d.Pos}"); }
            stuck = Math.Max(stuck, a.Trips.Where(t => t.State == TripState.Booked && t.Next is { Guess: false }).Select(t => a.Now - t.Next!.At).DefaultIfEmpty().Max());
        }
        Assert.True(jets > 100); Assert.True(a.JetFlights > 20, $"{a.JetFlights} flights"); Assert.True(stuck < 90, $"someone waited {stuck:F0} minutes");
    }

    [Fact]
    public void Saving_in_the_middle_changes_nothing()
    {
        var a = Ready(3, all); var p = new ExecutivePlayer(a) { OnlyDesk = true }; while (a.Now < 1440 * 2 + 700) { a.Step(); p.Think(); }
        var b = Aerodrome.Load(a.Save()); for (int i = 0; i < 60000; i++) { a.Step(); b.Step(); }
        Assert.Equal(a.Money, b.Money); Assert.Equal(a.Goodwill, b.Goodwill); Assert.Equal(a.Reviews.Count, b.Reviews.Count); Assert.Equal(a.Crafts.Select(c => c.Pos), b.Crafts.Select(c => c.Pos)); Assert.Equal(a.FuelTrucks.Select(c => c.Pos), b.FuelTrucks.Select(c => c.Pos));
    }

    [Fact]
    public void An_automatic_player_finishes_the_stage()
    {
        var a = New(3); var p = new ExecutivePlayer(a); bool done = false; while (!done && a.Now < 1440 * 21) { a.Step(); p.Think(); if (a.Ticks % 600 == 0) done = a.NextStage().All(r => r.Done); }
        Assert.True(done, string.Join(", ", a.NextStage().Where(r => !r.Done).Select(r => $"{r.Text}: {r.Detail}"))); Assert.True(a.Day >= 8, $"done on day {a.Day}, which is too quick");
    }

    [Fact]
    public void A_room_closed_during_the_day_is_paid_for_that_day()
    {
        var a = Aerodrome.NewExecutive("Test", "TST"); float before = a.WagesPerDay;
        var t = HallDesigns.Place(a.NextId++, 75, 23, 0, "kitchen"); a.Ground.Things.Add(t); float open = a.WagesPerDay; Assert.True(open > before);
        var kitchen = t.Hall!.Fittings.First(f => f.Kind == "stove"); a.SetOpen(kitchen, false); Assert.Equal(open, a.WagesPerDay);
        int day = a.Day; while (a.Day == day) a.Step(); Assert.Equal(open - kitchen.Def.Wage, a.WagesPerDay, 2);
    }

    [Fact]
    public void Guests_spend_more_when_the_terminal_is_better()
    {
        var spend = ComfortPlan.Now.Spend; Assert.Equal(ComfortPlan.Top + 1, spend.Count); Assert.Equal(spend.Order(), spend);
        float Earned(int steps) { var a = Aerodrome.NewExecutive("Test", "TST"); a.Money = 200_000; var p = new ExecutivePlayer(a) { Steps = steps }; while (a.Day < 5) { a.Step(); p.Think(); } Assert.True(a.JetFlights > 4); return a.Books.Sum(b => b.Sums[(int)MoneyKind.VisitorParking]); }
        Assert.True(Earned(10) > Earned(7));
    }

    /// <summary>A visitor who hasn't landed makes way for a jet, while someone else has the same tie-down right after.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void Making_way_never_books_a_tie_down_twice(bool spare)
    {
        var a = Ready(1, all); a.Trips.Clear(); a.JetCalls.Clear(); var free = a.Ground.Things.Where(t => t.Kind == ThingKind.TieDown && t.Pilot == 0).ToList(); foreach (var t in free.Skip(spare ? 2 : 1)) a.Ground.Things.Remove(t);
        double w = Math.Ceiling(a.Now / 5) * 5 + 90; int spot = free[0].Id;
        Trip Add(string plane, int where, double land, double leave) { var t = new Trip { Id = a.NextId++, State = TripState.Booked, Plane = plane, Name = plane + a.NextId, Spot = where, People = 1 }; t.Moves.Add(new Slot { Landing = true, At = land }); t.Moves.Add(new Slot { At = leave }); a.Trips.Add(t); typeof(Aerodrome).GetMethod("Measure", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(a, [t]); return t; }
        var jet = Add("guzzy-violation", a.Ground.Things.First(t => t.Kind == ThingKind.JetStand).Id, a.Now - 60, w + 60); jet.Moves[0].Done = true; jet.Wanted = w; jet.DecideBy = a.Now + 8;
        var first = Add("guzzy-127", spot, w, w + 30); var second = Add("guzzy-127", spot, w + 40, w + 150);
        Assert.Contains(a.InFrontOf(jet), o => o.trip == first); var no = a.LetFirst(jet);
        if (spare) { Assert.Null(no); Assert.True(first.Moves[0].At > w); Assert.NotEqual(first.Spot, second.Spot); }
        else { Assert.NotNull(no); Assert.Equal(w, first.Moves[0].At); Assert.Equal(w + 30, first.Moves[1].At); Assert.Equal(spot, first.Spot); Assert.Equal(w + 60, jet.Next!.At); }
    }

    [Fact]
    public void Jet_guests_go_back_to_town_when_their_plane_leaves_tomorrow_instead()
    {
        var a = Ready(1, all); Trip? t = null; Party? P() => a.Parties.Find(x => t is not null && x.Trip == t.Id && x.Departing);
        while (P() is not { State: PartyState.Lounge })
        {
            a.Step(); Assert.True(a.Now < 1440 * 4, "no jet guests waited to leave"); foreach (var x in a.Impatient.ToList()) a.LetWait(x);
            if (t is null or { State: TripState.Over } && a.Asking.FirstOrDefault(x => x.Jet && x.Visitor && a.Clashes(x).Count == 0) is { } y && a.Approve(y) is null) t = y;
        }
        double tomorrow = Math.Floor(a.Now / 1440 + 1) * 1440; t!.Limit = 1e9; t.Refused = 2e9; var (yes, words) = a.Propose(t, t.Moves[0].At, tomorrow + 600); Assert.True(yes, words);
        while (a.Now < tomorrow + 120) a.Step(); Assert.DoesNotContain(a.Parties, x => x.Trip == t.Id); while (!t.Moves[1].Done) { a.Step(); Assert.True(a.Now < tomorrow + 700); }
    }

    [Fact]
    public void A_shed_only_brings_a_Jack_Air_now_and_then()
    {
        (int jack, int others) Asked(bool terminal)
        {
            int jack = 0, others = 0;
            for (int seed = 1; seed <= 3; seed++)
            {
                var a = Ready(seed, all); if (!terminal) a.Ground.Things.Remove(a.Terminal!); a.Trips.Clear(); a.JetCalls.Clear(); var p = new ExecutivePlayer(a) { OnlyDesk = true }; var seen = new HashSet<int>();
                while (a.Day <= 7) { a.Step(); foreach (var x in a.Asking) if (x.Jet && x.Visitor && seen.Add(x.Id)) { if (x.Plane == Jack.Id) jack++; else others++; } p.Think(); }
            }
            return (jack, others);
        }
        var shed = Asked(false); var house = Asked(true);
        Assert.Equal(0, shed.others); Assert.InRange(shed.jack, 1, 14); Assert.True(house.jack > shed.jack * 4, $"{house.jack} with a terminal, {shed.jack} without"); Assert.True(house.others > 0);
        var b = Ready(1, all); b.Ground.Things.Remove(b.Terminal!); Assert.Contains(b.Wish(Violation).Lacks, l => l.Contains("private terminal")); Assert.False(b.Wish(Jack, toStay: true).Comes);
    }

    static (Aerodrome a, Trip jet) OneStand(double land, double leave)
    {
        var a = Ready(1, all); a.Trips.Clear(); a.JetCalls.Clear(); a.Coming.Clear(); var stands = a.Ground.Things.Where(t => t.Kind is ThingKind.JetStand or ThingKind.LargeStand).ToList(); foreach (var t in stands.Skip(1)) a.Ground.Things.Remove(t);
        a.Clerk = a.AutoLocals = a.AutoVisitors = false; return (a, Jet(a, land, leave));
    }
    static Trip Jet(Aerodrome a, double land, double leave)
    {
        var t = new Trip { Id = a.NextId++, State = TripState.Asking, Plane = "guzzy-violation", Name = "Visitor " + a.NextId, People = 2, Flex = 30, Asked = a.Now, Deadline = a.Now + 60, CallAt = leave - 30 }; t.Moves.Add(new Slot { Landing = true, At = land }); t.Moves.Add(new Slot { At = leave, Guess = true });
        a.Trips.Add(t); typeof(Aerodrome).GetMethod("Measure", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(a, [t]); return t;
    }
    static double Leaving(Aerodrome a, Trip t, double until) { while (a.Now < until && !t.Moves[1].Done && t.State != TripState.Over) { a.Step(); foreach (var x in a.Asking.ToList()) a.Decline(x); foreach (var x in a.Impatient.ToList()) a.LetWait(x); } return a.Now; }

    [Fact]
    public void A_stand_can_be_booked_again_the_same_day_at_a_risk()
    {
        var (a, first) = OneStand(540, 660); Assert.Null(a.Approve(first));
        // Not before the first one plans to leave
        var v = Jet(a, 650, 860); Assert.Contains("before about 11:00", a.CantApprove(v)); Assert.NotNull(a.CantPropose(v, 650, 860));
        // Then at a risk, which gets smaller, until there is none
        Assert.Null(a.CantPropose(v, 660, 860)); Assert.StartsWith("Risky", a.Tight(v, 660, 860)); Assert.Contains(first.Name, a.Tight(v, 660, 860)); Assert.Null(a.Tight(v, 795, 960));
        double Odds(double at) => a.StillThere(first, at); Assert.True(Odds(660) > 0.4); Assert.True(Odds(720) < Odds(660)); Assert.True(Odds(760) < Odds(720)); Assert.Equal(0, Odds(780));
        // The one before gets the same warning about the one after
        var early = Jet(a, 440, 535); Assert.Null(a.CantApprove(early)); Assert.StartsWith("Risky", a.Tight(early)); Assert.Contains(first.Name, a.Tight(early));
        // The front desk never takes a risk by itself, and other times that are offered are safe
        Assert.NotEmpty(a.Clashes(early)); if (a.NearestFree(v) is { } o) Assert.Null(a.Tight(v, o.First, o.Second));
    }

    /// <summary>One guest group stays much longer than it said, and the next jet is already booked on the stand.</summary>
    [Theory, InlineData(20), InlineData(-30), InlineData(65)]
    public void After_a_risky_booking_both_jets_get_through(int late)
    {
        var (a, first) = OneStand(480, 600); Assert.Null(a.Approve(first)); first.CallAt = 570 + late; var v = Jet(a, 620, 800); Assert.Null(a.Approve(v)); Assert.Equal(first.Spot, v.Spot);
        Leaving(a, first, 1000); Assert.True(first.Moves[1].Done, "the first never left"); Leaving(a, v, 1300);
        if (late < 60) { Assert.True(v.Moves[0].Done, $"the second never landed: {v.Off}"); Assert.True(v.Moves[1].Done); }
        if (late > 0) Assert.True(!v.Moves[0].Done || v.Moves[0].To > 625, "it can't have landed before the stand was free");
        double gone = a.Now + 20; while (a.Now < gone) a.Step();
        Assert.DoesNotContain(a.Crafts, c => c.Trip == first.Id || c.Trip == v.Id && v.Moves[1].Done);
    }

    [Fact]
    public void Saves_from_before_the_largest_jet_was_renamed_still_load()
    {
        var a = Ready(1, all); a.HappyJets["waltstream-w560"] = 2; a.CouldCome.Add("waltstream-w560"); string old = a.Save().Replace("waltstream", "walterstream"); Assert.Contains("walterstream-w560", old);
        Assert.Equal(a.Save(), Aerodrome.Load(old).Save());
    }

    [Fact]
    public void Lights_go_in_only_while_the_runway_is_closed()
    {
        var a = Ready(1); var s = a.Ground.Strips[0]; a.Money = 50000; while (a.Minute < 12 * 60) a.Step(); Assert.Null(a.OrderLights(s)); var j = a.Jobs[^1]; Assert.Equal(Closure.Nights, s.Closed); Assert.False(s.ClosedAt(a.Now));
        while (a.Minute < s.WorkFrom - 1) { a.Step(); Assert.False(j.Started); } Assert.NotEqual("", j.Why);
        while (a.Jobs.Contains(j)) { float left = j.HoursLeft; bool shut = s.ClosedAt(a.Now); a.Step(); Assert.True(shut || j.HoursLeft == left); Assert.True(a.Now < 4000); }
        Assert.True(s.Lit); Assert.Equal(Closure.Open, s.Closed);
    }

    [Fact]
    public void A_jet_that_cannot_leave_is_noticed_and_explained()
    {
        var a = Ready(1, all); a.Trips.Clear(); a.JetCalls.Clear(); double w = Math.Ceiling(a.Now / 5) * 5 + 40; void Call(string name, params object[] with) => typeof(Aerodrome).GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(a, with);
        Trip Add(string plane, ThingKind where, double land, double leave) { var t = new Trip { Id = a.NextId++, State = TripState.Booked, Plane = plane, Name = plane + a.NextId, Spot = a.Ground.Things.First(x => x.Kind == where && x.Pilot == 0).Id, People = 1 }; t.Moves.Add(new Slot { Landing = true, At = land }); t.Moves.Add(new Slot { At = leave }); a.Trips.Add(t); Call("Measure", t); return t; }
        var jet = Add("guzzy-violation", ThingKind.JetStand, a.Now - 60, w + 30); jet.Moves[0].Done = true; jet.Wanted = w; jet.DecideBy = a.Now + 12; var first = Add("guzzy-127", ThingKind.TieDown, w, w + 90);
        double until = jet.DecideBy; while (a.Now < until - 1) a.Step(); Assert.Contains(jet, a.Impatient); while (a.Now < until + 1) a.Step(); Assert.Empty(a.Impatient);
        Assert.Contains(a.News, n => n.Text.StartsWith(jet.Name) && n.Text.Contains(first.Name) && n.Text.Contains("didn't choose")); Assert.Equal(0, a.JetTrouble);
        a.Trips.Clear(); a.Ground.Strips[0].Lit = false; while (a.Minute < 18 * 60 + 40) a.Step(); a.Trips.Clear();
        var late = Add("guzzy-violation", ThingKind.JetStand, a.Now - 60, a.Now + 30); late.Moves[0].Done = true; late.Moves[1].Guess = true; Call("CallForPlane", late, late.Moves[1]); Assert.Equal(1, a.JetTrouble); Assert.Contains(a.News, n => n.Text.Contains("no runway lights"));
    }

    [Fact]
    public void Rents_in_older_saves_rise_to_the_new_prices()
    {
        var a = Ready(1); a.Pilots.Clear(); foreach (var (plane, hangar, rent) in new[] { ("guzzy-127", true, 100f), ("guzzy-127", false, 50), ("waltstream-w560", true, 950), ("guzzy-violation", true, 380), ("bybelcraft-jack-air", true, 240) }) a.Pilots.Add(new() { Id = a.NextId++, Name = "Pilot", Plane = plane, WantsHangar = hangar, Rent = rent });
        string now = $"\"Version\":{Aerodrome.SaveVersion}", save = a.Save(); Assert.Contains(now, save); float[] Rents(int version) => [.. Aerodrome.Load(save.Replace(now, $"\"Version\":{version}")).Pilots.Take(5).Select(p => p.Rent)];
        Assert.Equal([100, 50, 950, 380, 240], Rents(3)); Assert.Equal([100, 90, 1501, 749, 499], Rents(2)); Assert.Equal([200, 126, 1501, 749, 499], Rents(1));
    }
}
