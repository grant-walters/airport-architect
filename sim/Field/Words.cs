using System.Numerics;

namespace AirportSim;

/// <summary>Something that needs the player, and where to look.</summary>
public sealed record Alert(string Text, Vector2? At, int Craft = 0, bool Bad = true);

public sealed partial class Aerodrome
{
    /// <summary>"Tie-down 3" or "Small hangar 1", counted in the order they were built.</summary>
    public string PlaceName(Thing t) => $"{t.Def.Name} {Ground.Things.Where(o => o.Kind == t.Kind).TakeWhile(o => o != t).Count() + 1 + Jobs.Where(j => j.Kind == JobKind.Build && j.Thing!.Kind == t.Kind).TakeWhile(j => j.Thing != t).Count(_ => !Ground.Things.Contains(t))}";
    /// <summary>Where a plane goes after a landing, or where it comes from and which runway it takes.</summary>
    public string Whereabouts(Trip t, Slot m)
    {
        var spot = Spot(t.Spot); string place = spot is null ? "" : PlaceName(spot); if (m.Landing) return place.Length > 0 ? $"to {place}" : "";
        var s = Ground.Strips.Find(s => s.Id == m.Strip) ?? (Ground.Strips.Count(s => s.CantUse(t.Type) is null) == 1 ? Ground.Strips.Find(s => s.CantUse(t.Type) is null) : null);
        return $"{(place.Length > 0 ? $"from {place}, " : "")}{s?.Name ?? "first free runway"}";
    }
    /// <summary>A length of time: "45 min", "2 h", "3 h 35 min", or "2 days".</summary>
    public static string Span(double minutes) { int m = (int)Math.Round(minutes); return m < 60 ? $"{m} min" : m >= 2880 ? $"{m / 1440.0:F0} days" : m % 60 == 0 ? $"{m / 60} h" : $"{m / 60} h {m % 60} min"; }
    /// <summary>What matters most to this pilot when times are moved, or empty.</summary>
    public string Cares(Trip t)
    {
        double a = t.Moves[0].Asked, b = t.Moves[^1].Asked; string T(double x) => When(x).Replace("at ", "");
        return t.Care switch { Care.First => t.Visitor ? $"Wants to land close to {T(a)}" : $"Wants to take off close to {T(a)}", Care.Last => t.Visitor ? $"Has to leave by {T(b)}" : $"Has to be back by {T(b)}", Care.Length => t.Visitor ? $"Needs {Span(b - a)} on the ground" : $"Wants {Span(b - a)} of flying", _ => "" };
    }
    static string Lower(ThingKind k) => ThingDef.Get(k).Name.ToLowerInvariant();

