using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace AirportGame;

/// <summary>
/// Many copies of models that never move, such as trees and grass. They are grouped by square, so what is behind the camera
/// or too far away costs nothing, and far squares use simpler versions of each model.
/// </summary>
/// <param name="square">Size of a square in metres.</param>
/// <param name="range">Squares further away than this are not drawn. 0 draws all.</param>
public partial class Scatter(float square, float range = 0, bool shadows = true) : Node3D
{
    readonly Dictionary<(string name, int x, int z), List<float>> data = [];
    readonly Dictionary<(string name, int x, int z), MultiMeshInstance3D> nodes = [];
    public Scatter() : this(200) { }

    public void Begin() { foreach (var d in data.Values) d.Clear(); }

    public void Add(string name, float x, float z, float yaw, float scale, Color? paint = null, float tall = 1)
    {
        var key = (name, (int)MathF.Floor(x / square), (int)MathF.Floor(z / square));
        if (!data.TryGetValue(key, out var d)) data[key] = d = [];
        float c = MathF.Cos(yaw) * scale, s = MathF.Sin(yaw) * scale; var p = (paint ?? Colors.White).SrgbToLinear();
        d.AddRange([c, 0, s, x, 0, scale * tall, 0, 0, -s, 0, c, z, p.R, p.G, p.B, 1]);
    }

    public void End()
    {
        foreach (var (key, d) in data)
        {
            if (!nodes.TryGetValue(key, out var n))
            {
                n = new MultiMeshInstance3D { Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = ThingBatch.Load(key.name) }, CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
                if (range > 0) { n.VisibilityRangeEnd = range; }
                AddChild(n); nodes[key] = n;
            }
            n.Visible = d.Count > 0; n.Multimesh.InstanceCount = d.Count / 16; if (d.Count > 0) n.Multimesh.Buffer = d.ToArray();
        }
    }
}
