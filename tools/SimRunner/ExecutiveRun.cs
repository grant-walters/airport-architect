using AirportSim;

/// <summary>Plays the executive stage and prints who came, what they thought and how the money went.</summary>
static class ExecutiveRun
{
    public static void Go(string[] args)
    {
        var n = args.Skip(1).Where(a => a[0] != '-').Select(int.Parse).ToList(); int seed = n.ElementAtOrDefault(0) is > 0 and var s ? s : 1, days = n.ElementAtOrDefault(1) is > 0 and var d ? d : 14;
        var a = Aerodrome.NewExecutive("Port Merrow", "PMR", seed); var player = new ExecutivePlayer(a, !args.Contains("-careless")); int logged = 0, day = 1, done = 0; FieldNews? last = null; int flights = 0; var asked = new Dictionary<int, Trip>(); var clock = System.Diagnostics.Stopwatch.StartNew();
        Console.WriteLine("day   money  goodwill comfort  requests  jet flights  stars   landing    fuel  parking    rent   wages  upkeep");
        while (a.Day <= days)
        {
            a.Step(); foreach (var t in a.Asking) if (t.Jet && asked.TryAdd(t.Id, t) && args.Contains("-asks")) Console.WriteLine($"      {Planner.Clock(a.Minute)} {t.Type.Type.Model} asks for {a.When(t.Moves[0].At)}, {t.Nights} nights: {string.Join(" / ", a.Clashes(t))}"); player.Think();
            foreach (var l in player.Log.Skip(logged)) Console.WriteLine("    " + l); logged = player.Log.Count;
            if (args.Contains("-news") && a.News.LastOrDefault() != last) { int at = last is null ? 0 : a.News.IndexOf(last) + 1; foreach (var x in a.News.Skip(at)) Console.WriteLine($"      {Planner.Clock(x.At % 1440)} {x.Text}"); last = a.News.LastOrDefault(); }
            if (args.Contains("-v") && a.Ticks % 1500 == 0) foreach (var x in a.Alerts().Where(x => x.Bad)) Console.WriteLine($"      {Planner.Clock(a.Minute)} ! {x.Text}");
            if (a.Day != day)
            {
                var b = a.Books[^2]; day = a.Day; var stars = a.Reviews.Where(r => r.At > a.Now - 1440).Select(r => r.Stars).ToList();
                Console.WriteLine($"{b.Day,3} {a.Money,8:N0} {b.Goodwill,8:F0} {a.BuiltComfort,7} {b.Requests,6} ({b.Declined}, {b.Ignored}) {a.JetFlights - flights,8}  {(stars.Count > 0 ? stars.Average() : 0),8:F1}  " + string.Join(" ", b.Sums[..6].Select(v => $"{v,8:N0}")) + $"   based jets {a.Locals.Count(p => p.Jet)}, waiting {a.Waiting.Count(p => p.Jet)}"); flights = a.JetFlights;
            }
            if (done == 0 && a.Ticks % 600 == 0 && a.NextStage().All(r => r.Done)) { done = a.Day; Console.WriteLine($"    day {a.Day}: everything for the next stage is ready"); }
        }
        foreach (var r in a.NextStage()) Console.WriteLine($"  {(r.Done ? "done" : "    ")} {r.Text}: {r.Detail}");
        foreach (var g in a.Reviews.GroupBy(r => System.Text.RegularExpressions.Regex.Replace(r.Text, "[0-9]+", "N")).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Count(),3} x {g.Average(r => r.Stars):F1} stars: {g.Key}");
        Console.WriteLine($"  Jets asked {asked.Count} times, {asked.Values.Count(t => t.Moves[0].Done)} came.");
        Console.WriteLine($"  Happy visits: {string.Join(", ", a.HappyJets.Select(h => $"{h.Key} {h.Value}"))}. Let go first {player.LetFirst} times. {clock.Elapsed.TotalMilliseconds / a.Ticks * 1000:F1} microseconds a step.");
        foreach (var g in player.Refused.GroupBy(r => r.Contains(" is free") ? r : r.Contains("close to") ? "another flight" : r)) Console.WriteLine($"  declined {g.Count()}: {g.Key}");
    }
}
