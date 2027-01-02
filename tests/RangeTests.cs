using AirportSim;
using Xunit;

public class RangeTests
{
    static Aerodrome Field(int seed = 1) => Scenario.Get("ranges")!.Make("Port Merrow", "PMR", seed * 100_003, "field");
    static List<int> Spots(Aerodrome a) => [.. a.Ground.Things.Where(t => t.Kind == ThingKind.TieDown && t.Pilot == 0).Select(t => t.Id)];
    /// <summary>A visitor of our own making, so a test knows exactly what it has.</summary>
    static Trip Visit(Aerodrome a, string name, double early, double late, double stay, double best = 0)
    {
        var t = new Trip { Id = a.NextId++, Name = name, State = TripState.Asking, Asked = a.Now, Deadline = a.Now + 600, Ranged = true, Early = early, Late = late, Best = best };
        t.Moves.Add(new Slot { Landing = true, At = best > 0 ? best : early, Lead = 2, Takes = 2 }); t.Moves.Add(new Slot { At = t.Moves[0].At + stay, Lead = 0, Takes = 2 }); a.Trips.Add(t); return t;
    }
    static Aerodrome Empty() { var a = Field(); a.Trips.Clear(); a.Coming.Clear(); return a; }

    [Fact]
    public void AnywhereInTheRangeIsAYesAndNothingElseIsFree()
    {
        var a = Empty(); int s = Spots(a)[0]; var t = Visit(a, "Ann", 600, 720, 60);
        for (double x = 600; x <= 720; x += 5) Assert.NotNull(a.Squeeze(t, x, s, out _));
        Assert.Equal(t.Type.LandingFee, a.LandingPay(t, 660)); Assert.Equal(MathF.Round(t.Type.LandingFee * 0.5f), a.LandingPay(t, 725));
        Assert.NotNull(a.Squeeze(t, 780, s, out _)); Assert.Null(a.Squeeze(t, 785, s, out var why)); Assert.Contains("can't come after", why);
        Assert.Null(a.Fit(t, 740, s)); Assert.True(t.Outside); Assert.True(a.Fixed(t)); Assert.Null(a.Squeeze(t, 660, s, out _));
    }

    [Fact]
    public void OthersSlideAsideWithinTheirOwnRange()
    {
        var a = Empty(); int s = Spots(a)[0]; var first = Visit(a, "Ann", 600, 720, 60); var second = Visit(a, "Ben", 600, 800, 60); var third = Visit(a, "Cat", 540, 700, 60);
        Assert.Null(a.Fit(first, 620, s)); Assert.Null(a.Fit(second, 700, s)); var moves = a.Squeeze(third, 590, s, out _)!; Assert.Equal(3, moves.Count); Assert.Equal(620, first.Moves[0].At);      // only a preview
        Assert.Null(a.Carry(moves)); Assert.Empty(a.ParkingClashes()); Assert.All(new[] { first, second, third }, t => Assert.InRange(t.Moves[0].At, t.Early, t.Late)); Assert.All(new[] { first, second, third }, t => Assert.Equal(60, t.Length));
        var long1 = Visit(a, "Dan", 600, 620, 240); Assert.Null(a.Squeeze(long1, 600, s, out var why)); Assert.NotEmpty(why); Assert.Equal(TripState.Asking, long1.State);
    }

    [Fact]
    public void AFixedVisitKeepsItsTimeButCanChangeItsPlace()
    {
        var a = Empty(); var s = Spots(a); var t = Visit(a, "Ann", 420, 600, 60); Assert.Null(a.Fit(t, 420, s[0])); while (a.Now < 395) a.Step(); Assert.True(a.Fixed(t));
        Assert.NotNull(a.Fit(t, 480, s[0])); Assert.Null(a.Fit(t, 420, s[1])); Assert.Equal(s[1], t.Spot); Assert.Equal(420, t.Moves[0].At);
        var other = Visit(a, "Ben", 430, 440, 60); Assert.Null(a.Squeeze(other, 440, s[1], out var why)); Assert.Contains("can't move", why);
    }

    [Fact]
    public void AVisitPlannedAMomentAgoCanBeTakenOutForNothing()
    {
        var a = Field(); var t = a.Asking.First(t => t.Planned); float good = a.Goodwill; Assert.True(a.OneDrag(t) is { } way && a.Carry(way) is null); Assert.True(a.Unbook(t)); Assert.Equal(TripState.Asking, t.State); Assert.Equal(good, a.Goodwill);
        Assert.True(a.OneDrag(t) is { } again && a.Carry(again) is null); while (a.Now < t.Deadline + 1 && !t.Moves[0].Started) a.Step(); Assert.False(a.CanUnbook(t));
    }

    [Fact]
    public void WholeDaysKeepEveryPromiseAndRepeatExactly()
    {
        string Play(int seed)
        {
            var a = Field(seed); var p = new RangePlayer(a, RangeStyle.StarOrGap); while (a.Day < 4)
            {
                a.Step(); p.Think(); if (a.Ticks % 200 != 0) continue;
                foreach (var t in a.Trips.Where(t => t.Ranged && t.State == TripState.Booked && !t.Outside && !t.Moves[0].Done)) { Assert.InRange(t.Moves[0].At, t.Early, t.Late); Assert.True(t.Length >= FieldTuning.ShortestStay); }
            }
            Assert.True(a.Books.Take(3).Sum(b => b.Visits) > 20); return a.Save();
        }
        for (int seed = 1; seed < 4; seed++) { var save = Play(seed); if (seed == 1) Assert.Equal(save, Play(seed)); }
    }

