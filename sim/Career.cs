namespace AirportSim;

public enum GameMode { Campaign, Sandbox }

/// <summary>What a sandbox player can switch. A campaign uses the first line's values.</summary>
public sealed record Rules(bool FreeMoney = false, bool Emergencies = true, bool KeenAirlines = false);

/// <summary>A route an airline would like to fly every day.</summary>
/// <param name="OnTimeTarget">Share of flights that must leave on time for the airline to renew.</param>
/// <param name="Expires">Last day it can be accepted.</param>
public sealed record Offer(int Id, string Airline, string City, string Aircraft, int Departs, float Fee, int Days, float OnTimeTarget, int Expires, bool Countered = false)
{
    public Airline Owner => AirportSim.Airline.Get(Airline);
    public AircraftType Type => AircraftType.Get(Aircraft);
    public int Quick => Owner.Turnaround;
    public int Arrives => Departs - (Quick > 0 ? Quick : Type.Turnaround);
}

public enum Counter { MoreMoney, Earlier, Later, LongerContract }

/// <summary>An accepted offer. It flies once a day until it runs out, and renews itself if service was good.</summary>
public sealed class Contract
{
    public required Offer Terms { get; set; }
    public int Number { get; init; }
    public int Stand { get; set; }
    /// <summary>The planned departure. The player may move it up to half an hour from what was agreed.</summary>
    public int Departs { get; set; }
    public int DaysLeft { get; set; }
    /// <summary>The day it was accepted.</summary>
    public int Signed { get; set; }
    /// <summary>The first day it flies: the day it was signed if there was still time, else the next.</summary>
    public int From { get; set; }
    public int Flown { get; set; }
    public int OnTime { get; set; }
    public bool Renew { get; set; } = true;
    public FlightPlan Plan => new(Number, Terms.Airline, Terms.City, Terms.Aircraft, Departs, Stand, Terms.Fee, Terms.Quick, Terms.Id);
}

public enum GrantGoal { TerminalReady, FlightsPlanned, Comforts, StandsWithGates, LocalTrust, LongRunway, FireResponse, AirlineOnTime, SecurityLanes, DesksWithBelts, CleanDay, PassengersInDay, Airlines, Pluto }

/// <summary>A paid goal. Part of the money comes at the start. The list lives in data/grants.json.</summary>
public sealed record Grant(string Id, int Stage, string Name, string Text, GrantGoal Goal, float Target, int Advance, int Reward)
{
    static readonly List<Grant> all = DataFile.Read<Grant>("grants.json");
    public static IReadOnlyList<Grant> All => all;
}

public sealed record DayResult(int Day, float Result, int Flights, int OnTime, int Passengers, int Missed, string Grade);
public sealed record TrustChange(string Airline, float Before, float After, string Why);

/// <summary>What the player is told after a day besides the review itself.</summary>
public sealed class DayReport
{
    public required DayResult Result;
    public List<TrustChange> Trust = [];
    public List<string> News = [];
    public float Interest, Levy, Upkeep;
    /// <summary>In the bank once everything has been paid.</summary>
    public float Money;
}

public sealed record Requirement(string Text, bool Done, string Detail);

