using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using Godot.Collections;
using Plane = AirportSim.Plane;

namespace AirportGame;

/// <summary>What the game needs to know about a plane model. Read from models/planes/planes.json, which art/planes.py writes.</summary>
public sealed class PlaneFacts
{
    public float Length, Span, Height, BodyLow, BodyHigh;
    /// <summary>Front left door: X and height of the sill, then metres from the middle of the plane (negative is forward).</summary>
    public Vector3 Door;
    /// <summary>Front of the right engine.</summary>
    public Vector3 Engine;
    public readonly System.Collections.Generic.Dictionary<string, Vector3> Lights = [];

    static System.Collections.Generic.Dictionary<string, PlaneFacts>? all;
    public static PlaneFacts Of(string shape) => (all ??= Read())[shape];
    public static IEnumerable<string> Names => (all ??= Read()).Keys;
    static Vector3 V(Variant v) { var a = v.AsFloat32Array(); return new(a[0], a[1], a[2]); }

    static System.Collections.Generic.Dictionary<string, PlaneFacts> Read()
    {
        var d = new System.Collections.Generic.Dictionary<string, PlaneFacts>();
        foreach (var (name, v) in GD.Load<Json>("res://models/planes/planes.json").Data.AsGodotDictionary())
        {
            var j = v.AsGodotDictionary(); var body = V(j["body"]);
            var f = new PlaneFacts { Length = j["length"].AsSingle(), Span = j["span"].AsSingle(), Height = j["height"].AsSingle(), BodyLow = body.Y, BodyHigh = body.Z, Door = V(j["door"]) };
            if (j["engines"].AsGodotArray() is { Count: > 0 } e) f.Engine = V(e[0]);
            foreach (var (k, p) in j["lights"].AsGodotDictionary()) f.Lights[k.AsString()] = V(p);
            d[name.AsString()] = f;
        }
        return d;
    }
}

/// <summary>Airline paint. Pictures and colors live in game/liveries, one folder for each airline.</summary>
public static class Liveries
{
    static readonly Dictionary all = GD.Load<Json>("res://liveries/liveries.json").Data.AsGodotDictionary();
    static readonly System.Collections.Generic.Dictionary<(string, string), ShaderMaterial> made = [];
    static readonly Shader shader = GD.Load<Shader>("res://shaders/plane_paint.gdshader");
    public static IEnumerable<string> Names => all.Keys.Select(k => k.AsString());

    /// <summary>Private owners don't share a paint scheme, so their planes take turns.</summary>
    public static string For(string airline, int number)
    {
        if (!all.ContainsKey(airline)) airline = "local-pilots";
        return airline == "local-pilots" && number % 6 is var n && n > 0 ? $"local-pilots-{n + 1}" : airline;
    }

    public static ShaderMaterial Paint(string livery, string shape)
    {
        if (made.TryGetValue((livery, shape), out var m)) return m;
        var j = all[livery].AsGodotDictionary(); var f = PlaneFacts.Of(shape);
        m = new ShaderMaterial { Shader = shader };
        Texture2D Art(string part) => GD.Load<Texture2D>($"res://liveries/{livery}/{part}.png");
        m.SetShaderParameter("body_art", Art("body")); m.SetShaderParameter("tail_art", Art("tail"));
        foreach (var part in new[] { "nacelle", "winglet", "belly", "wing" }) m.SetShaderParameter(part, new Color(j[part].AsString()));
        if (j.TryGetValue("title", out var at))
        {   // a set height, and whatever length keeps the letters in proportion
            var t = at.AsFloat32Array(); float tall = t[2] * (f.BodyHigh - f.BodyLow), half = tall * j["aspect"].AsSingle() / f.Length / 2;
            m.SetShaderParameter("title_art", Art("title")); m.SetShaderParameter("title", new Vector4(t[0] - 0.12f + half, t[1], half, t[2] / 2));
        }
        return made[(livery, shape)] = m;
    }
}

/// <summary>One plane: its model, paint, wheels, propellers and lamps.</summary>
public partial class PlaneView : Node3D
{
    static readonly System.Collections.Generic.Dictionary<string, PackedScene> scenes = [];
    static ShaderMaterial? detail, glass, dark, blur;
    readonly List<(Node3D blades, Node3D disc)> props = [];
    readonly List<MeshInstance3D> windows = [];
    readonly Plane? plane;
    Node3D? wheels;
    SpotLight3D? beam;
    float spin; bool? spinning;
    bool lit = true;
    // For planes put in place with Place: nothing is sent again while they stand still
    Vector3 placedAt; Quaternion placedTurn; bool placed; (bool, bool)? lampsFor; float[] lampData = [];
    public readonly PlaneFacts Facts;
    public readonly Node3D Body;
    public bool Running, Moving, Strobes;
    /// <summary>Where it was drawn from and to in the current simulation step.</summary>
    public Vector3 Was, Now; public long Tick = -1;

    /// <summary>Render layer that floodlights use to pick what casts a shadow. Planes only, to keep them cheap.</summary>
    public const uint ShadowLayer = 1 << 1;

