using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AirportGame;

public enum Noise { PropIdle, PropRun, Turbine, JetIdle, JetRun, Pickup, Car, Pump, Grass, Leaves, Cricket, Rain, Drops, Roof, Gale, Starter, Stop, Squeak, Thump, Door, Hammer1, Hammer2, Hammer3, Metal, Saw, Shovel1, Shovel2, Tamp, Robin, Whistle, Trill, Lark, Dove, Chirp, Owl, Crack, Slam, Roll1, Roll2, Roll3, Far1, Far2, Far3, Gravel }

/// <summary>
/// Works out every airfield sound from sine waves and random noise, so the game holds no recordings and no sound files.
/// It knows nothing about Godot. Loops have no seam: whatever runs past the end carries on at the start.
/// How each one is built is a guess at what the real thing sounds like. The engine and propeller speeds are typical real ones.
/// </summary>
public static class SoundMaker
{
    public const int Rate = 44100;
    /// <summary>Loops play round and round. Stereo ones hold left and right in turn.</summary>
    public sealed record Clip(float[] Data, bool Loop, bool Stereo)
    {
        /// <summary>The same as 16-bit samples, which is what the audio engine takes.</summary>
        public byte[] Samples { get; } = Pack(Data);
        static byte[] Pack(float[] d) { var b = new byte[d.Length * 2]; for (int i = 0; i < d.Length; i++) { short s = (short)(Math.Clamp(d[i], -1, 1) * short.MaxValue); b[i * 2] = (byte)s; b[i * 2 + 1] = (byte)(s >> 8); } return b; }
    }

    static Task<Dictionary<Noise, Clip>>? all;
    /// <summary>Made once, on other cores, the first time somebody needs them.</summary>
    public static Task<Dictionary<Noise, Clip>> All => all ??= AirportSim.Background.Run(() =>
    {
        var kinds = Enum.GetValues<Noise>(); var made = new Clip[kinds.Length]; Parallel.For(0, kinds.Length, i => { if (!AirportSim.Background.Leaving) made[i] = Make(kinds[i]); });
        var d = new Dictionary<Noise, Clip>(); for (int i = 0; i < kinds.Length; i++) d[kinds[i]] = made[i]; return d;
    });

    public static Clip Make(Noise n)
    {
        var r = new Random(100 + (int)n);
        return n switch
        {
            Noise.PropIdle => Loop(Engine(r, 900, 4, 2, rough: 0.3f, thump: 95, air: 0.9f, buzz: 0.25f), 2600),
            Noise.PropRun => Loop(Engine(r, 2400, 4, 2, rough: 0.12f, thump: 150, air: 0.55f, buzz: 0.8f), 3600),
            Noise.Turbine => Loop(Turbine(r), 7000), Noise.JetIdle => Loop(Jet(r, 0.16f, 0.35f), 8000), Noise.JetRun => Loop(Jet(r, 0.05f, 1.6f), 5500),
            Noise.Pickup => Loop(Wheels(r, 44, 0.16f), 1100), Noise.Car => Loop(Wheels(r, 58, 0.09f), 1200),
            Noise.Pump => Loop(PumpHum(r), 1800), Noise.Gravel => Loop(Stones(r), 2000),
            Noise.Grass => Air(r, 420, 90, 0.10f), Noise.Leaves => Air(r, 2100, 700, 0.16f), Noise.Cricket => Cricket(r),
            Noise.Rain => Loop(Shower(r, 0, 0, 0.9f), 7000), Noise.Drops => Loop(Shower(r, 130, 1700, 0.05f), 6500), Noise.Roof => Loop(Shower(r, 260, 820, 0.12f), 5200), Noise.Gale => Gale(r),
            Noise.Crack => Shot(Crack(r)), Noise.Slam => Shot(Slam(r)), Noise.Roll1 => Shot(Roll(r, 6.5f, 7)), Noise.Roll2 => Shot(Roll(r, 8, 9)), Noise.Roll3 => Shot(Roll(r, 5, 5)),
            Noise.Far1 => Shot(Rumble(r, 13, 9)), Noise.Far2 => Shot(Rumble(r, 15, 11)), Noise.Far3 => Shot(Rumble(r, 11, 7)),
            Noise.Starter => Shot(Starter(r)), Noise.Stop => Shot(Stop(r)), Noise.Squeak => Shot(Squeak(r)), Noise.Thump => Shot(Thump(r)), Noise.Door => Shot(Door(r)),
            Noise.Hammer1 => Shot(Knock(r, 410, 1)), Noise.Hammer2 => Shot(Knock(r, 465, 0.9f)), Noise.Hammer3 => Shot(Knock(r, 365, 1.1f)), Noise.Metal => Shot(Metal(r)),
            Noise.Saw => Shot(Saw(r)), Noise.Shovel1 => Shot(Shovel(r, 0.26f)), Noise.Shovel2 => Shot(Shovel(r, 0.34f)), Noise.Tamp => Shot(Tamp(r)),
            _ => Shot(Voice(n, r)),
        };
    }

