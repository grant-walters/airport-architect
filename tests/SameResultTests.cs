using System.Numerics;
using AirportSim;
using Xunit;

/// <summary>
/// The simulation takes shortcuts to handle big crowds. None may change a result, not even in the last digit.
/// The plain, slow versions live here as the definition of what is right.
/// </summary>
public class SameRoutesTests
{
    static readonly int[] Dx = [1, -1, 0, 0, 1, 1, -1, -1], Dy = [0, 0, 1, -1, 1, -1, 1, -1];

    /// <summary>Follows the line tile by tile.</summary>
    static bool PlainClear(NavGrid g, int a, int b)
    {
        int W = g.W, x = a % W, y = a / W, x1 = b % W, y1 = b / W;
        int dx = Math.Abs(x1 - x), dy = Math.Abs(y1 - y), sx = Math.Sign(x1 - x), sy = Math.Sign(y1 - y);
        int err = dx - dy; dx *= 2; dy *= 2;
        for (int n = (dx + dy) / 2; ; n--)
        {
            if (!g.Walk[y * W + x]) return false;
            if (n <= 0) return true;
            if (err > 0) { x += sx; err -= dy; }
            else if (err < 0) { y += sy; err += dx; }
            else
            {
                if (!g.Walk[y * W + x + sx] || !g.Walk[(y + sy) * W + x]) return false;
                x += sx; y += sy; err += dx - dy; n--;
            }
        }
    }

    static (float[] dist, int[] way) PlainRoutes(NavGrid g, IEnumerable<int> goals)
    {
        int W = g.W, H = g.H;
        var dist = new float[W * H]; var way = new int[W * H]; var done = new bool[W * H];
        Array.Fill(dist, float.PositiveInfinity); Array.Fill(way, -1);
        var open = new PriorityQueue<int, float>(1024);
        foreach (int t in goals) if (t >= 0 && g.Walk[t]) { dist[t] = 0; way[t] = t; open.Enqueue(t, 0); }
        while (open.TryDequeue(out int t, out _))
        {
            if (done[t]) continue;
            done[t] = true;
            int tx = t % W, ty = t / W;
            if (way[t] != t && !PlainClear(g, t, way[t]))
            {
                float best = float.PositiveInfinity; int bestN = -1;
                for (int k = 0; k < 8; k++)
                {
                    int nx = tx + Dx[k], ny = ty + Dy[k];
                    if (!g.CanWalk(nx, ny) || !done[ny * W + nx]) continue;
                    if (k >= 4 && (!g.CanWalk(nx, ty) || !g.CanWalk(tx, ny))) continue;
                    float d = dist[ny * W + nx] + (k < 4 ? 1f : 1.41421f);
                    if (d < best) { best = d; bestN = ny * W + nx; }
                }
                if (bestN >= 0) { dist[t] = best; way[t] = bestN; }
            }
            int target = way[t];
            float ax = target % W, ay = target / W, ad = dist[target];
            for (int k = 0; k < 8; k++)
            {
                int nx = tx + Dx[k], ny = ty + Dy[k];
                if (!g.CanWalk(nx, ny)) continue;
                int n = ny * W + nx;
                if (done[n]) continue;
                if (k >= 4 && (!g.CanWalk(nx, ty) || !g.CanWalk(tx, ny))) continue;
                float d = ad + MathF.Sqrt((nx - ax) * (nx - ax) + (ny - ay) * (ny - ay));
                if (d < dist[n] - 1e-4f) { dist[n] = d; way[n] = target; open.Enqueue(n, d); }
            }
        }
        return (dist, way);
    }

    static NavGrid Clutter(Random rng, int w, int h, int blocks)
    {
        var g = new NavGrid(w, h);
        Array.Fill(g.Walk, true);
        for (int i = 0; i < blocks; i++)
        {
            int x = rng.Next(w), y = rng.Next(h), bw = 1 + rng.Next(8), bh = 1 + rng.Next(3);
            if (rng.Next(2) == 0) (bw, bh) = (bh, bw);
            for (int yy = y; yy < Math.Min(h, y + bh); yy++) for (int xx = x; xx < Math.Min(w, x + bw); xx++) g.Walk[yy * w + xx] = false;
        }
        return g;
    }

    [Fact]
    public void Lines_of_sight_match_walking_the_line()
    {
        var rng = new Random(1);
        int clear = 0;
        for (int round = 0; round < 60; round++)
        {
            var g = Clutter(rng, 20 + rng.Next(40), 20 + rng.Next(40), rng.Next(25));
            for (int i = 0; i < 4000; i++)
            {
                int a = rng.Next(g.Walk.Length), b = rng.Next(g.Walk.Length);
                bool plain = PlainClear(g, a, b);
                Assert.True(plain == g.Clear(a, b), $"{g.W}x{g.H} from {a} to {b}");
                if (plain) clear++;
            }
        }
        Assert.True(clear > 10000);
    }

