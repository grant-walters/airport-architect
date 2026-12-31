using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>
/// The lights that stay where they are: along runways and taxiways, in front of runways, over roads and on the beacon.
/// They are sent to the graphics card once, when the airfield changes. Fill it between Begin and End.
/// </summary>
public partial class AirfieldLights : Node3D
{
    LightPoints points = null!, flash = null!; LightPools pools = null!; ThingBatch things = null!; Node3D head = null!; MeshInstance3D blades = null!; Vector3? beacon; float turn;
    static readonly Color White = new("fff2c8"), Amber = new("ffb52e"), Blue = new("3f78ff"), Green = new("2cff66"), Red = new("ff3420");

    public static AirfieldLights Make(Node parent, Paving paving) { var l = new AirfieldLights(); parent.AddChild(l); l.points.Mirror(l, paving); return l; }
    public override void _Ready()
    {
        points = LightPoints.Make(this); flash = LightPoints.Make(this); pools = LightPools.Make(this); things = ThingBatch.Make(this, shadows: false); shafts = LightShafts.Make(this);
        head = new Node3D { Visible = false }; AddChild(head); var alone = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/thing.gdshader") }; alone.SetShaderParameter("solo", true);
        head.AddChild(new MeshInstance3D { Mesh = ThingBatch.Load("beacon_head"), MaterialOverride = alone });
        // Two beams back to back, white and green, as over every civil land airfield in the United States.
        foreach (var (yaw, c) in new[] { (0f, new Color("fff4dc")), (MathF.PI, new Color("4dff84")) })
        {
            var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/beam.gdshader") }; m.SetShaderParameter("light", c);
            head.AddChild(new MeshInstance3D { Mesh = Blade(), MaterialOverride = m, Rotation = new(0, yaw, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new(new(-80, -10, -80), new(160, 20, 160)) });
        }
    }
    static ArrayMesh Blade()
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); const int n = 8;
        for (int i = 0; i < n; i++) foreach (var (a, b) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) }) { st.SetUV(new((i + a) / (float)n, b)); st.AddVertex(new((i + a) * 70f / n, 0, b - 0.5f)); }
        return st.Commit();
    }

    /// <summary>Lamps on poles, which light the rain that falls under them: where, how far down it reaches, and the light.</summary>
    public readonly List<(Vector3 at, float reach, Color light)> Hanging = []; LightShafts shafts = null!;
    public void Begin() { points.Begin(); pools.Begin(); things.Begin(); shafts.Begin(); Hanging.Clear(); beacon = null; }
    public void End() { points.End(); pools.End(); things.End(); shafts.End(); head.Visible = beacon is not null; if (beacon is { } b) head.Position = b; }

    /// <summary>A lamp on a short stem. "back" is its color seen from behind, for lamps that say different things to each side.</summary>
    public void Lamp(Vector2 at, Color c, float size = 1, float pool = 7, Color? back = null, Vector2 face = default, float bright = 1.5f)
    {
        things.Add("edge_lamp", new(at.X, 0, at.Y), new(0, -1), c.Lerp(Colors.White, 0.35f)); var p = new Vector3(at.X, 0.36f, at.Y);
        if (back is { } b) points.AddTwoSided(p, face, c, b, size, bright); else points.Add(p, c, size, bright);
        if (pool > 0) pools.Add(at, pool, back is { } o ? c.Lerp(o, 0.5f) : c, 3.6f);
    }
    public void TaxiEdge(Vector2 at) => Lamp(at, Blue, 0.9f, 5);

    /// <summary>Everything along one runway. "start" is the middle of its first end and "along" points down it.</summary>
    /// <param name="half">From the middle to the row of lamps.</param>
    /// <param name="skip">True where a taxiway joins, given how far along and which side (-1 or 1). No lamp stands there.</param>
    /// <param name="free">Whether an approach lamp or slope light may stand somewhere. The first approach lamp that may not ends the row.</param>
    /// <param name="paved">Paved runways also get approach lamps and the slope lights beside the touchdown point.</param>
    public void Runway(Vector2 start, Vector2 along, float length, float half, float gap, bool paved, int approach, Func<float, int, bool>? skip = null, Func<Vector2, bool>? free = null)
    {
        var side = new Vector2(-along.Y, along.X); int n = Math.Max(2, (int)MathF.Round(length / gap)); float caution = MathF.Min(600, length / 3);
        Vector2 P(float a, float s) => start + along * a + side * s;
        for (int i = 1; i < n; i++)
        {   // white, and amber in the last part for whoever is running out of runway
            float a = i * length / n; bool early = a < caution, late = a > length - caution;
            foreach (int s in new[] { -1, 1 }) if (skip?.Invoke(a, s) != true) { if (early || late) Lamp(P(a, half * s), White, 1.1f, 8, Amber, early ? -along : along); else Lamp(P(a, half * s), White, 1.1f, 8); }
        }
        foreach (int end in new[] { 0, 1 })
        {
            float from = end == 0 ? 0 : length, d = end == 0 ? -1 : 1; int row = Math.Max(4, (int)(half * 2 / 3.6f));
            // green where the runway starts, red where it ends
            for (int i = 0; i <= row; i++) Lamp(P(from + d * 1.2f, -half + half * 2 * i / row), Green, 1.1f, i % 2 == 0 ? 7 : 0, Red, along * d);
            for (int i = 1; i <= approach; i++)
            {
                var m = P(from + d * i * 30, 0); if (free?.Invoke(m) == false) break; things.Add("approach_lamp", new(m.X, 0, m.Y), along * d); pools.Add(m, 12, White, 1.1f);
                for (int k = -2; k <= 2; k++) { var q = P(from + d * (i * 30 + 0.2f), k * 1.2f); points.Add(new(q.X, 0.68f, q.Y), new("fff6e0"), 1, 1.5f); }
                points.Add(new(m.X, 0.9f, m.Y), Colors.White, 2, 4, 1.1f, 0.05f, i * 0.045f);      // flashes that run toward the runway
            }
            if (!paved) continue;
            for (int i = 0; i < 4; i++)
            {   // four boxes on the left. Two white and two red means the right slope, about 3 degrees.
                var b = P(from - d * MathF.Min(150, length * 0.12f), (half + 8 + i * 4.5f) * d); if (free?.Invoke(b) == false) break; things.Add("papi", new(b.X, 0, b.Y), along * d);
                points.AddSlope(new Vector3(b.X, 0.56f, b.Y) + new Vector3(along.X, 0, along.Y) * (d * 0.45f), along * d, 0.0611f - i * 0.0058f, 1.4f, 2.4f);
            }
        }
    }

    public void Beacon(Vector2 at) { things.Add("beacon", new(at.X, 0, at.Y), new(0, -1)); beacon = new(at.X, 13.3f, at.Y); }

    /// <summary>A street lamp whose arm reaches toward "face".</summary>
    public void Street(Vector2 at, Vector2 face)
    {
        things.Add("street_lamp", new(at.X, 0, at.Y), face); var q = at + face.Normalized() * 2.05f;
        points.Add(new(q.X, 6.93f, q.Y), new("ffd9a0"), 0.9f, 1.5f); pools.Add(q, 15, new("ffcf90"), 4.5f); Hang(new(q.X, 6.9f, q.Y), 6.9f, 5.5f, new("ffcf90"));
    }
    /// <summary>A lamp that hangs in the air. Rain and fog show the cone of its light.</summary>
    public void Hang(Vector3 at, float reach, float wide, Color c, Vector2 aside = default) { Hanging.Add((at, reach, c)); shafts.Add(at, reach, wide, aside, c); }
    /// <summary>Light on the ground from a window or an open door.</summary>
    public void Spill(Vector2 at, float reach, Color c, float strength) => pools.Add(at, reach, c, strength);
    /// <summary>Only the light, for lamps that belong to a building.</summary>
    public void Glow(Vector3 at, Color c, float size, float bright, float pool = 0, float strength = 3, Vector2 aside = default) { points.Add(at, c, size, bright); if (pool > 0) pools.Add(new Vector2(at.X, at.Z) + aside, pool, c, strength); }

    /// <summary>Turns the beacon, and flashes it when a beam sweeps past the camera.</summary>
    public override void _Process(double delta)
    {
        if (beacon is not { } b) { if (flash.Visible) flash.Visible = false; return; }
        flash.Visible = true; turn = (turn + (float)delta * 1.05f) % MathF.Tau; head.Rotation = new(0, turn, 0); flash.Begin();
        if (GetViewport().GetCamera3D() is { } cam)
        {
            var to = cam.GlobalPosition - b; float facing = MathF.Cos(MathF.Atan2(-to.Z, to.X) - turn);
            flash.Add(b, facing > 0 ? new("fff4dc") : new("4dff84"), 1.2f + 4 * MathF.Pow(MathF.Abs(facing), 40), 0.8f + 4 * MathF.Pow(MathF.Abs(facing), 40));
        }
        flash.End();
    }
}

