using AirportSim;
using Xunit;

public class DelayTests
{
    static Thing Spot(int id, int x) => new() { Id = id, Kind = ThingKind.TieDown, X = x, Y = 16 };
    /// <summary>An airfield where visitors can only park this many tiles east of the usual place.</summary>
    static Aerodrome Far(int tiles)
    {
        var a = Aerodrome.New("Port Merrow", "PMR", 3); var g = a.Ground; a.Clerk = a.AutoVisitors = a.AutoLocals = true; for (int x = 40; x <= 62 + tiles; x++) if (g[Grounds.At(x, 15)] == Cover.Grass) g[Grounds.At(x, 15)] = Cover.DirtTaxiway;
        for (int y = 12; y <= 14; y++) g[Grounds.At(50, y)] = Cover.DirtTaxiway; g.Things.RemoveAll(t => t.Kind == ThingKind.TieDown && t.Pilot == 0); for (int i = 0; i < 3; i++) g.Things.Add(Spot(a.NextId++, 56 + tiles + i * 2)); a.GroundVersion++; return a;
    }

    [Fact]
    public void A_far_spot_is_named_as_the_cause_and_foreseen()
    {
        var near = Far(0); var far = Far(50); Reach R(Aerodrome a) => a.ReachOf(a.Ground.Things.Last(t => t.Kind == ThingKind.TieDown))!; Assert.True(R(near).Late < 5, $"{R(near)}"); Assert.True(R(far).Late > FieldTuning.LateAfter && R(far).Walk > 30, $"{R(far)}");
        var news = new List<FieldNews>(); var late = new List<double>(); int landed = 0;
        foreach (var a in new[] { near, far })
        {
            news.Clear(); FieldNews? last = null; var alerts = new HashSet<string>();
            for (int i = 0; i < 2 * 72000; i++) { a.Step(); if (a.News.LastOrDefault() is { } n && n != last) { last = n; news.Add(n); } if (i % 500 == 0) foreach (var x in a.Alerts().Where(x => x.Text.Contains("late flights"))) alerts.Add(x.Text); }
            var bad = news.Where(n => n.Text.Contains("took off") && n.Text.Contains("min late")).ToList(); landed = a.Books.Sum(b => b.Takeoffs);
            if (a == near) { Assert.DoesNotContain(bad, n => n.Text.Contains("Walk to")); Assert.Empty(alerts); }
            else { Assert.True(bad.Count(n => n.Text.Contains("Walk to Tie-down") && n.Where is not null) >= 2, string.Join("\n", news.Select(n => n.Text)) + landed); Assert.Contains(alerts, t => t.Contains("long walk to Tie-down")); Assert.Equal(a.Save(), Aerodrome.Load(a.Save()).Save()); }
        }
    }

    [Fact]
    public void Looking_ahead_agrees_with_what_happens()
    {
        var a = Far(25); var t = a.Ground.Things.Last(x => x.Kind == ThingKind.TieDown); var r = a.ReachOf(t)!; var walks = new List<double>(); var seen = new HashSet<int>();
        for (int i = 0; i < 3 * 72000; i++) { a.Step(); foreach (var x in a.Trips) if (x.Visitor && x.Ready > 0 && x.Spot == t.Id && seen.Add(x.Id)) walks.Add(x.Walked); }
        Assert.NotEmpty(walks); Assert.All(walks, w => Assert.InRange(w, r.Walk - 2, r.Walk + 2));
    }

    /// <summary>The careless player books flights so close together that planes are often still out. Then the walk is not to blame.</summary>
    [Fact]
    public void A_plane_that_was_still_out_is_not_blamed_on_the_walk()
    {
        int back = 0;
        foreach (int seed in new[] { 1, 2, 3, 4, 5, 6 })
        {
            var a = Aerodrome.New("Port Merrow", "PMR", seed); var player = new FieldPlayer(a, false); FieldNews? last = null;
            while (a.Day <= 8)
            {
                a.Step(); player.Think(); if (a.News.LastOrDefault() is not { } n || n == last) continue; last = n;
                Assert.DoesNotContain("Walk to", n.Text); Assert.DoesNotContain("people arrived late", n.Text); if (n.Text.Contains("wasn't back in time")) back++;
            }
            Assert.Empty(a.Far);
        }
        Assert.True(back > 0);
    }
}
