// The two checks from Bench.cs for the airfield: the same days before and after a change, and where the time goes when it is far busier than a player can make it today.
using System.Diagnostics;
using System.IO.Hashing;
using System.Numerics;
using System.Text;
using AirportSim;

static class FieldBench
{
    /// <summary>Three runways, rows of parking along taxiways, and as many based planes as asked for. Half of them live in hangars.</summary>
    public static Aerodrome Big(int planes, int trucks = 6, int seed = 1)
    {
        var a = Aerodrome.New("Test Field", "TST", seed); var g = a.Ground; g.Things.RemoveAll(t => t.Kind != ThingKind.Shed); a.Pilots.Clear(); a.Crafts.Clear(); a.Coming.Clear(); a.Money = 1_000_000; a.Goodwill = 90;
        for (int c = 0; c < Grounds.PublicRoad * Grounds.W; c++) g[c] = Cover.Grass;
        g.Strips.Clear(); foreach (int y in new[] { 2, 31 }) g.Strips.Add(new Strip { Id = a.NextId++, X = 14, Y = y, Length = 100, Paved = [.. Enumerable.Repeat((byte)1, 100)] });
        g.Strips[1].Y = 29; var shed = a.Shed; shed.X = 2; shed.Y = 20; shed.Desk = true; a.Clerk = a.AutoLocals = a.AutoVisitors = true;
        void Row(int x0, int x1, int y, Cover k) { for (int x = x0; x <= x1; x++) g[Grounds.At(x, y)] = k; }
        void Col(int x, int y0, int y1, Cover k) { for (int y = y0; y <= y1; y++) g[Grounds.At(x, y)] = k; }
        int[] lanes = [8, 14, 20, 26]; foreach (int y in lanes) Row(10, 118, y, Cover.Taxiway);
        foreach (int x in new[] { 10, 11, 64, 117, 118 }) { Col(x, x is 11 or 117 or 10 or 118 ? 2 : 4, 28, Cover.Taxiway); } Row(10, 13, 2, Cover.Taxiway); Row(114, 118, 2, Cover.Taxiway); Row(10, 13, 29, Cover.Taxiway); Row(114, 118, 29, Cover.Taxiway); Col(10, 26, 29, Cover.Taxiway); Col(118, 26, 29, Cover.Taxiway);
        int n = 0; Thing Put(ThingKind k, int x, int y, int rot) { var t = new Thing { Id = a.NextId++, Kind = k, X = x, Y = y, Rot = rot }; g.Things.Add(t); return t; }
        for (int i = 0; i < 4; i++) Put(ThingKind.Pump, 13 + i * 26, 6, 2);
        foreach (int y in lanes) foreach (bool above in new[] { false, true }) for (int x = 13; x + 1 < 116; x += 2)
        {
            if (above && y == 8 || x is 63 or 64 || n >= planes + 24) continue; var home = Put(n % 2 == 0 ? ThingKind.Hangar : ThingKind.TieDown, x, above ? y - 2 : y + 1, above ? 2 : 0); if (g.Lacks(home) is { } no) throw new(no);
            if (n++ >= planes) { home.Kind = ThingKind.TieDown; continue; }
            var kind = n % 3 == 0 ? "guzzy-tacoma" : "guzzy-127"; var p = new Pilot { Id = a.NextId++, Name = $"Pilot {n}", Plane = kind, Paint = n, Keen = 1.6f, Rent = 60, FuelShare = 0.7f, Friends = 3, Flex = 60, Home = home.Id, Until = 1000 }; a.Pilots.Add(p); home.Pilot = p.Id;
            a.Crafts.Add(new Craft { Id = a.NextId++, Plane = kind, Paint = n, Pilot = p.Id, State = CraftState.Parked, At = home.Id, Pos = home.Center, Heading = MathF.Atan2(home.Front.Y, home.Front.X) });
        }
        Row(0, 131, Grounds.PublicRoad, Cover.Road); Col(5, 23, 33, Cover.Road); for (int i = 0; i < 5; i++) Put(ThingKind.CarPark, 6, 23 + i * 2, 3);
        while (a.Trucks.Count < trucks) a.Trucks.Add(new Truck { Id = a.NextId++, Pos = shed.Center + new Vector2(12 + a.Trucks.Count * 4, 0) });
        return a;
    }

