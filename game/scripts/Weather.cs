using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace AirportGame;

/// <summary>What the sky is doing. Shares run from 0 to 1, wind is in metres a second and From is where it comes from, in degrees: 270 is west.</summary>
public readonly record struct Conditions(float Rain = 0, float Fog = 0, float Cloud = 0, float Wind = 3, float From = 250)
{
    /// <summary>A clear day with a light wind. Without this, new() would mean all zeros, and so no wind at all.</summary>
    public Conditions() : this(0, 0, 0, 3, 250) { }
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
    Vector2 blown; readonly ShaderMaterial drops = Look("rain", 3), veil = Look("rain", 3), crowns = Look("splash", 2), litter = Look("gust", 0); readonly List<ShaderMaterial> sheets = []; readonly List<MeshInstance3D> banks = []; MultiMeshInstance3D falling = null!, distant = null!, splashes = null!, leaves = null!;
    static ShaderMaterial Look(string name, int priority) => new() { Shader = GD.Load<Shader>($"res://shaders/{name}.gdshader"), RenderPriority = priority };
    /// <summary>Most drops near the camera, further away, and splashes. Lower qualities show a share of them.</summary>
    const int Near = 18000, Far = 26000, Splashes = 7000;
    /// <summary>Lamps on poles that light the rain.</summary>
    public readonly List<IReadOnlyList<(Vector3 at, float reach, Color light)>> Lamps = [];

    /// <summary>Which tiles have a roof over them, though it isn't shown. Rain and fog leave them alone. All other tiles count as hard ground.</summary>
    public void Shelter(bool[] roofed, int w, int h)
    {
        Shelter(Array.ConvertAll(roofed, r => r ? (byte)255 : (byte)64), w, h, Vector2.Zero, 1);
        foreach (var s in sheets) s.SetShaderParameter("roof", new Vector4(0, 0, w, h));
    }
    /// <summary>The same for buildings that stand alone: their outlines in metres, seen from above.</summary>
    public void Shelter(List<Rect2> roofed)
    {
        const float dot = 0.25f; if (roofed.Count == 0) { Shelter(new byte[1], 1, 1, Vector2.Zero, 1); return; }
        var all = roofed[0]; foreach (var r in roofed) all = all.Merge(r); all = all.Grow(1); int w = Mathf.CeilToInt(all.Size.X / dot), h = Mathf.CeilToInt(all.Size.Y / dot); var map = new byte[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { var p = all.Position + new Vector2(x + 0.5f, y + 0.5f) * dot; foreach (var r in roofed) if (r.HasPoint(p)) map[y * w + x] = 255; }
        Shelter(map, w, h, all.Position, dot);
    }
    void Shelter(byte[] map, int w, int h, Vector2 from, float dot)
    {
        roofs = ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.R8, map)); roofFrom = from; roofSize = new Vector2(w, h) * dot; foreach (var m in followers) Tell(m);
    }
    void Tell(ShaderMaterial m) { m.SetShaderParameter("shelter", roofs!); m.SetShaderParameter("shelter_from", roofFrom); m.SetShaderParameter("shelter_size", roofSize); m.SetShaderParameter("unroofed", unroofed); }
    /// <summary>How far the roofs are hidden, from 0 to 1. While they are, rain and fog in front of the rooms are hidden too.</summary>
    public float Unroofed { set { if (unroofed == value) return; unroofed = value; foreach (var m in followers) m.SetShaderParameter("unroofed", value); } }
    float unroofed = 1;
    /// <summary>Thunderstorms. Nothing flashes until Lightning.Amount is set.</summary>
    public readonly Lightning Lightning = new();
    /// <summary>Raised when a flash is drawn: where it was, x and z in metres and often kilometres away, and how strong from 0 to 1. Thunder follows it.</summary>
    public static event Action<Vector2, float>? Flashed;
    public static void Tell(Vector2 at, float strength) => Flashed?.Invoke(at, strength);
    readonly List<ShaderMaterial> followers = []; ImageTexture? roofs; Vector2 roofFrom, roofSize;
    /// <summary>Tells a shader that includes shelter.gdshaderinc where the roofs are, now and later.</summary>
    public void Follow(ShaderMaterial m) { followers.Add(m); if (roofs is not null) Tell(m); }

    BoxBatch spray = null!; readonly List<(Vector3 at, float size, float thick)> thrown = []; float turn;
    /// <summary>The game is paused, so nothing throws up water.</summary>
    public bool Still;
    /// <summary>Water thrown up behind something that rolls over wet ground. Call it every frame.</summary>
    /// <param name="back">How far behind the middle its wheels are.</param>
    public void Spray(Vector3 at, Vector2 face, float speed, float back = 2, float size = 1)
    {
        float k = Wet * Mathf.Clamp((speed - 2) / 12, 0, 1); if (k < 0.03f || Still || Graphics.Rain == Quality.Low) return; face = face.Normalized(); var side = new Vector2(-face.Y, face.X); float trail = (2 + speed * 0.35f) * size;
        for (int i = 0; i < 12; i++)
        {
            float age = (turn * 1.7f + i * 0.618f) % 1, off = (i % 2 == 0 ? 0.8f : -0.8f) * size * (1 + age * 0.5f); var p = -face * (back + age * trail) + side * off;
            thrown.Add((at + new Vector3(p.X, (0.15f + age * 0.55f) * size, p.Y), (0.35f + age * 0.9f) * size, k * 0.30f * (1 - age) * MathF.Min(1, age * 8)));
        }
    }
    public void Ground(Paving p) => p.Follow(crowns);

    public override void _Ready()
    {
        AddChild(Lightning); followers.AddRange([drops, veil, crowns, litter]); spray = BoxBatch.Make(this, shadows: false, shader: "puff", flat: true); spray.Layers = Graphics.Unmirrored;
        veil.SetShaderParameter("box", new Vector3(230, 80, 230)); veil.SetShaderParameter("ahead", 95f); veil.SetShaderParameter("tall", 2.2f); veil.SetShaderParameter("wide", 0.02f); veil.SetShaderParameter("solid", 0.5f);
        falling = Many(Near, drops, 4); distant = Many(Far, veil, 5); splashes = Many(Splashes, crowns, 6); leaves = Many(700, litter, 7);
        for (int i = 0; i < 3; i++)
        {
            var m = Look("mist", 2); m.SetShaderParameter("layer", (float)i); sheets.Add(m); followers.Add(m);
            var b = new MeshInstance3D { Mesh = new PlaneMesh { Size = new(3600, 3000) }, Position = new(100, 2.2f + i * 4.5f, 0), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, Layers = Graphics.Unmirrored }; AddChild(b); banks.Add(b);
        }
        if (Main.Args.TryGetValue("weather", out var w)) Jump(Conditions.Read(w)); Share(); Graphics.Changed += Share; Send();
    }
    public override void _ExitTree() => Graphics.Changed -= Share;
    MultiMeshInstance3D Many(int n, ShaderMaterial look, int seed)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new QuadMesh { Size = new(1, 1), Material = look }, InstanceCount = n }; var data = new float[n * 16]; var rng = new Random(seed);
        for (int i = 0; i < n; i++) { data[i * 16] = data[i * 16 + 5] = data[i * 16 + 10] = 1; for (int k = 12; k < 16; k++) data[i * 16 + k] = rng.NextSingle(); }
        mm.Buffer = data; var node = new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(new(-4000, -100, -4000), new(8000, 1000, 8000)), Visible = false, Layers = Graphics.Unmirrored }; AddChild(node); return node;
    }
    void Share()
    {
        float k = Graphics.Rain switch { Quality.Low => 0.3f, Quality.Medium => 0.55f, Quality.High => 0.8f, _ => 1 };
        falling.Multimesh.VisibleInstanceCount = (int)(Near * k); distant.Multimesh.VisibleInstanceCount = Graphics.Rain == Quality.Low ? 0 : (int)(Far * k); splashes.Multimesh.VisibleInstanceCount = Graphics.Rain == Quality.Low ? 0 : (int)(Splashes * k);
    }

    /// <summary>Changes over at once, ground and all.</summary>
    public void Jump(Conditions s) { Target = Now = s; Wind = s.Blow; Wet = Mathf.Clamp(s.Rain * 1.8f, 0, 1); }

    /// <summary>The colors rain and fog have in this light.</summary>
    public void Tint(Color fog, Color rain) { foreach (var s in sheets) s.SetShaderParameter("tone", fog); foreach (var m in new[] { drops, veil, crowns }) m.SetShaderParameter("tone", rain); }

    public override void _Process(double delta)
    {
        float dt = (float)delta, k = 1 - MathF.Exp(-dt / 6); float L(float a, float b) => MathF.Abs(a - b) < 0.002f ? b : Mathf.Lerp(a, b, k);
        Now = new(L(Now.Rain, Target.Rain), L(Now.Fog, Target.Fog), L(Now.Cloud, Target.Cloud), L(Now.Wind, Target.Wind), Target.From); Wind = Wind.Lerp(Target.Blow, k);
        float want = Mathf.Clamp(Now.Rain * 1.8f, 0, 1); Wet = Mathf.MoveToward(Wet, want, dt / (want > Wet ? 18 : 70));
        blown += Wind * dt; if (blown.LengthSquared() > 9e7f) blown = Vector2.Zero;      // far enough to lose precision, after some hours
        Send(dt);
    }
    void Send(float pass = 0)
    {
        bool wet = Now.Rain > 0.01f; falling.Visible = distant.Visible = wet; LightShafts.Hazy = wet || Now.Fog > 0.05f; foreach (var b in banks) b.Visible = Now.Fog > 0.02f && Graphics.Fog >= Quality.Medium;
        if (wet && GetViewport().GetCamera3D() is { } cam)
        {   // splashes where the camera looks, and light from the lamps nearest to it
            var at = cam.GlobalPosition; var look = -cam.GlobalBasis.Z; float to = look.Y < -0.05f ? MathF.Min(at.Y / -look.Y, 70) : 70; var focus = at + look * to; splashes.Visible = at.DistanceTo(focus with { Y = 0 }) < 125 && at.Y < 110;
            crowns.SetShaderParameter("focus", new Vector3(focus.X, Mathf.Clamp(to * 1.5f, 26, 110), focus.Z));
            if (LightPools.Dark)
            {
                near.Clear(); foreach (var list in Lamps) foreach (var l in list) near.Add(l); near.Sort((a, b) => a.at.DistanceSquaredTo(focus).CompareTo(b.at.DistanceSquaredTo(focus))); int n = Math.Min(24, near.Count);
                for (int i = 0; i < n; i++) { var (p, reach, c) = near[i]; places[i] = new(p.X, p.Y, p.Z, reach); c = c.SrgbToLinear(); tones[i] = new(c.R, c.G, c.B); }
                foreach (var m in new[] { drops, veil }) { m.SetShaderParameter("lamp_at", places); m.SetShaderParameter("lamp_tone", tones); m.SetShaderParameter("lamps", n); }
            }
            else foreach (var m in new[] { drops, veil }) m.SetShaderParameter("lamps", 0);
        }
        else splashes.Visible = false;
        leaves.Visible = Wind.Length() > 5 && Graphics.Rain >= Quality.Medium && GetViewport().GetCamera3D() is not null;
        if (leaves.Visible) { var c = GetViewport().GetCamera3D(); var look = -c.GlobalBasis.Z; float to = look.Y < -0.05f ? MathF.Min(c.GlobalPosition.Y / -look.Y, 80) : 60; var at = c.GlobalPosition + look * to; litter.SetShaderParameter("focus", new Vector3(at.X, Mathf.Clamp(to * 2, 40, 130), at.Z)); leaves.Visible = to < 160; }
        Lightning.Step(pass, Still); turn += pass; spray.Begin(); foreach (var (p, size, thick) in thrown) spray.Add(p, Vector3.One * size, new Color(0.80f, 0.84f, 0.88f, thick)); spray.End(); thrown.Clear();
        RenderingServer.GlobalShaderParameterSet("rain", Now.Rain); RenderingServer.GlobalShaderParameterSet("wet", Wet); RenderingServer.GlobalShaderParameterSet("mist", Now.Fog);
        RenderingServer.GlobalShaderParameterSet("wind", Wind); RenderingServer.GlobalShaderParameterSet("blown", blown);
    }
    readonly List<(Vector3 at, float reach, Color light)> near = []; readonly Vector4[] places = new Vector4[24]; readonly Vector3[] tones = new Vector3[24];
}
