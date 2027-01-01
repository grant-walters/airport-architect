using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>A value that runs to its target like a spring, with a little overshoot.</summary>
public struct Spring
{
    public float V, Speed;
    public static Spring At(float v) => new() { V = v };
    /// <param name="stiff">Higher is quicker. 600 takes about an eighth of a second.</param>
    public void Step(float target, float dt, float stiff = 620, float damp = 0.7f)
    {
        float drag = 2 * MathF.Sqrt(stiff) * damp;
        for (dt = MathF.Min(dt, 0.1f); dt > 0; dt -= 1 / 240f) { float h = MathF.Min(dt, 1 / 240f); Speed += ((target - V) * stiff - Speed * drag) * h; V += Speed * h; }
    }
}

/// <summary>A smooth outline on the ground, with light standing up from its edges if wanted.</summary>
public sealed class Sheet
{
    static readonly StringName A = "a", B = "b", TintName = "tint", Fill = "fill", Fade = "fade", Flash = "flash", Wave = "wave", Solid = "solid"; static ArrayMesh? walls;
    readonly MeshInstance3D top, rim; readonly ShaderMaterial look, rimLook; readonly float cell;

    public Sheet(Node3D parent, float cell, Vector2 origin)
    {
        this.cell = cell; look = new() { Shader = GD.Load<Shader>("res://shaders/sheet.gdshader") }; look.SetShaderParameter("cell", cell); look.SetShaderParameter("origin", origin); rimLook = new() { Shader = GD.Load<Shader>("res://shaders/rim.gdshader") };
        top = new() { Mesh = new PlaneMesh { Size = Vector2.One }, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; rim = new() { Mesh = walls ??= Walls(), MaterialOverride = rimLook, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false }; parent.AddChild(top); parent.AddChild(rim);
    }
    static ArrayMesh Walls()
    {
        var s = new SurfaceTool(); s.Begin(Mesh.PrimitiveType.Triangles); Vector2[] c = [new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)];
        for (int i = 0; i < 4; i++) { var (p, q) = (c[i], c[(i + 1) % 4]); foreach (var (e, y) in new[] { (p, 0f), (q, 0f), (q, 1f), (p, 0f), (q, 1f), (p, 1f) }) { s.SetUV(new(0, y)); s.AddVertex(new(e.X, y, e.Y)); } }
        return s.Commit();
    }
    public void Hide() => top.Visible = rim.Visible = false;
    public void Set(Rect2 a, Rect2 b, Color c, float fill = 0.2f, float fade = 1, float flash = 0, Vector3? wave = null, float height = 0, bool solid = false, float y = 0.15f)
    {
        var all = a.Merge(b).Grow(cell * 0.6f); top.Visible = true; top.Transform = new(Basis.FromScale(new(all.Size.X, 1, all.Size.Y)), new(all.GetCenter().X, y, all.GetCenter().Y));
        look.SetShaderParameter(A, new Vector4(a.Position.X, a.Position.Y, a.End.X, a.End.Y)); look.SetShaderParameter(B, new Vector4(b.Position.X, b.Position.Y, b.End.X, b.End.Y));
        look.SetShaderParameter(TintName, c); look.SetShaderParameter(Fill, fill); look.SetShaderParameter(Fade, fade); look.SetShaderParameter(Flash, flash); look.SetShaderParameter(Wave, wave ?? new(0, 0, -1));
        rim.Visible = height > 0.02f; if (!rim.Visible) return;
        rim.Transform = new(Basis.FromScale(new(MathF.Max(0.1f, a.Size.X), height, MathF.Max(0.1f, a.Size.Y))), new(a.GetCenter().X, y, a.GetCenter().Y)); rimLook.SetShaderParameter(TintName, c); rimLook.SetShaderParameter(Fade, fade); rimLook.SetShaderParameter(Solid, solid ? 1 : 0);
    }
}

/// <summary>
/// The area under the player's hand while drawing. Its edges are springs that run to the tiles the drag covers, and lean a
/// little toward the mouse in between. Letting go sends a ring of light through it, and a refusal shakes it.
/// </summary>
public partial class Stretch : Node3D
{
    enum End { Placed, Refused, Dropped }
    sealed class Echo { public Sheet Sheet = null!; public Rect2 A, B; public Color C; public double Born; public End How; public Vector2 From; public float Height, Reach; public bool Solid; }

