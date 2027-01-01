using System;
using System.Collections.Generic;
using AirportSim;
using Godot;
using Plane = AirportSim.Plane;

namespace AirportGame;

public enum Overlay { None, Zones, Crowding, Cleanliness, Signs }

/// <summary>Draws the airport: ground, building, planes, vehicles, bags and light.</summary>
public partial class WorldView : Node3D
{
    const int W = Layout.W, H = Layout.H;
    BoxBatch floors = null!, solid = null!, glow = null!, glass = null!, moving = null!, movingGlow = null!, ghost = null!, field = null!, fieldGlow = null!, puffs = null!, flames = null!;
    readonly Dictionary<Plane, PlaneView> planes = [];
    Daylight day = null!; ApronLights apron = null!; LightPoints lamps = null!;
    Paving paving = null!;
    ThingBatch parked = null!, furniture = null!, traffic = null!;
    readonly Dictionary<Kind, BoxModel> models = [];
    MeshInstance3D overlay = null!;
    readonly Image overlayImage = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
    ImageTexture overlayTexture = null!;
    public Overlay Mode;
    public bool LowWalls;
    readonly List<OmniLight3D> indoor = [];
    public float Night => day.Night;

    public override void _Ready()
    {
        foreach (var k in Enum.GetValues<Kind>()) models[k] = Models.For(k);
        field = BoxBatch.Make(this, shadows: false); fieldGlow = BoxBatch.Make(this, glow: true);
        solid = BoxBatch.Make(this); glow = BoxBatch.Make(this, glow: true); glass = BoxBatch.Make(this, glass: true, shader: "glass"); floors = BoxBatch.Make(this, shadows: false, shader: "floor");
        moving = BoxBatch.Make(this); movingGlow = BoxBatch.Make(this, glow: true); ghost = BoxBatch.Make(this, glow: true); puffs = BoxBatch.Make(this, shadows: false, shader: "puff", flat: true); flames = BoxBatch.Make(this, shadows: false, shader: "flame", flat: true);
        outside = ThingBatch.Make(this); parked = ThingBatch.Make(this); furniture = ThingBatch.Make(this); traffic = ThingBatch.Make(this);
        paving = new Paving(); AddChild(paving); lights = AirfieldLights.Make(this, paving); pools = LightPools.Make(this);
        BuildLight();
        overlayTexture = ImageTexture.CreateFromImage(overlayImage);
        overlay = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(W, H) }, Position = new(W / 2f, 0.09f, H / 2f), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { AlbedoTexture = overlayTexture, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear },
        };
        AddChild(overlay);
    }

    static readonly Color[] CarColors = [new("d8dadb"), new("22262a"), new("8b1e24"), new("35506b"), new("6c7378"), new("f0efe9")];

    void BuildLight()
    {
        day = new Daylight(); AddChild(day); var land = new Rect2(-440, -240, 1200, 380); paving.Country(land, 66); day.Horizon!.Farmland(land); AddChild(grove); TownSize = 3;
        lamps = LightPoints.Make(this); lamps.Mirror(this, paving); Weather.Ground(paving); Weather.Lamps.Add(lights.Hanging); day.Mirror.Show(paving.Ground); day.Mirror.Show((ShaderMaterial)floors.Multimesh.Mesh.SurfaceGetMaterial(0));
        apron = new ApronLights(); AddChild(apron);
        for (int x = 0; x < 8; x++)
            for (int z = 0; z < 4; z++)
            {
                var l = new OmniLight3D { Position = new(10 + x * 20, 7, 8 + z * 16), OmniRange = 22, OmniAttenuation = 0.8f, LightColor = new("ffcf94"), ShadowEnabled = false };
                AddChild(l); indoor.Add(l);
            }
    }

    /// <summary>Sun, sky and lamps for a time of day.</summary>
    public void SetTime(double minute)
    {
        day.SetTime(minute); apron.SetNight(Night);
        foreach (var l in indoor) { l.LightEnergy = Mathf.Lerp(0.15f, 2.5f, Night); l.Visible = Night > 0.02f; }
    }

    // ---- The building ----

    public void Rebuild(Layout l)
    {
        BuildAirfield(l); var roofed = new bool[W * H]; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) roofed[y * W + x] = l[x, y] is Tile.Floor or Tile.Wall or Tile.Door; Weather.Shelter(roofed, W, H); Roofed = roofed;
        floors.Begin(); solid.Begin(); glow.Begin(); glass.Begin(); furniture.Begin();
        float wallH = LowWalls ? 0.9f : 3.4f;
        bool Built(int x, int y) => Layout.InLot(x, y) && l[x, y] is Tile.Floor or Tile.Wall or Tile.Door && y < Layout.PavementY;
        bool Joins(int x, int y) => Layout.InLot(x, y) && (l[x, y] is Tile.Wall or Tile.Door || l.ObjectAt(x, y) is { Kind: Kind.Security or Kind.ExitLane or Kind.Gate or Kind.SortRoom or Kind.Claim });
        Color stone = new("b3ab9c"), carpet = new("868a86", 0.6f), wall = new("d9d8d0"), wood = new("8f6840"), frame = new("59656d");
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var t = l[x, y];
                var c = new Vector3(x + 0.5f, 0, y + 0.5f);
                if (t == Tile.Pavement) { floors.Add(c, new(1, 0.1f, 1), new("a3a299", 0.3f)); continue; }
                if (t == Tile.Ground) continue;
                floors.Add(c with { Y = 0 }, new(1, 0.1f, 1), y < 14 ? carpet : stone);
                var belt = l.Floors[0].Belts[Layout.At(x, y)];
                if (belt != BeltDir.None)
                {
                    bool ns = belt is BeltDir.North or BeltDir.South;
                    solid.Add(c with { Y = 0.3f }, ns ? new(0.95f, 0.55f, 1) : new(1, 0.55f, 0.95f), new("8f999f"));
                    solid.Add(c with { Y = 0.58f }, ns ? new(0.75f, 0.04f, 1) : new(1, 0.04f, 0.75f), new("23282d"));
                }
                if (t is not (Tile.Wall or Tile.Door)) continue;
                bool outer = false;
                for (int k = 0; k < 4; k++) if (!Built(x + (k == 0 ? 1 : k == 1 ? -1 : 0), y + (k == 2 ? 1 : k == 3 ? -1 : 0))) outer = true;
                bool h = Joins(x - 1, y) || Joins(x + 1, y), v = Joins(x, y - 1) || Joins(x, y + 1);
                float h0 = 0;
                if (belt != BeltDir.None && t == Tile.Wall)
                {   // belts pass through a framed hatch with rubber flaps
                    bool ns = belt is BeltDir.North or BeltDir.South; h0 = 1.25f; outer = false;
                    Hatch(new(x + 0.5f, 0, y + 0.5f), ns, 0.9f, h0);
                    if (LowWalls) continue;
                }
                if (t == Tile.Door)
                {
                    if (!LowWalls) { solid.Add(c with { Y = 3.05f }, h ? new(1, 0.7f, 0.22f) : new(0.22f, 0.7f, 1), frame); glow.Add(c with { Y = 2.74f }, h ? new(0.8f, 0.05f, 0.26f) : new(0.26f, 0.05f, 0.8f), new("ffe9bd")); }
                    solid.Add(c with { Y = 0.06f }, new(0.9f, 0.03f, 0.9f), new("4b555c"));
                    continue;
                }
                void Piece(Vector3 at, Vector3 size)
                {
                    if (outer && !LowWalls)
                    {
                        solid.Add(at with { Y = h0 + 0.35f }, size with { Y = 0.7f }, wall);
                        glass.Add(at with { Y = 1.95f }, new(MathF.Max(0.06f, size.X * (size.X > 0.3f ? 1 : 0.3f)), 2.5f, MathF.Max(0.06f, size.Z * (size.Z > 0.3f ? 1 : 0.3f))), new Color(0.55f, 0.72f, 0.78f, 0.22f));
                        solid.Add(at with { Y = 3.3f }, size with { Y = 0.3f }, frame);
                    }
                    else
                    {   // inside walls: wood below, paint above, a dark cap on top
                        solid.Add(at with { Y = h0 + (wallH - h0) / 2 }, size with { Y = wallH - h0 }, wall);
                        if (h0 == 0) solid.Add(at with { Y = 0.5f }, new(size.X < 0.5f ? size.X + 0.05f : size.X, 0.9f, size.Z < 0.5f ? size.Z + 0.05f : size.Z), wood);
                        solid.Add(at with { Y = wallH + 0.03f }, new(size.X < 0.5f ? size.X + 0.05f : size.X, 0.07f, size.Z < 0.5f ? size.Z + 0.05f : size.Z), frame);
                    }
                }
                if (h || !v) Piece(c, new(1, 0, 0.24f));
                if (v) Piece(c, new(0.24f, 0, 1));
                if (outer && !LowWalls && (x + y) % 4 == 0) solid.Add(c with { Y = 1.7f }, new(0.26f, 3.4f, 0.26f), frame);
            }
        foreach (var o in l.Objects) if (o.Kind is Kind.SortRoom or Kind.Claim) BagRoom(l, o, wallH, wall, frame, Built);
        foreach (var o in l.Objects)
        {
            var corner = o.ToWorld(0, 0); var north = o.ToWorld(1, 0) - o.ToWorld(1, 1);
            furniture.Add(ThingBatch.For(o.Kind), new(corner.X, 0.05f, corner.Y), new(north.X, north.Y), null, 1, o.Open || o.Def.WagePerHour == 0);
        }
        floors.End(); solid.End(); glow.End(); glass.End(); furniture.End();
    }

    static readonly Color Rubber = new("1b1d20"), Steel = new("9aa3a9"), Hazard = new("d9a520");

    /// <summary>A steel frame with rubber flaps. "ns" means things pass through it going north or south.</summary>
    void Hatch(Vector3 at, bool ns, float wide, float high)
    {
        void Part(float across, float y, float w, float h, float deep, Color c, float along = 0) =>
            solid.Add(at + (ns ? new Vector3(across, y, along) : new Vector3(along, y, across)), ns ? new(w, h, deep) : new(deep, h, w), c);
        foreach (float s in new[] { -1f, 1f }) Part(s * (wide / 2 + 0.03f), high / 2, 0.09f, high, 0.36f, Steel);
        Part(0, high, wide + 0.15f, 0.1f, 0.36f, Steel);
        int n = Math.Max(3, (int)(wide / 0.24f)); float each = wide / n;
        for (int i = 0; i < n; i++) { float low = 0.68f + i % 2 * 0.06f; Part(-wide / 2 + (i + 0.5f) * each, (high + low) / 2, each * 0.88f, high - low, 0.03f, Rubber, i % 2 * 0.03f); }
    }

    /// <summary>
    /// Closes the walls round a sorting room or baggage claim: a loading door where carts pull up, wall beside it, and, for the
    /// sorting room, a glazed partition toward the inside with a hatch for every belt that comes in.
    /// </summary>
    void BagRoom(Layout l, PlacedObject o, float wallH, Color wall, Color frame, Func<int, int, bool> built)
    {
        bool sort = o.Kind == Kind.SortRoom;
        for (int side = 0; side < 4; side++)
        {   // north, east, south, west
            bool ns = side % 2 == 0; int length = ns ? o.W : o.H; (int x, int y) step = side switch { 0 => (0, -1), 1 => (1, 0), 2 => (0, 1), _ => (-1, 0) };
            (int x, int y) Cell(int i) => side switch { 0 => (o.X + i, o.Y), 1 => (o.X + o.W - 1, o.Y + i), 2 => (o.X + i, o.Y + o.H - 1), _ => (o.X, o.Y + i) };
            bool Open(int i) { var (x, y) = Cell(i); x += step.x; y += step.y; return !built(x, y) && l.ObjectAt(x, y) is null; }
            // Carts stop on the lot's own edge, so that is where the loading door goes.
            bool dock = side switch { 0 => o.Y == 0, 1 => o.X + o.W == W, 2 => false, _ => o.X == 0 } && Open(length / 2);
            int from = length / 2 - 1, to = from + (length % 2 == 0 ? 2 : 3);
            for (int i = 0; i < length; i++)
            {
                var (x, y) = Cell(i); var c = new Vector3(x + 0.5f, 0, y + 0.5f);
                Vector3 Size(float along, float high, float thick) => ns ? new(along, high, thick) : new(thick, high, along);
                if (Open(i))
                {
                    if (dock && i >= from && i < to) continue;
                    if (LowWalls) { solid.Add(c with { Y = wallH / 2 }, Size(1, wallH, 0.24f), wall); solid.Add(c with { Y = wallH + 0.03f }, Size(1, 0.07f, 0.29f), frame); continue; }
                    solid.Add(c with { Y = 0.35f }, Size(1, 0.7f, 0.24f), wall); solid.Add(c with { Y = 3.3f }, Size(1, 0.3f, 0.24f), frame);
                    glass.Add(c with { Y = 1.95f }, Size(1, 2.5f, 0.07f), new Color(0.55f, 0.72f, 0.78f, 0.22f));
                    if (i == 0 || i == length - 1) solid.Add(c with { Y = 1.7f }, new(0.26f, 3.4f, 0.26f), frame);
                    continue;
                }
                if (!sort) continue;
                var edge = c + new Vector3(step.x, 0, step.y) * 0.44f; int bx = x + step.x, by = y + step.y;
                if (l[bx, by] == Tile.Wall) continue;
                var belt = Layout.InLot(bx, by) ? l.Floors[o.Floor].Belts[Layout.At(bx, by)] : BeltDir.None;
                bool enters = belt == side switch { 0 => BeltDir.South, 1 => BeltDir.West, 2 => BeltDir.North, _ => BeltDir.East };
                if (enters) { Hatch(edge, ns, 0.86f, 1.25f); if (!LowWalls) solid.Add(edge with { Y = 1.65f }, Size(1, 0.7f, 0.1f), wall); }
                else solid.Add(edge with { Y = LowWalls ? 0.45f : 0.55f }, Size(1, LowWalls ? 0.9f : 1.1f, 0.1f), wall);
                if (LowWalls) continue;
                float sill = enters ? 2 : 1.1f;
                glass.Add(edge with { Y = (sill + 2.5f) / 2 }, Size(1, 2.5f - sill, 0.04f), new Color(0.55f, 0.72f, 0.78f, 0.2f));
                solid.Add(edge with { Y = 2.54f }, Size(1, 0.08f, 0.12f), frame);
                if (i % 2 == 0) solid.Add(edge + Size(-0.5f, 1.27f, 0) with { Y = 1.27f }, new(0.08f, 2.54f, 0.08f), frame);
            }
            if (!dock) continue;
            // The loading door: a half-raised shutter over rubber strips, with a short belt carrying bags through.
            var (ax, ay) = Cell(from); float wide = to - from; var mid = new Vector3(ax + 0.5f, 0, ay + 0.5f) + (ns ? new Vector3((wide - 1) / 2, 0, 0) : new Vector3(0, 0, (wide - 1) / 2)); var outward = new Vector3(step.x, 0, step.y);
            Vector3 Box(float along, float high, float thick) => ns ? new(along, high, thick) : new(thick, high, along);
            Hatch(mid, ns, wide - 0.2f, LowWalls ? 1.25f : 1.9f);
            foreach (float s in new[] { -1f, 1f }) solid.Add(mid + Box(s * (wide / 2 - 0.1f), 0, 0) with { Y = 0.5f } + outward * 0.35f, new(0.16f, 1, 0.16f), Hazard);
            solid.Add(mid + outward * 0.1f + Vector3.Up * 0.3f, Box(wide - 0.4f, 0.5f, 1.5f), Steel); solid.Add(mid + outward * 0.1f + Vector3.Up * 0.57f, Box(wide - 0.6f, 0.05f, 1.5f), Rubber);
            if (LowWalls) continue;
            for (int k = 0; k < 5; k++) solid.Add(mid + Vector3.Up * (2.05f + k * 0.23f), Box(wide, 0.21f, k % 2 == 0 ? 0.2f : 0.17f), new("b9c1c5"));     // the shutter
            solid.Add(mid + Vector3.Up * 3.3f, Box(wide, 0.3f, 0.3f), frame);
        }
    }

    void StampObject(PlacedObject o, BoxBatch s, BoxBatch g, Color? tint)
    {
        var f = o.ToWorld(1, 0) - o.ToWorld(1, 1);      // north side of the object in world space
        float cos = -f.Y, sin = -f.X;
        foreach (var (p, size, c, shine) in models[o.Kind].Parts)
        {
            var at = o.ToWorld(p.X, p.Z);
            var color = tint ?? (o.Open || o.Def.WagePerHour == 0 ? c : shine ? new Color("5a2a26") : c.Darkened(0.35f));
            (shine ? g : s).Add(new(at.X, p.Y + 0.05f, at.Y), size, color, cos, sin);
        }
    }

    // ---- Things that move ----

    public void Draw(Simulation? sim, float alpha, float dt)
    {
        moving.Begin(); movingGlow.Begin(); puffs.Begin(); flames.Begin(); traffic.Begin(); lamps.Begin(); pools.Begin();
        Weather.Still = dt <= 0; if (sim is not null) { DrawCars(sim); DrawVehicles(sim, alpha, dt); DrawBags(sim); DrawPlanes(sim, alpha, dt); DrawFire(sim, alpha, dt); }
        else { DrawParkedTrucks(); foreach (var n in planes.Values) n.QueueFree(); planes.Clear(); }
        if (Night > 0.05f) apron.AddLamps(lamps);
        foreach (var v in planes.Values) v.AddLamps(lamps);
        moving.End(); movingGlow.End(); puffs.End(); flames.End(); traffic.End(); lamps.End(); pools.End();
    }
    /// <summary>Tiles with a roof over them, row by row.</summary>
    public bool[] Roofed = [];
    readonly Scatter grove = new(170);
    /// <summary>How big the town on the horizon is, 0 to 6. See <see cref="Horizon.TownSize"/>.</summary>
    public int TownSize { set => day.Horizon!.TownSize = value; }
    AirfieldLights lights = null!; LightPools pools = null!; ThingBatch outside = null!;
    /// <summary>Rain, fog and wind. Only a picture so far.</summary>
    public Weather Weather => day.Weather;
    /// <summary>Headlights on the ground in front of a vehicle.</summary>
    void Beams(Vector2 at, Vector2 face, float front) { if (Night > 0.05f) { face = face.Normalized(); pools.Fan(at + face * front, face, 17, 11, new("fff0d2"), 5); } }

    void DrawCars(Simulation sim)
    {
        foreach (var c in sim.Cars)
        {
            float slot = Simulation.CurbSlotX(c.Slot), near = Mathf.Clamp(1 - MathF.Abs(c.X - slot) / 14, 0, 1);
            float z = Mathf.Lerp(67.6f, 62.5f, near * near * (3 - 2 * near));
            traffic.Add(ThingBatch.Car(c.Style), new(c.X, 0.03f, z), new(1, c.Stage == 0 ? -near * (1 - near) * 1.2f : near * (1 - near) * 1.2f), CarColors[c.Style]); Weather.Spray(new(c.X, 0, z), new(1, 0), 14 * (1 - near), 1.8f); Beams(new(c.X, z), new(1, 0), 2.2f);
        }
    }

    /// <summary>A vehicle's driver, and which trip they are on. See <see cref="Driver"/>.</summary>
    sealed class Trip { public required Driver Driver; public Job Job; public Flight? Flight; public System.Numerics.Vector2 To; public float Length, Wait; public bool Moving; }
    readonly List<Driver> driving = []; readonly List<Crosser> crossers = []; readonly RightOfWay giveWay = new();
    readonly Dictionary<object, Trip> trips = [];

    static float Remaining(System.Numerics.Vector2 pos, List<System.Numerics.Vector2> route) { float d = 0; foreach (var p in route) { d += System.Numerics.Vector2.Distance(pos, p); pos = p; } return d; }

    /// <summary>Everything that ground vehicles steer round right now.</summary>
    DriveSpace Obstacles(Simulation sim, object me)
    {
        var space = new DriveSpace { Open = p => !(p.X is > 0 and < Layout.W && p.Y is > 0 and < Layout.H) && (paving.Depth(Surface.Apron, p.X, p.Y) > -0.8f || paving.Depth(Surface.Road, p.X, p.Y) > -0.8f || paving.Depth(Surface.Taxiway, p.X, p.Y) > -0.8f) };
        foreach (var m in Driving.Masts(sim.Layout.Stands)) space.Posts.Add((m, 1.15f));
        foreach (var p in sim.Planes)
        {   // the bodies of parked planes; wings are high enough to pass under
            if (p.Flight.Phase != FlightPhase.AtStand) continue;
            var f = PlaneFacts.Of(p.Flight.Plan.Type.Shape); var ahead = new System.Numerics.Vector2(MathF.Cos(p.Heading), MathF.Sin(p.Heading)); float nose = PlaneView.NoseAhead(p), wide = MathF.Min(2, f.Length * 0.06f);
            for (float d = wide; d < f.Length; d += wide * 1.5f) space.Posts.Add((p.Pos + ahead * (nose - d), wide));
            if (!p.Flight.Plan.Private && !p.Flight.DoorsClosed) { var door = Airfield.PlaneDoor(p.Flight.Plan); float x = Layout.StandX(p.Flight.Plan.Stand) - f.Door.X; for (int i = 0; i < 3; i++) space.Posts.Add((new(x + 2 + i * 1.7f, door.Y), 1.1f)); }     // and the stairs
        }
        foreach (var (who, t) in trips)
        {
            if (who == me || t.Driver.Left > 1) continue;
            var d = t.Driver; for (float x = -d.Shape.Back + d.Shape.Half; x < d.Shape.Front; x += 1.6f) space.Posts.Add((d.Now.At + d.Now.Face * x, d.Shape.Half));
        }
        return space;
    }

    Driver Drive(Simulation sim, Vehicle v, float alpha, float dt)
    {
        var bay = Driving.Bay(sim.Vehicles.IndexOf(v)); System.Numerics.Vector2 Shown(System.Numerics.Vector2 p) => System.Numerics.Vector2.Distance(p, v.Home) < 3 ? bay : p;
        void Put(Driver who) { var p = Shown(v.Pos); who.Put(p, p == bay ? new(-1, 0) : v.Face); }
        if (!trips.TryGetValue(v, out var t)) { trips[v] = t = new Trip { Driver = new(VehicleShape.Of(v.Kind)) }; Put(t.Driver); }
        var d = t.Driver; float left = Remaining(v.Pos, v.Route);
        if (v.Route.Count > 0 && (!t.Moving || t.Job != v.Job || t.Flight != v.Flight || t.To != v.Route[^1]))
        {   // a new trip
            if (d.Left < 1 && System.Numerics.Vector2.Distance(d.Middle, v.Pos) > 30) Put(d);
            var to = Shown(v.Route[^1]); d.Go(Driving.Lane(Shown(v.Pos), to), to, Driving.Facing(to), Obstacles(sim, v), cut: t.Moving, aside: true);
            (t.Job, t.Flight, t.To, t.Length) = (v.Job, v.Flight, v.Route[^1], MathF.Max(left, 0.1f));
        }
        t.Moving = v.Route.Count > 0;
        float done = !t.Moving ? 1 : 1 - MathF.Max(0, left - alpha * Tuning.VehicleSpeed * Tuning.Tick) / t.Length;
        d.Advance(dt, done, v.Job == Job.Push && v.Working ? 3 : 1);
        return d;
    }

    /// <summary>People between the gates and the planes, and planes on the move. Vehicles stop for both.</summary>
    void Crossers(Simulation sim)
    {
        crossers.Clear();
        for (int i = 0; i < sim.Crowd.High; i++)
        {
            if (sim.P[i].State is not (PState.WalkingToPlane or PState.LeavingPlane) || sim.Crowd.Mode[i] == Move.None || sim.Crowd.Hidden[i]) continue;
            var at = new System.Numerics.Vector2(sim.Crowd.X[i], sim.Crowd.Y[i]); if (at.X is > 0 and < Layout.W && at.Y is > 0 and < Layout.H) continue;
            crossers.Add(new(at, 0.8f, 8));
        }
        foreach (var p in sim.Planes)
        {
            if (p.Flight.Phase is not (FlightPhase.TaxiIn or FlightPhase.Pushback or FlightPhase.TaxiOut)) continue;
            var f = PlaneFacts.Of(p.Flight.Plan.Type.Shape); var ahead = new System.Numerics.Vector2(MathF.Cos(p.Heading), MathF.Sin(p.Heading)); float nose = PlaneView.NoseAhead(p), wide = MathF.Min(2, f.Length * 0.06f);
            for (float d = p.Flight.Phase == FlightPhase.Pushback ? 0 : -8; d < f.Length + (p.Flight.Phase == FlightPhase.Pushback ? 8 : 0); d += 3) crossers.Add(new(p.Pos + ahead * (nose - d), wide + 1, 25));      // and a little of the way it is going
        }
    }

    void DrawVehicles(Simulation sim, float alpha, float dt)
    {
        if (trips.Count > sim.Vehicles.Count + sim.FireTrucks.Count) foreach (var gone in new List<object>(trips.Keys)) if (!(gone is Vehicle v ? sim.Vehicles.Contains(v) : sim.FireTrucks.Contains((FireTruck)gone))) trips.Remove(gone);
        driving.Clear(); foreach (var t in trips.Values) driving.Add(t.Driver);
        Crossers(sim); giveWay.Decide(dt, driving, crossers);
        foreach (var v in sim.Vehicles)
        {
            var m = v.Kind switch { VehicleKind.FuelTruck => "fuel_truck", VehicleKind.BagCart => "bag_cart", _ => "tug" };
            var pos = v.Pos; var face = v.Face;
            if (v.Job == Job.Push && v.Flight is { Phase: FlightPhase.Pushback } f && sim.Planes.Find(p => p.Flight == f) is { } pushed)
            {   // the tug stays on the nose while it pushes
                var ahead = new System.Numerics.Vector2(MathF.Cos(pushed.Heading), MathF.Sin(pushed.Heading));
                var nose = planes.TryGetValue(pushed, out var view) ? new System.Numerics.Vector2(view.Position.X, view.Position.Z) : pushed.Pos;
                pos = nose + ahead * (PlaneView.NoseAhead(pushed) + 1.6f); face = -ahead; v.Pos = pos; v.Face = face; trips.Remove(v);
            }
            else
            {
                var d = Drive(sim, v, alpha, dt); pos = d.Middle; face = d.Now.Face; Weather.Spray(new(pos.X, 0, pos.Y), new(face.X, face.Y), d.Speed);
            }
            traffic.Add(m, new(pos.X, 0.03f, pos.Y), new(face.X, face.Y)); Beams(new(pos.X, pos.Y), new(face.X, face.Y), 3.6f);
            for (int i = 0; i < Math.Min(8, (v.Bags + 5) / 6); i++)
            {   // a few cases on the trailer show how full it is
                var side = new Vector2(-face.Y, face.X); var at = new Vector2(pos.X, pos.Y) - new Vector2(face.X, face.Y) * (0.4f + (i % 4 - 1.5f) * 0.6f) + side * (i / 4 * 0.7f - 0.35f);
                moving.Add(new(at.X, 0.85f, at.Y), new(0.5f, 0.6f, 0.5f), BagColor(i * 7 + v.Id), 1, 0);
            }
        }
        foreach (var f in sim.Flights)
            if (f.Phase == FlightPhase.AtStand && !f.DoorsClosed && f.Plan.Private)
            {   // they fold down their own steps; the smallest have a step on the wing or the wheel instead
                var d = Airfield.PlaneDoor(f.Plan); var door = PlaneFacts.Of(f.Plan.Type.Shape).Door;
                if (door.Y > 1.05f) traffic.Add("airstairs", new(Layout.StandX(f.Plan.Stand) - door.X - 0.03f, 0, d.Y), new(0, -1), null, door.Y);
            }
            else if (f.Phase == FlightPhase.AtStand && !f.DoorsClosed)
            {   // stairs reach the door sill
                var d = Airfield.PlaneDoor(f.Plan); var door = PlaneFacts.Of(f.Plan.Type.Shape).Door; float k = door.Y / 3.2f;
                if (k > 0.35f) traffic.Add("stairs", new(Layout.StandX(f.Plan.Stand) - door.X + 1.25f * k, 0, d.Y), new(-1, 0), null, k);
            }
    }

    static Color BagColor(int i) => (i % 6) switch { 0 => new("23303c"), 1 => new("8b2f2f"), 2 => new("3a5a40"), 3 => new("55585c"), 4 => new("b5803a"), _ => new("2f4f74") };

    void DrawBags(Simulation sim)
    {
        float phase = Mathf.Clamp(sim.BeltPhase, 0, 1);
        var belts = sim.Layout.Floors[0].Belts;
        for (int t = 0; t < belts.Length; t++)
        {
            if (belts[t] == BeltDir.None) continue;
            for (int k = 0; k < 2; k++)
            {
                short b = sim.BeltBags[t * 2 + k];
                if (b == 0) continue;
                bool moved = sim.BeltPrev[t * 2 + k] != b;
                float along = (k == 0 ? -0.25f : 0.25f) - (moved ? 0.5f * (1 - phase) : 0);
                var d = belts[t] switch { BeltDir.North => new Vector2(0, -1), BeltDir.South => new Vector2(0, 1), BeltDir.East => new Vector2(1, 0), _ => new Vector2(-1, 0) };
                moving.Add(new(t % W + 0.5f + d.X * along, 0.8f, t / W + 0.5f + d.Y * along), new(0.42f, 0.36f, 0.42f), Models.Airline(sim.Flights[b - 1].Plan.Airline).Darkened(0.1f + b % 3 * 0.15f));
            }
        }
        foreach (var o in sim.Layout.Objects)
        {
            if (o.Kind == Kind.SortRoom)
            {
                int n = sim.Sort(o.Id).Unsorted.Count;
                for (int i = 0; i < n; i++) { var p = o.ToWorld(1.2f + i % 8 * 0.5f, 1.5f + i / 8 % 4 * 0.6f); moving.Add(new(p.X, 0.75f + i / 32 * 0.4f, p.Y), new(0.4f, 0.36f, 0.45f), BagColor(i)); }
            }
            if (o.Kind == Kind.Claim)
            {
                int n = 0; foreach (var f in sim.Flights) if (f.ClaimId == o.Id && f.OnStandAt > 0) n += Math.Max(0, f.ArrivalBagsOnCarousel - Collected(sim, f));
                for (int i = 0; i < Math.Min(n, 26); i++)
                {   // circulate round the carousel
                    float s = (i / 26f + (float)(sim.Time * 0.02)) % 1, a = s * Mathf.Tau;
                    var p = o.ToWorld(4 + MathF.Cos(a) * 2.75f, 2.5f + MathF.Sin(a) * 1.25f); moving.Add(new(p.X, 0.8f, p.Y), new(0.5f, 0.4f, 0.4f), BagColor(i));
                }
            }
        }
    }

    readonly Dictionary<int, (long tick, int n)> collected = [];
    int Collected(Simulation sim, Flight f)
    {   // bags out minus people still waiting for theirs
        if (collected.TryGetValue(f.Index, out var c) && sim.Ticks - c.tick < 10 && sim.Ticks >= c.tick) return c.n;
        int waiting = 0;
        for (int i = 0; i < sim.Crowd.High; i++) if (sim.Crowd.Mode[i] != Move.None && !sim.P[i].Departing && sim.P[i].Flight == f.Index && sim.P[i].HasBag && sim.P[i].BagNumber <= f.ArrivalBagsOnCarousel) waiting++;
        int n = f.Deplaned ? f.ArrivalBagsOnCarousel - waiting : 0;
        collected[f.Index] = (sim.Ticks, n);
        return n;
    }

    void DrawPlanes(Simulation sim, float alpha, float dt)
    {
        foreach (var (p, n) in new List<KeyValuePair<Plane, PlaneView>>(planes)) if (!sim.Planes.Contains(p)) { n.QueueFree(); planes.Remove(p); }
        foreach (var p in sim.Planes)
        {
            if (p.Speed > 12 && p.Height <= 0.1f) Weather.Spray(new(p.Pos.X, 0, p.Pos.Y), new(MathF.Cos(p.Heading), MathF.Sin(p.Heading)), p.Speed * 0.6f, 3, 2.6f);
            if (!planes.TryGetValue(p, out var node)) { planes[p] = node = PlaneView.Make(p); AddChild(node); node.Position = PlaneAt(p); node.Rotation = new(0, MathF.Atan2(-MathF.Cos(p.Heading), -MathF.Sin(p.Heading)), 0); }
            float fx = MathF.Cos(p.Heading), fz = MathF.Sin(p.Heading), yaw = MathF.Atan2(-fx, -fz);
            // Drawn between the last two steps, so it rolls evenly at any speed.
            if (node.Tick != sim.Ticks) { node.Was = node.Tick < 0 ? PlaneAt(p) : node.Now; node.Now = PlaneAt(p); node.Tick = sim.Ticks; }
            node.Position = node.Was.Lerp(node.Now, alpha);
            float lift = (p.Flight.Plan.Type.LongRunway ? Tuning.JetSpeed : Tuning.SmallPlaneSpeed) - 4;     // the nose comes up just before the wheels leave
            float pitch = p.Flight.Phase == FlightPhase.TakingOff && p.Speed > lift ? Mathf.Min(0.2f, (p.Speed - lift) * 0.02f) : p.Height > 0 ? 0.05f : 0;
            var target = new Quaternion(Vector3.Up, yaw) * new Quaternion(Vector3.Right, pitch);
            node.Quaternion = node.Quaternion.Slerp(target, Mathf.Clamp(dt * 6, 0.02f, 1)).Normalized();
            node.Animate(dt, Night);
        }
    }
    static Vector3 PlaneAt(Plane p) => new(p.Pos.X, p.Height, p.Pos.Y);

    // ---- Tool preview and overlays ----

    public void GhostBegin() => ghost.Begin();
    public void GhostBox(float x, float y, float w, float h, Color c, float height = 0.1f) => ghost.Add(new(x + w / 2, 0.12f + height / 2, y + h / 2), new(w, height, h), c);
    public void GhostObject(PlacedObject o, bool ok) => StampObject(o, ghost, ghost, ok ? new Color(0.4f, 0.95f, 0.6f, 0.55f) : new Color(1, 0.35f, 0.3f, 0.55f));
    public void GhostEnd() => ghost.End();

    public void UpdateOverlay(SiteMap map, Simulation? sim)
    {
        overlay.Visible = Mode != Overlay.None;
        if (Mode == Overlay.None) return;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int t = Layout.At(x, y);
                var c = new Color(0, 0, 0, 0);
                if (map.Nav.Walk[t])
                    c = Mode switch
                    {
                        Overlay.Zones => map.Zones[t] switch { Zone.Landside => new(0.25f, 0.55f, 1, 0.45f), Zone.Airside => new(0.3f, 0.85f, 0.45f, 0.45f), Zone.Leak => new(1, 0.2f, 0.15f, 0.65f), _ => new(0.5f, 0.5f, 0.5f, 0.4f) },
                        Overlay.Crowding when sim is not null => Heat(sim.Noise[t] / 1.1f),
                        Overlay.Cleanliness when sim is not null => new(0.45f, 0.28f, 0.1f, Mathf.Min(0.85f, sim.Dirt[t] * 1.6f)),
                        Overlay.Signs => map.SeesSign[t] ? new(0.3f, 0.85f, 0.45f, 0.4f) : new(1, 0.6f, 0.15f, 0.4f),
                        _ => c,
                    };
                overlayImage.SetPixel(x, y, c);
            }
        overlayTexture.Update(overlayImage);
    }
    static Color Heat(float v) { v = Mathf.Clamp(v, 0, 1); return v < 0.5f ? new Color(0.2f, 0.7f, 0.9f, v * 0.8f).Lerp(new Color(1, 0.85f, 0.2f, 0.55f), v * 2) : new Color(1, 0.85f, 0.2f, 0.55f).Lerp(new Color(1, 0.15f, 0.1f, 0.75f), v * 2 - 1); }
}
