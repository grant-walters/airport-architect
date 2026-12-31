using AirportSim;

/// <summary>How long the first stage takes with the automatic player, for many starts at once.</summary>
static class PaceRun
{
    /// <summary>Real minutes for one game day when a person plays. An estimate from one playtest.</summary>
    const double MinutesADay = 34;
    public static void Go(string[] args)
    {
        int starts = args.Skip(1).Where(a => a[0] != '-').Select(int.Parse).FirstOrDefault(24); bool first = args.Contains("-runway"); var r = new (double paved, double done)[starts];
        Parallel.For(0, starts, i =>
        {
            var a = Aerodrome.New("Port Merrow", "PMR", i + 1); a.ClearSkies = args.Contains("-clear"); a.Thunderstorms = args.Contains("-storms"); var p = new FieldPlayer(a, true, first); double paved = 0;
            while (a.Day < 25 && !(first && paved > 0)) { a.Step(); p.Think(); if (paved == 0 && a.Ground.Strips[0].AllPaved) paved = a.Now; if (a.Ticks % 600 == 0 && a.NextStage().All(q => q.Done)) break; }
            r[i] = (paved, a.Now);
        });
        static string Say(IEnumerable<double> minutes) { var d = minutes.Select(m => (m - Aerodrome.StartMinute) / 1440).Order().ToList(); return $"{d.Average():F2} days ({d[0]:F1} to {d[^1]:F1}), about {d.Average() * MinutesADay / 60:F2} hours of play"; }
        Console.WriteLine($"{starts} starts\n  runway paved after {Say(r.Select(x => x.paved))}\n  stage done after   {Say(r.Select(x => x.done))}");
    }
}
