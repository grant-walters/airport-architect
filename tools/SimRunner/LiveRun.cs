using AirportSim;

/// <summary>Plays the trial of directing planes live with automatic players, and says whether there is enough to decide and whether deciding well helps.</summary>
static class LiveRun
{
    static bool verbose; static int spaces = -1;
    /// <summary>Starts next to each other share most of their luck, so these are far apart.</summary>
    static int Luck(int seed) => seed * 100_003;
    /// <summary>Takes away free tie-downs until only this many are left, as in the late day of a field that is doing well.</summary>
    static void Fill(Aerodrome a) { if (spaces < 0) return; foreach (var t in a.Ground.Things.Where(t => t.Kind == ThingKind.TieDown && t.Pilot == 0).Skip(spaces).ToList()) a.Ground.Things.Remove(t); a.GroundVersion++; }
    static bool Late(Aerodrome a) => a.Minute is > 870 and < 1140;
    sealed class Sum { public double Flights, Touches, Around, Questions, Quiet, Real, Wait, Worst, Weighed, Landing, Fuel, Good, Away, Orders, Busy, Best, Stuck, Choices, LateChoices, No, LateNo, Meets; public int Days; public List<double> Gaps = []; }

    public static void Go(string[] args)
    {
        verbose = args.Contains("-v"); int seeds = args.Skip(1).TakeWhile(x => x[0] != '-').Select(int.Parse).FirstOrDefault(8), days = args.Skip(1).TakeWhile(x => x[0] != '-').Select(int.Parse).ElementAtOrDefault(1) is > 0 and var d ? d : 3; var all = new List<(string name, Sum s)>();
        if (Array.IndexOf(args, "-spaces") is >= 0 and var sp) spaces = int.Parse(args[sp + 1]);
        string[] ground = ["as it starts", .. args.Contains("-layouts") ? new[] { "one way off", "a way off in the middle" } : []]; int students = Array.IndexOf(args, "-students") is >= 0 and var at && at + 1 < args.Length ? int.Parse(args[at + 1]) : 3;
        Console.WriteLine($"{seeds} starts, {days} days each, {students} in the circuit. Waiting is in game minutes. Real minutes are at 3x when somebody needs an answer and 20x otherwise.");
        Console.WriteLine($"{"",-36} flights touch  around away | asks/day  gap s  longest | quiet%  real min | wait  worst  weighed | landing   fuel goodwill | busy% best hour  stuck  meet | after 14:30: choices/sent away  (all day)");
        foreach (string land in ground) foreach (var style in Enum.GetValues<LiveStyle>()) { var r = new Sum(); Parallel.For(0, seeds, i => { var one = Play(i + 1, days, style, students, land); lock (r) Add(r, one); }); Print($"{style}, {land}", r); }
        var plain = new Sum(); Parallel.For(0, seeds, i => { var one = Usual(i + 1, days); lock (plain) Add(plain, one); }); Print("Timetable, same field", plain);
    }
    static void Add(Sum a, Sum b) { foreach (var f in typeof(Sum).GetFields()) if (f.FieldType == typeof(double)) f.SetValue(a, (double)f.GetValue(a)! + (double)f.GetValue(b)!); a.Days += b.Days; a.Gaps.AddRange(b.Gaps); }
    static void Print(string name, Sum s)
    {
        double n = s.Days; var g = s.Gaps.Order().ToList(); double At(double k) => g.Count == 0 ? 0 : g[(int)(k * (g.Count - 1))];
        Console.WriteLine($"{name,-36} {s.Flights / n,7:F1} {s.Touches / n,5:F1} {s.Around / n,7:F1} {s.Away / n,4:F1} | {s.Questions / n,8:F1} {At(0.5),6:F0} {At(0.95),8:F0} | {100 * s.Quiet / n,6:F0} {s.Real / n,9:F1} | {s.Wait / Math.Max(1, s.Flights),4:F1} {s.Worst / n,6:F0} {s.Weighed / n,8:F0} | {s.Landing / n,7:F0} {s.Fuel / n,6:F0} {s.Good / n,8:F1} | {100 * s.Busy / n,5:F0} {s.Best / n,9:F1} {s.Stuck,6:F0} {s.Meets,5:F0} | {s.LateChoices / n,14:F1} / {s.LateNo / n:F1}   ({s.Choices / n:F1} / {s.No / n:F1})");
    }

