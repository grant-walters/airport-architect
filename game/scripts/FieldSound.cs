using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

/// <summary>
/// What the airfield sounds like from where the camera is: engines, trucks and cars, builders, birds and wind. It only reads the
/// airfield. Everything fades in and out at the pace of a real clock, whatever the game speed, so a fast game doesn't flutter.
/// The loudness numbers here are guesses. The first version was judged by ear, and its wind and birds were far too loud.
/// </summary>
public partial class FieldSound : Node3D
{
    static float Db(float gain) => Volumes.Db(gain);

    // ---- Voices ----

    /// <summary>One loop that follows something. Its loudness and pitch glide toward what is asked for.</summary>
    sealed class Voice
    {
        public required AudioStreamPlayer3D Player; public float Loud, Want, Pitch = 1, WantPitch = 1;
        public void Glide(float dt, float up, float down)
        {
            Loud += (Want - Loud) * (1 - MathF.Exp(-dt / (Want > Loud ? up : down))); Pitch += (WantPitch - Pitch) * (1 - MathF.Exp(-dt / 0.35f));
            if (Want <= 0 && Loud < 0.0008f) { Loud = 0; if (Player.Playing) Player.Stop(); return; }
            if (!Player.Playing && Loud > 0) { Pitch = WantPitch; Player.Play(GD.Randf() * 3.5f); }
            Player.VolumeDb = Db(Loud); Player.PitchScale = MathF.Max(0.1f, Pitch);
        }
    }
    /// <summary>What makes noise at one place: up to two loops that blend into each other, such as an engine idling and at full power.</summary>
    sealed class Source { public Voice[] Voices = []; public bool Seen; public Vector3 At; public bool Ran; /// <summary>Wind and leaves come and go slowly.</summary>
        public float Slow = 1; }

    const int MostPlanes = 6, MostVehicles = 5, MostPumps = 2;
    readonly Dictionary<Noise, AudioStreamWav> clips = []; readonly Dictionary<(char kind, int id), Source> sources = [];
    readonly AudioStreamPlayer3D[] shots = new AudioStreamPlayer3D[14]; readonly (float loud, float half)[] shotFrom = new (float, float)[14]; int nextShot; float sinceShot;
    const int Patch = 34; List<(int key, Vector3 at)> nearPatches = []; List<Thing> nearRoofs = [];
    readonly List<(double wait, Vector3 at, float strength, float far)> thunder = []; readonly AudioStreamPlayer3D[] booms = new AudioStreamPlayer3D[12]; int nextBoom; float sinceBoom = 9, boomed;
    static FieldSound? here; AudioStreamPlayer sample = null!; float sampleLeft; double breeze; Conditions sky = new(); Vector2 blow = new(3, 0);
    readonly Dictionary<int, (double wait, int left, Noise what)> crews = []; readonly Dictionary<int, CraftState> planeWas = []; readonly Dictionary<int, CarState> carWas = [];
    readonly Random luck = new(); Task<Dictionary<Noise, SoundMaker.Clip>>? making; bool ready; float speed, waited; Vector3 ear; long lastTick;

    public override void _Ready()
    {
        here = this; Weather.Flashed += Thunder; making = SoundMaker.All;
        for (int i = 0; i < shots.Length; i++) shots[i] = Player(Channel.Planes);
        for (int i = 0; i < booms.Length; i++) booms[i] = Player(Channel.Weather);
        AddChild(sample = new());
    }
    public override void _ExitTree() { Weather.Flashed -= Thunder; if (here == this) here = null; }

    /// <summary>Left and right come from the engine. Loudness by distance is worked out here, because the camera is often very far up.</summary>
    AudioStreamPlayer3D Player(Channel channel) { var p = new AudioStreamPlayer3D { Bus = Volumes.Bus(channel), AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled, AttenuationFilterCutoffHz = 20500, PanningStrength = 1.7f, VolumeDb = -80 }; AddChild(p); return p; }

    /// <summary>Hands the finished sounds to the audio engine.</summary>
    void Collect()
    {
        foreach (var (n, c) in making!.Result)
            clips[n] = new() { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = SoundMaker.Rate, Stereo = c.Stereo, Data = c.Samples, LoopMode = c.Loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = c.Data.Length / (c.Stereo ? 2 : 1) };
        making = null; ready = true;
    }

