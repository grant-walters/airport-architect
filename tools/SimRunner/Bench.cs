// Two checks for speed work. `fingerprint` boils every moment of many days down to one number per day: run it
// before and after a change on the same computer, and the numbers must match. `bench` says where the time goes.
using System.Diagnostics;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using AirportSim;

static class Bench
{
    /// <summary>Far more flights than four stands can take, so the building fills with thousands of people.</summary>
    public static List<FlightPlan> Rush(int flights = 40) =>
        [.. Enumerable.Range(0, flights).Select(i => new FlightPlan(400 + i, i % 2 == 0 ? "pluto-airways" : "spike-air", "Lake Tamsin", "tylero-939", 6 * 60 + 40 + i, i % 4))];

    sealed class Print
    {
        readonly XxHash64 hash = new();
        void Add<T>(ReadOnlySpan<T> data) where T : struct => hash.Append(MemoryMarshal.AsBytes(data));
        void Add(params ReadOnlySpan<double> v) => Add<double>(v);
        public string Text => hash.GetCurrentHashAsUInt64().ToString("x16");

        public void Crowd(Crowd c)
        {
            int n = c.High;
            Add<float>(c.X.AsSpan(0, n)); Add<float>(c.Y.AsSpan(0, n)); Add<float>(c.PrevX.AsSpan(0, n)); Add<float>(c.PrevY.AsSpan(0, n));
            Add<float>(c.FaceX.AsSpan(0, n)); Add<float>(c.FaceY.AsSpan(0, n)); Add<float>(c.Pace.AsSpan(0, n)); Add<float>(c.Speed.AsSpan(0, n));
            Add<Move>(c.Mode.AsSpan(0, n)); Add<bool>(c.Arrived.AsSpan(0, n)); Add<bool>(c.Hidden.AsSpan(0, n)); Add<bool>(c.Hurry.AsSpan(0, n));
        }

        public void Sim(Simulation s)
        {
            Crowd(s.Crowd);
            for (int i = 0; i < s.Crowd.High; i++)
            {
                ref var p = ref s.P[i];
                Add((int)p.State, p.Station, p.Seat, p.Mood, p.Hunger, p.Toilet, p.Money, p.Timer, p.LineSince, p.LongestLine, p.Flight, (p.HasBag ? 1 : 0) + (p.Screened ? 2 : 0) + (p.GaveUp ? 4 : 0));
            }
            Add<float>(s.Dirt); Add<short>(s.BeltBags); Add<short>(s.BeltPrev);
            // Only open floor counts: nothing reads the noise inside a wall.
            for (int t = 0; t < s.Noise.Length; t++) if (s.Map.Nav.Walk[t]) Add(s.Noise[t]);
            foreach (var v in s.Vehicles) Add(v.Pos.X, v.Pos.Y, v.Face.X, v.Face.Y, (int)v.Job, v.Bags, v.Timer);
            foreach (var p in s.Planes) Add(p.Pos.X, p.Pos.Y, p.Heading, p.Speed, p.Height, p.WaitTime);
            foreach (var f in s.Flights) Add((int)f.Phase, f.Boarded, f.Missed, f.BagsAccepted, f.BagsSorted, f.BagsLoaded, f.PushedAt, f.ArrivalBagsOnCarousel);
            Add(s.PeopleInside, s.FoodIncome, s.MoodSum, s.TotalMissed, s.CarsWaiting);
        }
    }

    public static void Fingerprint(bool fieldOnly)
    {
        var jobs = new List<(string name, Func<string> run)>();
        if (!fieldOnly) {
        foreach (var (name, make) in new (string, Func<Layout>)[] { ("starter", Presets.Starter), ("thoughtful", Presets.Thoughtful), ("openbox", Presets.OpenBox) })
        {
            foreach (int seed in new[] { 1, 2, 3 }) jobs.Add(($"{name} {seed}", () => Day(make(), Planner.StandardDay(), seed, 6000)));
            jobs.Add(($"{name} rush", () => Day(make(), Rush(), 1, 1600)));
        }
        foreach (int seed in new[] { 1, 2, 3, 4 }) jobs.Add(($"building all day {seed}", () => Day(Presets.Starter(), Planner.StandardDay(), seed, 2600, new Random(seed))));
        jobs.Add(("campaign, 9 days", Campaign));
        jobs.Add(("crowded hall", () => { var h = new Hall(3000); var p = new Print(); for (int i = 0; i < 500; i++) { h.Step(); p.Crowd(h.Crowd); } return p.Text; }));
        jobs.Add(("crowded lines", () => { var h = new Lines(6000); var p = new Print(); for (int i = 0; i < 500; i++) { h.Step(); p.Crowd(h.Crowd); } return p.Text; }));
        }
        jobs.AddRange(FieldBench.Prints());
        var results = new string[jobs.Count];
        Parallel.For(0, jobs.Count, i => { var t = Stopwatch.GetTimestamp(); results[i] = jobs[i].run(); if (Stopwatch.GetElapsedTime(t).TotalSeconds > 20) Console.Error.WriteLine($"{jobs[i].name} took {Stopwatch.GetElapsedTime(t).TotalSeconds:F0} s"); });
        for (int i = 0; i < jobs.Count; i++) Console.WriteLine($"{jobs[i].name,-24} {results[i]}");
    }