    static Sum Play(int seed, int days, LiveStyle style, int students, string land)
    {
        var a = Scenario.Get("live")!.Make("Port Merrow", "PMR", Luck(seed), "field"); a.Students = students; Fill(a); int orders = 0, no = 0; var p = new LivePlayer(a, style); var r = new Sum { Days = days };
        if (land == "one way off") for (int y = 12; y <= 14; y++) a.Ground[Grounds.At(71, y)] = Cover.Grass; if (land == "a way off in the middle") for (int y = 12; y <= 14; y++) a.Ground[Grounds.At(64, y)] = Cover.DirtTaxiway; a.GroundVersion++;
        long quiet = 0, outside = 0, waveTicks = 0, busy = 0; double slow = 0, asked = 0; bool was = false; var still = new Dictionary<int, (System.Numerics.Vector2 at, double since)>(); float good = a.Goodwill; var watch = new HashSet<int>(); var told = new HashSet<(int, int)>();
        while (a.Day <= days)
        {
            a.Step(); p.Think(); { int q = a.LiveDays?.Sum(d => d.Questions) ?? 0, n = a.LiveDays?.Sum(d => d.TurnedAway) ?? 0; n += a.Books.Sum(b => b.Declined); r.Choices += q - orders; r.No += n - no; if (Late(a)) { r.LateChoices += q - orders; r.LateNo += n - no; } orders = q; no = n; }
            bool wave = Aerodrome.InWave(a.Now), flying = a.Minute is > 390 and < 1125, needs = a.NeedsDirecting || a.Asking.Any();
            if (a.Minute > 375 && a.Minute < 1170) slow += Tuning.Tick / (needs ? 3 : 20);
            if (flying && !wave) { outside++; if (!needs) quiet++; } if (wave) { waveTicks++; if (a.Crafts.Exists(c => c.Strip != 0)) busy++; }
            bool any = a.Askers.Any(); if (any && !was) { if (wave && asked > 0 && Aerodrome.InWave(asked)) r.Gaps.Add((a.Now - asked) * Tuning.SecondsPerGameMinute / 3); asked = a.Now; } was = any; if (a.Minute < 400) asked = 0;
            if (a.Ticks % 5 == 0) foreach (var x in a.Crafts) foreach (var y in a.Crafts) if (x.Id < y.Id && x.State == CraftState.Circuit && y.State == CraftState.Circuit && System.Numerics.Vector2.Distance(x.Pos, y.Pos) < 12 && Math.Abs(x.Height - y.Height) < 3 && watch.Add(-x.Id * 1000 - y.Id)) { r.Meets++; if (verbose) Console.WriteLine($"  {style} {seed}: day {a.Day} {Planner.Clock(a.Minute)} {x.Flies} {x.Over} {x.Height:F0} meets {y.Flies} {y.Over} {y.Height:F0}"); }
            if (a.Ticks % 50 != 0) continue; foreach (var c in a.Crafts) if (!c.Moves || c.State == CraftState.Holding) still.Remove(c.Id);
            foreach (var c in a.Crafts) if (c.Due > 0 && a.Now > c.Due && a.Trips.Find(t => t.Id == c.Trip) is { } t && c.State is not CraftState.Away) r.Weighed += LivePlayer.Weight(t);
            foreach (var c in a.Crafts.Where(c => c.Moves && c.State != CraftState.Holding)) if (!still.TryGetValue(c.Id, out var s) || System.Numerics.Vector2.Distance(s.at, c.Pos) > 2) still[c.Id] = (c.Pos, a.Now); else if (a.Now > s.since + 40 && watch.Add(c.Id)) { r.Stuck++; if (verbose) Console.WriteLine($"  {style} {seed}: day {a.Day} {Planner.Clock(a.Minute)} {c.State} {c.Why} told {c.Told} lets {c.Lets.Count} others {string.Join("; ", a.Crafts.Where(o => o.Moves && o != c).Select(o => $"{o.State} {o.Why}"))}"); }
            if (verbose) foreach (var c in a.Crafts) if (c.Due > 0 && a.Now > c.Due + 60 && told.Add((c.Id, c.Trip))) Console.WriteLine($"  {style} {seed}: day {a.Day} {Planner.Clock(a.Minute)} waits an hour: {c.State} {c.Flies} told {c.Told} asks {c.Asks} {c.Why} {c.At}");
        }
        foreach (var d in a.LiveDays!.Where(d => d.Day <= days)) { r.Flights += d.Flights; r.Touches += d.Touches; r.Around += d.GoArounds; r.Questions += d.Questions; r.Orders += d.Orders; r.Wait += d.Waited; r.Worst += d.Worst; r.Away += d.TurnedAway; r.Best += d.Best; }
        foreach (var b in a.Books.Take(days)) { r.Landing += b.Sums[(int)MoneyKind.Landing]; r.Fuel += b.Sums[(int)MoneyKind.Fuel]; }
        r.Good = (a.Goodwill - good); r.Quiet = (double)quiet / outside * days; r.Real = slow / 60; r.Busy = (double)busy / waveTicks * days; return r;
    }

