using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirportSim;

public enum MoneyKind { Landing, Fuel, VisitorParking, Rent, Wages, Upkeep, Building, Returned }

/// <summary>What one day brought in and cost.</summary>
public sealed class DayBook
{
    public int Day, Landings, Takeoffs, Requests, Declined, Ignored; public float Goodwill;
    /// <summary>Visitors who landed, and how many of them at their best time. Counted in the trial of time ranges, which sums the day up in the evening.</summary>
    public int Visits, BestVisits, BestAsked; public bool Summed;
    public float[] Sums = new float[Enum.GetValues<MoneyKind>().Length];
    [JsonIgnore] public float Running => Sums[..(int)MoneyKind.Building].Sum();
    [JsonIgnore] public float Total => Sums.Sum();
}

/// <summary>Something the player is told about.</summary>
/// <param name="Good">1 good, 0 plain, -1 bad.</param>
public sealed record FieldNews(double At, string Text, int Good, Vector2? Where);

/// <summary>A local pilot. Everyone who keeps a plane here, or would like to.</summary>
public sealed partial class Pilot
{
    public int Id, Paint, Friends, Flex; public string Name = "", Plane = "guzzy-127";
    /// <summary>Flights on an ordinary day.</summary>
    public float Keen;
    public float Rent, FuelShare, Mood = 60;
    /// <summary>Wants a hangar rather than a tie-down.</summary>
    public bool WantsHangar;
    /// <summary>Id of the tie-down or hangar, or 0 while on the waiting list.</summary>
    public int Home;
    /// <summary>The last day of the lease, or the last day on the waiting list.</summary>
    public int Until;
    public int Flights;
    [JsonIgnore] public FieldPlane Type => FieldPlane.Get(Plane);
    [JsonIgnore] public string Habits => $"{(Keen > 1.1f ? "Flies more than once a day" : Keen > 0.7f ? "Flies most days" : Keen > 0.4f ? "Flies every other day" : "Flies now and then")}, {(Flex >= 45 ? "easygoing about times" : Flex >= 25 ? "will wait a little" : "likes to be on time")}{(FuelShare > 0.7f ? ", buys fuel every time" : "")}.";
}

/// <summary>
/// The first stage of the game: a small airfield for people flying themselves. It runs without stopping, day after day, and
/// the whole of it can be written to a save at any moment. The later stages still run on <see cref="Simulation"/>.
/// The same start and the same choices at the same moments always give the same days.
/// </summary>
public sealed partial class Aerodrome
{
    public string Name = "New airport", Code = "NEW", Title = "field";
    public ulong Luck;
    public long Ticks;
    public float Money = FieldTuning.StartingMoney, Goodwill = FieldTuning.StartingGoodwill;
    public Grounds Ground = new();
    public int NextId = 1, Handled;
    public bool Clerk, AutoLocals, AutoVisitors;
    public List<Pilot> Pilots = [];
    public List<Trip> Trips = [];
    public List<Craft> Crafts = [];
    public List<DayBook> Books = [];
    public List<FieldNews> News = [];
    public List<(double at, bool visitor, int pilot, int first, int stay)> Coming = [];
    /// <summary>When someone last asked for anything.</summary>
    public double LastAsked;
    /// <summary>Goes up whenever the ground has to be drawn again.</summary>
    [JsonIgnore] public int GroundVersion;

    public const double StartMinute = 6 * 60;
    [JsonIgnore] public double Time => Ticks * (double)Tuning.Tick;
    /// <summary>Game minutes since the first midnight.</summary>
    [JsonIgnore] public double Now => StartMinute + Time / Tuning.SecondsPerGameMinute;
    [JsonIgnore] public int Day => (int)(Now / 1440) + 1;
    [JsonIgnore] public double Minute => Now % 1440;
    [JsonIgnore] public bool Weekend => IsWeekend(Day);
    public static bool IsWeekend(int day) => (day - 1) % 7 >= 5;
    public static string DayName(int day) => new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" }[(day - 1) % 7];
    [JsonIgnore] public DayBook Today => Books[^1];
    [JsonIgnore] public string FullName => AirportTitle.Full(Name, Title);
    [JsonIgnore] public IEnumerable<Pilot> Locals => Pilots.Where(p => p.Home != 0);
    [JsonIgnore] public IEnumerable<Pilot> Waiting => Pilots.Where(p => p.Home == 0);

