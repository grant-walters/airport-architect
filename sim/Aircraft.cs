using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>Reads the definition files that are built into the simulation.</summary>
static class DataFile
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };
    public static List<T> Read<T>(string name)
    {
        using var s = typeof(DataFile).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        return JsonSerializer.Deserialize<List<T>>(s, Options)!;
    }
}

/// <summary>
/// A kind of plane. The sizes and seat counts are close to real aircraft, but makers and names are
/// invented. The list lives in data/aircraft.json, so planes can change without touching code.
/// </summary>
/// <param name="Private">Small planes that taxi under their own power and carry no checked bags.</param>
/// <param name="Turnaround">Game minutes it needs on its stand.</param>
/// <param name="FireRating">Fire trucks the airport must have before this plane may land.</param>
/// <param name="Jet">A private jet. The first one to land unlocks an airport title.</param>
/// <param name="Shape">Name of the model file the game draws.</param>
public sealed record AircraftType(string Id, string Maker, string Model, int Seats, bool Private, int Turnaround,
    bool LongRunway, int FireRating, float LandingFee, float FuelProfit, string Shape, float Scale, bool Jet = false)
{
    public string Name => $"{Maker} {Model}";

    static readonly Dictionary<string, AircraftType> all = DataFile.Read<AircraftType>("aircraft.json").ToDictionary(t => t.Id);
    public static IReadOnlyDictionary<string, AircraftType> All => all;
    public static AircraftType Get(string id) => all.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException($"No aircraft called '{id}' in aircraft.json");
}

public enum AirlineKind { Private, Regional, Budget, Vacation, Major }

/// <summary>
/// An airline, or the local pilots, who are treated as one customer. The list lives in data/airlines.json.
/// </summary>
/// <param name="Color">Paint color as hex.</param>
/// <param name="Stage">First campaign stage at which it makes offers.</param>
/// <param name="Trust">How much it trusts a new airport, 0 to 100.</param>
/// <param name="MinReputation">Average trust the airport needs before this airline calls.</param>
/// <param name="Fee">Usual fee per passenger.</param>
/// <param name="Patience">Above 1 forgives trouble, below 1 takes it badly.</param>
/// <param name="Days">Usual length of a contract.</param>
/// <param name="Turnaround">Wants its planes turned round in this many minutes. 0 means the plane's own time.</param>
/// <param name="Full">Sells every seat.</param>
public sealed record Airline(string Id, string Name, string Code, string Color, AirlineKind Kind, int Stage, float Trust,
    string About, float Fee, float Patience, int Days, string[] Aircraft, float MinReputation = 0, int Turnaround = 0, bool Full = false)
{
    static readonly Dictionary<string, Airline> all = DataFile.Read<Airline>("airlines.json").ToDictionary(a => a.Id);
    public static IReadOnlyDictionary<string, Airline> All => all;
    public static Airline Get(string id) => all.TryGetValue(id, out var a) ? a : throw new KeyNotFoundException($"No airline called '{id}' in airlines.json");
}