/// <summary>
/// One airport over many days: money, airlines, grants and stages. It holds no moving parts.
/// A day is run by <see cref="Simulation"/>, and its result comes back through <see cref="FinishDay"/>.
/// </summary>
public sealed class Career
{
    public string Name { get; init; } = "New airport";
    public string Code { get; init; } = "NEW";
    /// <summary>Id of the chosen <see cref="AirportTitle"/>. Empty keeps the name as typed, as in older saves.</summary>
    public string Title { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public string FullName => AirportTitle.Full(Name, Title);
    public bool JetLanded { get; set; }
    public GameMode Mode { get; init; }
    public Rules Rules { get; init; } = new();
    public int Seed { get; init; } = 1;
    public int Stage { get; set; } = 1;
    public int Day { get; set; } = 1;
    /// <summary>All money ever received minus everything spent on running the airport. What was built is taken off in <see cref="Money"/>.</summary>
    public float Funds { get; set; }
    public float Loan { get; set; }
    public int FlightsHandled { get; set; }
    public int NextId { get; set; } = 1;
    public int DaysInRed { get; set; }
    public bool Rescued { get; set; }
    public int LevyDays { get; set; }
    public bool Bankrupt { get; set; }
    public Dictionary<string, float> Trust { get; init; } = [];
    public HashSet<string> Flown { get; init; } = [];
    public List<Offer> Offers { get; init; } = [];
    public List<Contract> Contracts { get; init; } = [];
    public List<string> ActiveGrants { get; init; } = [];
    public List<string> DoneGrants { get; init; } = [];
    public List<DayResult> History { get; init; } = [];
    /// <summary>What today has already added to <see cref="Funds"/> and <see cref="FlightsHandled"/>.</summary>
    public float PaidToday { get; set; }
    public int HandledToday { get; set; }
    /// <summary>The airport as ordered, which is what gets paid for.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Layout Layout { get; set; } = new();
    /// <summary>What actually stands, when some of what was ordered hasn't been built yet. Goals and inspectors look at this.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Layout? Built { get; set; }
    Layout Site => Built ?? Layout;

    public const int MaxGrants = 3;
    static readonly string[] Cities = ["Port Merrow", "Alder Falls", "Lake Tamsin", "Dry Creek", "Sandoval Bay", "Mount Verity", "Quill Harbor", "Tessaly Springs"];

    // ---- Starting ----

    public static Career New(string name, string code, GameMode mode, Rules? rules = null, int stage = 1, int seed = 1, string? title = null)
    {
        var c = new Career { Name = name.Trim(), Code = code.Trim().ToUpperInvariant(), Title = title ?? (AirportTitle.IsTyped(name) ? "" : AirportTitle.Starting(stage)), Mode = mode, Rules = rules ?? new(), Seed = seed, Stage = stage };
        c.Layout = stage == 1 ? Presets.Office() : Presets.SmallTerminal();
        c.Funds = c.Layout.TotalCost() + (stage == 1 ? CareerTuning.StartingMoney : CareerTuning.StartingMoneyRegional);
        foreach (var a in Airline.All.Values) c.Trust[a.Id] = c.Rules.KeenAirlines ? MathF.Max(70, a.Trust) : a.Trust;
        if (stage > 1 && !c.Rules.KeenAirlines) foreach (var a in Airline.All.Values) c.Trust[a.Id] += 10;
        c.NewOffers();
        return c;
    }

    public bool Unlocked(AirportTitle t) => Unlocked(t, Stage, JetLanded);
    /// <summary>Customs doesn't exist yet, so nothing unlocks what needs it.</summary>
    public static bool Unlocked(AirportTitle t, int stage, bool jetLanded = false) => t.Unlock switch
    {
        TitleUnlock.Always => true, TitleUnlock.PrivateJet => jetLanded, TitleUnlock.Airlines => stage >= 2, _ => false,
    };

    /// <summary>Null if fine, or what is wrong with it.</summary>
    public static string? CheckName(string name, string code)
    {
        if (name.Trim().Length is < 2 or > 40) return "Give the airport a name of 2 to 40 letters.";
        if (code.Trim().Length != 3 || !code.Trim().All(char.IsAsciiLetter)) return "The code needs exactly three letters.";
        return null;
    }

    /// <summary>A code made from the name: initials of three words, else its first consonants.</summary>
    public static string SuggestCode(string name)
    {
        var words = name.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => new string([.. w.Where(char.IsAsciiLetter)])).Where(w => w.Length > 0).ToList();
        if (words.Count >= 3) return string.Concat(words.Take(3).Select(w => w[0]));
        string all = string.Concat(words); if (all.Length < 3) return all;
        string rest = new([.. all[1..].Where(c => !"AEIOU".Contains(c))]);
        return (all[0] + rest + all[1..])[..3];
    }

    // ---- Money ----

    public float Money => Rules.FreeMoney ? 9_999_999 : Funds - Layout.TotalCost();
    public float LoanLimit => Stage == 1 ? 30_000 : 90_000;
    public string? Borrow(float amount)
    {
        if (Loan + amount > LoanLimit) return $"The bank lends an airport this size up to ${LoanLimit:N0}.";
        Loan += amount; Funds += amount; return null;
    }
    public string? Repay(float amount)
    {
        amount = MathF.Min(amount, Loan);
        if (amount <= 0) return "There is nothing to repay.";
        if (amount > Money) return "You don't have that much.";
        Loan -= amount; Funds -= amount; return null;
    }

    // ---- Airlines ----

    /// <summary>Average trust of the airlines that have flown here, which other airlines listen to.</summary>
    public float Reputation => Flown.Count == 0 ? 40 : Flown.Average(a => Trust[a]);
    public List<FlightPlan> Plan() => [.. Contracts.Where(c => c.From <= Day).OrderBy(c => c.Departs).Select(c => c.Plan)];
    public int DaySeed => Seed * 1009 + Day;

    static bool Overlaps(int arriveA, int departA, int arriveB, int departB) => arriveA < departB + 5 && arriveB < departA + 5;