    // ---- Small tools ----

    static float[] Room(float seconds) => new float[(int)(seconds * Rate)];
    static float Rand(Random r) => r.NextSingle() * 2 - 1;
    static float Sin(double turns) => (float)Math.Sin(turns * Math.Tau);
    static float[] Hiss(Random r, int n) { var b = new float[n]; for (int i = 0; i < n; i++) b[i] = Rand(r); return b; }

    enum Pass { Low, High, Band }
    /// <summary>A two-pole filter. Round it twice for a loop, so that the end already leads into the start.</summary>
    static float[] Filter(float[] x, Pass kind, float hz, float q = 0.7f, bool loop = false)
    {
        double w = Math.Tau * hz / Rate, c = Math.Cos(w), a = Math.Sin(w) / (2 * q), a0 = 1 + a, b0, b1, b2;
        (b0, b1, b2) = kind switch { Pass.Low => ((1 - c) / 2, 1 - c, (1 - c) / 2), Pass.High => ((1 + c) / 2, -(1 + c), (1 + c) / 2), _ => (a, 0, -a) };
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0; var y = new float[x.Length];
        for (int round = loop ? 0 : 1; round < 2; round++) for (int i = 0; i < x.Length; i++) { double v = (b0 * x[i] + b1 * x1 + b2 * x2 + 2 * c * y1 - (1 - a) * y2) / a0; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = (float)v; }
        return y;
    }
    static void Mix(float[] to, float[] from, float loud, int at = 0) { for (int i = 0; i < from.Length && at + i < to.Length; i++) to[at + i] += from[i] * loud; }

    /// <summary>Evens out loudness by what the ear and small speakers pick up, which leaves out the deepest part.</summary>
    static float[] Even(float[] b, float rms)
    {
        double sum = 0; foreach (float v in Filter(b, Pass.High, 160)) sum += v * v; float k = rms / MathF.Max(1e-6f, (float)Math.Sqrt(sum / b.Length)), top = 0;
        foreach (float v in b) top = MathF.Max(top, MathF.Abs(v * k)); if (top > 0.95f) k *= 0.95f / top;
        for (int i = 0; i < b.Length; i++) b[i] *= k; return b;
    }
    static Clip Loop(float[] b, float soften) => new(Even(Filter(Filter(b, Pass.Low, soften, 0.6f, true), Pass.High, 45, 0.7f, true), 0.13f), true, false);
    /// <summary>A sound that plays once, as loud as it goes, with its ends faded so that it never clicks.</summary>
    static Clip Shot(float[] b)
    {
        float top = 1e-6f; foreach (float v in b) top = MathF.Max(top, MathF.Abs(v)); int fade = Rate / 50;
        for (int i = 0; i < b.Length; i++) b[i] *= 0.9f / top * MathF.Min(1, i / 40f) * MathF.Min(1, (b.Length - 1 - i) / (float)fade);
        return new(b, false, false);
    }

