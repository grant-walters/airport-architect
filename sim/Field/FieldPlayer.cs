namespace AirportSim;

/// <summary>
/// Plays the airfield by itself, for checking the money and for tests. It answers requests the way a sensible beginner would and
/// buys the next useful thing when it can.
/// </summary>
public sealed class FieldPlayer(Aerodrome a, bool careful = true, bool builds = true, bool runwayFirst = false)
{
    public readonly List<string> Log = [], Refused = [];
    /// <summary>Whether it gives free places to people on the waiting list.</summary>
    public bool Leases = true;
    /// <summary>Days on which each step of the plan was ordered.</summary>
    int step; double last = double.MinValue;

    public void Think()
    {
        if (a.Now < last + 2) return;       // looks up every couple of minutes
        last = a.Now;
        foreach (var t in a.Asking.ToList())
        {
            if (a.Now < t.Asked + 4) continue;
            if (!careful) { if (a.Approve(t) is not null) a.Decline(t); continue; }
            if (a.Clashes(t).Count == 0) a.Approve(t); else if (a.NearestFree(t) is { } o && a.Chance(t, o.First, o.Second) >= 0.7) a.Propose(t, o.First, o.Second); else { Refused.Add(a.Clashes(t)[0]); a.Decline(t); }
        }
        if (Leases) foreach (var home in a.FreeHomes.ToList())
        {   // keeps three tie-downs for visitors
            if (home.Kind == ThingKind.TieDown && a.FreeHomes.Count(h => h.Kind == ThingKind.TieDown) <= (a.Day < 3 ? 2 : 3)) continue;
            var p = a.Waiting.Where(p => a.CantLease(p, home) is null && (home.Kind == ThingKind.TieDown || p.WantsHangar)).MaxBy(p => p.Rent + p.Keen * 60);
            if (p is not null) a.Lease(p, home);
        }
        if (builds && a.Jobs.Count == 0) Build();
    }

    void Did(string what) { Log.Add($"day {a.Day} {Planner.Clock(a.Minute)}  {what}, ${a.Money:N0} left"); step++; }

    void Build()
    {
        float keep = 400; var s = a.Ground.Strips[0];
        static IEnumerable<int> Row(int x0, int x1, int y) => Enumerable.Range(Math.Min(x0, x1), Math.Abs(x1 - x0) + 1).Select(x => Grounds.At(x, y));
        static IEnumerable<int> Col(int x, int y0, int y1) => Enumerable.Range(Math.Min(y0, y1), Math.Abs(y1 - y0) + 1).Select(y => Grounds.At(x, y));
        bool Can(float cost) => a.Money >= cost + keep;
        // Hangars stand in a row north of the lane, reached from the taxiway that also gives planes a way off the runway.
        bool Hangar(int x) { if (!Can(ThingDef.Get(ThingKind.Hangar).Cost) || a.OrderThing(ThingKind.Hangar, x, 16, 0) is not null) return false; Did("hangar"); return true; }
        if (runwayFirst && step == 3 && a.Trips.Count > 0)
        {   // someone who wants the paved runway before anything else
            if (!s.AllPaved && Can(a.PavePrice(s).cost)) { a.OrderPaving(s, Closure.Nights); Log.Add($"day {a.Day} paving at night"); return; }
            if (!s.AllPaved) return;
        }
        switch (step)
        {
            case 0: { var way = Row(50, 71, 15).Concat(Col(71, 12, 14)).ToList(); if (Can(a.PlanSurface(way, Cover.DirtTaxiway).cost) && a.OrderSurface(way, Cover.DirtTaxiway) is null) Did("first taxiway"); break; }
            case 1: Hangar(50); break;
            case 2: if (Can(300) && a.OrderThing(ThingKind.TieDown, 58, 16, 0) is null) Did("tie-down"); break;
            case 3: Hangar(52); break;
            case 4: if (Can(300) && a.OrderThing(ThingKind.TieDown, 60, 16, 0) is null) Did("tie-down"); break;
            case 5: if (Can(600) && a.OrderDesk() is null) Did("front desk"); break;
            case 6: a.Hire(true); a.AutoVisitors = false; Did("hired someone for the desk"); break;
            case 7: Hangar(54); break;
            case 8: if (Can(1200) && a.OrderThing(ThingKind.Pump, 50, 13, 2) is null) Did("second pump"); break;
            case 9: Hangar(56); break;
            case 10: if (Can(FieldTuning.TruckCost) && a.BuyTruck() is null) Did("second truck"); break;
            case 11: if (Can(a.PavePrice(s).cost) && a.OrderPaving(s, Closure.Nights) is null) Did("paving at night"); break;
            case 12: { int more = FieldTuning.GoalRunway - s.Length; if (Can(more * s.Wide * (FieldTuning.DirtRunwayCost + FieldTuning.PavedRunwayCost)) && a.OrderLonger(s, more, false) is null) Did("longer runway"); break; }
            case 13: if (Can(a.PavePrice(s).cost) && a.OrderPaving(s, Closure.Nights) is null) Did("paving the rest"); break;
        }
    }
}