    // ---- How loud ----

    static Vector3 At(V2 p, float y = 1) => new(p.X, y, p.Y);
    /// <summary>Half as loud at this distance, then falling away slowly, so that the airfield is still alive from high up.</summary>
    float Near(Vector3 at, float half) => half / (half + ear.DistanceTo(at));
    /// <summary>Machines step back as the clock speeds up: at 10× everything happens close together, and that must not turn into a din.</summary>
    static float Hush(float speed) => speed <= 0 ? 0 : 1 / (1 + 0.3f * MathF.Log2(MathF.Max(1, speed)));
    /// <summary>All machines, against buttons and nature.</summary>
    const float Level = 0.6f;
    /// <summary>Birds, leaves, breeze and crickets. Halved after a player found them too loud at the usual setting.</summary>
    const float Quiet = 0.5f;
    static float Ease(float a, float b, float x) => Mathf.SmoothStep(a, b, x);

    /// <summary>Call it every frame. <paramref name="clock"/> is the game speed, or 0 while paused.</summary>
    public void Hear(Aerodrome a, float dt, float clock, Vector3 camera, List<Vector2> trees, Weather weather, List<FieldView.Rolling> rolling)
    {
        if (!ready) { if (making is { IsCompletedSuccessfully: true }) Collect(); else return; }
        if ((waited += dt) < 1 / 70f) return; dt = MathF.Min(waited, 0.1f); waited = 0;     // 60 times a second is plenty, however fast the picture
        ear = camera; speed = clock; sinceShot += dt;
        Volumes.Haze = Mathf.Lerp(Volumes.Haze, Mathf.Clamp(14000 / (1 + camera.Y / 55), 1500, 14000), 1 - MathF.Exp(-dt * 6));
        bool jumped = a.Ticks < lastTick || a.Ticks - lastTick > 200; lastTick = a.Ticks; if (jumped) { planeWas.Clear(); carWas.Clear(); }     // another day was loaded, or skipped to
        foreach (var s in sources.Values) s.Seen = false;
        Planes(a); Vehicles(a, rolling); Crews(a, dt); sky = weather.Now; blow = weather.Wind; Country(a, dt, trees); Sky(a, dt); Follow(dt);
        // Slower fades in a fast game, where a landing is over in two seconds.
        float up = speed > 4 ? 0.3f : 0.15f, down = speed == 0 ? 0.12f : speed > 4 ? 0.5f : 0.3f;
        foreach (var (key, s) in sources.ToList())
        {
            foreach (var v in s.Voices) { if (!s.Seen) v.Want = 0; v.Player.Position = s.At; v.Glide(dt, up * s.Slow, down * s.Slow); }
            if (!s.Seen && s.Voices.All(v => v.Loud <= 0)) { foreach (var v in s.Voices) v.Player.QueueFree(); sources.Remove(key); }
        }
    }

    Source Find(Channel channel, char kind, int id, params Noise[] loops)
    {
        if (!sources.TryGetValue((kind, id), out var s)) { sources[(kind, id)] = s = new() { Voices = [.. loops.Select(n => new Voice { Player = Player(channel) })] }; for (int i = 0; i < loops.Length; i++) s.Voices[i].Player.Stream = clips[loops[i]]; }
        s.Seen = true; return s;
    }

    /// <summary>A sound that plays once, at a place. Never more than about ten a second from machines, however fast the game runs.</summary>
    void Once(Channel channel, Noise n, Vector3 at, float loud, float half, float pitch = 1)
    {
        bool machine = channel != Channel.Nature; loud *= machine ? Level * Hush(speed) : Quiet; if (loud * Near(at, half) < (machine ? 0.0015f : 0.0008f) || sinceShot < 0.09f && machine) return; if (machine) sinceShot = 0;
        int i = nextShot++ % shots.Length; var p = shots[i]; shotFrom[i] = (loud, half); p.Bus = Volumes.Bus(channel); p.Stream = clips[n]; p.Position = at; p.VolumeDb = Db(loud * Near(at, half)); p.PitchScale = pitch * (0.98f + luck.NextSingle() * 0.04f); p.Play();
    }
    /// <summary>Keeps short sounds at their place while the camera moves.</summary>
    void Follow(float dt)
    {
        for (int i = 0; i < shots.Length; i++) if (shots[i].Playing) shots[i].VolumeDb = Db(shotFrom[i].loud * Near(shots[i].Position, shotFrom[i].half));
        if (sample.Playing && (sampleLeft -= dt) < 0.3f) { if (sampleLeft <= 0) sample.Stop(); else sample.VolumeDb -= dt * 90; }
    }

