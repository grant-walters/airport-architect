using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>The layout and day plan as readable JSON.</summary>
public static class SaveFile
{
    sealed record Floor(string Tiles, string Belts);
    sealed record Data(int Version, List<Floor> Floors, List<PlacedObject> Objects, List<CleaningZone> Zones,
        int FuelTrucks, int BagCarts, int Tugs, int NextId, List<FlightPlan> Plan);

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, IgnoreReadOnlyProperties = true, Converters = { new JsonStringEnumConverter() } };

    public static string Write(Layout l, IEnumerable<FlightPlan> plan) => JsonSerializer.Serialize(new Data(1,
        [.. l.Floors.Select(f => new Floor(Pack(f.Tiles.Select(t => (int)t)), Pack(f.Belts.Select(b => (int)b))))],
        l.Objects, l.Zones, l.FuelTrucks, l.BagCarts, l.Tugs, l.NextId, [.. plan]), Options);

    public static (Layout, List<FlightPlan>) Load(string json)
    {
        var d = JsonSerializer.Deserialize<Data>(json, Options) ?? throw new InvalidDataException("Empty save");
        if (d.Version != 1) throw new InvalidDataException($"Unknown save version {d.Version}");
        var l = new Layout { Objects = d.Objects, Zones = d.Zones, FuelTrucks = d.FuelTrucks, BagCarts = d.BagCarts, Tugs = d.Tugs, NextId = d.NextId };
        l.Floors = [.. d.Floors.Select(f => new FloorPlan(Layout.W, Layout.H)
        { Tiles = [.. Unpack(f.Tiles).Select(i => (Tile)i)], Belts = [.. Unpack(f.Belts).Select(i => (BeltDir)i)] })];
        if (l.Floors.Any(f => f.Tiles.Length != Layout.W * Layout.H || f.Belts.Length != Layout.W * Layout.H)) throw new InvalidDataException("Wrong map size");
        return (l, d.Plan);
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
