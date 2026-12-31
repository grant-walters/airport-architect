using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>Everything a player can save, as JSON.</summary>
public static class SaveFile
{
    sealed record Floor(string Tiles, string Belts);
    sealed record Building(List<Floor> Floors, List<PlacedObject> Objects, List<CleaningZone> Zones, int FuelTrucks, int BagCarts, int Tugs, int NextId,
        int Stands, int CarParks, int FireTrucks, bool LongRunway, float[]? FireStation);
    sealed record Practice(int Version, Building Building, List<FlightPlan> Plan);
    sealed record Edit(long Tick, Building? Building, FlightPlan? Join, int Drop);
    sealed record Planned(Building Building, int Batch);
    /// <summary>A day in progress: where it started, what changed, how far it got, and numbers to check the replay against.</summary>
    sealed record Today(Building Start, List<FlightPlan>? Plan, int From, bool Emergencies, List<Edit> Edits, List<Planned>? Work, long Tick, int People, int Boarded);
    sealed record Game(int Version, Career Career, Building Building, Today? Today);
    const int Version = 3, OldestReadable = 2;

    static readonly JsonSerializerOptions Options = new() { IgnoreReadOnlyProperties = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Saves from before a plane was renamed keep working.</summary>
    internal static string Renamed(string json) => json.Replace("\"walterstream-w560\"", "\"waltstream-w560\"").Replace("Walterstream W560", "Waltstream W560");

    // ---- Practice mornings: a layout and a plan ----

    public static string Write(Layout l, IEnumerable<FlightPlan> plan) => JsonSerializer.Serialize(new Practice(Version, Pack(l), [.. plan]), Options);

    public static (Layout, List<FlightPlan>) Load(string json)
    {
        var d = JsonSerializer.Deserialize<Practice>(Renamed(json), Options) ?? throw new InvalidDataException("Empty save");
        CheckVersion(d.Version);
        return (Unpack(d.Building), d.Plan);
    }

    // ---- Careers ----

    /// <summary>A loaded career. The day is missing if it was saved between days or can't be carried on.</summary>
    public sealed record Loaded(Career Career, Simulation? Sim, Layout? Start, List<FlightPlan>? Plan, bool DayLost, Construction Work);

    /// <param name="start">The layout the running day started with. Leave out between days.</param>
    /// <param name="plan">The flights the running day started with.</param>
    public static string Write(Career c, Simulation? sim = null, Layout? start = null, IEnumerable<FlightPlan>? plan = null, bool emergencies = false, Construction? work = null) => JsonSerializer.Serialize(new Game(Version, c, Pack(c.Layout),
        sim is null || start is null ? null : new(Pack(start), [.. plan ?? c.Plan()], sim.StartMinute, emergencies,
            [.. sim.Changes.Select(e => new Edit(e.Tick, e.Layout is { } l ? Pack(l) : null, e.Join, e.Drop))], [.. (work?.Jobs ?? []).Select(j => new Planned(Pack(j.Target), j.Batch))], sim.Ticks, sim.PeopleInside, sim.Flights.Sum(f => f.Boarded))), Options);

    /// <summary>
    /// Loads a career. A day in progress is played again from its start with the same edits, which gives
    /// exactly the same day. If a newer version of the game no longer does, the day starts over.
    /// </summary>
    public static Loaded LoadCareer(string json)
    {
        var d = JsonSerializer.Deserialize<Game>(Renamed(json), Options) ?? throw new InvalidDataException("Empty save");
        CheckVersion(d.Version);
        d.Career.Layout = Unpack(d.Building);
        if (d.Today is not { } t) return new(d.Career, null, null, null, false, new());
        if (d.Version < Version || t.Plan is null) { d.Career.LoseToday(); return new(d.Career, null, null, null, true, new()); }
        var start = Unpack(t.Start);
        var sim = new Simulation(start, t.Plan, d.Career.DaySeed, t.Emergencies, t.From, wholeDay: true);
        int next = 0;
        while (true)
        {
            while (next < t.Edits.Count && t.Edits[next].Tick == sim.Ticks)
            {
                var e = t.Edits[next++];
                if (e.Building is { } b) sim.ApplyLayout(Unpack(b)); else if (e.Join is { } f) sim.Join(f); else sim.Drop(sim.Flights[e.Drop]);
            }
            if (sim.Ticks >= t.Tick || sim.Finished) break;
            sim.Step();
        }
        bool same = sim.PeopleInside == t.People && sim.Flights.Sum(f => f.Boarded) == t.Boarded;
        if (!same) { d.Career.LoseToday(); return new(d.Career, null, null, null, true, new()); }
        var work = new Construction();
        foreach (var j in t.Work ?? []) work.Order(j == t.Work![^1] ? d.Career.Layout : Unpack(j.Building), j.Batch);
        return new(d.Career, sim, start, t.Plan, false, work);
    }

    static void CheckVersion(int v) { if (v is < OldestReadable or > Version) throw new InvalidDataException($"This airport was saved by a different version of the game (save format {v}, this version reads {Version})."); }

    static Building Pack(Layout l) => new([.. l.Floors.Select(f => new Floor(Pack(f.Tiles.Select(t => (int)t)), Pack(f.Belts.Select(b => (int)b))))],
        l.Objects, l.Zones, l.FuelTrucks, l.BagCarts, l.Tugs, l.NextId, l.Stands, l.CarParks, l.FireTrucks, l.LongRunway, l.FireStation is { } s ? [s.X, s.Y] : null);

    static Layout Unpack(Building d)
    {
        var l = new Layout
        {
            Objects = d.Objects, Zones = d.Zones, FuelTrucks = d.FuelTrucks, BagCarts = d.BagCarts, Tugs = d.Tugs, NextId = d.NextId,
            Stands = d.Stands, CarParks = d.CarParks, FireTrucks = d.FireTrucks, LongRunway = d.LongRunway, FireStation = d.FireStation is { } s ? new(s[0], s[1]) : null,
        };
        l.Floors = [.. d.Floors.Select(f => new FloorPlan(Layout.W, Layout.H)
        { Tiles = [.. Unpack(f.Tiles).Select(i => (Tile)i)], Belts = [.. Unpack(f.Belts).Select(i => (BeltDir)i)] })];
        if (l.Floors.Any(f => f.Tiles.Length != Layout.W * Layout.H || f.Belts.Length != Layout.W * Layout.H)) throw new InvalidDataException("Wrong map size");
        return l;
    }

    // Runs of the same value, such as "0x160 2x1"
    static string Pack(IEnumerable<int> v)
    {
        var parts = new List<string>(); int last = -1, n = 0;
        foreach (int i in v) { if (i == last) { n++; continue; } if (n > 0) parts.Add($"{last}x{n}"); last = i; n = 1; }
        if (n > 0) parts.Add($"{last}x{n}");
        return string.Join(' ', parts);
    }
    static IEnumerable<int> Unpack(string s) => s.Split(' ').SelectMany(p => { var a = p.Split('x'); return Enumerable.Repeat(int.Parse(a[0]), int.Parse(a[1])); });
}
