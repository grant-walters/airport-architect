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
        Hand = new Stretch(Cell, Corner0); AddChild(Hand); Fine = new Stretch(1, Corner0); AddChild(Fine);
        flat = BoxBatch.Make(this, glow: true); puffs = BoxBatch.Make(this, shadows: false, shader: "puff", flat: true);
        for (int i = 0; i < 4; i++) { looks[i] = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/preview.gdshader") }; looks[i].SetShaderParameter("tint", Tints[i]); arrowLooks[i] = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled, AlbedoColor = Tints[i].Lerp(Colors.White, 0.35f) with { A = 0.95f } }; }
        gridLook = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/grid.gdshader") }; gridLook.SetShaderParameter("cell", Cell); gridLook.SetShaderParameter("origin", new Vector2(Grounds.X0, Grounds.Y0));
        float w = Grounds.W * Cell, h = Grounds.PublicRoad * Cell;
        grid = new MeshInstance3D { Mesh = new PlaneMesh { Size = new(w, h) }, MaterialOverride = gridLook, Position = new(Grounds.X0 + w / 2, 0.09f, Grounds.Y0 + h / 2), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false }; AddChild(grid);
    }

    public void Begin() { flat.Begin(); used = usedSheets = usedArrows = heldNow = 0; }
    public void End() { flat.End(); for (int i = used; i < models.Count; i++) models[i].Visible = false; for (int i = usedSheets; i < sheets.Count; i++) sheets[i].Hide(); for (int i = usedArrows; i < arrows.Count; i++) arrows[i].Visible = false; for (int i = heldNow; i < held.Count; i++) held[i].Live = false; }

    float gridShown; bool fineGrid;
    /// <summary>The grid opens outward from the mouse and closes the same way.</summary>
    public void Grid(bool on, V2 focus, bool fine = false)
    {
        if (fine != fineGrid) { fineGrid = fine; gridLook.SetShaderParameter("cell", fine ? 1 : Cell); gridLook.SetShaderParameter("reach", fine ? 38 : 120); gridLook.SetShaderParameter("major", fine ? Cell : 5); gridLook.SetShaderParameter("heavy", fine ? 3f : 1.5f); gridLook.SetShaderParameter("tint", new Color(1, 1, 1, fine ? 0.13f : 0.16f)); }
        gridShown += ((on ? 1 : 0) - gridShown) * (1 - MathF.Exp(-(float)GetProcessDeltaTime() * 9)); grid.Visible = gridShown > 0.01f; if (!grid.Visible) return;
        gridLook.SetShaderParameter("focus", new Vector2(focus.X, focus.Y)); gridLook.SetShaderParameter("shown", gridShown);
    }
    public void Box(V2 center, float w, float h, Color c, float height = 0.06f, float y = 0.12f) => flat.Add(At(center, y + height / 2), new(w, height, h), c);
    public void Tile(int c, Fit f, float strength = 1) => Box(Grounds.Mid(c), Cell - 0.35f, Cell - 0.35f, Tint(f) with { A = 0.45f * strength });

    /// <summary>Colours the tiles round the mouse where nothing can be built, with a line where the free land begins. It fades out with distance.</summary>
    public void Taken(V2 focus, bool[] blocked)
    {
        const int Far = 11; var (fx, fy) = Grounds.CellOf(focus); var red = Tint(Fit.Bad); bool At(int x, int y) => !Grounds.In(x, y) || blocked[Grounds.At(x, y)];
        for (int y = fy - Far; y <= fy + Far; y++) for (int x = fx - Far; x <= fx + Far; x++)
        {
            if (!Grounds.In(x, y) || y > Grounds.PublicRoad || !At(x, y)) continue; var mid = Grounds.Mid(Grounds.At(x, y)); float near = (1 - Mathf.SmoothStep(45f, Cell * (Far - 0.5f), V2.Distance(mid, focus))) * gridShown; if (near <= 0.01f) continue;
            Box(mid, Cell, Cell, red with { A = 0.22f * near }, 0.01f, 0.1f);
            foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }) if (!At(x + dx, y + dy)) Box(mid + new V2(dx, dy) * (Cell / 2 - 0.1f), dx == 0 ? Cell : 0.2f, dx == 0 ? 0.2f : Cell, red with { A = 0.85f * near }, 0.02f, 0.11f);
        }
    }

    readonly List<Sheet> sheets = []; int usedSheets; static readonly Vector2 Corner0 = new(Grounds.X0, Grounds.Y0);
    /// <summary>What is being drawn out by hand. It springs, rings and shakes.</summary>
    public Stretch Hand = null!;
    /// <summary>The same for rooms, on squares of one metre.</summary>
    public Stretch Fine = null!;
    public static Rect2 Tiles(int x, int y, int w, int h) => new(Grounds.X0 + x * Cell, Grounds.Y0 + y * Cell, w * Cell, h * Cell);
    static Rect2 Around(V2 center, float w, float h) => new(center.X - w / 2, center.Y - h / 2, w, h);
    void Plate(Rect2 r, Color c, float fill) { if (usedSheets == sheets.Count) sheets.Add(new(this, Cell, Corner0)); sheets[usedSheets++].Set(r, r, c with { A = 1 }, fill, c.A); }

    /// <summary>A clean line round something.</summary>
    public void Outline(V2 center, float w, float h, Color c) => Plate(Around(center, w, h), c, 0.05f);

    void Model(string name, Vector3 at, float turn, Fit f, Vector3 size)
    {
        if (used == models.Count) { var n = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; AddChild(n); models.Add(n); }
        var m = models[used++]; m.Visible = true; var mesh = FieldModels.Get(name); if (m.Mesh != mesh) m.Mesh = mesh; if (m.MaterialOverride != looks[(int)f]) m.MaterialOverride = looks[(int)f];
        m.Transform = new Transform3D(new Basis(Vector3.Up, turn) * Basis.FromScale(size * 1.004f), at);
    }

    /// <summary>A building in the hand: it glides from place to place, and each one in a row slides out of the one before it.</summary>
    sealed class Held { public Spring X, Y, Turn, Size, High; public bool Live; }
    readonly List<Held> held = []; int heldNow;
    public void Hold(Thing t, Fit fit) { var (shift, turn, size, up) = Glide(t.Center, t.Front, 0.7f); Thing(t, fit, 1, shift, turn, Vector3.One * size, up); }
    /// <summary>Furniture or a door in the hand.</summary>
    public void Hold(string model, V2 center, V2 front, Fit fit) { var (shift, turn, size, up) = Glide(center, front, 0.18f); Model(model, At(center + shift, 0.05f + up), turn, fit, Vector3.One * size); }
    (V2 shift, float turn, float size, float up) Glide(V2 center, V2 front, float rest)
    {
        while (held.Count <= heldNow) held.Add(new()); var h = held[heldNow]; float turn = MathF.Atan2(-front.X, -front.Y), dt = (float)GetProcessDeltaTime();
        if (!h.Live) { var o = heldNow > 0 ? held[heldNow - 1] : null; h.Live = true; h.X = Spring.At(o?.X.V ?? center.X); h.Y = Spring.At(o?.Y.V ?? center.Y); h.Turn = Spring.At(turn); h.Size = Spring.At(0.55f); h.High = Spring.At(o is null ? rest * 4 : rest); }
        while (turn - h.Turn.V > MathF.PI) h.Turn.V += MathF.Tau; while (turn - h.Turn.V < -MathF.PI) h.Turn.V -= MathF.Tau;
        h.X.Step(center.X, dt, 700, 0.8f); h.Y.Step(center.Y, dt, 700, 0.8f); h.Turn.Step(turn, dt, 420, 0.7f); h.Size.Step(1, dt, 420, 0.6f); h.High.Step(rest, dt, 300, 0.6f); heldNow++;
        return (new(h.X.V - center.X, h.Y.V - center.Y), h.Turn.V, h.Size.V, h.High.V);
    }

    /// <summary>A building as it will stand, on its tiles, with an arrow at the side that has to touch a taxiway or a road.</summary>
    public void Thing(Thing t, Fit fit, float strength = 1, V2 shift = default, float? turned = null, Vector3? scaled = null, float up = 0)
    {
        if (t.Hall is { } hall) { Blueprint(hall, fit, shift); return; }
        var c = Tint(fit); var f = t.Front; var size = scaled ?? Vector3.One; float w = t.W * Cell, h = t.H * Cell, turn = turned ?? MathF.Atan2(-f.X, -f.Y); var center = t.Center + shift;
        Plate(Around(center, (w - 0.5f) * size.X, (h - 0.5f) * size.Z), c with { A = strength }, fit == Fit.Ordered ? 0.16f : 0.22f);
        string? model = t.Kind switch { ThingKind.Hangar => "hangar", ThingKind.TieDown => "tie", ThingKind.Pump => "pump", ThingKind.Bench => "bench", ThingKind.Shed => "shed", ThingKind.JetHangar => "jet_hangar", ThingKind.FuelDepot => "fuel_depot", _ => null };
        if (model is not null) Model(model, At(center, 0.03f + up), turn, fit, size);
        if (t.Kind == ThingKind.CarPark) for (int i = 0; i <= 4; i++) foreach (float z in new[] { -4.8f, 4.8f }) Box(center + new V2(-8.4f + i * 4.2f, z) * size.X, 0.2f, 5.2f * size.Z, c with { A = 0.9f * strength });
        if (t.Def.Needs.Length == 0) return;
        // An arrow just outside the open side, nudging toward what it needs
        float nudge = fit == Fit.Ordered ? 0 : 0.5f * MathF.Sin((float)(clock * 6 % Math.Tau)); var tip = center + f * ((t.Rot % 2 == 0 ? h : w) / 2 + 2.6f + nudge);
        if (usedArrows == arrows.Count) { var n = new MeshInstance3D { Mesh = arrow ??= Arrow(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; AddChild(n); arrows.Add(n); }
        var a = arrows[usedArrows++]; a.Visible = true; a.MaterialOverride = arrowLooks[(int)fit]; a.Transform = new(new Basis(Vector3.Up, turn), At(tip, 0.22f));
    }
    /// <summary>A terminal as it will be: its floor, lines where walls go, and the furniture.</summary>
    public void Blueprint(Hall h, Fit fit, V2 shift = default)
    {
        var c = Tint(fit); foreach (var (x, y, w, d) in HallView.Plates(h, (i, j) => h[i, j] != 0)) Box(Hall.Corner(x, y) + new V2(w, d) / 2 + shift, w, d, c with { A = 0.3f });
        for (int y = h.Y; y <= h.Y + h.H; y++) for (int x = h.X; x <= h.X + h.W; x++)
        {
            if (h.Wall(x, y, 0) && h.DoorAt(x, y, 0) is null) Box(Hall.Corner(x, y) + new V2(0.5f, 0) + shift, 1, 0.16f, c with { A = 0.75f }, 0.7f); if (h.Wall(x, y, 3) && h.DoorAt(x, y, 3) is null) Box(Hall.Corner(x, y) + new V2(0, 0.5f) + shift, 0.16f, 1, c with { A = 0.75f }, 0.7f);
        }
        foreach (var f in h.Fittings) { var face = Grounds.Dir(f.Rot); if (f.Def.Door && h.Outer(f) && h[f.Sides.Item1.x, f.Sides.Item1.y] != 0) face = -face; Model(PieceOf(h, f), At(f.Center + shift, 0.1f), MathF.Atan2(-face.X, -face.Y), fit, Vector3.One); }
    }
    public static string PieceOf(Hall h, Fitting f) => f.Kind == "car" ? "hall_car_door" : f.Def.Door && h.Outer(f) ? "hall_glass_door" : "hall_" + f.Kind;
    readonly List<MeshInstance3D> arrows = []; int usedArrows; static ArrayMesh? arrow; readonly StandardMaterial3D[] arrowLooks = new StandardMaterial3D[4];
    /// <summary>A chevron on the ground that points along -Z.</summary>
    static ArrayMesh Arrow()
    {
        var s = new SurfaceTool(); s.Begin(Mesh.PrimitiveType.Triangles); Vector3 tip = new(0, 0, -1.7f), inner = new(0, 0, -0.5f);
        foreach (int side in new[] { -1, 1 }) { Vector3 far = new(side * 2.3f, 0, 0.6f), low = new(side * 2.3f, 0, 1.8f); foreach (var v in new[] { tip, far, low, tip, low, inner }) s.AddVertex(v); }
        return s.Commit();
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
            if (j.Thing is { } t && j.Kind is JobKind.Build or JobKind.Move) { if (j.Progress < 0.02f) { float age = Age(j.Id), drop = MathF.Exp(-age * 9) * MathF.Cos(age * 17); Thing(t, Fit.Ordered, 1, default, null, new(1 + drop * 0.07f, 1 - drop * 0.22f, 1 + drop * 0.07f)); } else if (t.Hall is { } hall) Outline(t.Center, hall.W + 3, hall.H + 3, Tint(Fit.Ordered) with { A = 0.6f }); else Outline(t.Center, t.W * Cell - 0.5f, t.H * Cell - 0.5f, Tint(Fit.Ordered) with { A = 0.8f }); }
            else if (j.Kind == JobKind.Hall) { }
            else if (j.Kind == JobKind.Remove) Outline(j.Thing!.Center, j.Thing.W * Cell - 0.5f, j.Thing.H * Cell - 0.5f, Tint(Fit.Bad) with { A = 0.8f });
            else if (j.Tiles.Count > 0) foreach (int c in j.Tiles.Skip(j.Done)) Tile(c, j.Kind == JobKind.Clear ? Fit.Bad : Fit.Ordered, 0.75f);
            else if (j.After is { } s) for (int i = 0; i < s.Length; i++) foreach (int c in s.SectionCells(i)) if (!a.Ground.Strips.Exists(o => o.Covers(c % Grounds.W, c / Grounds.W))) Tile(c, Fit.Ordered, 0.75f);
    }

    readonly Dictionary<int, double> seen = [];
    /// <summary>Seconds since this order was first drawn. New ones land with a small bounce.</summary>
    float Age(int id) { if (!seen.TryGetValue(id, out double at)) seen[id] = at = clock; return (float)(clock - at); }

    /// <summary>A ring of dust, for something just finished.</summary>
    double clock;
    public void Burst(V2 at, float size) => bursts.Add((at, size, clock));

    public override void _Process(double delta)
    {
        double now = clock += delta; puffs.Begin(); bursts.RemoveAll(b => now - b.born > 1.4);
        foreach (var (at, size, born) in bursts)
        {
            float k = (float)(now - born) / 1.4f, out_ = 1 - (1 - k) * (1 - k); int n = (int)Math.Clamp(size * 1.6f, 10, 40);
            for (int i = 0; i < n; i++) { float a = i * Mathf.Tau / n, d = size * (0.55f + 0.35f * out_); puffs.Add(At(at + new V2(MathF.Cos(a), MathF.Sin(a)) * d, 0.5f + out_ * 1.2f), Vector3.One * (1.6f + 2.4f * out_), new Color(0.74f, 0.64f, 0.50f, 0.55f * (1 - k))); }
        }
        puffs.End();
    }
}
