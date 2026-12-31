using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

/// <summary>How good a place is: fine, fine but not finished, impossible, or already ordered.</summary>
public enum Fit { Good, Warn, Bad, Ordered }

/// <summary>
/// Everything drawn over the airfield while planning: the grid, previews made from the real models, ordered work as blueprints,
/// outlines, and the dust when something is finished. FieldView draws what is really there.
/// </summary>
public partial class PlanView : Node3D
{
    const float Cell = Grounds.Cell;
    static readonly Color[] Tints = [new(0.42f, 0.95f, 0.62f, 0.62f), new(1, 0.80f, 0.32f, 0.62f), new(1, 0.36f, 0.30f, 0.60f), new(0.45f, 0.74f, 1, 0.42f)];
    BoxBatch flat = null!, puffs = null!; MeshInstance3D grid = null!; ShaderMaterial gridLook = null!;
    readonly ShaderMaterial[] looks = new ShaderMaterial[4]; readonly List<MeshInstance3D> models = []; int used;
    readonly List<(V2 at, float size, double born)> bursts = [];
    static Vector3 At(V2 p, float y) => new(p.X, y, p.Y);
    public static Color Tint(Fit f) => Tints[(int)f];

    public override void _Ready()
    {
        flat = BoxBatch.Make(this, glow: true); puffs = BoxBatch.Make(this, shadows: false, shader: "puff", flat: true);
        for (int i = 0; i < 4; i++) { looks[i] = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/preview.gdshader") }; looks[i].SetShaderParameter("tint", Tints[i]); }
        gridLook = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/grid.gdshader") }; gridLook.SetShaderParameter("cell", Cell); gridLook.SetShaderParameter("origin", new Vector2(Grounds.X0, Grounds.Y0));
        float w = Grounds.W * Cell, h = Grounds.PublicRoad * Cell;
        grid = new MeshInstance3D { Mesh = new PlaneMesh { Size = new(w, h) }, MaterialOverride = gridLook, Position = new(Grounds.X0 + w / 2, 0.09f, Grounds.Y0 + h / 2), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false }; AddChild(grid);
    }

    public void Begin() { flat.Begin(); used = 0; }
    public void End() { flat.End(); for (int i = used; i < models.Count; i++) models[i].Visible = false; }

    public void Grid(bool on, V2 focus) { grid.Visible = on; if (on) gridLook.SetShaderParameter("focus", new Vector2(focus.X, focus.Y)); }
    public void Box(V2 center, float w, float h, Color c, float height = 0.06f, float y = 0.12f) => flat.Add(At(center, y + height / 2), new(w, height, h), c);
    public void Tile(int c, Fit f, float strength = 1) => Box(Grounds.Mid(c), Cell - 0.35f, Cell - 0.35f, Tint(f) with { A = 0.45f * strength });

    /// <summary>A rectangle of lines on the ground.</summary>
    public void Outline(V2 center, float w, float h, Color c, float wide = 0.35f)
    {
        Box(center - new V2(0, h / 2), w + wide, wide, c); Box(center + new V2(0, h / 2), w + wide, wide, c); Box(center - new V2(w / 2, 0), wide, h, c); Box(center + new V2(w / 2, 0), wide, h, c);
    }

    void Model(string name, Vector3 at, float turn, Fit f, float height = 1)
    {
        if (used == models.Count) { var n = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; AddChild(n); models.Add(n); }
        var m = models[used++]; m.Visible = true; var mesh = FieldModels.Get(name); if (m.Mesh != mesh) m.Mesh = mesh; if (m.MaterialOverride != looks[(int)f]) m.MaterialOverride = looks[(int)f];
        m.Transform = new Transform3D(new Basis(Vector3.Up, turn).Scaled(new(1.004f, height, 1.004f)), at);
    }

    /// <summary>A building as it will stand, on its tiles, with an arrow at the side that has to touch a taxiway or a road.</summary>
    public void Thing(Thing t, Fit fit, float strength = 1)
    {
        var c = Tint(fit); var f = t.Front; var r = new V2(-f.Y, f.X); float w = t.W * Cell, h = t.H * Cell, turn = MathF.Atan2(-f.X, -f.Y);
        Box(t.Center, w - 0.4f, h - 0.4f, c with { A = 0.22f * strength }); Outline(t.Center, w - 0.5f, h - 0.5f, c with { A = 0.9f * strength });
        string? model = t.Kind switch { ThingKind.Hangar => "hangar", ThingKind.TieDown => "tie", ThingKind.Pump => "pump", ThingKind.Bench => "bench", ThingKind.Shed => "shed", _ => null };
        if (model is not null) Model(model, At(t.Center, 0.03f), turn, fit);
        if (t.Kind == ThingKind.CarPark) for (int i = 0; i <= 4; i++) foreach (float z in new[] { -4.8f, 4.8f }) Box(t.Center + new V2(-8.4f + i * 4.2f, z), 0.2f, 5.2f, c with { A = 0.9f * strength });
        if (t.Def.Needs.Length == 0) return;
        // An arrow just outside the open side
        var tip = t.Center + f * ((t.Rot % 2 == 0 ? h : w) / 2 + 4.6f);
        for (int i = 0; i < 5; i++) { var p = tip - f * (i * 0.75f); float wide = 1.1f + i * 1.5f; Box(p, t.Rot % 2 == 0 ? wide : 0.72f, t.Rot % 2 == 0 ? 0.72f : wide, c with { A = 0.85f * strength }); }
    }

    /// <summary>Tiles beside runways that must stay free of buildings.</summary>
    public void KeepClear(Aerodrome a)
    {
        foreach (var s in a.Ground.Strips) for (int y = s.Y - 1; y <= s.Y + s.H; y++) for (int x = s.X - 1; x <= s.X + s.W; x++)
            if (!s.Covers(x, y) && Grounds.In(x, y) && !a.Ground.Taxiable(Grounds.At(x, y))) Tile(Grounds.At(x, y), Fit.Bad, 0.34f);
    }

    /// <summary>Work that is ordered: what will stand there, in blue, until builders have made most of it.</summary>
    public void Orders(Aerodrome a)
    {
        foreach (var j in a.Jobs)
            if (j.Thing is { } t && j.Kind is JobKind.Build or JobKind.Move) { if (j.Progress < 0.02f) Thing(t, Fit.Ordered); else Outline(t.Center, t.W * Cell - 0.5f, t.H * Cell - 0.5f, Tint(Fit.Ordered) with { A = 0.8f }); }
            else if (j.Kind == JobKind.Remove) Outline(j.Thing!.Center, j.Thing.W * Cell - 0.5f, j.Thing.H * Cell - 0.5f, Tint(Fit.Bad) with { A = 0.8f });
            else if (j.Tiles.Count > 0) foreach (int c in j.Tiles.Skip(j.Done)) Tile(c, j.Kind == JobKind.Clear ? Fit.Bad : Fit.Ordered, 0.75f);
            else if (j.After is { } s) for (int i = 0; i < s.Length; i++) foreach (int c in s.SectionCells(i)) if (!a.Ground.Strips.Exists(o => o.Covers(c % Grounds.W, c / Grounds.W))) Tile(c, Fit.Ordered, 0.75f);
    }

    /// <summary>A ring of dust, for something just finished.</summary>
    public void Burst(V2 at, float size) => bursts.Add((at, size, Time.GetTicksMsec() / 1000.0));

    public override void _Process(double delta)
    {
        double now = Time.GetTicksMsec() / 1000.0; puffs.Begin(); bursts.RemoveAll(b => now - b.born > 1.4);
        foreach (var (at, size, born) in bursts)
        {
            float k = (float)(now - born) / 1.4f, out_ = 1 - (1 - k) * (1 - k); int n = (int)Math.Clamp(size * 1.6f, 10, 40);
            for (int i = 0; i < n; i++) { float a = i * Mathf.Tau / n, d = size * (0.55f + 0.35f * out_); puffs.Add(At(at + new V2(MathF.Cos(a), MathF.Sin(a)) * d, 0.5f + out_ * 1.2f), Vector3.One * (1.6f + 2.4f * out_), new Color(0.74f, 0.64f, 0.50f, 0.55f * (1 - k))); }
        }
        puffs.End();
    }
}
