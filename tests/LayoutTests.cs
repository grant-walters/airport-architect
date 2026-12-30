using AirportSim;
using Xunit;

public class LayoutTests
{
    static readonly int[] All = [0, 1, 2, 3];

    [Theory, InlineData("starter"), InlineData("thoughtful"), InlineData("openbox")]
    public void Presets_can_open_and_fit_the_budget(string name)
    {
        var l = name switch { "starter" => Presets.Starter(), "thoughtful" => Presets.Thoughtful(), _ => Presets.OpenBox() };
        Assert.DoesNotContain(new SiteMap(l).Check(All, []), i => i.Blocks);
        Assert.True(l.TotalCost() <= Tuning.StartingBudget, $"{name} costs {l.TotalCost()}");
    }

    [Fact]
    public void Comparison_terminals_have_the_same_equipment()
    {
        static string Kit(Layout l) => string.Join(",", l.Objects.Where(o => o.Kind != Kind.Sign).GroupBy(o => o.Kind).OrderBy(g => g.Key).Select(g => g.Key + "" + g.Count()));
        Assert.Equal(Kit(Presets.OpenBox()), Kit(Presets.Thoughtful()));
    }

    [Fact]
    public void A_gap_round_security_stops_the_airport_opening()
    {
        var l = Presets.Starter();
        l.SetTile(30, 24, Tile.Door);
        Assert.Contains(new SiteMap(l).Check(All, []), i => i.Blocks && i.Text.Contains("walk round security"));
    }

    [Fact]
    public void An_empty_plot_explains_what_is_missing() =>
        Assert.True(new SiteMap(Presets.Empty()).Check(All, []).Count(i => i.Blocks) >= 5);

    [Fact]
    public void Gates_go_in_any_outside_wall()
    {
        var l = new Layout(); l.Room(20, 10, 60, 40);
        Assert.NotNull(l.CanPlace(Kind.Gate, 30, 20, 0));       // indoors
        Assert.Null(l.CanPlace(Kind.Gate, 30, 10, 0));          // north
        Assert.Null(l.CanPlace(Kind.Gate, 59, 20, 1));          // east
        Assert.Null(l.CanPlace(Kind.Gate, 20, 20, 3));          // west
        Assert.Null(l.CanPlace(Kind.Gate, 30, 39, 2));          // south
        Assert.NotNull(l.CanPlace(Kind.Gate, 30, 10, 2));       // backwards
    }

    [Theory, InlineData(58, 5, 1), InlineData(14, 5, 3), InlineData(20, 10, 2)]
    public void People_walk_round_the_building_from_a_side_gate(int x, int y, int rot)
    {
        var l = Presets.Office(); var gate = l.Objects.First(o => o.Kind == Kind.Gate && o.Stand == 0);
        if (rot == 1) x = 63;
        Assert.Null(l.Move(gate.Id, x, y, rot, out var moved)); Assert.Equal(0, moved!.Stand);
        var sim = new Simulation(l, [new(1, "local-pilots", "Dry Creek", "guzzy-tacoma", 9 * 60, 0)], 3);
        while (!sim.Finished && sim.Minute < 14 * 60)
        {
            sim.Step();
            for (int i = 0; i < sim.Crowd.High; i++)
                if (sim.Crowd.Mode[i] == Move.Scripted && sim.P[i].State is PState.WalkingToPlane or PState.LeavingPlane && sim.Crowd.Pos(i) is var at && Layout.InLot((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y)))
                    Assert.False(l[(int)at.X, (int)at.Y] == Tile.Wall && l.ObjectAt((int)at.X, (int)at.Y) is null, $"through a wall at {at}");
        }
        Assert.True(sim.Finished); Assert.True(sim.Flights[0].OnTime);
    }

    [Fact]
    public void Moving_something_is_free_and_puts_the_wall_back()
    {
        var l = Presets.SmallTerminal(); int cost = l.TotalCost(); var lane = l.Objects.First(o => o.Kind == Kind.Security); lane.Open = false;
        Assert.Null(l.Move(lane.Id, 30, 15, 0, out var moved)); Assert.False(moved!.Open);
        Assert.Equal(Tile.Wall, l[37, 17]); Assert.InRange(l.TotalCost(), cost - 1, cost + 1);
        Assert.NotNull(l.Move(moved.Id, 0, 25, 0, out _)); Assert.NotNull(l.Find(moved.Id));
    }

    [Fact]
    public void Fire_stations_fit_between_runway_and_taxiway_and_refusals_say_why()
    {
        var l = new Layout();
        Assert.Null(l.CanPlaceFireStation(new(80, -122))); Assert.Null(l.CanPlaceFireStation(new(80, -220))); Assert.Null(l.CanPlaceFireStation(new(-62, -40)));
        Assert.Contains("runway", l.CanPlaceFireStation(new(80, -150))); Assert.Contains("taxiway", l.CanPlaceFireStation(new(80, -92)));
        Assert.Contains("planes park", l.CanPlaceFireStation(new(80, -40))); Assert.Contains("terminal", l.CanPlaceFireStation(new(80, 20)));
        Assert.True(FireRoute.ResponseMinutes(new(80, -122), true) < 2);
        l.LongRunway = false; l.FireStation = new(345, -130); Assert.Contains("Move it first", l.CantExtendRunway());
    }

    [Fact]
    public void Objects_cannot_overlap()
    {
        var l = new Layout(); l.Room(0, 0, 60, 30);
        Assert.Null(l.Place(Kind.Food, 10, 10, 0, out _));
        Assert.NotNull(l.CanPlace(Kind.Seats, 12, 11, 0));
    }

    [Fact]
    public void Turned_objects_keep_their_public_side_consistent()
    {
        var o = new PlacedObject { Kind = Kind.CheckIn, X = 10, Y = 10, Rot = 0 };
        Assert.Equal((10, 12), o.ToTile(0, 2));     // south
        Assert.Equal((9, 10), new PlacedObject { Kind = Kind.CheckIn, X = 10, Y = 10, Rot = 1 }.ToTile(0, 2)); // west
        Assert.Equal((11, 9), new PlacedObject { Kind = Kind.CheckIn, X = 10, Y = 10, Rot = 2 }.ToTile(0, 2)); // north
        Assert.Equal((12, 11), new PlacedObject { Kind = Kind.CheckIn, X = 10, Y = 10, Rot = 3 }.ToTile(0, 2)); // east
    }

    [Fact]
    public void A_cut_belt_means_bags_are_carried_by_hand()
    {
        var l = Presets.Starter();
        var desk = l.Objects.Last(o => o.Kind == Kind.CheckIn);
        Assert.True(new SiteMap(l).BeltFor(desk) >= 0);
        l.Bulldoze(8, 36);
        Assert.True(new SiteMap(l).BeltFor(desk) < 0);
    }

    [Fact]
    public void Copies_do_not_share_anything()
    {
        var a = Presets.Starter(); var b = a.Copy();
        b.Bulldoze(b.Objects[0].X, b.Objects[0].Y); b.SetTile(100, 45, Tile.Wall);
        Assert.NotEqual(a.Objects.Count, b.Objects.Count);
        Assert.Equal(Tile.Floor, a[100, 45]);
    }
}
