using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>Sun, moon, sky and haze for any time of day. Start the game with "--light 21:30" to see an hour without waiting for it.</summary>
public partial class Daylight : Node3D
{
    const float Sunrise = 6.2f, Sunset = 18.8f, NoonHeight = 58;

    /// <summary>The look at one height of the sun, in degrees above the horizon. The rest is blended.</summary>
    readonly record struct Look(float Sun, float Energy, string Light, string Top, string Horizon, string Glow, string Shade, float Ambient, float Exposure, string CloudLit, string CloudDark);
    static readonly Look[] Looks =
    [
        new(-14, 0.00f, "9db4e6", "070d1f", "1b2946", "000000", "43598f", 0.62f, 1.30f, "1c2540", "0b101e"),
        new(-6,  0.00f, "9db4e6", "101c3a", "3b4568", "3a1c24", "5468a0", 0.68f, 1.30f, "3c4260", "1c2238"),
        new(-1,  0.05f, "ff8a50", "2b4270", "a8949a", "a04a2c", "8088b4", 0.85f, 1.30f, "c98f8c", "4b4a66"),
        new(4,   1.30f, "ff9d5c", "4470a6", "d8bca0", "b87040", "98a4c8", 0.85f, 1.15f, "f7c9a0", "86809a"),
        new(12,  1.75f, "ffc88e", "4a83c0", "d8ccb8", "a08458", "a4b4d4", 0.78f, 1.00f, "fbeedd", "a7adbd"),
        new(30,  1.85f, "ffedd2", "3f7cc0", "bdd3e2", "80745c", "b0c2de", 0.72f, 0.92f, "ffffff", "b4bfcc"),
        new(60,  1.95f, "fff6e6", "3873ba", "b4cee2", "786e5a", "b8c8e0", 0.74f, 0.90f, "ffffff", "b8c3d0"),
    ];

    DirectionalLight3D sun = null!;
    Godot.Environment env = null!;
    ShaderMaterial sky = null!;
    double? fixedMinute; (double, Conditions, float, float) shown = (double.NaN, default, 0, 0);
    /// <summary>Rain, fog and wind. Only a picture so far.</summary>
    public Weather Weather { get; private set; } = null!;
    /// <summary>0 in daylight, 1 at night. Lamps and windows follow it.</summary>
    public float Night { get; private set; }

