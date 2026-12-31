using System.Numerics;

namespace AirportSim;

/// <summary>Where the back axle of a vehicle is and which way it points. An angle of 0 is east, and a quarter turn more is south.</summary>
public readonly record struct Pose(Vector2 At, float Angle)
{
    public Vector2 Face => new(MathF.Cos(Angle), MathF.Sin(Angle));
    /// <summary>Where it gets by rolling a distance (negative for backward) with the wheels held at one angle. Bend is 1 over the radius.</summary>
    public Pose Roll(float far, float bend)
    {
        if (MathF.Abs(bend) < 1e-5f) return new(At + Face * far, Angle);
        float b = Angle + far * bend;
        return new(At + new Vector2(MathF.Sin(b) - MathF.Sin(Angle), MathF.Cos(Angle) - MathF.Cos(b)) / bend, b);
    }
}

/// <summary>Sizes in metres, measured from the back axle. Middle is how far ahead the middle of the model is.</summary>
public sealed record VehicleShape(float Front, float Back, float Half, float Turn, float Middle)
{
    public static readonly VehicleShape
        FuelTruck = new(6.15f, 1.85f, 1.2f, 6.5f, 2.1f), BagCart = new(4.05f, 1.15f, 0.8f, 3.4f, 0.6f), Tug = new(3.95f, 1.05f, 1.3f, 3.8f, 1.45f),
        FireTruck = new(7.9f, 2.75f, 1.5f, 8.5f, 2.5f), Pickup = new(4.7f, 1.2f, 1.1f, 5f, 1.75f), Car = new(3.65f, 0.95f, 0.95f, 4.6f, 1.35f);
    public static VehicleShape Of(VehicleKind k) => k switch { VehicleKind.FuelTruck => FuelTruck, VehicleKind.BagCart => BagCart, _ => Tug };
}

/// <summary>What a driver has to look out for. Posts are round: light poles, and the bodies of parked planes and vehicles as rows of circles.</summary>
public sealed class DriveSpace
{
    public readonly List<(Vector2 At, float Radius)> Posts = [];
    // Posts by 8 m square, so that a full depot or a busy apron doesn't slow down every check.
    readonly Dictionary<(int, int), List<(Vector2 At, float Radius)>> near = []; int sorted;
    static int Cell(float v) => (int)MathF.Floor(v / 8);
    void Sort()
    {
        for (; sorted < Posts.Count; sorted++)
        {
            var post = Posts[sorted]; float r = post.Radius + 5.6f;      // no vehicle reaches further than this from its middle
            for (int y = Cell(post.At.Y - r); y <= Cell(post.At.Y + r); y++) for (int x = Cell(post.At.X - r); x <= Cell(post.At.X + r); x++)
            { if (!near.TryGetValue((x, y), out var l)) near[(x, y)] = l = []; l.Add(post); }
        }
    }
    /// <summary>Whether a wheel may go there.</summary>
    public Func<Vector2, bool> Open = _ => true;

    public bool Fits(VehicleShape s, Pose p)
    {
        var f = p.Face; var side = new Vector2(-f.Y, f.X); float middle = (s.Front - s.Back) / 2, half = (s.Front + s.Back) / 2;
        if (sorted < Posts.Count) Sort();
        var center = p.At + f * middle;
        if (near.TryGetValue((Cell(center.X), Cell(center.Y)), out var posts)) foreach (var (at, r) in posts)
        {
            var d = at - p.At; float x = MathF.Max(0, MathF.Abs(Vector2.Dot(d, f) - middle) - half), y = MathF.Max(0, MathF.Abs(Vector2.Dot(d, side)) - s.Half);
            if (x * x + y * y < r * r) return false;
        }
        foreach (float k in stackalloc[] { -1f, 1f })
        {
            if (!Open(p.At + f * s.Front + side * (s.Half * k)) || !Open(p.At - f * s.Back + side * (s.Half * k)) || !Open(p.At + f * middle + side * (s.Half * k))) return false;
        }
        return true;
    }
}

