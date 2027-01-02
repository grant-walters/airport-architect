using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

/// <summary>
/// Draws a terminal that a player shaped: floors, walls, doors, furniture and a roof. Walls are cut low when the roof is
/// off, so one can look inside. What is new pops up, starting from where the mouse let go.
/// </summary>
public partial class HallView : Node3D
{
    const float Full = 3, Low = 1.1f, Thick = 0.22f;
    BoxBatch floors = null!, solid = null!, glass = null!, roof = null!; ThingBatch pieces = null!; Node3D lid = null!; readonly List<OmniLight3D> lamps = [];
    Hall? hall; readonly Dictionary<(int x, int y, int side, int what), double> born = []; double now, settled; float cut, grow = 1, night, shownNight = -1; bool dirty, closed = true;
    static readonly Color Dark = new("343b41"), Plaster = new("e9e2d2"), Wood = new("8a6446"), Paved = new("b9b3a5", 0.3f), Top = new("b9b8b0"), Edge = new("40474d");
    /// <summary>Where the last change was made. New walls rise outward from here.</summary>
    public Vector2 Ripple; public Hall? Shown => hall;

    public static HallView Make(Node parent) { var v = new HallView(); parent.AddChild(v); return v; }
    public override void _Ready()
    {
        floors = BoxBatch.Make(this, shadows: false, shader: "floor"); solid = BoxBatch.Make(this); glass = BoxBatch.Make(this, shader: "glass", shadows: false); pieces = ThingBatch.Make(this); lid = new Node3D(); AddChild(lid); roof = BoxBatch.Make(lid); if (hall is not null) { BuildRoof(); Build(); }
    }

    /// <summary>What a floor looks like. Carpet takes a colour that suits the room. The last number picks the pattern.</summary>
    public static Color Floor(string floor, string room) => floor switch { "tile" => room == "kitchen" ? new("dfe3df", 1) : new("cbbfa9", 1), "carpet" => room switch { "quiet" => new("5f7a68", 0.6f), "private" => new("51688a", 0.6f), _ => new("8b9390", 0.6f) }, "wood" => new("8c6746", 0.8f), _ => new("84888a", 0.1f) };

    static bool Outdoor(Hall h, int x, int y, int side) => h[x, y] == 0 || (side == 0 ? h[x, y - 1] : h[x - 1, y]) == 0;
    /// <param name="sudden">Everything is simply there, without popping up.</param>
    public void Show(Hall? h, bool sudden = false)
    {
        if (h == hall) return; var had = hall is null ? [] : Marks(hall); hall = h; dirty = true; born.Clear(); if (h is null) { settled = 0; return; }
        if (roof is null) return; if (sudden) { BuildRoof(); return; }
        foreach (var (key, at) in Marks(h)) if (!had.ContainsKey(key)) { double t = now + Math.Min(0.35, at.DistanceTo(Ripple) * 0.014); born[key] = t; settled = Math.Max(settled, t + 0.5); }
        BuildRoof();
    }
    /// <summary>Everything one can see of a terminal, by place and kind, to find out what is new.</summary>
    static Dictionary<(int, int, int, int), Vector2> Marks(Hall h)
    {
        var d = new Dictionary<(int, int, int, int), Vector2>();
        for (int y = h.Y; y <= h.Y + h.H; y++) for (int x = h.X; x <= h.X + h.W; x++)
        {
            var at = To(Hall.Corner(x, y)); if (h[x, y] != 0) d[(x, y, 9, h.FloorAt(x, y))] = at;
            foreach (int s in new[] { 0, 3 }) if (h.Wall(x, y, s)) d[(x, y, s, Outdoor(h, x, y, s) ? 1 : 0)] = at;
        }
        foreach (var f in h.Fittings) d[(f.X, f.Y, f.Rot + 10, f.Kind.GetHashCode())] = To(f.Center); return d;
    }
    static Vector2 To(V2 v) => new(v.X, v.Y);
    public void Changed() => dirty = true;

