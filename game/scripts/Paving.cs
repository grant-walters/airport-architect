using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace AirportGame;

public enum Surface { Runway, Taxiway, Apron, Road, Dirt, Gravel }

/// <summary>
/// The ground and everything paved on it. Surfaces are filled in on a grid of 1 metre squares, in any shape, and the shader
/// works out rounded corners, shoulders and edge lines from how far each point is from an edge. Lines and numbers are painted on top.
/// </summary>
public partial class Paving : Node3D
{
    // The part of the world that can be paved, in metres.
    const int X0 = -440, Z0 = -240, W = 1200, H = 380;
    readonly bool[][] filled = [new bool[W * H], new bool[W * H], new bool[W * H], new bool[W * H], new bool[W * H], new bool[W * H]];
    /// <summary>How rounded taxiway corners are, inside and outside. A taxiway has to be wider than twice the second.</summary>
    public float Inner = 15, Outer = 10;
    Task<(byte[] edges, byte[]? soil)>? working; bool again;
    readonly ShaderMaterial ground = new() { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };
    public ShaderMaterial Ground => ground;
    readonly MeshInstance3D paint = new() { Layers = Graphics.Unmirrored, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    readonly List<Vector3> at = []; readonly List<Color> colors = []; readonly List<int> order = [];
    readonly float[][] depth = [[], [], [], [], [], []];

    public override void _Ready()
    {
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new(5000, 4000) }, Position = new(100, -0.02f, 0), MaterialOverride = ground, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        paint.MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/paint.gdshader") };
        AddChild(paint);
        ground.SetShaderParameter("area", new Vector4(X0, Z0, W, H));
    }

    /// <summary>Surrounds an airfield with farmland, and lets the public road run on to the horizon.</summary>
    public void Country(Rect2 land, float road) { ground.SetShaderParameter("country", true); ground.SetShaderParameter("land", new Vector4(land.Position.X, land.Position.Y, land.End.X, land.End.Y)); ground.SetShaderParameter("road", road); }

    readonly List<ShaderMaterial> followers = [];
    /// <summary>Tells another material what is paved, now and after every change.</summary>
    public void Follow(ShaderMaterial m) { followers.Add(m); m.SetShaderParameter("area", new Vector4(X0, Z0, W, H)); if (ground.GetShaderParameter("edges") is { VariantType: not Variant.Type.Nil } e) m.SetShaderParameter("edges", e); }

    public void Begin() { foreach (var f in filled) Array.Clear(f); at.Clear(); colors.Clear(); order.Clear(); }

    /// <summary>Paves a rectangle. Pieces that touch become one surface.</summary>
    public void Fill(Surface s, float x0, float z0, float x1, float z1)
    {
        int a = Math.Clamp((int)MathF.Round(MathF.Min(x0, x1)) - X0, 0, W), b = Math.Clamp((int)MathF.Round(MathF.Max(x0, x1)) - X0, 0, W);
        int c = Math.Clamp((int)MathF.Round(MathF.Min(z0, z1)) - Z0, 0, H), d = Math.Clamp((int)MathF.Round(MathF.Max(z0, z1)) - Z0, 0, H);
        for (int z = c; z < d; z++) Array.Fill(filled[(int)s], true, z * W + a, b - a);
    }

    /// <summary>How far inside a surface a place is, in metres. Negative outside. Ready after End.</summary>
    public float Depth(Surface s, float x, float z)
    {
        int i = (int)MathF.Floor(x) - X0, k = (int)MathF.Floor(z) - Z0;
        return i < 0 || k < 0 || i >= W || k >= H ? -99 : depth[(int)s][k * W + i];
    }

