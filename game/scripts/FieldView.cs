using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

/// <summary>Draws the recreational airfield from the state of an <see cref="Aerodrome"/>.</summary>
public partial class FieldView : Node3D
{
    const float Cell = Grounds.Cell;
    Paving paving = null!; Daylight day = null!; LightPoints lamps = null!;
    BoxBatch still = null!, ghost = null!, moving = null!, trees = null!;
    ThingBatch cars = null!; PeopleView people = null!;
    readonly Crowd crowd = new(new NavGrid(1, 1), 400);
    readonly Dictionary<long, int> who = []; readonly Dictionary<int, (Color shirt, bool bag)> looks = [];
    readonly Dictionary<int, PlaneView> planes = [];
    readonly List<Node3D> placed = [];
    readonly Dictionary<string, MultiMeshInstance3D> many = []; readonly Dictionary<string, List<Transform3D>> spots = [];
    readonly Dictionary<object, (Vector3 was, Vector3 now, float yaw0, float yaw1)> smooth = [];
    Label3D sign = null!;
    int shown = -1; long tick = -1; bool first = true;
    static readonly Color[] CarColors = [new("d8dadb"), new("22262a"), new("8b1e24"), new("35506b"), new("6c7378"), new("f0efe9"), new("4a6b4a"), new("b58a3a")];
    public float Night => day.Night;

    static Vector3 At(V2 p, float y = 0) => new(p.X, y, p.Y);
    static Vector2 To(V2 p) => new(p.X, p.Y);