    /// <summary>A short example of one channel, about as loud as it usually is, for setting its slider.</summary>
    public static void Sample(Channel c)
    {
        if (here is not { ready: true } f) return; var (n, loud) = c switch { Channel.Planes => (Noise.PropRun, 0.35f), Channel.Vehicles => (Noise.Car, 0.05f), Channel.Builders => (Noise.Hammer1, 0.09f), Channel.Weather => (Noise.Rain, 0.035f), _ => (Noise.Robin, 0.02f * Quiet) };
        f.sample.Bus = Volumes.Bus(c); f.sample.Stream = f.clips[n]; f.sample.VolumeDb = Db(loud); f.sample.PitchScale = 1; f.sampleLeft = 1.6f; f.sample.Play();
    }

    // ---- Planes ----

    /// <summary>How hard the engine works, 0 to 1.</summary>
    static float Power(Craft c) => c.State switch
    {
        CraftState.TakingOff when c.Leg >= c.Mark => c.Height > 60 ? 0.85f : 1,
        CraftState.Landing when c.Height > 0 => 0.38f,
        CraftState.Landing => 0.12f,
        CraftState.Holding => 0.14f, CraftState.Circuit => 0.45f, CraftState.Touching => c.Mark >= 2 ? 1 : 0.3f,
        _ => 0.12f + 0.16f * Mathf.Clamp(c.Speed / FieldTuning.PavedTaxi, 0, 1),
    };

    void Planes(Aerodrome a)
    {
        foreach (var c in a.Crafts)
        {   // starting, stopping and touching down
            bool known = planeWas.TryGetValue(c.Id, out var was); planeWas[c.Id] = c.State; if (!known || was == c.State || speed > 10) continue; var at = At(c.Pos);
            if ((was is CraftState.Parked or CraftState.Pumping) && c.Moves) { if (!c.Type.Jet) Once(Channel.Planes, Noise.Starter, at, 0.5f, 45); }
            else if (was == CraftState.Taxiing && c.State is (CraftState.Parked or CraftState.Pumping)) { if (!c.Type.Jet) Once(Channel.Planes, Noise.Stop, at, 0.5f, 45, c.Plane == "guzzy-127" ? 1 : 0.85f); }
        }
        if (planeWas.Count > a.Crafts.Count) foreach (int id in planeWas.Keys.Where(id => !a.Crafts.Exists(c => c.Id == id)).ToList()) planeWas.Remove(id);
        var loudest = a.Crafts.Where(c => c.Moves || c.State is CraftState.Circuit or CraftState.Touching).Select(c => (c, power: Power(c))).OrderByDescending(x => (0.25f + x.power) * Near(At(x.c.Pos, x.c.Height), 70)).Take(MostPlanes);
        foreach (var (c, power) in loudest)
        {
            bool turbine = c.Plane != "guzzy-127", jet = c.Type.Jet; var s = jet ? Find(Channel.Planes, 'p', c.Id, Noise.JetIdle, Noise.JetRun) : turbine ? Find(Channel.Planes, 'p', c.Id, Noise.PropIdle, Noise.Turbine) : Find(Channel.Planes, 'p', c.Id, Noise.PropIdle, Noise.PropRun); var at = At(c.Pos, c.Height + 1);
            if (s.Ran && c.State == CraftState.Landing && c.Height <= 0 && s.At.Y > 1) { var (x, y) = Grounds.CellOf(c.Pos); if (speed <= 10) Once(Channel.Planes, a.Ground.StripAt(x, y) is { AllPaved: true } ? Noise.Squeak : Noise.Thump, at, 0.45f, 45); }
            // Coming closer sounds a little higher, going away a little lower.
            var to = ear - at; float toward = (MathF.Cos(c.Heading) * to.X + MathF.Sin(c.Heading) * to.Z) / MathF.Max(1, to.Length()) * c.Speed, bend = Mathf.Clamp(340 / (340 - toward), 0.88f, 1.14f);
            float k = Level * Hush(speed) * Near(at, 70), run = Ease(0.13f, 0.5f, power), own = 1 + (c.Id * 37 % 11 - 5) * 0.008f; s.At = at; s.Ran = true;
            s.Voices[0].Want = k * 1.1f * (1 - run) * (turbine && !jet ? 0.5f : 1); s.Voices[0].WantPitch = own * bend * (jet ? 0.92f + power * 0.5f : 0.9f + power * 1.7f);
            s.Voices[1].Want = k * (turbine && !jet ? MathF.Max(0.22f, run) : run) * (1 + 1.4f * power); s.Voices[1].WantPitch = own * bend * (turbine ? 0.8f + 0.25f * power : 0.74f + 0.3f * power);
        }
    }