    /// <summary>What is going wrong right now, worst first, in plain words.</summary>
    public List<Alert> Alerts()
    {
        var list = new List<Alert>();
        foreach (var c in Crafts.Where(c => c.Why.Length > 0).OrderBy(c => c.WaitFrom))
        {
            var t = Trips.Find(t => t.Id == c.Trip); if (t is null) continue; double late = Now - c.WaitFrom;
            if (Live && c.Due > 0) { if (Now > c.Due + LiveTuning.Lap && !c.Asks) list.Add(new($"{t.Name} can't leave: {c.Why}. {Now - c.Due:F0} min.", c.Pos, c.Id)); continue; }
            if (c.State == CraftState.Circling && late > 1) list.Add(new($"{t.Name} is circling: {c.Why}. {late:F0} min.", null, c.Id));
            else if (c.State != CraftState.Circling && t.State == TripState.Booked && c.PumpWait >= 0) list.Add(new($"{t.Name} is waiting for fuel: {c.Why}. {Now - c.PumpWait:F0} min.", c.Pos, c.Id));
            else if (c.State != CraftState.Circling && t is { Next.Landing: false } && Now > t.Next.At + 3) list.Add(new($"{t.Name} can't leave: {c.Why}. {Now - t.Next.At:F0} min late.", c.Pos, c.Id));
        }
        foreach (var j in Jobs.Where(j => j.Kind == JobKind.Build && j.Thing!.Parks)) if (Trips.Where(t => t.State == TripState.Booked && t.Spot == j.Thing!.Id && !t.Moves[0].Started).MinBy(t => t.Moves[0].At) is { } next && ReadyAt(j) > next.Moves[0].At)
            list.Add(new($"{next.Name} lands {When(next.Moves[0].At)}, but {PlaceName(j.Thing!)} won't be ready.", j.Thing!.Center));
        if (WeatherAt(Now) is { } sky) list.Add(new(Explain(sky), null, 0, false));
        foreach (int d in new[] { Day, Day + 1 }) if (Forecast(d) is { } s && s.To > Now && Caught(s) is { Count: > 0 } hit)
            list.Add(new($"{hit.Count} booked {(hit.Count == 1 ? "flight is" : "flights are")} due in the {s.Word} {(d == Day ? "today" : "tomorrow")}. Move {(hit.Count == 1 ? "it" : "them")} in Schedule, or {(hit.Count == 1 ? "it waits" : "they wait")} until {Planner.Clock(s.To % 1440)}.", null, 0, false));
        foreach (var t in Ground.Things) if (Ground.Lacks(t) is { } why) list.Add(new($"{t.Def.Name}: {why}", t.Center));
        if (!Ground.Things.Exists(t => t.Kind == ThingKind.Pump)) list.Add(new("No fuel pump: pilots can't buy fuel.", null));
        foreach (var s in Ground.Strips.Where(s => s.ClosedAt(Now))) list.Add(new(s.Closed == Closure.Nights ? $"{s.Name} is closed for the night." : $"{s.Name} is closed.", s.Section(s.Length / 2), 0, false));
        foreach (var s in Ground.Strips.Where(s => s.Closed != Closure.Open && !Jobs.Exists(j => j.Strip == s.Id))) list.Add(new($"{s.Name} closes, but no work is planned.", s.Section(s.Length / 2)));
        foreach (var j in Jobs.Where(j => j.Why == "The truck can't get there")) list.Add(new($"{JobTitle(j)}: the truck can't get there.", SiteOf(j)));
        foreach (bool hangar in new[] { true, false })
        {
            int n = Waiting.Count(p => !p.Jet && p.WantsHangar == hangar); if (n == 0) continue; string what = hangar ? "hangar" : "tie-down"; bool free = FreeHomes.Any(h => h.Kind == (hangar ? ThingKind.Hangar : ThingKind.TieDown));
            list.Add(new($"{n} {(n == 1 ? "pilot wants" : "pilots want")} to lease a {what}{(free ? ". One is free." : ".")}", null, 0, false));
        }
        JetAlerts(list); FarAlerts(list);
        if (Money < 0) list.Add(new($"In debt: ${-Money:N0}. You can't build.", null));
        return list;
    }