    // ---- Engines ----

    /// <summary>One bang in a cylinder: a low thump and a puff, dying away. In a loop it runs on over the end.</summary>
    static void Bang(float[] b, double at, float loud, float hz, float die, float puff, Random r, bool loop = true)
    {
        int from = (int)(at * Rate), n = (int)(Rate * 7 / die); float soft = 0;
        for (int i = 0; i < n; i++)
        {
            int k = from + i; if (k >= b.Length) { if (!loop) return; k %= b.Length; }
            float t = i / (float)Rate; soft += (Rand(r) - soft) * 0.22f;
            b[k] += loud * MathF.Exp(-t * die) * MathF.Min(1, i / 30f) * (Sin(hz * t * (1 - t * 3)) + 0.45f * Sin(hz * 2.7 * t) + puff * soft);
        }
    }

    /// <summary>A piston engine with a propeller. Every cylinder is a little different, which is what makes it sound alive.</summary>
    static float[] Engine(Random r, float rpm, int cylinders, int blades, float rough, float thump, float air, float buzz)
    {
        const int seconds = 4; var b = Room(seconds); double turn = 60.0 / rpm, gap = turn * 2 / cylinders; int bangs = (int)Math.Round(seconds / gap); float[] each = new float[cylinders]; for (int i = 0; i < cylinders; i++) each[i] = 1 - r.NextSingle() * rough * 1.6f;
        for (int i = 0; i < bangs; i++) Bang(b, i * gap + Math.Max(0, Rand(r) * gap * rough * 0.12), each[i % cylinders] * (1 + Rand(r) * rough * 0.5f), thump * (1 + Rand(r) * 0.04f), 18 + rpm / 34, 1.5f, r);
        // The propeller: a buzz at the speed the blades go by, and air that comes and goes with them.
        double pass = blades / turn; var wash = Filter(Filter(Hiss(r, b.Length), Pass.Band, 620, 0.5f, true), Pass.Low, 2400, 0.7f, true);
        for (int i = 0; i < b.Length; i++)
        {
            double t = i / (double)Rate, p = t * pass; float slow = 1 + 0.08f * Sin(t / seconds * 3) + 0.06f * Sin(t / seconds * 7), v = 0;
            for (int h = 1; h <= 12; h++) v += Sin(p * h + h * h * 0.13) * MathF.Pow(h, -0.7f);
            b[i] += buzz * v * slow * 0.55f + air * wash[i] * 2.2f * (0.55f + 0.45f * Sin(p)) * slow;
        }
        return b;
    }

    /// <summary>A turboprop: three smooth blades, a rush of air and a faint whine.</summary>
    static float[] Turbine(Random r)
    {
        const int seconds = 4; var b = Room(seconds); var rush = Filter(Filter(Hiss(r, b.Length), Pass.Band, 1500, 0.45f, true), Pass.Low, 5000, 0.7f, true);
        for (int i = 0; i < b.Length; i++)
        {
            double t = i / (double)Rate, p = t * 90; float v = 0, slow = 1 + 0.07f * Sin(t / seconds * 5); for (int h = 1; h <= 9; h++) v += Sin(p * h + h * h * 0.21) * MathF.Pow(h, -1.15f);
            float sway = 0.35f * Sin(t / seconds * 2); b[i] = v * 0.7f * slow + rush[i] * 1.5f * (0.8f + 0.2f * Sin(p)) + 0.045f * Sin(2750 * t + sway) + 0.022f * Sin(4125 * t + sway * 1.5);
        }
        return b;
    }