    static string Day(Layout l, List<FlightPlan> plan, int seed, double until, Random? builder = null)
    {
        var sim = new Simulation(l, plan, seed, emergencies: seed % 2 == 0);
        var p = new Print();
        while (!sim.Finished && sim.Time < until)
        {
            sim.Step();
            p.Sim(sim);
            if (builder is null || sim.Ticks % 200 != 0) continue;
            for (int k = 0; k < 3; k++)
            {
                int x = builder.Next(Layout.W), y = builder.Next(Layout.PavementY);
                switch (builder.Next(6))
                {
                    case 0: l.Bulldoze(x, y); break;
                    case 1: l.SetTile(x, y, (Tile)builder.Next(4)); break;
                    case 2: l.SetBelt(x, y, (BeltDir)builder.Next(5)); break;
                    case 3: if (l.Objects.Count > 0) { var o = l.Objects[builder.Next(l.Objects.Count)]; o.Open = !o.Open; } break;
                    case 4: l.Tugs = 1 + builder.Next(3); l.BagCarts = 1 + builder.Next(4); break;
                    default: l.Place((Kind)builder.Next(10), x, y, builder.Next(4), out _); break;
                }
            }
            sim.ApplyLayout(l);
        }
        return p.Text;
    }

    static string Campaign()
    {
        var c = Career.New("Test Field", "TST", GameMode.Campaign, seed: 1);
        var p = new Print();
        for (int d = 0; d < 9 && !c.Bankrupt; d++) { var (sim, _) = AutoPlayer.PlayDay(c); p.Sim(sim); }
        return p.Text + $" ${c.Money}";
    }

    /// <summary>The hall from the game's crowd test: everyone walks between random places.</summary>
    public sealed class Hall
    {
        const int Size = 240, Goals = 60;
        public readonly NavGrid Nav = new(Size, Size);
        public readonly Crowd Crowd;
        readonly FlowField[] fields = new FlowField[Goals];
        readonly Random rng = new(7);
        readonly float[] waitUntil;
        double time;

        public Hall(int people)
        {
            Array.Fill(Nav.Walk, true);
            void Wall(int x0, int y0, int x1, int y1) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Nav.Walk[y * Size + x] = false; }
            Wall(0, 0, Size - 1, 0); Wall(0, Size - 1, Size - 1, Size - 1); Wall(0, 1, 0, Size - 2); Wall(Size - 1, 1, Size - 1, Size - 2);
            for (int k = 1; k < 4; k++) for (int seg = 0; seg < 6; seg++) { Wall(seg * 40 + 9, k * 60, seg * 40 + 31, k * 60); Wall(k * 60, seg * 40 + 9, k * 60, seg * 40 + 31); }
            for (int i = 0; i < 150; i++) { int x = 6 + rng.Next(Size - 14), y = 6 + rng.Next(Size - 14); Wall(x, y, x + 3, y + 1); }
            var spots = new List<int>();
            while (spots.Count < Goals) { int t = (4 + rng.Next(Size - 8)) * Size + 4 + rng.Next(Size - 8); if (Nav.Walk[t]) spots.Add(t); }
            Parallel.For(0, Goals, i => fields[i] = Nav.Build(Enumerable.Range(-2, 5).SelectMany(dy => Enumerable.Range(-2, 5).Select(dx => spots[i] + dy * Size + dx)).Where(t => t > 0 && t < Nav.Walk.Length)));
            Crowd = new Crowd(Nav, people); waitUntil = new float[people];
            while (Crowd.Count < people)
            {
                int t = rng.Next(Nav.Walk.Length); if (!Nav.Walk[t]) continue;
                int i = Crowd.Add(Nav.Center(t), 1.2f + rng.NextSingle() * 0.8f); Crowd.Follow(i, fields[rng.Next(Goals)]);
            }
        }