    bool StandFree(int stand, int arrives, int departs, Contract? except = null) =>
        !Contracts.Exists(c => c != except && c.Stand == stand && Overlaps(arrives, departs, c.Plan.Arrives, c.Departs));

    /// <summary>The first built stand with a gate that is free at the right time, else any free one, or -1.</summary>
    public int FreeStand(Offer o)
    {
        var free = Enumerable.Range(0, Site.Stands).Where(s => StandFree(s, o.Arrives, o.Departs)).ToList();
        return free.Count == 0 ? -1 : free.OrderBy(s => Site.Objects.Exists(g => g.Kind == Kind.Gate && g.Stand == s) ? 0 : 1).First();
    }

    /// <summary>Null if the offer can be accepted now, or the reason it can't.</summary>
    public string? CantAccept(Offer o)
    {
        if (o.Type.LongRunway && !Site.LongRunway) return $"The {o.Type.Name} needs a longer runway.";
        if (Site.FireCover < o.Type.FireRating) return $"The {o.Type.Name} needs a fire station with {(o.Type.FireRating == 1 ? "a truck" : o.Type.FireRating + " trucks")}.";
        if (FreeStand(o) < 0) return $"No stand is free from {Planner.Clock(o.Arrives)} to {Planner.Clock(o.Departs)}.";
        return null;
    }

    /// <param name="today">The running day. The flight joins it if there is still time, else it starts tomorrow.</param>
    public string? Accept(Offer o, Simulation? today = null)
    {
        if (CantAccept(o) is { } why) return why;
        int stand = FreeStand(o), number = 100 + (o.Id * 37 + Seed * 13) % 800;
        while (Contracts.Exists(c => c.Number == number && c.Terms.Airline == o.Airline)) number++;
        var c = new Contract { Terms = o, Number = number, Stand = stand, Departs = o.Departs, DaysLeft = o.Days, Signed = Day, From = Day };
        Contracts.Add(c); Offers.Remove(o);
        if (today is not null) JoinToday(c, today);
        return null;
    }

    void JoinToday(Contract c, Simulation today)
    {
        if (today.CantJoin(c.Plan) is null) { c.From = Math.Min(c.From, Day); today.Join(c.Plan); }
        else if (c.Flown == 0 && FlightToday(c, today) is null) c.From = Day + 1;
    }

    static Flight? FlightToday(Contract c, Simulation today) => Array.Find(today.Flights, f => !f.Dropped && f.Plan.Contract == c.Terms.Id);

    /// <summary>Brings a changed time or stand into the running day, if nothing has happened for that flight yet. Otherwise it counts from tomorrow.</summary>
    public bool ReplanToday(Contract c, Simulation today)
    {
        if (FlightToday(c, today) is not { } f) { JoinToday(c, today); return c.From <= Day; }
        if (f.Plan == c.Plan) return true;
        if (!today.CanDrop(f)) return false;
        var was = f.Plan;
        today.Drop(f);
        if (today.CantJoin(c.Plan) is null) { today.Join(c.Plan); return true; }
        today.Join(was); return false;
    }

    /// <summary>
    /// Asks for one change. The airline says yes or keeps its first offer. Each offer can be countered once.
    /// Asking for money is a gamble: a refusal can end the talks.
    /// </summary>
    public (bool agreed, string answer) CounterOffer(Offer o, Counter ask)
    {
        var a = o.Owner;
        if (o.Countered) return (false, $"{a.Name} has already answered once.");
        float hard = ask == Counter.MoreMoney ? 0.35f : 0.1f;
        double chance = Math.Clamp(0.35 + Trust[a.Id] / 130.0 + (a.Patience - 1) * 0.4 - hard, 0.05, 0.95);
        var rng = new Random(DaySeed * 31 + o.Id * 7 + (int)ask); bool yes = rng.NextDouble() < chance;
        var next = o with { Countered = true };
        if (yes) next = ask switch
        {
            Counter.MoreMoney => next with { Fee = Round(o.Fee + (o.Fee * o.Type.Seats + o.Type.LandingFee + o.Type.FuelProfit) * CareerTuning.HaggleShare / o.Type.Seats) },
            Counter.Earlier => next with { Departs = Math.Max(CareerTuning.FirstDeparture, o.Departs - 60) },
            Counter.Later => next with { Departs = Math.Min(CareerTuning.LastDeparture, o.Departs + 60) },
            _ => next with { Days = o.Days * 2 },
        };
        int i = Offers.FindIndex(x => x.Id == o.Id);
        if (!yes && ask == Counter.MoreMoney && rng.NextDouble() < CareerTuning.WalkAwayChance)
        {
            if (i >= 0) Offers.RemoveAt(i);
            return (false, $"{a.Name} said no and took the flight elsewhere.");
        }
        if (i >= 0) Offers[i] = next;
        return (yes, yes ? $"{a.Name} agreed." : $"{a.Name} said no. The first offer still stands.");
    }