    /// <param name="open">0 with the roof on, 1 with the roof off and low walls.</param>
    /// <param name="built">How far the builders are, for a terminal that is going up.</param>
    public void Set(float open, float night, float built = 1)
    {
        float c = Mathf.SmoothStep(0.1f, 1, open), g = MathF.Round(built * 60) / 60; if (c != cut || g != grow) { cut = c; grow = g; dirty = true; } this.night = night; closed = built >= 1;
        if (lid is null) return; lid.Visible = hall is not null && closed && open < 0.75f; if (lid.Visible && hall is { } h) { var m = Mid(h); float size = 1 - open * 0.1f; lid.Transform = new(Basis.FromScale(new(size, 1, size)), new(m.X, open * open * 7, m.Y)); }
    }
    static V2 Mid(Hall h) => Hall.Corner(h.X, h.Y) + new V2(h.W, h.H) / 2;

    public override void _Process(double delta)
    {
        now += delta; if (dirty || now < settled + 0.1) { dirty = now < settled; Build(); }
        if (MathF.Abs(night - shownNight) > 0.02f || lamps.Count == 0 && hall is not null) Light();
    }

    float Age((int, int, int, int) key) => born.TryGetValue(key, out double t) ? (float)(now - t) : 9;
    /// <summary>From 0 to 1 with a little overshoot.</summary>
    static float Pop(float age) { if (age <= 0) return 0; if (age > 0.5f) return 1; return 1 - MathF.Exp(-age * 11) * MathF.Cos(age * 15); }

    void Build()
    {
        floors.Begin(); solid.Begin(); glass.Begin(); pieces.Begin();
        if (hall is { } h)
        {
            float laid = Math.Clamp(grow / 0.3f, 0, 1), high = Mathf.Lerp(Full, Low, cut) * Math.Clamp((grow - 0.2f) / 0.55f, 0, 1); int all = h.Squares.Length;
            for (int y = h.Y; y <= h.Y + h.H; y++) for (int x = h.X; x <= h.X + h.W; x++)
            {
                var o = Hall.Corner(x, y); string kind = h.KindAt(x, y); int floor = h.FloorAt(x, y);
                if (kind.Length > 0 && ((y - h.Y) * h.W + x - h.X) < laid * all) { float k = Pop(Age((x, y, 9, floor))), s = 0.3f + 0.7f * k; if (k > 0) floors.Add(new(o.X + 0.5f, 0.01f + (1 - MathF.Min(1, k)) * 0.35f, o.Y + 0.5f), new(s, 0.07f, s), Floor(HallPlan.Now.Floors[floor].Id, kind)); }
                if (high > 0.03f) { Wall(h, x, y, 0, high); Wall(h, x, y, 3, high); Post(h, x, y, high); }
            }
            if (grow >= 0.8f) foreach (var f in h.Fittings) Piece(h, f);
        }
        floors.End(); solid.End(); glass.End(); pieces.End();
    }