    // ---- Trucks, cars and the pump ----

    /// <summary>Gravel drives, car parks and dirt taxiways crunch. Asphalt and grass don't.</summary>
    static bool Stony(Aerodrome a, V2 at)
    {
        var (x, y) = Grounds.CellOf(at); if (!Grounds.In(x, y) || y == Grounds.PublicRoad) return false;
        return a.Ground[Grounds.At(x, y)] is Cover.Road or Cover.DirtTaxiway || a.Ground.ThingAt(x, y) is { Kind: ThingKind.CarPark };
    }

    void Vehicles(Aerodrome a, List<FieldView.Rolling> rolling)
    {
        foreach (var m in rolling.OrderByDescending(m => Near(At(m.At), 38) * (0.3f + m.Speed)).Take(MostVehicles))
        {   // tyres and engine rise and fall with how fast it really goes. Stones are for close by: from far off, their crackle would only be static
            var s = Find(Channel.Vehicles, 'c', m.Id, m.Car ? Noise.Car : Noise.Pickup, Noise.Gravel); s.At = At(m.At); float pace = Mathf.Clamp(m.Speed / FieldTuning.CarSpeed, 0, 1.2f), k = Level * Near(s.At, 38) * Hush(speed);
            s.Voices[0].Want = k * (m.Car ? 0.2f : m.Tanker ? 0.34f : 0.28f) * (0.22f + 0.78f * pace); s.Voices[1].Want = !Stony(a, m.At) ? 0 : k * 0.16f * pace * (1 - Ease(50, 170, ear.DistanceTo(s.At)));
            s.Voices[0].WantPitch = (0.78f + 0.3f * pace) * (1 + (m.Id * 29 % 7 - 3) * 0.02f); s.Voices[1].WantPitch = 0.75f + 0.3f * pace;
        }
        foreach (var c in a.Crafts.Where(c => c.State == CraftState.Pumping && c.FuelLeft > 0).OrderByDescending(c => Near(At(c.Pos), 22)).Take(MostPumps)) { var s = Find(Channel.Vehicles, 'f', c.Id, Noise.Pump); s.At = At(c.Pos); s.Voices[0].Want = Level * 0.32f * Near(s.At, 22) * Hush(speed); }
        foreach (var f in a.FuelTrucks) if (f.State == FuelState.Filling && Near(At(f.Pos), 22) > 0.05f) { var s = Find(Channel.Vehicles, 'q', f.Id, Noise.Pump); s.At = At(f.Pos); s.Voices[0].Want = Level * 0.32f * Near(s.At, 22) * Hush(speed); }
        foreach (var c in a.Cars) { bool known = carWas.TryGetValue(c.Trip, out var was); carWas[c.Trip] = c.State; if (known && was != c.State && was != CarState.Going && speed <= 10) Once(Channel.Vehicles, Noise.Door, At(c.Pos), 0.4f, 25); }      // someone gets out, or in
        if (carWas.Count > a.Cars.Count) foreach (int id in carWas.Keys.Where(id => !a.Cars.Exists(c => c.Trip == id)).ToList()) carWas.Remove(id);
    }

    // ---- Builders ----