    static float Round(float v) => MathF.Round(v * 2) / 2;

    public string? Move(Contract c, int minutes)
    {
        int t = c.Departs + minutes, off = t - c.Terms.Departs;
        if (Math.Abs(off) > CareerTuning.MaxShift) return $"{c.Terms.Owner.Name} agreed to {Planner.Clock(c.Terms.Departs)}, give or take {CareerTuning.MaxShift} minutes.";
        if (!StandFree(c.Stand, t - c.Plan.Turnaround, t, c)) return $"Stand {c.Stand + 1} is taken then.";
        c.Departs = t; return null;
    }

    public string? UseStand(Contract c, int stand)
    {
        if (stand >= Layout.Stands) return "That stand hasn't been built.";
        if (StandFree(stand, c.Plan.Arrives, c.Departs, c)) { c.Stand = stand; return null; }
        // Swap with a single flight in the way, if it fits here.
        var other = Contracts.Where(o => o != c && o.Stand == stand && Overlaps(c.Plan.Arrives, c.Departs, o.Plan.Arrives, o.Departs)).ToList();
        if (other.Count != 1) return $"Stand {stand + 1} is taken then.";
        int mine = c.Stand;
        c.Stand = stand; other[0].Stand = mine;
        if (StandFree(stand, c.Plan.Arrives, c.Departs, c) && StandFree(mine, other[0].Plan.Arrives, other[0].Departs, other[0])) return null;
        c.Stand = mine; other[0].Stand = stand;
        return $"Stand {stand + 1} is taken then.";
    }

    /// <summary>Signed today and nothing has happened for it yet, so the player can still change their mind.</summary>
    public bool CanHandBack(Contract c, Simulation? today = null) => c.Signed == Day && c.Flown == 0
        && (today is null || c.From > Day || FlightToday(c, today) is not { } f || today.CanDrop(f));

    /// <summary>Ends a contract early, which the airline remembers, or hands back one signed this morning.</summary>
    public void Cancel(Contract c, Simulation? today = null)
    {
        bool free = CanHandBack(c, today);
        Contracts.Remove(c);
        if (today is not null && FlightToday(c, today) is { } f) today.Drop(f);
        if (free) { Offers.Add(c.Terms); return; }
        ChangeTrust(c.Terms.Airline, -CareerTuning.CancelTrust / c.Terms.Owner.Patience);
    }

    void ChangeTrust(string airline, float by) => Trust[airline] = Math.Clamp(Trust[airline] + by, 0, 100);

    void NewOffers()
    {
        Offers.RemoveAll(o => o.Expires < Day);
        var rng = new Random(DaySeed * 17 + 5);
        int want = Stage == 1 ? CareerTuning.OffersPerDay : CareerTuning.OffersPerDayRegional;
        if (Day == 1) want += 2;
        for (int n = 0; n < want && Offers.Count < CareerTuning.MaxOffers; n++)
        {
            var from = Airline.All.Values.Where(a => a.Stage <= Stage && (Trust[a.Id] >= CareerTuning.StopsCalling || a.Kind == AirlineKind.Private) && Reputation >= a.MinReputation).ToList();
            if (from.Count == 0) return;
            // Trusting airlines call more often. Local pilots call less once airlines do.
            float Weight(Airline a) => (10 + Trust[a.Id]) * (a.Kind == AirlineKind.Private && Stage > 1 ? 0.25f : 1);
            float pick = (float)rng.NextDouble() * from.Sum(Weight);
            var airline = from[^1];
            foreach (var a in from) if ((pick -= Weight(a)) <= 0) { airline = a; break; }
            var types = airline.Aircraft.Where(t => Stage > 1 || !AircraftType.Get(t).LongRunway).ToList();
            string type = types[rng.Next(types.Count)];
            float fee = Round(airline.Fee * (0.9f + 0.2f * (float)rng.NextDouble()) * (1 + (Trust[airline.Id] - 50) / 400));
            var o = new Offer(NextId++, airline.Id, Cities[rng.Next(Cities.Length)], type, 0, fee, airline.Days + rng.Next(3), airline.Patience > 1.2f ? 0.5f : airline.Patience < 0.9f ? 0.75f : 0.65f, Day + 1 + rng.Next(2));
            // Airlines look at the timetable first, and prefer mornings and late afternoons.
            Offer best = o; float bestScore = float.MinValue;
            for (int k = 0; k < 8; k++)
            {
                double u = rng.NextDouble();
                int t = u < 0.4 ? 7 * 60 + 30 + rng.Next(30) * 5 : u < 0.7 ? 15 * 60 + rng.Next(42) * 5 : 9 * 60 + rng.Next(96) * 5;
                var tryIt = o with { Departs = Math.Clamp(t, CareerTuning.FirstDeparture, CareerTuning.LastDeparture) };
                float score = (FreeStand(tryIt) >= 0 ? 4 : 0) - Contracts.Count(c => Math.Abs(c.Departs - tryIt.Departs) < 5) * 2
                    - Offers.Count(x => Math.Abs(x.Departs - tryIt.Departs) < 30) + (float)rng.NextDouble();
                if (score > bestScore) { bestScore = score; best = tryIt; }
            }
            Offers.Add(best);
        }
    }

