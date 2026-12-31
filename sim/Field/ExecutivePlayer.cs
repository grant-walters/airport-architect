namespace AirportSim;

/// <summary>Plays the executive stage by itself, for tests and for checking the money. Requests are answered by <see cref="FieldPlayer"/>.</summary>
public sealed class ExecutivePlayer(Aerodrome a, bool careful = true)
{
    readonly FieldPlayer desk = new(a, careful, false); int step; double last = double.MinValue;
    public readonly List<string> Log = [];
    public List<string> Refused => desk.Refused;
    /// <summary>How often an impatient jet was let go first.</summary>
    public int LetFirst;
    /// <summary>Answers requests but builds nothing.</summary>
    public bool OnlyDesk;
    /// <summary>Builds only this many steps of its plan, to compare what each one earns.</summary>
    public int Steps = int.MaxValue; public bool Finished => step >= Steps && a.Jobs.Count == 0;

    public void Think()
    {
        desk.Think(); if (a.Now < last + 2) return; last = a.Now;
        foreach (var t in a.Impatient.ToList()) { if (careful && t.Next!.At - t.Wanted >= 10 && a.LetFirst(t) is null) LetFirst++; else a.LetWait(t); }
        if (!OnlyDesk && step < Steps && a.Jobs.Count == 0) Build();
    }

    static IEnumerable<int> Row(int x0, int x1, int y) => Enumerable.Range(x0, x1 - x0 + 1).Select(x => Grounds.At(x, y));
    static IEnumerable<int> Col(int x, int y0, int y1) => Enumerable.Range(y0, y1 - y0 + 1).Select(y => Grounds.At(x, y));

    void Build()
    {
        var s = a.Ground.Strips[0]; const float keep = 1500;
        bool Try(string what, float cost, Func<string?> order) { if (a.Money < cost + keep) return false; if (order() is { } no) { if (Log.Count == 0 || !Log[^1].EndsWith(no)) Log.Add($"day {a.Day} {what}: {no}"); return false; } Log.Add($"day {a.Day} {Planner.Clock(a.Minute)}  {what}, ${a.Money:N0} left"); step++; return true; }
        bool Thing(ThingKind k, int x, int y, int rot = 0) => Try(ThingDef.Get(k).Name, ThingDef.Get(k).Cost, () => a.OrderThing(k, x, y, rot));
        bool Room(string id) => a.Terminal is { } home && HallDesigns.Upgrade(home, id) is var plan && Try(id, Hall.Change(home.Hall, plan).cost, () => a.OrderHall(plan));
        bool Longer(int to) { int more = to - s.Length; return Try($"runway to {to * Grounds.Cell:F0} m", Aerodrome.LongerCost(s, more), () => a.OrderLonger(s, more, false)); }
        switch (step)
        {
            case 0: Try("taxiway", 1500, () => a.OrderSurface(Row(72, 80, 15), Cover.Taxiway)); break;
            case 1: Thing(ThingKind.JetStand, 73, 16); break;
            case 2: Try("road", 1000, () => a.OrderSurface(Row(53, 80, 25), Cover.Road)); break;
            case 3: Try("terminal", HallDesigns.Make().Cost, () => a.OrderThing(ThingKind.Terminal, 75, 23, 0)); break;
            case 4: Thing(ThingKind.JetStand, 76, 16); break;
            case 5: Thing(ThingKind.FuelDepot, 70, 23, 2); break;
            case 6: Thing(ThingKind.JetStand, 79, 16); break;
            case 7: Longer(FieldPlane.Get("guzzy-violation").NeedsSections(true)); break;
            case 8: Room("seats"); break;
            case 9: Room("kitchen"); break;
            case 10: Try("lights", Aerodrome.LightsPrice(s), () => a.OrderLights(s)); break;
            case 11: Try("taxiway", 2500, () => a.OrderSurface(Row(81, 94, 15), Cover.Taxiway)); break;
            case 12: Thing(ThingKind.JetHangar, 85, 16); break;
            case 13: Thing(ThingKind.JetStand, 82, 16); break;
            case 14: Room("quiet"); break;
            case 15: Longer(FieldPlane.Get("walterstream-w560").NeedsSections(true)); break;
            case 16: Thing(ThingKind.LargeStand, 91, 16); break;
            case 17: Try("fuel truck", ExecutiveTuning.TruckCost, () => a.BuyFuelTruck(a.Ground.Things.Find(t => t.Kind == ThingKind.FuelDepot)!)); break;
            case 18: Try("exit taxiway", 1500, () => a.OrderSurface(Col(94, 12, 14), Cover.Taxiway)); break;
            case 19: Room("catering"); break;
            case 20: Room("car"); break;
            case 21: Room("rooms"); break;
            case 22: Try("taxiway", 1500, () => a.OrderSurface(Row(95, 98, 15), Cover.Taxiway)); break;
            case 23: Thing(ThingKind.LargeStand, 95, 16); break;
        }
    }
}
