using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>
/// What there is beyond the airport: hills, hazy mountains and one town to the north. Only scenery. Nothing here is near where planes
/// fly, and the hills stay low to the east and west, where runways point. The town grows with TownSize, always from the same plan, so
/// what stood in the small town still stands at the edge of the big city. Two shapes of ground, four of building, few draw calls.
/// </summary>
public partial class Horizon : Node3D
{
    static readonly Vector2 Middle = new(150, -80), Town = new(330, -1620);
    const float TownRoom = 1000;
    int size = -1; readonly Dictionary<string, (MultiMeshInstance3D node, List<float> data)> shapes = []; LightPoints lamps = null!; MeshInstance3D glow = null!; ShaderMaterial glowLook = null!;

    /// <summary>
    /// 0 no town, 1 a village (recreational airfield), 2 a small town (executive), 3 a town with a center (regional), 4 a city
    /// (national), 5 a city with skyscrapers (international), 6 a big city (hub). Set it whenever the airport reaches a new stage.
    /// </summary>
    public int TownSize { get => size; set { value = Math.Clamp(Main.Args.TryGetValue("town", out var t) && int.TryParse(t, out var n) ? n : value, 0, 6); if (size == value) return; size = value; if (IsInsideTree()) Build(); } }

    public override void _Ready()
    {
        AddChild(new MeshInstance3D { Mesh = Hills(), MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/hills.gdshader") }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/town.gdshader") };
        foreach (var (name, mesh) in new (string, Mesh)[] { ("box", Block(false)), ("house", Block(true)), ("ball", new SphereMesh { RadialSegments = 7, Rings = 4 }), ("cone", new CylinderMesh { TopRadius = 0, BottomRadius = 0.5f, Height = 1, RadialSegments = 8, Rings = 0 }) })
        {
            var node = new MultiMeshInstance3D { Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = mesh }, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(new(Town.X - TownRoom, -5, Town.Y - TownRoom), new(TownRoom * 2, 420, TownRoom * 2)) };
            AddChild(node); shapes[name] = (node, []);
        }
        lamps = LightPoints.Make(this); lamps.CustomAabb = shapes["box"].node.CustomAabb;
        glow = new MeshInstance3D { Mesh = new QuadMesh { Size = new(2, 1) }, MaterialOverride = glowLook = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/town_glow.gdshader"), RenderPriority = -1 }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Graphics.Unmirrored };
        AddChild(glow); if (size < 0) TownSize = 1; else Build();
    }

    public void SetNight(float night) { lamps.Visible = night > 0.05f; glow.Visible = night > 0.05f && size > 0; }

