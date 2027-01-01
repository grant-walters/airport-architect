using AirportSim;

/// <summary>Plays the trial of booking inside time ranges with automatic players: ranges [starts] [days] [-spots 3] [-goodwill 70].</summary>
static class RangeRun
{
    sealed class Sum { public double Asked, Taken, Late, LateNo, Beyond, Hurry, Landing, Fuel, Night, Drags, Slid, W0, W1, W2, W3, Good, Flights, Trouble, Broken, Fixed; public int Days; }
    static int spots = -1; static float goodwill = -1;
    static int Option(string[] args, string name, int or) => Array.IndexOf(args, name) is >= 0 and var i ? int.Parse(args[i + 1]) : or;

    public static void Go(string[] args)
    {
        var n = args.Skip(1).TakeWhile(x => x[0] != '-').Select(int.Parse).ToList(); int starts = n.Count > 0 ? n[0] : 16, days = n.Count > 1 ? n[1] : 3; spots = Option(args, "-spots", -1); goodwill = Option(args, "-goodwill", -1);
        Console.WriteLine($"{starts} starts, {days} days each. All numbers are for one day. \"Ways\" says how a visitor could be fitted in when answered: at once / others slide aside / two drags / no way");
        Console.WriteLine($"{"",-22} visitors taken  share | after 14:30 declined | outside drop-ins | landing   fuel parking   sum | drags  slid | ways                | goodwill late | plan broken, repaired");
        foreach (var style in new[] { RangeStyle.AsAsked, RangeStyle.FirstFit, RangeStyle.StarOrGap, RangeStyle.Slides, RangeStyle.Careful }) foreach (var order in Enum.GetValues<PlanOrder>()) if (order is PlanOrder.AsTheyCome or PlanOrder.Rate || style is RangeStyle.StarOrGap || style == RangeStyle.Slides && order != PlanOrder.Solved) Print($"{style} {order}", Many(starts, i => Play(i, days, style, order)));
        Print("StarOrGap, no repairs", Many(starts, i => Play(i, days, RangeStyle.StarOrGap, lazy: true)));
        Print("Today's scheduling", Many(starts, i => Play(i, days, null)));
    }
    static Sum Many(int starts, Func<int, Sum> play) { var all = new Sum(); Parallel.For(0, starts, i => { var one = play(i + 1); lock (all) { foreach (var f in typeof(Sum).GetFields()) if (f.FieldType == typeof(double)) f.SetValue(all, (double)f.GetValue(all)! + (double)f.GetValue(one)!); all.Days += one.Days; } }); return all; }
    static void Print(string name, Sum s)
    {
        double n = s.Days, w = Math.Max(1, s.W0 + s.W1 + s.W2 + s.W3) / 100;
        Console.WriteLine($"{name,-22} {s.Asked / n,8:F1} {s.Taken / n,5:F1} {100 * s.Taken / s.Asked,5:F0}% | {s.Late / n,11:F1} {100 * s.LateNo / Math.Max(1, s.Late),7:F0}% | {s.Beyond / n,7:F1} {s.Hurry / n,8:F1} | {s.Landing / n,7:F0} {s.Fuel / n,6:F0} {s.Night / n,7:F0} {(s.Landing + s.Fuel + s.Night) / n,5:F0} | {s.Drags / n,5:F1} {s.Slid / n,5:F1} | {s.W0 / w,3:F0}% {s.W1 / w,3:F0}% {s.W2 / w,3:F0}% {s.W3 / w,3:F0}% | {s.Good / n,8:F1} {s.Trouble / n,4:F1} | {s.Broken / n,4:F1} {s.Fixed / n,4:F1}");
    }

    static Sum Play(int seed, int days, RangeStyle? style, PlanOrder order = PlanOrder.AsTheyCome, bool lazy = false)
    {
        var a = Scenario.Get(style is null ? "timetable" : "ranges")!.Make("Port Merrow", "PMR", seed * 100_003, "field"); if (goodwill >= 0) a.Goodwill = goodwill;
        var free = a.Ground.Things.Where(t => t.Kind == ThingKind.TieDown && t.Pilot == 0).ToList(); if (spots >= 0) foreach (var t in free.Skip(spots)) a.Ground.Things.Remove(t); a.GroundVersion++;
        var r = new Sum { Days = days }; float good = a.Goodwill; int told = 0; RangePlayer? p = style is { } s ? new(a, s, order) { Fixes = !lazy } : null; var usual = new FieldPlayer(a, builds: false) { Leases = false }; var seen = new Dictionary<int, Trip>();
        var heard = new HashSet<FieldNews>();
        while (a.Day <= days)
        {
            a.Step(); if (p is not null) p.Think(); else usual.Think();
            if (a.Ticks % 10 == 0) { foreach (var t in a.Trips) if (t.Visitor) seen.TryAdd(t.Id, t); foreach (var x in a.News) if (x.Good < 0 && (x.Text.Contains("late") || x.Text.Contains("circled")) && heard.Add(x)) told++; }
        }
        foreach (var t in seen.Values.Where(t => t.State != TripState.Asking))
        {
            bool taken = t.State == TripState.Booked || t.Moves[0].Done; r.Asked++; if (taken) r.Taken++; if (!t.Planned && t.Asked % 1440 > 870) { r.Late++; if (!taken) r.LateNo++; } if (taken && t.Outside) r.Beyond++; if (taken && t.DropIn) r.Hurry++;
        }
        foreach (var b in a.Books.Take(days)) { r.Landing += b.Sums[(int)MoneyKind.Landing]; r.Fuel += b.Sums[(int)MoneyKind.Fuel]; r.Night += b.Sums[(int)MoneyKind.VisitorParking]; r.Flights += b.Landings + b.Takeoffs; }
        if (p is not null) { r.Drags = p.Dragged; r.Slid = p.Slid; r.W0 = p.Ways[0]; r.W1 = p.Ways[1]; r.W2 = p.Ways[2]; r.W3 = p.Ways[3]; } r.Good = a.Goodwill - good; r.Broken = a.PlanBroken; r.Fixed = p?.Repaired ?? 0; r.Trouble = told; return r;
    }
}
