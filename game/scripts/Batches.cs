using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>Sends a buffer to the graphics card only when something in it changed.</summary>
public sealed class Sent
{
    float[] last = []; int length = -1;
    public void Send(MultiMesh to, List<float> data)
    {
        var now = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data); if (now.Length == length && now.SequenceEqual(last.AsSpan(0, length))) return;
        if (last.Length < now.Length) last = new float[now.Length]; now.CopyTo(last); length = now.Length; RenderingServer.MultimeshSetBuffer(to.GetRid(), now);
    }
}

/// <summary>Draws any number of coloured boxes in one go. Most of the prototype's shapes are made of these.</summary>
public partial class BoxBatch : MultiMeshInstance3D
{
    readonly List<float> data = []; readonly Sent sent = new();
    int count, capacity;

    /// <param name="flat">Squares instead of boxes, for shaders that turn them toward the camera.</param>
    public static BoxBatch Make(Node parent, bool glow = false, bool glass = false, bool shadows = true, string? shader = null, bool flat = false)
    {
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.75f };
        if (glow) { mat.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded; mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha; }
        if (glass)
        {
            mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha; mat.Roughness = 0.08f; mat.Metallic = 0.4f;
            mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        Material look = shader is null ? mat : new ShaderMaterial { Shader = GD.Load<Shader>($"res://shaders/{shader}.gdshader") };
        var b = new BoxBatch
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = flat ? new QuadMesh { Material = look } : new BoxMesh { Material = look } },
            CastShadow = shadows && !glow && !glass ? ShadowCastingSetting.On : ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new(-2000, -10, -1500), new(5000, 500, 3000)),
        };
        parent.AddChild(b);
        return b;
    }

    public void Begin() { data.Clear(); count = 0; }

    public void Add(Vector3 center, Vector3 size, Color c) => Add(center, size, c, 1, 0);

    /// <summary>A box turned to face (fx, fz). Its own forward is -Z.</summary>
    public void Add(Vector3 center, Vector3 size, Color c, float cos, float sin)
    {
        // columns: right (x), up (y), back (z)
        data.Add(cos * size.X); data.Add(0); data.Add(sin * size.Z); data.Add(center.X);
        data.Add(0); data.Add(size.Y); data.Add(0); data.Add(center.Y);
        data.Add(-sin * size.X); data.Add(0); data.Add(cos * size.Z); data.Add(center.Z);
        data.Add(c.R); data.Add(c.G); data.Add(c.B); data.Add(c.A);
        count++;
    }

    public void End()
    {
        if (count > capacity) { capacity = Math.Max(64, count * 3 / 2); Multimesh.InstanceCount = capacity; }
        Multimesh.VisibleInstanceCount = count;
        if (count == 0) return;
        while (data.Count < capacity * 16) data.Add(0);
        sent.Send(Multimesh, data);
    }
}

/// <summary>A small model made of boxes in its own space, facing -Z, that can be stamped anywhere.</summary>
public sealed class BoxModel
{
    public readonly List<(Vector3 at, Vector3 size, Color color, bool glow)> Parts = [];
    public BoxModel Box(float x, float y, float z, float w, float h, float d, string color, bool glow = false)
    { Parts.Add((new(x, y, z), new(w, h, d), new Color(color), glow)); return this; }

    public void Stamp(BoxBatch solid, BoxBatch glow, Vector3 at, Vector2 face, Color? paint = null, float scale = 1, Color? tint = null)
    {
        // rotation that turns -Z toward face
        float l = face.Length(); if (l < 1e-4f) { face = new(0, -1); l = 1; }
        float cos = -face.Y / l, sin = -face.X / l;
        foreach (var (p, s, c, g) in Parts)
        {
            var w = new Vector3(cos * p.X + sin * p.Z, p.Y, -sin * p.X + cos * p.Z) * scale + at;
            var color = tint ?? (paint is { } pc && c.R > 0.99f && c.G < 0.01f && c.B > 0.99f ? pc : c);   // magenta = paint me
            (g ? glow : solid).Add(w, s * scale, color, cos, sin);
        }
    }
}