    static readonly Noise[] Hammers = [Noise.Hammer1, Noise.Hammer2, Noise.Hammer3];
    /// <summary>What a crew does next, by the kind of work: digging and tamping for ground, wood and metal for buildings.</summary>
    Noise NextTask(Work j)
    {
        double d = luck.NextDouble();
        if (j.Kind is JobKind.Surface or JobKind.Clear or JobKind.NewStrip or JobKind.Extend or JobKind.Pave) return d < (j.Kind == JobKind.Pave || j.To == Cover.Taxiway ? 0.45 : 0.2) ? Noise.Tamp : d < 0.7 ? Noise.Shovel1 : Noise.Shovel2;
        if (j.Kind == JobKind.Remove) return d < 0.5 ? Noise.Metal : Hammers[luck.Next(3)];
        return j.Kind != JobKind.Desk && j.Progress < 0.3f ? d < 0.75 ? Noise.Shovel1 : Noise.Tamp : d < 0.55 ? Hammers[luck.Next(3)] : d < 0.8 ? Noise.Metal : Noise.Saw;
    }

    void Crews(Aerodrome a, float dt)
    {
        if (speed <= 0) return;
        foreach (var t in a.Trucks)
        {
            if (t.State != BuilderState.Working || t.WalkLeft > 0 || a.Jobs.Find(j => j.Id == t.Job) is not { } j) { crews.Remove(t.Id); continue; }
            if (!crews.TryGetValue(t.Id, out var c)) c = (0.3 + luck.NextDouble(), 0, default);
            if ((c.wait -= dt) <= 0)
            {   // a few strokes of the same work, then a breather. The pace is the same at every game speed.
                if (c.left <= 0) { c.what = NextTask(j); c.left = c.what is Noise.Saw or Noise.Tamp ? 1 : c.what is Noise.Shovel1 or Noise.Shovel2 ? 2 + luck.Next(3) : 3 + luck.Next(4); }
                bool hit = c.what is Noise.Hammer1 or Noise.Hammer2 or Noise.Hammer3 or Noise.Metal; float loud = c.what switch { Noise.Metal => 0.36f, Noise.Saw => 0.28f, Noise.Tamp => 0.42f, Noise.Shovel1 or Noise.Shovel2 => 0.45f, _ => 0.6f };
                Once(Channel.Builders, c.what is Noise.Metal || !hit ? c.what : Hammers[luck.Next(3)], At(a.SiteOf(j)), loud * (0.75f + luck.NextSingle() * 0.25f) * (j.Kind == JobKind.Desk ? 0.4f : 1), 34);
                c.left--; c.wait = c.left > 0 ? hit ? 0.34 + luck.NextDouble() * 0.09 : 1.3 + luck.NextDouble() * 0.5 : 1.8 + luck.NextDouble() * 2.6;
            }
            crews[t.Id] = c;
        }
    }

    // ---- Birds, wind and crickets ----

    /// <summary>How much the birds sing: most around sunrise, less at midday, a little more before sunset, not at night.</summary>
    static float Song(double minute) { float h = (float)minute / 60; return Ease(4.8f, 6, h) * (1 - Ease(18.8f, 20, h)) * (0.35f + 0.65f * (1 - Ease(6.8f, 10, h)) + 0.3f * Ease(16, 18, h)); }
    static float Dark(double minute) { float h = (float)minute / 60; return MathF.Max(Ease(19, 21, h), 1 - Ease(4.2f, 5.6f, h)); }

    /// <summary>A bird that sings from one place for a while, then moves on.</summary>
    sealed class Singer { public Vector3 At; public Noise Song; public float Pitch; public double Next; public int Left; }
    readonly List<Singer> singers = [];
    const int MostSingers = 5, Meadow = 60, Bed = 26; const float Wood = 45;
    readonly List<(Vector3 at, float leaves)> woods = []; int counted; float sincePick = 1;
    /// <summary>What is close enough to hear, looked up four times a second.</summary>
    List<(Vector3 at, float leaves)> nearWoods = []; List<(int key, Vector3 at)> nearGrass = [], nearBeds = [];

    static int Key(int x, int y) => (x + 4096) * 8192 + y + 4096;
    /// <summary>A number from 0 to 1 that is always the same for one square of land.</summary>
    static float Fixed(int key) => (uint)(key * 2654435761L >> 7) % 1000 / 1000f;