    [Fact]
    public void Route_maps_match_the_plain_search()
    {
        var rng = new Random(2);
        for (int round = 0; round < 40; round++)
        {
            var g = Clutter(rng, 30 + rng.Next(80), 20 + rng.Next(50), rng.Next(60));
            int[] goals = [.. Enumerable.Range(0, 1 + rng.Next(6)).Select(_ => rng.Next(g.Walk.Length))];
            var (dist, way) = PlainRoutes(g, goals);
            var f = g.Build(goals);
            Assert.Equal(dist, f.Dist); Assert.Equal(way, f.Way);
            // Stopping and starting must not matter either.
            var part = g.BuildAsNeeded(goals);
            for (int i = 0; i < 200; i++)
            {
                int t = rng.Next(dist.Length);
                Assert.Equal(dist[t], part.DistFrom(t)); Assert.Equal(way[t], part.WayFrom(t));
            }
        }
    }

    [Fact]
    public void Route_maps_kept_after_building_are_the_same_as_new_ones()
    {
        var rng = new Random(3);
        var layout = Presets.Thoughtful();
        var map = new SiteMap(layout.Copy()); map.Prebuild();
        int kept = 0;
        for (int round = 0; round < 60; round++)
        {
            int x = rng.Next(Layout.W), y = rng.Next(Layout.PavementY);
            switch (rng.Next(4))
            {
                case 0: layout.Bulldoze(x, y); break;
                case 1: layout.SetTile(x, y, (Tile)rng.Next(4)); break;
                case 2: layout.SetBelt(x, y, (BeltDir)rng.Next(5)); break;
                default: layout.Place((Kind)rng.Next(10), x, y, rng.Next(4), out _); break;
            }
            var next = new SiteMap(layout.Copy(), map); next.Prebuild();
            foreach (var (goal, tiles) in next.Goals)
            {
                if (map.Goals.ContainsKey(goal) && ReferenceEquals(map.Field(goal), next.Field(goal))) kept++;
                if ((goal + round) % 9 != 0) continue;      // a sample, to keep the test quick
                var (dist, way) = PlainRoutes(next.Nav, tiles);
                Assert.Equal(dist, next.Field(goal).Dist); Assert.Equal(way, next.Field(goal).Way);
            }
            map = next;
        }
        Assert.True(kept > 1000, $"{kept} kept");
    }
}

public class SameCrowdTests
{
    /// <summary>The crowd step written out plainly: everyone is worked out from scratch every time.</summary>
    static void PlainStep(NavGrid nav, Crowd c, float dt, float[] outX, float[] outY, float[] pace, float[] faceX, float[] faceY, bool[] arrived)
    {
        const float Radius = 0.52f;
        var on = new List<int>[nav.W * nav.H];
        int Tile(int i) => nav.TileOf(c.X[i], c.Y[i]);
        for (int i = 0; i < c.High; i++)
            if (c.Mode[i] is Move.Still or Move.Follow or Move.Point && !c.Hidden[i]) (on[Tile(i)] ??= []).Add(i);
        bool Free(float x, float y) => x >= 0 && y >= 0 && nav.CanWalk((int)x, (int)y);
        for (int i = 0; i < c.High; i++)
        {
            float x = c.X[i], y = c.Y[i];
            outX[i] = x; outY[i] = y; pace[i] = c.Pace[i]; faceX[i] = c.FaceX[i]; faceY[i] = c.FaceY[i]; arrived[i] = c.Arrived[i];
            var mode = c.Mode[i];
            if (mode is Move.None or Move.Still) continue;
            float speed = c.Speed[i] * (c.Hurry[i] ? Tuning.HurryFactor : 1f), dx, dy, remaining = float.MaxValue;
            int tile = Tile(i);
            if (mode == Move.Follow)
            {
                var f = c.Field[i]!;
                int way = f.Way[tile];
                Assert.True(way >= 0, "this test keeps everyone on tiles with a route");
                if (f.Dist[tile] < 0.01f) arrived[i] = true;
                float side = ((i * 7919) % 100 / 100f - 0.5f) * 0.6f;
                dx = way % nav.W + 0.5f + side - x; dy = way / nav.W + 0.5f + side - y;
            }
            else
            {
                dx = c.Target[i].X - x; dy = c.Target[i].Y - y;
                remaining = MathF.Sqrt(dx * dx + dy * dy);
                arrived[i] = remaining < 0.3f;
            }
            float len = MathF.Sqrt(dx * dx + dy * dy);
            if (len > 1e-3f) { dx /= len; dy /= len; } else { dx = dy = 0; }
            int ahead = nav.TileOf(x + dx * 0.9f, y + dy * 0.9f), busy = (on[ahead]?.Count ?? 0) - (ahead == tile ? 1 : 0);
            if (busy > 1 && mode == Move.Follow) speed /= 1f + 0.22f * (busy - 1);
            float px = 0, py = 0;
            int cx = tile % nav.W, cy = tile / nav.W, looked = 0;
            for (int gy = Math.Max(0, cy - 1); gy <= Math.Min(nav.H - 1, cy + 1); gy++)
                for (int gx = Math.Max(0, cx - 1); gx <= Math.Min(nav.W - 1, cx + 1); gx++)
                    foreach (int j in on[gy * nav.W + gx] ?? [])
                    {
                        if (j == i || looked >= 24) continue;
                        looked++;
                        float ox = x - c.X[j], oy = y - c.Y[j], d2 = ox * ox + oy * oy;
                        if (d2 >= Radius * Radius) continue;
                        if (d2 < 1e-5f) { ox = (i & 1) == 0 ? 0.01f : -0.01f; oy = (i & 2) == 0 ? 0.01f : -0.01f; d2 = 2e-4f; }
                        float d = MathF.Sqrt(d2), push = (Radius - d) / Radius / d;
                        px += ox * push; py += oy * push;
                        if (ox * dx + oy * dy < 0) { px -= dy * 0.25f * push * d; py += dx * 0.25f * push * d; }
                    }
            float move = MathF.Min(speed * dt, remaining), weight = mode == Move.Point ? 0.5f : 1.6f;
            float mx = dx * move + px * weight * dt, my = dy * move + py * weight * dt;
            float ml = MathF.Sqrt(mx * mx + my * my), cap = speed * dt * 1.15f;
            if (ml > cap) { mx *= cap / ml; my *= cap / ml; ml = cap; }
            float tx = x + mx, ty = y + my;
            if (nav.Walk[tile]) { if (!Free(tx, y)) tx = x; if (!Free(tx, ty)) ty = y; }
            outX[i] = tx; outY[i] = ty;
            pace[i] = pace[i] * 0.7f + ml / dt * 0.3f;
            if (ml > 0.02f) { faceX[i] = faceX[i] * 0.75f + mx / ml * 0.25f; faceY[i] = faceY[i] * 0.75f + my / ml * 0.25f; }
        }
    }