/// <summary>
/// Draws the crowd: a detailed figure close to the camera and a simple one far away.
///
/// People are sent to the graphics card once a simulation step, ten times a second, each with where they
/// were, where they are and how fast they walk. The card works out everything in between, so a frame with
/// no new step costs almost nothing. People near the line between the two figures are sent as both, and the
/// card shows the right one, so the camera can move a little without a new send too.
/// </summary>
public partial class PeopleView : Node3D
{
    /// <summary>Floats for each person: 12 for the transform, 4 for the color and 4 more for the shader.</summary>
    const int Size = 20, Block = 512;
    MultiMeshInstance3D near = null!, far = null!;
    ShaderMaterial nearLook = null!, farLook = null!;
    float[] nearData = [], farData = [];
    /// <summary>Where each person's stride was when last sent, and how fast it goes on from there.</summary>
    readonly float[] phase, stride;
    readonly int capacity;
    Crowd? sent; long sentVersion; Vector3 sentCamera; float since;
    /// <summary>How far, in meters, the camera can move before people have to be sent again.</summary>
    const float Slack = 4;
    public int NearCount, FarCount;
    public float DetailDistance = 70;
    /// <summary>How someone looks. May only change when the version given to Draw does.</summary>
    public Func<int, (Color shirt, bool sit, bool bag)> Look = i => (Palette[i % Palette.Length], false, i % 3 == 0);
    /// <summary>Who wears a hard hat. Nobody unless it is set.</summary>
    public Func<int, bool>? HardHat;

    public static readonly Color[] Palette =
    [
        new("c8553d"), new("2f6690"), new("e8e4d9"), new("3a5a40"), new("6d597a"), new("d9a441"), new("44576b"), new("9b2335"),
        new("7ea3b8"), new("e0b1a0"), new("242b33"), new("8a8f98"), new("5b8e7d"), new("b56576"), new("f1f1ee"), new("34516b"),
    ];

    public PeopleView() : this(6000) { }
    public PeopleView(int cap) { capacity = cap; phase = new float[cap]; stride = new float[cap]; }

    public override void _Ready()
    {
        nearLook = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/person.gdshader") }; farLook = (ShaderMaterial)nearLook.Duplicate();
        nearLook.SetShaderParameter("detailed", true); farLook.SetShaderParameter("detailed", false);
        near = Make(Figure(false), nearLook); far = Make(Figure(true), farLook);
        nearData = new float[capacity * Size]; farData = new float[capacity * Size];
        for (int i = 0; i < capacity; i++) phase[i] = i * 1.7f % 6.28f;
    }

    /// <summary>People need to know where there are roofs, for their umbrellas.</summary>
    public void Under(Weather w) { w.Follow(nearLook); w.Follow(farLook); }

