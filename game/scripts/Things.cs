using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>
/// Draws any number of vehicles, cars and furniture from the models in models/things, one draw call for each kind of thing.
/// Models are made by art/things.py. Vehicles face -Z.
/// </summary>
public partial class ThingBatch : Node3D
{
    sealed class Group { public required MultiMeshInstance3D Node; public readonly List<float> Data = []; public int Count, Capacity; }
    readonly Dictionary<string, Group> groups = [];
    static readonly Dictionary<string, Mesh> meshes = [];
    static ShaderMaterial? material;
    bool shadows = true;

    public static ThingBatch Make(Node parent, bool shadows = true) { var b = new ThingBatch { shadows = shadows }; parent.AddChild(b); return b; }
    public static bool Has(string name) => ResourceLoader.Exists($"res://models/things/{name}.glb");

    internal static Mesh Load(string name)
    {
        if (meshes.TryGetValue(name, out var m)) return m;
        var scene = GD.Load<PackedScene>($"res://models/things/{name}.glb").Instantiate();
        m = scene.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().First().Mesh;
        material ??= new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/thing.gdshader") };
        for (int i = 0; i < m.GetSurfaceCount(); i++) m.SurfaceSetMaterial(i, material);
        scene.Free();
        return meshes[name] = m;
    }

    public void Begin() { foreach (var g in groups.Values) { g.Data.Clear(); g.Count = 0; } }

    /// <summary>Places a model with its own -Z turned toward face.</summary>
    /// <param name="on">False draws it dark, for things that are closed.</param>
    /// <param name="lamps">False keeps headlights off, for parked cars.</param>
    public void Add(string name, Vector3 at, Vector2 face, Color? paint = null, float scale = 1, bool on = true, bool lamps = true)
    {
        if (!groups.TryGetValue(name, out var g))
        {
            g = new Group { Node = new MultiMeshInstance3D { Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = Load(name) }, CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off } };
            AddChild(g.Node); groups[name] = g;
        }
        float l = face.Length(); if (l < 1e-4f) { face = new(0, -1); l = 1; }
        float cos = -face.Y / l * scale, sin = -face.X / l * scale;
        var c = (paint ?? Colors.White).SrgbToLinear();
        g.Data.AddRange([cos, 0, sin, at.X, 0, scale, 0, at.Y, -sin, 0, cos, at.Z, c.R, c.G, c.B, !on ? 0 : lamps ? 1 : 0.6f]);
        g.Count++;
    }

    public void End()
    {
        foreach (var g in groups.Values)
        {
            var mm = g.Node.Multimesh;
            if (g.Count > g.Capacity) { g.Capacity = Math.Max(8, g.Count * 3 / 2); mm.InstanceCount = g.Capacity; }
            mm.VisibleInstanceCount = g.Count;
            g.Node.Visible = g.Count > 0;
            if (g.Count == 0) continue;
            // Spare places repeat the last real one, so the automatic bounds stay tight.
            while (g.Data.Count < g.Capacity * 16) g.Data.Add(g.Data[^16]);
            RenderingServer.MultimeshSetBuffer(mm.GetRid(), CollectionsMarshal.AsSpan(g.Data));
        }
    }

    static readonly string[] cars = ["car_sedan", "car_sedan", "car_suv", "car_van"];
    /// <summary>The same number always gives the same kind of car.</summary>
    public static string Car(int i) => cars[(i * 7 + i / 5) % cars.Length];

    public static string For(Kind k) => k switch
    {
        Kind.CheckIn => "check_in", Kind.Security => "security", Kind.ExitLane => "exit_lane", Kind.Toilet => "toilet", Kind.Food => "food",
        Kind.Seats => "seats", Kind.Gate => "gate", Kind.SortRoom => "sort_room", Kind.Claim => "claim", _ => "sign",
    };
}