    public static IEnumerable<(string, Func<string>)> Prints()
    {
        foreach (int seed in new[] { 1, 2, 3, 4 }) yield return ($"airfield {seed}, 8 days", () => Days(Aerodrome.New("Test Field", "TST", seed), 8));
        yield return ("busy airfield, 100 planes", () => Days(Big(100), 2)); yield return ("busy airfield, 200 planes", () => Days(Big(200), 2));
        foreach (int seed in new[] { 5, 6 }) yield return ($"airfield {seed}, building all day", () => { var a = Aerodrome.New("Test Field", "TST", seed); a.Money = 500_000; for (int i = 0; i < 3; i++) a.BuyTruck(); return Days(a, 3, true); });
        foreach (int n in new[] { 12, 60, 200 }) yield return ($"{n} vehicles", () => Town.Fingerprint(n));
    }

    static string Days(Aerodrome a, int days, bool build = false)
    {
        var hash = new XxHash64(); var player = new FieldPlayer(a); var rng = new Random(5);
        while (a.Day <= days)
        {
            a.Step(); player.Think(); if (build && a.Ticks % 2500 == 0 && a.Jobs.Count < 6) Order(a, rng);
            foreach (var c in a.Crafts) if (c.Moves) hash.Append(BitConverter.GetBytes(c.Pos.X * 3 + c.Pos.Y + c.Speed * 7));
            if (a.Ticks % 3000 != 0) continue;
            hash.Append(Encoding.UTF8.GetBytes(a.Save())); foreach (var x in a.Alerts()) hash.Append(Encoding.UTF8.GetBytes(x.Text));
        }
        return hash.GetCurrentHashAsUInt64().ToString("x16") + $" ${a.Money:F0}, {a.Handled} flights";
    }
    static void Order(Aerodrome a, Random rng)
    {
        int x = rng.Next(36, 80), y = rng.Next(5, 30);
        if (rng.Next(3) == 0) a.OrderClear([Grounds.At(x, y), Grounds.At(x + 1, y)]); else if (rng.Next(2) == 0) a.OrderSurface(Enumerable.Range(0, 5).Select(i => Grounds.At(x + i, y)), Cover.DirtTaxiway); else a.OrderThing((ThingKind)rng.Next(5), x, y, rng.Next(4));
    }

    public static void Run()
    {
        foreach (int planes in new[] { 12, 100, 200 })
        {
            var a = planes == 12 ? Aerodrome.New("Test Field", "TST") : Big(planes); var player = new FieldPlayer(a); if (planes == 12) while (a.Day < 8) { a.Step(); player.Think(); }
            else while (a.Day < 2) a.Step();
            while (a.Minute < 8 * 60) { a.Step(); player.Think(); }
            var ms = new List<double>(); double moving = 0, cars = 0, asking = 0; int from = a.Handled; double alerts = 0, answers = 0; int looks = 0;
            while (a.Minute < 12 * 60)
            {
                long t = Stopwatch.GetTimestamp(); a.Step(); ms.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds); if (planes == 12) player.Think();
                moving += a.Crafts.Count(c => c.Moves); cars += a.Cars.Count; asking += a.Asking.Count();
                if (a.Ticks % 50 != 0) continue; looks++;
                t = Stopwatch.GetTimestamp(); a.Alerts(); alerts += Stopwatch.GetElapsedTime(t).TotalMilliseconds; t = Stopwatch.GetTimestamp(); foreach (var x in a.Asking) { a.Clashes(x); a.CantApprove(x); a.NearestFree(x); } answers += Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            }
            int n = ms.Count; Bench.Show($"airfield, {a.Crafts.Count} planes, 8:00 to 12:00", [.. ms]);
            Console.WriteLine($"    longest {ms.Max():F1} ms. {a.Handled - from} flights, {moving / n:F1} planes moving, {cars / n:F0} cars, {a.Trips.Count} trips, {asking / n:F1} asking. For the panels: alerts {alerts / looks:F3} ms, answers to requests {answers / looks:F3} ms");
        }
        foreach (int planes in new[] { 12, 200 })
        {
            var a = Big(planes); while (a.Now < 1440 + 7 * 60) a.Step(); if (a.OrderClear([Grounds.At(30, 14)]) is { } no) throw new(no); var ms = new List<double>();
            for (int i = 0; i < 300; i++) { long t = Stopwatch.GetTimestamp(); a.Step(); if (i % 5 == 0) ms.Add(0); ms[^1] += Stopwatch.GetElapsedTime(t).TotalMilliseconds; }
            Bench.Show($"half a second with work out of reach, {planes} planes", [.. ms]); Console.WriteLine($"    {a.Jobs[0].Why}");
        }
    }
}