    /// <summary>A jet: a fan's whine over rushing air, and a deep roar at full power.</summary>
    static float[] Jet(Random r, float whine, float roar)
    {
        const int seconds = 6; var b = Room(seconds); var rush = Filter(Filter(Hiss(r, b.Length), Pass.Band, 1100, 0.4f, true), Pass.Low, 4500, 0.7f, true); var deep = Filter(Filter(Hiss(r, b.Length), Pass.Low, 260, 0.6f, true), Pass.High, 60, 0.7f, true);
        for (int i = 0; i < b.Length; i++)
        {   // the roar is uneven, which is what makes it sound powerful
            double t = i / (double)Rate, k = t / seconds; float rough = 1 + 0.12f * Sin(k * 31) + 0.1f * Sin(k * 47 + 0.2) + 0.08f * Sin(k * 73 + 0.6), sway = 0.6f * Sin(k * 2);
            b[i] = rush[i] * rough + deep[i] * roar * 2.2f * rough + whine * (0.5f * Sin(1850 * t + sway) + 0.3f * Sin(2775 * t + sway * 1.5) + 0.12f * Sin(925 * t + sway * 0.5));
        }
        return b;
    }

    /// <summary>A car or pickup going by: mostly the soft rush of its tyres, over an engine that hums and doesn't knock. All its tones fit the loop.</summary>
    static float[] Wheels(Random r, float hz, float engine)
    {
        const int seconds = 6; var b = Room(seconds); var h = Hiss(r, b.Length); Mix(b, Filter(Filter(h, Pass.Band, 330, 0.5f, true), Pass.Low, 900, 0.6f, true), 1.5f); Mix(b, Filter(h, Pass.Band, 130, 0.7f, true), 1.2f);
        for (int i = 0; i < b.Length; i++) { double t = i / (double)Rate; float sway = 1 + 0.12f * Sin(t / 3) + 0.08f * Sin(t * 5 / 6 + 0.4); b[i] = b[i] * sway + engine * (1 + 0.15f * Sin(t * 4 / 3)) * (Sin(hz * t) + 0.55f * Sin(hz * 2 * t + 0.1 * Math.Sin(t * Math.Tau / 2)) + 0.18f * Sin(hz * 3 * t)); }
        return b;
    }
    /// <summary>Small stones under tyres: many soft little crunches. From afar this would just be static, so it is its own sound and only carries a little way.</summary>
    static float[] Stones(Random r)
    {
        const int seconds = 6; var b = Room(seconds); var click = new float[b.Length]; for (int i = 0; i < seconds * 1500; i++) click[r.Next(click.Length)] += Rand(r) * (0.4f + 0.6f * r.NextSingle());
        Mix(b, Filter(Filter(click, Pass.Band, 780, 0.6f, true), Pass.Low, 1600, 0.6f, true), 7); return b;
    }

    static float[] PumpHum(Random r)
    {
        var b = Room(2); for (int i = 0; i < b.Length; i++) { double t = i / (double)Rate; b[i] = (Sin(120 * t) + 0.6f * Sin(240 * t) + 0.35f * Sin(360 * t) + 0.12f * Sin(29 * 12 * t)) * (1 + 0.1f * Sin(8 * t)); }
        Mix(b, Filter(Hiss(r, b.Length), Pass.Band, 700, 0.8f, true), 0.9f); return b;
    }

    static float[] Starter(Random r)
    {
        var b = Room(1.5f); var grind = Filter(Hiss(r, b.Length), Pass.Band, 900, 1.2f);
        for (int i = 0; i < b.Length; i++) { float t = i / (float)Rate, on = MathF.Min(1, t * 20) * MathF.Min(1, MathF.Max(0, (0.95f - t) * 12)), load = 0.55f + 0.45f * Sin(7.5 * t); b[i] = on * load * (0.35f * Sin(310 * t + 0.5 * Sin(7.5 * t)) + 0.16f * Sin(620 * t) + grind[i] * 0.8f); }
        double at = 0.72; for (int i = 0; i < 16; i++) { Bang(b, at, 0.5f + r.NextSingle() * 0.6f, 100, 42, 1.7f, r, false); at += 0.075 - i * 0.0025 + r.NextSingle() * 0.018; }      // it catches
        return b;
    }
    static float[] Stop(Random r) { var b = Room(1.3f); double at = 0; for (int i = 0; i < 15; i++) { Bang(b, at, 0.9f * MathF.Pow(0.87f, i), 92 - i * 2, 40, 1.4f, r, false); at += 0.036 + i * i * 0.00085; } return b; }