    // ---- Grants ----

    public IEnumerable<Grant> OpenGrants => Mode == GameMode.Sandbox ? [] : Grant.All.Where(g => g.Stage <= Stage && !ActiveGrants.Contains(g.Id) && !DoneGrants.Contains(g.Id));
    public string? TakeGrant(Grant g)
    {
        if (ActiveGrants.Count >= MaxGrants) return $"You can work on {MaxGrants} grants at once.";
        ActiveGrants.Add(g.Id); Funds += g.Advance;
        return null;
    }
    public string? DropGrant(Grant g)
    {
        if (g.Advance > Money) return $"You would have to pay back the ${g.Advance:N0} advance.";
        ActiveGrants.Remove(g.Id); Funds -= g.Advance;
        return null;
    }

    /// <summary>How far along a grant is, and how far it has to go.</summary>
    public float Progress(Grant g, Review? today = null, Simulation? sim = null)
    {
        int Count(Kind k) => Site.Objects.Count(o => o.Kind == k && o.Open);
        return g.Goal switch
        {
            GrantGoal.FlightsPlanned => Contracts.Count,
            GrantGoal.TerminalReady => TerminalIssues().Count == 0 ? 1 : 0,
            GrantGoal.Comforts => (Count(Kind.Toilet) > 0 ? 1 : 0) + (Count(Kind.Food) > 0 ? 1 : 0) + (Count(Kind.Seats) >= 2 ? 1 : 0),
            GrantGoal.StandsWithGates => Enumerable.Range(0, Site.Stands).Count(s => Site.Objects.Exists(o => o.Kind == Kind.Gate && o.Stand == s)),
            GrantGoal.LocalTrust => MathF.Floor(Trust["local-pilots"]),
            GrantGoal.LongRunway => Site.LongRunway ? 1 : 0,
            GrantGoal.FireResponse => FireReady ? 1 : 0,
            GrantGoal.AirlineOnTime => sim?.Flights.Count(f => !f.Plan.Private && f.OnTime) ?? 0,
            GrantGoal.SecurityLanes => Count(Kind.Security),
            GrantGoal.DesksWithBelts => Site.Objects.Exists(o => o.Kind == Kind.CheckIn) ? new SiteMap(Site) is var m ? Site.Objects.Count(o => o.Kind == Kind.CheckIn && o.Open && m.BeltFor(o) >= 0) : 0 : 0,
            GrantGoal.CleanDay => sim is not null && today is { MissedOurFault: 0 } ? sim.Flights.Count(f => !f.Plan.Private) : 0,
            GrantGoal.PassengersInDay => today?.Boarded ?? 0,
            GrantGoal.Airlines => Contracts.Where(c => c.Terms.Owner.Kind != AirlineKind.Private).Select(c => c.Terms.Airline).Distinct().Count(),
            _ => Contracts.Exists(c => c.Terms.Airline == "pluto-airways") ? 1 : 0,
        };
    }

    static bool IsBuilding(Grant g) => g.Goal is GrantGoal.TerminalReady or GrantGoal.Comforts or GrantGoal.StandsWithGates or GrantGoal.LongRunway or GrantGoal.FireResponse or GrantGoal.SecurityLanes or GrantGoal.DesksWithBelts;

    /// <summary>
    /// Pays out every active grant whose goal has been met. Whoever then sells what a grant paid for gives the money
    /// back at midnight, so building something, collecting and undoing it is not a way to make money.
    /// </summary>
    List<Grant> CollectGrants(Review today, Simulation sim, bool midnight)
    {
        var done = Grant.All.Where(g => ActiveGrants.Contains(g.Id) && (midnight || g.Goal != GrantGoal.CleanDay) && Progress(g, today, sim) >= g.Target).ToList();
        foreach (var g in done) { ActiveGrants.Remove(g.Id); DoneGrants.Add(g.Id); Funds += g.Reward; }
        return done;
    }