    public string Describe(Craft c)
    {
        var t = Trips.Find(t => t.Id == c.Trip); string to = c.Dest != 0 && Ground.Find(c.Dest) is { } d ? Lower(d.Kind) : "runway";
        string next = t is { State: TripState.Booked, Next: { } n } ? $" {(n.Landing ? "Back" : "Leaves")} {When(n.At)}." : "";
        string why = c.Why.Length > 0 && t is { State: TripState.Booked } ? $" Waiting: {c.Why}." : "";
        if (Live && c.State is CraftState.Parked or CraftState.Pumping && c.Due > 0 && c.Why.Length > 0) return $"Ready to taxi. Waiting: {c.Why}.";
        return c.State switch
        {
            CraftState.Circuit => t?.Student == true && c.Laps <= 0 ? "Done practising, flying home." : LiveStrip(c) is null ? "Circling: the runway is closed." : c.Over ? "Flying one more lap." : c.Told == Told.Go ? "Cleared to land." : c.Told == Told.Wait ? "Told to wait. Flying on, then one more lap." : c.Asks ? "Wants to land." : "Coming round to land.",
            CraftState.Touching => "Practising a landing, and off again.",
            CraftState.Away => "Away flying." + next, CraftState.Circling => c.Why.Length > 0 ? $"Circling: {c.Why}." : "On the way in.",
            CraftState.Landing => c.Height > 0 ? "Landing." : "Slowing down on the runway.",
            CraftState.Taxiing => c.Strip != 0 ? $"Rolling along the runway to the {to}. Nobody else can use it until it's clear." : c.Dest == 0 ? "Taxiing out to the runway." : $"Taxiing to the {to}.",
            CraftState.Pumping => c.FuelLeft > 0 ? Lightning ? "Waiting at the pump. Nobody may fuel while lightning is close." : $"Filling up. {MathF.Ceiling(c.FuelLeft):F0} minutes left." : "Finished at the pump." + why + next,
            CraftState.Holding => $"Ready to go, waiting for the runway{(c.Why.Length > 0 ? $": {c.Why}" : "")}.", CraftState.TakingOff => c.Height > 0 ? "Taking off." : "On the runway, about to go.",
            _ => "Parked." + why + next,
        };
    }

    public string Describe(Truck t) => Jobs.Find(j => j.Id == t.Job) is { } j ? $"{(t.State == BuilderState.Driving ? "Driving to: " : "Working on: ")}{JobTitle(j)}." : t.State == BuilderState.Driving ? "Returning to the office." : "Idle.";
    public string Describe(Party p) => Trips.Find(t => t.Id == p.Trip) is not { } t ? "Heading home." : p.State switch { PartyState.Lounge => $"{t.Name}{(p.Size > 1 ? $" and {p.Size - 1} more" : "")}, waiting in the terminal.", PartyState.Entering => $"{t.Name}, going into the terminal.", PartyState.Exiting => $"{t.Name}, leaving for town.",
        PartyState.ToPlane => $"{t.Name}{(p.Size > 1 ? $" and {p.Size - 1} {(p.Size == 2 ? "friend" : "friends")}" : "")}, walking to the plane.", PartyState.Leaving => $"{t.Name}{(p.Size > 1 ? " and company" : "")}, done flying.", _ => $"{t.Name}, getting ready." };

    // ---- Directing planes live ----

    public string NameFor(Craft c) => NameOf(c);
    public string LiveWish(Craft c) => c.State switch { CraftState.Circuit when TripOf(c)?.Student == true => "Touch-and-go", CraftState.Circuit => "Landing", _ => "Takeoff" };
    /// <summary>What makes this flight worth more thought, or empty.</summary>
    public string LiveNote(Craft c)
    {
        if (TripOf(c) is not { } t) return ""; var notes = new List<string>(); if (t.LowFuel && c.State == CraftState.Circuit) notes.Add("Low on fuel"); if (t.FirstSolo) notes.Add("First solo, needs the runway longer"); if (LiveStrip(c) is null) notes.Add("The runway is closed");
        if (ExitBlockedBy(c) is { } o) notes.Add($"{NameOf(o)} is in the way off the runway"); return string.Join(". ", notes);
    }
    /// <summary>How long it has waited, or how soon it could be down.</summary>
    public string LiveWait(Craft c) => Now < c.Due + 0.5 ? c.State == CraftState.Circuit ? $"Down in {Math.Max(1, c.Due - Now):F0} min" : "Ready" : $"Waiting {Now - c.Due:F0} min";
    /// <summary>The planes that want the runway at the same time as this one and haven't been told to wait.</summary>
    public List<Craft> Rivals(Craft c) => [.. Crafts.Where(o => o != c && o.Told != Told.Wait && Meet(c, o, LiveTuning.Margin))];
}