    readonly float cell; readonly Vector2 origin; Sheet sheet = null!; readonly Spring[] edges = new Spring[8]; Spring height; Color color; float shown, press; bool wanted, held, solid; Vector2 from, mouse;
    readonly List<Echo> echoes = []; readonly Stack<Sheet> spare = [];
    /// <summary>The length of each side, and where on the ground to show it.</summary>
    public readonly List<(Vector3 at, string text)> Sizes = [];
    /// <summary>What is written on the ground all the time, such as the names of rooms. The last one says whether it matters.</summary>
    public readonly List<(Vector3 at, string text, bool strong)> Names = [];
    double Now;

    public Stretch() : this(1, default) { }
    public Stretch(float cell, Vector2 origin) { this.cell = cell; this.origin = origin; }
    public override void _Ready() { sheet = new(this, cell, origin); sheet.Hide(); }

    Rect2 Part(int i) { float x0 = edges[i].V, y0 = edges[i + 1].V, x1 = edges[i + 2].V, y1 = edges[i + 3].V; return new(MathF.Min(x0, x1), MathF.Min(y0, y1), MathF.Abs(x1 - x0), MathF.Abs(y1 - y0)); }

    /// <summary>Where the drag begins, for the ring of light that starts there.</summary>
    public void Press(Vector2 at) { from = at; press = 1; }

    /// <summary>Call every frame while the area should be there.</summary>
    /// <param name="b">A second leg, for shapes with a bend.</param>
    /// <param name="area">It stretches both ways, and not only along its length.</param>
    /// <param name="wall">How high walls will stand, or 0.</param>
    public void Show(Rect2 a, Rect2? b, Color tint, Vector2 at, bool dragging, bool area, float wall = 0, bool sizes = true)
    {
        float dt = (float)GetProcessDeltaTime(); wanted = true; held = dragging; mouse = at; solid = wall > 0; var second = b ?? a; Span<float> goal = [a.Position.X, a.Position.Y, a.End.X, a.End.Y, second.Position.X, second.Position.Y, second.End.X, second.End.Y];
        Sizes.Clear();
        if (dragging)
        {   // the end being pulled leans toward the mouse, so it feels alive between tiles
            int o = b is null ? 0 : 4; bool wide = second.Size.X >= second.Size.Y;
            for (int axis = 0; axis < 2; axis++)
            {
                if (!area && second.Size.X != second.Size.Y && wide != (axis == 0)) continue;
                float lo = goal[o + axis], hi = goal[o + axis + 2], m = axis == 0 ? at.X : at.Y; bool high = hi - m < m - lo; float off = Math.Clamp(m - (high ? hi - cell / 2 : lo + cell / 2), -cell / 2, cell / 2) * 0.24f; goal[o + axis + (high ? 2 : 0)] += off; if (b is null) goal[4 + axis + (high ? 2 : 0)] += off;
            }
            if (sizes) { Side(a); if (b is { } leg) Side(leg); }
        }
        if (shown < 0.02f) { var c = a.GetCenter(); for (int i = 0; i < 8; i++) edges[i] = Spring.At(Mathf.Lerp(i % 2 == 0 ? c.X : c.Y, goal[i], 0.6f)); color = tint; height = default; }
        for (int i = 0; i < 8; i++) edges[i].Step(goal[i], dt);
        height.Step(!dragging ? 0 : wall > 0 ? wall : cell * 0.16f, dt, 260, 0.62f); color = color.Lerp(tint, 1 - MathF.Exp(-dt * 20)); shown += (1 - shown) * (1 - MathF.Exp(-dt * 24));

        void Side(Rect2 r)
        {   // just outside, on the upper and the left side of the screen, since the note at the mouse is below and to the right
            var c = r.GetCenter(); float gap = cell * 0.7f; var cam = GetViewport().GetCamera3D(); if (cam is null) return;
            void Tag(Vector3 p, Vector3 q, float length, bool upright) { var (s, t) = (cam.UnprojectPosition(p), cam.UnprojectPosition(q)); Sizes.Add(((upright ? s.X < t.X : s.Y < t.Y) ? p : q, $"{length:F0} m")); }
            bool turned = MathF.Abs(cam.GlobalBasis.X.X) < 0.7f;     // the camera looks along the other axis
            if (r.Size.X > cell * 1.5f || area) Tag(new(c.X, 0.2f, r.Position.Y - gap), new(c.X, 0.2f, r.End.Y + gap), r.Size.X, turned);
            if (r.Size.Y > cell * 1.5f || area) Tag(new(r.Position.X - gap, 0.2f, c.Y), new(r.End.X + gap, 0.2f, c.Y), r.Size.Y, !turned);
        }
    }

    Sheet? under; bool underUsed;
    /// <summary>A plate under something in the hand or under the mouse, for this frame.</summary>
    public void Under(Rect2 r, Color c) { under ??= new(this, cell, origin); under.Set(r, r, c, 0.16f); underUsed = true; }