    /// <summary>Takes back grants for things that were built, paid for and then sold. Closing something for a while is fine.</summary>
    List<Grant> ReclaimGrants()
    {
        var real = Built; Built = Site.Copy();
        foreach (var o in Built.Objects) o.Open = true;
        var gone = Grant.All.Where(g => DoneGrants.Contains(g.Id) && IsBuilding(g) && Progress(g) < g.Target).ToList();
        Built = real;
        foreach (var g in gone) { DoneGrants.Remove(g.Id); Funds -= g.Advance + g.Reward; }
        return gone;
    }

    // ---- Stages ----

    public bool FireReady => Site.FireStation is { } s && Site.FireTrucks > 0 && FireRoute.ResponseMinutes(s, Site.LongRunway) <= Tuning.FireResponseMinutes;
    public string StageName => Stage == 1 ? "Private airfield" : "Regional airport";

    /// <summary>What the airport needs before it can welcome airlines. Empty at the last stage that exists.</summary>
    public List<Requirement> NextStage()
    {
        if (Stage != 1) return [];
        float local = Trust["local-pilots"];
        var issues = TerminalIssues();
        return
        [
            new("The local pilots speak well of you", local >= CareerTuning.TrustForRegional, $"Trust {local:F0} of {CareerTuning.TrustForRegional:F0}"),
            new("Enough experience", FlightsHandled >= CareerTuning.FlightsForRegional, $"{Math.Min(FlightsHandled, CareerTuning.FlightsForRegional)} of {CareerTuning.FlightsForRegional} flights handled"),
            new("A runway long enough for airliners", Site.LongRunway, $"${Catalog.LongRunwayCost:N0}"),
            new("Fire trucks can reach the runway in time", FireReady, Site.FireStation is { } s ? $"{FireRoute.ResponseMinutes(s, Site.LongRunway):F1} minutes, and {Tuning.FireResponseMinutes:F0} is the most allowed" : "No fire station yet"),
            new("A terminal with check-in, security and baggage claim", issues.Count == 0, issues.Count == 0 ? "Ready" : string.Join(" ", issues.Select(i => i.Text).Distinct().Take(5))),
            new("The inspection fee", Money >= CareerTuning.InspectionFee, $"${CareerTuning.InspectionFee:N0}"),
        ];
    }

    /// <summary>Something to aim for at the last stage that exists. Nothing depends on these yet.</summary>
    public List<Requirement> Ambitions()
    {
        if (Stage == 1) return [];
        int most = History.Count == 0 ? 0 : History.Max(d => d.Passengers), busy = History.Where(d => d.Grade == "A" && d.Passengers >= CareerTuning.AimBusyPassengers).Select(d => d.Flights).DefaultIfEmpty(0).Max();
        return
        [
            new("Win over Pluto Airways", Contracts.Exists(c => c.Terms.Airline == "pluto-airways"), Contracts.Exists(c => c.Terms.Airline == "pluto-airways") ? "Under contract" : Reputation >= Airline.Get("pluto-airways").MinReputation ? "It may call any day" : $"It calls once your reputation is {Airline.Get("pluto-airways").MinReputation:F0}. Yours is {Reputation:F0}"),
            new("Be known for good service", Reputation >= CareerTuning.AimReputation, $"Reputation {Reputation:F0} of {CareerTuning.AimReputation:F0}"),
            new("Fill the terminal", most >= CareerTuning.AimPassengers, $"{most:N0} of {CareerTuning.AimPassengers:N0} passengers in your best day"),
            new("Run a busy day well", busy >= CareerTuning.AimFlights, $"{busy} of {CareerTuning.AimFlights} flights in your best grade A day with {CareerTuning.AimBusyPassengers:N0} passengers or more"),
        ];
    }

    /// <summary>What the building still lacks before airline passengers can use it.</summary>
    List<Issue> TerminalIssues()
    {   // One gate that works for airlines is enough. The others may stay private.
        var map = new SiteMap(Site);
        return Site.Objects.Where(o => o.Kind == Kind.Gate && o.Open).Select(o => o.Stand).DefaultIfEmpty(0)
            .Select(s => map.Check([s], []).Where(i => i.Blocks).ToList()).MinBy(i => i.Count)!;
    }

    public string? Advance()
    {
        var need = NextStage();
        if (need.Count == 0) return "This version has no stage after regional yet.";
        if (need.Find(r => !r.Done) is { } missing) return $"Not yet: {missing.Text.ToLowerInvariant()}. {missing.Detail}.";
        Funds -= CareerTuning.InspectionFee; Stage = 2;
        NewOffers();
        // The first two airlines call at once, so there is something to say yes to.
        foreach (string id in new[] { "buddy-air", "maggie-air" })
            if (!Offers.Exists(o => o.Airline == id))
                Offers.Add(new Offer(NextId++, id, id == "buddy-air" ? "Dry Creek" : "Alder Falls", "dixair-27", id == "buddy-air" ? 9 * 60 : 16 * 60, Airline.Get(id).Fee, Airline.Get(id).Days, 0.5f, Day + 3));
        return null;
    }

