using System;
using Godot;

namespace AirportGame;

public enum Quality { Low, Medium, High, Ultra }
/// <summary>How bright lightning may be, for people whom flashes bother.</summary>
public enum FlashLevel { Off, Soft, Full }

/// <summary>
/// How much work the picture may be, one switch for each heavy part. A settings menu can set these at any time. Whoever draws
/// something heavy reads them as it goes or listens to Changed. "--quality low" starts everything at one level.
/// </summary>
public static class Graphics
{
    static Quality rain = Quality.High, reflections = Quality.High, fog = Quality.High, light = Quality.High;
    /// <summary>Drops, splashes and spray.</summary>
    public static Quality Rain { get => rain; set => Set(ref rain, value); }
    /// <summary>Wet ground. Low: only shiny. Medium: lamps are mirrored. High: everything is, at half size. Ultra: at full size.</summary>
    public static Quality Reflections { get => reflections; set => Set(ref reflections, value); }
    /// <summary>Low: fog by distance. From Medium: drifting banks, and lamps throw cones of light into it.</summary>
    public static Quality Fog { get => fog; set => Set(ref fog, value); }
    /// <summary>Shadows, soft corners and light that bounces.</summary>
    public static Quality Light { get => light; set => Set(ref light, value); }
    /// <summary>All of them at once.</summary>
    public static Quality All { set { rain = reflections = fog = light = value; Changed?.Invoke(); } }
    public static FlashLevel Flashes = FlashLevel.Full;
    public static event Action? Changed;
    static void Set(ref Quality q, Quality value) { if (q == value) return; q = value; Changed?.Invoke(); }
    /// <summary>Reads what the game was started with.</summary>
    public static void Start() { if (Main.Args.TryGetValue("quality", out var q) && Enum.TryParse<Quality>(q, true, out var level)) All = level; if (Main.Args.TryGetValue("flashes", out var f) && Enum.TryParse<FlashLevel>(f, true, out var bright)) Flashes = bright; }

    /// <summary>The render layer for things that wet ground doesn't mirror, such as paint on it and rain in front of it.</summary>
    public const uint Unmirrored = 1 << 19;
}
