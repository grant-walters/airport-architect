namespace AirportSim;

public enum TitleUnlock { Always, PrivateJet, Airlines, Customs }

/// <summary>
/// What can follow an airport's name, such as "Municipal Airport". The list lives in data/titles.json.
/// American airports have habits here, not a fixed rule, so the player picks. A title changes nothing else.
/// </summary>
/// <param name="Hint">When it unlocks, to go after the word "unlocks".</param>
public sealed record AirportTitle(string Id, string Text, TitleUnlock Unlock, string Hint)
{
    static readonly List<AirportTitle> all = DataFile.Read<AirportTitle>("titles.json");
    public static IReadOnlyList<AirportTitle> All => all;

    static readonly HashSet<string> Endings = ["airport", "airfield", "airpark", "airstrip", "aerodrome", "field", "municipal", "regional", "international", "intl", "national", "executive"];

    public static string Starting(int stage) => stage == 1 ? "municipal" : "regional";

    /// <summary>The name without a title the player typed as part of it. A name that is nothing but a title is kept.</summary>
    static string Bare(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries); int n = words.Length;
        while (n > 0 && Endings.Contains(words[n - 1].TrimEnd('.').ToLowerInvariant())) n--;
        return n == 0 ? name.Trim() : string.Join(' ', words[..n]);
    }

    public static bool IsTyped(string name) => Bare(name) != string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Which title's music to play: the chosen one, or the one typed as part of the name, or the usual one for this stage.</summary>
    public static string Tune(string name, string id, int stage)
    {
        if (all.Exists(t => t.Id == id)) return id;
        var words = name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (string word in words.Reverse().TakeWhile(w => Endings.Contains(w.TrimEnd('.'))))
            if (word.TrimEnd('.') is var w) { if (w == "intl") return "international"; if (w is "airfield" or "airstrip") return "field"; if (all.Exists(t => t.Id == w)) return w; }
        return Starting(stage);
    }

    /// <summary>The name as shown. With no title chosen, or one this version doesn't know, it stays as typed.</summary>
    public static string Full(string name, string id) =>
        name.Trim().Length > 0 && all.Find(t => t.Id == id) is { } title ? $"{Bare(name)} {title.Text}" : name.Trim();
}
