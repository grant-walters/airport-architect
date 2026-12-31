using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>
/// Real reflections in wet ground. A second camera looks up from under the ground, as if everything were mirrored in it, and the
/// ground shaders lay that picture over themselves. It only runs while the ground is wet and the quality asks for it.
/// </summary>
public partial class WetMirror : Node
{
    readonly SubViewport view = new() { RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, UseHdr2D = true, Msaa3D = Viewport.Msaa.Disabled, PositionalShadowAtlasSize = 1024, HandleInputLocally = false, GuiDisableInput = true, MeshLodThreshold = 4 };
    readonly Camera3D cam = new() { Current = true, CullMask = 0xFFFFF & ~Graphics.Unmirrored };
    readonly List<ShaderMaterial> grounds = []; Godot.Environment plain = null!, from = null!; bool on;
    public WetMirror() { }
    public WetMirror(Godot.Environment main) { from = main; }

    public override void _Ready()
    {
        ProcessPriority = 100;      // after the camera has moved
        plain = (Godot.Environment)from.Duplicate(); plain.TonemapMode = Godot.Environment.ToneMapper.Linear; plain.TonemapExposure = 1; plain.GlowEnabled = plain.SsaoEnabled = plain.SsilEnabled = plain.AdjustmentEnabled = plain.VolumetricFogEnabled = false;
        cam.Environment = plain; AddChild(view); view.AddChild(cam);
    }

    /// <summary>A ground material with "mirror" and "mirror_on" in its shader.</summary>
    public void Show(ShaderMaterial m) { grounds.Add(m); m.SetShaderParameter("mirror", view.GetTexture()); m.SetShaderParameter("mirror_on", on ? 1f : 0f); }

    public void Update(float wet)
    {
        bool want = wet > 0.02f && Graphics.Reflections >= Quality.High && GetViewport().GetCamera3D() is not null;
        if (want != on) { on = want; view.RenderTargetUpdateMode = on ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled; foreach (var m in grounds) m.SetShaderParameter("mirror_on", on ? 1f : 0f); if (!on) view.Size = new(16, 16); }      // and gives its memory back
    }

    public override void _Process(double delta)
    {
        if (!on || GetViewport().GetCamera3D() is not { } main) return;
        var size = GetViewport().GetVisibleRect().Size * (Graphics.Reflections == Quality.Ultra ? 1 : 0.5f); var whole = new Vector2I(Math.Max(16, (int)size.X), Math.Max(16, (int)size.Y)); if (view.Size != whole) view.Size = whole;
        // Mirrored in the ground. A camera can't be left-handed, so its picture comes out the wrong way round and the shader turns it back.
        var t = main.GlobalTransform; static Vector3 M(Vector3 v) => new(v.X, -v.Y, v.Z);
        cam.GlobalTransform = new(new Basis(-M(t.Basis.X), M(t.Basis.Y), M(t.Basis.Z)), M(t.Origin)); cam.Fov = main.Fov; cam.Near = main.Near; cam.Far = main.Far;
        plain.AmbientLightColor = from.AmbientLightColor; plain.AmbientLightEnergy = from.AmbientLightEnergy; plain.FogDensity = from.FogDensity; plain.FogAerialPerspective = from.FogAerialPerspective; plain.FogSkyAffect = from.FogSkyAffect; plain.FogLightColor = from.FogLightColor; plain.FogLightEnergy = from.FogLightEnergy;
    }
}
