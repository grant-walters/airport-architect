namespace AirportSim;

public enum RangeStyle { AsAsked, Earliest, Latest, Snug, FirstFit, StarOrGap, Slides, Shuffles, Choosy, Careful }
/// <summary>In which order the requests for tomorrow are taken, once they are all in.</summary>
public enum PlanOrder { AsTheyCome, Money, Rate, Short, Solved }

/// <summary>Books flights inside ranges by one fixed habit, to see which habits do well and how much there is to gain by thinking.</summary>
public sealed class RangePlayer(Aerodrome a, RangeStyle style, PlanOrder order = PlanOrder.AsTheyCome)
{
    /// <summary>What it did: drags, visits slid aside, and how each visitor's request could be fitted in when it was answered (see <see cref="Aerodrome.Drags"/>).</summary>
    public int Dragged, Slid; public readonly int[] Ways = new int[4]; public readonly List<(double at, bool taken, bool outside, bool hurry)> Answers = [];
    double last = double.MinValue;

    public void Think()
    {
        if (a.Now < last + 2) return; last = a.Now;
        if (Fixes) foreach (var (x, y) in a.ParkingClashes()) foreach (var t in new[] { y, x })
        {   // somebody is late: another place for one of the two, or another time
            if (t.Moves[0].Done || t.Moves[0].Started) continue; Repairs++;
            if (a.Ground.Things.Where(s => s.Kind == ThingKind.TieDown && s.Pilot == 0 && s.Id != t.Spot).Any(s => a.Fit(t, t.Moves[0].At, s.Id) is null) || !a.Fixed(t) && a.OneDrag(t) is { } m && a.Carry(m) is null) { Repaired++; break; }
        }
        var planned = a.Asking.Where(t => t.Planned).ToList();
        if (planned.Count > 0 && a.Now > planned[0].Deadline - 40)
        {
            double Value(Trip t) => a.LandingPay(t, t.Best > 0 ? t.Best : t.Early) + a.Worth(t) - a.LandingPay(t, t.Moves[0].At);
            planned = order switch { PlanOrder.Money => [.. planned.OrderByDescending(Value)], PlanOrder.Rate => [.. planned.OrderByDescending(t => Value(t) / (t.Length % 1440 + 30))], PlanOrder.Short => [.. planned.OrderBy(t => t.Length)], PlanOrder.Solved => Solve(planned), _ => planned };
            foreach (var t in planned) { bool taken = Answer(t); if (!taken) a.Decline(t); Answers.Add((a.Now, taken, t.Outside, false)); }
        }
        foreach (var t in a.Asking.ToList())
        {
            if (t.Planned || a.Now < t.Asked + 4 || t.State != TripState.Asking) continue; if (t.Visitor) Ways[a.Drags(t)]++;
            bool taken = Answer(t); if (!taken) a.Decline(t); if (t.Visitor) Answers.Add((a.Now, taken, t.Outside, t.DropIn));
        }
    }

    /// <summary>Tries many orders and keeps the one that earns most.</summary>
    List<Trip> Solve(List<Trip> planned)
    {
        var was = a.Trips.Select(t => (t, t.Moves.Select(m => m.At).ToArray(), t.Spot, t.Chosen, t.State, t.Outside)).ToList(); var dice = new Random(7);
        double Try(List<Trip> list)
        {
            foreach (var t in list) Answer(t); double sum = a.Trips.Where(t => t.State == TripState.Booked && t.Visitor && !t.Moves[0].Done).Sum(t => a.Worth(t));
            foreach (var (t, at, spot, chosen, state, outside) in was) { for (int i = 0; i < at.Length; i++) t.Moves[i].At = at[i]; (t.Spot, t.Chosen, t.State, t.Outside) = (spot, chosen, state, outside); } return sum;
        }
        var best = planned.OrderByDescending(t => a.Worth(t) / (t.Length % 1440 + 30)).ToList(); double most = Try(best);
        for (int i = 0; i < Tries; i++) { var next = best.ToList(); for (int k = dice.Next(3); k >= 0; k--) { var t = next[dice.Next(next.Count)]; next.Remove(t); next.Insert(dice.Next(next.Count + 1), t); } if (Try(next) is var sum && sum >= most) (most, best) = (sum, next); }
        return best;
    }
    public int Tries = 60, Repairs, Repaired; public bool Fixes = true;

