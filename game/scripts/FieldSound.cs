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
/// The loudness numbers here are guesses. They were measured, but nobody has judged them by ear yet.
/// </summary>
public partial class FieldSound : Node3D
{
    // ---- Volume, kept between games ----

    const string Setting = "user://airfield-volume.txt"; static float? volume;
    /// <summary>0 is silent, 1 is as loud as it goes.</summary>
    public static float Volume
    {
        get { if (volume is { } v) return v; string s = FileAccess.FileExists(Setting) ? FileAccess.GetFileAsString(Setting) : ""; volume = float.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out float saved) && saved is >= 0 and <= 1 ? saved : 0.7f; return volume.Value; }
        set { volume = Mathf.Clamp(value, 0, 1); using var f = FileAccess.Open(Setting, FileAccess.ModeFlags.Write); f?.StoreString(volume.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)); Turn(); }
    }
    public static Control Slider()
    {
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 12); row.AddChild(Ui.Text("Airfield sounds", 15));
        var s = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = Volume, CustomMinimumSize = new(220, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None, TooltipText = "Planes, vehicles, builders, birds and wind. All the way left is off" };
        StyleBoxFlat Bar(Color c) => new() { BgColor = c, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3 };
        s.AddThemeStyleboxOverride("slider", Bar(new(1, 1, 1, 0.16f))); foreach (string part in new[] { "grabber_area", "grabber_area_highlight" }) s.AddThemeStyleboxOverride(part, Bar(Ui.White));
        s.ValueChanged += v => Volume = (float)v; row.AddChild(s); return row;
    }

    const string All = "Airfield", Machines = "Machines"; static AudioEffectLowPassFilter? haze;
    /// <summary>Two sound channels: one for everything, and inside it one for machines, which sound duller from far away.</summary>
    static void Channels()
    {
        if (AudioServer.GetBusIndex(All) >= 0) return;
        AudioServer.AddBus(); int a = AudioServer.BusCount - 1; AudioServer.SetBusName(a, All); AudioServer.AddBusEffect(a, new AudioEffectHardLimiter { CeilingDb = -3 });
        AudioServer.AddBus(); int m = AudioServer.BusCount - 1; AudioServer.SetBusName(m, Machines); AudioServer.SetBusSend(m, All); AudioServer.AddBusEffect(m, haze = new AudioEffectLowPassFilter { CutoffHz = 8000, Resonance = 0.5f }); Turn();
    }
    static void Turn() { int a = AudioServer.GetBusIndex(All); if (a < 0) return; AudioServer.SetBusVolumeDb(a, Db(Volume * Volume)); AudioServer.SetBusMute(a, Volume <= 0); }
    static float Db(float gain) => gain < 0.0001f ? -80 : 20 * MathF.Log10(gain);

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
    sealed class Source { public Voice[] Voices = []; public bool Seen; public Vector3 At; public bool Ran; }

    const int MostPlanes = 6, MostVehicles = 5, MostPumps = 2;
    readonly Dictionary<Noise, AudioStreamWav> clips = []; readonly Dictionary<(char kind, int id), Source> sources = [];
    readonly AudioStreamPlayer3D[] shots = new AudioStreamPlayer3D[14]; int nextShot; float sinceShot;
    AudioStreamPlayer wind = null!, crickets = null!; float windLoud, cricketsLoud; double nextBird = 1.5;
    readonly Dictionary<int, (double wait, int left, Noise what)> crews = []; readonly Dictionary<int, CraftState> planeWas = []; readonly Dictionary<int, CarState> carWas = [];
    readonly Random luck = new(); Task<Dictionary<Noise, SoundMaker.Clip>>? making; bool ready; float speed, waited; Vector3 ear; long lastTick;

    public override void _Ready()
    {
        Channels(); making = SoundMaker.All;
        for (int i = 0; i < shots.Length; i++) shots[i] = Player(Machines);
        AddChild(wind = new() { Bus = All, VolumeDb = -80 }); AddChild(crickets = new() { Bus = All, VolumeDb = -80 });
    }

    /// <summary>Left and right come from the engine. Loudness by distance is worked out here, because the camera is often very far up.</summary>
    AudioStreamPlayer3D Player(string channel) { var p = new AudioStreamPlayer3D { Bus = channel, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled, AttenuationFilterCutoffHz = 20500, PanningStrength = 0.7f, VolumeDb = -80 }; AddChild(p); return p; }

    /// <summary>Hands the finished sounds to the audio engine.</summary>
    void Collect()
    {
        foreach (var (n, c) in making!.Result)
            clips[n] = new() { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = SoundMaker.Rate, Stereo = c.Stereo, Data = c.Samples, LoopMode = c.Loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = c.Data.Length / (c.Stereo ? 2 : 1) };
        making = null; ready = true; wind.Stream = clips[Noise.Wind]; crickets.Stream = clips[Noise.Crickets]; wind.Play(); crickets.Play();
    }

    // ---- How loud ----

    static Vector3 At(V2 p, float y = 1) => new(p.X, y, p.Y);
    /// <summary>Half as loud at this distance, then falling away slowly, so that the airfield is still alive from high up.</summary>
    float Near(Vector3 at, float half) => half / (half + ear.DistanceTo(at));
    /// <summary>Machines step back as the clock speeds up: at 10× everything happens close together, and that must not turn into a din.</summary>
    static float Hush(float speed) => speed <= 0 ? 0 : 1 / (1 + 0.3f * MathF.Log2(MathF.Max(1, speed)));
    static float Ease(float a, float b, float x) => Mathf.SmoothStep(a, b, x);

    /// <summary>Call it every frame. <paramref name="clock"/> is the game speed, or 0 while paused.</summary>
    public void Hear(Aerodrome a, float dt, float clock, Vector3 camera)
    {
        if (!ready) { if (making is { IsCompletedSuccessfully: true }) Collect(); else return; }
        if ((waited += dt) < 1 / 70f) return; dt = MathF.Min(waited, 0.1f); waited = 0;     // 60 times a second is plenty, however fast the picture
        ear = camera; speed = clock; sinceShot += dt;
        haze!.CutoffHz = Mathf.Lerp(haze.CutoffHz, Mathf.Clamp(14000 / (1 + camera.Y / 55), 1500, 14000), 1 - MathF.Exp(-dt * 6));
        bool jumped = a.Ticks < lastTick || a.Ticks - lastTick > 200; lastTick = a.Ticks; if (jumped) { planeWas.Clear(); carWas.Clear(); }     // another day was loaded, or skipped to
        foreach (var s in sources.Values) s.Seen = false;
        Planes(a); Vehicles(a); Crews(a, dt); Country(a.Minute, dt);
        // Slower fades in a fast game, where a landing is over in two seconds.
        float up = speed > 4 ? 0.3f : 0.15f, down = speed == 0 ? 0.12f : speed > 4 ? 0.5f : 0.3f;
        foreach (var (key, s) in sources.ToList())
        {
            foreach (var v in s.Voices) { if (!s.Seen) v.Want = 0; v.Player.Position = s.At; v.Glide(dt, up, down); }
            if (!s.Seen && s.Voices.All(v => v.Loud <= 0)) { foreach (var v in s.Voices) v.Player.QueueFree(); sources.Remove(key); }
        }
    }

    Source Find(char kind, int id, params Noise[] loops)
    {
        if (!sources.TryGetValue((kind, id), out var s)) { sources[(kind, id)] = s = new() { Voices = [.. loops.Select(n => new Voice { Player = Player(Machines) })] }; for (int i = 0; i < loops.Length; i++) s.Voices[i].Player.Stream = clips[loops[i]]; }
        s.Seen = true; return s;
    }

    /// <summary>A sound that plays once. Never more than about ten a second, however fast the game runs.</summary>
    void Once(Noise n, Vector3 at, float loud, float half, float pitch = 1, string channel = Machines)
    {
        loud *= Near(at, half) * (channel == Machines ? Hush(speed) : 1); if (loud < 0.004f || sinceShot < 0.09f && channel == Machines) return; if (channel == Machines) sinceShot = 0;
        var p = shots[nextShot++ % shots.Length]; p.Bus = channel; p.Stream = clips[n]; p.Position = at; p.VolumeDb = Db(loud); p.PitchScale = pitch * (0.96f + luck.NextSingle() * 0.08f); p.Play();
    }

    // ---- Planes ----

    /// <summary>How hard the engine works, 0 to 1.</summary>
    static float Power(Craft c) => c.State switch
    {
        CraftState.TakingOff when c.Leg >= c.Mark => c.Height > 60 ? 0.85f : 1,
        CraftState.Landing when c.Height > 0 => 0.38f,
        CraftState.Landing => 0.12f,
        CraftState.Holding => 0.14f,
        _ => 0.12f + 0.16f * Mathf.Clamp(c.Speed / FieldTuning.PavedTaxi, 0, 1),
    };

    void Planes(Aerodrome a)
    {
        foreach (var c in a.Crafts)
        {   // starting, stopping and touching down
            bool known = planeWas.TryGetValue(c.Id, out var was); planeWas[c.Id] = c.State; if (!known || was == c.State || speed > 10) continue; var at = At(c.Pos);
            if ((was is CraftState.Parked or CraftState.Pumping) && c.Moves) Once(Noise.Starter, at, 0.5f, 45);
            else if (was == CraftState.Taxiing && c.State is (CraftState.Parked or CraftState.Pumping)) Once(Noise.Stop, at, 0.5f, 45, c.Plane == "guzzy-127" ? 1 : 0.85f);
        }
        if (planeWas.Count > a.Crafts.Count) foreach (int id in planeWas.Keys.Where(id => !a.Crafts.Exists(c => c.Id == id)).ToList()) planeWas.Remove(id);
        var loudest = a.Crafts.Where(c => c.Moves).Select(c => (c, power: Power(c))).OrderByDescending(x => (0.25f + x.power) * Near(At(x.c.Pos, x.c.Height), 70)).Take(MostPlanes);
        foreach (var (c, power) in loudest)
        {
            bool jet = c.Plane != "guzzy-127"; var s = jet ? Find('p', c.Id, Noise.PropIdle, Noise.Turbine) : Find('p', c.Id, Noise.PropIdle, Noise.PropRun); var at = At(c.Pos, c.Height + 1);
            if (s.Ran && c.State == CraftState.Landing && c.Height <= 0 && s.At.Y > 1) { var (x, y) = Grounds.CellOf(c.Pos); if (speed <= 10) Once(a.Ground.StripAt(x, y) is { AllPaved: true } ? Noise.Squeak : Noise.Thump, at, 0.45f, 45); }
            // Coming closer sounds a little higher, going away a little lower.
            var to = ear - at; float toward = (MathF.Cos(c.Heading) * to.X + MathF.Sin(c.Heading) * to.Z) / MathF.Max(1, to.Length()) * c.Speed, bend = Mathf.Clamp(340 / (340 - toward), 0.88f, 1.14f);
            float k = Hush(speed) * Near(at, 70), run = Ease(0.13f, 0.5f, power), own = 1 + (c.Id * 37 % 11 - 5) * 0.008f; s.At = at; s.Ran = true;
            s.Voices[0].Want = k * 1.1f * (1 - run) * (jet ? 0.5f : 1); s.Voices[0].WantPitch = own * bend * (0.9f + power * 1.7f);
            s.Voices[1].Want = k * (jet ? MathF.Max(0.22f, run) : run) * (1 + 1.4f * power); s.Voices[1].WantPitch = own * bend * (jet ? 0.8f + 0.25f * power : 0.74f + 0.3f * power);
        }
    }

    // ---- Trucks, cars and the pump ----

    void Vehicles(Aerodrome a)
    {
        var moving = a.Trucks.Where(t => t.State == BuilderState.Driving).Select(t => (kind: 't', t.Id, t.Pos, pace: 0.6f, loud: 0.6f)).Concat(a.Cars.Where(c => c.State != CarState.Parked && c.Leg < c.Path.Length).Select(c => (kind: 'c', Id: c.Trip * 2 + (c.State == CarState.Going ? 1 : 0), c.Pos, pace: 0.8f, loud: 0.42f)));
        foreach (var (kind, id, pos, pace, loud) in moving.OrderByDescending(m => m.loud * Near(At(m.Pos), 38)).Take(MostVehicles))
        { var s = Find(kind, id, kind == 't' ? Noise.Pickup : Noise.Car); s.At = At(pos); s.Voices[0].Want = loud * Near(s.At, 38) * Hush(speed); s.Voices[0].WantPitch = 0.7f + 0.4f * pace + (id * 29 % 7 - 3) * 0.02f; }
        foreach (var c in a.Crafts.Where(c => c.State == CraftState.Pumping && c.FuelLeft > 0).OrderByDescending(c => Near(At(c.Pos), 22)).Take(MostPumps)) { var s = Find('f', c.Id, Noise.Pump); s.At = At(c.Pos); s.Voices[0].Want = 0.32f * Near(s.At, 22) * Hush(speed); }
        foreach (var c in a.Cars) { bool known = carWas.TryGetValue(c.Trip, out var was); carWas[c.Trip] = c.State; if (known && was != c.State && was != CarState.Going && speed <= 10) Once(Noise.Door, At(c.Pos), 0.4f, 25); }      // someone gets out, or in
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
                Once(c.what is Noise.Metal || !hit ? c.what : Hammers[luck.Next(3)], At(a.SiteOf(j)), loud * (0.75f + luck.NextSingle() * 0.25f) * (j.Kind == JobKind.Desk ? 0.4f : 1), 34);
                c.left--; c.wait = c.left > 0 ? hit ? 0.34 + luck.NextDouble() * 0.09 : 1.3 + luck.NextDouble() * 0.5 : 1.8 + luck.NextDouble() * 2.6;
            }
            crews[t.Id] = c;
        }
    }

    // ---- Birds, wind and crickets ----

    /// <summary>How much the birds sing: most around sunrise, less at midday, a little more before sunset, not at night.</summary>
    static float Song(double minute) { float h = (float)minute / 60; return Ease(4.8f, 6, h) * (1 - Ease(18.8f, 20, h)) * (0.35f + 0.65f * (1 - Ease(6.8f, 10, h)) + 0.3f * Ease(16, 18, h)); }
    static float Dark(double minute) { float h = (float)minute / 60; return MathF.Max(Ease(19, 21, h), 1 - Ease(4.2f, 5.6f, h)); }

    void Country(double minute, float dt)
    {
        // Up high there is more wind and fewer small voices. While paused the countryside carries on, a little softer.
        float high = Ease(20, 330, ear.Y), low = 1 - 0.75f * high, calm = speed == 0 ? 0.7f : 1, k = 1 - MathF.Exp(-dt / 1.6f), dark = Dark(minute);
        windLoud += ((0.2f + 0.12f * high) * (1 - 0.3f * dark) * calm - windLoud) * k; cricketsLoud += (0.26f * dark * low * calm - cricketsLoud) * k; wind.VolumeDb = Db(windLoud); crickets.VolumeDb = Db(cricketsLoud);
        if ((nextBird -= dt) > 0) return; float song = Song(minute); double d = luck.NextDouble();
        nextBird = song > 0.02f ? (1.1 + luck.NextDouble() * 4.2) / song : 9 + luck.NextDouble() * 14; if (song <= 0.02f && (dark < 0.9f || speed > 10)) return;
        var n = song <= 0.02f ? Noise.Owl : d < 0.26 ? Noise.Robin : d < 0.42 ? Noise.Whistle : d < 0.58 ? Noise.Trill : d < 0.72 ? Noise.Lark : d < 0.82 ? Noise.Dove : Noise.Chirp;
        // Somewhere around the camera, never right beside it.
        float turn = luck.NextSingle() * MathF.Tau, far = 18 + luck.NextSingle() * 60; Once(n, ear + new Vector3(MathF.Cos(turn) * far, 0, MathF.Sin(turn) * far), (n switch { Noise.Dove => 0.1f, Noise.Owl => 0.13f, Noise.Lark => 0.085f, _ => 0.075f }) * low * calm, 60, 0.92f + luck.NextSingle() * 0.16f, All);
    }
}