    static float Hash(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ h >> 13) * 1274126177; return ((h ^ h >> 16) & 0xffffff) / 16777216f; }
    static float Noise(float x, float y)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float a = x - i, b = y - j; a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b);
        return Mathf.Lerp(Mathf.Lerp(Hash(i, j), Hash(i + 1, j), a), Mathf.Lerp(Hash(i, j + 1), Hash(i + 1, j + 1), a), b);
    }
    static float Rough(float x, float y, int n) { float s = 0, k = 0.5f; for (int i = 0; i < n; i++) { s += Noise(x, y) * k; x = x * 2.03f + 17; y = y * 2.03f - 9; k *= 0.5f; } return s; }
    static float Ridge(float x, float y) { float s = 0, k = 0.5f, w = 1; for (int i = 0; i < 5; i++) { float n = 1 - MathF.Abs(Noise(x, y) * 2 - 1); n *= n; s += n * k * w; w = Mathf.Clamp(n * 1.6f, 0, 1); x = x * 2.1f + 31; y = y * 2.1f - 13; k *= 0.5f; } return s; }

    /// <summary>How high the land is. Flat round the airport and under the town.</summary>
    static float Height(float x, float z)
    {
        var p = new Vector2(x, z) - Middle; float r = p.Length(), side = MathF.Abs(p.Y) / MathF.Max(r, 1), open = Mathf.Lerp(0.10f, 1, Mathf.SmoothStep(0.12f, 0.50f, side));
        float hills = Mathf.SmoothStep(1450, 2500, r) * (Rough(x / 620, z / 620, 4) * 150 - 22) * Mathf.SmoothStep(TownRoom * 0.75f, TownRoom * 1.5f, p.DistanceTo(Town - Middle));
        float peaks = Mathf.SmoothStep(3000, 4700, r) * (Ridge(x / 1900 + 5, z / 1900) * 820 + 40) * (0.42f + 0.62f * Noise(x / 2600 + 3, z / 2600 + 8)) * (p.Y < 0 ? 1 : 0.55f);
        return MathF.Max(-3, hills + peaks) * open - 3 * (1 - Mathf.SmoothStep(1450, 1650, r));
    }

    static ArrayMesh Hills()
    {
        const int Around = 300, Out = 44; var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); st.SetSmoothGroup(0);
        for (int j = 0; j < Out; j++) for (int i = 0; i < Around; i++)
        {
            float a = i * Mathf.Tau / Around, k = j / (Out - 1f), r = 1450 + 4700 * (0.45f * k + 0.55f * k * k); float x = Middle.X + MathF.Cos(a) * r, z = Middle.Y + MathF.Sin(a) * r, e = 12;
            st.SetNormal(new Vector3(Height(x - e, z) - Height(x + e, z), e * 2, Height(x, z - e) - Height(x, z + e)).Normalized()); st.AddVertex(new(x, Height(x, z), z));
        }
        for (int j = 0; j < Out - 1; j++) for (int i = 0; i < Around; i++)
        {
            int a = j * Around + i, b = j * Around + (i + 1) % Around, c = a + Around, d = b + Around;
            st.AddIndex(a); st.AddIndex(d); st.AddIndex(b); st.AddIndex(a); st.AddIndex(c); st.AddIndex(d);
        }
        return st.Commit();
    }

    /// <summary>A block one metre each way that stands on the ground, or a house with a pitched roof.</summary>
    static ArrayMesh Block(bool roof)
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); float e = roof ? 0.58f : 1;
        void Face(bool top, params Vector3[] p) { var n = (p[2] - p[0]).Cross(p[1] - p[0]).Normalized(); for (int i = 1; i < p.Length - 1; i++) foreach (var v in new[] { p[0], p[i], p[i + 1] }) { st.SetNormal(n); st.SetUV(new(top ? 1 : 0, 0)); st.AddVertex(v); } }
        Vector3 V(float x, float y, float z) => new(x * 0.5f, y, z * 0.5f);
        Face(false, V(-1, 0, 1), V(-1, e, 1), V(1, e, 1), V(1, 0, 1)); Face(false, V(1, 0, -1), V(1, e, -1), V(-1, e, -1), V(-1, 0, -1));
        Face(false, V(1, 0, 1), V(1, e, 1), V(1, e, -1), V(1, 0, -1)); Face(false, V(-1, 0, -1), V(-1, e, -1), V(-1, e, 1), V(-1, 0, 1));
        if (!roof) Face(true, V(-1, 1, 1), V(-1, 1, -1), V(1, 1, -1), V(1, 1, 1));
        else
        {
            Face(true, V(-1.12f, e, 1.12f), V(-1.12f, 1, 0), V(1.12f, 1, 0), V(1.12f, e, 1.12f)); Face(true, V(1.12f, e, -1.12f), V(1.12f, 1, 0), V(-1.12f, 1, 0), V(-1.12f, e, -1.12f));
            Face(false, V(1, e, 1), V(1, 1, 0), V(1, e, -1)); Face(false, V(-1, e, -1), V(-1, 1, 0), V(-1, e, 1));
        }
        return st.Commit();
    }

    static readonly Color[] Homes = [new("e6dfcf"), new("d9cbb0"), new("c4cccb"), new("e9e6dd"), new("b98d74"), new("cfc3a4")], Stone = [new("b9b1a3"), new("a3785f"), new("c9c3b6"), new("8e8f90"), new("b48e72"), new("d4cdbf")], Glass = [new("5f7d92"), new("4c6a80"), new("7c909c"), new("3f5564"), new("86999b")];

    void Build()
    {
        foreach (var s in shapes.Values) s.data.Clear(); lamps.Begin();
        float[] reach = [0, 210, 340, 500, 660, 820, 960], tall = [0, 7, 15, 34, 78, 180, 270], core = [1, 60, 90, 130, 175, 230, 300];
        const float Turn = 0.32f, Step = 68; float cos = MathF.Cos(Turn), sin = MathF.Sin(Turn); int n = 0;
        Vector3 Place(float u, float v) { float x = Town.X + u * cos - v * sin, z = Town.Y + u * sin + v * cos; return new(x, MathF.Max(0, Height(x, z)), z); }
        // Kind, for the shader: 0 home, 1 stone or brick, 2 glass, 3 plain, without windows
        void Put(string shape, Vector3 at, float w, float h, float d, Color c, int kind, float seed, float yaw = Turn)
        { c = c.SrgbToLinear(); float k = MathF.Cos(yaw), s = MathF.Sin(yaw); shapes[shape].data.AddRange([k * w, 0, s * d, at.X, 0, h, 0, at.Y, -s * w, 0, k * d, at.Z, c.R, c.G, c.B, 1, kind, seed, h, 0]); }
        if (size > 0)
        {
            int blocks = (int)(reach[size] / Step) + 1;
            for (int i = -blocks; i <= blocks; i++) for (int j = -blocks; j <= blocks; j++)
            {
                float u = i * Step, v = j * Step, far = MathF.Sqrt(u * u + v * v); float r(int k) => Hash(i * 31 + k * 7 + 500, j * 17 + k * 13 + 900);
                if (far > reach[size] * (0.72f + r(0) * 0.36f) || i == 0 && j == 0 || r(1) < 0.10f + 0.30f * far / reach[size]) continue;      // the square in the middle stays green
                float up = tall[size] * MathF.Exp(-far * far / (core[size] * core[size])) * (0.35f + 0.75f * r(2)); if (size >= 5 && far < reach[size] * 0.6f && Hash(i + 40, j - 70) > 0.965f) up = MathF.Max(up, tall[size] * 0.33f);
                if (far > Step * 1.2f || size > 2) lamps.Add(Place(u - Step / 2, v - Step / 2) + new Vector3(0, 7, 0), new("ffc27a"), 1.2f, 0.8f);
                if (up < 9)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        float a = r(k + 10), b = r(k + 20); if (a < 0.14f) continue; var at = Place(u + (k % 2 * 2 - 1) * 15 + (b - 0.5f) * 7, v + (k / 2 * 2 - 1) * 15 + (a - 0.5f) * 7);
                        Put("house", at, 11 + b * 4, 7 + a * 2.5f, 9 + a * 2, Homes[(int)(b * 5.99f)], 0, a, Turn + (r(k + 30) < 0.5f ? 0 : Mathf.Pi / 2));
                        float t = 5 + b * 5; Put("ball", at + new Vector3(9 + a * 4, t * 0.45f, 8 - b * 14), t, t * 1.15f, t, new Color("4d6b34").Lerp(new("6f7f3e"), a), 3, b); n++;
                    }
                }
                else if (up < 34)
                {   // blocks along the street, side by side
                    for (int k = 0; k < 2; k++) { float a = r(k + 10), h = MathF.Max(8, up * (0.7f + a * 0.5f)); Put("box", Place(u + (k * 2 - 1) * 13.5f, v), 25, h, 36 + a * 12, Stone[(int)(a * 5.99f)], 1, r(k + 15)); }
                }
                else
                {   // towers step in as they rise
                    float a = r(10), w = 30 + a * 14; var at = Place(u, v); bool glass = r(11) > 0.42f; var c = glass ? Glass[(int)(r(12) * 4.99f)] : Stone[(int)(r(12) * 5.99f)]; int kind = glass ? 2 : 1;
                    Put("box", at, 50, 12, 50, Stone[(int)(a * 5.99f)], 1, a);
                    if (r(13) < 0.5f) Put("box", at, w, up, w * (0.8f + r(14) * 0.4f), c, kind, a);
                    else { Put("box", at, w, up * 0.62f, w, c, kind, a); Put("box", at, w * 0.78f, up * 0.86f, w * 0.78f, c, kind, a + 0.1f); Put("box", at, w * 0.55f, up, w * 0.55f, c, kind, a + 0.2f); }
                    if (up > 120) { if (r(15) > 0.45f) Put("cone", at + new Vector3(0, up + 14, 0), 5, 32, 5, new("9aa2a8"), 3, a); lamps.Add(at + new Vector3(0, up + 3, 0), new("ff3020"), 2.2f, 1.2f, 0.45f, 0.55f, a); }
                }
            }
            // A church, and a water tower until the town is too grand for one
            var church = Place(38, 4); Put("house", church, 14, 13, 26, new("ece8de"), 0, 0.3f); Put("box", church + new Vector3(-3, 0, -15), 6, 17, 6, new("ece8de"), 3, 0.5f); Put("cone", church + new Vector3(-3, 23, -15), 7, 13, 7, new("5a6066"), 3, 0.5f);
            if (size < 5) { var water = Place(-reach[size] * 0.75f, 60); Put("box", water, 3, 24, 3, new("c9d3d6"), 3, 0.1f); Put("ball", water + new Vector3(0, 28, 0), 15, 12, 15, new("c9d3d6"), 3, 0.1f); lamps.Add(water + new Vector3(0, 35, 0), new("ff3020"), 1.6f, 1, 0.45f, 0.55f, 0); }
        }
        foreach (var (node, data) in shapes.Values) { node.Multimesh.InstanceCount = data.Count / 20; node.Visible = data.Count > 0; if (data.Count > 0) node.Multimesh.Buffer = data.ToArray(); }
        lamps.End(); float k2 = size / 6f; glow.Position = new(Town.X, 0, Town.Y - 300); glow.Scale = new(500 + 1500 * k2, 160 + 620 * k2, 1); glowLook.SetShaderParameter("strength", 0.05f + k2 * 0.26f);
    }

    /// <summary>Hedges and woods between the airfield and the hills, for airports without a countryside of their own.</summary>
    public void Farmland(Rect2 land)
    {
        var s = new Scatter(400, 1900, false); AddChild(s); var rng = new Random(5); float F() => rng.NextSingle(); string[] kinds = ["tree1", "tree1", "tree2", "tree3"]; s.Begin();
        void Tree(float x, float z, bool bush = false) { if (land.Grow(60).HasPoint(new(x, z)) || new Vector2(x, z).DistanceTo(Town) < 600) return; s.Add(bush ? "bush" : kinds[rng.Next(4)], x, z, F() * 6.3f, bush ? 1.3f : 0.75f + F() * 0.6f, new Color("ffffff").Lerp(new("ffe3a8"), F() * F()).Darkened(F() * 0.2f), 0.85f + F() * 0.35f); }
        for (float x = land.End.X - 190 * 13; x < land.End.X + 190 * 7; x += 190) for (float z = -1200; z < 1000; z += 9) if (F() < 0.45f) Tree(x + F() * 3, z, F() < 0.65f);
        for (float z = land.Position.Y - 130 * 8; z < land.Position.Y + 130 * 10; z += 130) for (float x = -1500; x < 1900; x += 9) if (F() < 0.45f) Tree(x, z + F() * 3, F() < 0.65f);
        for (int w = 0; w < 26; w++) { float x = -1400 + F() * 3100, z = F() < 0.7f ? land.Position.Y - 120 - F() * 800 : land.End.Y + 120 + F() * 600, a = 60 + F() * 130, b = 30 + F() * 50; for (int k = 0; k < 110; k++) { float t = F() * Mathf.Tau, q = MathF.Sqrt(F()); Tree(x + MathF.Cos(t) * q * a, z + MathF.Sin(t) * q * b); } }
        s.End();
    }
}