/// <summary>Light on the ground under lamps and in front of vehicles, all drawn in one go. Costs nothing by day.</summary>
public partial class LightPools : MultiMeshInstance3D
{
    readonly List<float> data = []; int count, capacity;
    public static LightPools Make(Node parent)
    {
        var l = new LightPools
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = new PlaneMesh { Size = Vector2.One, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/pool.gdshader"), RenderPriority = 1 } } },
            Layers = Graphics.Unmirrored, CastShadow = ShadowCastingSetting.Off, CustomAabb = new Aabb(new(-2000, -10, -1500), new(5000, 500, 3000)),
        };
        parent.AddChild(l); return l;
    }
    public void Begin() { data.Clear(); count = 0; }
    public void Add(Vector2 at, float radius, Color c, float strength) => Put(at, new(0, -1), radius * 2, radius * 2, c, strength, 0);
    /// <summary>A fan of light from "at" toward "face".</summary>
    public void Fan(Vector2 at, Vector2 face, float length, float wide, Color c, float strength) => Put(at + face * (length / 2), face, wide, length, c, strength, 1);
    void Put(Vector2 m, Vector2 f, float wide, float length, Color c, float strength, float fan)
    {
        c = c.SrgbToLinear(); float cos = -f.Y, sin = -f.X;
        data.AddRange([cos * wide, 0, sin * length, m.X, 0, 1, 0, 0.045f, -sin * wide, 0, cos * length, m.Y, c.R, c.G, c.B, strength, fan, 0, 0, 0]); count++;
    }
    public void End()
    {
        if (count > capacity) { capacity = Math.Max(64, count * 3 / 2); Multimesh.InstanceCount = capacity; }
        Multimesh.VisibleInstanceCount = count; if (count == 0) return;
        while (data.Count < capacity * 20) data.Add(0);
        RenderingServer.MultimeshSetBuffer(Multimesh.GetRid(), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data));
    }
    public static bool Dark; public override void _Process(double delta) => Visible = Dark && count > 0;
}