    // ---- Knocks and scrapes ----

    static void Ring(float[] b, float from, float loud, float die, params float[] hz) { for (int i = (int)(from * Rate); i < b.Length; i++) { float t = i / (float)Rate - from, v = 0; for (int k = 0; k < hz.Length; k++) v += Sin(hz[k] * t) * MathF.Exp(-t * die * (1 + k * 0.7f)) / (1 + k * 0.6f); b[i] += v * loud; } }
    static void Puff(float[] b, Random r, float from, float seconds, float loud, float hz, float q, float rise = 0.004f)
    {
        var h = Filter(Hiss(r, (int)(seconds * Rate)), Pass.Band, hz, q); for (int i = 0; i < h.Length; i++) { float t = i / (float)Rate; h[i] *= MathF.Min(1, t / rise) * MathF.Pow(1 - i / (float)h.Length, 2); }
        Mix(b, h, loud, (int)(from * Rate));
    }
    static float[] Squeak(Random r) { var b = Room(0.42f); Puff(b, r, 0, 0.17f, 2.2f, 1250, 5, 0.012f); Puff(b, r, 0.05f, 0.2f, 1.4f, 960, 6, 0.02f); Ring(b, 0.01f, 0.22f, 26, 88, 150); return b; }
    static float[] Thump(Random r) { var b = Room(0.6f); Ring(b, 0, 0.9f, 20, 84, 138); Puff(b, r, 0, 0.5f, 1.6f, 620, 0.6f, 0.02f); Ring(b, 0.13f, 0.4f, 24, 92, 160); return b; }
    static float[] Door(Random r) { var b = Room(0.32f); Ring(b, 0, 0.9f, 32, 118, 205, 330); Puff(b, r, 0, 0.07f, 1.3f, 900, 0.8f); Puff(b, r, 0.035f, 0.05f, 0.6f, 2100, 1); return b; }
    static float[] Knock(Random r, float hz, float size) { var b = Room(0.22f); Ring(b, 0, 0.8f, 42 / size, hz, hz * 2.31f, hz * 3.9f); Puff(b, r, 0, 0.03f, 1.6f, 1900, 0.6f, 0.0005f); Ring(b, 0, 0.45f, 30, 150); return b; }
    static float[] Metal(Random r) { var b = Room(0.5f); Ring(b, 0, 0.5f, 11, 1130, 1790, 2870); Ring(b, 0, 0.6f, 45, 420); Puff(b, r, 0, 0.02f, 0.9f, 2600, 0.7f, 0.0005f); return b; }
    static float[] Saw(Random r)
    {
        var b = Room(1.5f); float at = 0.02f; for (int i = 0; i < 5; i++) { bool push = i % 2 == 0; float len = push ? 0.25f : 0.2f; var h = Filter(Hiss(r, (int)(len * Rate)), Pass.Band, push ? 2100 : 2700, 1.1f); for (int k = 0; k < h.Length; k++) { float x = k / (float)h.Length; h[k] *= MathF.Sin(x * MathF.PI) * (0.7f + 0.3f * Sin(k / (double)Rate * 95)); } Mix(b, h, push ? 1 : 0.55f, (int)(at * Rate)); at += len + 0.04f; }
        return b;
    }
    static float[] Shovel(Random r, float stroke)
    {
        var b = Room(1.15f); var h = Filter(Hiss(r, (int)(stroke * Rate)), Pass.Band, 1400, 0.8f); for (int k = 0; k < h.Length; k++) { float x = k / (float)h.Length; h[k] *= x * x * MathF.Min(1, (1 - x) * 8) * (0.6f + 0.4f * r.NextSingle()); } Mix(b, h, 1.5f);
        var fall = new float[(int)(0.42f * Rate)]; for (int i = 0; i < 90; i++) { float x = r.NextSingle(); fall[(int)(x * x * (fall.Length - 1))] += Rand(r) * (1 - x) * 9; }      // earth landing on the heap
        Mix(b, Filter(fall, Pass.Band, 1000, 0.7f), 1, (int)((stroke + 0.28f) * Rate)); Ring(b, stroke + 0.29f, 0.12f, 30, 105); return b;
    }
    static float[] Tamp(Random r) { var b = Room(1.6f); for (int i = 0; i < 17; i++) { float at = 0.02f + i * 0.082f, k = MathF.Min(1, (i + 1) / 4f) * MathF.Min(1, (17 - i) / 4f); Ring(b, at, 0.55f * k, 45, 98, 190); Puff(b, r, at, 0.05f, 0.9f * k, 480, 0.7f); } return b; }

