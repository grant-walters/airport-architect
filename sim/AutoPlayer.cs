namespace AirportSim;

/// <summary>
/// Plays the campaign by simple rules, without looking at the screen. It is used to test whole campaigns and to
/// tune money. It is meant to be a sensible beginner, not a good player.
/// </summary>
public static class AutoPlayer
{
    /// <summary>Everything a careful beginner would do before opening for the day.</summary>
    public static void Prepare(Career c)
    {
        foreach (var g in c.OpenGrants.ToList())
            if (c.ActiveGrants.Count < Career.MaxGrants && Wants(c, g)) c.TakeGrant(g);
        if (c.Stage == 1) Airfield(c); else Regional(c);
        c.CollectGrants();
        foreach (var o in c.Offers.OrderByDescending(Worth).ToList())
        {
            // Never more than the building has gates for, and leave room at the runway.
            int stand = c.FreeStand(o);
            if (stand < 0 || !c.Layout.Objects.Exists(g => g.Kind == Kind.Gate && g.Stand == stand)) continue;
            if (c.Contracts.Exists(x => Math.Abs(x.Departs - o.Departs) < 5)) continue;
            if (c.Stage > 1 && o.Type.Seats > 120 && !c.Layout.Objects.Exists(x => x.Kind == Kind.Security && c.Layout.Objects.Count(y => y.Kind == Kind.Security) > 1)) continue;
            if (c.Stage > 1 && o.Type.Private && c.Contracts.Count > c.Layout.Stands * 3) continue;
            c.Accept(o);
        }
        c.CollectGrants();
        if (c.Money < 0 && c.Loan < c.LoanLimit) c.Borrow(MathF.Min(10_000, c.LoanLimit - c.Loan));
        else if (c.Loan > 0 && c.Money > 40_000) c.Repay(10_000);
    }

    static float Worth(Offer o) => o.Type.LandingFee + o.Type.FuelProfit + o.Fee * o.Type.Seats;

    static bool Wants(Career c, Grant g) => g.Goal switch
    {
        GrantGoal.LongRunway => c.Money + g.Advance > 25_000, GrantGoal.FireResponse or GrantGoal.TerminalReady => c.Layout.LongRunway, GrantGoal.Pluto => c.Reputation > 55, _ => true,
    };

    static bool Try(Career c, float keep, Action<Layout> change)
    {
        var next = c.Layout.Copy(); change(next);
        if (c.Rules.FreeMoney || c.Money - (next.TotalCost() - c.Layout.TotalCost()) >= keep) { c.Layout = next; return true; }
        return false;
    }

    static void Airfield(Career c)
    {
        var l = c.Layout;
        if (!l.Objects.Exists(o => o.Kind == Kind.Toilet)) Try(c, 6000, n => n.Place(Kind.Toilet, 46, 6, 0, out _));
        if (!l.Objects.Exists(o => o.Kind == Kind.Food)) Try(c, 6000, n => { n.Place(Kind.Food, 26, 6, 0, out _); n.Place(Kind.Seats, 48, 3, 0, out _); });
        if (l.Stands == 2 && c.Contracts.Count >= 6) Try(c, 5000, n => { n.Stands = 3; n.Room(64, 0, 106, 11); n.SetTile(64, 5, Tile.Door); n.SetTile(64, 6, Tile.Door); n.Place(Kind.Gate, 98, 0, 0, out _); });
        if (c.Trust["local-pilots"] < 50) return;
        if (!l.LongRunway)
        {
            if (c.Money < Catalog.LongRunwayCost + 5000 && c.Money + c.LoanLimit - c.Loan > Catalog.LongRunwayCost + 5000) while (c.Money < Catalog.LongRunwayCost + 5000 && c.Borrow(5000) is null) { }
            if (!Try(c, 3000, n => n.LongRunway = true)) return;
        }
        if (c.Layout.FireStation is null && !Try(c, 3000, n => { n.FireStation = new(196, -40); n.FireTrucks = 1; })) return;
        if (!c.Layout.Objects.Exists(o => o.Kind == Kind.Security) && !Try(c, 3000 + CareerTuning.InspectionFee, n => Presets.UseBuilding(n, Presets.SmallTerminal(n.Stands)))) return;
        c.Advance();
    }

    static void Regional(Career c)
    {
        var l = c.Layout;
        // Make room for airlines as the private contracts run out.
        foreach (var x in c.Contracts) if (x.Terms.Type.Private) x.Renew = false;
        int people = c.Contracts.Sum(x => x.Terms.Type.Seats);
        if (l.Objects.Count(o => o.Kind == Kind.Security) < 2) Try(c, 8000, n => { n.Place(Kind.Security, 41, 15, 0, out _); n.Place(Kind.CheckIn, 23, 29, 0, out _); for (int x = 20; x < 25; x++) n.SetBelt(x, 28, BeltDir.West); });
        if (l.CarParks * Tuning.CarParkSpaces * 3 < people) Try(c, 10_000, n => n.CarParks++);
        if (l.FireTrucks < 2) Try(c, 15_000, n => n.FireTrucks = 2);
        if (l.Stands < 4 && people > 500) Try(c, 15_000, n => { n.Stands = 4; n.CarParks = Math.Max(3, n.CarParks); Presets.UseBuilding(n, Presets.Thoughtful()); });
        if (l.FuelTrucks < 2 && c.Contracts.Count > 9) Try(c, 15_000, n => n.FuelTrucks = 2);
    }

    /// <summary>One day from planning to report.</summary>
    public static (Simulation sim, DayReport report) PlayDay(Career c)
    {
        Prepare(c);
        var sim = c.StartDay();
        while (!sim.Finished)
        {
            sim.Step();
            if (sim.Minute > 30 * 60) throw new InvalidOperationException("The day never ended: " + string.Join("; ", sim.Flights.Where(f => f.Phase != FlightPhase.Gone).Select(f => $"{f.Plan.Code} {f.Plan.Aircraft} stand {f.Plan.Stand + 1} {f.Phase} {sim.Planes.Find(p => p.Flight == f)?.Pos} blocker {f.Blocker} boarded {f.Boarded}/{f.Expected} missed {f.Missed} aboard {f.ArrivalsAboard} fueled {f.Fueled}")) + $"; inside {sim.PeopleInside}; {string.Join(", ", sim.Vehicles.Select(v => v.Describe()))}");
        }
        return (sim, c.FinishDay(sim));
    }
}
