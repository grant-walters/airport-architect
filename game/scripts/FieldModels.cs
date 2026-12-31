using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>
/// Models of the small airfield, one at a time: for previews and for pictures on buttons. FieldView draws the same files in batches.
/// They are made by art/field.py. Fronts face -Z, and the origin is on the ground in the middle of the footprint.
/// </summary>
public static class FieldModels
{
    static readonly Dictionary<string, ArrayMesh> made = [];
    static ShaderMaterial? material;
    public static ArrayMesh Get(string name)
    {
        if (made.TryGetValue(name, out var m)) return m;
        m = (ArrayMesh)ThingBatch.Load(name).Duplicate();
        if (material is null) { material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/thing.gdshader") }; material.SetShaderParameter("solo", true); }
        for (int i = 0; i < m.GetSurfaceCount(); i++) m.SurfaceSetMaterial(i, material);
        return made[name] = m;
    }
}
