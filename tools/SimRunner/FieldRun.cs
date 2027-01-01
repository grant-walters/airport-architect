using AirportSim;

/// <summary>Plays the recreational airfield and prints how the money, the requests and the waiting went.</summary>
static class FieldRun
{
    public static void Go(string[] args)
    {
        var n = args.Skip(1).Where(a => a[0] != '-').Select(int.Parse).ToList(); int seed = n.ElementAtOrDefault(0) is > 0 and var s ? s : 1, days = n.ElementAtOrDefault(1) is > 0 and var d ? d : 12;
        var a = Aerodrome.New("Port Merrow", "PMR", seed); a.ClearSkies = args.Contains("-clear"); a.Thunderstorms = args.Contains("-storms"); var player = new FieldPlayer(a, !args.Contains("-careless")); int told = 0, logged = 0, day = 1; double asked = a.Now; var gaps = new List<double>(); int doneDay = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
        FieldNews? last = null;
        Console.WriteLine("day   money  goodwill  requests (declined, ignored)  landings  takeoffs   landing    fuel  parking   rent   wages  upkeep  building");
        while (a.Day <= days)
        {
            int before = a.Asking.Count(); a.Step(); player.Think();
            if (a.Minute < 390) asked = a.Now; else if (a.Asking.Count() > before) { if (a.Minute is > 390 and < 1100) gaps.Add(a.Now - asked); asked = a.Now; }
            foreach (var l in player.Log.Skip(logged)) Console.WriteLine("    " + l); logged = player.Log.Count;
            if (args.Contains("-news")) { int at = last is null ? 0 : a.News.IndexOf(last) + 1; foreach (var x in a.News.Skip(at)) Console.WriteLine($"      {Planner.Clock(x.At % 1440)} {x.Text}"); last = a.News.LastOrDefault(); }
            if (args.Contains("-v") && a.Ticks % 1500 == 0) foreach (var x in a.Alerts().Where(x => x.Bad)) Console.WriteLine($"      {Planner.Clock(a.Minute)} ! {x.Text}");
            if (args.Contains("-stuck") && a.Ticks % 100 == 0 && a.Crafts.Exists(c => c.Moves && c.Speed == 0 && c.State == CraftState.Taxiing)) foreach (var c in a.Crafts.Where(c => c.Moves)) Console.WriteLine($"   {a.Day} {Planner.Clock(a.Minute)} {c.Id} {c.State} at {c.At} to {c.Dest} strip {c.Strip} pos {c.Pos} leg {c.Leg}/{c.Path.Length} next {c.Path[Math.Min(c.Leg + 1, c.Path.Length - 1)]} along {c.Along} route {string.Join(',', c.Route)} heading {c.Heading:F2}");
            if (a.Day != day)
            {
                var b = a.Books[^2]; day = a.Day;
                Console.WriteLine($"{b.Day,3} {a.Money,8:N0} {b.Goodwill,8:F0} {b.Requests,8} ({b.Declined}, {b.Ignored}) {b.Landings,18} {b.Takeoffs,9} " + string.Join(" ", b.Sums[..7].Select(v => $"{v,8:N0}")) + $"   waiting list {a.Waiting.Count()}, based {a.Locals.Count()}");
            }
            if (doneDay == 0 && a.Ticks % 600 == 0 && a.NextStage().All(r => r.Done)) { doneDay = a.Day; Console.WriteLine($"    day {a.Day}: everything for the next stage is ready"); }
        }
        foreach (var r in a.NextStage()) Console.WriteLine($"  {(r.Done ? "done" : "    ")} {r.Text}: {r.Detail}");
        foreach (var g in player.Refused.GroupBy(r => r.Contains("tie-down") ? "no tie-down" : r.Contains("close to") ? "another flight" : r)) Console.WriteLine($"  declined {g.Count()}: {g.Key}");
        gaps.Sort(); Console.WriteLine($"Daytime gap between requests: usually {gaps[gaps.Count / 2]:F0} game minutes, longest {gaps[^1]:F0} (120 is one minute of play at 10x). {clock.Elapsed.TotalMilliseconds / a.Ticks * 1000:F1} microseconds a step.");
    }
}