/// <summary>Cones of light under lamps, seen when there is rain or fog in the air.</summary>
public partial class LightShafts : MultiMeshInstance3D
{
    readonly List<float> data = []; int count;
    public static LightShafts Make(Node parent)
    {
        var l = new LightShafts
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = new QuadMesh { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/shaft.gdshader"), RenderPriority = 3 } } },
            CastShadow = ShadowCastingSetting.Off, Layers = Graphics.Unmirrored, Visible = false, CustomAabb = new Aabb(new(-2000, -10, -1500), new(5000, 500, 3000)),
        };
        parent.AddChild(l); return l;
    }
    public void Begin() { data.Clear(); count = 0; }
    public void Add(Vector3 top, float tall, float wide, Vector2 aside, Color c) { c = c.SrgbToLinear(); data.AddRange([1, 0, 0, top.X, 0, 1, 0, top.Y, 0, 0, 1, top.Z, c.R, c.G, c.B, 1, tall, wide, aside.X, aside.Y]); count++; }
    public void End() { Multimesh.InstanceCount = count; if (count > 0) Multimesh.Buffer = data.ToArray(); }
    /// <summary>Whether anything hangs in the air that would show them.</summary>
    public static bool Hazy; public override void _Process(double delta) => Visible = Hazy && count > 0 && LightPools.Dark && Graphics.Fog >= Quality.Medium;
}
