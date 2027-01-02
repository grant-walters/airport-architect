using AirportSim;
using Xunit;

/// <summary>Weather at the airfield: what it stops, what the forecast says, and that no flight is lost to it.</summary>
public class SkyTests
{
    static Aerodrome New(int seed = 1) => Aerodrome.New("Port Merrow", "PMR", seed);
    /// <summary>An airfield at six in the morning of the first day with this weather.</summary>
    static (Aerodrome a, Spell s) On(SkyKind kind, Func<Spell, bool>? also = null)
    {
        for (int seed = 1; seed < 400; seed++)
        {
            var a = New(seed); a.Thunderstorms = kind == SkyKind.Storm; a.Ticks = (long)(1440 * 2 * Tuning.SecondsPerGameMinute / Tuning.Tick); a.Books.Add(new DayBook { Day = 3 }); a.Coming.Clear(); a.LastAsked = a.Now;
            if (a.Forecast(3) is { } s && s.Kind == kind && (also is null || also(s))) return (a, s);
        }
        throw new Exception($"no {kind}");
    }
    static Trip Visit(Aerodrome a, double land, double leave, string plane = "guzzy-127", string name = "Visitor")
    {
        var t = new Trip { Id = a.NextId++, Name = name, Plane = plane, Flex = 10, Limit = 0.4, Deadline = 1e9, Asked = a.Now }; t.Moves.Add(new Slot { Landing = true, At = land }); t.Moves.Add(new Slot { At = leave }); a.Trips.Add(t);
        return t;
    }
    static void Until(Aerodrome a, double minute, Action? each = null) { while (a.Now < minute) { a.Step(); foreach (var t in a.Asking.ToList()) if (t.Asked > 0 && t.Deadline < 1e8) a.Decline(t); each?.Invoke(); } }
    static double Later(double at, double by) => Math.Ceiling(at / 5) * 5 + by;