    // ---- The end of a day ----

    public bool EmergenciesToday => Rules.Emergencies && Stage > 1;
    /// <summary>Just today's flights, without the empty hours. For tests and balancing.</summary>
    public Simulation StartDay() => new(Layout, Plan(), DaySeed, EmergenciesToday);
    /// <summary>A day that runs until midnight, whatever happens in it.</summary>
    public Simulation StartWholeDay(int from = 0) => new(Site, Plan(), DaySeed, EmergenciesToday, from, wholeDay: true);

    /// <summary>
    /// Puts everything earned and spent since last time into the bank, and pays for grants as soon as they are done.
    /// Call it as often as you like. Returns the grants that were finished.
    /// </summary>
    public List<Grant> Settle(Simulation sim) => Settle(sim, false);

    List<Grant> Settle(Simulation sim, bool midnight)
    {
        var r = sim.Totals(); int handled = sim.Flights.Count(f => f.PushedAt >= 0);
        Funds += r.Result - PaidToday; PaidToday = r.Result;
        FlightsHandled += handled - HandledToday; HandledToday = handled;
        return CollectGrants(r, sim, midnight);
    }

    /// <summary>Forgets a day that can't be carried on, along with what it earned.</summary>
    public void LoseToday() { Funds -= PaidToday; FlightsHandled -= HandledToday; PaidToday = 0; HandledToday = 0; }

    public DayReport FinishDay(Simulation sim)
    {
        var r = sim.MakeReview();
        if (Built is null) Layout = sim.Layout.Copy();
        var report = new DayReport { Result = new(Day, r.Result, r.Flights, r.OnTime, r.Boarded, r.Missed, r.Grade) };
        var grants = Settle(sim, true); PaidToday = 0; HandledToday = 0;
        History.Add(report.Result);

        foreach (var g in sim.Flights.Where(f => !f.Dropped).GroupBy(f => f.Plan.Airline))
        {
            var a = Airline.Get(g.Key); float before = Trust[a.Id], change = 0; int late = 0, missed = 0, bags = 0;
            foreach (var f in g)
            {
                int left = sim.Misses.Count(m => m.flight == f.Index && m.ourFault);
                missed += left; bags += f.BagsLost;
                if (f.OnTime) change += a.Kind == AirlineKind.Private ? CareerTuning.OnTimeTrust * 0.6f : CareerTuning.OnTimeTrust;
                else { late++; change -= MathF.Min(CareerTuning.LateTrustMost, 0.6f + (float)f.MinutesLate * CareerTuning.LateTrustPerMinute) / a.Patience; }
                change -= MathF.Min(6, left / (float)Math.Max(1, f.Expected) * CareerTuning.MissedTrust) / a.Patience + MathF.Min(3, f.BagsLost * 0.1f) / a.Patience;
                if (sim.Emergency is { Hurt: true } fire && fire.Flight == f.Index) change -= CareerTuning.HurtTrust;
                if (Contracts.Find(c => c.Terms.Id == f.Plan.Contract) is { } c) { c.Flown++; if (f.OnTime) c.OnTime++; }
            }
            if (Flown.Add(a.Id) && Flown.Count > 1) report.News.Add($"{a.Name} flew here for the first time. Your reputation is the average of everyone who flies here, so a newcomer's trust of {Trust[a.Id]:F0} counts too.");
            // Gaining trust gets harder near the top.
            if (change > 0) change *= 1.3f - before / 100;
            ChangeTrust(a.Id, Math.Clamp(change, -12, 8));
            var why = new List<string>();
            if (late > 0) why.Add($"{late} late"); if (missed > 0) why.Add($"{missed} passenger{(missed == 1 ? "" : "s")} left behind"); if (bags > 0) why.Add($"{bags} bag{(bags == 1 ? "" : "s")} lost");
            report.Trust.Add(new(a.Id, before, Trust[a.Id], why.Count == 0 ? "everything left on time" : string.Join(", ", why)));
        }

        if (!JetLanded && sim.Flights.Any(f => f.Plan.Type.Jet && f.Phase > FlightPhase.Landing))
        {
            JetLanded = true;
            foreach (var t in AirportTitle.All.Where(t => t.Unlock == TitleUnlock.PrivateJet)) report.News.Add($"Your first private jet landed. You can now call the airport {AirportTitle.Full(Name, t.Id)}. Change the title in Airport.");
        }

        var ended = new List<(string Name, string City)>();
        foreach (var c in Contracts.ToList())
        {
            if (c.From > Day || --c.DaysLeft > 0) continue;
            string who = $"{c.Terms.Owner.Name} to {c.Terms.City}";
            float share = c.Flown == 0 ? 1 : c.OnTime / (float)c.Flown;
            if (share < c.Terms.OnTimeTarget) { report.News.Add($"{who} did not renew. {share:P0} of its flights left on time, and it wanted {c.Terms.OnTimeTarget:P0}."); Contracts.Remove(c); }
            else if (!c.Renew) { ended.Add((c.Terms.Owner.Name, c.Terms.City)); Contracts.Remove(c); }
            else
            {
                c.Terms = c.Terms with { Fee = Round(c.Terms.Fee * 1.03f) }; c.DaysLeft = c.Terms.Days; c.Flown = c.OnTime = 0;
                ChangeTrust(c.Terms.Airline, 1);
                report.News.Add($"{who} renewed for {c.Terms.Days} days.");
            }
        }

        foreach (var e in ended.GroupBy(e => e.Name)) report.News.Add($"{e.Key}: {(e.Count() == 1 ? "contract" : "contracts")} finished to {string.Join(", ", e.Select(x => x.City))}.");
        foreach (var g in grants) report.News.Add($"Grant finished: {g.Name}. You received ${g.Reward:N0}.");
        foreach (var g in ReclaimGrants()) report.News.Add($"What the grant \"{g.Name}\" paid for is gone, so you paid back ${g.Advance + g.Reward:N0}. You can take it again.");
        report.Upkeep = Layout.TotalCost() * CareerTuning.UpkeepShare; Funds -= report.Upkeep;
        if (Loan > 0) { report.Interest = Loan * CareerTuning.LoanInterest; Funds -= report.Interest; }
        if (LevyDays > 0)
        {
            LevyDays--; report.Levy = MathF.Max(0, r.Result * CareerTuning.RescueLevy); Funds -= report.Levy;
        }
        if (!Rules.FreeMoney) CheckDebt(report);
        report.Money = Money;
        Day++;
        NewOffers();
        return report;
    }