    /// <summary>Gusts roll over the land the way the wind blows, so they are heard crossing the field, and trees stir as they arrive. 0 to 1.</summary>
    float Gust(Vector3 at) { var way = blow.LengthSquared() > 0.01f ? blow.Normalized() : new Vector2(1, 0); double t = breeze - (at.X * way.X + at.Z * way.Y) / 14; float g = 0.5f + 0.28f * (float)Math.Sin(t * 0.23) + 0.22f * (float)Math.Sin(t * 0.41 + at.Z * 0.004); return Mathf.Clamp(g, 0, 1); }

    /// <summary>The nearest squares of open grass. Nothing grows on runways or under buildings.</summary>
    List<(int key, Vector3 at)> GrassNear(Aerodrome a, int size, int most)
    {
        int cx = Mathf.FloorToInt(ear.X / size), cz = Mathf.FloorToInt(ear.Z / size); var list = new List<(int, Vector3 at)>();
        for (int x = cx - 2; x <= cx + 2; x++) for (int z = cz - 2; z <= cz + 2; z++)
        {
            int key = Key(x, z); var at = new Vector3((x + 0.2f + 0.6f * Fixed(key)) * size, 0.3f, (z + 0.2f + 0.6f * Fixed(key + 77)) * size); var (gx, gy) = Grounds.CellOf(new(at.X, at.Z));
            if (Grounds.In(gx, gy) && (a.Ground[Grounds.At(gx, gy)] != Cover.Grass || a.Ground.ThingAt(gx, gy) is not null || a.Ground.StripAt(gx, gy) is not null)) continue; list.Add((key, at));
        }
        list.Sort((p, q) => ear.DistanceSquaredTo(p.at).CompareTo(ear.DistanceSquaredTo(q.at))); return list.GetRange(0, Math.Min(most, list.Count));
    }

    void Nature(char kind, int key, Noise n, Vector3 at, float loud, float pitch, Channel channel = Channel.Nature)
    { if (loud < 0.0004f) return; if (channel == Channel.Nature) loud *= Quiet; var s = Find(channel, kind, key, n); s.At = at; s.Slow = 5; s.Voices[0].Want = loud; s.Voices[0].WantPitch = pitch; }

    /// <summary>Everything here has a place: leaves in the real trees, wind over open grass, crickets in it, and birds in trees or meadows.</summary>
    void Country(Aerodrome a, float dt, List<Vector2> trees)
    {
        if (counted != trees.Count)
        {   // neighbouring trees rustle as one
            counted = trees.Count; woods.Clear(); foreach (var g in trees.GroupBy(t => ((int)MathF.Floor(t.X / Wood), (int)MathF.Floor(t.Y / Wood)))) woods.Add((new(g.Average(t => t.X), 5, g.Average(t => t.Y)), MathF.Min(1, MathF.Sqrt(g.Count() / 12f))));
        }
        if ((sincePick += dt) > 0.25f) { sincePick = 0; nearWoods = [.. woods.OrderByDescending(w => w.leaves * Near(w.at, 16)).Take(4)]; nearGrass = GrassNear(a, Meadow, 3); nearBeds = GrassNear(a, Bed, 4); nearPatches = GroundNear(); nearRoofs = [.. a.Ground.Things.Where(t => t.Kind is ThingKind.Hangar or ThingKind.Shed or ThingKind.JetHangar or ThingKind.Terminal).OrderBy(t => ear.DistanceSquaredTo(At(t.Center, 5))).Take(3)]; }
        float air = blow.Length(), stir = Mathf.Clamp(0.15f + 0.85f * air / 3, 0.15f, 2.2f), dry = 1 - 0.9f * Ease(0.05f, 0.5f, sky.Rain); breeze += dt * Mathf.Clamp(air / 5, 0.5f, 2.2f); float calm = speed == 0 ? 0.7f : 1, dark = Dark(a.Minute);
        foreach (var (at, leaves) in nearWoods) { float g = Gust(at); Nature('l', Key((int)(at.X / Wood), (int)(at.Z / Wood)), Noise.Leaves, at, 0.075f * stir * leaves * (0.2f + 0.8f * g * g) * Near(at, 16) * calm, 0.92f + 0.12f * g); }
        foreach (var (key, at) in nearGrass) { float g = Gust(at); Nature('w', key, Noise.Grass, at, 0.06f * MathF.Min(1.5f, stir) * (0.25f + 0.75f * g) * Near(at, 18) * calm, 0.85f + 0.25f * g); }
        if (dark > 0.02f) foreach (var (key, at) in nearBeds) Nature('k', key, Noise.Cricket, at, 0.05f * dark * dry * Near(at, 9) * calm, 0.9f + 0.24f * Fixed(key + 5));
        Birds(a, dt, trees, calm, dark);
    }