    [Fact]
    public void Weather_comes_in_every_kind_never_in_the_first_days_and_shows_a_day_ahead()
    {
        var kinds = new Dictionary<SkyKind, int>(); int days = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            var a = New(seed); Assert.False(a.Thunderstorms); a.Thunderstorms = seed > 20; Assert.Null(a.Forecast(1)); Assert.Null(a.Forecast(2)); Assert.Null(a.Forecast(3));      // day 3 isn't known yet
            for (int d = 3; d < 23; d++, days++)
            {
                a.Ticks = (long)((d - 2) * 1440 * Tuning.SecondsPerGameMinute / Tuning.Tick); var ahead = a.Forecast(d); a.Ticks = (long)((d - 1) * 1440 * Tuning.SecondsPerGameMinute / Tuning.Tick); Assert.Equal(ahead, a.Forecast(d));
                if (ahead is { } s) { kinds[s.Kind] = kinds.GetValueOrDefault(s.Kind) + 1; Assert.True(s.Kind != SkyKind.Storm || a.Thunderstorms); Assert.InRange(s.To, s.From + 40, (d - 1) * 1440 + FieldTuning.Dusk + 20); }
            }
        }
        Assert.Equal(4, kinds.Count); Assert.InRange(kinds.Values.Sum() / (double)days, 0.5, 0.66);
    }

    [Fact]
    public void Fog_stops_landings_until_there_is_a_beam()
    {
        var (a, s) = On(SkyKind.Fog); var t = Visit(a, s.To - 30, s.To + 120); Assert.Contains(a.Clashes(t), c => c.Contains("Fog until")); var p = FieldPlane.Get("guzzy-127"); Assert.NotNull(a.Stops(p, true, s.To - 30)); Assert.Null(a.Stops(p, false, s.To - 30)); Assert.Null(a.Stops(p, true, s.To));
        Assert.Null(a.OrderBeam(a.Ground.Strips[0])); Assert.NotNull(a.OrderBeam(a.Ground.Strips[0])); while (a.Jobs.Count > 0) a.Step();
        Assert.True(a.Ground.Strips[0].Beam); Assert.Null(a.Stops(p, true, s.To - 30)); Assert.Contains("Landings are fine", a.Explain(s));
        Assert.Contains(a.News, n => n.Text.Contains("Landing beam")); Assert.True(Aerodrome.Load(a.Save()).Ground.Strips[0].Beam);
    }

    [Fact]
    public void Strong_wind_stops_small_planes_before_bigger_ones()
    {
        var (a, s) = On(SkyKind.Wind, s => s.Knots is > 16 and <= 21); double at = s.From + 10; FieldPlane small = FieldPlane.Get("guzzy-127"), big = FieldPlane.Get("guzzy-tacoma");
        Assert.NotNull(a.Stops(small, true, at)); Assert.NotNull(a.Stops(small, false, at)); Assert.Null(a.Stops(big, true, at)); Assert.Contains("Guzzy 127", a.Explain(s)); Assert.DoesNotContain("Tacoma", a.Explain(s));
    }

    [Theory, InlineData(SkyKind.Fog), InlineData(SkyKind.Wind), InlineData(SkyKind.Storm)]
    public void Flights_wait_it_out_with_a_reason_and_none_is_lost(SkyKind kind)
    {
        var (a, s) = On(kind); double land = Math.Max(s.To - 25, s.From); var trips = new List<Trip>();
        for (int i = 0; i < 2; i++) { var t = Visit(a, land, s.To + 60, name: $"Visitor {i}"); Assert.Null(a.Approve(t)); trips.Add(t); }
        Assert.Contains(a.Alerts(), x => x.Text.Contains("due in the")); var mover = trips[0]; float before = a.Goodwill;
        Until(a, s.To + 200, () => { if (kind != SkyKind.Fog && s.Covers(a.Now) && s.Covers(a.Now + 6)) Assert.DoesNotContain(a.Crafts, c => c.State is CraftState.Landing or CraftState.TakingOff or CraftState.Circling); });
        foreach (var t in trips) { Assert.True(t.Moves[0].Done, $"{t.Name} {t.Off}"); Assert.True(t.Moves[0].From + t.Moves[0].Lead >= s.To - 1); Assert.Equal(s.Word, t.Moves[0].HeldBy); Assert.Equal(land, t.Moves[0].HeldFrom); Assert.Contains(a.News, n => n.Text.StartsWith(t.Name) && n.Text.Contains($": {s.Word}.")); Assert.Equal("", t.Off); }
        Assert.Equal(2, trips.Select(t => t.Moves[0].At).Distinct().Count());
    }

    [Fact]
    public void Nobody_minds_being_moved_out_of_the_weather()
    {
        var (a, s) = On(SkyKind.Fog); double land = Later(s.From, 35); var t = Visit(a, land, s.To + 100); Assert.Null(a.Approve(t)); double by = s.To - land;
        Assert.True(by > t.Slack); Assert.Equal(1, a.Chance(t, s.To, s.To + 100)); float before = a.Goodwill; Assert.True(a.Propose(t, s.To, s.To + 100).yes); Assert.Equal(before, a.Goodwill); Assert.Empty(a.Caught(s));
        Assert.True(a.Chance(t, s.To + 60, s.To + 160) < 1); Assert.Contains("Fog", a.CantPropose(t, land, s.To + 100));
    }

    [Fact]
    public void Rain_keeps_landings_further_apart_but_not_takeoffs()
    {
        var (a, s) = On(SkyKind.Rain); double land = Later(s.From, 40); var t = Visit(a, land, s.To + 100, name: "First"); Assert.Null(a.Approve(t)); var m = t.Moves[0]; double free = m.At + m.Takes;
        var u = Visit(a, land + 60, s.To + 130, name: "Second"); Assert.Null(a.Approve(u)); var n = u.Moves[0]; a.Trips.Remove(u); double soon = free + n.Lead + 1;
        Assert.NotEmpty(a.Meets(u, n, soon)); Assert.Empty(a.Meets(u, n, soon + FieldTuning.WetGap)); Assert.Empty(a.Meets(u, new Slot { At = soon, Lead = n.Lead, Takes = n.Takes }, soon));
        // In the air too: booked right behind the first, the second one keeps its distance.
        u.Moves[0].At = Math.Ceiling(soon); u.State = TripState.Booked; a.Trips.Add(u); u.Spot = a.FreeHomes.Last(h => h.Kind == ThingKind.TieDown).Id; bool said = false;
        Until(a, land + 60, () => said |= a.Crafts.Exists(c => c.Trip == u.Id && c.Why.Contains("wet"))); Assert.True(said); Assert.True(n.Done); Assert.InRange(n.From - m.To, FieldTuning.WetGap - 0.1, FieldTuning.WetGap + 1.5);
    }

    [Fact]
    public void Lightning_stops_fueling_and_building_outside()
    {
        var (a, s) = On(SkyKind.Storm); Until(a, s.From - 90); a.Money = 9000; Assert.Null(a.OrderThing(ThingKind.Hangar, 55, 20, 0)); Until(a, s.From + 2); var j = a.Jobs[0]; float left = j.HoursLeft; Assert.True(left < j.Hours); Assert.Contains("thunderstorm", j.Why);
        var c = a.Crafts[0]; c.State = CraftState.Pumping; c.FuelLeft = 5; Assert.True(a.Lightning); Until(a, s.To - 1); Assert.Equal(left, j.HoursLeft); Assert.Equal(5, c.FuelLeft); Assert.Contains("lightning", a.Describe(c)); Until(a, s.To + 30); Assert.True(j.HoursLeft < left); Assert.True(c.FuelLeft <= 0);
    }

    [Theory, InlineData(1), InlineData(4), InlineData(7), InlineData(11)]
    public void Weeks_of_weather_lose_no_flight(int seed)
    {
        var a = New(seed); a.Thunderstorms = true; var p = new FieldPlayer(a, false); int held = 0; var seen = new HashSet<Slot>();
        while (a.Day < 15)
        {
            a.Step(); p.Think(); if (a.Ticks % 50 != 0) continue;
            foreach (var t in a.Trips) { Assert.True(t.Off.Length == 0 || t.Off.Contains("dark") || t.Off.Contains("long"), t.Off); foreach (var m in t.Moves) if (m.HeldBy.Length > 0 && seen.Add(m)) held++; }
        }
        Assert.InRange(held, 1, 60); Assert.DoesNotContain(a.News, n => n.Text.Contains("couldn't land"));
    }

    [Fact]
    public void Old_saves_get_weather_after_a_forecast_and_it_can_be_switched_off()
    {
        var a = New(3); a.SkyLuck = 0; var b = Aerodrome.Load(a.Save()); Assert.NotEqual(0ul, b.SkyLuck); Assert.Equal(b.Day + 2, b.SkyFrom); Assert.Equal(b.Save(), Aerodrome.Load(b.Save()).Save());
        var (c, _) = On(SkyKind.Rain); c.ClearSkies = true; Assert.Null(c.Forecast(3));
    }

    [Fact]
    public void Saved_jobs_keep_their_numbers()      // jobs are saved as numbers, so new kinds go at the end
        => Assert.Equal([8, 9, 10, 11], new[] { JobKind.Desk, JobKind.Room, JobKind.Lights, JobKind.Beam }.Select(k => (int)k));

    [Fact]
    public void Jets_take_more_wind_than_small_planes_but_not_any_amount()
    {
        Assert.All(FieldPlane.All, p => Assert.InRange(p.Wind, 10, 40)); var big = FieldPlane.Get("waltstream-w560"); Assert.Equal(big, FieldPlane.All.MaxBy(p => p.Wind));
        var (a, s) = On(SkyKind.Wind, s => s.Knots > FieldPlane.Get("guzzy-violation").Wind); Assert.NotNull(a.Stops(FieldPlane.Get("guzzy-violation"), true, s.From)); Assert.Null(a.Stops(big, true, s.From)); Assert.DoesNotContain("Violation", a.Explain(s)); a.Stage = 2; Assert.Contains("Violation", a.Explain(s));
    }

    [Fact]
    public void Whoever_is_booked_next_on_the_spot_of_a_held_up_visitor_gets_another()
    {
        var (a, s) = On(SkyKind.Wind, s => s.Knots is > 16 and <= 21 && s.To < 1440 * 2 + 16 * 60); var first = Visit(a, s.From - 200, Later(s.From, 20), name: "First"); Assert.Null(a.Approve(first)); var next = Visit(a, Later(s.From, 60), s.To + 90, "guzzy-tacoma", "Next"); Assert.Null(a.Approve(next));
        next.Spot = first.Spot; Until(a, s.To + 90); Assert.True(first.Moves[1].Done); Assert.True(first.Moves[1].At >= s.To); Assert.True(next.Moves[0].Done); Assert.Equal("", next.Moves[0].HeldBy); Assert.NotEqual(first.Spot, next.Spot); Assert.InRange(next.Moves[0].From - next.Moves[0].At, -10, 5);
    }

    [Fact]
    public void A_plane_caught_at_the_runway_goes_back_and_flies_later()
    {
        var (a, s) = On(SkyKind.Wind, s => s.Knots is > 16 and <= 21); var t = Visit(a, s.From - 200, Later(s.From, -40)); Assert.Null(a.Approve(t)); var c = () => a.Crafts.Find(c => c.Trip == t.Id)!;
        a.Ground.Strips[0].Closed = Closure.Open; Until(a, t.Moves[1].At - 20); while (c().State != CraftState.Holding) { a.Step(); Assert.True(a.Now < s.From); }
        a.Ticks = (long)Math.Ceiling((s.From + 1 - Aerodrome.StartMinute) * Tuning.SecondsPerGameMinute / Tuning.Tick);      // as if someone had kept the runway until now
        Until(a, s.From + 30, () => Assert.DoesNotContain(a.Crafts, x => x.State == CraftState.TakingOff)); Assert.True(c().State == CraftState.Parked); Assert.Equal(t.Spot, c().At); Assert.False(t.Moves[1].Started); Assert.Equal("strong wind", t.Moves[1].HeldBy);
        Until(a, t.Moves[1].At + 40); Assert.True(t.Moves[1].Done); Assert.Equal("", t.Off);
    }

    [Theory, InlineData(1), InlineData(2), InlineData(11), InlineData(5)]
    public void Jets_and_weather_get_along(int seed)
    {
        var a = Aerodrome.NewExecutive("Port Merrow", "PMR", seed); a.Thunderstorms = true; a.Money = 400_000; var p = new ExecutivePlayer(a); /* one who takes no risks with stands, so that only weather can upset the day */ int held = 0, back = 0, late = 0; var seen = new HashSet<Slot>(); var flying = new HashSet<int>(); var turned = new HashSet<int>(); var warned = new HashSet<int>(); var excused = new HashSet<(string, int)>();
        while (a.Day < 16)
        {
            a.Step(); p.Think();
            foreach (var c in a.Crafts) if (c.State != CraftState.TakingOff) flying.Remove(c.Id); else if (flying.Add(c.Id) && a.Stops(c.Type, false, a.Now) is not null) late++;
            if (a.Ticks % 50 != 0) continue;
            foreach (var c in a.Crafts) if (!c.TurnedBack) turned.Remove(c.Id); else if (turned.Add(c.Id)) back++;
            Assert.DoesNotContain(a.Crafts.Where(c => c.State == CraftState.Parked && a.Ground.Find(c.At)?.Kind != ThingKind.JetHangar).GroupBy(c => c.At), g => g.Count() > 1);
            // A jet that waits hours for a busy runway can keep the next one from landing. Small planes and weather both fill the runway, and the player is told well before.
            foreach (var n in a.News) if (n.At > a.Now - 10 && n.Text.IndexOf(" may find no free spot") is > 0 and var end && a.Trips.Find(t => t.Name == n.Text[..end] && t.State == TripState.Booked && !t.Moves[0].Done) is { } told) warned.Add(told.Id);
            foreach (var t in a.Trips) { Assert.True(t.Off.Length == 0 || t.Off == "couldn't land" && warned.Contains(t.Id) || t.Off.Contains("dark") || t.Off.Contains("long"), t.Off); if (t.Off == "couldn't land") excused.Add((t.Name, a.Day)); foreach (var m in t.Moves) if (m.HeldBy.Length > 0 && seen.Add(m) && t.Jet) held++; }
        }
        Assert.True(held + back > 0); Assert.InRange(back, 0, 10); Assert.Equal(0, late); Assert.True(a.JetFlights > 100); Assert.DoesNotContain(a.News, n => n.Text.IndexOf(" couldn't land") is > 0 and var end && !excused.Contains((n.Text[..end], (int)(n.At / 1440) + 1)));
    }
}