    static Sum Usual(int seed, int days)
    {
        var a = Scenario.Get("timetable")!.Make("Port Merrow", "PMR", Luck(seed), "field"); Fill(a); int no = 0; var p = new FieldPlayer(a, builds: false); var r = new Sum { Days = days }; double asked = 0, slow = 0; int before = 0; long quiet = 0, outside = 0; float good = a.Goodwill;
        while (a.Day <= days)
        {
            a.Step(); p.Think(); int now = a.Asking.Count(); { int n = a.Books.Sum(b => b.Declined + b.Ignored); r.No += n - no; if (Late(a)) r.LateNo += n - no; no = n; if (now > before) { r.Choices += now - before; if (Late(a)) r.LateChoices += now - before; } } bool wave = Aerodrome.InWave(a.Now); if (a.Minute is > 375 and < 1170) slow += Tuning.Tick / (now > 0 ? 3 : 20); if (!wave && a.Minute is > 390 and < 1125) { outside++; if (now == 0) quiet++; }
            if (now > before) { r.Questions += now - before; if (wave && asked > 0 && Aerodrome.InWave(asked)) r.Gaps.Add((a.Now - asked) * Tuning.SecondsPerGameMinute / 3); asked = a.Now; } before = now;
        }
        foreach (var b in a.Books.Take(days)) { r.Flights += b.Landings + b.Takeoffs; r.Landing += b.Sums[(int)MoneyKind.Landing]; r.Fuel += b.Sums[(int)MoneyKind.Fuel]; } r.Good = a.Goodwill - good; r.Quiet = (double)quiet / outside * days; r.Real = slow / 60; return r;
    }
}
static class LiveWhy
{
    /// <summary>Counts why planes went around: livewhy [students].</summary>
    public static void Go(string[] args)
    {
        var all = new Dictionary<string, int>(); int n = int.Parse(args[1]); foreach (var style in new[] { LiveStyle.InOrder, LiveStyle.Thoughtful }) for (int seed = 1; seed < 5; seed++)
        {
            var a = Scenario.Get("live")!.Make("Port Merrow", "PMR", seed, "field"); a.Students = n; var p = new LivePlayer(a, style);
            a.WentAround = (c, text) => { var on = a.Crafts.Find(o => o.Strip != 0); string key = $"{style} {(a.Trips.Find(t => t.Id == c.Trip)?.Student == true ? "student" : "flight")}: {(text.Contains("on the runway") ? $"{on?.State} {(a.Trips.Find(t => t.Id == on?.Trip)?.Student == true ? "student" : "flight")}" : text[(text.IndexOf(':') + 1)..].Contains("blocked") ? "way off blocked" : text[(text.IndexOf(':') + 1)..])}"; all[key] = all.GetValueOrDefault(key) + 1; };
            while (a.Day < 3) { a.Step(); p.Think(); }
        }
        foreach (var (k, v) in all.OrderByDescending(x => x.Value)) Console.WriteLine($"{v / 8.0,6:F1} a day  {k}");
    }
}