    void CheckDebt(DayReport report)
    {
        if (Money >= 0) { DaysInRed = 0; return; }
        DaysInRed++;
        if (DaysInRed < CareerTuning.DaysBeforeRescue)
        {
            report.News.Add($"The airport is ${-Money:N0} in debt. " + (Loan < LoanLimit ? "A bank loan would cover it." : "Close or sell something you can do without.")
                + $" {CareerTuning.DaysBeforeRescue - DaysInRed} more {(CareerTuning.DaysBeforeRescue - DaysInRed == 1 ? "day" : "days")} like this and the city steps in.");
            return;
        }
        if (Rescued) { Bankrupt = true; report.News.Add("The airport is bankrupt. The city won't step in twice."); return; }
        Rescued = true; DaysInRed = 0; LevyDays = CareerTuning.LevyDays;
        Funds += -Money + CareerTuning.RescueMoney;
        report.News.Add($"The city paid your debts and added ${CareerTuning.RescueMoney:N0}. In return it takes {CareerTuning.RescueLevy:P0} of any profit for {CareerTuning.LevyDays} days. It will only do this once.");
    }
}

/// <summary>Numbers for the campaign. All are first guesses, tuned with the automatic player in tools/SimRunner.</summary>
public static class CareerTuning
{
    public const float StartingMoney = 25_000, StartingMoneyRegional = 60_000;
    public const int FirstDeparture = 7 * 60, LastDeparture = 20 * 60, MaxShift = 30;
    public const int OffersPerDay = 3, OffersPerDayRegional = 4, MaxOffers = 9;
    public const float TrustForRegional = 55, InspectionFee = 5_000;
    public const int FlightsForRegional = 20;
    public const float OnTimeTrust = 1.3f, LateTrustPerMinute = 0.08f, LateTrustMost = 5, MissedTrust = 25, CancelTrust = 5, HurtTrust = 12;
    public const float LoanInterest = 0.02f, UpkeepShare = 0.025f;   // a day
    public const float HaggleShare = 0.1f, WalkAwayChance = 0.4f, StopsCalling = 15;
    public const float AimReputation = 75; public const int AimPassengers = 3000, AimBusyPassengers = 1000, AimFlights = 25;
    public const int DaysBeforeRescue = 3, LevyDays = 10;
    public const float RescueMoney = 10_000, RescueLevy = 0.3f;
}