/// <summary>
/// The way one vehicle really drives. The simulation moves vehicles in straight lines with square corners, which is all its timing needs.
/// This turns each trip into arcs that the vehicle can steer, backing up where it must, and rolls it along so that it gets there
/// at about the same time. It only affects how things look, never the outcome of a day.
/// </summary>
public sealed class Driver(VehicleShape shape)
{
    const float Step = 0.5f, Accel = 4, Straight = 15, Bending = 6.5f, Backing = 5, Crawl = 0.8f, Shortcut = 18;      // keep to the road unless leaving it saves this many metres
    readonly List<Pose> path = []; readonly List<float> along = [], limit = []; readonly List<sbyte> gear = [];
    float s, speed, joined, held, keep; Task<Way>? plan;
    public VehicleShape Shape => shape;
    public Pose Now { get; private set; }
    public bool Backward { get; private set; }
    public Vector2 Middle => Now.At + Now.Face * shape.Middle;
    /// <summary>How far it still has to drive.</summary>
    public float Left => plan is not null ? float.MaxValue : along.Count == 0 ? 0 : along[^1] - s;
    /// <summary>Whether the last trip was planned without touching anything.</summary>
    public bool Clear { get; private set; } = true;
    public IReadOnlyList<Pose> Path => path;

    public void Put(Vector2 middle, Vector2 face)
    {
        float a = MathF.Atan2(face.Y, face.X); Now = new(middle - Vector2.Normalize(face) * shape.Middle, a);
        path.Clear(); along.Clear(); limit.Clear(); gear.Clear(); s = speed = joined = held = keep = 0; plan = null;
    }

    // ---- Rolling along ----

    /// <param name="done">How much of the newest trip the simulation has finished, from 0 to 1.</param>
    /// <param name="hurry">Raises its speed when it has to be somewhere.</param>
    /// <param name="room">How far it can go before it is too close to the vehicle ahead.</param>
    public void Advance(float dt, float done, float hurry = 1, float room = float.MaxValue)
    {
        TakePlan(); if (along.Count == 0 || dt <= 0) return;
        float target = MathF.Max(s, joined + (along[^1] - joined) * Math.Clamp(done, 0, 1)); if (plan is not null) target = MathF.Max(s, keep); float behind = target - s;
        if (room < 30)
        {   // slow down behind another vehicle, but not for ever: two that wait for each other have to get going again
            held = speed < 0.3f ? held + dt : 0; if (held > 4) { room = float.MaxValue; if (held > 6) held = 0; }
        }
        else held = 0;
        hurry *= 1 + Math.Clamp((behind - 25) / 40, 0, 1.2f);
        for (float t = dt; t > 1e-5f && s < target; t -= 0.05f)
        {
            float part = MathF.Min(t, 0.05f); speed = MathF.Min(speed + Accel * hurry * part, MathF.Min(Limit() * hurry, MathF.Sqrt(2 * Accel * MathF.Max(0, room)))); room -= speed * part; s += speed * part;
        }
        if (s >= target) { s = target; speed = MathF.Min(speed, 9); }
        Now = At(s, out bool back); Backward = back;
    }

    int Index(float d) { int i = along.BinarySearch(d); if (i < 0) i = ~i - 1; return Math.Clamp(i, 0, along.Count - 1); }
    float Limit() { int i = Index(s), j = Math.Min(i + 1, along.Count - 1); float gap = along[j] - along[i]; return MathF.Max(Crawl, gap < 1e-4f ? limit[j] : limit[i] + (limit[j] - limit[i]) * (s - along[i]) / gap); }

    Pose At(float d, out bool back)
    {
        int i = Index(d), j = Math.Min(i + 1, path.Count - 1); back = gear[j] < 0;
        float gap = along[j] - along[i], k = gap < 1e-4f ? 0 : Math.Clamp((d - along[i]) / gap, 0, 1);
        return new(Vector2.Lerp(path[i].At, path[j].At, k), path[i].Angle + (path[j].Angle - path[i].Angle) * k);
    }

    // ---- Planning a trip ----

