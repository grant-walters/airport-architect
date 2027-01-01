using System.Globalization;

namespace AirportSim;

/// <summary>
/// Writes down how somebody plays: what they build and when, what they have in the bank, which speeds they use and how long they pause. It only watches
/// the airfield and never changes it. The game keeps it in a file beside the save and sends it nowhere.
/// </summary>
/// <param name="write">Gets one line at a time.</param>
public sealed class PlayLog(Aerodrome a, Action<string> write)
{
    public const string Columns = "played_s,paused_s,away_s,day,time,speed,money,goodwill,event,detail";
    const double Every = 0.25, ShortPause = 3;
    sealed class Open { public double Since, Paused; }

    double played, paused, away, next, pause; int day, trucks, fuelTrucks, stage; bool clerk, stageDone, slowed; float speed; FieldNews? told;
    readonly SortedDictionary<float, double> speeds = []; double dayPlayed, dayPaused;
    readonly Dictionary<int, Work> jobs = [], dropped = []; readonly Dictionary<int, (Trip trip, Open open)> asking = []; readonly Dictionary<int, string> homes = []; readonly SortedSet<string> looked = [];

    public void Begin(string how)
    {
        day = a.Day; trucks = a.Trucks.Count; fuelTrucks = a.FuelTrucks.Count; stage = a.Stage; clerk = a.Clerk; stageDone = a.StageDone; told = a.News.LastOrDefault(); speed = 1;
        foreach (var j in a.Jobs) jobs[j.Id] = j; foreach (var t in a.Asking) asking[t.Id] = (t, new()); foreach (var p in a.Locals) homes[p.Id] = Who(p);
        Row("start", how);
    }

    /// <summary>Call this every frame.</summary>
    /// <param name="real">Seconds since the last call, by the clock on the wall.</param>
    /// <param name="bySelf">The game has slowed itself down.</param>
    /// <param name="elsewhere">The player is in another program.</param>
    /// <param name="window">The window that is open, or empty.</param>
    public void Watch(double real, float pace, bool bySelf, bool stopped, bool elsewhere, string window)
    {
        played += real; dayPlayed += real; if (elsewhere) away += real;
        if (stopped) { paused += real; pause += real; dayPaused += real; if (window.Length > 0) looked.Add(window); }
        else
        {
            if (pause >= ShortPause) Row("paused", $"{pause:F0} s{(looked.Count > 0 ? $" with {string.Join(" and ", looked)}" : "")}"); pause = 0; looked.Clear();
            speeds[pace] = speeds.GetValueOrDefault(pace) + real;
            if (pace != speed) { bool back = slowed && !bySelf; speed = pace; slowed = bySelf; Row("speed", $"{N(pace)}x{(bySelf ? " by itself" : back ? " again" : "")}"); }
        }
        if ((next -= real) > 0) return; next = Every; Look();
    }

    /// <summary>The player leaves, or the game closes.</summary>
    public void End() { Look(); if (pause >= ShortPause) Row("paused", $"{pause:F0} s, until the end"); pause = 0; Row("stop", ""); }

    void Look()
    {
        foreach (var j in a.Jobs) if (jobs.TryAdd(j.Id, j)) Row(dropped.Remove(j.Id) ? "kept" : "ordered", $"{a.JobTitle(j)}, ${j.Cost}");
        foreach (var j in jobs.Values.Where(j => !a.Jobs.Contains(j)).ToList())
        {
            jobs.Remove(j.Id); if (a.Jobs.Find(o => o.Id == j.Id) is { } same) { jobs[j.Id] = same; continue; }
            bool built = j.HoursLeft <= 0; if (!built) dropped[j.Id] = j; Row(built ? "finished" : "withdrawn", a.JobTitle(j));
        }
        if (a.Trucks.Count != trucks) Row("builder trucks", N(trucks = a.Trucks.Count)); if (a.FuelTrucks.Count != fuelTrucks) Row("fuel trucks", N(fuelTrucks = a.FuelTrucks.Count));
        if (a.Clerk != clerk) Row("front desk", (clerk = a.Clerk) ? "hired" : "sent home");

        foreach (var t in a.Asking) if (!asking.ContainsKey(t.Id)) asking[t.Id] = (t, new() { Since = played, Paused = paused });
        foreach (var (t, open) in asking.Values.Where(x => x.trip.State != TripState.Asking).ToList())
        {
            asking.Remove(t.Id); Row(t.State == TripState.Booked || t.Off.Length > 0 || t.Moves[0].Done ? "accepted" : a.Now >= t.Deadline ? "not answered" : "declined", $"{(t.Jet ? "jet" : t.Visitor ? "visitor" : "local")} {t.Type.Type.Model}, {played - open.Since:F0} s open, {paused - open.Paused:F0} s of it paused");
        }
        foreach (var p in a.Locals) if (homes.TryAdd(p.Id, Who(p))) Row("leased", homes[p.Id]);
        if (homes.Count != a.Locals.Count()) foreach (int id in homes.Keys.Where(id => !a.Locals.Any(p => p.Id == id)).ToList()) { Row("left", homes[id]); homes.Remove(id); }

        int from = told is null ? 0 : a.News.IndexOf(told) + 1; foreach (var n in a.News.Skip(from)) if (n.Good < 0) Row("bad news", n.Text); told = a.News.LastOrDefault();
        if (a.Stage != stage) Row("stage", N(stage = a.Stage)); if (a.StageDone != stageDone && (stageDone = a.StageDone)) Row("goals done", "");
        if (a.Day == day) return;
        var b = a.Books[^2]; day = a.Day;
        Row("day over", $"day {b.Day}: {string.Join(", ", Enum.GetValues<MoneyKind>().Where(k => b.Sums[(int)k] != 0).Select(k => $"{k} {N(b.Sums[(int)k])}"))}. {b.Landings} landings, {b.Requests} requests, {b.Declined} declined, {b.Ignored} not answered. Took {dayPlayed / 60:F1} min, {dayPaused / 60:F1} of it paused; {string.Join(", ", speeds.Select(s => $"{N(s.Key)}x {s.Value / 60:F1} min"))}");
        speeds.Clear(); dayPlayed = dayPaused = 0;
    }

    static string Who(Pilot p) => $"{p.Type.Type.Model}, {(p.WantsHangar ? "hangar" : "tie-down")}, ${N(p.Rent)} a day";
    static string N(double v) => Math.Round(v, 1).ToString(CultureInfo.InvariantCulture);
    void Row(string what, string detail) => write(string.Create(CultureInfo.InvariantCulture, $"{played:F0},{paused:F0},{away:F0},{a.Day},{Planner.Clock(a.Minute)},{speed},{a.Money:F0},{a.Goodwill:F0},{what},\"{detail.Replace("\"", "'")}\""));
}
