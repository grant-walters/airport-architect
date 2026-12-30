using AirportSim;
using Xunit;

static class Day
{
    public static Simulation Run(Layout l, int seed = 1, Action<Simulation>? each = null)
    {
        var sim = new Simulation(l, Planner.StandardDay(), seed);
        while (!sim.Finished && sim.Time < 7300) { sim.Step(); each?.Invoke(sim); }
        return sim;
    }
}

// Several small classes, because xUnit runs classes side by side and whole days take a few seconds each.
public class WholeDayTests
{
    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void A_whole_day_finishes_with_everyone_accounted_for(int seed)
    {
        var sim = Day.Run(Presets.Starter(), seed);
        Assert.True(sim.Finished);
        Assert.Equal(0, sim.PeopleInside);
        Assert.All(sim.Flights, f => Assert.Equal(FlightPhase.Gone, f.Phase));
        foreach (var f in sim.Flights)
        {
            Assert.Equal(f.Expected, f.Boarded + f.Missed);
            Assert.Equal(f.BagsAccepted, f.BagsLoaded + f.BagsLost);
            Assert.Equal(f.ArrivalBags, f.ArrivalBagsOnCarousel);
        }
    }
}

public class ReplayTests
{
    [Fact]
    public void The_same_day_replays_exactly()
    {
        var a = Day.Run(Presets.Starter()).MakeReview(); var b = Day.Run(Presets.Starter()).MakeReview();
        Assert.Equal(a.Result, b.Result);
        Assert.Equal(a.Lines, b.Lines);
    }
}

public class LayoutMattersTests
{
    /// <summary>The design's third question: same equipment, same flights, different layout.</summary>
    [Fact]
    public void A_thoughtful_terminal_clearly_beats_an_open_box()
    {
        // One lucky morning can hide a bad layout, so punctuality is compared over several.
        int[] seeds = [1, 2, 3, 4];
        var good = new Review[4]; var box = new Review[4];
        Parallel.For(0, 8, i => { if (i < 4) good[i] = Day.Run(Presets.Thoughtful(), seeds[i]).MakeReview(); else box[i - 4] = Day.Run(Presets.OpenBox(), seeds[i - 4]).MakeReview(); });
        for (int i = 0; i < 4; i++)
        {
            Assert.True(good[i].Result > box[i].Result, $"seed {seeds[i]}: ${good[i].Result:F0} against ${box[i].Result:F0}");
            Assert.True(good[i].MoodAverage > box[i].MoodAverage);
        }
        Assert.True(good.Sum(r => r.OnTime) >= box.Sum(r => r.OnTime) + 4, $"{good.Sum(r => r.OnTime)} on time against {box.Sum(r => r.OnTime)}");
    }

    [Fact]
    public void Starter_terminal_works_but_leaves_room_to_improve()
    {
        var r = Day.Run(Presets.Starter()).MakeReview();
        Assert.InRange(r.OnTime, 2, 10);
        Assert.True(r.Boarded > r.Passengers * 0.9);
        Assert.NotEmpty(r.Lines);
    }
}

public class ExplanationTests
{
    [Fact]
    public void Every_late_plane_explains_itself()
    {
        Day.Run(Presets.Starter(), 1, sim =>
        {
            if (sim.Ticks % 50 != 0) return;
            foreach (var f in sim.Flights)
                if (f.PushedAt < 0 && sim.Minute > f.Plan.Departs + 2) Assert.True(sim.Why(f).Count >= 2, $"{f.Plan.Code} at {Planner.Clock(sim.Minute)}");
        });
    }
}

public class LiveEditTests
{
    [Fact]
    public void Building_during_the_day_does_not_lose_anyone()
    {
        var layout = Presets.Starter();
        var sim = new Simulation(layout, Planner.StandardDay(), 4);
        while (!sim.Finished && sim.Time < 7300)
        {
            sim.Step();
            if (sim.Ticks == 6000) { layout.Bulldoze(12, 37); layout.Bulldoze(8, 36); layout.Bulldoze(60, 22); sim.ApplyLayout(layout); }
            if (sim.Ticks == 6600)
            {
                Assert.Null(layout.Place(Kind.Security, 60, 22, 0, out _));
                Assert.Null(layout.Place(Kind.Security, 70, 22, 0, out _));
                layout.SetBelt(8, 36, BeltDir.West); layout.Tugs = 2; sim.ApplyLayout(layout);
            }
        }
        Assert.True(sim.Finished);
        Assert.Equal(0, sim.PeopleInside);
        Assert.All(sim.Flights, f => Assert.Equal(f.BagsAccepted, f.BagsLoaded + f.BagsLost));
    }
}