    public static Aerodrome New(string name, string code, int seed = 1, string title = "field")
    {
        var a = new Aerodrome { Name = name.Trim(), Code = code.Trim().ToUpperInvariant(), Title = title, Luck = (ulong)seed * 0x9E3779B97F4A7C15 + 77, SkyLuck = (ulong)seed * 0xA0761D6478BD642F + 5 };
        a.Ground = Grounds.Start(() => a.NextId++);
        a.Books.Add(new DayBook { Day = 1, Goodwill = a.Goodwill });
        a.Trucks.Add(new Truck { Id = a.NextId++, Pos = a.TruckHome(0) });
        var spots = a.Ground.Things.Where(t => t.Kind == ThingKind.TieDown).ToList();
        // The two who already keep their planes here, and two who would like to.
        a.Settle(a.MakePilot(false, "guzzy-127", 0.95f), spots[0]); a.Settle(a.MakePilot(false, "guzzy-127", 0.8f), spots[1]);
        a.MakePilot(true, "guzzy-127", 1.2f); a.MakePilot(false, "guzzy-tacoma", 0.8f);
        foreach (var p in a.Waiting) p.Until += 4;
        a.PlanDay(first: true);
        return a;
    }

    void Settle(Pilot p, Thing home)
    {
        p.Home = home.Id; home.Pilot = p.Id; p.Until = Day + FieldTuning.LeaseDays - 1;
        Crafts.Add(new Craft { Id = NextId++, Plane = p.Plane, Paint = p.Paint, Pilot = p.Id, State = CraftState.Parked, At = home.Id, Pos = home.Center, Heading = Angle(home.Front) });
    }

    // ---- Chance ----

    /// <summary>A small random source that can be saved (splitmix64).</summary>
    double Dice()
    {
        ulong z = Luck += 0x9E3779B97F4A7C15; z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9; z = (z ^ z >> 27) * 0x94D049BB133111EB;
        return ((z ^ z >> 31) >> 11) * (1.0 / (1ul << 53));
    }
    int Dice(int below) => (int)(Dice() * below);
    float Between(float a, float b) => a + (b - a) * (float)Dice();

    static readonly List<string> names = DataFile.Read<string>("pilots.json");
    string NewName()
    {
        for (int i = 0; i < 40; i++) { string n = names[Dice(names.Count)]; if (!Pilots.Exists(p => p.Name == n) && !Trips.Exists(t => t.Name == n)) return n; }
        return names[Dice(names.Count)] + " Jr.";
    }
    string AnyPlane(Func<FieldPlane, float> share)
    {
        double r = Dice() * FieldPlane.All.Sum(share);
        foreach (var p in FieldPlane.All) if ((r -= share(p)) < 0) return p.Id;
        return FieldPlane.All[0].Id;
    }

    Pilot MakePilot(bool hangar, string? plane = null, float keen = 0)
    {
        plane ??= AnyPlane(p => p.Local);
        bool big = plane != "guzzy-127";
        var p = new Pilot
        {
            Id = NextId++, Name = NewName(), Plane = plane, Paint = Dice(300), WantsHangar = hangar,
            Keen = keen > 0 ? keen : hangar ? Between(0.7f, 1.5f) : Between(0.35f, 0.9f),
            Rent = MathF.Round((hangar ? Between(130, 200) : Between(50, 80)) * (big ? 1.25f : 1)),
            FuelShare = hangar ? Between(0.6f, 0.95f) : Between(0.35f, 0.75f), Friends = Dice(big ? 6 : 3) + (hangar ? 1 : 0), Flex = 10 + Dice(10) * 6, Until = Day + 3 + Dice(5),
        };
        Pilots.Add(p);
        return p;
    }

    // ---- Money, goodwill and news ----

