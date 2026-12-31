using AirportSim;

/// <summary>How long the first stage takes with the automatic player, for many starts at once.</summary>
static class PaceRun
{
    /// <summary>Real minutes for one game day when a person plays. An estimate from one playtest.</summary>
    const double MinutesADay = 34;
    public static void Go(string[] args)
    {
        int starts = args.Skip(1).Where(a => a[0] != '-').Select(int.Parse).FirstOrDefault(24); bool first = args.Contains("-runway"); var r = new (double ordered, double paved, double done)[starts];
        Parallel.For(0, starts, i =>
        {
            var a = Aerodrome.New("Port Merrow", "PMR", i + 1); a.ClearSkies = args.Contains("-clear"); a.Thunderstorms = args.Contains("-storms"); var p = new FieldPlayer(a, runwayFirst: first); double ordered = 0, paved = 0;
            while (a.Day < 25 && !(first && paved > 0)) { a.Step(); p.Think(); if (ordered == 0 && a.Jobs.Exists(j => j.Kind == JobKind.Pave)) ordered = a.Now; if (paved == 0 && a.Ground.Strips[0].AllPaved) paved = a.Now; if (a.Ticks % 600 == 0 && a.NextStage().All(q => q.Done)) break; }
            r[i] = (ordered, paved, a.Now);
        });
        if (args.Contains("-v")) for (int i = 0; i < starts; i++) Console.WriteLine($"  start {i + 1}: ordered {(r[i].ordered - Aerodrome.StartMinute) / 1440:F3}, paved {(r[i].paved - Aerodrome.StartMinute) / 1440:F3}, done {(r[i].done - Aerodrome.StartMinute) / 1440:F3}");
        static string Say(IEnumerable<double> minutes) { var d = minutes.Select(m => (m - Aerodrome.StartMinute) / 1440).Order().ToList(); return $"{d.Average():F2} days ({d[0]:F1} to {d[^1]:F1}), about {d.Average() * MinutesADay / 60:F2} hours of play"; }
        Console.WriteLine($"{starts} starts. Paving is done at night, so the day it is finished moves in whole nights\n  paving ordered after {Say(r.Select(x => x.ordered))}\n  runway paved after   {Say(r.Select(x => x.paved))}\n  stage done after   {Say(r.Select(x => x.done))}");
    }
}
