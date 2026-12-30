using AirportSim;
using Xunit;

public class NavigationTests
{
    static NavGrid Open(int w, int h) { var g = new NavGrid(w, h); Array.Fill(g.Walk, true); return g; }

    [Fact]
    public void Open_floor_routes_are_straight_lines()
    {
        var g = Open(40, 30);
        var f = g.Build([0]);
        Assert.Equal(MathF.Sqrt(39 * 39 + 29 * 29), f.Dist[^1], 1);
        Assert.Equal(0, f.Way[^1]);
    }

    [Fact]
    public void Routes_go_round_walls_through_the_gap()
    {
        var g = Open(30, 30);
        for (int y = 0; y < 29; y++) g.Walk[y * 30 + 15] = false;
        var f = g.Build([0]);
        int start = 29;
        Assert.True(f.Dist[start] > 45);
        for (int at = start, n = 0; at != 0; n++) { Assert.True(g.Clear(at, f.Way[at])); at = f.Way[at]; Assert.True(n < 10); }
    }

    [Fact]
    public void Sealed_rooms_cannot_be_reached()
    {
        var g = Open(20, 20);
        for (int y = 0; y < 20; y++) g.Walk[y * 20 + 10] = false;
        Assert.False(g.Build([0]).Reaches(19));
    }

    [Fact]
    public void Crowd_gives_the_same_answer_every_time_on_many_cores()
    {
        static (float, float)[] Run()
        {
            var g = Open(100, 100);
            var f = g.Build([50 * 100 + 95]);
            var c = new Crowd(g, 3000);
            var r = new Random(5);
            for (int i = 0; i < 3000; i++) { int a = c.Add(new(r.NextSingle() * 60, r.NextSingle() * 100), 1.5f); c.Follow(a, f); }
            for (int i = 0; i < 200; i++) c.Step(0.1f);
            return [.. Enumerable.Range(0, 3000).Select(i => (c.X[i], c.Y[i]))];
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Nobody_walks_through_walls()
    {
        var g = Open(40, 20);
        for (int y = 0; y < 20; y++) if (y is not (9 or 10)) g.Walk[y * 40 + 20] = false;
        var f = g.Build([10 * 40 + 38]);
        var c = new Crowd(g, 400);
        var r = new Random(2);
        for (int i = 0; i < 400; i++) c.Follow(c.Add(new(1 + r.NextSingle() * 15, 1 + r.NextSingle() * 18), 1.6f), f);
        for (int s = 0; s < 900; s++)
        {
            c.Step(0.1f);
            for (int i = 0; i < 400; i++) Assert.True(g.CanWalk((int)c.X[i], (int)c.Y[i]));
        }
        Assert.True(Enumerable.Range(0, 400).Count(i => c.X[i] > 21) > 380);
    }
}