    void Earn(MoneyKind k, float amount) { Money += amount; Today.Sums[(int)k] += amount; }
    void Tell(string text, int good = 0, Vector2? where = null) { News.Add(new(Now, text, good, where)); if (News.Count > 60) News.RemoveAt(0); }
    void Please(float by) => Goodwill = Math.Clamp(Goodwill + (by > 0 ? by * (1.5f - Goodwill / 100) : by), 0, 100);
    void Please(Trip t, float by) { Please(by); if (t.Pilot != 0 && Pilots.Find(p => p.Id == t.Pilot) is { } p) p.Mood = Math.Clamp(p.Mood + by * 5, 0, 100); }

    public float RentPerDay => Locals.Sum(p => p.Rent);
    public float WagesPerDay => Trucks.Count * FieldTuning.BuildersPerTruck * FieldTuning.BuilderWage + (Clerk ? FieldTuning.ClerkWage : 0) + JetWages;
    public float UpkeepPerDay => Ground.Things.Sum(t => t.Upkeep);

    void Midnight()
    {
        foreach (var p in Locals.ToList())
        {
            Earn(MoneyKind.Rent, p.Rent);
            if (p.Until >= Day - 1) continue;
            if (p.Mood >= FieldTuning.RenewMood) { p.Until = Day - 1 + FieldTuning.LeaseDays; Tell($"{p.Name} renewed their lease for {FieldTuning.LeaseDays} days.", 1); }
            else { Tell($"{p.Name} was unhappy and didn't renew.", -1); Leave(p); }
        }
        Earn(MoneyKind.Wages, -WagesPerDay); foreach (var f in Terminal?.Hall?.Fittings ?? []) f.Worked = false; Earn(MoneyKind.Upkeep, -UpkeepPerDay - MathF.Round(Cleaning)); Cleaning = 0;
        // Good news travels slowly. Without flights, people forget either way.
        Goodwill += (50 - Goodwill) * 0.03f;
        Today.Goodwill = Goodwill;
        foreach (var p in Waiting.Where(p => p.Until < Day).ToList()) { Tell($"{p.Name} stopped waiting for a {(p.WantsHangar ? "hangar" : "tie-down")}.", 0); Pilots.Remove(p); }
        Books.Add(new DayBook { Day = Day, Goodwill = Goodwill }); if (Books.Count > 60) Books.RemoveAt(0);
        Trips.RemoveAll(t => t.State is TripState.Over);
        int most = 2 + (int)(Goodwill / 16) + Waiting.Count(p => p.Jet);
        for (double n = FieldTuning.ApplicantsPerDay * Goodwill / 50; Waiting.Count() < most && Dice() < n; n--)
        {   // people already in a tie-down ask for a hangar first
            var here = Locals.Where(p => !p.WantsHangar && p.Keen > 0.6f && Ground.Find(p.Home)?.Kind == ThingKind.TieDown).ToList();
            var a = MakePilot(Dice() < 0.65 || here.Count > 3);
            if (!Trial || a.WantsHangar) Tell($"{a.Name} wants to lease a {(a.WantsHangar ? "hangar" : "tie-down")} for ${a.Rent:N0}/day.", 1);
        }
        JetMidnight(); PlanDay(first: false);
    }

    // ---- The clock ----

    public void Step()
    {
        int day = Day; Ticks++;
        if (Day != day) Midnight();
        if (Ticks % 10 == 0) { TellForecast(); StepRequests(); StepJets(); StepBookings(); }
        StepCrafts(); StepPeople(); StepGuests(); StepFuel(); StepComfort(); StepWorks();
    }

    /// <summary>Nothing is moving, nobody is waiting for an answer and nobody is booked soon, so the clock may run very fast.</summary>
    [JsonIgnore] public bool Quiet => !Trips.Exists(t => t.State == TripState.Asking) && Parties.Count == 0
        && !Crafts.Exists(c => c.State is not (CraftState.Parked or CraftState.Away) && !WaitsForMorning(c)) && JetsQuiet && !(NextBooked() < Now + 50);
    double NextBooked() => Trips.Where(t => t.State is TripState.Booked).SelectMany(t => t.Moves).Where(m => !m.Done && !m.Guess && !m.Started).Select(m => m.At).DefaultIfEmpty(double.MaxValue).Min();

    // ---- Leases ----

    [JsonIgnore] public IEnumerable<Thing> FreeHomes => Ground.Things.Where(t => t.Parks && t.Pilot == 0 && !Going(t));

