// Runs whole days without graphics. Usage: dotnet run --project tools/SimRunner -c Release [starter|thoughtful|openbox] [seed] [-v]
// Or check speed work: fingerprint (must not change, or fingerprint field), bench (should go down), or bench field or bench vehicles for one part.
// Or the first stage with an automatic player: field [seed] [days] [-v] [-news] [-clear] [-storms]
// Or how long that stage takes, over many starts: pace [starts] [-clear: no weather] [-storms: thunderstorms too] [-runway: paves the runway before most else]
// Or a save of an airfield with far more planes than a player can have today, to load in the game: busyfield 200 big.json
// Or the trial of directing planes live, with four ways of playing and the usual game: live [starts] [days] [-students 2] [-layouts]
// Or a whole campaign with the automatic player: campaign [seed] [days] [-v]
using AirportSim;

if (args.FirstOrDefault() == "fingerprint") { Bench.Fingerprint(args.Contains("field")); return; }
if (args.FirstOrDefault() == "bench") { if (args.Length == 1) Bench.Run(); if (!args.Contains("vehicles")) FieldBench.Run(); if (!args.Contains("field")) Town.Run(); return; }
if (args is ["busyfield", var count, var file]) { var big = FieldBench.Big(int.Parse(count)); while (big.Now < 1440 + 9 * 60) big.Step(); File.WriteAllText(file, big.Save()); return; }
if (args.FirstOrDefault() == "field") { FieldRun.Go(args); return; }
if (args.FirstOrDefault() == "executive") { ExecutiveRun.Go(args); return; }
if (args.FirstOrDefault() == "tight") { TightRun.Go(args); return; }
if (args.FirstOrDefault() == "live") { LiveRun.Go(args); return; }
if (args.FirstOrDefault() == "livewhy") { LiveWhy.Go(args); return; }
if (args.FirstOrDefault() == "pace") { PaceRun.Go(args); return; }
if (args.FirstOrDefault() == "campaign") { Campaign(args.Contains("-v"), [.. args.Skip(1).Where(a => a != "-v").Select(int.Parse)]); return; }

string name = args.FirstOrDefault(a => char.IsLetter(a[0])) ?? "starter";
int seed = args.Select(a => int.TryParse(a, out int s) ? s : 0).FirstOrDefault(s => s > 0, 1);
bool verbose = args.Contains("-v");
var layout = name switch { "thoughtful" => Presets.Thoughtful(), "openbox" => Presets.OpenBox(), _ => Presets.Starter() };
var plan = Planner.StandardDay();
var sim = new Simulation(layout, plan, seed);
foreach (var i in sim.Map.Check(plan)) Console.WriteLine($"{(i.Blocks ? "ERROR" : "warning")}: {i.Text} {i.At}");
Console.WriteLine($"{name}: cost ${layout.TotalCost():N0}, running cost ${layout.WagesPerHour():N0} an hour");

int peak = 0; double sum = 0, max = 0;
while (!sim.Finished && sim.Time < 6000)
{
    sim.Step();
    peak = Math.Max(peak, sim.PeopleInside); sum += sim.LastStepMs; max = Math.Max(max, sim.LastStepMs);
    if (verbose && sim.Ticks % 1500 == 0)
    {
        Console.WriteLine($"-- {Planner.Clock(sim.Minute)} people {sim.PeopleInside}, cars waiting {sim.CarsWaiting}, missed {sim.TotalMissed}");
        foreach (var a in sim.Alerts().Take(4)) Console.WriteLine($"   ! {a.text}");
        foreach (var f in sim.Flights.Where(f => f.PushedAt < 0 && sim.Minute > f.Plan.Departs)) Console.WriteLine("   " + string.Join(" > ", sim.Why(f).Select(l => l.Text)));
    }
}
var r = sim.MakeReview();
Console.WriteLine($"Ended {Planner.Clock(sim.Minute)}, finished {sim.Finished}, still inside {sim.PeopleInside}. Peak {peak} people. Step avg {sum / sim.Ticks:F3} ms, max {max:F2} ms");
Console.WriteLine($"Grade {r.Grade}  result ${r.Result:N0}  on time {r.OnTime}/{r.Flights}  boarded {r.Boarded}/{r.Passengers}  missed {r.Missed} ({r.MissedOurFault} our fault)  mood {r.MoodAverage:F0}  food ${r.Food:N0}");
foreach (var l in r.Lines) Console.WriteLine($"  ${l.Cost,6:N0}  {l.Text}");
if (verbose) foreach (var f in sim.Flights) Console.WriteLine($"  {f.Plan.Code} {f.Plan.Seats} stand {f.Plan.Stand + 1}: arr {Planner.Clock(f.Plan.Arrives)} onstand {(f.OnStandAt - f.ArrivalTime) / 5:F0} late, left {f.MinutesLate:F0} late, {f.Boarded}/{f.Expected} aboard, bags {f.BagsLoaded}/{f.BagsAccepted}");
if (!sim.Finished)
{
    var states = new Dictionary<string, int>();
    for (int i = 0; i < sim.Crowd.High; i++) if (sim.Crowd.Mode[i] != Move.None) { string k = sim.P[i].State + "/" + sim.Crowd.Mode[i]; states[k] = states.GetValueOrDefault(k) + 1; }
    Console.WriteLine("Stuck: " + string.Join(", ", states.Select(s => $"{s.Key} {s.Value}")));
}

static void Campaign(bool verbose, int[] n)
{
    var c = Career.New("Test Field", "TST", GameMode.Campaign, seed: n.Length > 0 ? n[0] : 1);
    int days = n.Length > 1 ? n[1] : 20;
    Console.WriteLine($"Start: ${c.Money:N0}, office cost ${c.Layout.TotalCost():N0}, ${c.Layout.WagesPerHour():N0} an hour to run");
    for (int d = 0; d < days && !c.Bankrupt; d++)
    {
        float before = c.Money; int stage = c.Stage;
        var (sim, r) = AutoPlayer.PlayDay(c);
        var v = sim.MakeReview();
        Console.WriteLine($"Day {r.Result.Day,2} stage {stage}: {r.Result.OnTime}/{r.Result.Flights} on time, {r.Result.Passengers} flew, {r.Result.Missed} missed, result ${r.Result.Result,7:N0}, money ${c.Money,8:N0}, loan ${c.Loan:N0}, reputation {c.Reputation:F0}, grade {r.Result.Grade}, ended {Planner.Clock(sim.Minute)}");
        if (!verbose) continue;
        Console.WriteLine($"     fees {v.Fees:F0} landing {v.Landing:F0} fuel {v.Fuel:F0} parking {v.Parking:F0} food {v.Food:F0} | wages {v.Wages:F0} delays {v.DelayCosts:F0} missed {v.MissedCosts:F0} fire {v.EmergencyCosts:F0}");
        Console.WriteLine("     " + string.Join(", ", c.Contracts.OrderBy(x => x.Departs).Select(x => $"{x.Plan.Code} {Planner.Clock(x.Departs)} s{x.Stand + 1} {x.Terms.Aircraft} ${x.Terms.Fee}")));
        foreach (var l in v.Lines.Take(3)) Console.WriteLine($"     ${l.Cost:N0} {l.Text}");
        foreach (var t in r.Trust) Console.WriteLine($"     {t.Airline} {t.Before:F0} to {t.After:F0}: {t.Why}");
        foreach (var s in r.News) Console.WriteLine("     * " + s);
        if (c.Stage == 1) Console.WriteLine("     needs: " + string.Join("; ", c.NextStage().Where(q => !q.Done).Select(q => q.Text + " (" + q.Detail + ")")));
    }
}