    /// <summary>The drag is over: what was drawn is placed, or refused.</summary>
    public void Release(bool ok) => Leave(ok ? End.Placed : End.Refused);
    /// <summary>The drag is called off, and the area shrinks back to where it began.</summary>
    public void Drop() => Leave(End.Dropped);
    void Leave(End how) { if (shown < 0.1f) return; Add(Part(0), Part(4), color, how, MathF.Max(height.V, 0), 0, how == End.Placed ? mouse : from); shown = 0; press = 0; Sizes.Clear(); }

    /// <summary>A flash for something placed that was not dragged out as an area.</summary>
    public void Flash(Rect2 r, Color c, float wait = 0) => Add(r, r, c, End.Placed, cell * 0.12f, wait, r.GetCenter());
    void Add(Rect2 a, Rect2 b, Color c, End how, float h, float wait, Vector2 at) => echoes.Add(new() { Sheet = spare.TryPop(out var s) ? s : new(this, cell, origin), A = a, B = b, C = c, How = how, Height = h, Born = Now + wait, From = at, Reach = a.Merge(b).Size.Length() + cell, Solid = solid && h > cell * 0.3f });

    public override void _Process(double delta)
    {
        Now += delta; float dt = (float)delta; press *= MathF.Exp(-dt * 9);
        if (!wanted) { shown *= MathF.Exp(-dt * 26); Sizes.Clear(); }
        if (shown > 0.02f) sheet.Set(Part(0), Part(4), color, held ? 0.24f : 0.16f, shown, press * 0.8f, press > 0.02f ? new(from.X, from.Y, (1 - press) * cell * 2.5f) : null, MathF.Max(0, height.V), solid); else sheet.Hide();
        wanted = false; if (!underUsed) under?.Hide(); underUsed = false;
        for (int i = echoes.Count - 1; i >= 0; i--)
        {
            var e = echoes[i]; float age = (float)(Now - e.Born); if (age < 0) { e.Sheet.Hide(); continue; }
            float k = age / (e.How == End.Placed ? 0.62f : e.How == End.Refused ? 0.42f : 0.2f); if (k >= 1) { e.Sheet.Hide(); spare.Push(e.Sheet); echoes.RemoveAt(i); continue; }
            float ease = 1 - MathF.Pow(1 - k, 3);
            switch (e.How)
            {
                case End.Placed:    // a squeeze, a ring of light from the mouse, then gone
                    float grow = cell * (0.10f * ease - 0.16f * MathF.Exp(-age * 30)); e.Sheet.Set(e.A.Grow(grow), e.B.Grow(grow), e.C, 0.24f * (1 - k), 1 - k * k, MathF.Exp(-age * 11), new(e.From.X, e.From.Y, e.Reach * ease), e.Height * (1 - ease * (e.Solid ? 0.2f : 1)), e.Solid); break;
                case End.Refused:
                    var shake = new Vector2(MathF.Sin(age * 62) * cell * 0.14f * (1 - k), 0); e.Sheet.Set(new(e.A.Position + shake, e.A.Size), new(e.B.Position + shake, e.B.Size), e.C.Lerp(PlanView.Tint(Fit.Bad) with { A = 1 }, MathF.Min(1, age * 14)), 0.3f, 1 - k * k, 0, null, e.Height * (1 - k), e.Solid); break;
                default:
                    Rect2 Shrink(Rect2 r) => new(r.Position.Lerp(e.From, ease), r.Size * (1 - ease)); e.Sheet.Set(Shrink(e.A), Shrink(e.B), e.C, 0.2f, 1 - k, 0, null, e.Height * (1 - k), e.Solid); break;
            }
        }
    }
}

/// <summary>Draws the length of each side beside an area being dragged out.</summary>
public partial class SizeTags : Control
{
    readonly Stretch s = null!; readonly Func<Camera3D> cam = null!; public SizeTags() { }
    public SizeTags(Stretch s, Func<Camera3D> cam) { this.s = s; this.cam = cam; MouseFilter = MouseFilterEnum.Ignore; }
    bool any; public override void _Process(double delta) { bool now = s.Sizes.Count + s.Names.Count > 0; if (now || any) QueueRedraw(); any = now; }
    public override void _Draw() { var c = cam(); foreach (var (at, text, strong) in s.Names) if (!c.IsPositionBehind(at)) Ui.Pill(this, c.UnprojectPosition(at), text, strong ? Ui.White : Ui.Soft, 13); foreach (var (at, text) in s.Sizes) if (!c.IsPositionBehind(at)) Ui.Pill(this, c.UnprojectPosition(at), text, Ui.White); }
}