    /// <param name="lane">The road it takes, as corner points. When empty it goes straight to the goal.</param>
    /// <param name="goal">Where its middle should end up, or null to stop where the lane ends.</param>
    /// <param name="facing">Directions it may face there.</param>
    /// <param name="cut">True when the last trip was called off, so it turns off from where it is. Otherwise it finishes that one first.</param>
    /// <param name="backIn">It may back into its place.</param>
    /// <param name="aside">Plans on another processor core, so that the picture never waits. It finishes its last trip or stops meanwhile. Needs a space that doesn't change.</param>
    public void Go(IReadOnlyList<Vector2> lane, Vector2? goal, Vector2[] facing, DriveSpace space, bool cut = false, bool backIn = false, bool aside = false)
    {
        // Keep what is left of the last trip
        keep = along.Count == 0 ? 0 : MathF.Min(plan is null ? along[^1] : keep, cut ? s + speed * speed / (2 * Accel) + 0.5f : along[^1]);
        if (keep <= s + 0.01f) keep = s;
        var from = keep <= s ? Now : At(keep, out _);
        var points = lane.ToArray(); var ways = facing.ToArray();
        Way Work()
        {
            var goals = goal is { } g ? Array.ConvertAll(ways, f => new Pose(g - f * shape.Middle, MathF.Atan2(f.Y, f.X))) : [];
            return Plan(from, Rounded(points, shape.Turn), goals, space, backIn);
        }
        plan = aside ? Task.Run(Work) : Task.FromResult(Work());
        if (!aside) TakePlan();
    }

    /// <summary>Joins a finished plan onto what is left of the last trip.</summary>
    void TakePlan()
    {
        if (plan is not { IsCompleted: true } p) return;
        var best = p.GetAwaiter().GetResult(); plan = null; Clear = best.Clear;
        var points = new List<Pose> { Now }; var gears = new List<sbyte> { 0 }; joined = 0;
        if (along.Count > 0 && keep > s + 1e-4f)
        {
            for (int i = Index(s) + 1; i < path.Count && along[i] < keep; i++) { points.Add(path[i]); gears.Add(gear[i]); }
            points.Add(At(keep, out bool back)); gears.Add((sbyte)(back ? -1 : 1)); joined = keep - s;
        }
        foreach (var (far, bend) in best.Moves) Add(far, bend, points, gears);
        Measure(points, gears);
    }

    /// <summary>
    /// How far each driver can go before getting too close to one that is ahead and going the same way.
    /// </summary>
    public static void Rooms(List<Driver> all, List<float> rooms, Nearby near)
    {
        near.Clear(all.Count); rooms.Clear(); var found = new List<int>(); for (int n = 0; n < all.Count; n++) near.Add(n, all[n].Middle);
        foreach (var a in all)
        {
            float room = float.MaxValue; rooms.Add(room); if (a.Left < 0.1f) continue;
            var d = a.Now.Face * (a.Backward ? -1 : 1); found.Clear(); near.Find(a.Middle, found); near.Find(a.Middle + d * 12, found);
            foreach (int n in found)
            {
                var b = all[n]; if (b == a || b.Left < 0.5f || Vector2.Dot(d, b.Now.Face * (b.Backward ? -1 : 1)) < 0.7f) continue;
                var gap = b.Middle - a.Middle; float ahead = Vector2.Dot(gap, d), aside = MathF.Abs(gap.X * d.Y - gap.Y * d.X);
                if (ahead > 0.1f && aside < a.Shape.Half + b.Shape.Half) room = MathF.Min(room, ahead - (a.Shape.Front + a.Shape.Back + b.Shape.Front + b.Shape.Back) / 2 - 1.5f);
            }
            rooms[^1] = room;
        }
    }