    // ---- Rain, strong wind and thunder ----

    List<(int key, Vector3 at)> GroundNear()
    {
        int cx = Mathf.FloorToInt(ear.X / Patch), cz = Mathf.FloorToInt(ear.Z / Patch); var list = new List<(int, Vector3 at)>();
        for (int x = cx - 1; x <= cx + 1; x++) for (int z = cz - 1; z <= cz + 1; z++) { int key = Key(x, z); list.Add((key, new((x + 0.2f + 0.6f * Fixed(key + 11)) * Patch, 0.2f, (z + 0.2f + 0.6f * Fixed(key + 31)) * Patch))); }
        list.Sort((p, q) => ear.DistanceSquaredTo(p.at).CompareTo(ear.DistanceSquaredTo(q.at))); return list.GetRange(0, 5);
    }

    void Sky(Aerodrome a, float dt)
    {
        // rain makes way while thunder rolls over it
        float calm = (speed == 0 ? 0.7f : 1) * (1 - 0.5f * boomed * (1 - Ease(1.5f, 5, sinceBoom))), rain = Mathf.Clamp(sky.Rain, 0, 1), pour = Ease(0.15f, 0.9f, rain), light = MathF.Sqrt(rain) * (1 - 0.6f * pour), air = blow.Length();
        if (rain > 0.01f)
        {   // drops stand out in light rain and drown in heavy rain. Metal roofs drum
            foreach (var (key, at) in nearPatches) { float near = Near(at, 30) * calm; Nature('R', key, Noise.Rain, at, 0.03f * (0.12f * light + pour) * near, 0.9f + 0.2f * Fixed(key + 3), Channel.Weather); Nature('D', key, Noise.Drops, at, 0.03f * light * near, 0.88f + 0.24f * Fixed(key + 9), Channel.Weather); }
            foreach (var t in nearRoofs) { var at = At(t.Center, t.Kind == ThingKind.Hangar ? 7 : 4); Nature('T', t.Id, Noise.Roof, at, 0.036f * (0.3f * light + 0.7f * pour) * Near(at, 24) * calm, 0.92f + 0.05f * (t.Id % 4), Channel.Weather); }
        }
        float strong = Ease(5, 18, air); if (strong > 0.01f) foreach (var (key, at) in nearGrass) { float g = Gust(at); Nature('G', key, Noise.Gale, at + Vector3.Up * 6, 0.075f * strong * (0.25f + 0.75f * g) * Near(at, 45) * calm, 0.8f + 0.2f * strong + 0.16f * g, Channel.Weather); }
        sinceBoom += dt; for (int i = thunder.Count - 1; i >= 0; i--) { var t = thunder[i]; t.wait -= dt; if (t.wait > 0) { thunder[i] = t; continue; } thunder.RemoveAt(i); Boom(t.at, t.strength, t.far); }
    }

