using AirportSim;
using Xunit;

public class LayoutTests
{
    static readonly int[] All = [0, 1, 2, 3];

    [Theory, InlineData("starter"), InlineData("thoughtful"), InlineData("openbox")]
    public void Presets_can_open_and_fit_the_budget(string name)
    {
        var l = name switch { "starter" => Presets.Starter(), "thoughtful" => Presets.Thoughtful(), _ => Presets.OpenBox() };
        Assert.DoesNotContain(new SiteMap(l).Check(All), i => i.Blocks);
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
        Assert.Contains(new SiteMap(l).Check(All), i => i.Blocks && i.Text.Contains("without going through security"));
    }

    [Fact]
    public void An_empty_plot_explains_what_is_missing() =>
        Assert.True(new SiteMap(Presets.Empty()).Check(All).Count(i => i.Blocks) >= 5);

    [Fact]
    public void Gates_only_fit_on_the_north_edge()
    {
        var l = new Layout(); l.Room(0, 0, 60, 30);
        Assert.NotNull(l.CanPlace(Kind.Gate, 10, 5, 0));
        Assert.Null(l.CanPlace(Kind.Gate, 10, 0, 0));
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
