using AirportSim;
using Xunit;

public class StartTests
{
    [Fact]
    public void Every_scenario_starts_and_survives_a_save()
    {
        Assert.Equal(Scenario.All.Length, Scenario.All.Select(s => s.Id).Distinct().Count());
        foreach (var s in Scenario.All)
        {
            var a = s.Make("Port Merrow", "PMR", 3, "field"); Assert.Equal(s.Id is "ranges" or "timetable" ? 1 : 2, a.Stage); Assert.True(a.Money > 1000); Assert.Equal(a.Save(), Aerodrome.Load(a.Save()).Save());
            for (int i = 0; i < 2000; i++) a.Step();
        }
    }

    [Fact]
    public void The_terminal_start_lacks_only_the_terminal()
    {
        var a = Scenario.Get("terminal")!.Make("Port Merrow", "PMR", 1, "field"); var jack = a.Wish(FieldPlane.Get("bybelcraft-jack-air"), true); Assert.Equal(["Needs a private terminal."], jack.Lacks.Take(1)); Assert.All(a.Ground.Things.Where(t => t.Kind is ThingKind.JetStand or ThingKind.FuelDepot), t => Assert.Null(a.Ground.Lacks(t))); Assert.Null(a.Ground.Strips[0].CantUse(FieldPlane.Get("guzzy-violation"))); Assert.Single(a.FuelTrucks);
        Assert.Null(a.OrderThing(ThingKind.Terminal, 75, 23, 0)); for (int i = 0; i < 400000 && !a.TerminalOpen; i++) a.Step(); Assert.True(a.TerminalOpen);
    }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(5)] [InlineData(77777)]
    public void The_busy_start_is_busy(int seed)
    {
        var a = Scenario.Get("busy")!.Make("Port Merrow", "PMR", seed, "field"); Assert.Equal(6, a.Day); Assert.True(a.Comfort >= 2 && a.JetFlights >= 15 && a.Ground.Things.Count(t => t.Kind == ThingKind.JetStand) >= 3, $"comfort {a.Comfort}, {a.JetFlights} jets"); Assert.DoesNotContain(a.Ground.Things, t => t.Kind == ThingKind.LargeStand);
    }

    [Fact]
    public void The_play_log_notes_what_happens_and_changes_nothing()
    {
        var a = Aerodrome.New("Port Merrow", "PMR"); var b = Aerodrome.New("Port Merrow", "PMR"); var rows = new List<string>(); var log = new PlayLog(a, rows.Add); log.Begin("test");
        void Run(Aerodrome x, bool noted)
        {
            Assert.Null(x.OrderThing(ThingKind.TieDown, 60, 13, 2)); if (noted) for (int i = 0; i < 100; i++) log.Watch(0.1, 1, false, true, false, "schedule");
            for (int i = 0; i < 80000; i++) { x.Step(); if (i == 30) { x.OrderThing(ThingKind.TieDown, 64, 13, 2); } if (i == 60) x.Withdraw(x.Jobs[^1]); foreach (var t in x.Asking.ToList()) if (x.Now > t.Asked + 5 && t.Id % 3 > 0) { if (t.Id % 3 == 1 || x.Clashes(t).Count > 0) x.Decline(t); else x.Approve(t); } if (noted) log.Watch(0.01, i > 500 ? 10 : 1, false, false, false, ""); }
        }
        Run(a, true); log.End(); Run(b, false); Assert.Equal(b.Save(), a.Save());
        string[] Of(string what) => [.. rows.Where(r => r.Split(',')[8] == what)];
        Assert.Contains("10 s with schedule", Assert.Single(Of("paused"))); Assert.Equal(2, Of("ordered").Length); Assert.Single(Of("withdrawn")); Assert.Single(Of("finished")); Assert.NotEmpty(Of("accepted")); Assert.NotEmpty(Of("declined")); Assert.NotEmpty(Of("not answered"));
        Assert.Contains("10x", Assert.Single(Of("speed"))); Assert.Contains("day 1:", Of("day over")[0]); Assert.Equal("stop", rows[^1].Split(',')[8]); Assert.All(rows, r => Assert.Equal(PlayLog.Columns.Split(',').Length, r[..r.IndexOf('"')].Split(',').Length));
    }
}