    // ---- Countryside ----

    /// <summary>Moving air, for one place: low over grass, higher in leaves. The gusts are added while playing, because they travel.</summary>
    static Clip Air(Random r, float hz, float floor, float flutter)
    {
        const int seconds = 8; var b = Filter(Filter(Hiss(r, seconds * Rate), Pass.Band, hz, 0.45f, true), Pass.High, floor, 0.7f, true);
        for (int i = 0; i < b.Length; i++) { double t = i / (double)b.Length; b[i] *= 1 + flutter * (Sin(t * 11) + Sin(t * 17 + 0.3) + Sin(t * 29 + 0.7)); }
        return new(Even(Filter(b, Pass.Low, hz * 2.2f, 0.7f, true), 0.1f), true, false);
    }

    /// <summary>One cricket. The game puts several about in the grass, each at its own pitch and pace.</summary>
    static Clip Cricket(Random r)
    {
        const int seconds = 6, times = 9; var b = Room(seconds);
        for (int k = 0; k < times; k++) for (int p = 0; p < 3; p++)
        {
            int from = (int)((k + Rand(r) * 0.05f + 0.1f) * b.Length / times + p * 0.034 * Rate), len = (int)(0.022f * Rate);
            for (int i = 0; i < len; i++) b[(from + i) % b.Length] += Sin(4200.0 * i / Rate) * MathF.Pow(MathF.Sin(i / (float)len * MathF.PI), 1.5f);
        }
        return new(Even(b, 0.09f), true, false);
    }

    // ---- Weather ----

    /// <summary>Rain on one patch of ground or roof: a steady rush, and single drops that can be told apart.</summary>
    static float[] Shower(Random r, int drops, float ring, float rush)
    {
        const int seconds = 6; var b = Room(seconds); var h = Filter(Filter(Hiss(r, b.Length), Pass.High, 500, 0.6f, true), Pass.Low, 4200, 0.6f, true); Mix(b, h, rush);
        for (int i = 0; i < drops * seconds; i++)
        {   // each drop is a tiny knock, and larger ones are lower
            float size = r.NextSingle(), hz = ring * (1.6f - size * 0.9f) * (0.9f + r.NextSingle() * 0.2f), loud = 0.1f + 0.5f * size * size * size, die = 260 - size * 120; int from = r.Next(b.Length), n = (int)(Rate * 6 / die);
            for (int k = 0; k < n; k++) { float t = k / (float)Rate; b[(from + k) % b.Length] += loud * MathF.Exp(-t * die) * MathF.Min(1, k / 12f) * (Sin(hz * t) + 0.4f * Rand(r)); }
        }
        return b;
    }

    /// <summary>Strong wind: a hollow rush whose pitch wanders. No pure whistle, which gets tiring.</summary>
    static Clip Gale(Random r)
    {
        const int seconds = 12; var h = Hiss(r, seconds * Rate); var low = Filter(Filter(h, Pass.Band, 240, 0.8f, true), Pass.Band, 260, 0.6f, true); var high = Filter(Filter(h, Pass.Band, 520, 1.6f, true), Pass.Low, 1500, 0.7f, true); var b = new float[h.Length];
        for (int i = 0; i < b.Length; i++) { double t = i / (double)b.Length; float sway = 0.5f + 0.3f * Sin(t * 2) + 0.2f * Sin(t * 5 + 0.3); b[i] = low[i] * 1.5f * (1.1f - 0.4f * sway) + high[i] * (0.3f + 0.7f * sway); }
        return new(Even(b, 0.1f), true, false);
    }