    /// <summary>Null if this pilot can have this place, or why not.</summary>
    public string? CantLease(Pilot p, Thing home)
    {
        if (Going(home)) return "It's being removed."; if (Trial && home.Kind == ThingKind.TieDown) return "Kept for visitors in this trial.";
        if (CantLeaseJet(p, home, out string? jet)) return jet;
        if (home.Pilot != 0) return "Someone else leases it.";
        if (p.WantsHangar && home.Kind != ThingKind.Hangar) return $"{p.Name} wants a hangar.";
        if (Ground.Lacks(home) is { } why) return why;
        if (Trips.Exists(t => t.State is TripState.Booked && t.Spot == home.Id)) return "A visitor is booked there.";
        if (Crafts.Exists(c => c.At == home.Id || c.Dest == home.Id)) return "A visitor is parked there.";
        return Ground.Strips.Exists(s => s.CantUse(p.Type) is null) ? null : Ground.Strips[0].CantUse(p.Type);
    }

    /// <summary>Gives someone from the waiting list a place. They fly their plane in at the next good moment.</summary>
    public string? Lease(Pilot p, Thing home)
    {
        if (CantLease(p, home) is { } why) return why;
        if (home.Kind == ThingKind.JetHangar) p.Bay = FreeBay(home, p.Type); else home.Pilot = p.Id;
        p.Home = home.Id; p.Until = Day + FieldTuning.LeaseDays;
        double from = Minute < FieldTuning.Dawn ? Math.Floor(Now / 1440) * 1440 + FieldTuning.Dawn + 45 : Minute < 16 * 60 ? Now + 60 : Math.Floor(Now / 1440 + 1) * 1440 + FieldTuning.Dawn + 45;
        var t = new Trip { Id = NextId++, Pilot = p.Id, Name = p.Name, Plane = p.Plane, Paint = p.Paint, People = 1, Spot = home.Id, State = TripState.Booked, Asked = Now, MovingIn = true };
        t.Moves.Add(new Slot { Landing = true, At = Round(from) }); Measure(t);
        for (int d = 0; d <= 2 * FieldTuning.OfferWithin && Clashes(t).Count > 0; d += FieldTuning.SlotStep) t.Moves[0].At += FieldTuning.SlotStep;
        Trips.Add(t);
        Tell($"{p.Name} moves in {When(t.Moves[0].At)}, paying ${p.Rent:N0} a day.", 1, home.Center);
        return null;
    }

    public string? CantEvict(Pilot p) => Trial && Ground.Find(p.Home)?.Kind == ThingKind.TieDown ? "This pilot stays for the trial." : Crafts.Exists(c => c.Pilot == p.Id && c.State is not (CraftState.Parked or CraftState.Away)) ? "Their plane is moving just now." : null;
    /// <summary>Ends a lease early, which people hear about.</summary>
    public string? Evict(Pilot p)
    {
        if (CantEvict(p) is { } no) return no;
        Please(FieldTuning.Evicted); Leave(p); return null;
    }

    void Leave(Pilot p)
    {
        if (Ground.Find(p.Home) is { } home) home.Pilot = 0;
        foreach (var t in Trips.Where(t => t.Pilot == p.Id && t.State is TripState.Asking or TripState.Booked).ToList()) if (t.Pilot == p.Id) End(t);
        Crafts.RemoveAll(c => c.Pilot == p.Id && c.State is CraftState.Parked or CraftState.Away && c.Pilot == p.Id);
        Parties.RemoveAll(x => Trips.Find(t => t.Id == x.Trip) is not { State: TripState.Booked });
        Coming.RemoveAll(c => c.pilot == p.Id); Pilots.Remove(p);
    }

    // ---- The office ----

    [JsonIgnore] public Thing Shed => Ground.Things.Find(t => t.Kind == ThingKind.Shed)!;
    public string? Hire(bool on)
    {
        if (on && !Shed.Desk) return "Build a front desk first.";
        Clerk = on; if (!on) AutoLocals = AutoVisitors = false; else AutoLocals = true;
        return null;
    }

    // ---- What comes next ----