    void Wall(Hall h, int x, int y, int side, float high)
    {
        if (!h.Wall(x, y, side)) return; bool flat = side == 0, outer = Outdoor(h, x, y, side); float k = Pop(Age((x, y, side, outer ? 1 : 0))); if (k <= 0) return; high *= k;
        var o = Hall.Corner(x, y); var c = flat ? new Vector3(o.X + 0.5f, 0, o.Y) : new Vector3(o.X, 0, o.Y + 0.5f); string a = h.KindAt(x, y), b = flat ? h.KindAt(x, y - 1) : h.KindAt(x - 1, y);
        // It reaches a little further where it ends, to close the corner.
        float lo = h.Wall(flat ? x - 1 : x, flat ? y : y - 1, side) ? 0 : Thick / 2, hi = h.Wall(flat ? x + 1 : x, flat ? y : y + 1, side) ? 0 : Thick / 2, along = 1 + lo + hi; c += flat ? new Vector3((hi - lo) / 2, 0, 0) : new Vector3(0, 0, (hi - lo) / 2);
        Vector3 Size(float up, float thick, float length = 0) => flat ? new(length > 0 ? length : along, up, thick) : new(thick, up, length > 0 ? length : along);
        void Part(BoxBatch to, float from, float upto, float thick, Color color) { if (upto > from + 0.005f) to.Add(c with { Y = (from + upto) / 2 }, Size(upto - from, thick), color); }
        if (outer)
        {   // a strip of paving round the building
            var way = (flat ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0)) * (h[x, y] == 0 ? 1 : -1); floors.Add(c + way * 0.45f + Vector3.Up * -0.01f, Size(0.06f, 0.9f, 2.6f), Paved);
        }
        bool door = h.DoorAt(x, y, side) is not null && grow >= 0.8f; const float lintel = 2.34f;
        if (door) { if (high > lintel) { Part(solid, lintel, high, Thick, outer ? Edge : Plaster); } return; }
        if (outer)
        {
            float sill = MathF.Min(high - 0.09f, (a.Length > 0 ? a : b) == "kitchen" ? 1.5f : 0.5f); Part(solid, 0, sill, Thick, Plaster); Part(glass, sill, high - 0.06f, 0.06f, Colors.White); Part(solid, high - 0.09f, high, Thick + 0.03f, Edge);
            if ((flat ? x : y) % 2 == 0 && high > sill) { var at = Hall.Corner(x, y); solid.Add(new(at.X, (sill + high) / 2, at.Y), flat ? new(0.07f, high - sill, 0.14f) : new(0.14f, high - sill, 0.07f), Edge); }
        }
        else { Part(solid, 0, high - 0.05f, Thick - 0.04f, Plaster); Part(solid, 0, MathF.Min(0.85f, high - 0.05f), Thick, Wood); Part(solid, high - 0.06f, high, Thick + 0.03f, Dark); }
    }

    /// <summary>A post where outside walls turn.</summary>
    void Post(Hall h, int x, int y, float high)
    {
        bool e = h.Wall(x, y, 0), w = h.Wall(x - 1, y, 0), s = h.Wall(x, y, 3), n = h.Wall(x, y - 1, 3); int count = (e ? 1 : 0) + (w ? 1 : 0) + (s ? 1 : 0) + (n ? 1 : 0); if (count < 2 || count == 2 && (e && w || s && n)) return;
        if (h[x, y] != 0 && h[x - 1, y] != 0 && h[x, y - 1] != 0 && h[x - 1, y - 1] != 0) return; float k = Pop(e ? Age((x, y, 0, 1)) : w ? Age((x - 1, y, 0, 1)) : 9); var o = Hall.Corner(x, y); high = high * k + 0.03f; if (k > 0) solid.Add(new(o.X, high / 2, o.Y), new(0.28f, high, 0.28f), Edge);
    }

    void Piece(Hall h, Fitting f)
    {
        float age = Age((f.X, f.Y, f.Rot + 10, f.Kind.GetHashCode())), k = Pop(age); if (k <= 0) return; string model = "hall_" + f.Kind; var face = To(Grounds.Dir(f.Rot));
        if (f.Def.Door)
        {   // the front of an outside door looks out
            var (a, _) = f.Sides; bool outer = h.Outer(f); if (outer && h[a.x, a.y] != 0) face = -face; model = f.Kind == "car" ? "hall_car_door" : outer ? "hall_glass_door" : "hall_door";
        }
        pieces.Add(model, new(f.Center.X, 0.045f + (1 - MathF.Min(1, k)) * 1.1f, f.Center.Y), face, null, 0.6f + 0.4f * k, !f.Shut);
    }

    // ---- The roof ----

    void BuildRoof()
    {
        shownNight = -1; roof.Begin(); if (hall is not { Empty: false } h) { roof.End(); return; }
        var mid = Mid(h); Vector3 At(float x, float up, float y) { var p = Hall.Corner(0, 0) + new V2(x, y) - mid; return new(p.X, up, p.Y); }
        foreach (var (x, y, w, d) in Plates(h, (i, j) => h[i, j] != 0)) roof.Add(At(x + w / 2f, Full + 0.1f, y + d / 2f), new(w, 0.2f, d), Top);
        for (int y = h.Y; y <= h.Y + h.H; y++) for (int x = h.X; x <= h.X + h.W; x++)
        {
            if (h.Wall(x, y, 0) && Outdoor(h, x, y, 0)) { float out_ = h[x, y] == 0 ? 0.2f : -0.2f; roof.Add(At(x + 0.5f, Full + 0.16f, y + out_), new(1.7f, 0.46f, 0.36f), Edge); }
            if (h.Wall(x, y, 3) && Outdoor(h, x, y, 3)) { float out_ = h[x, y] == 0 ? 0.2f : -0.2f; roof.Add(At(x + out_, Full + 0.16f, y + 0.5f), new(0.36f, 0.46f, 1.7f), Edge); }
        }
        foreach (var r in h.Rooms)
        {
            var own = Plates(h, (i, j) => h[i, j] == r.Id).MaxBy(p => Math.Min(p.w, p.d) * 100 + p.w * p.d); if (Math.Min(own.w, own.d) < 3) continue; float cx = own.x + own.w / 2f, cy = own.y + own.d / 2f;
            if (r.Kind == "kitchen") { roof.Add(At(cx, Full + 0.62f, cy), new(1.7f, 0.85f, 1.3f), new("a9afb0")); roof.Add(At(cx, Full + 1.06f, cy), new(1.1f, 0.05f, 1), Dark); roof.Add(At(cx + 1.3f, Full + 0.5f, cy), new(0.4f, 0.6f, 0.4f), Edge); continue; }
            int n = Math.Max(1, own.w / 5), m = Math.Max(1, own.d / 5); for (int i = 0; i < n; i++) for (int j = 0; j < m; j++)
            { var c = At(own.x + (i + 0.5f) * own.w / n, Full + 0.27f, own.y + (j + 0.5f) * own.d / m); roof.Add(c, new(1.9f, 0.16f, 1.9f), new("e6e6e1")); roof.Add(c + Vector3.Up * 0.03f, new(1.65f, 0.16f, 1.65f), new("41616f")); }
        }
        roof.End();
    }

    /// <summary>Covers squares with as few rectangles as is easy.</summary>
    public static List<(int x, int y, int w, int d)> Plates(Hall h, Func<int, int, bool> wanted)
    {
        var list = new List<(int, int, int, int)>(); var done = new HashSet<(int, int)>(); bool Free(int x, int y) => x < h.X + h.W && y < h.Y + h.H && wanted(x, y) && !done.Contains((x, y));
        for (int y = h.Y; y < h.Y + h.H; y++) for (int x = h.X; x < h.X + h.W; x++)
        {
            if (!Free(x, y)) continue; int w = 1, d = 1; while (Free(x + w, y)) w++; while (Enumerable.Range(x, w).All(i => Free(i, y + d))) d++;
            for (int j = y; j < y + d; j++) for (int i = x; i < x + w; i++) done.Add((i, j)); list.Add((x, y, w, d));
        }
        return list;
    }

    /// <summary>A warm lamp under the ceiling of each room, for the evening. They cost something, so a few large ones have to do.</summary>
    void Light()
    {
        shownNight = night; int n = 0;
        if (hall is { } h && night > 0.05f) foreach (var (x, y, w, d) in h.Rooms.SelectMany(r => Plates(h, (i, j) => h[i, j] == r.Id)).Where(p => p.w * p.d >= 9).OrderByDescending(p => p.w * p.d).Take(8))
        {
            if (n == lamps.Count) { var l = new OmniLight3D { LightColor = new("ffdcb0"), ShadowEnabled = false, OmniAttenuation = 1.1f }; AddChild(l); lamps.Add(l); }
            var p = Hall.Corner(x, y) + new V2(w, d) / 2; var lamp = lamps[n++]; lamp.Visible = true; lamp.Position = new(p.X, 2.7f, p.Y); lamp.OmniRange = MathF.Max(w, d) * 0.62f + 2.5f; lamp.LightEnergy = 1.7f * night;
        }
        for (int i = n; i < lamps.Count; i++) lamps[i].Visible = false;
    }
}
