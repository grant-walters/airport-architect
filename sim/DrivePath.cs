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
        FuelTruck = new(6.15f, 1.85f, 1.2f, 7.2f, 2.1f), BagCart = new(4.05f, 1.15f, 0.8f, 3.4f, 0.6f), Tug = new(3.95f, 1.05f, 1.3f, 3.8f, 1.45f),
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
            var post = Posts[sorted]; float r = post.Radius + 5.6f + Roomy;      // no vehicle reaches further than this from its middle
            for (int y = Cell(post.At.Y - r); y <= Cell(post.At.Y + r); y++) for (int x = Cell(post.At.X - r); x <= Cell(post.At.X + r); x++)
            { if (!near.TryGetValue((x, y), out var l)) near[(x, y)] = l = []; l.Add(post); }
        }
    }
    /// <summary>Drivers like to keep this much more away from things, in metres, when there is a way to.</summary>
    public const float Roomy = 0.65f;
    /// <summary>Whether a wheel may go there.</summary>
    public Func<Vector2, bool> Open = _ => true;

    /// <param name="extra">More distance to keep from things, up to <see cref="Roomy"/>.</param>
    public bool Fits(VehicleShape s, Pose p, float extra = 0)
    {
        var f = p.Face; var side = new Vector2(-f.Y, f.X); float middle = (s.Front - s.Back) / 2, half = (s.Front + s.Back) / 2;
        if (sorted < Posts.Count) Sort();
        var center = p.At + f * middle;
        if (near.TryGetValue((Cell(center.X), Cell(center.Y)), out var posts)) foreach (var (at, r) in posts)
        {
            var d = at - p.At; float x = MathF.Max(0, MathF.Abs(Vector2.Dot(d, f) - middle) - half), y = MathF.Max(0, MathF.Abs(Vector2.Dot(d, side)) - s.Half);
            if (x * x + y * y < (r + extra) * (r + extra)) return false;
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
    const float Step = 0.5f, Accel = 4, Straight = 15, Fastest = 24, Backing = 4, Sideways = 2.8f, Crawl = 0.8f, Shortcut = 18;      // keep to the road unless leaving it saves this many metres
    readonly List<Pose> path = []; readonly List<float> along = [], limit = []; readonly List<sbyte> gear = [];
    float s, speed, joined, keep; Task<Way>? plan;
    public VehicleShape Shape => shape;
    public Pose Now { get; private set; }
    public bool Backward { get; private set; }
    public Vector2 Middle => Now.At + Now.Face * shape.Middle;
    /// <summary>How far it still has to drive.</summary>
    public float Left => plan is not null ? float.MaxValue : along.Count == 0 ? 0 : along[^1] - s;
    /// <summary>Whether the last trip was planned without touching anything.</summary>
    public bool Clear { get; private set; } = true;
    public IReadOnlyList<Pose> Path => path;
    public float Speed => speed;
    /// <summary>How far it lags behind the simulation, in metres.</summary>
    public float Behind { get; private set; }
    /// <summary>Set by <see cref="RightOfWay"/>: how far it may go before it has to stop for someone, and its top speed.</summary>
    public float Room = float.MaxValue, Pace = float.MaxValue;
    internal float WaitedForVehicles, WaitedForOthers;

    /// <summary>Where it will be over the next stretch, one pose every <paramref name="step"/> metres, starting with where it is.</summary>
    internal void Ahead(float far, float step, List<Pose> to)
    {
        to.Add(Now); if (plan is not null || along.Count == 0) return;
        float end = MathF.Min(along[^1], s + far); for (float d = s + step; d < end; d += step) to.Add(At(d, out _));
        if (end > s + 0.05f) to.Add(At(end, out _));
    }

    public void Put(Vector2 middle, Vector2 face)
    {
        float a = MathF.Atan2(face.Y, face.X); Now = new(middle - Vector2.Normalize(face) * shape.Middle, a);
        path.Clear(); along.Clear(); limit.Clear(); gear.Clear(); s = speed = joined = keep = 0; plan = null;
    }

    // ---- Rolling along ----

    /// <param name="done">How much of the newest trip the simulation has finished, from 0 to 1.</param>
    /// <param name="hurry">Raises its speed when it has to be somewhere.</param>
    public void Advance(float dt, float done, float hurry = 1)
    {
        TakePlan(); if (along.Count == 0 || dt <= 0) return;
        float target = MathF.Max(s, joined + (along[^1] - joined) * Math.Clamp(done, 0, 1)); if (plan is not null) target = MathF.Max(s, keep); float behind = target - s, room = Room; Behind = behind;
        hurry *= 1 + Math.Clamp((behind - 25) / 40, 0, 1.2f);
        for (float t = dt; t > 1e-5f && s < target; t -= 0.05f)
        {
            float part = MathF.Min(t, 0.05f); speed = MathF.Min(speed + Accel * hurry * part, MathF.Min(MathF.Min(Hurried(hurry), Pace), MathF.Sqrt(2 * Accel * MathF.Max(0, room)))); room -= speed * part; s += speed * part;
        }
        if (room < 1e6f) Room = MathF.Max(0, room);
        if (s >= target) { s = target; speed = MathF.Min(speed, 9); }
        Now = At(s, out bool back); Backward = back;
    }

    int Index(float d) { int i = along.BinarySearch(d); if (i < 0) i = ~i - 1; return Math.Clamp(i, 0, along.Count - 1); }
    /// <summary>Catching up is for the straights. In a bend it only goes a little faster.</summary>
    float Hurried(float hurry) { float v = Limit(); return MathF.Min(Fastest, v * (1 + (hurry - 1) * MathF.Min(1, v * v / (Straight * Straight)))); }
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
            return Plan(from, Rounded(points, MathF.Min(shape.Turn, 6.5f)), goals, space, backIn);
        }
        plan = aside ? Background.Run(Work) : Task.FromResult(Work());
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
            limit.Add(MathF.Min(gears[i] < 0 ? Backing : Straight, bend < 0.01f ? Straight : MathF.Sqrt(Sideways * shape.Turn / bend)));      // slow enough in a bend not to throw its load about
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
        float r = shape.Turn, wideBack = r * 1.4f; var tries = new List<(float cost, int a, int b, float out0, float out1, float out2, int side, float in1, float in2, int inSide, int word, float wide, Vector3 parts)>();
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
            float br = o0 > 0 ? r : wideBack;      // easy bends in reverse, unless it has to turn round in a narrow place
            var p = starts[a].Roll(o0 * r, -os / r).Roll(-o1, 0).Roll(-o2 * br, os / br); var q = ends[b].Roll(i1, 0).Roll(i2 * wideBack, ins / wideBack);
            for (int w = 0; w < 8; w++) if ((w < 4 ? r : r * 2.5f) is var wide && Dubins(p, q, wide, w % 4) is { } v)      // gentle bends as well as tight ones
            {
                float back = o1 + o2 * br + i1 + i2 * wideBack, bend = (v.X + v.Z) * wide;
                tries.Add((o0 * r + (o0 > 0 ? 6 : 0) + back * 1.8f + (o1 + o2 > 0 ? 4 : 0) + (i1 + i2 > 0 ? 4 : 0) + bend * 1.15f + v.Y + (endCost?.Invoke(b) ?? 0) + (startCost?.Invoke(a) ?? 0), a, b, o0, o1, o2, os, i1, i2, ins, w % 4, wide, v));
            }
        }
        tries.Sort((x, y) => x.cost.CompareTo(y.cost));
        Way? best = null; start = end = 0; const float Detour = 12;      // how much more a roomy way may cost than a close one
        var points = new List<Pose>(); var gears = new List<sbyte>();
        for (int n = 0; n < tries.Count && n < 600; n++)
        {
            var t = tries[n]; if (best is { Clear: true } && t.cost > best.Cost + Detour) break;
            var (one, two) = t.word switch { 0 => (-1, -1), 1 => (1, 1), 2 => (-1, 1), _ => (1, -1) };
            List<(float, float)> moves = [];
            void Move(float far, float bend) { if (MathF.Abs(far) > 0.01f) moves.Add((far, bend)); }
            Move(t.out0 * r, -t.side / r); Move(-t.out1, 0); Move(-t.out2 * (t.out0 > 0 ? r : wideBack), t.side / (t.out0 > 0 ? r : wideBack)); Move(t.parts.X * t.wide, one / t.wide); Move(t.parts.Y, 0); Move(t.parts.Z * t.wide, two / t.wide); Move(-t.in2 * wideBack, t.inSide / wideBack); Move(-t.in1, 0);
            points.Clear(); gears.Clear(); points.Add(starts[t.a]); gears.Add(0); foreach (var (far, bend) in moves) Add(far, bend, points, gears);
            float good = 0; bool clear = true, roomy = true, near = true;
            // It may already be touching something where it stands, and has to be let out.
            bool leaving = !space.Fits(shape, points[0]);
            for (int i = 1; i < points.Count; i++)
            {
                bool fits = space.Fits(shape, points[i]); if (fits) leaving = false;
                if (!fits && !leaving) { clear = false; break; }
                good += Vector2.Distance(points[i - 1].At, points[i].At);
                // Close to things is fine where it sets off and where it stops, such as beside a plane.
                bool wide = space.Fits(shape, points[i], DriveSpace.Roomy); if (wide) near = false;
                if (!wide && !near && Vector2.Distance(points[i].At, points[^1].At) > 5) roomy = false;
            }
            if (best is null || (clear && (roomy || !best.Clear)) || (!best.Clear && good > best.Good)) { best = new(t.cost, moves, clear, good); start = t.a; end = t.b; }
            if (clear && roomy) break;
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

/// <summary>Someone or something that vehicles stop for: a person on foot, or part of a moving plane. Patience is how many seconds a driver waits before edging on.</summary>
public readonly record struct Crosser(Vector2 At, float Radius, float Patience);

/// <summary>
/// Decides who waits for whom. Everyone looks a braking distance ahead along their own path. A vehicle keeps a gap behind another
/// that goes the same way. Where two paths cross, whoever gets there first goes first. Nobody is ever made to wait for someone who is,
/// directly or through others, waiting for them, so vehicles cannot lock each other in. It only affects how things look.
/// </summary>
public sealed class RightOfWay
{
    const float Step = 1.5f, Gap = 1.2f, Creep = 1.2f, GiveUp = 12;
    const int Most = 32, Many = 120;      // poses for each vehicle, and how many vehicles make it worth using more cores
    Pose[] poses = []; int[] ends = []; float[] look = []; (Vector2 Min, Vector2 Max)[] box = []; List<Pose>[] ahead = []; List<(int Other, int Mine, int Theirs)>[] meets = []; readonly List<List<int>> waits = [];
    // The middle and the direction of every pose, worked out once because the checks below ask for them over and over
    Vector2[] centers = [], faces = []; Crosser[] others = [];
    readonly Nearby near = new(); readonly List<int> found = []; readonly HashSet<int> seen = []; readonly Stack<int> todo = new();
    /// <summary>How often a driver ran out of patience with another vehicle. Should stay at zero.</summary>
    public int GaveUp => gaveUp; int gaveUp;

    float since; int count = -1;

    static float Reach(VehicleShape s) => (s.Front + s.Back) / 2 + s.Half * 0.4f;
    static Vector2 Center(VehicleShape s, Pose p) => p.At + p.Face * ((s.Front - s.Back) / 2);

    static bool Touches(VehicleShape s, Pose p, Vector2 at, float r) => Touches(s, Center(s, p), p.Face, at, r);
    static bool Touches(VehicleShape s, Vector2 center, Vector2 f, Vector2 at, float r)
    {
        var d = at - center; float x = MathF.Max(0, MathF.Abs(Vector2.Dot(d, f)) - (s.Front + s.Back) / 2), y = MathF.Max(0, MathF.Abs(d.X * f.Y - d.Y * f.X) - s.Half);
        return x * x + y * y < r * r;
    }
    /// <summary>Whether one vehicle at pose i would touch another at pose j.</summary>
    bool Touch(VehicleShape a, int i, VehicleShape b, int j)
    {
        float reach = Reach(a) + Reach(b) + 0.5f; if (Vector2.DistanceSquared(centers[i], centers[j]) > reach * reach) return false;
        var f = faces[j]; var at = poses[j].At; for (float x = b.Half - b.Back; ; x += 1.6f) { bool last = x >= b.Front - b.Half; if (Touches(a, centers[i], faces[i], at + f * MathF.Min(x, b.Front - b.Half), b.Half + 0.45f)) return true; if (last) return false; }
    }

    bool Waits(int who, int on)
    {   // directly or through others
        seen.Clear(); todo.Clear(); todo.Push(who);
        while (todo.TryPop(out int n)) foreach (int m in waits[n]) { if (m == on) return true; if (seen.Add(m)) todo.Push(m); }
        return false;
    }

    public void Decide(float dt, IReadOnlyList<Driver> all, IReadOnlyList<Crosser> crossers)
    {
        // Many times a second is enough, however fast the pictures come
        since += dt; if (since < 0.08f && all.Count == count) return;
        dt = since; since = 0; count = all.Count;
        if (ends.Length < all.Count)
        {
            int size = all.Count * 2; poses = new Pose[size * Most]; centers = new Vector2[size * Most]; faces = new Vector2[size * Most]; ends = new int[size]; look = new float[size]; box = new (Vector2, Vector2)[size];
            ahead = new List<Pose>[size]; meets = new List<(int, int, int)>[size]; for (int n = 0; n < size; n++) { ahead[n] = []; meets[n] = []; }
        }
        Each(all.Count, n =>
        {
            var d = all[n]; look[n] = d.Left < 0.1f ? 0 : Math.Clamp(d.Speed * d.Speed / 8 + 18, 18, 36);
            var list = ahead[n]; list.Clear(); d.Ahead(look[n], Step, list); int a = n * Most, b = ends[n] = a + list.Count; list.CopyTo(poses, a);
            Vector2 min = new(float.MaxValue), max = new(float.MinValue); float edge = Reach(d.Shape) + 0.3f;      // all the ground it may cover
            for (int i = a; i < b; i++) { faces[i] = poses[i].Face; var c = centers[i] = poses[i].At + faces[i] * ((d.Shape.Front - d.Shape.Back) / 2); min = Vector2.Min(min, c); max = Vector2.Max(max, c); }
            box[n] = (min - new Vector2(edge), max + new Vector2(edge)); d.Room = d.Pace = float.MaxValue;
        });
        near.Clear(all.Count); for (int n = 0; n < all.Count; n++) { if (waits.Count <= n) waits.Add([]); waits[n].Clear(); near.Add(n, all[n].Middle); }
        if (others.Length < crossers.Count) others = new Crosser[crossers.Count * 2]; for (int i = 0; i < crossers.Count; i++) others[i] = crossers[i];
        for (int n = 0; n < all.Count; n++) if (look[n] > 0) Follow(all, n);
        Each(all.Count, n => { meets[n].Clear(); if (look[n] > 0) Meet(all, n); });      // where paths touch doesn't depend on who waits, so every core can look
        for (int n = 0; n < all.Count; n++) if (look[n] > 0) Cross(all, n);
        int walkers = crossers.Count;
        Each(all.Count, n =>
        {
            var d = all[n]; if (look[n] <= 0) { d.WaitedForVehicles = d.WaitedForOthers = 0; return; }
            // Never for ever, whatever happens
            d.WaitedForVehicles = d.Room < 1 && d.Speed < 0.3f ? d.WaitedForVehicles + dt : MathF.Max(0, d.WaitedForVehicles - (d.Room < 1 ? dt * 4 : dt * 20));
            if (d.WaitedForVehicles > GiveUp + 3) d.WaitedForVehicles = 0; else if (d.WaitedForVehicles > GiveUp) { if (d.WaitedForVehicles - dt <= GiveUp) Interlocked.Increment(ref gaveUp); d.Room = float.MaxValue; d.WaitedForVehicles += dt; }
            if (walkers > 0) Stop(dt, d, n, others.AsSpan(0, walkers));
        });
    }
    static void Each(int n, Action<int> what) { if (n >= Many) Parallel.For(0, n, what); else for (int i = 0; i < n; i++) what(i); }

    void Neighbours(IReadOnlyList<Driver> all, int n)
    {   // squares along the way, so that both of two that will meet are found
        found.Clear(); seen.Clear(); int a = n * Most, b = ends[n];
        for (int i = a; i < b; i += 5) near.Find(poses[i].At, found); near.Find(poses[b - 1].At, found);
    }

    void Follow(IReadOnlyList<Driver> all, int n)
    {
        var a = all[n]; var d = faces[n * Most] * (a.Backward ? -1 : 1); Neighbours(all, n);
        foreach (int m in found)
        {
            var b = all[m]; if (m == n || look[m] <= 0 || waits[n].Contains(m) || !Same(a, n, b, m)) continue;
            var gap = b.Middle - a.Middle; float ahead = Vector2.Dot(gap, d), aside = MathF.Abs(gap.X * d.Y - gap.Y * d.X);
            if (ahead < 0.1f || aside > a.Shape.Half + b.Shape.Half || ahead > look[n] + 8 || Waits(m, n)) continue;
            a.Room = MathF.Min(a.Room, ahead - (a.Shape.Front + a.Shape.Back + b.Shape.Front + b.Shape.Back) / 2 - 1.5f); waits[n].Add(m);
        }
    }
    bool Same(Driver a, int n, Driver b, int m) => Vector2.Dot(faces[n * Most], faces[m * Most]) * (a.Backward == b.Backward ? 1 : -1) > 0.7f;

    /// <summary>Finds everyone whose path touches this one's, and where on both it first happens.</summary>
    void Meet(IReadOnlyList<Driver> all, int n)
    {
        var a = all[n]; var (amin, amax) = box[n];
        for (int m = n + 1; m < all.Count; m++)
        {   // only a few numbers for each pair, unless they are close
            if (look[m] <= 0) continue;
            var (bmin, bmax) = box[m]; if (amin.X > bmax.X || bmin.X > amax.X || amin.Y > bmax.Y || bmin.Y > amax.Y || waits[n].Contains(m) || waits[m].Contains(n)) continue;
            var b = all[m]; int i0 = n * Most, i1 = ends[n], j0 = m * Most, j1 = ends[m], ia = -1, jb = j1; float close = Reach(a.Shape) + Reach(b.Shape) + 0.5f;
            for (int i = i0; i < i1; i++)
            {
                var c = centers[i]; if (c.X < bmin.X - close || c.X > bmax.X + close || c.Y < bmin.Y - close || c.Y > bmax.Y + close) continue;
                for (int j = j0; j < jb; j++)
                {   // poses are a fixed step apart, so a far one says how many to skip
                    float away = Vector2.Distance(c, centers[j]) - close; if (away > Step) { j += (int)(away / (Step * 1.4f)); if (away > Step * 1.4f) j--; continue; }
                    if (Touch(a.Shape, i, b.Shape, j)) { if (ia < 0) ia = i; jb = j; break; }
                }
            }
            if (ia >= 0) meets[n].Add((m, ia, jb));
        }
    }

    void Cross(IReadOnlyList<Driver> all, int n)
    {
        var a = all[n]; int i0 = n * Most;
        foreach (var (m, ia, jb) in meets[n])
        {
            var b = all[m]; int j0 = m * Most; if (waits[n].Contains(m) || waits[m].Contains(n)) continue;
            float da = (ia - i0) * Step, db = (jb - j0) * Step; if (da == 0 && db == 0 && Touch(a.Shape, i0, b.Shape, j0)) continue;      // too late to help
            // Whoever gets there first goes first, and the one who already waits keeps waiting.
            bool aFirst = da / MathF.Max(a.Speed, 1.5f) <= db / MathF.Max(b.Speed, 1.5f);
            if (Waits(aFirst ? n : m, aFirst ? m : n)) { aFirst = !aFirst; if (Waits(aFirst ? n : m, aFirst ? m : n)) continue; }
            if (aFirst ? db == 0 : da == 0) continue;      // it stands in the way already, so waiting would only block it
            if (aFirst) { b.Room = MathF.Min(b.Room, MathF.Max(0, db - Step - Gap)); waits[m].Add(n); } else { a.Room = MathF.Min(a.Room, MathF.Max(0, da - Step - Gap)); waits[n].Add(m); }
        }
    }

    void Stop(float dt, Driver d, int n, ReadOnlySpan<Crosser> crossers)
    {
        float room = float.MaxValue, patience = 0; int a = n * Most, b = ends[n]; var (min, max) = box[n];
        foreach (var c in crossers)
        {
            if (c.At.X < min.X - c.Radius || c.At.X > max.X + c.Radius || c.At.Y < min.Y - c.Radius || c.At.Y > max.Y + c.Radius) continue;
            if (Touches(d.Shape, centers[a], faces[a], c.At, c.Radius)) continue;      // beside or under it already
            for (int i = a + 1; i < b; i++) if (Touches(d.Shape, centers[i], faces[i], c.At, c.Radius)) { float r = MathF.Max(0, (i - a - 1) * Step - Gap); if (r < room) room = r; patience = MathF.Max(patience, c.Patience); break; }
        }
        // A driver who is far behind has less patience. After that they edge forward at walking pace.
        if (room > 1 || d.Speed > 1.5f) d.WaitedForOthers = MathF.Max(0, d.WaitedForOthers - dt * 0.5f); else d.WaitedForOthers += dt;
        if (d.WaitedForOthers > patience * (d.Behind > 45 ? 0.3f : 1)) { if (room < 3) d.Pace = Creep; }
        else d.Room = MathF.Min(d.Room, room);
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