    /// <summary>What the airport needs before its next stage.</summary>
    public List<Requirement> NextStage()
    {
        if (Stage >= 2) return AfterExecutive();
        int hangars = Locals.Count(p => Ground.Find(p.Home)?.Kind == ThingKind.Hangar); var best = Ground.Strips.Where(s => s.AllPaved).Select(s => s.Length).DefaultIfEmpty(0).Max();
        return
        [
            new("Goodwill", Goodwill >= FieldTuning.GoalGoodwill, $"{MathF.Floor(Goodwill):F0} / {FieldTuning.GoalGoodwill:F0}"),
            new("Landings and takeoffs", Handled >= FieldTuning.GoalFlights, $"{Math.Min(Handled, FieldTuning.GoalFlights)} / {FieldTuning.GoalFlights}"),
            new("Hangars leased", hangars >= FieldTuning.GoalHangars, $"{hangars} / {FieldTuning.GoalHangars}"),
            new("Front desk clerk", Clerk, $"{(Clerk ? 1 : 0)} / 1"),
            new("Paved runway", best >= FieldTuning.GoalRunway, $"{best * Grounds.Cell:F0} / {FieldTuning.GoalRunway * Grounds.Cell:F0} m"),
        ];
    }
    public bool StageDone;

    // ---- Saving ----

    static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    sealed record Header(string Name, string Code, string Title, int Day, string Mode);
    sealed record File(int Version, Header Career, Aerodrome Field);
    public const int SaveVersion = 5;
    /// <summary>Added to the number of airports that book inside time ranges, a trial. Builds without it refuse them, instead of quietly turning them into ordinary ones.</summary>
    public const int RangeVersions = 2000;
    public string Save() => JsonSerializer.Serialize(new File(SaveVersion + (Ranges ? RangeVersions : 0), new(Name, Code, Title, Day, "Airfield"), this), Json);
    public static bool IsField(string json) { using var d = JsonDocument.Parse(json); return d.RootElement.TryGetProperty("Field", out _); }
    public static Aerodrome Load(string json)
    {
        // The trial of directing planes live keeps its airports in the same folder. Opened here, they would lose that.
        using (var d = JsonDocument.Parse(json)) if (d.RootElement.TryGetProperty("Field", out var field) && field.TryGetProperty("Live", out var live) && live.ValueKind == JsonValueKind.True) throw new InvalidDataException("This airport belongs to the live directing trial. Open it there.");
        var f = JsonSerializer.Deserialize<File>(SaveFile.Renamed(json), Json) ?? throw new InvalidDataException("The save is empty.");
        if (f.Field.Ranges && f.Version > RangeVersions) f = f with { Version = f.Version - RangeVersions };
        if (f.Version > SaveVersion) throw new InvalidDataException("This airport was saved by a newer version of the game.");
        foreach (var t in f.Field.Trips.Where(t => t.State != TripState.Over)) f.Field.Measure(t);      // older saves know less about each flight
        if (f.Version < 2) foreach (var p in f.Field.Pilots.Where(p => !p.Jet)) p.Rent = MathF.Round(p.Rent * (p.WantsHangar ? 2 : 1.4f));       // rents were lower before build 9
        if (f.Version < 3) foreach (var p in f.Field.Pilots) p.Rent = MathF.Round(p.Rent * (p.Plane switch { "bybelcraft-jack-air" => 2.08f, "guzzy-violation" => 1.97f, "waltstream-w560" => 1.58f, _ => p.WantsHangar ? 1 : 1.8f }));       // and tie-down and jet rents before build 10
        if (f.Field.SkyLuck == 0) { f.Field.SkyLuck = f.Field.Luck | 1; f.Field.SkyFrom = f.Field.Day + FieldTuning.FirstWeatherDay - 1; }      // saved before there was weather
        f.Field.ShapeTerminals(); f.Field.Mend(); return f.Field;
    }

    static float Angle(Vector2 v) => MathF.Atan2(v.Y, v.X);
    static double Round(double minute) => Math.Ceiling(minute / FieldTuning.SlotStep) * FieldTuning.SlotStep;
    /// <summary>A time in words: "at 10:25", or "tomorrow at 10:25".</summary>
    public string When(double minute) { int d = (int)(minute / 1440) + 1 - Day; return $"{(d == 0 ? "" : d == 1 ? "tomorrow " : DayName(Day + d) + " ")}at {Planner.Clock(minute % 1440)}"; }
}
