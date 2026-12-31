using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace AirportGame;

/// <summary>What the sky is doing. Shares run from 0 to 1, wind is in metres a second and From is where it comes from, in degrees: 270 is west.</summary>
public readonly record struct Conditions(float Rain = 0, float Fog = 0, float Cloud = 0, float Wind = 3, float From = 250)
{
    public static readonly Dictionary<string, Conditions> Named = new()
    {
        ["clear"] = new(), ["calm"] = new(Wind: 0.4f), ["breezy"] = new(Cloud: 0.25f, Wind: 8), ["overcast"] = new(Cloud: 0.9f, Wind: 5), ["drizzle"] = new(0.25f, 0.18f, 0.85f, 3), ["rain"] = new(0.65f, 0.16f, 1, 7),
        ["storm"] = new(1, 0.28f, 1, 15, 230), ["fog"] = new(0, 1, 0.75f, 1.2f), ["haze"] = new(0, 0.4f, 0.4f, 2), ["gale"] = new(0, 0, 0.55f, 18),
    };
    /// <summary>Reads "rain", or "rain 14 180" with its own wind and direction.</summary>
    public static Conditions Read(string s)
    {
        var p = s.Split(' ', StringSplitOptions.RemoveEmptyEntries); var k = p.Length > 0 && Named.TryGetValue(p[0], out var found) ? found : new Conditions(); float F(int i, float or) => p.Length > i ? float.Parse(p[i], CultureInfo.InvariantCulture) : or;
        return k with { Wind = F(1, k.Wind), From = F(2, k.From) };
    }
    /// <summary>Where the wind blows to, on the ground, in metres a second.</summary>
    public Vector2 Blow => new Vector2(-MathF.Sin(Mathf.DegToRad(From)), MathF.Cos(Mathf.DegToRad(From))) * Wind;
}

/// <summary>
/// Rain, wet ground, fog and wind, as a picture. What weather does to flights is in sim/Field/Sky.cs.
/// Set Target and the sky changes over to it. "--weather rain" starts the game with one, see <see cref="Conditions.Named"/>.
/// </summary>
public partial class Weather : Node3D
{
    public Conditions Target = new();
    public Conditions Now { get; private set; } = new();
    /// <summary>How wet the ground is. It takes a while to get wet, and longer to dry.</summary>
    public float Wet { get; private set; }
    public Vector2 Wind { get; private set; } = new Conditions().Blow;
    /// <summary>A building shown without its roof, which rain and fog leave alone: left, top, right, bottom.</summary>
    public Vector4 Roof { set { drops.SetShaderParameter("roof", value); foreach (var s in sheets) s.SetShaderParameter("roof", value); } }
    Vector2 blown; readonly ShaderMaterial drops = new() { Shader = GD.Load<Shader>("res://shaders/rain.gdshader") }; readonly List<ShaderMaterial> sheets = []; readonly List<MeshInstance3D> banks = []; MultiMeshInstance3D falling = null!;
    const int Drops = 9000;

    public override void _Ready()
    {
        var everywhere = new Aabb(new(-4000, -100, -4000), new(8000, 1000, 8000)); var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new QuadMesh { Size = new(1, 1), Material = drops }, InstanceCount = Drops };
        var data = new float[Drops * 16]; var rng = new Random(4);
        for (int i = 0; i < Drops; i++) { data[i * 16] = data[i * 16 + 5] = data[i * 16 + 10] = 1; for (int k = 12; k < 16; k++) data[i * 16 + k] = rng.NextSingle(); }
        mm.Buffer = data; falling = new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = everywhere, Visible = false }; AddChild(falling); drops.RenderPriority = 3;
        for (int i = 0; i < 3; i++)
        {
            var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/mist.gdshader"), RenderPriority = 2 }; m.SetShaderParameter("layer", (float)i); sheets.Add(m);
            var b = new MeshInstance3D { Mesh = new PlaneMesh { Size = new(3600, 3000) }, Position = new(100, 2.2f + i * 4.5f, 0), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false }; AddChild(b); banks.Add(b);
        }
        if (Main.Args.TryGetValue("weather", out var w)) Jump(Conditions.Read(w)); Send();
    }

    /// <summary>Changes over at once, ground and all.</summary>
    public void Jump(Conditions s) { Target = Now = s; Wind = s.Blow; Wet = Mathf.Clamp(s.Rain * 1.8f, 0, 1); }

    /// <summary>The colors rain and fog have in this light.</summary>
    public void Tint(Color fog, Color rain) { foreach (var s in sheets) s.SetShaderParameter("tone", fog); drops.SetShaderParameter("tone", rain); }

    public override void _Process(double delta)
    {
        float dt = (float)delta, k = 1 - MathF.Exp(-dt / 6); float L(float a, float b) => MathF.Abs(a - b) < 0.002f ? b : Mathf.Lerp(a, b, k);
        Now = new(L(Now.Rain, Target.Rain), L(Now.Fog, Target.Fog), L(Now.Cloud, Target.Cloud), L(Now.Wind, Target.Wind), Target.From); Wind = Wind.Lerp(Target.Blow, k);
        float want = Mathf.Clamp(Now.Rain * 1.8f, 0, 1); Wet = Mathf.MoveToward(Wet, want, dt / (want > Wet ? 18 : 70));
        blown += Wind * dt; if (blown.LengthSquared() > 9e7f) blown = Vector2.Zero;      // far enough to lose precision, after some hours
        Send();
    }
    void Send()
    {
        falling.Visible = Now.Rain > 0.01f; foreach (var b in banks) b.Visible = Now.Fog > 0.02f;
        RenderingServer.GlobalShaderParameterSet("rain", Now.Rain); RenderingServer.GlobalShaderParameterSet("wet", Wet); RenderingServer.GlobalShaderParameterSet("mist", Now.Fog);
        RenderingServer.GlobalShaderParameterSet("wind", Wind); RenderingServer.GlobalShaderParameterSet("blown", blown);
    }
}