    [Fact]
    public void ATrialIsSavedAndOtherAirportsAreLeftAlone()
    {
        var a = Field(); for (int i = 0; i < 3000; i++) a.Step(); var b = Aerodrome.Load(a.Save()); Assert.True(b.Ranges); Assert.Equal(a.Save(), b.Save()); Assert.Contains($"\"Version\":{Aerodrome.RangeVersions + Aerodrome.SaveVersion}", a.Save());
        var plain = Scenario.Get("timetable")!.Make("Port Merrow", "PMR", 1, "field"); while (plain.Day < 2) plain.Step(); Assert.DoesNotContain(plain.Trips, t => t.Ranged); Assert.Contains($"\"Version\":{Aerodrome.SaveVersion}", plain.Save());
    }

    [Fact]
    public void SomebodyWhoCallsToSayTheyAreLateCantComeEarlierAfterAll()
    {
        int calls = 0; for (int seed = 1; seed < 9; seed++)
        {
            var a = Field(seed); var p = new RangePlayer(a, RangeStyle.StarOrGap) { Fixes = false }; var told = new Dictionary<Trip, double>();
            while (a.Day < 3) { a.Step(); p.Think(); foreach (var t in a.Trips.Where(t => t.RunsLate > 0)) if (told.TryAdd(t, t.Moves[0].At)) { calls++; Assert.True(a.Fixed(t) || a.CanStart(t).from >= t.Moves[0].At); } else Assert.True(t.Moves[0].At >= told[t]); }
        }
        Assert.True(calls > 3);
    }

    [Fact]
    public void VisitsWhoseTieDownIsGoneAreNamedAndCanMove()
    {
        var a = Empty(); int s = Spots(a)[0]; var t = Visit(a, "Ann", 600, 720, 60); var u = Visit(a, "Ben", 600, 720, 60); Assert.Null(a.Fit(t, 620, s)); Assert.Null(a.Fit(u, 620, Spots(a)[1])); t.Spot = u.Spot = 99999;
        Assert.Empty(a.ParkingClashes()); Assert.Contains(a.Alerts(), x => x.Text.Contains("Ann") && x.Text.Contains("no tie-down") && x.Plan); a.Step(); Assert.Null(a.Fit(t, 620, s)); Assert.DoesNotContain(a.Alerts(), x => x.Text.Contains("Ann"));
    }

    [Fact]
    public void WhoIsTakenOutStaysOutAndOnlyWhileItCanStillMove()
    {
        var a = Empty(); a.Clerk = a.AutoVisitors = true; var t = Visit(a, "Ann", 420, 600, 60); t.Planned = true; t.Deadline = 600; Assert.Null(a.Fit(t, 500, Spots(a)[0])); Assert.True(a.Unbook(t)); for (int i = 0; i < 100; i++) a.Step(); Assert.Equal(TripState.Asking, t.State);
        Assert.Null(a.Fit(t, 420, Spots(a)[0])); while (a.Now < 392) a.Step(); Assert.False(a.CanUnbook(t));
    }

    [Fact]
    public void WhoSleepsOverComesLateAndLeavesInTheMorning()
    {
        int nights = 0; for (int seed = 1; seed < 13; seed++) foreach (var t in Field(seed).Asking.Where(t => t.Nights > 0)) { nights++; Assert.Equal(1, t.Nights); foreach (double x in new[] { t.Early, t.Late }) { Assert.InRange(x % 1440, FieldTuning.Dawn, FieldTuning.Dusk); Assert.InRange((x + t.Length) % 1440, FieldTuning.Dawn, FieldTuning.Dusk); } }
        Assert.True(nights > 3);
    }

    [Fact]
    public void TheTrialKeepsItsThreeTieDowns()
    {
        foreach (string id in new[] { "ranges", "timetable" }) { var a = Scenario.Get(id)!.Make("Port Merrow", "PMR", 1, "field"); Assert.Equal("No more tie-downs in this trial.", a.OrderThing(ThingKind.TieDown, 30, 20, 0)); Assert.True(Aerodrome.Load(a.Save()).Trial); }
        Assert.NotEqual("No more tie-downs in this trial.", Aerodrome.New("Port Merrow", "PMR", 1, "field").OrderThing(ThingKind.TieDown, 30, 20, 0));
    }

    [Fact]
    public void AVisitOutsideItsRangeCanStillChangePlaceAndGoesBackInsideWhenTakenOut()
    {
        var a = Empty(); var s = Spots(a); var t = Visit(a, "Ann", 600, 720, 60); t.Planned = true; Assert.Null(a.Fit(t, 740, s[0])); Assert.Null(a.Fit(t, 740, s[1])); Assert.Equal(s[1], t.Spot); Assert.NotNull(a.Fit(t, 745, s[1]));
        t.Spot = 99999; Assert.Null(a.Fit(t, 740, s[2])); Assert.True(a.Unbook(t)); Assert.Equal(720, t.Moves[0].At); Assert.Equal(60, t.Length);
    }

    [Fact]
    public void TheLocalOnATieDownStaysForTheTrial()
    {
        var a = Field(); var p = a.Locals.First(p => a.Ground.Find(p.Home)?.Kind == ThingKind.TieDown); Assert.Equal("This pilot stays for the trial.", a.Evict(p)); Assert.Equal(3, Spots(a).Count);
    }
}
