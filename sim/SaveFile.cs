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
    sealed record Edit(long Tick, Building Building);
    /// <summary>A day in progress: where it started, what changed, how far it got, and numbers to check the replay against.</summary>
    sealed record Today(Building Start, List<Edit> Edits, long Tick, int People, int Boarded);
    sealed record Game(int Version, Career Career, Building Building, Today? Today);
    const int Version = 2;

    static readonly JsonSerializerOptions Options = new() { IgnoreReadOnlyProperties = true, Converters = { new JsonStringEnumConverter() } };

    // ---- Practice mornings: a layout and a plan ----

    public static string Write(Layout l, IEnumerable<FlightPlan> plan) => JsonSerializer.Serialize(new Practice(Version, Pack(l), [.. plan]), Options);

    public static (Layout, List<FlightPlan>) Load(string json)
    {
        var d = JsonSerializer.Deserialize<Practice>(json, Options) ?? throw new InvalidDataException("Empty save");
        CheckVersion(d.Version);
        return (Unpack(d.Building), d.Plan);
    }

    // ---- Careers ----

    /// <param name="start">The layout the running day started with. Leave out between days.</param>
    public static string Write(Career c, Simulation? sim = null, Layout? start = null) => JsonSerializer.Serialize(new Game(Version, c, Pack(c.Layout),
        sim is null || start is null ? null : new(Pack(start), [.. sim.Edits.Select(e => new Edit(e.tick, Pack(e.layout)))], sim.Ticks, sim.PeopleInside, sim.Flights.Sum(f => f.Boarded))), Options);

    /// <summary>
    /// Loads a career. A day in progress is played again from its start with the same edits, which gives
    /// exactly the same day. If a newer version of the game no longer does, the day starts over.
    /// </summary>
    public static (Career career, Simulation? sim, Layout? start, bool dayLost) LoadCareer(string json)
    {
        var d = JsonSerializer.Deserialize<Game>(json, Options) ?? throw new InvalidDataException("Empty save");
        CheckVersion(d.Version);
        d.Career.Layout = Unpack(d.Building);
        if (d.Today is not { } t) return (d.Career, null, null, false);
        var start = Unpack(t.Start); var now = d.Career.Layout;
        d.Career.Layout = start;
        var sim = d.Career.StartDay();
        d.Career.Layout = now;
        int next = 0;
        while (true)
        {
            while (next < t.Edits.Count && t.Edits[next].Tick == sim.Ticks) sim.ApplyLayout(Unpack(t.Edits[next++].Building));
            if (sim.Ticks >= t.Tick || sim.Finished) break;
            sim.Step();
        }
        bool same = sim.PeopleInside == t.People && sim.Flights.Sum(f => f.Boarded) == t.Boarded;
        return same ? (d.Career, sim, start, false) : (d.Career, null, null, true);
    }

    static void CheckVersion(int v) { if (v != Version) throw new InvalidDataException($"This airport was saved by a different version of the game (save format {v}, this version reads {Version})."); }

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
