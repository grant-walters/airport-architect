using System;
using System.Linq;
using Godot;

namespace AirportGame;

/// <summary>What a volume slider is for.</summary>
public enum Channel { Everything, Planes, Vehicles, Builders, Nature, Weather, Buttons, Music }

/// <summary>
/// The volume sliders and what they do. Halfway is the balance the game was made with, so there is as much room to turn something
/// up as down. All the way left is silent, and all the way right is 12 decibels louder than halfway. Kept between games.
/// </summary>
public static class Volumes
{
    const string Setting = "user://volumes.cfg", OldSwitch = "user://sound-off.txt"; public const float Half = 0.5f;
    static readonly (Channel channel, string name, string help)[] rows =
    [
        (Channel.Everything, "Everything", "All sound in the game"), (Channel.Planes, "Planes", "Engines, takeoffs and landings"), (Channel.Vehicles, "Cars and trucks", "Also car doors and the fuel pump"),
        (Channel.Builders, "Builders", "Digging, hammering and sawing"), (Channel.Nature, "Nature", "Birds, a light breeze, leaves and crickets"), (Channel.Weather, "Weather", "Rain, strong wind and thunder"), (Channel.Buttons, "Buttons and tools", "Clicks, placing things, and the pop of a new request"),
        (Channel.Music, "Music", "A different tune for each airport title"),
    ];
    static readonly float[] level = Enumerable.Repeat(Half, Enum.GetValues<Channel>().Length).ToArray(); static readonly AudioEffectLowPassFilter haze = new() { CutoffHz = 14000, Resonance = 0.5f }; static bool ready;

    /// <summary>The name of the sound channel in Godot. "Master" is always there and holds the others.</summary>
    public static string Bus(Channel c) => c == Channel.Everything ? "Master" : c.ToString();
    /// <summary>How dull machines sound, from far away.</summary>
    public static float Haze { get => haze.CutoffHz; set => haze.CutoffHz = value; }
    /// <summary>What a slider multiplies loudness by: 0, 1 halfway and 4 at the end.</summary>
    public static float Gain(float slider) => 4 * slider * slider;
    public static float Db(float gain) => gain < 0.0001f ? -80 : 20 * MathF.Log10(gain);

    /// <summary>Makes the channels. Called once, before anything plays.</summary>
    public static void Setup()
    {
        if (ready) return; ready = true; AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = -1 });
        foreach (var c in Enum.GetValues<Channel>().Skip(1)) { AudioServer.AddBus(); int i = AudioServer.BusCount - 1; AudioServer.SetBusName(i, Bus(c)); AudioServer.SetBusSend(i, "Master"); if (c is Channel.Planes or Channel.Vehicles or Channel.Builders) AudioServer.AddBusEffect(i, haze); }
        if (FileAccess.FileExists(OldSwitch)) level[(int)Channel.Buttons] = 0;      // turned off in an earlier version
        var f = new ConfigFile(); if (f.Load(Setting) == Error.Ok) { RequestPop = f.GetValue("sounds", "request_pop", true).AsBool(); SlowForRequests = f.GetValue("clock", "slow_for_requests", true).AsBool(); foreach (var c in Enum.GetValues<Channel>()) { float v = f.GetValue("volume", c.ToString(), level[(int)c]).AsSingle(); if (v is >= 0 and <= 1) level[(int)c] = v; } }
        foreach (var c in Enum.GetValues<Channel>()) Apply(c);
    }

    public static float Get(Channel c) => level[(int)c];
    public static void Set(Channel c, float v) { level[(int)c] = Mathf.Clamp(v, 0, 1); Apply(c); }
    static void Apply(Channel c) { int i = AudioServer.GetBusIndex(Bus(c)); float g = Gain(level[(int)c]); AudioServer.SetBusVolumeDb(i, Db(g)); AudioServer.SetBusMute(i, g <= 0); }
    /// <summary>Use <see cref="Sounds.RequestPop"/>, which also saves it.</summary>
    internal static bool RequestPop = true;
    /// <summary>Whether the clock drops to 1× when somebody needs an answer. Kept here because it is saved with the sound settings.</summary>
    internal static bool SlowForRequests = true;
    internal static void Save() { var f = new ConfigFile(); f.SetValue("sounds", "request_pop", RequestPop); f.SetValue("clock", "slow_for_requests", SlowForRequests); foreach (var c in Enum.GetValues<Channel>()) f.SetValue("volume", c.ToString(), level[(int)c]); f.Save(Setting); }

    /// <summary>One slider for each channel. Letting go of one plays a sample, so it can be judged while the game is paused.</summary>
    public static Control Sliders(params Channel[] only)
    {
        var grid = new GridContainer { Columns = 3 }; grid.AddThemeConstantOverride("h_separation", 14); grid.AddThemeConstantOverride("v_separation", 5);
        StyleBoxFlat Bar(Color c) => new() { BgColor = c, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3 };
        foreach (var (c, name, help) in rows.Where(r => only.Length == 0 || only.Contains(r.channel)))
        {
            var s = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.01, Value = Get(c), CustomMinimumSize = new(300, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None, TooltipText = help, Name = "Volume" + c };
            s.AddThemeStyleboxOverride("slider", Bar(new(1, 1, 1, 0.16f))); foreach (string part in new[] { "grabber_area", "grabber_area_highlight" }) s.AddThemeStyleboxOverride(part, Bar(Ui.White));
            string Words(double v) => v <= 0 ? "Off" : $"{v * 100:F0}%"; var label = Ui.Text(name, 15); label.CustomMinimumSize = new(150, 0); var number = Ui.Text(Words(s.Value), 15, Ui.Soft); number.CustomMinimumSize = new(50, 0);
            s.ValueChanged += v => { Set(c, (float)v); number.Text = Words(v); }; s.DragEnded += _ => { Save(); if (c is Channel.Everything or Channel.Buttons) Sounds.Play(Sound.Place); else if (c == Channel.Music) Music.Wake(); else FieldSound.Sample(c); }; s.TreeExiting += Save;
            grid.AddChild(label); grid.AddChild(s); grid.AddChild(number);
        }
        return grid;
    }
}
