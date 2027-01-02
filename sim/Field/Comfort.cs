using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>The comfort levels. What each one needs is in data/terminal.json. A level counts once everything up to it is there.</summary>
/// <param name="Spend">What one visiting guest spends in the terminal at each level.</param>
public sealed record ComfortPlan(List<string> Levels, List<float> Spend)
{
    static readonly ComfortPlan plan = DataFile.Read<ComfortPlan>("comfort.json")[0];
    public static ComfortPlan Now => plan;
    public static int Top => plan.Levels.Count - 1;
}

public sealed partial class Aerodrome
{
    /// <summary>Until when guests remember that there weren't enough seats.</summary>
    public double CrowdedUntil;
    /// <summary>For how many minutes guests have had to stand.</summary>
    public float Standing;

    [JsonIgnore] public Thing? Terminal => Ground.Things.Find(t => t.Kind == ThingKind.Terminal);
    /// <summary>What the terminal is good for as it stands now. It is worked out again when something on the ground or inside changes.</summary>
    [JsonIgnore] public HallReport? Report
    {
        get
        {
            if (Terminal is not { Hall: { } h } t) return null; if (report is null || reportOf != h || reportAt != GroundVersion) (report, reportOf, reportAt) = (HallMap.Judge(h, Ground, t.Id), h, GroundVersion);
            return report;
        }
    }
    HallReport? report; Hall? reportOf; int reportAt;
    [JsonIgnore] public bool TerminalOpen => Report is { Usable: true };
    [JsonIgnore] public int Seats => Report?.Seats ?? 0;
    [JsonIgnore] public int InLounge => Parties.Where(p => p.State == PartyState.Lounge).Sum(p => p.Size);
    [JsonIgnore] public bool Crowded => Now < CrowdedUntil;

    /// <summary>What the rooms are good for, from 0 to 4, before crowding.</summary>
    [JsonIgnore] public int BuiltComfort => TerminalOpen ? Report!.Level : 0;
    /// <summary>What guests find today. Too few seats pull it down by one.</summary>
    [JsonIgnore] public int Comfort => Math.Max(0, BuiltComfort - (Crowded ? 1 : 0));
    public static string LevelName(int level) => ComfortPlan.Now.Levels[Math.Clamp(level, 0, ComfortPlan.Top)];

    /// <summary>What is still missing or closed for this level, counting all levels below it.</summary>
    public List<HallNeed> MissingFor(int level) => [.. (Report?.Needs ?? []).Where(n => n.Level <= level && !n.Done)];

    /// <summary>The first thing a guest who expects this level would miss, in their words, or null.</summary>
    public string? Misses(int level)
    {
        if (level <= 0) return null;
        if (!TerminalOpen) return "nowhere to wait but a shed";
        if (MissingFor(level).FirstOrDefault() is { } n) return n.Missing;
        return Comfort < level ? "nowhere left to sit" : null;
    }

    // ---- Changing the terminal ----

    /// <summary>The job that builds or changes the terminal, if there is one.</summary>
    [JsonIgnore] public Work? HallJob => Jobs.Find(j => j.Kind is JobKind.Build or JobKind.Hall && j.Thing!.Kind == ThingKind.Terminal);

    /// <summary>A terminal plan that was drawn but never ordered, so that it is still there after a break. It changes nothing by itself.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Hall? Sketch;

    /// <summary>The terminal as it would stand after this plan. For a new one, a building that isn't there yet.</summary>
    public Thing Planned(Hall plan) => (Terminal is { } t ? t.With(plan) : new Thing { Kind = ThingKind.Terminal, Hall = plan }).Settled();
    /// <summary>What a plan would be good for, counting roads that are ordered but not built yet.</summary>
    public HallReport Judge(Hall plan) => HallMap.Judge(AsStaffed(plan), Ground, Terminal?.Id ?? 0, Ground.JoinedRoads(OrderedRoads()));
    /// <summary>What a terminal would be good for in some other place.</summary>
    public HallReport JudgeAt(Thing t) => HallMap.Judge(t.Hall!, Ground, t.Id, Ground.JoinedRoads(OrderedRoads()));
    /// <summary>The same plan, with everything closed that is closed in the terminal now.</summary>
    Hall AsStaffed(Hall plan)
    {
        if (Terminal?.Hall is not { } now) return plan; Hall? made = null;
        for (int i = 0; i < plan.Fittings.Count; i++) { var f = plan.Fittings[i]; if (f.Def.Wage > 0 && now.Fittings.Find(o => o.Id == f.Id && o.Kind == f.Kind) is { } was && was.Shut != f.Shut) (made ??= plan.Copy()).Fittings[i].Shut = was.Shut; }
        return made ?? plan;
    }
    IEnumerable<int> OrderedRoads() => Jobs.Where(j => j.Kind == JobKind.Surface && j.To == Cover.Road).SelectMany(j => j.Tiles);

