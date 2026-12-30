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
    BoxBatch floors = null!, solid = null!, glow = null!, glass = null!, moving = null!, movingGlow = null!, ghost = null!, field = null!, fieldGlow = null!;
    readonly Dictionary<Plane, PlaneView> planes = [];
    Daylight day = null!; ApronLights apron = null!; LightPoints lamps = null!;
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
        moving = BoxBatch.Make(this); movingGlow = BoxBatch.Make(this, glow: true); ghost = BoxBatch.Make(this, glow: true);
        parked = ThingBatch.Make(this); furniture = ThingBatch.Make(this); traffic = ThingBatch.Make(this);
        BuildGround(); BuildLight();
        overlayTexture = ImageTexture.CreateFromImage(overlayImage);
        overlay = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(W, H) }, Position = new(W / 2f, 0.09f, H / 2f), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { AlbedoTexture = overlayTexture, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear },
        };
        AddChild(overlay);
    }

    void BuildGround()
    {
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new(5000, 4000) }, Position = new(100, -0.06f, 0), MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") } });
        Color asphalt = new("34373b"), concrete = new("85877f"), white = new("e8e8e0"), yellow = new("d9b02e"), taxi = new("3f4347");
        void Strip(float x0, float z0, float x1, float z1, Color c, float y) => field.Add(new((x0 + x1) / 2, y, (z0 + z1) / 2), new(MathF.Abs(x1 - x0), 0.04f, MathF.Abs(z1 - z0)), c);
        field.Begin(); fieldGlow.Begin(); parked.Begin();
        float ry = Airfield.RunwayY, rw = Airfield.RunwayWest - 30, re = Airfield.RunwayEast + 40;
        Strip(rw - 8, ry - 27, re + 8, ry + 27, new("4c4f4c"), -0.03f);
        Strip(rw, ry - 22, re, ry + 22, asphalt, 0);
        for (float x = rw + 70; x < re - 70; x += 45) Strip(x, ry - 0.45f, x + 26, ry + 0.45f, white, 0.03f);
        foreach (float end in new[] { rw + 10, re - 34 }) for (int i = -5; i <= 5; i++) if (i != 0) Strip(end, ry + i * 3.4f - 0.9f, end + 24, ry + i * 3.4f + 0.9f, white, 0.03f);
        Strip(rw, ry - 21.3f, re, ry - 20.7f, white, 0.03f); Strip(rw, ry + 20.7f, re, ry + 21.3f, white, 0.03f);
        for (int s = -1; s <= 1; s += 2) Strip(Airfield.RunwayWest + 130, ry + s * 9 - 2, Airfield.RunwayWest + 175, ry + s * 9 + 2, white, 0.03f);
        float ty = Airfield.TaxiwayY;
        Strip(Airfield.WestLink - 13, ty - 12, Airfield.EastLink + 13, ty + 12, taxi, 0);
        foreach (float x in new[] { Airfield.WestLink, Airfield.EastLink }) { Strip(x - 12, ry + 22, x + 12, ty, taxi, 0.005f); Strip(x - 0.15f, ry + 10, x + 0.15f, ty, yellow, 0.035f); }
        Strip(Airfield.WestLink - 11, Airfield.HoldY - 21.4f, Airfield.WestLink + 11, Airfield.HoldY - 20.9f, yellow, 0.035f); Strip(Airfield.WestLink - 11, Airfield.HoldY - 20.3f, Airfield.WestLink + 11, Airfield.HoldY - 19.8f, yellow, 0.035f);
        Strip(Airfield.WestLink, ty - 0.15f, Airfield.EastLink, ty + 0.15f, yellow, 0.035f);
        Strip(-12, ty + 12, W + 12, 0, concrete, 0);
        for (float x = -12; x <= W + 12; x += 9.2f) Strip(x - 0.05f, ty + 12, x + 0.05f, 0, new("74766f"), 0.022f);
        for (float z = ty + 20; z < 0; z += 9.2f) Strip(-12, z - 0.05f, W + 12, z + 0.05f, new("74766f"), 0.022f);
        for (int s = 0; s < Layout.StandCount; s++)
        {
            float x = Layout.StandX(s);
            Strip(x - 0.15f, ty, x + 0.15f, -11, yellow, 0.035f); Strip(x - 2, -11.2f, x + 2, -10.8f, yellow, 0.035f);
            foreach (float e in new[] { x - 19.5f, x + 19.5f }) Strip(e - 0.1f, -52, e + 0.1f, -9, new("b3422e"), 0.035f);
        }
        // Service road and depot
        Strip(-8.5f, -7.5f, W + 8.5f, -0.5f, asphalt, 0.01f); Strip(-8.5f, -7.5f, -1.2f, 52, asphalt, 0.01f); Strip(W + 1.2f, -7.5f, W + 8.5f, 52, asphalt, 0.01f);
        for (float x = -4; x < W + 4; x += 6) Strip(x, -4.1f, x + 3, -3.9f, white, 0.04f);
        for (float z = 0; z < 50; z += 6) { Strip(-5.1f, z, -4.9f, z + 3, white, 0.04f); Strip(W + 4.9f, z, W + 5.1f, z + 3, white, 0.04f); }
        Strip(-30, 1, -8.5f, 40, concrete, 0.005f);
        // Curb road and car park
        Strip(-140, 61.2f, 260, 70, asphalt, 0.01f); Strip(-140, 65.9f, 260, 66.1f, white, 0.04f);
        for (float x = 8; x < 124; x += 5.6f) Strip(x - 0.8f, 61.3f, x - 0.65f, 63.6f, white, 0.04f);
        Strip(0, 76, W, 124, asphalt, 0);
        var rng = new Random(3);
        for (int row = 0; row < 4; row++)
            for (int i = 0; i < 52; i++)
            {
                float x = 6 + i * 2.9f, z = 81 + row * 11.5f;
                Strip(x - 1.45f, z - 2.6f, x - 1.35f, z + 2.6f, white, 0.03f);
                if (rng.NextDouble() < 0.6) parked.Add(ThingBatch.Car(rng.Next(1000)), new(x, 0.02f, z), new(0, row % 2 == 0 ? 1 : -1), CarColors[rng.Next(CarColors.Length)], 1, true, false);
            }
        // Trees
        for (int i = 0; i < 260; i++)
        {
            float x = -330 + (float)rng.NextDouble() * 860, z = 79 + (float)rng.NextDouble() * 190;
            if (x > -8 && x < W + 8 && z < 130) continue;
            float h = 4 + (float)rng.NextDouble() * 5; var leaf = new Color("2f4a26").Lerp(new Color("5a6b2f"), (float)rng.NextDouble());
            field.Add(new(x, h * 0.2f, z), new(0.5f, h * 0.4f, 0.5f), new("4a3a2a"));
            field.Add(new(x, h * 0.55f, z), new(h * 0.55f, h * 0.45f, h * 0.55f), leaf); field.Add(new(x, h * 0.8f, z), new(h * 0.36f, h * 0.4f, h * 0.36f), leaf.Lightened(0.06f));
        }
        // Airfield lights
        void Lamp(float x, float z, string c, float size) => fieldLamps.Add((new(x, 0.35f, z), new(c), size));
        fieldLamps.Clear();
        for (float x = rw; x <= re; x += 30) foreach (float z in new[] { ry - 23.5f, ry + 23.5f }) Lamp(x, z, "fff2c8", 1.1f);
        for (float x = Airfield.WestLink - 12; x <= Airfield.EastLink + 12; x += 18) Lamp(x, ty - 12.6f, "3f78ff", 0.9f);
        for (float z = ry - 21; z <= ry + 21; z += 3.5f) { Lamp(rw - 1, z, "2cff66", 1.1f); Lamp(re + 1, z, "ff3420", 1.1f); }     // green where the runway starts, red where it ends
        for (int i = 1; i <= 8; i++) for (int k = -2; k <= 2; k++) Lamp(rw - 1 - i * 30, ry + k * 1.6f, "fff6e0", 1.2f);              // approach lights
        for (float x = Airfield.WestLink; x <= Airfield.EastLink; x += 15) Lamp(x, ty, "35e06a", 0.5f);
        // Tower
        field.Add(new(-52, 13, 24), new(7, 26, 7), new("cfd3cf")); field.Add(new(-52, 28, 24), new(11, 4, 11), new("27414f")); field.Add(new(-52, 30.6f, 24), new(12, 1, 12), new("dfe2de"));
        fieldGlow.Add(new(-52, 32.5f, 24), new(0.6f, 0.6f, 0.6f), new("ff4030"));
        field.End(); fieldGlow.End(); parked.End();
    }
    static readonly Color[] CarColors = [new("d8dadb"), new("22262a"), new("8b1e24"), new("35506b"), new("6c7378"), new("f0efe9")];

    void BuildLight()
    {
        day = new Daylight(); AddChild(day);
        lamps = LightPoints.Make(this);
        apron = new ApronLights(); AddChild(apron);
        var masts = new List<Vector2> { new(Layout.StandX(0) - 20, -8.6f) };
        for (int s = 0; s < Layout.StandCount; s++) masts.Add(new(Layout.StandX(s) + 20, -8.6f));
        apron.Place(masts);
        for (int x = 0; x < 8; x++)
            for (int z = 0; z < 4; z++)
            {
                var l = new OmniLight3D { Position = new(10 + x * 20, 7, 8 + z * 16), OmniRange = 22, OmniAttenuation = 0.8f, LightColor = new("ffe2b8"), ShadowEnabled = false };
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
                float h0 = belt != BeltDir.None ? 1.5f : 0;     // belts pass under a hatch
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
        foreach (var o in l.Objects)
        {
            var corner = o.ToWorld(0, 0); var north = o.ToWorld(1, 0) - o.ToWorld(1, 1);
            furniture.Add(ThingBatch.For(o.Kind), new(corner.X, 0.05f, corner.Y), new(north.X, north.Y), null, 1, o.Open || o.Def.WagePerHour == 0);
        }
        floors.End(); solid.End(); glow.End(); glass.End(); furniture.End();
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
        moving.Begin(); movingGlow.Begin(); traffic.Begin();
        if (sim is not null) { DrawCars(sim); DrawVehicles(sim); DrawBags(sim); DrawPlanes(sim, dt); }
        else { foreach (var n in planes.Values) n.QueueFree(); planes.Clear(); }
        moving.End(); movingGlow.End(); traffic.End();
        lamps.Begin();
        foreach (var (at, c, size) in fieldLamps) lamps.Add(at, c, size, 1.5f);
        if (Night > 0.05f) apron.AddLamps(lamps);
        foreach (var v in planes.Values) v.AddLamps(lamps);
        lamps.End();
    }
    readonly List<(Vector3 at, Color c, float size)> fieldLamps = [];

    void DrawCars(Simulation sim)
    {
        foreach (var c in sim.Cars)
        {
            float slot = Simulation.CurbSlotX(c.Slot), near = Mathf.Clamp(1 - MathF.Abs(c.X - slot) / 14, 0, 1);
            float z = Mathf.Lerp(67.6f, 62.5f, near * near * (3 - 2 * near));
            traffic.Add(ThingBatch.Car(c.Style), new(c.X, 0.03f, z), new(1, c.Stage == 0 ? -near * (1 - near) * 1.2f : near * (1 - near) * 1.2f), CarColors[c.Style]);
        }
    }

    void DrawVehicles(Simulation sim)
    {
        foreach (var v in sim.Vehicles)
        {
            var m = v.Kind switch { VehicleKind.FuelTruck => "fuel_truck", VehicleKind.BagCart => "bag_cart", _ => "tug" };
            var pos = v.Pos; var face = v.Face;
            if (v.Job == Job.Push && v.Flight is { Phase: FlightPhase.Pushback } f && sim.Planes.Find(p => p.Flight == f) is { } pushed)
            {   // the tug stays on the nose while it pushes
                var ahead = new System.Numerics.Vector2(MathF.Cos(pushed.Heading), MathF.Sin(pushed.Heading));
                pos = pushed.Pos + ahead * (PlaneView.NoseAhead(pushed) + 1.6f); face = -ahead; v.Pos = pos; v.Face = face;
            }
            traffic.Add(m, new(pos.X, 0.03f, pos.Y), new(face.X, face.Y));
            for (int i = 0; i < Math.Min(8, (v.Bags + 5) / 6); i++)
            {   // a few cases on the trailer show how full it is
                var side = new Vector2(-face.Y, face.X); var at = new Vector2(pos.X, pos.Y) - new Vector2(face.X, face.Y) * (0.4f + (i % 4 - 1.5f) * 0.6f) + side * (i / 4 * 0.7f - 0.35f);
                moving.Add(new(at.X, 0.85f, at.Y), new(0.5f, 0.6f, 0.5f), BagColor(i * 7 + v.Id), 1, 0);
            }
        }
        foreach (var f in sim.Flights)
            if (f.Phase == FlightPhase.AtStand && !f.DoorsClosed)
            {   // stairs reach the door sill; small planes carry their own step
                var d = Airfield.PlaneDoor(f.Plan.Stand); var door = PlaneFacts.Of(f.Plan.Type.Shape).Door; float k = door.Y / 3.2f;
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

    void DrawPlanes(Simulation sim, float dt)
    {
        foreach (var (p, n) in new List<KeyValuePair<Plane, PlaneView>>(planes)) if (!sim.Planes.Contains(p)) { n.QueueFree(); planes.Remove(p); }
        foreach (var p in sim.Planes)
        {
            if (!planes.TryGetValue(p, out var node)) { planes[p] = node = PlaneView.Make(p); AddChild(node); node.Position = PlaneAt(p); node.Rotation = new(0, MathF.Atan2(-MathF.Cos(p.Heading), -MathF.Sin(p.Heading)), 0); }
            float fx = MathF.Cos(p.Heading), fz = MathF.Sin(p.Heading), yaw = MathF.Atan2(-fx, -fz);
            node.Position = node.Position.DistanceTo(PlaneAt(p)) > 60 ? PlaneAt(p) : node.Position.Lerp(PlaneAt(p), Mathf.Clamp(dt / Tuning.Tick * 0.5f, 0.05f, 1));
            float pitch = p.Flight.Phase == FlightPhase.TakingOff && p.Speed > 64 ? Mathf.Min(0.2f, (p.Speed - 64) * 0.02f) : p.Height > 0 ? 0.05f : 0;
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
