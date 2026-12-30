using System.Numerics;

namespace AirportSim;

public sealed partial class Simulation
{
    /// <summary>Crowding and noise, spread through open space and stopped by walls. About 0 to 2.</summary>
    public float[] Noise = new float[Layout.W * Layout.H];
    float[] noiseNext = new float[Layout.W * Layout.H];
    /// <summary>0 is spotless, 1 is filthy.</summary>
    public readonly float[] Dirt = new float[Layout.W * Layout.H];

    // 1 for each open tile and 0 for the rest, and how many shares each open tile's average has.
    readonly float[] openTile = new float[Layout.W * Layout.H], shares = new float[Layout.W * Layout.H];

    void SetUpNoise()
    {
        const int W = Layout.W;
        var walk = Map.Nav.Walk;
        for (int t = 0; t < walk.Length; t++)
        {
            openTile[t] = walk[t] ? 1 : 0;
            shares[t] = 2;
            if (!walk[t]) Noise[t] = noiseNext[t] = 0;
            else if (t % W is > 0 and < W - 1 && t >= W && t < walk.Length - W)
                shares[t] = 2 + (walk[t - 1] ? 1 : 0) + (walk[t + 1] ? 1 : 0) + (walk[t - W] ? 1 : 0) + (walk[t + W] ? 1 : 0);
        }
    }

    /// <summary>
    /// Each open tile moves toward the average of itself, counted twice, and its open neighbours. Walls
    /// always hold exactly 0, so adding them changes nothing, and eight tiles can be done at once.
    /// </summary>
    static void SpreadNoise(float[] from, float[] to, float[] open, float[] shares)
    {
        const int W = Layout.W, H = Layout.H;
        for (int y = 1; y < H - 1; y++)
        {
            int t = y * W + 1, end = t + W - 2;
            for (; t <= end - Vector<float>.Count; t += Vector<float>.Count)
            {
                var sum = new Vector<float>(from, t) * 2 + new Vector<float>(from, t - 1) + new Vector<float>(from, t + 1) + new Vector<float>(from, t - W) + new Vector<float>(from, t + W);
                (sum / new Vector<float>(shares, t) * new Vector<float>(open, t)).CopyTo(to, t);
            }
            for (; t < end; t++) to[t] = (from[t] * 2 + from[t - 1] + from[t + 1] + from[t - W] + from[t + W]) / shares[t] * open[t];
        }
    }

    void StepComfort()
    {
        var walk = Map.Nav.Walk;
        for (int t = 0; t < Noise.Length; t++) Noise[t] = walk[t] ? Noise[t] * 0.8f + 0.2f * MathF.Min(3, Crowd.InTile(t)) : 0;
        for (int pass = 0; pass < 3; pass++)
        {
            SpreadNoise(Noise, noiseNext, openTile, shares);
            (Noise, noiseNext) = (noiseNext, Noise);
        }

        for (int i = 0; i < Crowd.High; i++)
        {
            if (Crowd.Mode[i] == Move.None) continue;
            ref var p = ref P[i];
            if (p.State == PState.Cleaning || Crowd.Mode[i] == Move.Scripted && p.State != PState.Seated) continue;
            int t = Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i]);
            if (Layout.Floors[0].Tiles[t] == Tile.Floor) Dirt[t] = MathF.Min(1, Dirt[t] + (p.State == PState.Seated ? 0.0002f : 0.0011f));
            p.Hunger = MathF.Min(1, p.Hunger + 0.0011f);
            p.Toilet = MathF.Min(1, p.Toilet + 0.0013f);
            float change = p.State switch
            {
                PState.Seated => 0.045f,
                PState.InLine => -0.055f - 0.0012f * MathF.Min(60, (float)Time - p.LineSince),
                PState.WaitingAtGate => -0.05f,
                _ => 0,
            };
            change -= MathF.Max(0, Noise[t] - 0.25f) * 0.12f + Dirt[t] * 0.08f;
            if (p.Hunger > 0.75f) change -= 0.04f;
            if (p.Toilet > 0.8f) change -= 0.06f;
            p.Mood = Math.Clamp(p.Mood + change, 0, 100);
        }
    }

    // ---- Cleaners look after the area the player drew ----

    readonly Dictionary<int, int> cleanerZone = [];

    void SyncCleaners()
    {
        foreach (var (who, zone) in cleanerZone.ToList())
            if (!Layout.Zones.Exists(z => z.Id == zone)) { Crowd.Remove(who); P[who].State = PState.None; cleanerZone.Remove(who); }
        foreach (var z in Layout.Zones)
        {
            int have = cleanerZone.Count(c => c.Value == z.Id);
            for (; have < z.Cleaners; have++)
            {
                int at = -1;
                for (int k = 0; k < 40 && at < 0; k++)
                { int t = Layout.At(z.X + Rng.Next(z.W), z.Y + Rng.Next(z.H)); if (Map.Nav.Walk[t]) at = t; }
                if (at < 0) break;
                int i = Crowd.Add(Map.Nav.Center(at), 1.5f);
                if (i < 0) break;
                P[i] = new Passenger { Type = PersonType.Cleaner, State = PState.Cleaning, Flight = -1, Station = -1, Seat = -1, Timer = 1 };
                cleanerZone[i] = z.Id;
            }
        }
    }

    void StepCleaner(int i, ref Passenger p)
    {
        if (Crowd.Mode[i] == Move.Follow)
        {
            if (!Crowd.Arrived[i]) return;
            Crowd.Stop(i); p.Timer = 2.5f;
        }
        int here = Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i]), hx = here % Layout.W, hy = here / Layout.W;
        p.Timer -= Tuning.Tick;
        for (int y = Math.Max(0, hy - 3); y <= Math.Min(Layout.H - 1, hy + 3); y++)
            for (int x = Math.Max(0, hx - 3); x <= Math.Min(Layout.W - 1, hx + 3); x++)
                Dirt[Layout.At(x, y)] = MathF.Max(0, Dirt[Layout.At(x, y)] - 0.03f);
        if (p.Timer > 0) return;
        var zone = Layout.Zones.Find(z => z.Id == cleanerZone.GetValueOrDefault(i));
        if (zone is null) return;
        int best = -1; float most = 0.02f;
        for (int k = 0; k < 24; k++)
        {
            int t = Layout.At(zone.X + Rng.Next(zone.W), zone.Y + Rng.Next(zone.H));
            if (Map.Nav.Walk[t] && Dirt[t] > most) { most = Dirt[t]; best = t; }
        }
        if (best < 0) { p.Timer = 2; return; }
        var f = Map.Nav.BuildAsNeeded([best]);
        if (f.Reaches(here)) Crowd.Follow(i, f); else p.Timer = 1;
    }
}