    public string? CantBuild(Hall plan)
    {
        if (plan.Empty) return "Draw the building first."; if (HallJob is not null) return "Work is already ordered.";
        if (Terminal is { } t) { if (Jobs.Exists(j => j.Thing?.Id == t.Id)) return "Work is already ordered."; if (Hall.Change(t.Hall, plan) is (0, 0, 0)) return "No changes."; }
        return CantPlace(Planned(plan), Terminal?.Id ?? 0);
    }
    /// <summary>Builds a terminal like this plan, or changes the one there is. It stays in use until the builders are done.</summary>
    public string? OrderHall(Hall plan)
    {
        if (CantBuild(plan) is { } no) return no; plan = plan.Copy(); var (cost, hours, _) = Hall.Change(Terminal?.Hall, plan); var t = Planned(plan);
        if (Terminal is null) { t.Id = NextId++; return Order(new Work { Kind = JobKind.Build, Thing = t, Cost = cost, Hours = hours, Crew = t.Def.Crew }); }
        return Order(new Work { Kind = JobKind.Hall, Thing = t, Cost = cost, Hours = MathF.Max(0.5f, hours), Crew = Math.Clamp(2 + (int)(hours / 3) * 2, 2, t.Def.Crew) });
    }

    /// <summary>Opens or closes a place where someone works. Whoever worked there today is still paid for the day.</summary>
    public void SetOpen(Fitting f, bool open) { if (f.Def.Wage <= 0) return; if (!open && !f.Shut) f.Worked = true; f.Shut = !open; report = null; }

    /// <summary>Puts a finished plan in place. What was closed stays closed, and guests find their way in the new rooms.</summary>
    void Refit(Thing home, Thing plan)
    {
        foreach (var f in plan.Hall!.Fittings) if (home.Hall!.Fittings.Find(o => o.Id == f.Id && o.Kind == f.Kind) is { } was) (f.Shut, f.Worked) = (was.Shut, was.Worked);
        home.Hall = plan.Hall; home.Rot = plan.Rot; home.Settled(); report = null; GroundVersion++; Redirect(home);
    }
    /// <summary>Everyone in and around the terminal looks for a new way, after its walls have moved.</summary>
    void Redirect(Thing home)
    {
        report = null; foreach (var p in Parties)
        {
            if (p.State is PartyState.ToPlane or PartyState.Exiting && p.Path.Length > 0 && Report?.Map is { } m && m.Holds(p.Pos)) { bool car = p.State == PartyState.ToPlane && p.Swap > 0 && !p.Cart; (p.Path, p.Swap) = Between(home, p.Room, p.Path[^1], car, p.Pos); p.Leg = 0; }
            if (p.State == PartyState.Lounge) { p.Room = RoomFor(p); p.Pos = SpotIn(home, p.Room); }
            else if (p.State == PartyState.Entering) { p.Room = RoomFor(p); (p.Path, p.Swap) = (Between(home, p.Room, p.Pos, false).path.Reverse().ToArray(), 0); p.Cart = false; p.Leg = 0; }
        }
    }

    void StepComfort()
    {
        if (InLounge > 0 && InLounge > Seats && Terminal is not null) Standing += Tuning.Tick / Tuning.SecondsPerGameMinute; else Standing = 0;
        if (Standing < ExecutiveTuning.CrowdedAfter) return;
        if (!Crowded) Tell($"Terminal overcrowded: {InLounge} guests, {Seats} seats. Comfort drops 1 level for a while.", -1, Terminal!.Center);
        CrowdedUntil = Now + ExecutiveTuning.CrowdedFor;
    }

    /// <summary>How much more guests spend because the terminal is pretty.</summary>
    [JsonIgnore] public float LookBonus => MathF.Min(HallPlan.Now.LookMost, (Terminal?.Hall?.Look ?? 0) * HallPlan.Now.LookEach);
    /// <summary>What the guests of a visiting jet spent in the terminal. Nothing if they had to stand.</summary>
    float LoungeBill(Trip t) => !t.Jet || t.NoSeat || !TerminalOpen ? 0 : MathF.Round(ComfortPlan.Now.Spend[Felt(t)] * t.People * (1 + LookBonus) * (t.Spacious && Comfort == ComfortPlan.Top ? 1 + HallPlan.Now.SpaciousSpend : 1));
    /// <summary>The comfort one group found: a level more in a spacious room of their own, and one less in a packed one.</summary>
    public int Felt(Trip t) => Comfort == 0 ? 0 : Math.Clamp(Comfort + (t.Spacious ? 1 : 0) - (t.Packed ? 1 : 0), 0, ComfortPlan.Top);
    /// <summary>How many guests wait in a room.</summary>
    public int GuestsIn(int room) => Parties.Where(p => p.State == PartyState.Lounge && p.Room == room).Sum(p => p.Size);
    /// <summary>"Packed", "Normal" or "Roomy", for a room where guests wait.</summary>
    public string Fullness(int room) => Report?.Holds.GetValueOrDefault(room) is not (> 0 and var holds) ? "" : GuestsIn(room) is var n && n > holds ? "Packed" : n * 2 > holds ? "Normal" : "Roomy";
    /// <summary>What cleaning the carpets costs for the guests of today so far.</summary>
    public float Cleaning;
    float TerminalWages => Terminal?.Hall?.Wages ?? 0;
}
