using System.Text.Json;

namespace AirportSim;

/// <summary>
/// A kind of plane. The sizes and seat counts are close to real aircraft, but makers and names are
/// invented. The list lives in data/aircraft.json, so planes can change without touching code.
/// </summary>
/// <param name="Shape">Name of the model file the game draws.</param>
public sealed record AircraftType(string Id, string Maker, string Model, int Seats, string Shape, float Scale)
{
    public string Name => $"{Maker} {Model}";

    static Dictionary<string, AircraftType>? all;
    public static IReadOnlyDictionary<string, AircraftType> All => all ??= ReadBuiltIn();
    public static AircraftType Get(string id) => All.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException($"No aircraft called '{id}' in aircraft.json");

    static Dictionary<string, AircraftType> ReadBuiltIn()
    {
        using var s = typeof(AircraftType).Assembly.GetManifestResourceStream("aircraft.json")!;
        return JsonSerializer.Deserialize<List<AircraftType>>(s, JsonSerializerOptions.Web)!.ToDictionary(t => t.Id);
    }
}