    /// <summary>The first sharp part of close thunder.</summary>
    static float[] Crack(Random r)
    {
        var b = Room(1.6f); float at = 0.01f; for (int i = 0; i < 9; i++) { Puff(b, r, at, 0.1f + 0.05f * i, 1.8f * MathF.Pow(0.8f, i), 1500 - i * 130, 0.5f, 0.0015f); at += 0.018f + r.NextSingle() * 0.05f; }
        Puff(b, r, 0.05f, 1.4f, 2.4f, 210, 0.6f, 0.03f); return b;
    }

    /// <summary>
    /// The blow that thunder lands before it rolls away: a few heavy booms almost on top of each other. Driving them hard fills in
    /// overtones, so that speakers too small for the deepest part still pass on the weight.
    /// </summary>
    static float[] Slam(Random r)
    {
        var b = Room(3.6f); Puff(b, r, 0.01f, 0.35f, 1.5f, 520, 0.6f, 0.004f); Puff(b, r, 0.015f, 1.5f, 3f, 105, 0.8f, 0.012f); Puff(b, r, 0.2f, 1.6f, 2.2f, 150, 0.7f, 0.02f); Puff(b, r, 0.52f, 2.2f, 2f, 85, 0.8f, 0.04f); Puff(b, r, 0.95f, 2.5f, 1.1f, 120, 0.7f, 0.08f);
        float top = 1e-6f; foreach (float v in b) top = MathF.Max(top, MathF.Abs(v)); for (int i = 0; i < b.Length; i++) b[i] = MathF.Tanh(b[i] / top * 3.2f);
        return Filter(Filter(b, Pass.Low, 1400), Pass.High, 38);
    }

    /// <summary>Rolling thunder: the same flash heard from many places along it, one after another, each a dull boom.</summary>
    static float[] Roll(Random r, float seconds, int booms)
    {
        var b = Room(seconds); for (int i = 0; i < booms; i++) { float x = i / (float)booms, at = x * seconds * 0.6f + r.NextSingle() * 0.3f, len = 1.2f + r.NextSingle() * 1.3f; if (at + len > seconds) len = seconds - at; Puff(b, r, at, len, (0.5f + r.NextSingle()) * (1 - x * 0.75f) * MathF.Min(1, 0.5f + i * 0.5f), 120 + r.NextSingle() * 130, 0.7f, 0.09f + r.NextSingle() * 0.15f); }
        return Filter(Filter(b, Pass.Low, 900), Pass.High, 45);
    }

    /// <summary>
    /// Thunder from kilometres away. The air has taken everything sharp out of it: it swells in, rolls up and down as sound from farther along
    /// the flash arrives, and comes back from the hills again and again, each time later, softer and duller.
    /// </summary>
    static float[] Rumble(Random r, float seconds, int swells)
    {
        var b = Room(seconds); float spread = seconds * 0.42f;
        for (int i = 0; i < swells; i++)
        {
            float x = i / (float)swells, len = 2.2f + r.NextSingle() * 2.2f, loud = (0.25f + 1.3f * MathF.Pow(r.NextSingle(), 1.5f)) * (i == 0 ? 0.5f : 1 - 0.6f * x);
            Puff(b, r, x * spread + r.NextSingle() * 0.4f, len, loud, 62 + r.NextSingle() * 75, 0.7f, 0.45f + r.NextSingle() * 0.5f);
        }
        var dry = Filter(b, Pass.Low, 260); var hills = Filter(dry, Pass.Low, 170); var wet = (float[])dry.Clone();
        for (int i = 0; i < 16; i++) { float late = 0.35f + 5.2f * MathF.Pow((i + r.NextSingle()) / 16, 1.3f); Mix(wet, hills, 0.36f * MathF.Exp(-late * 0.35f), (int)(late * Rate)); }
        float top = 1e-6f; foreach (float v in wet) top = MathF.Max(top, MathF.Abs(v));
        for (int i = 0; i < wet.Length; i++) { float left = 1 - i / (float)wet.Length; wet[i] = MathF.Tanh(wet[i] / top * 1.2f) * MathF.Min(1, left * 3); }
        return Filter(Filter(wet, Pass.Low, 420), Pass.High, 34);
    }