    public override void _Ready()
    {
        paving = new Paving { Inner = 6, Outer = 3 }; AddChild(paving);
        day = new Daylight(); AddChild(day); lamps = LightPoints.Make(this);
        still = BoxBatch.Make(this); trees = BoxBatch.Make(this); moving = BoxBatch.Make(this); ghost = BoxBatch.Make(this, glow: true);
        cars = ThingBatch.Make(this); people = new PeopleView(400) { Look = i => looks.TryGetValue(i, out var l) ? (l.shirt, false, l.bag) : (Colors.White, false, false) }; AddChild(people);
        sign = new Label3D { PixelSize = 0.016f, FontSize = 90, OutlineSize = 0, Modulate = new("fff3d0"), Shaded = false, DoubleSided = false }; AddChild(sign);
        sign.AddChild(new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = new StandardMaterial3D { AlbedoColor = new("35586a") } });
    }

    // ---- The ground, redrawn only when something was built ----

    void Rebuild(Aerodrome a)
    {
        var g = a.Ground; Color chalk = new("efeadb", 0.75f), white = new("e2e2da"), track = new("6e5236", 0.30f), yellow = new("cf9f22");
        paving.Begin(); still.Begin(); foreach (var s in spots.Values) s.Clear();
        void Tile(Surface s, int c, float inset = 0) { var m = Grounds.Mid(c); float h = Cell / 2 - inset; paving.Fill(s, m.X - h, m.Y - h, m.X + h, m.Y + h); }
        for (int c = 0; c < Grounds.Cells; c++)
        {
            var cover = g[c]; if (cover == Cover.Grass) continue;
            int x = c % Grounds.W, y = c / Grounds.W;
            if (cover == Cover.Road)
            {   // narrower than its tile, joined to its neighbours and to car parks
                var m = Grounds.Mid(c); bool mine = y != Grounds.PublicRoad; var s = mine ? Surface.Gravel : Surface.Road; const float half = 3.4f;
                bool R(int dx, int dy) => Grounds.In(x + dx, y + dy) && (g[Grounds.At(x + dx, y + dy)] == Cover.Road || g.ThingAt(x + dx, y + dy) is { Kind: ThingKind.CarPark } p && p.FrontCells().Contains(c));
                paving.Fill(s, m.X - half, m.Y - half, m.X + half, m.Y + half);
                if (R(1, 0) || !mine) paving.Fill(s, m.X, m.Y - half, m.X + 4.5f, m.Y + half); if (R(-1, 0) || !mine) paving.Fill(s, m.X - 4.5f, m.Y - half, m.X, m.Y + half);
                if (R(0, 1)) paving.Fill(s, m.X - half, m.Y, m.X + half, m.Y + 4.5f); if (R(0, -1)) paving.Fill(s, m.X - half, m.Y - 4.5f, m.X + half, m.Y);
                if (!mine) paving.Line(m.X - 2.2f, m.Y, m.X + 2.2f, m.Y, 0.16f, white);
            }
            else Tile(cover == Cover.Taxiway ? Surface.Taxiway : Surface.Dirt, c);
            if (cover == Cover.Taxiway)
            {   // a yellow line to follow
                var m = Grounds.Mid(c); int n = 0; for (int r = 0; r < 4; r++) { var d = Grounds.Dir(r); int nx = x + (int)d.X, ny = y + (int)d.Y; if (Grounds.In(nx, ny) && (g.Taxiable(Grounds.At(nx, ny)) || g.StripAt(nx, ny) is not null)) { paving.Line(m.X, m.Y, m.X + d.X * 4.5f, m.Y + d.Y * 4.5f, 0.22f, yellow); n++; } }
            }
        }
        foreach (var s in g.Strips) DrawStrip(s, chalk, white, track);
        foreach (var n in placed) n.QueueFree(); placed.Clear();
        foreach (var t in g.Things) DrawThing(a, t, chalk);
        foreach (var j in a.Jobs) DrawSite(a, j);
        Put("sock", g.Strips.Count > 0 ? At(g.Strips[0].Section(0) + new V2(g.Strips[0].Upright ? -24 : 10, g.Strips[0].Upright ? 10 : -26)) : new(0, 0, -200), new(0, -1));
        still.End();
        foreach (var (name, list) in spots)
        {
            if (!many.TryGetValue(name, out var m)) { many[name] = m = new MultiMeshInstance3D { Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = FieldModels.Get(name) } }; AddChild(m); }
            m.Multimesh.InstanceCount = list.Count; for (int i = 0; i < list.Count; i++) m.Multimesh.SetInstanceTransform(i, list[i]);
        }
        if (first) { paving.End(); DrawTrees(a); first = false; } else paving.EndSoon();
        var shed = a.Shed; sign.Text = a.FullName; sign.PixelSize = MathF.Min(0.016f, 10.6f / MathF.Max(1, ThemeDB.FallbackFont.GetStringSize(sign.Text, fontSize: 90).X)); var size = ThemeDB.FallbackFont.GetStringSize(sign.Text, fontSize: 90) * sign.PixelSize;
        // Over the porch, facing the way the shed does.
        sign.Position = At(shed.Center + shed.Front * 4.05f, 3.6f); sign.Rotation = new(0, Yaw(shed.Front) + MathF.PI, 0); var board = sign.GetChild<MeshInstance3D>(0); board.Scale = new(size.X + 0.7f, size.Y * 0.95f, 0.1f); board.Position = new(0, 0, -0.09f);
    }

    static float Yaw(V2 face) => MathF.Atan2(-face.X, -face.Y);
    void Put(string mesh, Vector3 at, V2 face) { if (!spots.TryGetValue(mesh, out var l)) spots[mesh] = l = []; l.Add(new(new Basis(Vector3.Up, Yaw(face)), at)); }

    void DrawStrip(Strip s, Color chalk, Color white, Color track)
    {
        var side = new V2(-s.Along.Y, s.Along.X); float half = s.Wide * Cell / 2;
        Vector2 P(float along, float across) => To(s.Start + s.Along * along + side * across);
        void Fill(Surface k, int i) { Vector2 p = P(i * Cell, -half), q = P((i + 1) * Cell, half); paving.Fill(k, p.X, p.Y, q.X, q.Y); }
        for (int i = 0; i < s.Length; i++)
        {
            bool paved = s.Paved[i] == 1; Fill(paved ? Surface.Runway : Surface.Dirt, i); float a = i * Cell;
            if (paved && i % 4 is 1 or 2 && i > 6 && i < s.Length - 7) paving.Line([P(a, 0), P(a + (i % 4 == 1 ? Cell : 4), 0)], 0.45f, white);
            if (!paved) foreach (float k in new[] { -1.5f, 1.5f }) paving.Line([P(a, k), P(a + Cell, k)], 0.55f, track);
            if (!paved && i % 4 == 0) foreach (float k in new[] { -half - 1.6f, half + 1.6f }) if (!Joined(s, i)) Put("cone", At(s.Start + s.Along * (a + 4) + side * k), side);
        }
        float len = s.Length * Cell; string[] no = s.Upright ? ["18", "36"] : ["09", "27"];
        for (int end = 0; end < 2; end++)
        {
            bool paved = s.Paved[end == 0 ? 0 : ^1] == 1; var c = paved ? white : chalk; float from = end == 0 ? 0 : len, d = end == 0 ? 1 : -1;
            if (paved) for (int i = -3; i <= 3; i++) { if (i != 0) paving.Line([P(from + d * 4, i * 2.1f), P(from + d * 16, i * 2.1f)], 1, c); }
            else paving.Line([P(from + d * 3, -half + 1.5f), P(from + d * 3, half - 1.5f)], 0.8f, c);
            paving.Number(no[end], P(from + d * (paved ? 25 : 14), 0), To(s.Along) * d, 9, c);
        }
    }
    bool Joined(Strip s, int i) => s.Beside(i).Any(c => field!.Ground.Taxiable(c));
    Aerodrome? field;

    void DrawThing(Aerodrome a, Thing t, Color chalk)
    {
        var c = t.Center; var f = t.Front; var r = new V2(-f.Y, f.X);
        switch (t.Kind)
        {
            case ThingKind.Hangar: Put(new[] { "hangar", "hangar2", "hangar3" }[t.Id % 3], At(c), f); break;
            case ThingKind.TieDown:
                var free = t.Pilot == 0 ? chalk : chalk with { A = 0.45f };
                foreach (float s in new[] { -1f, 1f }) { paving.Line([To(c + r * s * 8.3f + f * 8), To(c + r * s * 8.3f - f * 8)], 0.18f, free); }
                paving.Line([To(c - r * 8.3f - f * 8), To(c + r * 8.3f - f * 8)], 0.18f, free); Put("tie", At(c), f); break;
            case ThingKind.Pump: { var m = c; paving.Fill(Surface.Dirt, m.X - 8, m.Y - 8, m.X + 8, m.Y + 8); foreach (var p in t.FrontCells()) { var q = Grounds.Mid(p); if (a.Ground.Taxiable(p)) paving.Fill(Surface.Dirt, q.X - 4.5f, q.Y - 4.5f, q.X + 4.5f, q.Y + 4.5f); } Put("pump", At(c), f); break; }
            case ThingKind.Shed: Put("shed", At(c), f); break;
            case ThingKind.Bench: Put("bench", At(c), f); break;
            case ThingKind.CarPark:
                paving.Fill(Surface.Gravel, c.X - 8.8f, c.Y - 8.8f, c.X + 8.8f, c.Y + 8.8f);
                for (int i = 0; i <= 4; i++) foreach (float z in new[] { -4.8f, 4.8f }) paving.Line(c.X - 8.4f + i * 4.2f, c.Y + z - 2.6f, c.X - 8.4f + i * 4.2f, c.Y + z + 2.6f, 0.14f, chalk);
                break;
        }
    }

    /// <summary>A fenced building site, with the frame going up as the work goes on.</summary>
    void DrawSite(Aerodrome a, Work j)
    {
        void Post(V2 p, float h = 1.1f, string c = "f08a24") => still.Add(At(p, h / 2), new(0.1f, h, 0.1f), new(c));
        if (j.Thing is { } t && j.Kind is JobKind.Build or JobKind.Move or JobKind.Remove)
        {
            var o = Grounds.Corner(t.X, t.Y); float w = t.W * Cell, h = t.H * Cell;
            for (float k = 0.3f; k <= w; k += (w - 0.6f) / 4) { Post(o + new V2(k, 0.3f)); Post(o + new V2(k, h - 0.3f)); }
            for (float k = 0.3f; k <= h; k += (h - 0.6f) / 4) { Post(o + new V2(0.3f, k)); Post(o + new V2(w - 0.3f, k)); }
            foreach (float y in new[] { 0.5f, 0.95f }) { still.Add(At(o + new V2(w / 2, 0.3f), y), new(w - 0.6f, 0.06f, 0.03f), new("ff9d3c")); still.Add(At(o + new V2(w / 2, h - 0.3f), y), new(w - 0.6f, 0.06f, 0.03f), new("ff9d3c")); still.Add(At(o + new V2(0.3f, h / 2), y), new(0.03f, 0.06f, h - 0.6f), new("ff9d3c")); still.Add(At(o + new V2(w - 0.3f, h / 2), y), new(0.03f, 0.06f, h - 0.6f), new("ff9d3c")); }
            still.Add(At(o + new V2(w * 0.78f, h * 0.2f), 0.3f), new(2.2f, 0.6f, 1.1f), new("c79a5b"));
        }
        else foreach (int c in j.Tiles.Skip(j.Done))
        { var m = Grounds.Mid(c); foreach (var k in new[] { new V2(-4.1f, -4.1f), new V2(4.1f, 4.1f) }) { Post(m + k, 0.7f); still.Add(At(m + k, 0.72f), new(0.3f, 0.2f, 0.04f), new("ffd23c")); } }
        if (j.After is { } s && j.Kind is JobKind.NewStrip or JobKind.Extend)
            for (int i = 0; i < s.Length; i++) { if (a.Ground.Strips.Exists(o => o.Id == s.Id && o.Covers(Grounds.CellOf(s.Section(i)).x, Grounds.CellOf(s.Section(i)).y))) continue; var side = new V2(-s.Along.Y, s.Along.X) * (s.Wide * Cell / 2); foreach (float k in new[] { -1f, 1f }) { Post(s.Section(i) + side * k, 0.7f); still.Add(At(s.Section(i) + side * k, 0.72f), new(0.3f, 0.2f, 0.04f), new("ffd23c")); } }
    }

    void DrawTrees(Aerodrome a)
    {
        trees.Begin(); var rng = new Random(11);
        void Tree(float x, float z)
        {
            float h = 4.5f + rng.NextSingle() * 5.5f; var leaf = new Color("2f4a26").Lerp(new Color("66732f"), rng.NextSingle()); float turn = rng.NextSingle() * 1.5f, c = MathF.Cos(turn), s = MathF.Sin(turn);
            trees.Add(new(x, h * 0.2f, z), new(0.45f, h * 0.4f, 0.45f), new("4a3a2a"), c, s); trees.Add(new(x, h * 0.5f, z), new(h * 0.5f, h * 0.4f, h * 0.5f), leaf, c, s); trees.Add(new(x, h * 0.76f, z), new(h * 0.34f, h * 0.36f, h * 0.34f), leaf.Lightened(0.06f), s, c);
        }
        float road = Grounds.Mid(Grounds.At(0, Grounds.PublicRoad)).Y;
        for (int i = 0; i < 420; i++) Tree(-420 + rng.NextSingle() * 1160, road + 14 + rng.NextSingle() * rng.NextSingle() * 170);
        for (int i = 0; i < 240; i++) Tree(-520 + rng.NextSingle() * 1400, -262 - rng.NextSingle() * 130);
        for (int i = 0; i < 110; i++) { Tree(-460 - rng.NextSingle() * 90, -250 + rng.NextSingle() * 320); Tree(765 + rng.NextSingle() * 90, -250 + rng.NextSingle() * 320); }
        // A few houses along the road, so the lane leads somewhere
        for (int i = 0; i < 9; i++) { float x = -380 + i * 128 + rng.NextSingle() * 40, z = road + 24 + rng.NextSingle() * 8; trees.Add(new(x, 2, z), new(11, 4, 8), new Color("d9d2c2").Lerp(new("a8b4b8"), rng.NextSingle())); trees.Add(new(x, 4.5f, z), new(12, 1, 9), new("5d4640")); trees.Add(new(x, 5.3f, z), new(12, 0.8f, 5), new("6b5048")); }
        trees.End();
    }

    // ---- Everything that moves, every frame ----

    public void Draw(Aerodrome a, float alpha, float dt, Vector3 camera, int selected)
    {
        field = a; if (shown != a.GroundVersion) { shown = a.GroundVersion; Rebuild(a); }
        day.SetTime(a.Minute); bool step = tick != a.Ticks; tick = a.Ticks;
        lamps.Begin(); moving.Begin(); cars.Begin();
        (Vector3 at, float yaw) Between(object key, Vector3 p, float heading)
        {
            if (!smooth.TryGetValue(key, out var s) || s.now.DistanceSquaredTo(p) > 900) s = (p, p, heading, heading);
            if (step) s = (s.now, p, s.yaw1, heading); smooth[key] = s;
            return (s.was.Lerp(s.now, alpha), Mathf.LerpAngle(s.yaw0, s.yaw1, alpha));
        }
        // Planes
        foreach (var (id, n) in planes.ToList()) if (a.Crafts.Find(c => c.Id == id) is not { State: not (CraftState.Away or CraftState.Circling) }) { n.QueueFree(); planes.Remove(id); }
        foreach (var c in a.Crafts)
        {
            if (c.State is CraftState.Away or CraftState.Circling) continue;
            if (!planes.TryGetValue(c.Id, out var node)) { planes[c.Id] = node = new PlaneView(c.Type.Type.Shape, Liveries.For("local-pilots", c.Paint)); AddChild(node); smooth.Remove(c); }
            var (at, h) = Between(c, At(c.Pos, c.Height), c.Heading); node.Position = at;
            float pitch = c.State == CraftState.TakingOff && c.Speed > c.Type.Speed - 3 ? Mathf.Min(0.2f, (c.Speed - c.Type.Speed + 3) * 0.02f) : c.Height > 0 ? 0.045f : 0;
            node.Quaternion = new Quaternion(Vector3.Up, MathF.Atan2(-MathF.Cos(h), -MathF.Sin(h))) * new Quaternion(Vector3.Right, pitch);
            node.Running = c.Moves; node.Moving = c.Speed > 0.3f; node.Strobes = c.State is CraftState.Landing or CraftState.TakingOff; node.Animate(dt, Night); node.AddLamps(lamps);
            if (c.Moves && c.Height <= 0 && c.Speed > 9) Dust(at, h, c.Speed);
        }
        // Trucks and cars
        foreach (var t in a.Trucks)
        {
            var (at, h) = Between(t, At(t.Pos), t.Heading); Trucks(at, h);
            if (t.State == BuilderState.Working) { bool blink = a.Ticks / 6 % 2 == 0; if (blink) lamps.Add(at + new Vector3(0, 2.3f, 0), new("ffae2e"), 1.3f, 2.5f); }
        }
        foreach (var c in a.Cars) { var (at, h) = Between(c, At(c.Pos, 0.02f), c.Heading); cars.Add(ThingBatch.Car(c.Paint), at, new(MathF.Cos(h), MathF.Sin(h)), CarColors[c.Paint % CarColors.Length], 1, true, c.State != CarState.Parked && Night > 0.2f); }
        DrawTrucks(); cars.End(); moving.End();
        if (step) People(a);
        people.Draw(crowd, alpha, camera, dt, a.Ticks);
        // Lit windows and the pump lamp at night
        if (Night > 0.1f) foreach (var t in a.Ground.Things) if (t.Kind is ThingKind.Shed or ThingKind.Hangar or ThingKind.Pump) lamps.Add(At(t.Center + t.Front * (t.Kind == ThingKind.Shed ? 2.4f : t.Kind == ThingKind.Hangar ? 8 : 0), t.Kind == ThingKind.Hangar ? 6.8f : 2.4f), new("ffd9a0"), 1.6f * Night, 1.6f);
        lamps.End();
        if (smooth.Count > 200) smooth.Clear();
    }

    readonly List<Transform3D> trucks = []; MultiMeshInstance3D? truckMesh;
    void Trucks(Vector3 at, float h) => trucks.Add(new(new Basis(Vector3.Up, MathF.Atan2(-MathF.Cos(h), -MathF.Sin(h))), at));
    void DrawTrucks()
    {
        if (truckMesh is null) { truckMesh = new MultiMeshInstance3D { Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = FieldModels.Get("truck"), InstanceCount = FieldTuning.MaxTrucks } }; AddChild(truckMesh); }
        truckMesh.Multimesh.VisibleInstanceCount = trucks.Count; for (int i = 0; i < trucks.Count; i++) truckMesh.Multimesh.SetInstanceTransform(i, trucks[i]); trucks.Clear();
    }

    /// <summary>Dirt thrown up behind a fast plane.</summary>
    void Dust(Vector3 at, float h, float speed)
    {
        var (x, y) = Grounds.CellOf(new(at.X, at.Z)); if (field!.Ground.StripAt(x, y) is not { } s) return;
        int i = Math.Clamp(s.Upright ? y - s.Y : x - s.X, 0, s.Length - 1); if (s.Paved[i] == 1) return;
        for (int k = 0; k < 7; k++)
        {
            float back = 3 + k * 2.6f + (tick * 3 + k * 5) % 7 * 0.35f, wide = 0.6f + k * 0.22f, off = MathF.Sin(k * 2.3f + tick) * wide;
            var p = at + new Vector3(-MathF.Cos(h) * back - MathF.Sin(h) * off, 0.25f + k * 0.11f, -MathF.Sin(h) * back + MathF.Cos(h) * off);
            puffs ??= BoxBatch.Make(this, shadows: false, shader: "puff", flat: true); dust.Add((p, 0.8f + k * 0.42f, 0.34f * (1 - k / 7f) * Mathf.Clamp(speed / 25, 0, 1)));
        }
    }
    BoxBatch? puffs; readonly List<(Vector3 at, float size, float strength)> dust = [];
    public override void _Process(double delta) { if (puffs is null) return; puffs.Begin(); foreach (var (p, s, k) in dust) puffs.Add(p, Vector3.One * s, new Color(0.62f, 0.50f, 0.36f, k)); puffs.End(); dust.Clear(); }

    // ---- People ----

    readonly HashSet<long> seen = [];
    void People(Aerodrome a)
    {
        seen.Clear();
        foreach (var p in a.Parties)
        {
            if (p.State is PartyState.Driving or PartyState.Aboard) continue;
            for (int i = 0; i < p.Size; i++)
            {   // friends follow a step or two behind
                var f = new V2(MathF.Cos(p.Heading), MathF.Sin(p.Heading)); var side = new V2(-f.Y, f.X);
                Person((long)p.Trip * 32 + i, p.Pos - f * (i * 0.75f) + side * (i % 2 == 0 ? 0.35f : -0.5f), FieldTuning.Walk, f, PeopleView.Palette[(p.Trip * 7 + i * 5) % PeopleView.Palette.Length], i == 0 && p.Trip % 2 == 0);
            }
        }
        foreach (var t in a.Trucks)
        {
            if (t.State != BuilderState.Working || a.Jobs.Find(j => j.Id == t.Job) is not { } j) continue;
            float all = V2.Distance(t.Pos, t.Site) / FieldTuning.Walk, k = all < 0.1f ? 1 : Math.Clamp(1 - t.WalkLeft / all, 0, 1);
            if (j.Kind == JobKind.Desk && k >= 1) continue;     // indoors
            for (int i = 0; i < FieldTuning.BuildersPerTruck; i++)
            {   // once there, they move about the site
                float spin = (float)a.Time * 0.11f + i * 2.6f + t.Id; bool big = j.Thing is not null; var work = new V2(MathF.Cos(spin), MathF.Sin(spin * 1.3f)) * (big ? 5.5f : 2.6f); bool walk = k < 1 || MathF.Sin((float)a.Time * 0.5f + i * 2) > 0;
                if (k >= 1 && !walk) work = lastWork.TryGetValue((t.Id, i), out var w) ? w : work; lastWork[(t.Id, i)] = work;
                var from = t.Pos + new V2(1.6f, i * 1.2f - 0.6f); var to = a.SiteOf(j) + work; var at = V2.Lerp(from, to, k);
                long key = -((long)t.Id * 8 + i) - 1; var was = who.TryGetValue(key, out int id) ? new V2(crowd.X[id], crowd.Y[id]) : from; if (V2.Distance(was, at) > 0.35f && who.ContainsKey(key)) at = was + V2.Normalize(at - was) * 0.2f; var d = at - was;
                Person(key, at, walk ? FieldTuning.Walk : 0, d.LengthSquared() > 1e-5f ? V2.Normalize(d) : new(0, -1), new("ff8a1f"), false);
            }
        }
        foreach (var (key, i) in who.ToList()) if (!seen.Contains(key)) { crowd.Remove(i); who.Remove(key); }
    }
    readonly Dictionary<(int, int), V2> lastWork = [];

    void Person(long key, V2 at, float pace, V2 face, Color shirt, bool bag)
    {
        seen.Add(key); if (!who.TryGetValue(key, out int i)) { i = crowd.Add(at, 1); if (i < 0) return; who[key] = i; }
        crowd.PrevX[i] = crowd.X[i]; crowd.PrevY[i] = crowd.Y[i]; crowd.X[i] = at.X; crowd.Y[i] = at.Y; crowd.FaceX[i] = face.X; crowd.FaceY[i] = face.Y; crowd.Pace[i] = pace; looks[i] = (shirt, bag);
    }

    // ---- Previews while building ----

    public void GhostBegin() => ghost.Begin();
    public void GhostEnd() => ghost.End();
    public void GhostBox(V2 center, float w, float h, Color c, float height = 0.12f) => ghost.Add(At(center, 0.1f + height / 2), new(w, height, h), c);
    public void GhostTile(int c, Color k) => GhostBox(Grounds.Mid(c), Cell - 0.3f, Cell - 0.3f, k);
    public void GhostThing(Thing t, bool ok)
    {
        var c = ok ? new Color(0.4f, 0.95f, 0.6f, 0.42f) : new Color(1, 0.35f, 0.3f, 0.45f);
        GhostBox(t.Center, t.W * Cell - 0.3f, t.H * Cell - 0.3f, c); if (t.Kind is ThingKind.Hangar or ThingKind.Shed) GhostBox(t.Center, t.W * Cell - 1.4f, t.H * Cell - 1.4f, c with { A = 0.2f }, 5);
        if (t.Def.Needs.Length > 0) foreach (int f in t.FrontCells()) GhostTile(f, new(1, 0.85f, 0.35f, 0.4f));      // where its open side looks
    }
    /// <summary>A line round something chosen.</summary>
    public void GhostOutline(V2 center, float w, float h)
    {
        var c = new Color(1, 0.85f, 0.35f, 0.9f);
        GhostBox(center - new V2(0, h / 2), w, 0.3f, c); GhostBox(center + new V2(0, h / 2), w, 0.3f, c); GhostBox(center - new V2(w / 2, 0), 0.3f, h, c); GhostBox(center + new V2(w / 2, 0), 0.3f, h, c);
    }
}
