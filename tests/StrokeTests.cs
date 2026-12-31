using System.Numerics;
using Xunit;

namespace AirportSim.Tests;

/// <summary>Drawing roads and taxiways by hand.</summary>
public class StrokeTests
{
    static List<(int x, int y)> Draw(Func<IReadOnlyList<int>, bool>? free, params (float x, float y)[] at)
    {
        var s = new Stroke((int)at[0].x, (int)at[0].y, free ?? (_ => true)); foreach (var (x, y) in at) s.To(new(x, y)); return [.. s.Tiles.Select(c => (c % Grounds.W, c / Grounds.W))];
    }
    static IEnumerable<(int, int)> Flat(int from, int to, int y) => Enumerable.Range(from, to - from + 1).Select(x => (x, y));

    [Fact]
    public void It_follows_the_pointer_and_not_a_corner_of_its_own()
    {
        Assert.Equal([.. Flat(5, 9, 5), (9, 6), (9, 7), (9, 8), (10, 8), (11, 8)], Draw(null, (5, 5), (9, 5), (9, 8), (11, 8)));
        var jump = Draw(null, (5, 5), (30, 12)); Assert.Equal(33, jump.Count); foreach (var (p, q) in jump.Zip(jump.Skip(1))) Assert.Equal(1, Math.Abs(p.x - q.x) + Math.Abs(p.y - q.y));      // a fast mouse leaves no gaps
    }

    [Fact]
    public void Dragging_back_takes_tiles_away()
    {
        Assert.Equal(Flat(5, 8, 5), Draw(null, (5, 5), (15, 5), (8, 5)));
        Assert.Equal([(5, 5)], Draw(null, (5, 5), (15, 5), (15, 9), (15, 5), (5, 5)));
    }

    [Fact]
    public void A_shaky_hand_draws_a_straight_line()
    {
        Assert.Equal(Flat(5, 20, 5), Draw(null, (5, 5), (8, 5.4f), (10, 5.65f), (13, 4.4f), (20, 5)));      // just over the edge of the tile
        Assert.Equal(Flat(5, 20, 5), Draw(null, (5, 5), (9, 5), (9, 6), (11, 6), (11, 5), (20, 5)));         // and right into the next row and back
        var random = new Random(4); for (int n = 0; n < 200; n++) Assert.Equal(Flat(5, 40, 5), Draw(null, [.. Enumerable.Range(0, 71).Select(i => (5 + i / 2f, i is 0 or 70 ? 5 : 5 + (float)(random.NextDouble() * 1.3 - 0.65)))]));
    }

    [Fact]
    public void It_still_goes_around_something_in_the_way()
    {
        int wall = Grounds.At(10, 5); var way = Draw(line => !line.Contains(wall), (5, 5), (9, 5), (9, 6), (11, 6), (11, 5), (15, 5));
        Assert.Contains((10, 6), way); Assert.DoesNotContain((10, 5), way);
    }

    [Fact]
    public void Scribbling_never_leaves_a_gap_or_a_tile_twice()
    {
        var random = new Random(7);
        for (int n = 0; n < 2000; n++)
        {
            float x = 20, y = 20; var s = new Stroke(20, 20, _ => true);
            for (int i = 0; i < 60; i++)
            {
                s.To(new(x += random.Next(-3, 4), y += random.Next(-3, 4))); var way = s.Tiles.ToList(); Assert.Equal(way.Count, way.Distinct().Count());
                for (int k = 1; k < way.Count; k++) Assert.Equal(1, Math.Abs(way[k] % Grounds.W - way[k - 1] % Grounds.W) + Math.Abs(way[k] / Grounds.W - way[k - 1] / Grounds.W));
            }
        }
    }

    [Fact]
    public void Shift_keeps_it_straight()
    {
        var s = new Stroke(5, 5, _ => true); s.To(new(9, 9)); s.To(new(20, 8), true); Assert.Equal(16, s.Tiles.Count()); Assert.All(s.Tiles, c => Assert.Equal(5, c / Grounds.W)); s.To(new(500, -9)); Assert.All(s.Tiles, c => Assert.InRange(c, 0, Grounds.Cells - 1));
    }
}