    /// <summary>A whistled note that slides from one pitch to another, with an optional quick wobble.</summary>
    static float Note(float[] b, float at, float len, float from, float to, float loud = 1, float wobble = 0, float rate = 0, float over = 0.12f)
    {
        double turn = 0; int start = (int)(at * Rate), n = (int)(len * Rate);
        for (int i = 0; i < n && start + i < b.Length; i++)
        {
            float x = i / (float)n, hz = from + (to - from) * x + wobble * Sin(rate * i / Rate); turn += hz / Rate; float shape = MathF.Min(1, x * 6) * MathF.Min(1, (1 - x) * 3.5f); shape *= shape;
            b[start + i] += loud * shape * (Sin(turn) + over * Sin(turn * 2));
        }
        return at + len;
    }

    static float[] Voice(Noise n, Random r)
    {
        var b = Room(3.2f); float t = 0.02f;
        switch (n)
        {
            case Noise.Robin: foreach (var (a, c, w) in new[] { (2100f, 2700f, 160f), (2900f, 2300f, 120f), (2200f, 2500f, 220f), (3000f, 2450f, 90f), (2050f, 2650f, 180f), (2750f, 2250f, 120f) }) t = Note(b, t, 0.2f + r.NextSingle() * 0.08f, a, c, 0.8f + r.NextSingle() * 0.2f, w, 24) + 0.13f + r.NextSingle() * 0.12f; break;
            case Noise.Whistle: t = Note(b, t, 0.42f, 3850, 3800, 1, 0, 0, 0.03f) + 0.09f; t = Note(b, t, 0.24f, 3400, 3380, 0.85f, 0, 0, 0.03f) + 0.03f; Note(b, t, 0.26f, 3390, 3340, 0.8f, 0, 0, 0.03f); break;
            case Noise.Trill: for (int i = 0; i < 3; i++) t = Note(b, t, 0.09f, 3300, 3700, 0.7f) + 0.14f; for (int i = 0; i < 13; i++) t = Note(b, t, 0.042f, 4500, 3700, 0.75f - i * 0.03f) + 0.022f; break;
            case Noise.Lark: foreach (var (a, c, l) in new[] { (3150f, 3000f, 0.3f), (3750f, 3300f, 0.26f), (2850f, 2750f, 0.2f), (3300f, 2550f, 0.22f), (2650f, 2100f, 0.34f) }) t = Note(b, t, l, a, c, 0.9f, 0, 0, 0.06f) + 0.05f; break;
            case Noise.Dove: t = Note(b, t, 0.34f, 430, 560, 0.6f, 0, 0, 0.1f); t = Note(b, t - 0.05f, 0.4f, 580, 450, 1, 0, 0, 0.1f) + 0.22f; for (int i = 0; i < 3; i++) t = Note(b, t, 0.36f, 465, 440, 0.8f - i * 0.08f, 0, 0, 0.1f) + 0.2f; break;
            case Noise.Chirp: for (int i = 0; i < 3; i++) t = Note(b, t, 0.07f, 3000 + r.Next(400), 4300, 0.8f) + 0.12f + r.NextSingle() * 0.1f; break;
            default: t = Note(b, t, 0.3f, 330, 325, 0.8f) + 0.28f; t = Note(b, t, 0.16f, 330, 330, 0.7f) + 0.09f; t = Note(b, t, 0.42f, 340, 322, 1) + 0.3f; Note(b, t, 0.42f, 332, 315, 0.85f); break;
        }
        return b;
    }
}