    public override void _Ready()
    {
        if (Main.Args.TryGetValue("light", out var t) && TimeSpan.TryParse(t, out var at)) fixedMinute = at.TotalMinutes;
        sun = new DirectionalLight3D
        {
            ShadowEnabled = true, DirectionalShadowMaxDistance = 380, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits, DirectionalShadowSplit1 = 0.07f, DirectionalShadowSplit2 = 0.2f, DirectionalShadowSplit3 = 0.5f,
            DirectionalShadowBlendSplits = true, ShadowBlur = 1.1f, LightAngularDistance = 0.5f, ShadowBias = 0.06f, ShadowNormalBias = 1.4f,
        };
        AddChild(sun);
        sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
        env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky, RadianceSize = Sky.RadianceSizeEnum.Size128, ProcessMode = Sky.ProcessModeEnum.Incremental },
            AmbientLightSource = Godot.Environment.AmbientSource.Color, ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx, SsaoEnabled = true, SsaoRadius = 1.8f, SsaoIntensity = 2f,
            GlowEnabled = true, GlowIntensity = 0.6f, GlowBloom = 0.02f, GlowHdrThreshold = 1.15f, GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight,
            FogEnabled = true, FogDensity = 0.0003f, FogAerialPerspective = 0.6f, FogSkyAffect = 0, AdjustmentEnabled = true, AdjustmentSaturation = 1.12f, AdjustmentContrast = 1.04f,
        };
        env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive; env.GlowIntensity = 0.45f;
        AddChild(new WorldEnvironment { Environment = env }); AddChild(Weather = new Weather());
    }

    public void SetTime(double minute)
    {
        minute = fixedMinute ?? minute; var w = Weather.Now;      // only when the clock, the weather or the height that thins fog changed: every change also makes the sky light the world again
        var now = (minute, w, Weather.Wet, w.Fog > 0 || w.Rain > 0 ? GetViewport().GetCamera3D()?.GlobalPosition.Y ?? 50 : 0); if (now == shown) return; shown = now;
        float hour = (float)(minute / 60 % 24), t = (hour - Sunrise) / (Sunset - Sunrise);
        float high = t is >= 0 and <= 1 ? NoonHeight * MathF.Sin(t * MathF.PI) : -MathF.Min(40, 12.5f * (t < 0 ? -t : t - 1) * 12.6f);
        int i = 0; while (i < Looks.Length - 2 && Looks[i + 1].Sun < high) i++;
        Look a = Looks[i], b = Looks[i + 1]; float k = Mathf.Clamp((high - a.Sun) / (b.Sun - a.Sun), 0, 1);
        Color C(Func<Look, string> f) => new Color(f(a)).SrgbToLinear().Lerp(new Color(f(b)).SrgbToLinear(), k).LinearToSrgb();
        float F(Func<Look, float> f) => Mathf.Lerp(f(a), f(b), k);
        Night = 1 - Mathf.SmoothStep(-5, 5, high);
        RenderingServer.GlobalShaderParameterSet("night", Night);

        // The sun crosses the southern sky, so it lights the public side of the terminal. The moon takes over the same lamp at night.
        Vector3 Dir(float az, float el) => new(-MathF.Sin(az) * MathF.Cos(el), MathF.Sin(el), MathF.Cos(az) * MathF.Cos(el));
        var sunDir = Dir(Mathf.Lerp(-1.75f, 1.75f, t), Mathf.DegToRad(high));
        var moonDir = Dir(0.9f, 0.85f);
        bool moon = high < -3;
        var from = moon ? moonDir : Dir(Mathf.Lerp(-1.75f, 1.75f, Mathf.Clamp(t, 0, 1)), Mathf.DegToRad(MathF.Max(3.5f, high)));
        sun.LookAtFromPosition(from * 100, Vector3.Zero, Vector3.Up);
        sun.LightEnergy = moon ? 0.34f * Mathf.Clamp((-3 - high) / 6, 0, 1) : F(l => l.Energy);
        sun.LightColor = moon ? new Color("9db4e6") : C(l => l.Light);
        sky.SetShaderParameter("top", C(l => l.Top)); sky.SetShaderParameter("horizon", C(l => l.Horizon)); sky.SetShaderParameter("glow", C(l => l.Glow));
        sky.SetShaderParameter("ground", C(l => l.Horizon).Darkened(0.45f)); sky.SetShaderParameter("cloud_lit", C(l => l.CloudLit)); sky.SetShaderParameter("cloud_dark", C(l => l.CloudDark));
        sky.SetShaderParameter("sun_dir", sunDir); sky.SetShaderParameter("moon_dir", moonDir); sky.SetShaderParameter("stars", Mathf.Clamp((-4 - high) / 8, 0, 1)); sky.SetShaderParameter("drift", hour * 0.35f);
        env.AmbientLightColor = C(l => l.Shade); env.AmbientLightEnergy = F(l => l.Ambient); env.TonemapExposure = F(l => l.Exposure);
        env.FogLightColor = C(l => l.Horizon); env.FogLightEnergy = 0.8f; env.FogSunScatter = 0.05f;
        LightPools.Dark = Night > 0.05f; LightPoints.Shining = Weather.Wet > 0.03f && Night > 0.1f;
        Cover(C(l => l.Top), C(l => l.Horizon), C(l => l.Shade), C(l => l.CloudLit), C(l => l.CloudDark), moon);
    }

    /// <summary>Clouds dim the sun and turn everything grey, and fog hides what is far away.</summary>
    void Cover(Color top, Color horizon, Color shade, Color lit, Color dark, bool moon)
    {
        var w = Weather.Now; float cloud = Mathf.Clamp(w.Cloud, 0, 1), grey = Mathf.SmoothStep(0.3f, 1, cloud), thick = Mathf.Max(w.Fog, grey * 0.4f), storm = w.Rain * grey, day = 1 - Night;
        Color Dull(Color c, float bright) { float l = c.Luminance * bright; return c.Lerp(new Color(l * 0.95f, l, l * 1.06f), grey * 0.85f); }
        var far = Dull(horizon, 0.86f - storm * 0.22f); far = far.Lerp(new Color(far.Luminance * 0.97f, far.Luminance, far.Luminance * 1.03f), w.Fog * 0.8f);
        sky.SetShaderParameter("clouds", 0.45f + cloud * 0.75f); sky.SetShaderParameter("top", Dull(top, 1.2f - storm * 0.35f).Lerp(far, Mathf.Max(grey * 0.55f, w.Fog))); sky.SetShaderParameter("horizon", far); sky.SetShaderParameter("ground", far.Darkened(0.45f * (1 - w.Fog)));
        sky.SetShaderParameter("cloud_lit", lit.Lerp(far, grey * 0.65f + w.Fog * 0.3f)); sky.SetShaderParameter("cloud_dark", dark.Lerp(far.Darkened(0.25f + storm * 0.2f), Mathf.Max(grey, w.Fog) * 0.8f)); sky.SetShaderParameter("cover", Mathf.Max(grey, w.Fog)); sky.SetShaderParameter("stars", (sky.GetShaderParameter("stars").AsSingle()) * (1 - Mathf.Max(grey, w.Fog)));
        sun.LightEnergy *= 1 - Mathf.Clamp(grey * (moon ? 0.6f : 0.80f) + w.Fog * 0.45f, 0, 0.92f); sun.ShadowOpacity = 1 - thick * 0.45f; sun.LightAngularDistance = 0.5f + thick * 3;
        env.AmbientLightColor = Dull(shade, 1); env.AmbientLightEnergy *= 1 + grey * day * (0.42f - storm * 0.25f) + w.Fog * day * 0.25f + grey * Night * 0.85f;      // at night low clouds throw the lights of the airport back
        // Seen from high above, fog is a thin layer. Otherwise nobody could run an airport in it.
        float high = GetViewport().GetCamera3D() is { } cam ? cam.GlobalPosition.Y : 50, slab = 38 / Mathf.Max(38, high);
        env.FogDensity = 0.0003f + grey * 0.0002f + storm * 0.0011f * slab + w.Fog * 0.0034f * slab; env.FogAerialPerspective = 0.6f * (1 - w.Fog); env.FogSkyAffect = w.Fog * 0.95f; env.FogLightColor = far; env.FogLightEnergy = 0.8f + w.Fog * 0.2f;
        var glow = far.Lerp(Colors.White, 0.10f * day); Weather.Tint(glow, far.Lerp(Colors.White, 0.35f * day + 0.26f * Night));
    }
}

