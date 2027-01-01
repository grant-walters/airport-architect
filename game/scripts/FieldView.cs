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
    public PlanView Plan = null!;
    ThingBatch cars = null!, things = null!, sites = null!; Scatter country = null!, grass = null!, wires = null!; PeopleView people = null!;
    readonly Crowd crowd = new(new NavGrid(1, 1), 400);
    readonly Dictionary<long, int> who = []; readonly Dictionary<int, (Color shirt, bool bag)> looks = [];
    readonly Dictionary<int, PlaneView> planes = []; readonly HashSet<int> here = [];
    readonly Dictionary<object, (Vector3 was, Vector3 now, float yaw0, float yaw1)> smooth = [];
    Label3D sign = null!, roadside = null!; long stage = -1;
    int shown = -1; long tick = -1; bool first = true;
    static readonly Color[] CarColors = [new("d8dadb"), new("22262a"), new("8b1e24"), new("35506b"), new("6c7378"), new("f0efe9"), new("4a6b4a"), new("b58a3a")];
    public float Night => day.Night;
    /// <summary>Rain, fog and wind, as the airfield's forecast has them.</summary>
    public Weather Weather => day.Weather;
    /// <summary>Whether the airfield has its lights: edge lamps on runways and taxiways, the beacon and more. Off until night flying is unlocked. "--lights on" shows them.</summary>
    public bool HasLights { get => hasLights; set { if (hasLights != value) { hasLights = value; shown = -1; } } }
    bool hasLights = Main.Args.ContainsKey("lights"); AirfieldLights lights = null!; LightPools pools = null!;

    static Vector3 At(V2 p, float y = 0) => new(p.X, y, p.Y);
    static Vector2 To(V2 p) => new(p.X, p.Y);

    public override void _Ready()
    {
        Plan = new PlanView(); AddChild(Plan);
        paving = new Paving { Inner = 6, Outer = 3 }; AddChild(paving);
        day = new Daylight(); AddChild(day); TownSize = 1; lamps = LightPoints.Make(this); lamps.Mirror(this, paving); lights = AirfieldLights.Make(this, paving); pools = LightPools.Make(this); Weather.Ground(paving); Weather.Lamps.Add(lights.Hanging); day.Mirror.Show(paving.Ground);
         cars = ThingBatch.Make(this); Built = HallView.Make(this); Draft = HallView.Make(this); Rising = HallView.Make(this); things = ThingBatch.Make(this); sites = ThingBatch.Make(this); country = new Scatter(300); AddChild(country); grass = new Scatter(90, 330, false); AddChild(grass); wires = new Scatter(90, 170, false); AddChild(wires);
        people = new PeopleView(400) { HardHat = i => builders.Contains(i), Look = i => looks.TryGetValue(i, out var l) ? (l.shirt, sits.Contains(i), l.bag) : (Colors.White, false, false) }; AddChild(people); people.Under(day.Weather);
        sign = new Label3D { PixelSize = 0.016f, FontSize = 90, OutlineSize = 0, Modulate = new("fff3d0"), Shaded = false, DoubleSided = false }; AddChild(sign);
        roadside = new Label3D { PixelSize = 0.006f, FontSize = 90, OutlineSize = 0, Modulate = new("fff3d0"), Shaded = true, DoubleSided = false }; AddChild(roadside);
        sign.AddChild(new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = new StandardMaterial3D { AlbedoColor = new("35586a") } });
    }

    // ---- The ground, redrawn only when something was built ----

    void Rebuild(Aerodrome a)
    {
        var g = a.Ground; Color chalk = new("efeadb", 0.75f), white = new("e2e2da"), track = new("6e5236", 0.30f), yellow = new("cf9f22");
        paving.Begin(); things.Begin();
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
        foreach (var s in g.Strips) { DrawStrip(s, chalk, white, track); }
        foreach (var t in g.Things) { DrawThing(a, t, chalk); DrawJetThing(a, t, white, yellow); }
        DrawFence(a); DrawLights(a); DrawBeams(a);
        Put("sock", g.Strips.Count > 0 ? At(g.Strips[0].Section(0) + new V2(g.Strips[0].Upright ? -24 : 10, g.Strips[0].Upright ? 10 : -26)) : new(0, 0, -200), new(0, -1));
        things.End(); stage = -1;
        if (first) { paving.Country(Land, RoadZ); DrawCountry(); paving.End(); first = false; } else paving.EndSoon();
        var shed = a.Shed; sign.Text = a.FullName; sign.PixelSize = MathF.Min(0.016f, 10.6f / MathF.Max(1, ThemeDB.FallbackFont.GetStringSize(sign.Text, fontSize: 90).X)); var size = ThemeDB.FallbackFont.GetStringSize(sign.Text, fontSize: 90) * sign.PixelSize;
        // Over the porch, facing the way the shed does.
        sign.Position = At(shed.Center + shed.Front * 4.05f, 3.6f); sign.Rotation = new(0, Yaw(shed.Front) + MathF.PI, 0); var board = sign.GetChild<MeshInstance3D>(0); board.Scale = new(size.X + 0.7f, size.Y * 0.95f, 0.1f); board.Position = new(0, 0, -0.09f);
    }

    /// <summary>Lamps that never move: at doors and farms always, and along runways and taxiways once the airfield has lights.</summary>
    void DrawLights(Aerodrome a)
    {
        var g = a.Ground; lights.Begin(); Color warm = new("ffd9a0");
        foreach (var t in g.Things)
        {
            var side = new V2(-t.Front.Y, t.Front.X); void Glow(float ahead, float across, float up, float pool, float strength, float reach) => lights.Glow(At(t.Center + t.Front * ahead + side * across, up), warm, 1.4f, 1.6f, pool, strength, To(t.Front) * reach);
            if (t.Kind == ThingKind.Shed) Glow(2.1f, 0, 2.5f, 11, 5, 3.5f); if (t.Kind == ThingKind.Hangar) Glow(9.25f, 0, 5.75f, 15, 4, 4); if (t.Kind == ThingKind.Pump) Glow(-0.3f, 6.2f, 2.6f, 10, 5, 0);
        }
        var rng = new Random(6);
        for (int i = 0; i < 130; i++)
        {   // farms and villages far away, more of them near the horizon
            float turn = rng.NextSingle() * MathF.Tau, far = 750 + rng.NextSingle() * 1500, x = 150 + MathF.Cos(turn) * far, z = -80 + MathF.Sin(turn) * far * 0.8f; int many = rng.Next(4) == 0 ? 6 : 1;
            for (int k = 0; k < many; k++) lights.Glow(new(x + rng.NextSingle() * 70 * (many > 1 ? 1 : 0), 3, z + rng.NextSingle() * 50 * (many > 1 ? 1 : 0)), rng.Next(5) == 0 ? new("dfe8ff") : warm, 1.5f, 0.8f + rng.NextSingle() * 0.7f);
        }
        int lane = Enumerable.Range(0, Grounds.W).FirstOrDefault(x => g[Grounds.At(x, Grounds.PublicRoad - 1)] == Cover.Road, -1); float gate = Grounds.X0 + (lane + 0.5f) * Cell;
        if (lane >= 0) lights.Street(new(gate + 6.5f, RoadZ + 5.2f), new(0, -1));
        if (HasLights || g.Strips.Exists(s => s.Lit))
        {
            if (lane >= 0) lights.Beacon(new(gate + 27, RoadZ + 14));
            foreach (var s in g.Strips)
            {
                if (!s.Lit && !HasLights) continue; bool paved = s.AllPaved; float half = s.Wide * Cell / 2 + 1.4f;
                lights.Runway(To(s.Start), To(s.Along), s.Length * Cell, half, 27, paved, paved ? 4 : 0, (at, side) => { int i = Math.Clamp((int)(at / Cell), 0, s.Length - 1); return Joins(s, i, side) || i > 0 && Joins(s, i - 1, side); },
                    p => { var (x, y) = Grounds.CellOf(new(p.X, p.Y)); return Grounds.In(x, y) && y < Grounds.PublicRoad && Bare(x, y); });
            }
            for (int c = 0; c < Grounds.Cells; c++)
            {   // blue along the grass side of every second tile
                int x = c % Grounds.W, y = c / Grounds.W; if (!g.Taxiable(c) || g.StripAt(x, y) is not null || g.ThingAt(x, y) is not null) continue;
                for (int r = 0; r < 4; r++)
                {
                    var d = Grounds.Dir(r); int nx = x + (int)d.X, ny = y + (int)d.Y; if (((d.X != 0 ? y : x) & 1) == 1 && Grass(x + (int)d.Y, y + (int)d.X, d) && Grass(x - (int)d.Y, y - (int)d.X, d)) continue;
                    if (Bare(nx, ny)) lights.TaxiEdge(To(Grounds.Mid(c) + d * (Cell / 2 + 0.5f)));
                }
            }
        }
        lights.End();
        bool Bare(int x, int y) => !Grounds.In(x, y) || g[Grounds.At(x, y)] == Cover.Grass && g.StripAt(x, y) is null && g.ThingAt(x, y) is null;
        bool Grass(int x, int y, V2 d) => Grounds.In(x, y) && g.Taxiable(Grounds.At(x, y)) && Bare(x + (int)d.X, y + (int)d.Y);      // the neighbour has a lamp of its own on this side
        bool Joins(Strip s, int i, int side) { var m = Grounds.CellOf(s.Section(i) + new V2(-s.Along.Y, s.Along.X) * (side * (s.Wide + 1) * Cell / 2)); return Grounds.In(m.Item1, m.Item2) && g.Taxiable(Grounds.At(m.Item1, m.Item2)); }
    }

    Node3D? masts;
    /// <summary>The landing beam beside a runway: a striped mast with its aerials and a small cabin, built from plain boxes.</summary>
    void DrawBeams(Aerodrome a)
    {
        masts?.QueueFree(); AddChild(masts = new Node3D());
        foreach (var s in a.Ground.Strips) if (s.Beam)
        {
            var at = new Node3D { Position = At(a.BeamSpot(s)), Rotation = new(0, Yaw(s.Along), 0) }; masts.AddChild(at);
            void Box(float x, float y, float z, float w, float h, float d, string c) => at.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(w, h, d) }, Position = new(x, y + h / 2, z), MaterialOverride = new StandardMaterial3D { AlbedoColor = new(c), Roughness = 0.8f } });
            for (int i = 0; i < 6; i++) Box(0, i * 1.6f, 0, 0.3f, 1.6f, 0.3f, i % 2 == 0 ? "d8622a" : "eceae2"); foreach (float y in new[] { 3.2f, 6, 8.8f }) Box(0, y, 0.35f, 2.4f, 0.5f, 0.25f, "eceae2"); Box(2.2f, 0, -0.6f, 2, 2.1f, 2.4f, "e4e1d6"); Box(2.2f, 2.1f, -0.6f, 2.3f, 0.15f, 2.7f, "d8622a");
        }
    }

    bool forecast;
    /// <summary>Makes the sky follow the forecast. It draws in and clears up over some minutes. "--weather" keeps whatever it names instead.</summary>
    void Sky(Aerodrome a)
    {
        if (Main.Args.ContainsKey("weather")) return; var c = new Conditions();
        if (a.Forecast(a.Day) is { } s)
        {
            var full = s.Kind switch { SkyKind.Fog => Conditions.Named["fog"], SkyKind.Rain => Conditions.Named["rain"], SkyKind.Storm => Conditions.Named["storm"], _ => Conditions.Named["gale"] with { Wind = s.Knots * 0.514f } };
            float k = (float)Math.Clamp(Math.Min((a.Now - s.From + 15) / 20, (s.To + 5 - a.Now) / 15), 0, 1); c = new(full.Rain * k, full.Fog * k, full.Cloud * k, Mathf.Lerp(c.Wind, full.Wind, k), k > 0 ? full.From : c.From);
        }
        if (forecast) Weather.Target = c; else Weather.Jump(c); forecast = true;
        if (!Main.Args.ContainsKey("lightning")) Weather.Lightning.Amount = a.Lightning ? 1 : 0;
    }

    static float Yaw(V2 face) => MathF.Atan2(-face.X, -face.Y);
    void Put(string model, Vector3 at, V2 face) => things.Add(model, at, To(face));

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

    /// <summary>Building sites. Redrawn when one moves on to its next stage, which is far more often than the ground changes.</summary>
    void DrawSites(Aerodrome a)
    {
        long now = shown; foreach (var j in a.Jobs) now = now * 31 + j.Id * 7 + Stage(j) + j.Done * 5;
        if (now == stage && mownWith == Plans) return; stage = now; mownWith = Plans;
        sites.Begin(); foreach (var j in a.Jobs) DrawSite(a, j); sites.End();
        long cut = shown; if (Plans is { Empty: false }) foreach (int c in a.Planned(Plans).Cells()) cut = cut * 31 + c; foreach (var j in a.Jobs) if (Covered(j)) cut = cut * 31 + j.Id;
        if (cut != mownFor) { mownFor = cut; DrawGrass(a); }
    }
    long mownFor = -1; Hall? mownWith;
    static bool Covered(Work j) => j.Started && j.Thing is not null && (j.Kind is JobKind.Build or JobKind.Move);
    static int Stage(Work j) => !j.Started ? 0 : j.Progress < 0.3f ? 1 : j.Progress < 0.65f ? 2 : 3;

    /// <summary>Pegs where something is planned. Once builders start there is a fence, and the frame goes up as the work goes on.</summary>
    void DrawSite(Aerodrome a, Work j)
    {
        void Peg(V2 p, float turn = 0) => sites.Add("stake", At(p), new(MathF.Sin(p.X + turn), MathF.Cos(p.Y + turn)));
        if (j.Thing is { } t && j.Kind is JobKind.Build or JobKind.Move or JobKind.Remove)
        {
            var f = t.Hall is null ? t.Front : new(0, -1); var r = new V2(-f.Y, f.X); float wide = t.Hall is { } hall ? hall.W / 2f + 2 : t.Def.W * Cell / 2 - 0.35f, deep = t.Hall is { } deeper ? deeper.H / 2f + 2 : t.Def.H * Cell / 2 - 0.35f; var c = t.Center; int at = Stage(j);
            if (at == 0) { foreach (float x in new[] { -wide, wide }) foreach (float z in new[] { -deep, deep }) Peg(c + r * x + f * z); return; }
            int across = Math.Max(1, (int)(wide / 2.2f)), down = Math.Max(1, (int)(deep / 2.2f)); float w = wide * 2 / across, d = deep * 2 / down;
            for (int i = 0; i < across; i++) { float x = -wide + (i + 0.5f) * w; sites.Add("barrier", At(c + r * x - f * deep), To(f)); if (across < 3 ? i == 0 : i == 0 || i == across - 1) sites.Add("barrier", At(c + r * x + f * deep), To(f)); }      // open at the front, where the builders walk in
            for (int i = 0; i < down; i++) { float z = -deep + (i + 0.5f) * d; foreach (float s in new[] { -wide, wide }) sites.Add("barrier", At(c + r * s + f * z), To(r)); }
            if (j.Kind == JobKind.Remove || t.Hall is not null) return;
            if (t.Kind == ThingKind.Hangar) { sites.Add("frame" + at, At(c), To(f)); return; }
            bool small = t.Def.W * t.Def.H == 1; sites.Add("supplies", At(c + (small ? r * -0.3f - f * 1.8f : r * 3.4f - f * 5.2f)), To(f)); if (!small) sites.Add("rubble", At(c - r * 4 + f * 2.5f), To(f));
        }
        else foreach (int c in j.Tiles.Skip(j.Done)) { var m = Grounds.Mid(c); Peg(m + new V2(-4.1f, -4.1f)); Peg(m + new V2(4.1f, 4.1f)); }
        if (j.After is { } s2 && j.Kind is JobKind.NewStrip or JobKind.Extend)
            for (int i = 0; i < s2.Length; i++)
            {
                var (x, y) = Grounds.CellOf(s2.Section(i)); if (a.Ground.Strips.Exists(o => o.Id == s2.Id && o.Covers(x, y))) continue;
                var side = new V2(-s2.Along.Y, s2.Along.X) * (s2.Wide * Cell / 2); Peg(s2.Section(i) + side); Peg(s2.Section(i) - side);
            }
    }

    // ---- The land around it ----

    static readonly float RoadZ = Grounds.Mid(Grounds.At(0, Grounds.PublicRoad)).Y;
    /// <summary>What belongs to the airfield: everything up to the public road.</summary>
    static readonly Rect2 Land = new(Grounds.X0, Grounds.Y0, Grounds.W * Cell, Grounds.PublicRoad * Cell);

    /// <summary>A fence around the land, open where a lane reaches the road. The first lane gets a sign.</summary>
    void DrawFence(Aerodrome a)
    {
        var g = a.Ground; float south = Land.End.Y - 0.4f; int lane = -1;
        for (int x = 0; x < Grounds.W; x++)
        {
            float at = Grounds.X0 + (x + 0.5f) * Cell; things.Add("fence", new(at, 0, Land.Position.Y), new(0, -1));
            if (g[Grounds.At(x, Grounds.PublicRoad - 1)] == Cover.Road) { if (lane < 0) lane = x; } else things.Add("fence", new(at, 0, south), new(0, 1));
        }
        for (int y = 0; y < Grounds.PublicRoad; y++) { float at = Grounds.Y0 + (y + 0.5f) * Cell; things.Add("fence", new(Land.Position.X, 0, at), new(-1, 0)); things.Add("fence", new(Land.End.X, 0, at), new(1, 0)); }
        roadside.Visible = lane >= 0; if (lane < 0) return;
        float sign = Grounds.X0 + (lane + 0.5f) * Cell - 8.2f; things.Add("welcome", new(sign, 0, south + 0.55f), new(0, 1));
        roadside.Text = a.FullName; roadside.PixelSize = MathF.Min(0.006f, 3.3f / MathF.Max(1, ThemeDB.FallbackFont.GetStringSize(a.FullName, fontSize: 90).X)); roadside.Position = new(sign, 1.75f, south + 0.62f);
    }

    /// <summary>Tufts and flowers wherever nothing was built. Short grass beside runways and taxiways.</summary>
    void DrawGrass(Aerodrome a)
    {
        var g = a.Ground;
        var taken = new bool[Grounds.Cells];
        for (int c = 0; c < Grounds.Cells; c++) if (g[c] != Cover.Grass) taken[c] = true;
        foreach (var t in g.Things) foreach (int c in t.Cells()) taken[c] = true;
        foreach (var j in a.Jobs) if (Covered(j)) foreach (int c in j.Thing!.Cells()) taken[c] = true;
        if (Plans is { Empty: false }) foreach (int c in a.Planned(Plans).Cells()) if (c >= 0 && c < taken.Length) taken[c] = true;
        foreach (var s in g.Strips) for (int i = 0; i < s.Length; i++) foreach (int c in s.SectionCells(i)) taken[c] = true;
        bool Near(int x, int y) { for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (Grounds.In(x + dx, y + dy) && taken[Grounds.At(x + dx, y + dy)]) return true; return false; }
        Color[] petals = [new("f4f1e6"), new("f0cf4a"), new("f4f1e6"), new("c98bc0"), new("e2674a")];
        grass.Begin();
        for (int y = 0; y < Grounds.PublicRoad; y++) for (int x = 0; x < Grounds.W; x++)
        {
            int c = Grounds.At(x, y); if (taken[c]) continue;
            var rng = new Random(c * 7919 + 3); bool mown = Near(x, y); var o = Grounds.Corner(x, y);     // always the same for a tile, so nothing jumps when you build
            float lush = 0.5f + 0.5f * MathF.Sin(x * 0.43f + MathF.Sin(y * 0.61f) * 2) * MathF.Cos(y * 0.37f + x * 0.11f);
            int n = mown ? rng.Next(2) : 2 + (int)(lush * 5);
            for (int i = 0; i < n; i++) grass.Add("tuft", o.X + rng.NextSingle() * Cell, o.Y + rng.NextSingle() * Cell, rng.NextSingle() * 6, mown ? 0.6f : 0.8f + rng.NextSingle() * 0.7f, new Color("ffffff").Lerp(new("c9d6a0"), rng.NextSingle()));
            if (lush > 0.72f && rng.Next(3) > 0) { var p = petals[(x / 6 + y / 5) % petals.Length]; for (int i = 0; i < 3; i++) grass.Add("flowers", o.X + rng.NextSingle() * Cell, o.Y + rng.NextSingle() * Cell, rng.NextSingle() * 6, 1, p); }
        }
        grass.End();
    }

    /// <summary>Every tree and bush, for the sounds that come from them.</summary>
    public readonly List<Vector2> Trees = [];
    readonly List<(Vector3 at, float strength)> homes = [];
    /// <summary>Farms, hedges, woods and power poles beyond the fence. Drawn once.</summary>
    void DrawCountry()
    {
        var rng = new Random(11); country.Begin(); wires.Begin(); float F() => rng.NextSingle();
        string[] kinds = ["tree1", "tree1", "tree1", "tree2", "tree3"];
        void Tree(float x, float z, string? kind = null, float size = 1) { if (MathF.Abs(z - RoadZ) < 9 || Land.Grow(5).HasPoint(new(x, z)) || homes.Exists(h => new Vector2(h.at.X - x, h.at.Z - z).Length() < 13)) return; Trees.Add(new(x, z)); country.Add(kind ?? kinds[rng.Next(5)], x, z, F() * 6.3f, size * (0.75f + F() * 0.5f), new Color("ffffff").Lerp(new("ffe3a8"), F() * F()).Darkened(F() * 0.2f), 0.85f + F() * 0.35f); }
        void Bush(float x, float z) => Tree(x, z, "bush", 1.3f);
        void Wood(float x, float z, float w, float d, int n, string? kind = null) { for (int i = 0; i < n; i++) { float a = F() * Mathf.Tau, r = MathF.Sqrt(F()); Tree(x + MathF.Cos(a) * r * w, z + MathF.Sin(a) * r * d, F() < 0.7f ? kind : null); } }
        Color[] walls = [new("e9e3d2"), new("b9c7c9"), new("d8c39a"), new("c9d1bd"), new("efece4"), new("b98f77")];
        // Homes along the road, each with a drive, a hedge and a few trees
        for (int i = 0; i < 11; i++)
        {
            float x = -470 + i * 118 + F() * 34, z = RoadZ + 27 + F() * 9; if (MathF.Abs(x - 32) < 24) x += 40;
            homes.Add((new(x, 0, z), 1)); country.Add(i % 3 == 1 ? "house2" : "house1", x, z, (F() - 0.5f) * 0.12f, 1, walls[i % walls.Length]);
            for (int k = 0; k < 7; k++) { float s = k < 4 ? -1 : 1; Tree(x + s * (15 + F() * 12), z - 6 + F() * 26); }
            for (int k = 0; k < 9; k++) Bush(x - 17 + k * 4.2f, z + 21 + F()); for (int k = 0; k < 5; k++) { Bush(x - 18, z + k * 4.2f); Bush(x + 20, z + k * 4.2f); }
        }
        foreach (var (x, z, yaw) in new[] { (-300f, 172f, 0.3f), (255f, 178f, -0.2f), (640f, 168f, 1.2f), (-120f, -330f, 0.1f), (560f, -345f, 0.5f) }) { homes.Add((new(x, 0, z), 0)); homes.Add((new(x + 12, 0, z), 0)); country.Add("barn", x, z, yaw, 1); }
        // Hedges along the edges of the fields that the ground shader draws, thinner far away
        for (float x = Land.End.X - 190 * 11; x < Land.End.X + 190 * 5; x += 190) for (float z = -1000; z < 900; z += 7) { float far = MathF.Max(MathF.Abs(x - 150) - 600, MathF.Abs(z + 80) - 260); if (F() * 500 < far - 60 || F() < 0.35f) continue; if (z > RoadZ - 10 && z < RoadZ + 62) continue; if (F() < 0.3f) Tree(x + F() * 3, z); else Bush(x + F() * 3, z); }
        for (float z = Land.Position.Y - 130 * 6; z < Land.Position.Y + 130 * 8; z += 130) for (float x = -1300; x < 1700; x += 7) { float far = MathF.Max(MathF.Abs(x - 150) - 600, MathF.Abs(z + 80) - 260); if (F() * 500 < far - 60 || F() < 0.35f) continue; if (z > RoadZ - 30 && z < RoadZ + 62) continue; if (F() < 0.28f) Tree(x, z + F() * 3); else Bush(x, z + F() * 3); }
        // Woods, always with their feet outside the fence
        foreach (var (x, z, w, d, n, k) in new[] { (-330f, -285f, 95f, 30f, 95, "tree1"), (20f, -276f, 60f, 20f, 45, "tree3"), (330f, -290f, 120f, 34f, 120, "tree1"), (690f, -280f, 60f, 26f, 45, "tree2"), (-500f, -60f, 38f, 120f, 90, "tree3"), (805f, -90f, 38f, 100f, 80, "tree1"), (70f, 200f, 85f, 38f, 85, "tree1"), (450f, 215f, 70f, 40f, 70, "tree3"), (-600f, -420f, 160f, 80f, 150, "tree3"), (300f, -560f, 260f, 80f, 200, "tree1"), (1050f, -250f, 140f, 120f, 150, "tree1"), (900f, 300f, 160f, 90f, 130, "tree1"), (-350f, 380f, 200f, 70f, 150, "tree1"), (-850f, 60f, 120f, 160f, 120, "tree1") }) Wood(x, z, w, d, n, k);
        for (int i = 0; i < 46; i++) { float x = -430 + i * 26 + F() * 14, z = RoadZ + 80 + F() * 34; if (!homes.Exists(h => new Vector2(h.at.X - x, h.at.Z - z).Length() < 20)) country.Add("bale", x, z, F() * 6, 1.15f); }
        for (float x = -980; x < 1300; x += 45) { country.Add("pole", x, RoadZ + 6.2f, 0, 1); wires.Add("wires", x, RoadZ + 6.2f, 0, 1); }
        country.End(); wires.End();
    }

    // ---- Everything that moves, every frame ----

    public void Draw(Aerodrome a, float alpha, float dt, Vector3 camera, int selected)
    {
        field = a; if (shown != a.GroundVersion) { shown = a.GroundVersion; Rebuild(a); Shelter(a); }
        DrawSites(a);
        TownSize = a.Stage; day.SetTime(a.Minute); Sky(a); Weather.Still = dt <= 0; bool step = tick != a.Ticks; tick = a.Ticks;
        lamps.Begin(); cars.Begin(); pools.Begin();
        (Vector3 at, float yaw) Between(object key, Vector3 p, float heading)
        {
            if (!smooth.TryGetValue(key, out var s) || s.now.DistanceSquaredTo(p) > 900) s = (p, p, heading, heading);
            if (step) s = (s.now, p, s.yaw1, heading); smooth[key] = s;
            return (s.was.Lerp(s.now, alpha), Mathf.LerpAngle(s.yaw0, s.yaw1, alpha));
        }
        // Planes
        here.Clear(); foreach (var c in a.Crafts) if (c.State is not (CraftState.Away or CraftState.Circling)) here.Add(c.Id);
        if (planes.Count > 0) foreach (var (id, n) in planes) if (!here.Contains(id)) { n.QueueFree(); planes.Remove(id); }
        foreach (var c in a.Crafts)
        {
            if (c.State is CraftState.Away or CraftState.Circling) continue;
            if (!planes.TryGetValue(c.Id, out var node)) { planes[c.Id] = node = new PlaneView(c.Type.Type.Shape, Liveries.For("local-pilots", c.Paint)); AddChild(node); smooth.Remove(c); }
            var (at, h) = Between(c, At(c.Pos, c.Height), c.Heading);
            float pitch = c.State == CraftState.TakingOff && c.Speed > c.Type.Speed - 3 ? Mathf.Min(0.2f, (c.Speed - c.Type.Speed + 3) * 0.02f) : c.Height > 0 ? 0.045f : 0;
            node.Place(at, new Quaternion(Vector3.Up, MathF.Atan2(-MathF.Cos(h), -MathF.Sin(h))) * new Quaternion(Vector3.Right, pitch));
            node.Running = c.Moves || c.State is CraftState.Circuit or CraftState.Touching; node.Moving = c.Speed > 0.3f; node.Strobes = c.State is CraftState.Landing or CraftState.TakingOff or CraftState.Circuit or CraftState.Touching; node.Animate(dt, Night); node.AddLamps(lamps);
            if ((c.Moves || c.State == CraftState.Touching) && c.Height <= 0 && c.Speed > 9) Dust(at, h, c.Speed);
        }
        // Trucks and cars, which stop for people and planes on the move
        UnderWay.Clear(); driving.Clear(); foreach (var t in drivers.Values) driving.Add(t.Driver);
        crossers.Clear(); foreach (var p in a.Parties) if (p.State is not (PartyState.Driving or PartyState.Aboard or PartyState.Lounge)) crossers.Add(new(p.Pos, 0.9f, 8));
        foreach (var c in a.Crafts) if (c.State == CraftState.Taxiing) { var f = new V2(MathF.Cos(c.Heading), MathF.Sin(c.Heading)); for (float d = -4; d < 9; d += 3) crossers.Add(new(c.Pos + f * d, 2.5f, 25)); }
        giveWay.Decide(dt, driving, crossers);
        foreach (var t in a.Trucks)
        {
            var (at, face) = Drive(t, VehicleShape.Pickup, t.Pos, t.Heading, t.Path, t.Leg, alpha, dt); cars.Add("truck", at, face, null, 1, true, t.State != BuilderState.Idle); if (t.State != BuilderState.Idle) { Beams(at, face, 2.6f); Weather.Spray(at, face, drivers[t].Driver.Speed); }
            if (t.State == BuilderState.Working) { bool blink = a.Ticks / 6 % 2 == 0; if (blink) lamps.Add(at + new Vector3(0, 2.3f, 0), new("ffae2e"), 1.3f, 2.5f); }
        }
        foreach (var c in a.Cars) { var (at, face) = Drive(c, VehicleShape.Car, c.Pos, c.Heading, c.Path, c.Leg, alpha, dt); cars.Add(ThingBatch.Car(c.Paint), at, face, CarColors[c.Paint % CarColors.Length], 1, true, c.State != CarState.Parked && Night > 0.2f); if (c.State != CarState.Parked) { Beams(at, face, 2.2f); Weather.Spray(at, face, drivers[c].Driver.Speed, 1.8f); } }
        DrawJets(a, alpha, dt, camera, selected, Between); cars.End();
        if (drivers.Count > a.Trucks.Count + a.Cars.Count + a.FuelTrucks.Count + a.Rides.Count) foreach (var gone in drivers.Keys.Where(k => k switch { Truck t => !a.Trucks.Contains(t), FuelTruck t => !a.FuelTrucks.Contains(t), Ride r => !a.Rides.Contains(r), _ => !a.Cars.Contains((Car)k) }).ToList()) drivers.Remove(gone);
        if (step) People(a);
        people.Draw(crowd, alpha, camera, dt, a.Ticks);
        if (Night > 0.1f) foreach (var (at, k) in homes) if (k > 0) lamps.Add(at + new Vector3(1.2f, 2.6f, -4.6f), new("ffcf8a"), 1.4f * Night, 2);
        lamps.End(); pools.End();
        if (smooth.Count > 200 + a.Crafts.Count * 2) smooth.Clear();
    }

    sealed class FieldTrip { public required Driver Driver; public V2[] Path = []; public float Length, Was, Left; public long Tick = -1; public int Id = ++named; static int named; public V2? At; public float Pace; }
    /// <summary>A truck or car that is under way in the picture, how fast it goes, and whether it only waits with its engine running.</summary>
    public readonly record struct Rolling(int Id, bool Car, bool Tanker, V2 At, float Speed);
    /// <summary>All of them in this picture. The sound follows these, because the simulation only knows straight lines and even speeds.</summary>
    public readonly List<Rolling> UnderWay = [];
    readonly Dictionary<object, FieldTrip> drivers = []; readonly List<Driver> driving = []; readonly List<Crosser> crossers = []; readonly RightOfWay giveWay = new();
    /// <summary>Trucks and cars steer round corners and back out of their places. The simulation only knows straight lines.</summary>
    (Vector3 at, Vector2 face) Drive(object who, VehicleShape shape, V2 pos, float heading, V2[] path, int leg, float alpha, float dt)
    {
        var look = new V2(MathF.Cos(heading), MathF.Sin(heading));
        if (!drivers.TryGetValue(who, out var t)) { drivers[who] = t = new FieldTrip { Driver = new(shape) }; t.Driver.Put(pos, leg < path.Length && V2.Distance(pos, path[leg]) > 0.1f && leg == 0 && who is Car { State: CarState.Coming } or Ride { State: RideState.Coming } ? V2.Normalize(path[leg] - pos) : look); }
        float left = 0; var p = pos; for (int i = leg; i < path.Length; i++) { left += V2.Distance(p, path[i]); p = path[i]; }
        if (path != t.Path && left > 0.1f)
        {
            bool busy = t.Driver.Left > 1; var way = new List<V2> { busy ? pos : t.Driver.Middle }; way.AddRange(path.Skip(leg).SkipLast(1)); var end = path[^1] - (path.Length - leg > 1 ? path[^2] : way[0]); var g = field!.Ground;
            var solid = g.Things.Where(x => x.Kind is ThingKind.Hangar or ThingKind.Shed or ThingKind.Pump or ThingKind.JetHangar or ThingKind.Terminal).ToArray();      // a copy, for the planning on another core
            bool Free(V2 q) { var (x, y) = Grounds.CellOf(q); foreach (var o in solid) if (o.Covers(x, y)) return false; return true; }
            var space = new DriveSpace { Open = Free };
            if (who is Car)
            {   // cars stay on the gravel, clear of the other parked cars; builder trucks may cross the grass
                var lots = g.Things.Where(x => x.Kind == ThingKind.CarPark).ToArray(); V2[] line = [.. way, path[^1]];
                bool Gravel(V2 q)
                {
                    var (x, y) = Grounds.CellOf(q); foreach (var o in lots) if (o.Covers(x, y)) return true;
                    for (int i = 1; i < line.Length; i++) { var d = line[i] - line[i - 1]; float k = Math.Clamp(V2.Dot(q - line[i - 1], d) / MathF.Max(d.LengthSquared(), 1e-4f), 0, 1); if (V2.Distance(q, line[i - 1] + d * k) < 3) return true; }
                    return false;
                }
                space.Open = q => Free(q) && Gravel(q);
                foreach (var c in field.Cars) if (c != who && c.State == CarState.Parked) { var f = new V2(MathF.Cos(c.Heading), MathF.Sin(c.Heading)); for (float d = -1.4f; d < 1.5f; d += 1.4f) space.Posts.Add((c.Pos + f * d, 0.95f)); }
            }
            t.Driver.Go(way, path[^1], [end.Length() > 0.1f ? V2.Normalize(end) : look], space, cut: busy, aside: true); t.Path = path; t.Length = t.Was = t.Left = left;
        }
        if (t.Tick != tick) { t.Was = t.Left; t.Left = left; t.Tick = tick; }
        t.Driver.Advance(dt, t.Length <= 0 ? 1 : 1 - (t.Was + (t.Left - t.Was) * alpha) / t.Length);
        var m = t.Driver.Middle; if (dt > 0) { t.Pace += (MathF.Min(V2.Distance(m, t.At ?? m) / dt, 20) - t.Pace) * (1 - MathF.Exp(-dt / 0.25f)); t.At = m; }      // how far it really moved. The driver itself keeps its last speed after it stops
        if (t.Pace > 0.15f || t.Driver.Left > 0.5f) UnderWay.Add(new(t.Id, shape == VehicleShape.Car, shape == VehicleShape.FuelTruck, m, t.Pace));
        return (At(m, 0.02f), To(t.Driver.Now.Face));
    }

    void Beams(Vector3 at, Vector2 face, float front) { if (Night > 0.05f) pools.Fan(new Vector2(at.X, at.Z) + face.Normalized() * front, face.Normalized(), 17, 11, new("fff0d2"), 5); }

    /// <summary>Dirt thrown up behind a fast plane.</summary>
    void Dust(Vector3 at, float h, float speed)
    {
        var (x, y) = Grounds.CellOf(new(at.X, at.Z)); if (field!.Ground.StripAt(x, y) is not { } s) return;
        int i = Math.Clamp(s.Upright ? y - s.Y : x - s.X, 0, s.Length - 1); bool wet = Weather.Wet > 0.4f; if (s.Paved[i] == 1 && !wet) return; soaked = wet;
        for (int k = 0; k < 7; k++)
        {
            float back = 3 + k * 2.6f + (tick * 3 + k * 5) % 7 * 0.35f, wide = 0.6f + k * 0.22f, off = MathF.Sin(k * 2.3f + tick) * wide;
            var p = at + new Vector3(-MathF.Cos(h) * back - MathF.Sin(h) * off, 0.25f + k * 0.11f, -MathF.Sin(h) * back + MathF.Cos(h) * off);
            puffs ??= BoxBatch.Make(this, shadows: false, shader: "puff", flat: true); dust.Add((p, 0.8f + k * 0.42f, 0.34f * (1 - k / 7f) * Mathf.Clamp(speed / 25, 0, 1)));
        }
    }
    /// <summary>How big the town on the horizon is, 0 to 6. See <see cref="Horizon.TownSize"/>.</summary>
    public int TownSize { set => day.Horizon!.TownSize = value; }
    bool soaked;      // spray instead of dust
    BoxBatch? puffs; readonly List<(Vector3 at, float size, float strength)> dust = [];
    public override void _Process(double delta) { if (puffs is null) return; puffs.Begin(); foreach (var (p, s, k) in dust) puffs.Add(p, Vector3.One * s, soaked ? new Color(0.78f, 0.82f, 0.85f, k) : new Color(0.62f, 0.50f, 0.36f, k)); puffs.End(); dust.Clear(); }

    // ---- People ----

    readonly HashSet<long> seen = [];
    void People(Aerodrome a)
    {
        seen.Clear();
        foreach (var p in a.Parties)
        {
            if (p.State is PartyState.Driving or PartyState.Aboard || p.Cart) continue; if (p.State == PartyState.Lounge) { for (int i = 0; i < p.Size; i++) Lounger(a, p, i); continue; }
            for (int i = 0; i < p.Size; i++)
            {   // friends follow a step or two behind
                var f = new V2(MathF.Cos(p.Heading), MathF.Sin(p.Heading)); var side = new V2(-f.Y, f.X);
                long key = (long)p.Trip * 32 + i; var at = p.Pos - f * (i * 0.75f) + side * (i % 2 == 0 ? 0.35f : -0.5f);
                if (who.TryGetValue(key, out int id) && new V2(crowd.X[id], crowd.Y[id]) is var was && V2.Distance(was, at) is > 0.4f and < 14) at = was + V2.Normalize(at - was) * 0.3f;      // catching up, after getting out of a chair
                Person(key, at, FieldTuning.Walk, f, PeopleView.Palette[(p.Trip * 7 + i * 5) % PeopleView.Palette.Length], i == 0 && p.Trip % 2 == 0);
            }
        }
        SeatsLeft(a);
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
    readonly Dictionary<(int, int), V2> lastWork = []; readonly HashSet<int> builders = [];

    void Person(long key, V2 at, float pace, V2 face, Color shirt, bool bag)
    {
        seen.Add(key); if (!who.TryGetValue(key, out int i)) { i = crowd.Add(at, 1); if (i < 0) return; who[key] = i; } if (key < 0) builders.Add(i); else builders.Remove(i);
        crowd.PrevX[i] = crowd.X[i]; crowd.PrevY[i] = crowd.Y[i]; crowd.X[i] = at.X; crowd.Y[i] = at.Y; crowd.FaceX[i] = face.X; crowd.FaceY[i] = face.Y; crowd.Pace[i] = pace; looks[i] = (shirt, bag);
    }
}
