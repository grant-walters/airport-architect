using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>A room or service in the private terminal. Everything about it is in data/comfort.json.</summary>
/// <param name="Missing">What guests say when it isn't there, to go after "There was".</param>
public sealed record TerminalRoom(string Id, string Name, int Level, int Cost, float Hours, float Wage, float Upkeep, int Seats, string Missing, string Help);

/// <summary>The comfort levels and what each one needs. A level counts once everything up to it is there.</summary>
/// <param name="Spend">What one visiting guest spends in the terminal at each level.</param>
public sealed record ComfortPlan(List<string> Levels, List<float> Spend, int Seats, float Wage, List<TerminalRoom> Rooms)
{
    static readonly ComfortPlan plan = DataFile.Read<ComfortPlan>("comfort.json")[0];
    public static ComfortPlan Now => plan;
    public static TerminalRoom Room(string id) => plan.Rooms.Find(r => r.Id == id)!;
    public static int Top => plan.Levels.Count - 1;
}

public sealed partial class Thing
{
    /// <summary>The terminal only: rooms that are built, and the ones closed to save their wages.</summary>
    public List<string> Rooms = [], Shut = [];
    /// <summary>Rooms closed today after being open. Their staff are still paid for the day.</summary>
    public List<string> Worked = [];
    public bool Open(string room) => Rooms.Contains(room) && !Shut.Contains(room);
}

public sealed partial class Aerodrome
{
    /// <summary>Until when guests remember that there weren't enough seats.</summary>
    public double CrowdedUntil; float standing;

    [JsonIgnore] public Thing? Terminal => Ground.Things.Find(t => t.Kind == ThingKind.Terminal);
    [JsonIgnore] public bool TerminalOpen => Terminal is { } t && Ground.Lacks(t) is null;
    [JsonIgnore] public int Seats => Terminal is not { } t ? 0 : ComfortPlan.Now.Seats + ComfortPlan.Now.Rooms.Where(r => t.Open(r.Id)).Sum(r => r.Seats);
    [JsonIgnore] public int InLounge => Parties.Where(p => p.State == PartyState.Lounge).Sum(p => p.Size);
    [JsonIgnore] public bool Crowded => Now < CrowdedUntil;

    /// <summary>What the rooms are good for, from 0 to 4, before crowding.</summary>
    [JsonIgnore] public int BuiltComfort { get { int l = TerminalOpen ? 1 : 0; while (l > 0 && l < ComfortPlan.Top && MissingFor(l + 1).Count == 0) l++; return l; } }
    /// <summary>What guests find today. Too few seats pull it down by one.</summary>
    [JsonIgnore] public int Comfort => Math.Max(0, BuiltComfort - (Crowded ? 1 : 0));
    public static string LevelName(int level) => ComfortPlan.Now.Levels[Math.Clamp(level, 0, ComfortPlan.Top)];

    /// <summary>Rooms that are still missing or closed for this level, counting all levels below it.</summary>
    public List<TerminalRoom> MissingFor(int level) => [.. ComfortPlan.Now.Rooms.Where(r => r.Level <= level && Terminal?.Open(r.Id) != true)];

    /// <summary>The first thing a guest who expects this level would miss, in their words, or null.</summary>
    public string? Misses(int level)
    {
        if (level <= 0) return null;
        if (!TerminalOpen) return "nowhere to wait but a shed";
        if (MissingFor(level).FirstOrDefault() is { } r) return r.Missing;
        return Comfort < level ? "nowhere left to sit" : null;
    }

    // ---- Adding and closing rooms ----

    public string? CantAddRoom(TerminalRoom r)
    {
        if (Terminal is not { } t) return "Build a private terminal first.";
        if (t.Rooms.Contains(r.Id)) return "It's already there.";
        if (Jobs.Exists(j => j.Kind == JobKind.Room && j.Room == r.Id)) return "It's on the builders' list.";
        if (r.Id == "catering" && !t.Rooms.Contains("kitchen")) return "It needs the hot kitchen first.";
        return null;
    }
    public string? OrderRoom(TerminalRoom r) => CantAddRoom(r) ?? Order(new Work { Kind = JobKind.Room, Room = r.Id, Cost = r.Cost, Hours = r.Hours, Crew = 6 });
    public void SetOpen(TerminalRoom r, bool open) { if (Terminal is not { } t || !t.Rooms.Contains(r.Id)) return; if (!open && t.Open(r.Id) && !t.Worked.Contains(r.Id)) t.Worked.Add(r.Id); t.Shut.Remove(r.Id); if (!open) t.Shut.Add(r.Id); }

    void StepComfort()
    {
        if (InLounge > Seats && Terminal is not null) standing += Tuning.Tick / Tuning.SecondsPerGameMinute; else standing = 0;
        if (standing < ExecutiveTuning.CrowdedAfter) return;
        if (!Crowded) Tell($"There aren't enough seats in the terminal: {InLounge} guests for {Seats}. Until guests forget it, comfort counts one level lower.", -1, Terminal!.Center);
        CrowdedUntil = Now + ExecutiveTuning.CrowdedFor;
    }

    /// <summary>What the guests of a visiting jet spent in the terminal. Nothing if they had to stand.</summary>
    float LoungeBill(Trip t) => !t.Jet || t.NoSeat || !TerminalOpen ? 0 : ComfortPlan.Now.Spend[Comfort] * t.People;
    float TerminalWages => Terminal is not { } t ? 0 : ComfortPlan.Now.Wage + ComfortPlan.Now.Rooms.Where(r => t.Open(r.Id) || t.Worked.Contains(r.Id)).Sum(r => r.Wage);
    float TerminalUpkeep => Terminal is not { } t ? 0 : ComfortPlan.Now.Rooms.Where(r => t.Rooms.Contains(r.Id)).Sum(r => r.Upkeep);
}