    /// <summary>
    /// A flash of lightning at this place on the ground, in metres. Its thunder follows after as long as sound takes to get to the camera,
    /// three seconds for each kilometre, on a real clock at any game speed. Far away it is a soft, deep rumble without a crack.
    /// Does nothing where no airfield is on screen.
    /// </summary>
    public static void Thunder(Vector2 where, float strength)
    {
        if (here is not { ready: true } f || f.thunder.Count > 6) return; var at = new Vector3(where.X, 300, where.Y); float far = f.ear.DistanceTo(at); if (far < 12000) f.thunder.Add((far / 340, at, Mathf.Clamp(strength, 0, 1), far));
    }
    void Boom(Vector3 at, float strength, float far)
    {
        if (sinceBoom < 1.2f) return; sinceBoom = 0;      // in a fast game, flashes come close together
        // Close by it cracks and slams. From some two kilometres on, only a deep rumble that swells in is left, and it comes from a wider part of the sky
        float hush = speed > 1 ? 0.5f + 0.5f * Hush(speed) : 1, power = (0.5f + 0.5f * strength) * hush, near = 1 - Ease(900, 2300, far), crack = 1 - Ease(700, 1700, far), pitch = 0.94f + luck.NextSingle() * 0.12f;
        float close = 1.05f * power * MathF.Pow(1500 / (1500 + far), 0.9f) * near, away = 1.2f * power * MathF.Pow(1500 / (1500 + far), 1.1f) * (1 - 0.45f * near); int pick = luck.Next(3);
        void Play(Noise n, float k, float p, float wide) { if (k < 0.002f) return; var b = booms[nextBoom++ % booms.Length]; b.Stream = clips[n]; b.Position = at; b.VolumeDb = Db(MathF.Min(k, 1.2f)); b.PitchScale = p; b.PanningStrength = 1.7f * (1 - wide); b.Play(); }
        boomed = MathF.Min(1, close * 4); Play(Noise.Slam, close, pitch, 0); Play(Noise.Roll1 + pick, close * 0.9f, pitch, 0.2f); Play(Noise.Crack, close * crack * 0.8f, pitch, 0);
        Play(Noise.Far1 + (pick + 1) % 3, away, pitch * Mathf.Lerp(1.1f, 0.82f, Ease(1500, 6000, far)), 0.6f);
    }

    void Birds(Aerodrome a, float dt, List<Vector2> trees, float calm, float dark)
    {
        float song = Song(a.Minute) * (1 - Ease(0.02f, 0.4f, sky.Rain)) * (1 - 0.8f * Ease(7, 15, blow.Length())); int want = song > 0.02f ? 1 + (int)MathF.Round(song * (MostSingers - 1)) : dark > 0.9f && speed <= 10 && sky.Rain < 0.1f ? 1 : 0; bool night = song <= 0.02f;
        singers.RemoveAll(s => s.Left <= 0 || (s.Song == Noise.Owl) != night || want == 0 || ear.DistanceTo(s.At) > 420);
        if (singers.Count > want) singers.RemoveAt(0); else if (singers.Count < want && Perch(a, trees, night) is { } fresh) singers.Add(fresh);
        foreach (var s in singers)
        {
            if ((s.Next -= dt) > 0) continue; s.Left--; s.Next = s.Song == Noise.Owl ? 14 + luck.NextDouble() * 16 : 9 + luck.NextDouble() * 12;
            Once(Channel.Nature, s.Song, s.At, (s.Song switch { Noise.Dove => 0.055f, Noise.Owl => 0.05f, _ => 0.036f }) * calm, 32, s.Pitch);
        }
    }

    /// <summary>A place for a new bird: a tree not too far from the camera, or for a lark a patch of open grass.</summary>
    Singer? Perch(Aerodrome a, List<Vector2> trees, bool night)
    {
        double d = luck.NextDouble(); var song = night ? Noise.Owl : d < 0.28 ? Noise.Robin : d < 0.45 ? Noise.Whistle : d < 0.6 ? Noise.Trill : d < 0.76 ? Noise.Lark : d < 0.86 ? Noise.Dove : Noise.Chirp; Vector3? at = null;
        if (song == Noise.Lark) { var grass = GrassNear(a, Meadow, 12); if (grass.Count > 0) at = grass[luck.Next(grass.Count)].at; }
        else if (trees.Count > 0) for (int i = 0; i < 24; i++) { var t = trees[luck.Next(trees.Count)]; var p = new Vector3(t.X, 6, t.Y); if (ear.DistanceTo(p) < 380 && (at is not { } b || ear.DistanceTo(p) < ear.DistanceTo(b)) ) { at = p; if (i > 12) break; } }
        return at is { } place ? new() { At = place, Song = song, Pitch = 0.93f + luck.NextSingle() * 0.14f, Next = 0.5 + luck.NextDouble() * 7, Left = 4 + luck.Next(6) } : null;
    }
}
