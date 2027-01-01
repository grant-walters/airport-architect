namespace AirportSim;

/// <summary>
/// A ready-made start, for players who want to skip ahead and for trying something new without replaying what comes before it. Each one is made by
/// code, never from a stored save, so it can't go out of date. To add one, add an entry to <see cref="All"/>.
/// </summary>
public sealed record Scenario(string Id, string Name, string About, Func<string, string, int, string, Aerodrome> Make)
{
    public static readonly Scenario[] All =
    [
        new("executive", "Executive stage", "A paved runway, based pilots and a front desk, on the day private jets begin to call.", Aerodrome.NewExecutive),
        new("terminal", "First private terminal", "Jet stands, fuel, a road and money in the bank. Only the private terminal is missing.", FirstTerminal),
        new("busy", "Busy executive airport", "Six days in, with a good terminal and jets every day. Large stands and luxury come next.", Busy),
        new("live", "Trial: direct planes live", "A busy small airfield without a timetable. Planes turn up, and you say who lands and who takes off.", LiveTrial),
        new("timetable", "The same field, with a timetable", "For comparing: the same airfield, pilots and money, run the usual way with booked times.", Timetable),
    ];
    public static Scenario? Get(string id) => Array.Find(All, s => s.Id == id);

    static Aerodrome FirstTerminal(string name, string code, int seed, string title)
    {
        var a = Aerodrome.NewExecutive(name, code, seed, title); var g = a.Ground;
        for (int x = 72; x <= 80; x++) g[Grounds.At(x, 15)] = Cover.Taxiway;
        for (int x = 53; x <= 80; x++) if (g[Grounds.At(x, 25)] == Cover.Grass) g[Grounds.At(x, 25)] = Cover.Road;
        foreach (int x in new[] { 73, 76 }) g.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.JetStand, X = x, Y = 16 });
        var depot = new Thing { Id = a.NextId++, Kind = ThingKind.FuelDepot, X = 70, Y = 23, Rot = 2 }; g.Things.Add(depot); a.AddFuelTruck(depot);
        var s = g.Strips[0]; s.Length = FieldPlane.Get("guzzy-violation").NeedsSections(true); s.Paved = [.. Enumerable.Repeat((byte)1, s.Length)];
        a.Money = ExecutiveTuning.TerminalStartMoney; a.GroundVersion++; return a;
    }

    /// <summary>The automatic player runs the airport for five days, so everything in it was really built and paid for. Takes a few seconds.</summary>
    static Aerodrome Busy(string name, string code, int seed, string title)
    {
        var a = Aerodrome.NewExecutive(name, code, seed, title); var player = new ExecutivePlayer(a) { Steps = 16 };      // everything up to the large stands
        for (double until = 5 * 1440 + Aerodrome.StartMinute; a.Now < until;) { a.Step(); player.Think(); }
        a.Money = MathF.Max(a.Money, ExecutiveTuning.BusyStartMoney);
        return a;
    }

    static Aerodrome LiveTrial(string name, string code, int seed, string title) => SmallField(name, code, seed, title, true);
    static Aerodrome Timetable(string name, string code, int seed, string title) => SmallField(name, code, seed, title, false);

    /// <summary>The first stage a few days in: six based pilots, two ways off a dirt runway, and money for a few improvements. The sky is clear, so the two ways of playing can be compared.</summary>
    static Aerodrome SmallField(string name, string code, int seed, string title, bool live)
    {
        var a = Aerodrome.New(name, code, seed, title); var g = a.Ground; a.Live = live; a.ClearSkies = true;
        for (int x = 50; x <= 71; x++) g[Grounds.At(x, 15)] = Cover.DirtTaxiway; for (int y = 12; y <= 14; y++) g[Grounds.At(71, y)] = Cover.DirtTaxiway;
        a.StartTrial(); a.GroundVersion++; return a;
    }
}