    bool Answer(Trip t)
    {
        if (style == RangeStyle.Choosy && t.Visitor && !Worthwhile(t)) return false;
        if (style == RangeStyle.FirstFit)
        {   // the best time if that can be had, or else the first place that works, whoever has to slide
            var spots = t.Visitor ? a.Ground.Things.Where(s => s.Kind == ThingKind.TieDown && s.Pilot == 0).Select(s => s.Id).ToList() : [t.Spot]; var (from, to) = a.CanStart(t);
            foreach (double x in (t.Best > 0 ? new[] { t.Best } : []).Concat(Enumerable.Range(0, (int)(Math.Max(0, to - from) / FieldTuning.SlotStep) + 1).Select(i => from + i * FieldTuning.SlotStep))) foreach (int s in spots) if (a.Squeeze(t, x, s, out _) is { } m) return Do(m);
            return false;
        }
        if (style == RangeStyle.StarOrGap)
        {   // the best time if it's free, or else the first gap. Others slide aside only if there is no gap
            var spots = t.Visitor ? a.Ground.Things.Where(s => s.Kind == ThingKind.TieDown && s.Pilot == 0).Select(s => s.Id).ToList() : [t.Spot]; var (from, to) = a.CanStart(t);
            foreach (int most in new[] { 1, 99 }) foreach (double x in (t.Best > 0 ? new[] { t.Best } : []).Concat(Enumerable.Range(0, (int)(Math.Max(0, to - from) / FieldTuning.SlotStep) + 1).Select(i => from + i * FieldTuning.SlotStep))) foreach (int s in spots) if (a.Squeeze(t, x, s, out _) is { } m && m.Count <= most) return Do(m);
            return false;
        }
        if (style == RangeStyle.Careful && t.Visitor)
        {   // of all places that work, the one that leaves the largest gaps for whoever asks next
            List<Put>? best = null; double most = double.MinValue; var spots = a.Ground.Things.Where(s => s.Kind == ThingKind.TieDown && s.Pilot == 0).Select(s => s.Id).ToList(); var (from, to) = a.CanStart(t);
            foreach (int s in spots) for (double x = from; x <= to; x += FieldTuning.SlotStep)
            {
                if (a.Squeeze(t, x, s, out _) is not { } m) continue; double score = Open(m, s) * 0.5 + a.Gain(m) + (a.RunwayFree(t, x, null, m) ? 0 : -40); if (score > most) (most, best) = (score, m);
            }
            return best is not null && Do(best);
        }
        if (style < RangeStyle.FirstFit)
        {   // looks for a gap, and never moves anybody
            var (from, to) = a.CanStart(t); List<Put>? best = null; double least = double.MaxValue;
            var spots = t.Visitor ? a.Ground.Things.Where(s => s.Kind == ThingKind.TieDown && s.Pilot == 0).Select(s => s.Id).ToList() : [t.Spot];
            foreach (int s in spots) for (double x = from; x <= to; x += FieldTuning.SlotStep)
            {
                if (a.Squeeze(t, x, s, out _) is not { Count: 1 } m || !a.RunwayFree(t, x)) continue;
                double cost = style switch { RangeStyle.AsAsked => Math.Abs(x - t.Moves[0].At), RangeStyle.Earliest => x, RangeStyle.Latest => -x, _ => t.Visitor ? Gap(t, x, s) : x };
                if (cost < least) (least, best) = (cost, m);
            }
            return best is not null && Do(best);
        }
        if (a.OneDrag(t) is { } one) return Do(one);
        if (style == RangeStyle.Slides) return false;
        if (a.TwoDrags(t) is { } two) return Do(two.first) && a.OneDrag(t) is { } then && Do(then);
        return a.OneDrag(t, outside: true) is { } beyond && Do(beyond);
    }
    bool Do(List<Put> m) { if (a.Carry(m) is not null) return false; Dragged++; Slid += m.Count - 1; return true; }

    /// <summary>How useful the gaps on a parking place are after these moves: long ones count for more than their length.</summary>
    double Open(List<Put> moves, int spot)
    {
        double Of(Func<Trip, double> first, bool with) { double day = Math.Floor(moves[0].First / 1440) * 1440, at = Math.Max(a.Now, day + FieldTuning.Dawn), sum = 0; foreach (var o in a.Trips.Where(o => o.Spot == spot && o.Visitor && o.State == TripState.Booked && o != moves[0].Trip).Concat(with ? [moves[0].Trip] : []).OrderBy(first)) { double gap = first(o) - at; if (gap > 0) sum += Use(gap); at = Math.Max(at, first(o) + o.Length + 10); } return sum + Use(Math.Max(0, day + FieldTuning.Dusk - at)); }
        static double Use(double gap) => gap < 60 ? 0 : gap; double Now(Trip o) => o.Moves[0].At; double Then(Trip o) => moves.Exists(p => p.Trip == o) ? moves.Find(p => p.Trip == o).First : Now(o);
        return Of(Then, true) - Of(Now, false);
    }

    /// <summary>The empty time left right before and after a visit, where small leftovers are worst.</summary>
    double Gap(Trip t, double x, int spot)
    {
        double before = 240, after = 240; foreach (var o in a.Trips) if (o != t && o.Spot == spot && o.State == TripState.Booked) { double f = o.Moves[0].At, e = o.Moves[^1].At; if (e <= x) before = Math.Min(before, x - e); if (f >= x + t.Length) after = Math.Min(after, f - x - t.Length); }
        return Math.Min(before, after);
    }
    /// <summary>Turns down a visitor who would take much room for little money on a day that is filling up.</summary>
    bool Worthwhile(Trip t)
    {
        double hours = Math.Min(t.Length, 1440) / 60; if (a.Worth(t) / hours >= 60) return true;
        double first = t.Early, last = t.Late + t.Length; int spots = a.Ground.Things.Count(s => s.Kind == ThingKind.TieDown && s.Pilot == 0);
        double taken = a.Trips.Where(o => o.Visitor && o.State == TripState.Booked).Sum(o => Math.Max(0, Math.Min(last, o.Moves[^1].At) - Math.Max(first, o.Moves[0].At)));
        return taken < 0.45 * spots * (last - first);
    }
}