/// <summary>Tall lamps along the apron. They light the parked planes at night.</summary>
public partial class ApronLights : Node3D
{
    readonly List<SpotLight3D> beams = [];
    readonly List<Vector3> heads = [];

    /// <param name="spots">Foot of each mast. All of them shine north, away from the terminal.</param>
    public void Place(IEnumerable<Vector2> spots)
    {
        foreach (var n in GetChildren()) n.QueueFree();
        beams.Clear(); heads.Clear();
        var steel = new StandardMaterial3D { AlbedoColor = new("8b9399"), Metallic = 0.5f, Roughness = 0.5f };
        foreach (var s in spots)
        {
            var foot = new Vector3(s.X, 0, s.Y);
            AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.26f, Height = 17, RadialSegments = 8, Rings = 0, Material = steel }, Position = foot + new Vector3(0, 8.5f, 0) });
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(3.4f, 0.3f, 0.5f), Material = steel }, Position = foot + new Vector3(0, 17, 0) });
            for (int i = -1; i <= 1; i++) heads.Add(foot + new Vector3(i * 1.2f, 16.8f, -0.35f));
            var b = new SpotLight3D
            {
                Position = foot + new Vector3(0, 17, -0.4f), SpotRange = 85, SpotAngle = 72, SpotAngleAttenuation = 1.6f, SpotAttenuation = 0.7f, LightColor = new("ffeccb"), LightEnergy = 0, LightSpecular = 0.6f,
                ShadowEnabled = true, ShadowBias = 0.08f, ShadowNormalBias = 1.5f, ShadowCasterMask = PlaneView.ShadowLayer, Visible = false,
            };
            AddChild(b); b.LookAt(ToGlobal(foot + new Vector3(0, 0, -20)), Vector3.Up); beams.Add(b);
        }
    }

    public void SetNight(float night) { foreach (var b in beams) { b.Visible = night > 0.05f; b.LightEnergy = 9 * night; } }
    public void AddLamps(LightPoints lamps) { foreach (var h in heads) lamps.Add(h, new("ffe9c4"), 1.1f, 1.3f); }
}