public class AirfieldTests
{
    [Theory, InlineData(2), InlineData(5)]
    public void Planes_never_overlap_on_the_ground(int seed)
    {
        Day.Run(Presets.Starter(), seed, sim =>
        {
            for (int i = 0; i < sim.Planes.Count; i++)
                for (int j = i + 1; j < sim.Planes.Count; j++)
                {
                    var (a, b) = (sim.Planes[i], sim.Planes[j]);
                    if (a.Height < 5 && b.Height < 5)
                        Assert.True(System.Numerics.Vector2.Distance(a.Pos, b.Pos) > 36, $"{a.Flight.Plan.Code} {a.Flight.Phase} and {b.Flight.Plan.Code} {b.Flight.Phase} at {Planner.Clock(sim.Minute)}");
                }
        });
    }

    [Fact]
    public void Standard_day_has_no_clashes() => Assert.Empty(Planner.Clashes(Planner.StandardDay()));
}

public class SaveTests
{
    [Fact]
    public void Saved_airports_load_unchanged()
    {
        var l = Presets.Thoughtful(); l.Objects[0].Open = false;
        var (back, plan) = SaveFile.Load(SaveFile.Write(l, Planner.StandardDay()));
        Assert.Equal(l.TotalCost(), back.TotalCost());
        Assert.False(back.Objects[0].Open);
        Assert.Equal(l.Floors[0].Belts, back.Floors[0].Belts);
        Assert.Equal(l.Zones, back.Zones);
        Assert.Equal(Planner.StandardDay(), plan);
    }
}

public class ChaosTests
{
    /// <summary>A player can build and tear down anything at any moment. Nothing may crash or lose count of people.</summary>
    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void Random_building_during_the_day_never_breaks_the_simulation(int seed)
    {
        var rng = new Random(seed);
        var layout = Presets.Starter();
        var sim = new Simulation(layout, Planner.StandardDay(), seed);
        while (!sim.Finished && sim.Time < 3900)
        {
            sim.Step();
            if (sim.Ticks % 150 != 0) continue;
            for (int k = 0; k < 3; k++)
            {
                int x = rng.Next(Layout.W), y = rng.Next(Layout.PavementY);
                switch (rng.Next(8))
                {
                    case 0: layout.Bulldoze(x, y); break;
                    case 1: layout.SetTile(x, y, (Tile)rng.Next(4)); break;
                    case 2: layout.SetBelt(x, y, (BeltDir)rng.Next(5)); break;
                    case 3: if (layout.Objects.Count > 0) layout.Objects.RemoveAt(rng.Next(layout.Objects.Count)); break;
                    case 4: if (layout.Objects.Count > 0) { var o = layout.Objects[rng.Next(layout.Objects.Count)]; o.Open = !o.Open; } break;
                    case 5: layout.Tugs = 1 + rng.Next(3); layout.BagCarts = 1 + rng.Next(4); layout.FuelTrucks = 1 + rng.Next(3); break;
                    default: var kind = (Kind)rng.Next(10); layout.Place(kind, kind == Kind.SortRoom ? 0 : x, kind == Kind.Gate && rng.Next(2) == 0 ? 0 : y, kind == Kind.Gate && rng.Next(2) == 0 ? 0 : rng.Next(4), out _); break;
                    case 6: if (layout.Objects.Count > 0) layout.Move(layout.Objects[rng.Next(layout.Objects.Count)].Id, x, y, rng.Next(4), out _); break;
                }
            }
            sim.ApplyLayout(layout);
            foreach (var f in sim.Flights) { sim.Why(f); sim.Checklist(f); sim.Whereabouts(f); }
            foreach (var o in sim.Layout.Objects) sim.Describe(o);
            sim.Alerts(); sim.MakeReview();
            Assert.Equal(sim.PeopleInside, Enumerable.Range(0, sim.Crowd.High).Count(i => sim.Crowd.Mode[i] != Move.None && sim.P[i].Type != PersonType.Cleaner));
            Assert.All(sim.Stations.Values, s => Assert.True(s.Inbound >= 0));
        }
    }
}