        public void Step()
        {
            time += Tuning.Tick;
            Crowd.Step(Tuning.Tick);
            for (int i = 0; i < Crowd.High; i++)
            {
                if (Crowd.Mode[i] == Move.Follow && Crowd.Arrived[i]) { Crowd.Stop(i); waitUntil[i] = (float)time + rng.NextSingle() * 6; }
                else if (Crowd.Mode[i] == Move.Still && waitUntil[i] < time) Crowd.Follow(i, fields[rng.Next(Goals)]);
            }
        }
    }

    /// <summary>A crowd more like a real terminal's: 70% stand in lines that shuffle forward, the rest walk.</summary>
    sealed class Lines
    {
        const int Length = 30;
        readonly Hall hall;
        readonly List<int[]> lines = [];
        int tick;

        public Lines(int people)
        {
            hall = new Hall(people);
            int next = 0, W = hall.Nav.W;
            for (int y = 4; y < hall.Nav.H - 4 && next < people * 7 / 10; y += 2)
                for (int x = 3; x + 24 < W && next < people * 7 / 10; x += 26)
                {
                    if (!Enumerable.Range(x - 1, 26).All(q => hall.Nav.CanWalk(q, y))) continue;
                    lines.Add([.. Enumerable.Range(next, Length)]);
                    foreach (int i in lines[^1]) { hall.Crowd.X[i] = hall.Crowd.PrevX[i] = x + (i - next) * 0.72f; hall.Crowd.Y[i] = hall.Crowd.PrevY[i] = y + 0.5f; }
                    for (int n = 0; n < Length; n++) hall.Crowd.GoTo(next + n, hall.Crowd.Pos(next + n));
                    next += Length;
                }
        }

        public Crowd Crowd => hall.Crowd;

        public void Step()
        {
            // Every two seconds each line is served: all move up, and the first walks round to the back.
            if (tick++ % 20 is var phase && phase == 0)
                foreach (var l in lines)
                {
                    int first = l[0]; var last = Crowd.Target[l[^1]];
                    for (int n = Length - 1; n > 0; n--) Crowd.GoTo(l[n], Crowd.Target[l[n - 1]]);
                    Array.Copy(l, 1, l, 0, Length - 1); l[^1] = first; Crowd.GoTo(first, last);
                }
            hall.Step();
        }
    }

    public static void Run()
    {
        Console.WriteLine($"{Environment.ProcessorCount} processor threads");
        foreach (int people in new[] { 5000, 15000 })
        {
            var h = new Hall(people);
            for (int i = 0; i < 150; i++) h.Step();
            var ms = new double[600];
            for (int i = 0; i < ms.Length; i++) { long a = Stopwatch.GetTimestamp(); h.Step(); ms[i] = Stopwatch.GetElapsedTime(a).TotalMilliseconds; }
            Show($"hall, {people:N0} walking", ms);
        }
        foreach (int people in new[] { 5000, 15000 })
        {
            var h = new Lines(people);
            for (int i = 0; i < 150; i++) h.Step();
            var ms = new double[600];
            for (int i = 0; i < ms.Length; i++) { long a = Stopwatch.GetTimestamp(); h.Step(); ms[i] = Stopwatch.GetElapsedTime(a).TotalMilliseconds; }
            Show($"terminal mix, {people:N0} people", ms);
        }
        foreach (var (name, l) in new[] { ("thoughtful", Presets.Thoughtful()), ("open box", Presets.OpenBox()) })
        {
            var sim = new Simulation(l, Rush(), 1);
            while (sim.Time < 1000) sim.Step();
            Array.Clear(sim.StageMs);
            var ms = new double[3000]; double people = 0;
            for (int i = 0; i < ms.Length; i++) { sim.Step(); ms[i] = sim.LastStepMs; people += sim.PeopleInside; }
            Show($"rush, {name}, {people / ms.Length:N0} people", ms);
            Console.WriteLine("    " + string.Join(", ", Enum.GetValues<Stage>().Select(s => $"{s} {sim.StageMs[(int)s] / ms.Length * 1000:F0}")) + " (µs)");
        }
        {
            var l = Presets.Thoughtful(); var sim = new Simulation(l, Rush(), 1);
            while (sim.Time < 800) sim.Step();
            var ms = new double[60];
            for (int i = 0; i < ms.Length; i++) { l.SetTile(30 + i, 30, Tile.Wall); long a = Stopwatch.GetTimestamp(); sim.ApplyLayout(l); ms[i] = Stopwatch.GetElapsedTime(a).TotalMilliseconds; sim.Step(); }
            Show("building one wall tile", ms);
        }
    }

    public static void Show(string name, double[] ms)
    {
        double avg = ms.Average(); Array.Sort(ms);
        Console.WriteLine($"{name,-40} middle {ms[ms.Length / 2],6:F3} ms, average {avg,6:F3} ms, slowest 1% {ms[(int)(ms.Length * 0.99)],6:F3} ms");
    }
}