    static void Add(float far, float bend, List<Pose> points, List<sbyte> gears)
    {
        int n = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(far) / Step)); var p = points[^1];
        for (int i = 1; i <= n; i++) { points.Add(p.Roll(far * i / n, bend)); gears.Add((sbyte)(far < 0 ? -1 : 1)); }
    }

    void Measure(List<Pose> points, List<sbyte> gears)
    {
        path.Clear(); along.Clear(); limit.Clear(); gear.Clear(); s = 0; float d = 0;
        for (int i = 0; i < points.Count; i++)
        {
            float gap = i == 0 ? 0 : Vector2.Distance(points[i - 1].At, points[i].At); if (i > 0 && gap < 1e-4f) continue;
            d += gap; path.Add(points[i]); along.Add(d); gear.Add(gears[i]);
            float bend = gap < 1e-4f ? 0 : MathF.Abs(points[i].Angle - points[i - 1].Angle) / gap * shape.Turn;
            limit.Add(MathF.Min(gears[i] < 0 ? Backing : Straight, Straight + (Bending - Straight) * MathF.Min(1, bend)));
        }
        for (int i = 1; i + 1 < gear.Count; i++) if (gear[i] != gear[i + 1]) limit[i] = Crawl;       // stop to change gear
        limit[^1] = Crawl;
        for (int i = limit.Count - 2; i >= 0; i--) limit[i] = MathF.Min(limit[i], MathF.Sqrt(limit[i + 1] * limit[i + 1] + 2 * Accel * (along[i + 1] - along[i])));
    }

    sealed record Way(float Cost, List<(float Far, float Bend)> Moves, bool Clear, float Good);

    /// <summary>Joins the road, follows it and leaves it again. Short trips may skip the road.</summary>
    Way Plan(Pose from, List<Pose> road, Pose[] goals, DriveSpace space, bool backIn)
    {
        float[] offsets = [0, 3, 6, 9, 13, 18, 24, 32];
        var far = Distances(road); float length = far.Count == 0 ? 0 : far[^1];
        int Near(float d) { int i = far.BinarySearch(d); return Math.Clamp(i < 0 ? ~i : i, 0, far.Count - 1); }
        if (goals.Length == 0)
        {
            var ends = offsets.Where(o => o <= length).Select(Near).Append(road.Count - 1).Distinct().ToArray();
            var onto = Search([from], [.. ends.Select(i => road[i])], space, true, false, out _, out int end, i => 0.6f * (length - far[ends[i]]));
            return new(onto.Cost, [.. onto.Moves, .. Along(road, ends[end], road.Count - 1)], onto.Clear, onto.Good);
        }
        Way? direct = length < 45 ? Search([from], goals, space, true, backIn, out _, out _) : null;
        if (length < 1) return direct!;
        var ins = offsets.Where(o => o <= length * 0.6f).Select(Near).Distinct().ToArray();
        var join = Search([from], [.. ins.Select(i => road[i])], space, true, false, out _, out int at, i => -0.6f * far[ins[i]]);
        var outs = offsets.Where(o => far[ins[at]] + o <= length).Select(o => Near(length - o)).Where(i => i >= ins[at]).Distinct().ToArray();
        var leave = Search([.. outs.Select(i => road[i])], goals, space, false, backIn, out int off, out _, null, i => 0.6f * (far[outs[i]] - length));
        float middle = far[outs[off]] - far[ins[at]];
        var whole = new Way(join.Cost + leave.Cost + 0.6f * length, [.. join.Moves, .. Along(road, ins[at], outs[off]), .. leave.Moves], join.Clear && leave.Clear, join.Clear ? join.Good + middle + leave.Good : join.Good);
        return direct is not null && (direct.Clear && !whole.Clear || direct.Clear == whole.Clear && direct.Cost + Shortcut < whole.Cost) ? direct : whole;
    }

    static List<float> Distances(List<Pose> road) { var d = new List<float>(); float at = 0; for (int i = 0; i < road.Count; i++) { if (i > 0) at += Vector2.Distance(road[i - 1].At, road[i].At); d.Add(at); } return d; }

    static IEnumerable<(float, float)> Along(List<Pose> road, int a, int b)
    {
        for (int i = a + 1; i <= b; i++) { float d = Vector2.Distance(road[i - 1].At, road[i].At); if (d > 1e-4f) { float turn = Wrap(road[i].Angle - road[i - 1].Angle); float r = MathF.Abs(turn) < 1e-4f ? d : d * (turn / 2) / MathF.Sin(turn / 2); yield return (r, turn / r); } }
    }

    static float Wrap(float a) => a - MathF.Tau * MathF.Round(a / MathF.Tau);

    /// <summary>The road with its corners rounded to a radius the vehicle can drive, or tighter where there is no room.</summary>
    static List<Pose> Rounded(IReadOnlyList<Vector2> raw, float radius)
    {
        var p = new List<Vector2>(); foreach (var q in raw) if (p.Count == 0 || Vector2.Distance(p[^1], q) > 0.05f) p.Add(q);
        var road = new List<Pose>(); if (p.Count == 0) return road;
        if (p.Count == 1) return road;
        float Angle(int i) => MathF.Atan2(p[i + 1].Y - p[i].Y, p[i + 1].X - p[i].X);
        var at = new Pose(p[0], Angle(0)); road.Add(at);
        void Move(float far, float bend) { int n = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(far) / Step)); for (int i = 1; i <= n; i++) road.Add(at.Roll(far * i / n, bend)); at = road[^1]; }
        for (int i = 1; i < p.Count - 1; i++)
        {
            float turn = Wrap(Angle(i) - Angle(i - 1)), tan = MathF.Tan(MathF.Min(MathF.Abs(turn), 2.8f) / 2); if (MathF.Abs(turn) < 0.01f) continue;
            float room = MathF.Min(Vector2.Distance(p[i], at.At), Vector2.Distance(p[i], p[i + 1]) * (i == p.Count - 2 ? 1 : 0.5f)) * 0.98f, cut = MathF.Min(radius * tan, room), r = cut / tan;
            float straight = Vector2.Distance(at.At, p[i]) - cut; if (straight > 0.01f) Move(straight, 0);
            Move(r * MathF.Abs(turn), MathF.Sign(turn) / r); at = new(p[i] + Vector2.Normalize(p[i + 1] - p[i]) * cut, Angle(i)); road[^1] = at;
        }
        float rest = Vector2.Distance(at.At, p[^1]); if (rest > 0.01f) Move(rest, 0);
        return road;
    }

    /// <summary>
    /// Tries many ways from any of some poses to any of others: perhaps back out or make a three-point turn first, then a bend, a straight and a bend (Dubins paths),
    /// perhaps backing in at the end. Takes the cheapest that touches nothing, or the one that gets furthest before it does.
    /// </summary>
    Way Search(Pose[] starts, Pose[] ends, DriveSpace space, bool backOut, bool backIn, out int start, out int end, Func<int, float>? endCost = null, Func<int, float>? startCost = null)
    {
        float r = shape.Turn; var tries = new List<(float cost, int a, int b, float out0, float out1, float out2, int side, float in1, float in2, int inSide, int word, float wide, Vector3 parts)>();
        float reach = starts.Max(a => ends.Max(b => Vector2.Distance(a.At, b.At)));
        IEnumerable<(float, float, float, int)> Backs(bool allowed, bool three)
        {
            yield return (0, 0, 0, 1); if (!allowed) yield break;
            if (three) foreach (float first in new[] { 0.8f, 1.2f, MathF.PI / 2 }) foreach (float t in new[] { 0.8f, 1.2f, MathF.PI / 2 }) { yield return (first, 0, t, 1); yield return (first, 0, t, -1); }      // a three-point turn
            for (float d = 0; d < MathF.Min(reach + 8, 52); d += 1.5f) foreach (float t in new[] { 0f, 0.5f, 1f, MathF.PI / 2, 2.1f }) { if (t == 0) { if (d > 0) yield return (0, d, 0, 1); } else { yield return (0, d, t, 1); yield return (0, d, t, -1); } }
        }
        var outs = Backs(backOut, true).ToArray(); var insides = Backs(backIn, false).ToArray();
        for (int a = 0; a < starts.Length; a++) for (int b = 0; b < ends.Length; b++) foreach (var (o0, o1, o2, os) in outs) foreach (var (_, i1, i2, ins) in insides)
        {
            var p = starts[a].Roll(o0 * r, -os / r).Roll(-o1, 0).Roll(-o2 * r, os / r); var q = ends[b].Roll(i1, 0).Roll(i2 * r, ins / r);
            for (int w = 0; w < 8; w++) if ((w < 4 ? r : r * 2.5f) is var wide && Dubins(p, q, wide, w % 4) is { } v)      // gentle bends as well as tight ones
            {
                float back = o1 + o2 * r + i1 + i2 * r, bend = (v.X + v.Z) * wide;
                tries.Add((o0 * r + (o0 > 0 ? 6 : 0) + back * 1.8f + (o1 + o2 > 0 ? 4 : 0) + (i1 + i2 > 0 ? 4 : 0) + bend * 1.15f + v.Y + (endCost?.Invoke(b) ?? 0) + (startCost?.Invoke(a) ?? 0), a, b, o0, o1, o2, os, i1, i2, ins, w % 4, wide, v));
            }
        }
        tries.Sort((x, y) => x.cost.CompareTo(y.cost));
        Way? best = null; start = end = 0; var points = new List<Pose>(); var gears = new List<sbyte>();
        for (int n = 0; n < tries.Count && n < 600; n++)
        {
            var t = tries[n]; var (one, two) = t.word switch { 0 => (-1, -1), 1 => (1, 1), 2 => (-1, 1), _ => (1, -1) };
            List<(float, float)> moves = [];
            void Move(float far, float bend) { if (MathF.Abs(far) > 0.01f) moves.Add((far, bend)); }
            Move(t.out0 * r, -t.side / r); Move(-t.out1, 0); Move(-t.out2 * r, t.side / r); Move(t.parts.X * t.wide, one / t.wide); Move(t.parts.Y, 0); Move(t.parts.Z * t.wide, two / t.wide); Move(-t.in2 * r, t.inSide / r); Move(-t.in1, 0);
            points.Clear(); gears.Clear(); points.Add(starts[t.a]); gears.Add(0); foreach (var (far, bend) in moves) Add(far, bend, points, gears);
            float good = 0; bool clear = true;
            // It may already be touching something where it stands, and has to be let out.
            bool leaving = !space.Fits(shape, points[0]);
            for (int i = 1; i < points.Count; i++) { bool fits = space.Fits(shape, points[i]); if (fits) leaving = false; if (!fits && !leaving) { clear = false; break; } good += Vector2.Distance(points[i - 1].At, points[i].At); }
            if (best is null || clear || good > best.Good) { best = new(t.cost, moves, clear, good); start = t.a; end = t.b; }
            if (clear) break;
        }
        return best!;
    }

    /// <summary>Lengths of a bend, a straight and a bend that join two poses: left-left, right-right, left-right or right-left. Left means a falling angle here.</summary>
    static Vector3? Dubins(Pose a, Pose b, float r, int word)
    {
        // Circles beside each end, joined by a line that touches both.
        int one = word is 0 or 2 ? -1 : 1, two = word is 0 or 3 ? -1 : 1;
        Vector2 Center(Pose p, int side) => p.At + new Vector2(-p.Face.Y, p.Face.X) * (r * side);
        var c1 = Center(a, one); var c2 = Center(b, two); var d = c2 - c1; float len = d.Length(), line = MathF.Atan2(d.Y, d.X), straight;
        if (one == two) { straight = len; if (len < 1e-3f) line = a.Angle; }
        else { if (len < 2 * r) return null; straight = MathF.Sqrt(len * len - 4 * r * r); line += one * MathF.Atan2(2 * r, straight); }
        float Turn(float from, float to, int side) { float t = (to - from) * side % MathF.Tau; if (t < 0) t += MathF.Tau; return t > MathF.Tau - 1e-3f ? 0 : t; }
        return new(Turn(a.Angle, line, one), straight, Turn(line, b.Angle, two));
    }
}