    public static PlaneView Make(Plane p) => new(p.Flight.Plan.Type.Shape, Liveries.For(p.Flight.Plan.Airline, p.Flight.Plan.Number), p);

    public PlaneView() : this("tylero_939", "pluto-airways") { }
    public PlaneView(string shape, string livery, Plane? p = null)
    {
        plane = p; Facts = PlaneFacts.Of(shape);
        if (!scenes.TryGetValue(shape, out var scene)) scenes[shape] = scene = GD.Load<PackedScene>($"res://models/planes/{shape}.glb");
        detail ??= New("plane_detail"); glass ??= New("plane_glass"); blur ??= New("plane_blur");
        if (dark is null) { dark = New("plane_glass"); dark.SetShaderParameter("lights_on", 0.12f); }
        Body = scene.Instantiate<Node3D>(); AddChild(Body);
        var paint = Liveries.Paint(livery, shape);
        foreach (var n in Body.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
        {
            n.Layers = 1 | ShadowLayer;
            string name = n.Name;
            for (int i = 0; i < n.Mesh.GetSurfaceCount(); i++)
            {
                string kind = n.Mesh.SurfaceGetMaterial(i).ResourceName;
                n.SetSurfaceOverrideMaterial(i, kind switch { "paint" => paint, "glass" => glass, "blur" => blur, _ => detail });
                if (kind == "glass") windows.Add(n);
            }
            if (name.EndsWith("_gear")) wheels = n;
            if (name.StartsWith("prop_")) props.Add((n, Body.FindChild("blur_" + name[5..], true, false) as Node3D ?? n));
        }
        foreach (var (b, d) in props) d.Visible = d == b;
    }
    static ShaderMaterial New(string name) => new() { Shader = GD.Load<Shader>($"res://shaders/{name}.gdshader") };

    /// <summary>
    /// The simulation treats a plane as one point. Parked planes line up by their front door, so stairs and
    /// passengers meet it whatever the size, and roll about their middle everywhere else.
    /// </summary>
    public static float StandShift(Plane p, PlaneFacts f)
    {
        if (p.Flight.Phase is not (FlightPhase.TaxiIn or FlightPhase.AtStand or FlightPhase.Pushback)) return 0;
        var stand = Airfield.Stand(p.Flight.Plan.Stand);
        if (MathF.Abs(p.Pos.X - stand.X) > 1.5f) return 0;
        float k = Mathf.Clamp(1 - System.Numerics.Vector2.Distance(p.Pos, stand) / 34, 0, 1);
        return -(Airfield.PlaneDoor(p.Flight.Plan).Y - stand.Y + f.Door.Z) * k * k * (3 - 2 * k);
    }

    /// <summary>How far the tip of the nose is ahead of the simulated point.</summary>
    public static float NoseAhead(Plane p) { var f = PlaneFacts.Of(p.Flight.Plan.Type.Shape); return f.Length / 2 - StandShift(p, f); }

    /// <summary>Moves it, if it isn't there already.</summary>
    public void Place(Vector3 at, Quaternion turn)
    {
        if (placed && at == placedAt && turn == placedTurn) return;
        placed = true; placedAt = at; placedTurn = turn; Position = at; Quaternion = turn; lampsFor = null;
    }

    public void Animate(float dt, float night)
    {
        if (plane is { } p)
        {
            var phase = p.Flight.Phase;
            Running = phase is not (FlightPhase.AtStand or FlightPhase.Pushback); Moving = p.Speed > 0.3f; Strobes = phase is FlightPhase.Landing or FlightPhase.TakingOff;
            // Small planes drive off forward, so ease back to the middle instead of jumping there.
            float shift = StandShift(p, Facts);
            Body.Position = new(0, 0, p.Flight.Plan.Private && phase == FlightPhase.TaxiOut ? Mathf.MoveToward(Body.Position.Z, shift, dt * 4) : shift);
            if (wheels is not null) wheels.Visible = p.Height < 60;
        }
        if (Running) spin = (spin + dt * 34) % Mathf.Tau;
        if (Running || spinning != Running) foreach (var (b, d) in props) { if (d != b) { b.Visible = !Running; d.Visible = Running; } if (Running) b.Rotation = new(0, 0, spin); }
        spinning = Running;
        bool beaming = night > 0.25f && Running;
        if (beaming && beam is null)
            Body.AddChild(beam = new SpotLight3D { Position = new(0, 2.4f, -Facts.Length / 2 + 1), RotationDegrees = new(-9, 0, 0), SpotRange = 80, SpotAngle = 24, SpotAttenuation = 0.5f, LightEnergy = 16, LightColor = new("fff4e0"), ShadowEnabled = false, LightCullMask = ~ShadowLayer });
        if (beam is not null) { beam.Visible = beaming; beam.LightEnergy = 16 * night; }
    }

    /// <summary>Adds this plane's lamps to the shared batch. Red is on the left wing and green on the right, as on real planes.</summary>
    public void AddLamps(LightPoints lamps)
    {
        if (placed && lampsFor == (Running, Strobes)) { lamps.Add(lampData); return; }
        int from = lamps.Length; var at = Body.GlobalTransform; float size = Mathf.Clamp(Facts.Span / 36, 0.45f, 1);
        void Lamp(Vector3 p, Color c, float s, float glow, float rate = 0, float on = 1, float shift = 0) => lamps.Add(at * p, c, s * size, glow, rate, on, shift);
        var w = Facts.Lights["wing"]; float k = (GetInstanceId() % 97) / 97f;
        if (Running || lit) { Lamp(new(-w.X, w.Y, w.Z), new("ff2a1c"), 0.7f, 1.3f); Lamp(w, new("28ff5a"), 0.7f, 1.2f); Lamp(Facts.Lights["tail"], new("fff6e4"), 0.6f, 0.9f); }
        if (Running || plane?.Flight.Phase == FlightPhase.Pushback) { Lamp(Facts.Lights["top"], new("ff2416"), 1.5f, 3, 0.8f, 0.14f, k); Lamp(Facts.Lights["bottom"], new("ff2416"), 1.4f, 3, 0.8f, 0.14f, k); }
        if (Strobes) { Lamp(new(-w.X, w.Y, w.Z + 0.5f), Colors.White, 2.2f, 5, 1, 0.06f, k); Lamp(w with { Z = w.Z + 0.5f }, Colors.White, 2.2f, 5, 1, 0.06f, k); }
        if (Running) Lamp(new(0, 1.7f, -Facts.Length / 2 + 0.9f), new("fff3dc"), 1.5f, 2.5f);
        if (placed) { lampData = lamps.Since(from); lampsFor = (Running, Strobes); }
    }
}

/// <summary>Draws all small lamps in one go. Refilled every frame.</summary>
public partial class LightPoints : MultiMeshInstance3D
{
    readonly List<float> data = []; readonly Sent sent = new();
    int count, capacity;
    public static LightPoints Make(Node parent)
    {
        var l = new LightPoints
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = new QuadMesh { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/light_point.gdshader") } } },
            CastShadow = ShadowCastingSetting.Off, CustomAabb = new Aabb(new(-2000, -10, -1500), new(5000, 500, 3000)),
        };
        parent.AddChild(l);
        return l;
    }
    public void Begin() { data.Clear(); count = 0; }
    /// <summary>Lamps can be kept as they were sent, and added again as they are.</summary>
    public int Length => data.Count;
    public float[] Since(int from) => [.. data[from..]];
    public void Add(float[] kept) { data.AddRange(kept); count += kept.Length / 20; }
    /// <param name="size">Radius of the glow in metres.</param>
    public void Add(Vector3 at, Color c, float size, float brightness = 1, float rate = 0, float on = 1, float shift = 0)
    {
        c = c.SrgbToLinear();
        data.AddRange([1, 0, 0, at.X, 0, 1, 0, at.Y, 0, 0, 1, at.Z, c.R, c.G, c.B, size, rate, on, shift, brightness]);
        count++;
    }
    /// <summary>A lamp that shows one color toward "face" and another behind it.</summary>
    public void AddTwoSided(Vector3 at, Vector2 face, Color c, Color back, float size, float brightness)
    { c = c.SrgbToLinear(); back = back.SrgbToLinear(); data.AddRange([face.X, 0, back.R, at.X, 0, 2, back.G, at.Y, face.Y, 0, back.B, at.Z, c.R, c.G, c.B, size, 0, 1, 0, brightness]); count++; }
    /// <summary>White from above a slope and red from below it, as the lights that guide planes down.</summary>
    public void AddSlope(Vector3 at, Vector2 face, float slope, float size, float brightness)
    { data.AddRange([face.X, slope, 0, at.X, 0, 3, 0, at.Y, face.Y, 0, 1, at.Z, 1, 0.8f, 0.6f, size, 0, 1, 0, brightness]); count++; }

    MultiMeshInstance3D? mirror;
    /// <summary>Shows these lamps in wet paving as well. Costs nothing while the ground is dry.</summary>
    public void Mirror(Node parent, Paving paving)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/shine.gdshader"), RenderPriority = 1 }; paving.Follow(m);
        mirror = new MultiMeshInstance3D { Multimesh = Multimesh, MaterialOverride = m, CastShadow = ShadowCastingSetting.Off, CustomAabb = CustomAabb, Visible = false, Layers = Graphics.Unmirrored }; parent.AddChild(mirror);
    }
    public static bool Shining; public override void _Process(double delta) { if (mirror is not null) mirror.Visible = Shining && count > 0 && Graphics.Reflections >= Quality.Medium; }

    public void End()
    {
        if (count > capacity) { capacity = Math.Max(256, count * 3 / 2); Multimesh.InstanceCount = capacity; }
        Multimesh.VisibleInstanceCount = count;
        if (count == 0) return;
        while (data.Count < capacity * 20) data.Add(0);
        sent.Send(Multimesh, data);
    }
}
