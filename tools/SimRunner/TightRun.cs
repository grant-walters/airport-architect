using AirportSim;

/// <summary>
/// One busy day on a small field that a player really built: one dirt runway, a turn-off near each end, seven tie-downs, three hangars and two pumps.
/// Visitors land and leave at a steady beat. Prints how late everyone was, what they waited for, and how long the runway was really taken.
/// </summary>
static class TightRun
{
    public static Aerodrome Field()
    {
        var a = Aerodrome.New("Port Merrow", "PMR", 1); var g = a.Ground; void Dirt(int x, int y) => g[Grounds.At(x, y)] = Cover.DirtTaxiway;
        for (int x = 38; x <= 80; x++) Dirt(x, 15); for (int y = 12; y < 15; y++) Dirt(80, y); for (int y = 16; y <= 18; y++) { Dirt(50, y); Dirt(61, y); } for (int x = 50; x <= 61; x++) Dirt(x, 18);
        foreach (int x in new[] { 48, 51, 53 }) g.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.TieDown, X = x, Y = 16 });
        foreach (var (x, y) in new[] { (38, 16), (51, 19), (59, 19) }) g.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.Hangar, X = x, Y = y });
        g.Things.Add(new Thing { Id = a.NextId++, Kind = ThingKind.Pump, X = 78, Y = 13, Rot = 2 });
        a.Coming.Clear(); a.Pilots.RemoveAll(p => p.Home == 0); return a;
    }

    /// <summary>Books a landing every so many minutes, each leaving again halfway between two later landings.</summary>
    public static List<Trip> Book(Aerodrome a, int gap, int flights)
    {
        var list = new List<Trip>();
        for (int i = 0; i < flights; i++)
        {
            double land = 7.5 * 60 + i * gap; var t = new Trip { Id = a.NextId++, Name = $"Visitor {i + 1}", Plane = i % 4 == 3 ? "guzzy-tacoma" : "guzzy-127", Flex = 60, WantsFuel = i % 2 == 0, Deadline = 1e9, Asked = a.Now };
            t.Moves.Add(new Slot { Landing = true, At = land }); t.Moves.Add(new Slot { At = land + gap * 3 + gap / 2 }); a.Trips.Add(t); if (a.Approve(t) is null) list.Add(t); else a.Trips.Remove(t);
        }
        return list;
    }

    public static void Go(string[] args)
    {
        foreach (int gap in args.Length > 1 ? [int.Parse(args[1])] : new[] { 20, 16, 12, 10 })
        {
            var a = Field(); var trips = Book(a, gap, 16); var why = new Dictionary<string, double>(); var late = new List<double>(); var done = new HashSet<Slot>(); var taken = new Dictionary<int, (double from, bool landing, double at)>(); double busy = 0;
            while (a.Day == 1)
            {
                a.Step();
                foreach (var c in a.Crafts)
                {
                    var t = a.Trips.Find(t => t.Id == c.Trip); double Late() => t?.Next is { } n ? a.Now - n.At : 0;
                    if (c.Why.Length > 0 && (c.State == CraftState.Taxiing || Late() > 0)) { string w = $"{(c.State == CraftState.Circling ? "in the air" : c.State == CraftState.Taxiing ? "on the way" : c.State == CraftState.Holding ? "at the runway" : "parked")}: {System.Text.RegularExpressions.Regex.Replace(c.Why, "Visitor \\d+", "X")}"; why[w] = why.GetValueOrDefault(w) + 0.1 / Tuning.SecondsPerGameMinute; }
                    if (c.Strip != 0 && !taken.ContainsKey(c.Id)) taken[c.Id] = (a.Now, c.State == CraftState.Landing, t?.Next?.At ?? 0);
                    if (c.Strip == 0 && taken.Remove(c.Id, out var k)) { busy += a.Now - k.from; if (args.Contains("-v")) Console.WriteLine($"   expected -{trips.SelectMany(t => t.Moves).First(m => m.At == k.at).Lead} to {trips.SelectMany(t => t.Moves).First(m => m.At == k.at).Takes}, {(k.landing ? "landing" : "takeoff")} {c.Plane} runway from {k.from - k.at:F1} to {a.Now - k.at:F1} minutes around its time"); }
                }
                foreach (var t in trips) foreach (var m in t.Moves) if (m.Done && done.Add(m)) late.Add(Math.Max(0, a.Now - m.At));
            }
            Console.WriteLine($"a landing every {gap} minutes: {trips.Count} visits booked, {late.Count} of {trips.Count * 2} flights flown, {late.DefaultIfEmpty(0).Average():F1} minutes late on average, {late.DefaultIfEmpty(0).Max():F0} at worst. Runway taken {busy:F0} minutes.");
            foreach (var (w, m) in why.OrderByDescending(x => x.Value).Take(7)) Console.WriteLine($"     {m,5:F0} min  {w}");
        }
    }
}