/// <summary>What ground vehicles have to steer round at an airline airport, and how they stand when they arrive.</summary>
public static class Driving
{
    /// <summary>Light poles stand between the stands, on the grass side of the service road.</summary>
    public static IEnumerable<Vector2> Masts(int stands) { for (int s = -1; s < stands; s++) yield return new(Layout.StandX(0) + 20 + s * 40, -8.6f); }

    /// <summary>
    /// Where a vehicle stands at the depot: side by side with their noses to the grass, so that each can come and go past the others.
    /// The simulation keeps its own, tighter spots, a few metres away. With more than ten vehicles a second row fills up nearer the road.
    /// </summary>
    public static Vector2 Bay(int n) => new(n / 10 % 2 == 0 ? -23.5f : -14f, 3.4f + n % 10 * 3.7f);
    /// <summary>The road between two places, as corner points, starting and ending on the road.</summary>
    public static List<Vector2> Lane(Vector2 from, Vector2 to)
    {
        static Vector2 Gate(Vector2 p) => p.X < -9 && p.Y > 0 ? new(-9, MathF.Max(p.Y, 5)) : p;      // the depot opens onto the west road
        var v = new Vehicle { Pos = Gate(from) }; ServiceRoad.Drive(v, Gate(to)); return v.Route.GetRange(0, v.Route.Count - 1);
    }

    /// <summary>Ways a vehicle may face when it stops: nose to the plane, along the road beside a room, or nose in at the depot.</summary>
    public static Vector2[] Facing(Vector2 to) => to.Y < -7 ? [new(0, -1)] : to.X < -8 ? [new(-1, 0)] : to.X is < -1 or > Layout.W + 1 ? [new(0, -1), new(0, 1)] : [new(-1, 0), new(1, 0)];
}