    /// <summary>Paints a line of any width along some points. The alpha of the two colors is how strong it is at each end.</summary>
    public void Line(IReadOnlyList<Vector2> pts, float width, Color from, Color? to = null)
    {
        int first = at.Count, n = pts.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2 before = i > 0 ? (pts[i] - pts[i - 1]).Normalized() : Vector2.Zero, after = i < n - 1 ? (pts[i + 1] - pts[i]).Normalized() : before;
            if (i == 0) before = after;
            var along = (before + after).Normalized(); var side = new Vector2(-along.Y, along.X) * (width / 2 / MathF.Max(0.5f, along.Dot(after)));
            var c = to is { } t ? from.Lerp(t, i / (n - 1f)) : from; c = c.SrgbToLinear();
            at.Add(new(pts[i].X - side.X, 0.02f, pts[i].Y - side.Y)); at.Add(new(pts[i].X + side.X, 0.02f, pts[i].Y + side.Y)); colors.Add(c); colors.Add(c);
            if (i > 0) { int k = first + i * 2; order.AddRange([k - 2, k, k - 1, k - 1, k, k + 1]); }
        }
    }
    public void Line(float x0, float z0, float x1, float z1, float width, Color c) => Line([new(x0, z0), new(x1, z1)], width, c);

    /// <summary>Paints numbers the way runways carry them, tall and thin. They read upright when you look along "up".</summary>
    public void Number(string text, Vector2 middle, Vector2 up, float height, Color c)
    {
        var right = new Vector2(-up.Y, up.X); float w = height * 0.34f, gap = height * 0.17f, thick = height * 0.085f, x = -(text.Length * w + (text.Length - 1) * gap) / 2;
        foreach (char ch in text)
        {
            foreach (var stroke in Strokes(ch))
            {
                var pts = new List<Vector2>();
                foreach (var p in stroke) pts.Add(middle + right * (x + thick / 2 + p.X * (w - thick)) + up * ((p.Y - 0.5f) * (height - thick)));
                Line(pts, thick, c);
            }
            x += w + gap;
        }
    }

    static IEnumerable<Vector2[]> Strokes(char c)
    {
        static Vector2[] Arc(float x, float y, float rx, float ry, float from, float to)
        {
            var p = new Vector2[21];
            for (int i = 0; i < p.Length; i++) { float a = Mathf.DegToRad(Mathf.Lerp(from, to, i / 20f)); p[i] = new(x + MathF.Cos(a) * rx, y + MathF.Sin(a) * ry); }
            return p;
        }
        switch (c)
        {
            case '0': yield return [.. Arc(0.5f, 0.75f, 0.5f, 0.25f, 0, 180), .. Arc(0.5f, 0.25f, 0.5f, 0.25f, 180, 360), new(1, 0.75f), new(1, 0.77f)]; break;
            case '1': yield return [new(0.5f, -0.05f), new(0.5f, 1.05f)]; break;
            case '2': yield return [.. Arc(0.5f, 0.75f, 0.5f, 0.25f, 170, -25), new(0.06f, 0.05f)]; yield return [new(-0.1f, 0), new(1.1f, 0)]; break;
            case '3': yield return Arc(0.45f, 0.77f, 0.5f, 0.23f, 160, -90); yield return Arc(0.45f, 0.27f, 0.55f, 0.27f, 90, -160); break;
            case '4': yield return [new(0.75f, -0.05f), new(0.75f, 1.05f)]; yield return [new(0.7f, 1), new(0, 0.32f)]; yield return [new(-0.08f, 0.3f), new(1.1f, 0.3f)]; break;
            case '5': yield return [new(1, 1), new(0.05f, 1)]; yield return [new(0.05f, 1.04f), new(0.05f, 0.5f)]; yield return [new(0.05f, 0.54f), .. Arc(0.5f, 0.3f, 0.5f, 0.3f, 90, -155)]; break;
            case '6': yield return Arc(0.5f, 0.28f, 0.5f, 0.28f, 0, 365); yield return [new(0, 0.28f), new(0.02f, 0.5f), new(0.14f, 0.74f), new(0.36f, 0.92f), new(0.7f, 1)]; break;
            case '7': yield return [new(-0.1f, 1), new(1.1f, 1)]; yield return [new(1, 1), new(0.32f, -0.04f)]; break;
            case '8': yield return Arc(0.5f, 0.76f, 0.44f, 0.24f, 0, 365); yield return Arc(0.5f, 0.26f, 0.5f, 0.26f, 0, 365); break;
            case '9': yield return Arc(0.5f, 0.72f, 0.5f, 0.28f, 0, 365); yield return [new(1, 0.72f), new(0.98f, 0.5f), new(0.86f, 0.26f), new(0.64f, 0.08f), new(0.3f, 0)]; break;
        }
    }

    public void End() { Show(Work(filled)); Paint(); }

    /// <summary>Like End, but works out the edges on other cores, so building a tile at a time never makes the picture stutter.</summary>
    public void EndSoon() { Paint(); if (working is not null) { again = true; return; } var copy = Array.ConvertAll(filled, f => (bool[])f.Clone()); working = AirportSim.Background.Run(() => Work(copy)); }
    public override void _Process(double delta)
    {
        if (working is not { IsCompleted: true } done) return;
        working = null; Show(done.Result); if (again) { again = false; EndSoon(); }
    }

    (byte[], byte[]?) Work(bool[][] filled)
    {
        // Taxiway corners are rounded together with what they join, so planes get a curve onto the runway and the apron.
        var joined = new bool[W * H]; bool earth = Array.IndexOf(filled[4], true) >= 0 || Array.IndexOf(filled[5], true) >= 0;
        for (int i = 0; i < joined.Length; i++) joined[i] = filled[0][i] | filled[1][i] | filled[2][i];
        Parallel.Invoke(
            () => depth[0] = Edges(filled[0]),
            () => depth[1] = Array.IndexOf(filled[1], true) < 0 && earth ? Edges(filled[1]) : Round(joined, Inner, Outer),
            () => depth[2] = Round(filled[2], 0, 3),
            () => depth[3] = Round(filled[3], 2, 3),
            () => { if (earth) depth[4] = Round(filled[4], 6, 3.5f); },
            () => { if (earth) depth[5] = Round(filled[5], 5, 2.5f); });
        byte[] Pack(int from, int n)
        {
            var data = new Half[W * H * n];
            Parallel.For(0, H, z => { for (int i = z * W; i < z * W + W; i++) for (int k = 0; k < n; k++) data[i * n + k] = (Half)Math.Clamp(depth[from + k][i], -40, 40); });
            return System.Runtime.InteropServices.MemoryMarshal.AsBytes<Half>(data).ToArray();
        }
        return (Pack(0, 4), earth ? Pack(4, 2) : null);
    }

    void Show((byte[] edges, byte[]? soil) d)
    {
        var map = ImageTexture.CreateFromImage(Image.CreateFromData(W, H, false, Image.Format.Rgbah, d.edges)); ground.SetShaderParameter("edges", map); foreach (var m in followers) m.SetShaderParameter("edges", map);
        ground.SetShaderParameter("earthy", d.soil is not null);
        if (d.soil is not null) ground.SetShaderParameter("soil", ImageTexture.CreateFromImage(Image.CreateFromData(W, H, false, Image.Format.Rgh, d.soil)));
    }

    void Paint()
    {
        var mesh = new ArrayMesh();
        if (at.Count > 0)
        {
            var parts = new Godot.Collections.Array(); parts.Resize((int)Mesh.ArrayType.Max);
            parts[(int)Mesh.ArrayType.Vertex] = at.ToArray(); parts[(int)Mesh.ArrayType.Color] = colors.ToArray(); parts[(int)Mesh.ArrayType.Index] = order.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, parts);
        }
        paint.Mesh = mesh;
    }

    /// <summary>Fills inner corners with a curve of radius "inner" and trims outer ones to a curve of radius "outer".</summary>
    static float[] Round(bool[] m, float inner, float outer)
    {
        var d = Edges(m);
        if (inner > 0) d = Shift(d, inner);
        if (outer > 0) d = Shift(d, -outer);
        return Soften(Soften(d));
        // Growing a shape and shrinking it again leaves straight edges where they were and curves the corners.
        static float[] Shift(float[] d, float by)
        {
            var grown = new bool[d.Length];
            for (int i = 0; i < d.Length; i++) grown[i] = d[i] > -by;
            var e = Edges(grown);
            for (int i = 0; i < e.Length; i++) e[i] -= by;
            return e;
        }
    }

    static float[] Soften(float[] d)
    {
        var o = (float[])d.Clone();
        Parallel.For(1, H - 1, z =>
        {
            for (int x = 1; x < W - 1; x++)
            {
                int i = z * W + x;
                o[i] = d[i] * 0.25f + (d[i - 1] + d[i + 1] + d[i - W] + d[i + W]) * 0.125f + (d[i - W - 1] + d[i - W + 1] + d[i + W - 1] + d[i + W + 1]) * 0.0625f;
            }
        });
        return o;
    }

    /// <summary>Distance from the middle of every square to the nearest edge: positive inside, negative outside.</summary>
    static float[] Edges(bool[] m)
    {
        float[] toEmpty = Nearest(m, false), toFull = Nearest(m, true);
        for (int i = 0; i < m.Length; i++) toEmpty[i] = m[i] ? MathF.Sqrt(toEmpty[i]) - 0.5f : 0.5f - MathF.Sqrt(toFull[i]);
        return toEmpty;
    }

    /// <summary>Squared distance to the nearest square that is "want", by the parabola method of Felzenszwalb and Huttenlocher.</summary>
    static float[] Nearest(bool[] m, bool want)
    {
        const float Far = 1e6f;
        var g = new float[m.Length];
        Parallel.For(0, W, x =>
        {
            float run = 1000;
            for (int z = 0; z < H; z++) { run = m[z * W + x] == want ? 0 : run + 1; g[z * W + x] = run; }
            run = 1000;
            for (int z = H - 1; z >= 0; z--) { run = m[z * W + x] == want ? 0 : run + 1; g[z * W + x] = MathF.Min(g[z * W + x], run); }
        });
        Parallel.For(0, H, () => (new int[W], new float[W + 1], new float[W]), (z, _, t) =>
        {
            var (v, edge, f) = t; int k = 0, row = z * W;
            for (int x = 0; x < W; x++) f[x] = MathF.Min(Far, g[row + x] * g[row + x]);
            v[0] = 0; edge[0] = float.NegativeInfinity; edge[1] = float.PositiveInfinity;
            for (int q = 1; q < W; q++)
            {
                float s;
                while (true) { int p = v[k]; s = (f[q] - f[p] + (float)(q * q - p * p)) / (2 * (q - p)); if (s > edge[k]) break; k--; }
                v[++k] = q; edge[k] = s; edge[k + 1] = float.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < W; q++) { while (edge[k + 1] < q) k++; int p = v[k]; g[row + q] = (q - p) * (q - p) + f[p]; }
            return t;
        }, _ => { });
        return g;
    }
}