    MultiMeshInstance3D Make(Mesh mesh, Material look)
    {
        mesh.SurfaceSetMaterial(0, look);
        var m = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = mesh, InstanceCount = 0 },
            CustomAabb = new Aabb(new(-600, -5, -600), new(1500, 60, 1500)),
        };
        AddChild(m);
        return m;
    }

    /// <summary>Low-poly person, 1.75 m tall, facing -Z.</summary>
    static ArrayMesh Figure(bool simple)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Tube(int part, float swing, Vector3 a, float rax, float raz, Vector3 b, float rbx, float rbz, int sides)
        {
            for (int i = 0; i < sides; i++)
            {
                float t0 = i * Mathf.Tau / sides, t1 = (i + 1) * Mathf.Tau / sides;
                Vector3 P(Vector3 c, float rx, float rz, float t) => c + new Vector3(Mathf.Cos(t) * rx, 0, Mathf.Sin(t) * rz);
                Vector3 N(float t) => new Vector3(Mathf.Cos(t), 0.15f, Mathf.Sin(t)).Normalized();
                V(P(a, rax, raz, t0), N(t0)); V(P(b, rbx, rbz, t1), N(t1)); V(P(b, rbx, rbz, t0), N(t0));
                V(P(a, rax, raz, t0), N(t0)); V(P(a, rax, raz, t1), N(t1)); V(P(b, rbx, rbz, t1), N(t1));
                V(b, Vector3.Up); V(P(b, rbx, rbz, t0), Vector3.Up); V(P(b, rbx, rbz, t1), Vector3.Up);
            }
            void V(Vector3 p, Vector3 n) { st.SetUV(new(part, swing)); st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(p); }
        }
        if (simple)
        {
            Tube(2, 0, new(0, 0, 0), 0.13f, 0.11f, new(0, 0.86f, 0), 0.17f, 0.12f, 4);
            Tube(0, 0, new(0, 0.84f, 0), 0.2f, 0.13f, new(0, 1.45f, 0), 0.23f, 0.12f, 4);
            Tube(1, 0, new(0, 1.47f, 0), 0.09f, 0.1f, new(0, 1.66f, 0), 0.1f, 0.11f, 4);
            Tube(4, 0, new(0, 1.62f, 0), 0.11f, 0.12f, new(0, 1.76f, 0), 0.07f, 0.08f, 4);
            Tube(5, 0, new(0.34f, 0.05f, 0.25f), 0.17f, 0.12f, new(0.34f, 0.6f, 0.25f), 0.17f, 0.12f, 4);
            Tube(6, 0, new(0.12f, 1.93f, -0.05f), 0.56f, 0.56f, new(0.12f, 2.17f, -0.05f), 0.03f, 0.03f, 6);
        }
        else
        {
            foreach (float s in new[] { -1f, 1f })
            {
                Tube(2, s, new(s * 0.1f, 0.0f, -0.03f), 0.065f, 0.13f, new(s * 0.1f, 0.09f, 0), 0.06f, 0.08f, 6);
                Tube(2, s, new(s * 0.1f, 0.07f, 0), 0.06f, 0.065f, new(s * 0.095f, 0.88f, 0), 0.09f, 0.1f, 6);
                Tube(3, s, new(s * 0.29f, 0.8f, 0), 0.045f, 0.05f, new(s * 0.235f, 1.42f, 0), 0.055f, 0.065f, 5);
            }
            Tube(0, 0, new(0, 0.84f, 0), 0.185f, 0.12f, new(0, 1.1f, 0), 0.17f, 0.11f, 8);
            Tube(0, 0, new(0, 1.1f, 0), 0.17f, 0.11f, new(0, 1.38f, 0), 0.22f, 0.125f, 8);
            Tube(0, 0, new(0, 1.38f, 0), 0.22f, 0.125f, new(0, 1.47f, 0), 0.1f, 0.08f, 8);
            Tube(1, 0, new(0, 1.45f, 0), 0.055f, 0.055f, new(0, 1.54f, 0), 0.06f, 0.06f, 6);
            Tube(1, 0, new(0, 1.52f, -0.01f), 0.065f, 0.075f, new(0, 1.62f, -0.01f), 0.088f, 0.105f, 8);
            Tube(1, 0, new(0, 1.62f, -0.01f), 0.088f, 0.105f, new(0, 1.71f, 0), 0.08f, 0.09f, 8);
            Tube(4, 0, new(0, 1.6f, 0.03f), 0.098f, 0.098f, new(0, 1.7f, 0.02f), 0.098f, 0.112f, 8);
            Tube(4, 0, new(0, 1.7f, 0.015f), 0.098f, 0.112f, new(0, 1.77f, 0.01f), 0.05f, 0.06f, 8);
            Tube(5, 0, new(0.36f, 0.06f, 0.25f), 0.19f, 0.13f, new(0.36f, 0.62f, 0.25f), 0.19f, 0.13f, 4);
            Tube(5, 0, new(0.36f, 0.62f, 0.25f), 0.02f, 0.02f, new(0.33f, 0.98f, 0.12f), 0.02f, 0.02f, 4);
            Tube(6, 0, new(0.2f, 1.05f, -0.12f), 0.013f, 0.013f, new(0.12f, 1.69f, -0.05f), 0.013f, 0.013f, 3);
            Tube(6, 0, new(0.12f, 1.92f, -0.05f), 0.58f, 0.58f, new(0.12f, 2.08f, -0.05f), 0.38f, 0.38f, 8);
            Tube(6, 0, new(0.12f, 2.08f, -0.05f), 0.38f, 0.38f, new(0.12f, 2.19f, -0.05f), 0.02f, 0.02f, 8);
        }
        return st.Commit();
    }

    /// <param name="alpha">How far between the last two simulation steps to draw.</param>
    /// <param name="dt">Simulated seconds since the last frame, so legs keep pace with speed settings.</param>
    /// <param name="version">Any number that changes with every step and every edit.</param>
    public void Draw(Crowd c, float alpha, Vector3 camera, float dt, long version)
    {
        bool news = c != sent || version != sentVersion;
        if (news || camera.DistanceTo(sentCamera) > Slack)
        {
            // Legs carry on from where the last frame showed them, at the new pace.
            float before = c == sent ? since : 0;
            since = news ? 0 : dt; sent = c; sentVersion = version; sentCamera = camera;
            Send(c, before, news ? dt : 0);
        }
        else since += dt;
        if (NearCount + FarCount == 0) return;
        foreach (var look in new[] { nearLook, farLook })
        {
            look.SetShaderParameter(Back, 1 - alpha); look.SetShaderParameter(Since, since);
            look.SetShaderParameter(Eye, camera); look.SetShaderParameter(Detail, DetailDistance);
        }
    }
    static readonly StringName Back = "back", Since = "since", Eye = "eye", Detail = "detail_distance";
    int[] chunkNear = [], chunkFar = [];

    void Send(Crowd c, float before, float dt)
    {
        int n = c.High, chunks = (capacity + Block - 1) / Block;
        if (chunkNear.Length < chunks) { chunkNear = new int[chunks]; chunkFar = new int[chunks]; }
        float inner = MathF.Max(0, DetailDistance - Slack), outer = DetailDistance + Slack;
        inner *= inner; outer *= outer;
        float Away(int i) { float dx = c.X[i] - sentCamera.X, dz = c.Y[i] - sentCamera.Z; return dx * dx + dz * dz + sentCamera.Y * sentCamera.Y; }
        // First count each block, so every core knows where to write.
        Parallel.For(0, chunks, k =>
        {
            int a = 0, b = 0;
            for (int i = k * Block; i < Math.Min(capacity, k * Block + Block); i++)
            {
                phase[i] = (phase[i] + stride[i] * before) % Mathf.Tau;
                if (i >= n || c.Mode[i] == Move.None || c.Hidden[i]) { stride[i] = 0; continue; }
                stride[i] = c.Pace[i] * 4.2f;
                phase[i] = (phase[i] + stride[i] * dt) % Mathf.Tau;
                float away = Away(i);
                if (away < outer) a++;
                if (away >= inner) b++;
            }
            chunkNear[k] = a; chunkFar[k] = b;
        });
        int sa = 0, sb = 0;
        for (int k = 0; k < chunks; k++) { (chunkNear[k], sa) = (sa, sa + chunkNear[k]); (chunkFar[k], sb) = (sb, sb + chunkFar[k]); }
        NearCount = sa; FarCount = sb;
        Parallel.For(0, (n + Block - 1) / Block, k =>
        {
            int a = chunkNear[k] * Size, b = chunkFar[k] * Size;
            for (int i = k * Block; i < Math.Min(n, k * Block + Block); i++)
            {
                if (c.Mode[i] == Move.None || c.Hidden[i]) continue;
                float away = Away(i);
                if (away < outer) { Write(nearData, a, c, i); a += Size; }
                if (away >= inner) { Write(farData, b, c, i); b += Size; }
            }
        });
        Upload(near.Multimesh, nearData, sa); Upload(far.Multimesh, farData, sb);
    }

    /// <summary>The whole buffer has to be sent each time, so it is kept near the size of the crowd in it.</summary>
    void Upload(MultiMesh m, float[] data, int count)
    {
        int room = m.InstanceCount;
        if (count > room || room > 256 && count < room / 4) m.InstanceCount = room = Math.Min(capacity, Math.Max(256, count * 3 / 2));
        m.VisibleInstanceCount = count;
        if (count > 0) RenderingServer.MultimeshSetBuffer(m.GetRid(), data.AsSpan(0, room * Size));
    }

    void Write(float[] d, int o, Crowd c, int i)
    {
        float fx = c.FaceX[i], fz = c.FaceY[i], l = MathF.Sqrt(fx * fx + fz * fz);
        if (l < 1e-3f) { fx = 0; fz = -1; l = 1; }
        float cos = -fz / l, sin = -fx / l;
        var (shirt, sit, bag) = Look(i);
        long variation = i * 2654435761u % 1000;
        float size = 0.92f + variation / 1000f * 0.14f;
        d[o] = cos * size; d[o + 1] = 0; d[o + 2] = sin * size; d[o + 3] = c.X[i];
        d[o + 4] = 0; d[o + 5] = size; d[o + 6] = 0; d[o + 7] = 0.03f;
        d[o + 8] = -sin * size; d[o + 9] = 0; d[o + 10] = cos * size; d[o + 11] = c.Y[i];
        shirt = shirt.SrgbToLinear();
        d[o + 12] = shirt.R; d[o + 13] = shirt.G; d[o + 14] = shirt.B; d[o + 15] = variation + (sit ? 1000 : 0) + (bag ? 2000 : 0) + (HardHat?.Invoke(i) == true ? 4000 : 0);
        d[o + 16] = phase[i]; d[o + 17] = c.Pace[i]; d[o + 18] = c.PrevX[i] - c.X[i]; d[o + 19] = c.PrevY[i] - c.Y[i];
    }
}