    /// <summary>
    /// People walk, stand in lines, get bumped, leave and are replaced. 400 fit on one core; 4,000 use several.
    /// </summary>
    [Theory, InlineData(400, 500), InlineData(4000, 120)]
    public void The_crowd_moves_exactly_as_the_plain_version_says(int people, int steps)
    {
        var rng = new Random(people);
        int size = people > 1000 ? 100 : 40;
        var nav = new NavGrid(size, size);
        for (int y = 1; y < size - 1; y++) for (int x = 1; x < size - 1; x++) nav.Walk[y * size + x] = y % 20 != 10 || x % 12 is 4 or 5 or 6;
        int Spot() { while (true) { int t = rng.Next(nav.Walk.Length); if (nav.Walk[t]) return t; } }
        var fields = Enumerable.Range(0, 6).Select(_ => nav.Build([Spot()])).ToArray();
        var c = new Crowd(nav, people);
        void Send(int i)
        {
            // Two thirds stand somewhere and mostly stay there, as people in lines do.
            if (rng.Next(3) == 0) c.Follow(i, fields[rng.Next(6)]);
            else c.GoTo(i, nav.Center(Spot()) * 0.1f + c.Pos(i) * 0.9f is var p && nav.CanWalk((int)p.X, (int)p.Y) ? p : c.Pos(i));
        }
        for (int i = 0; i < people; i++) Send(c.Add(nav.Center(Spot()), 1.2f + rng.NextSingle()));
        float[] X = new float[people], Y = new float[people], pace = new float[people], fx = new float[people], fy = new float[people];
        var arrived = new bool[people];
        for (int step = 0; step < steps; step++)
        {
            for (int k = 0; k < people / 200; k++)
            {
                int i = rng.Next(people);
                switch (rng.Next(4))
                {
                    case 0: c.Remove(i); Send(c.Add(nav.Center(Spot()), 1.2f + rng.NextSingle())); break;
                    case 1: if (c.Mode[i] is Move.Still or Move.Point) c.Stop(i); break;
                    case 2: c.Hurry[i] = !c.Hurry[i]; break;
                    default: Send(i); break;
                }
            }
            PlainStep(nav, c, Tuning.Tick, X, Y, pace, fx, fy, arrived);
            c.Step(Tuning.Tick);
            Assert.Equal(X, c.X); Assert.Equal(Y, c.Y); Assert.Equal(pace, c.Pace); Assert.Equal(fx, c.FaceX); Assert.Equal(fy, c.FaceY); Assert.Equal(arrived, c.Arrived);
        }
    }
}
