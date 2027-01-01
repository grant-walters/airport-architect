using System.Text.Json.Serialization;

namespace AirportSim;

public sealed partial class Strip
{
    /// <summary>It has lights along both sides, so planes can use it in the evening and early in the morning.</summary>
    public bool Lit;
    [JsonIgnore] public int WorkFrom => Lit ? ExecutiveTuning.LitWorkFrom : FieldTuning.NightWorkFrom;
    [JsonIgnore] public int WorkTo => Lit ? ExecutiveTuning.LitWorkTo : FieldTuning.NightWorkTo;
    public bool DarkAt(double minute) => minute % 1440 < (Lit ? ExecutiveTuning.LitDawn : FieldTuning.Dawn) || minute % 1440 > (Lit ? ExecutiveTuning.LitDusk : FieldTuning.Dusk);
}

public sealed partial class Aerodrome
{
    /// <summary>When the flying day begins and ends. Lights on any runway stretch it, for planes that can use that one.</summary>
    [JsonIgnore] public int Dawn => Ground.Strips.Exists(s => s.Lit) ? ExecutiveTuning.LitDawn : FieldTuning.Dawn;
    [JsonIgnore] public int Dusk => Ground.Strips.Exists(s => s.Lit) ? ExecutiveTuning.LitDusk : FieldTuning.Dusk;

    /// <summary>A runway that is paved all along grows in one go, paved and with lights if it has them, so jets can keep using it meanwhile.</summary>
    static byte[] Fresh(Strip s, int sections) { var b = new byte[sections]; if (s.AllPaved) Array.Fill(b, (byte)1); return b; }
    public static int LongerCost(Strip s, int sections) => sections * (s.Wide * (FieldTuning.DirtRunwayCost + (s.AllPaved ? FieldTuning.PavedRunwayCost : 0)) + (s.Lit ? ExecutiveTuning.LightsCost : 0));
    static float LongerHours(Strip s, int sections) => sections * (s.Wide * (FieldTuning.DirtRunwayHours + (s.AllPaved ? FieldTuning.PavedRunwayHours : 0)) + (s.Lit ? ExecutiveTuning.LightsHours : 0));

    public static int LightsPrice(Strip s) => s.Length * ExecutiveTuning.LightsCost;
    public string? CantLight(Strip s) => s.Lit ? "It has lights already." : !s.AllPaved ? "Pave all of it first." : Jobs.Exists(j => j.Strip == s.Id) ? "Builders are already busy with this runway." : null;
    /// <summary>Lights stand right beside the runway, so builders only put them in while it is closed: at night, unless the player closes it sooner.</summary>
    public string? OrderLights(Strip s)
    {
        if ((CantLight(s) ?? Order(new Work { Kind = JobKind.Lights, Strip = s.Id, Cost = LightsPrice(s), Crew = 6, Hours = s.Length * ExecutiveTuning.LightsHours })) is { } no) return no;
        if (s.Closed == Closure.Open) Close(s, Closure.Nights); return null;
    }
}
