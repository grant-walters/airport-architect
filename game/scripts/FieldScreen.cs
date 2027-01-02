using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

public enum FieldTool { Select, Move, Remove, DirtTaxiway, Taxiway, Road, Thing, Runway, Lengthen, PavedRunway }

/// <summary>Plays the recreational airfield: runs the clock and turns mouse and keyboard into orders. The panels are in FieldHud.</summary>
public partial class FieldScreen : Node3D
{
    public readonly Main Main; public Aerodrome A; readonly string slot;
    public CameraRig Camera = null!; public FieldView View = null!; FieldHud hud = null!; FieldSound sound = null!;
    public float Speed = 1; float steady = 1; public bool Paused = true;
    /// <summary>Clock speeds. The fastest is only offered while nothing is going on.</summary>
    public static readonly (float speed, bool quietOnly)[] Speeds = [(1, false), (3, false), (10, false), (20, false), (100, true)];
    /// <summary>Drops to 1× when somebody needs an answer or a jet can't leave, and goes back afterwards.</summary>
    public bool SlowForRequests = Volumes.SlowForRequests;
    /// <summary>The speed to go back to after slowing down by itself, or 0.</summary>
    public float Resume; double hold; int troubles; readonly HashSet<int> impatient = []; const double NoticeSeconds = 8;
    double carry; const double StepBudget = 14;
    public FieldTool Tool; public ThingKind Kind; public int Rot;
    /// <summary>What is chosen: a plane, a thing, a truck or a runway, by id.</summary>
    public int Chosen; int moving, asked;
    public string Message = ""; public double MessageUntil; public bool MessageBad;
    Vector2I? dragFrom, rested;
    readonly List<(Label3D label, double born)> floating = [];

    public FieldScreen() : this(null!, Aerodrome.New("Port Merrow", "PMR"), "test") { }
    public FieldScreen(Main main, Aerodrome a, string slot) { Main = main; A = a; this.slot = slot; if (a.Sketch is { } plan) kept = (a.Terminal?.Hall, a.HallJob?.Thing!.Hall, plan); }

    /// <summary>Notes how this airport is played, in a file beside its save. Nothing is ever sent. Runs started by tests keep none, unless they ask with --log.</summary>
    PlayLog? log; readonly System.Text.StringBuilder noted = new(); double noting;
    void KeepLog() { if (noted.Length == 0) return; Saves.AppendLog(slot, noted.ToString()); noted.Clear(); noting = 0; }
    public override void _ExitTree() { log?.End(); KeepLog(); log = null; }

    public override void _Ready()
    {
        if (!Main.Args.ContainsKey("play") || Main.Args.ContainsKey("log")) { log = new(A, l => noted.Append(l).Append('\n')); log.Begin($"{Main.Version}, {(A.Ticks == 0 ? "a new airport" : $"from day {A.Day}")}, stage {A.Stage}"); }
        View = new FieldView(); AddChild(View); Camera = new CameraRig(); AddChild(Camera); AddChild(sound = new FieldSound());
        var stand = A.Ground.Things.Find(t => t.Kind == ThingKind.JetStand); var park = (stand ?? A.Ground.Things.Find(t => t.Kind == ThingKind.TieDown))?.Center ?? default; Camera.Set(new(park.X + (stand is not null ? 0 : A.Stage >= 2 ? 110 : 45), 0, park.Y - 8), 0, 47, A.Stage >= 2 ? 190 : 150);
        hud = new FieldHud(this); AddChild(hud);
        A.Paid = (at, sum) => { if (IsInsideTree()) Float(at, sum); };
        asked = A.Trips.Count > 0 ? A.Trips.Max(t => t.Id) : 0; troubles = A.JetTrouble; broken = A.PlanBroken; impatient.UnionWith(A.Impatient.Select(t => t.Id));
        if (A.Ticks == 0 && !Main.Args.ContainsKey("nohud")) hud.Open(FieldWindow.Welcome);
        if (Main.Args.Count > 1) Automate();
    }

    public void Say(string s, bool bad = false) { Message = s; MessageBad = bad; MessageUntil = Time.GetTicksMsec() / 1000.0 + 5; }
    /// <summary>Shows a refusal, or nothing if it worked.</summary>
    public bool Did(string? why) { if (why is not null) Say(why, true); hud.Refresh(); return why is null; }

    void Float(V2 at, float sum)
    {
        var l = new Label3D { Text = "+" + Ui.Money(sum), FontSize = 64, PixelSize = 0.0009f, FixedSize = true, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, OutlineSize = 14, Modulate = Ui.Good, OutlineModulate = new("0b1218"), Position = new(at.X, 5, at.Y) };
        AddChild(l); floating.Add((l, Time.GetTicksMsec() / 1000.0));
    }

    /// <summary>Dust where something was just finished.</summary>
    readonly Dictionary<int, Work> ordered = [];
    void Finished()
    {
        foreach (var j in ordered.Values) if (!A.Jobs.Contains(j) && j.HoursLeft <= 0 && j.Thing is { } t && j.Kind != JobKind.Desk) View.Plan.Burst(t.Center, t.W * Grounds.Cell / 2.6f);
        ordered.Clear(); foreach (var j in A.Jobs) ordered[j.Id] = j;
    }

    // ---- The clock ----

    public bool CanUse((float speed, bool quietOnly) s) => !s.quietOnly || A.Quiet;
    public void SetSpeed(float s)
    {
        var pick = Array.Find(Speeds, x => x.speed == s);
        if (!CanUse(pick)) { Say($"{s}× only works while nothing is happening."); return; }
        if (!pick.quietOnly) steady = s; Speed = s; Paused = false; Resume = 0;      // what the player picks counts, also while it was slowed down
    }
    /// <summary>Slows down for something the player should see.</summary>
    void Slow(double seconds = 0) { if (!SlowForRequests) return; hold = Math.Max(hold, seconds); if (Speed <= 1 && Resume == 0) return; if (Resume == 0) Resume = steady; Speed = 1; carry = Math.Min(carry, Tuning.Tick); }
    /// <summary>Looks for jets that can't leave, and goes back to the speed from before once nobody waits for an answer.</summary>
    void Mind(double delta)
    {
        if (A.JetTrouble != troubles) { troubles = A.JetTrouble; Slow(NoticeSeconds); }
        foreach (var t in A.Impatient) if (impatient.Add(t.Id)) Slow();
        if (A.Ranges) MindPlan();
        if (Resume == 0) { hold = 0; return; } if (!Paused) hold -= delta;
        if (SlowForRequests && (hold > 0 || A.Asking.Any(t => !t.Planned) || A.Impatient.Any())) return; Speed = steady = Resume; Resume = 0; hold = 0;
    }

    int broken; double reminded;
    /// <summary>Slows the clock for a broken plan, and once before the requests for tomorrow leave. Leaving people out takes no clicks, so those never hold the clock up.</summary>
    void MindPlan()
    {
        if (A.PlanBroken != broken) { broken = A.PlanBroken; Sounds.Play(Sound.Refuse); Slow(NoticeSeconds); }
        if (A.Ticks > 0 && A.Asking.Count(t => t.Planned && t.Deadline != reminded && t.Deadline < A.Now + RangeTuning.RemindBefore) is > 0 and var n) { reminded = A.Asking.First(t => t.Planned).Deadline; Say($"{n} planned {(n == 1 ? "request leaves" : "requests leave")} at {Planner.Clock(A.Asking.First(t => t.Planned).Deadline % 1440)}."); Slow(NoticeSeconds); }
    }

    public void Save() => Saves.WriteAirport(slot, Whole());
    /// <summary>The airport as a save. An order that is being edited just now is in it, as if nobody had touched it.</summary>
    string Whole()
    {
        if (taken is not null) A.Resume(taken, A.Behind(ahead)); A.Sketch = Unfinished(); string save = A.Save(); if (taken is not null) A.Withdraw(taken); return save;
    }

    public override void _Process(double delta)
    {
        float sdt = 0; Mind(delta);
        if (log is not null) { log.Watch(delta, Speed, Resume > 0, Paused, !GetWindow().HasFocus(), Designing ? "the terminal designer" : hud.Showing); if ((noting += delta) > 5) KeepLog(); }
        if (!Paused)
        {
            sdt = (float)(Math.Min(delta, 0.1) * Speed); carry += sdt; double stopAt = Time.GetTicksUsec() / 1000.0 + StepBudget; int day = A.Day;
            while (carry >= Tuning.Tick)
            {
                A.Step(); carry -= Tuning.Tick;
                if (A.Trips.Count > 0 && A.Trips[^1] is { State: TripState.Asking } t && t.Id > asked)
                {
                    asked = t.Id; Sounds.Request();
                    if (!t.Planned) Slow();
                }
                if (Speed == 100 && !A.Quiet) { Speed = steady; carry = 0; }
                if (A.Day != day) { day = A.Day; Save(); Saves.KeepPrevious(slot); hud.DayOver(); }
                if (Time.GetTicksUsec() / 1000.0 > stopAt) carry = Math.Min(carry, Tuning.Tick);
            }
            if (!A.StageDone && !A.Trial && A.Ticks % 50 < 5 && A.NextStage().All(r => r.Done)) { A.StageDone = true; Paused = true; hud.Open(FieldWindow.Next); }
        }
        View.Draw(A, (float)Math.Clamp(carry / Tuning.Tick, 0, 1), sdt, Camera.Cam.GlobalPosition, Chosen);
        sound.Hear(A, (float)delta, Paused ? 0 : Speed, Camera.Cam.GlobalPosition, View.Trees, View.Weather, View.UnderWay);
        double now = Time.GetTicksMsec() / 1000.0;
        for (int i = floating.Count - 1; i >= 0; i--) { var (l, born) = floating[i]; float k = (float)(now - born) / 2.2f; if (k >= 1) { l.QueueFree(); floating.RemoveAt(i); continue; } l.Position += Vector3.Up * (float)delta * 5; l.Modulate = Ui.Good with { A = 1 - k * k }; }
        Finished(); pointer = GetViewport().GetMousePosition(); DrawPlans(); pointer = null;
    }

    // ---- Tools ----

    /// <summary>What the note at the mouse says: the main line, why or what to know, and which keys help.</summary>
    public string Hint = "", HintMore = "", HintKeys = ""; public Fit HintFit; public bool HintPlain;
    /// <summary>Short texts shown at places on the field while planning, such as the length of a runway.</summary>
    public readonly List<(Vector3 at, string text, Fit fit)> Tags = [];
    public bool Building => Tool != FieldTool.Select || Designing;
    /// <summary>The player turned it by hand, so it no longer turns itself toward taxiways.</summary>
    bool turned; Thing? anchor; V2 pressedAt; int hovered, ticked = -1; (int version, int tiles, int first, int last, double minutes) landing; double landingNow; int landingVersion = -1;

    public void Pick(FieldTool t, ThingKind k = default)
    {
        Tool = t; Kind = k; moving = 0; rested = null; dragFrom = null; anchor = null; Hint = ""; turned = false; stroke = null; if (t != FieldTool.Select) { Chosen = 0; hud.Close(); }
        if (t == FieldTool.Thing) Rot = k is ThingKind.CarPark or ThingKind.FuelDepot ? 2 : 0;
    }

    /// <summary>Asking the system where the mouse is takes a while, so while drawing it is asked once a frame.</summary>
    Vector2 Pointer => pointer ?? GetViewport().GetMousePosition(); Vector2? pointer;
    V2 Mouse() { var g = Camera.Ground(Pointer); return new(g.X, g.Y); }
    Vector2I Cell() { var (x, y) = Grounds.CellOf(Mouse()); return new(x, y); }

    /// <summary>The building under the mouse, counting its walls and roof and not only its floor.</summary>
    Thing? Pointed()
    {
        var mouse = Pointer; var from = Camera.Cam.ProjectRayOrigin(mouse); var dir = Camera.Cam.ProjectRayNormal(mouse); Thing? best = null; float near = float.MaxValue;
        foreach (var t in A.Ground.Things)
        {
            var c = Grounds.Corner(t.X, t.Y); float high = t.Kind switch { ThingKind.Hangar => 7, ThingKind.Shed => 4.5f, ThingKind.Pump => 2.5f, ThingKind.JetHangar => 9, ThingKind.FuelDepot => 3, _ => 0.2f }, inset = t.Kind == ThingKind.Hangar ? 1.5f : 0.3f;
            if (t.Hall is { } hall)
            {   // its own shape: the floor, or the roof above it
                foreach (float y in new[] { 3f, 0 }) { float far = (y - from.Y) / Mathf.Min(dir.Y, -1e-4f); var p = from + dir * far; var (hx, hy) = Hall.SquareOf(new(p.X, p.Z)); if (hall[hx, hy] != 0 && far > 0 && far < near) { near = far; best = t; } }
                continue;
            }
            Vector3 lo = new(c.X + inset, 0, c.Y + inset), hi = new(c.X + t.W * Grounds.Cell - inset, high, c.Y + t.H * Grounds.Cell - inset); float a = 0, b = float.MaxValue;
            for (int i = 0; i < 3; i++) { float d = Mathf.Abs(dir[i]) < 1e-6f ? 1e-6f : dir[i], p = (lo[i] - from[i]) / d, q = (hi[i] - from[i]) / d; a = MathF.Max(a, MathF.Min(p, q)); b = MathF.Min(b, MathF.Max(p, q)); }
            if (a <= b && a < near) { near = a; best = t; }
        }
        return best;
    }

    Stroke? stroke;
    /// <summary>Lets the path being drawn catch up with the mouse.</summary>
    void Follow() { var p = Mouse(); stroke?.To(new((p.X - Grounds.X0) / Grounds.Cell - 0.5f, (p.Y - Grounds.Y0) / Grounds.Cell - 0.5f), Input.IsKeyPressed(Key.Shift)); }
    bool Paving => Tool is FieldTool.DirtTaxiway or FieldTool.Taxiway or FieldTool.Road;
    /// <summary>The straight pieces of a path, as rectangles.</summary>
    static IEnumerable<Rect2> Legs(IReadOnlyList<int> way)
    {
        for (int i = 0; i < way.Count;)
        {
            int j = i; if (i + 1 < way.Count) { int step = way[i + 1] - way[i]; for (j = i + 1; j + 1 < way.Count && way[j + 1] - way[j] == step; j++) ; }
            int x0 = Math.Min(way[i] % Grounds.W, way[j] % Grounds.W), y0 = Math.Min(way[i], way[j]) / Grounds.W; yield return PlanView.Tiles(x0, y0, Math.Abs(way[i] % Grounds.W - way[j] % Grounds.W) + 1, Math.Abs(way[i] / Grounds.W - way[j] / Grounds.W) + 1); i = j + 1;
        }
    }
    static IEnumerable<int> Box(Vector2I a, Vector2I b) { for (int y = Math.Min(a.Y, b.Y); y <= Math.Max(a.Y, b.Y); y++) for (int x = Math.Min(a.X, b.X); x <= Math.Max(a.X, b.X); x++) if (Grounds.In(x, y)) yield return Grounds.At(x, y); }

    static Thing Put(Thing like, V2 at, int rot) { var t = like.At(like.X, like.Y, rot); var (x, y) = Grounds.CellOf(at - new V2((t.W - 1) / 2f, (t.H - 1) / 2f) * Grounds.Cell); return t.At(x, y, rot); }
    (Vector2I cell, int rot, int ground, int jobs, bool turned, int ignore, Thing thing)? snapped;

    /// <summary>
    /// The place nearest the mouse. If it doesn't touch what it needs there, but would a tile away or turned round, it jumps to
    /// that place. Turning it by hand stops it from turning by itself.
    /// </summary>
    Thing Snap(ThingKind k, int ignore = 0)
    {
        if (k != ThingKind.Terminal) return Seek(k, ignore); var m = Cell();      // working out whether guests can use a terminal takes a while
        if (snapped is { } s && (s.cell, s.rot, s.ground, s.jobs, s.turned, s.ignore) == (m, Rot, A.GroundVersion, A.Jobs.Count, turned, ignore)) return s.thing;
        var t = Seek(k, ignore); snapped = (m, Rot, A.GroundVersion, A.Jobs.Count, turned, ignore, t); return t;
    }
    Thing Seek(ThingKind k, int ignore)
    {
        var at = Mouse(); var like = ignore != 0 && A.Ground.Find(ignore) is { } had ? had : Thing.New(k, 0, 0, Rot); var plain = Put(like, at, Rot); bool Fine(Thing t) => A.CantPlace(t, ignore) is null && Reaches(t); if (plain.Def.Needs.Length == 0 && plain.Hall is null || Fine(plain)) return plain;
        Thing? best = null; float least = Grounds.Cell * 1.7f;
        for (int turn = 0; turn < (turned || plain.Hall?.Area > 600 ? 1 : 4); turn++) for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
        {
            if (plain.Hall is not null && (dx, dy) != (0, 0)) continue;      // only turned, since looking at each takes a while
            var t = Put(like, at, (Rot + turn) & 3); t = t.At(t.X + dx, t.Y + dy, t.Rot); float far = V2.Distance(t.Center, at) + (turn > 0 ? 3 : 0);
            if (far < least && Fine(t)) { least = far; best = t; }
        }
        return best ?? plain;
    }

    /// <summary>A row of the same thing, from the first one toward the mouse.</summary>
    List<Thing> InRow(Thing first)
    {
        var d = Mouse() - pressedAt; bool flat = MathF.Abs(d.X) / first.W >= MathF.Abs(d.Y) / first.H; int size = flat ? first.W : first.H, n = first.Hall is not null ? 0 : Math.Min(12, (int)(MathF.Abs(flat ? d.X : d.Y) / (size * Grounds.Cell) + 0.5f)), step = MathF.Sign(flat ? d.X : d.Y) * size;
        var list = new List<Thing>(); for (int i = 0; i <= n; i++) { var t = first.Copy(); if (flat) t.X += i * step; else t.Y += i * step; list.Add(t); }
        return list;
    }

    static Strip GhostStrip(Vector2I a, Vector2I b)
    {
        bool up = Math.Abs(b.Y - a.Y) > Math.Abs(b.X - a.X);
        return new Strip { Upright = up, X = up ? a.X : Math.Min(a.X, b.X), Y = up ? Math.Min(a.Y, b.Y) : a.Y, Length = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) + 1, Paved = [] };
    }
    /// <summary>Which runway end a drag pulls, and how far.</summary>
    (Strip? s, int by, bool atStart) Pull(Vector2I from, Vector2I to)
    {
        var s = A.Ground.Strips.Find(s => s.Near(from.X, from.Y)); if (s is null) return (null, 0, false);
        int along = s.Upright ? from.Y - s.Y : from.X - s.X, there = s.Upright ? to.Y - s.Y : to.X - s.X; bool start = along < s.Length / 2;
        return (s, start ? -there : there - s.Length + 1, start);
    }
    static string Fits(Strip s, bool paved)
    {
        var can = FieldPlane.All.Where(p => (!p.Paved || paved) && s.Length >= p.NeedsSections(paved)).Select(p => p.Type.Model).ToList();
        return can.Count == 0 ? "too short for any plane" : "fits " + string.Join(", ", can);
    }
    /// <summary>How long this many builder hours take with the builders you have.</summary>
    string Labor(float hours, int crew) { double h = hours / Math.Min(crew, A.Trucks.Count * FieldTuning.BuildersPerTruck); return h < 0.75 ? $"{Math.Max(10, Math.Round(h * 6) * 10):F0} min to build" : h < 1.5 ? "1 h to build" : $"{h:F0} h to build"; }

    void DrawPlans()
    {
        View.Plan.Begin(); Tags.Clear(); Hint = HintMore = HintKeys = ""; HintFit = Fit.Good; HintPlain = false; hovered = 0;
        bool overUi = GetViewport().GuiGetHoveredControl() is not null; var m = Cell(); var from = dragFrom ?? m; var plan = View.Plan; bool here = dragFrom is not null || !overUi && Grounds.In(m.X, m.Y);     // a drag stays visible under the panels
        if (Designing) { DrawDesign(); return; }
        View.Plans = null; plan.Orders(A); plan.Grid(Building, Mouse()); bool drag = dragFrom is not null; Vector2 mouse = new(Mouse().X, Mouse().Y); Color Line(Fit f) => PlanView.Tint(f) with { A = 1 };
        void Tick(int size) { if (drag && size != ticked && ticked >= 0) Sounds.Tick(size); ticked = drag ? size : -1; }
        if (Chosen != 0) Around(Chosen, new(1, 0.85f, 0.35f, 0.95f));
        if (!Building) { if (here && dragFrom is null && hud.Visible) Hover(); plan.End(); return; }
        if (Tool == FieldTool.Thing || Tool == FieldTool.Move && moving != 0) plan.KeepClear(A);
        if (m != rested) rested = null;
        if (!here || rested is not null && !drag) { plan.End(); return; }     // just let go here: show the result, not the next preview
        void Say(string main, Fit fit, string more = "", string keys = "") { Hint = main; HintFit = fit; HintMore = more; HintKeys = keys; }
        string Cost(float c) => c > A.Money ? $"{Ui.Money(c)}, not enough money" : c > 0 ? Ui.Money(c) : "Free"; bool Short(float c) => c > A.Money;
        switch (Tool)
        {
            case FieldTool.DirtTaxiway or FieldTool.Taxiway or FieldTool.Road:
                {
                    var to = Surface(); if (drag) Follow(); List<int> way = stroke is null ? [Grounds.At(m.X, m.Y)] : [.. stroke.Tiles]; var (tiles, cost, why) = A.PlanSurface(way, to);
                    foreach (int c in way) if (!tiles.Contains(c) && A.Ground[c] == Cover.Grass && A.Ground.StripAt(c % Grounds.W, c / Grounds.W) is null) plan.Tile(c, Fit.Bad);
                    var fit = tiles.Count == 0 || Short(cost) ? Fit.Bad : why is null ? Fit.Good : Fit.Warn; if (drag) foreach (int c in tiles) plan.Tile(c, fit); int end = way[^1]; plan.Hand.Show(PlanView.Tiles(end % Grounds.W, end / Grounds.W, 1, 1), null, Line(fit), mouse, drag, true, 0, false); Tick(way.Count);
                    if (tiles.Count == 0) { Say(why ?? "Already built", Fit.Bad); break; }
                    Say(Cost(cost), Short(cost) ? Fit.Bad : why is null ? Fit.Good : Fit.Warn, $"{tiles.Count * Grounds.Cell:F0} m  ·  {Labor(tiles.Count * Aerodrome.TileHours(to), 2 + tiles.Count / 6)}" + (why is null ? "" : $"\nSome tiles are skipped. {why}") + (to == Cover.Road || dragFrom is null ? "" : Sooner(tiles)), dragFrom is null ? "Drag to draw" : "Shift: straight line");
                    break;
                }
            case FieldTool.Thing:
                {
                    var row = anchor is null ? [Snap(Kind)] : InRow(anchor); float left = A.Money, sum = 0; int fine = 0; string? why = null; bool reach = true;
                    foreach (var t in row) { var no = A.CantPlace(t); bool can = no is null && left >= t.Cost, touches = Reaches(t); why ??= no; plan.Hold(t, !can ? Fit.Bad : touches ? Fit.Good : Fit.Warn); if (no is null) sum += t.Cost; if (can) { left -= t.Cost; fine++; reach &= touches; } }
                    Tick(row.Count); var one = row[0]; string keys = anchor is null ? "R: rotate  ·  Drag: place a row" : "";
                    if (fine == 0) { Say(why ?? Cost(one.Cost), Fit.Bad, "", keys); break; }
                    var (away, far) = reach ? Away(row) : ("", false);
                    Say(row.Count == 1 ? Cost(one.Cost) : $"{fine} for {Ui.Money(fine * one.Cost)}", reach && !far ? Fit.Good : Fit.Warn, Labor(one.Hours * fine, one.Def.Crew) + (fine < row.Count ? why is null ? $"\nEnough money for {fine}" : $"\n{row.Count - fine} won't fit. {why}" : "") + (reach ? "" : $"\n{Useless(one)}") + away, keys); break;
                }
            case FieldTool.Move when moving == 0:
                if (Pointed() is { } o) { hovered = o.Id; Around(o.Id, PlanView.Tint(Fit.Good)); Say($"Move the {o.Def.Name.ToLowerInvariant()}", Fit.Good, "Free"); } else Say("Click a building", Fit.Good); break;
            case FieldTool.Move:
                {
                    if (A.Ground.Find(moving) is not { } old) { moving = 0; break; }
                    var t = Snap(old.Kind, moving); var why = A.CantPlace(t, moving); bool reach = Reaches(t); Around(moving, PlanView.Tint(Fit.Ordered)); plan.Hold(t, why is not null ? Fit.Bad : reach ? Fit.Good : Fit.Warn);
                    var (away, far) = why is null && reach ? Away([t]) : ("", false);
                    Say(why ?? "Move it here", why is not null ? Fit.Bad : reach && !far ? Fit.Good : Fit.Warn, (why is null ? Labor(MathF.Max(0.5f, t.Hours / 2), t.Def.Crew) : "") + (why is null && !reach ? $"\n{Useless(t)}" : "") + away, "R: rotate  ·  Esc: cancel"); break;
                }
            case FieldTool.Runway or FieldTool.PavedRunway:
                {
                    bool tar = Tool == FieldTool.PavedRunway; var s = GhostStrip(from, m); s.Paved = new byte[s.Length]; if (tar) Array.Fill(s.Paved, (byte)1); var why = dragFrom is null ? null : A.CantStrip(s); float cost = Aerodrome.StripCost(s); var fit = why is not null || Short(cost) ? Fit.Bad : Fit.Good;
                    plan.Hand.Show(PlanView.Tiles(s.X, s.Y, s.W, s.H), null, Line(fit), mouse, drag, false, 0, false); Tick(s.Length);
                    if (dragFrom is null) { Say("Drag to draw", Fit.Good, $"At least {FieldPlane.All.Min(p => p.NeedsSections(tar)) * Grounds.Cell:F0} m"); break; }
                    Tags.Add((At3((s.Section(0) + s.Section(s.Length - 1)) / 2), $"{s.Length * Grounds.Cell:F0} m", fit)); Say(why ?? Cost(cost), fit, $"{s.Length * Grounds.Cell:F0} m, {(tar ? "paved" : "dirt")}  ·  {Fits(s, tar)}"); break;
                }
            case FieldTool.Lengthen:
                {
                    var (s, by, start) = Pull(from, m);
                    if (s is null || dragFrom is null)
                    {
                        foreach (var e in A.Ground.Strips) foreach (int i in new[] { 0, e.Length - 1 }) foreach (int c in e.SectionCells(i)) plan.Tile(c, Fit.Good);
                        Say(s is null ? "Drag from a green runway end" : "Drag away from the runway", Fit.Good); break;
                    }
                    var why = by <= 0 ? "Drag away from the runway" : A.CantLengthen(s, by, start); float cost = Aerodrome.LongerCost(s, Math.Max(0, by)); var fit = why is not null || Short(cost) ? Fit.Bad : Fit.Good; if (by <= 0) { Say(why!, Fit.Warn); break; }
                    var l = Aerodrome.Longer(s, by, start); int skip = start ? 0 : s.Length; plan.Hand.Show(l.Upright ? PlanView.Tiles(l.X, l.Y + skip, l.W, by) : PlanView.Tiles(l.X + skip, l.Y, by, l.H), null, Line(fit), mouse, drag, false, 0, false); Tick(by);
                    Tags.Add((At3(l.Section(start ? by / 2 : l.Length - 1 - by / 2)), $"+{by * Grounds.Cell:F0} m", fit)); Say(why ?? Cost(cost), fit, $"{l.Length * Grounds.Cell:F0} m, {(s.AllPaved ? "paved" : "dirt")}  ·  {Fits(l, s.AllPaved)}\nBuilt at night while the runway is closed"); break;
                }
            case FieldTool.Remove:
                {
                    if (dragFrom is null && Pointed() is { } old) { hovered = old.Id; var why = A.CantRemove(old); Around(old.Id, PlanView.Tint(Fit.Bad)); Say(why ?? $"Sell {old.Def.Name.ToLowerInvariant()}", why is null ? Fit.Good : Fit.Bad, why is null ? "+" + Ui.Money(old.Cost * FieldTuning.SellShare) : ""); break; }
                    var box = Box(from, m).ToList(); var gone = box.Where(c => A.Ground[c] != Cover.Grass && c / Grounds.W < Grounds.PublicRoad).ToList(); var job = Called(from, m); foreach (int c in gone) plan.Tile(c, Fit.Bad); plan.Hand.Show(PlanView.Tiles(Math.Min(from.X, m.X), Math.Min(from.Y, m.Y), Math.Abs(from.X - m.X) + 1, Math.Abs(from.Y - m.Y) + 1), null, Line(Fit.Bad), mouse, drag, true, 0, false); Tick(box.Count);
                    if (job is not null) Say($"Cancel: {A.JobTitle(job)}", Fit.Good, $"{Ui.Money(MathF.Round(job.Cost * (1 - job.Progress)))} refunded"); else if (gone.Count > 0) Say($"Clear {gone.Count} {(gone.Count == 1 ? "tile" : "tiles")}", Fit.Good, "No refund"); else Say("Click a building, or drag over taxiways and roads", Fit.Good); break;
                }
        }
        plan.End();
    }
    ((ThingKind, int, int, int, int, int, int) of, Reach? reach)? walked;
    /// <summary>How far people walk and planes taxi from the farthest of these parking places, and whether that makes flights late. Worked out again only when they change.</summary>
    (string text, bool far) Away(List<Thing> row)
    {
        var (a, b) = (row[0], row[^1]); if (!a.Parks) return ("", false); var key = (a.Kind, a.X, a.Y, a.Rot, b.X, b.Y, A.GroundVersion);
        if (walked is not { } w || w.of != key) walked = w = (key, new[] { a, b }.Select(A.ReachOf).MaxBy(r => r?.Late ?? -1));
        if (w.reach is not { } r) return ("", false); bool late = r.Late > FieldTuning.LateAfter, far = r.Late > FieldTuning.LateAfter / 2;      // with fuel to take on, half of that is soon too much
        return ($"\n{(r.Walk > 0 ? $"Walk {r.Walk:F0} min  ·  " : "")}Taxi and takeoff {r.Taxi:F0} min{(late ? $"\nToo far out: flights leave {r.Late:F0} min late" : far ? "\nFar out: some flights may leave late" : "")}", far);
    }
    (Thing thing, int ground, string? closed)? looked;
    /// <summary>Why guests couldn't use a terminal there. Remembered while it stays in the hand.</summary>
    string? Closed(Thing t) { if (looked is not { } l || l.thing != t || l.ground != A.GroundVersion) looked = l = (t, A.GroundVersion, A.JudgeAt(t).Closed); return l.closed; }
    bool Reaches(Thing t) => t.Hall is null ? A.WillReach(t) : Closed(t) is null;
    string Useless(Thing t) => t.Hall is not null ? Closed(t) ?? "" : $"No {t.Def.Needs.Split(' ')[0]} access";
    static Vector3 At3(V2 p, float y = 1) => new(p.X, y, p.Y);

    /// <summary>What a new taxiway does for the runway. Worked out again only when the drag changes.</summary>
    string Sooner(List<int> tiles)
    {
        if (landingVersion != A.GroundVersion) { landingVersion = A.GroundVersion; landingNow = A.LandingMinutes(); }
        if ((landing.version, landing.tiles, landing.first, landing.last) != (A.GroundVersion, tiles.Count, tiles[0], tiles[^1])) landing = (A.GroundVersion, tiles.Count, tiles[0], tiles[^1], A.LandingMinutes(tiles));
        return landing.minutes < landingNow ? $"\nRunway time per landing: {landingNow:F0} min to {landing.minutes:F0} min" : "";
    }

    void Around(int id, Color c)
    {
        if (A.Ground.Find(id) is { } t) if (t.Hall is { } hall) View.Plan.Outline(t.Center, hall.W + 1.2f, hall.H + 1.2f, c); else View.Plan.Outline(t.Center, t.W * Grounds.Cell, t.H * Grounds.Cell, c);
        else if (A.Crafts.Find(x => x.Id == id) is { Height: < 3, State: not (CraftState.Away or CraftState.Circling) } p) View.Plan.Outline(p.Pos, p.Plane == "guzzy-127" ? 13 : p.Type.Size == 2 ? 32 : 18, p.Type.Size == 2 ? 32 : p.Type.Size == 1 ? 18 : 13, c);
        else if (A.FuelTrucks.Find(x => x.Id == id) is { } u) View.Plan.Outline(u.Pos, 11, 11, c);
        else if (A.Trucks.Find(x => x.Id == id) is { } k) View.Plan.Outline(k.Pos, 8, 8, c);
        else if (A.Jobs.Find(j => j.Id == id)?.Thing is { } b) View.Plan.Outline(b.Center, b.W * Grounds.Cell, b.H * Grounds.Cell, c);
        else if (A.Ground.Strips.Find(x => x.Id == id) is { } s) View.Plan.Outline((s.Section(0) + s.Section(s.Length - 1)) / 2, s.W * Grounds.Cell, s.H * Grounds.Cell, c);
    }

    /// <summary>What a click would choose.</summary>
    int Under()
    {
        var at = Mouse(); var m = Cell();
        if (A.Crafts.Where(c => c.State is not (CraftState.Away or CraftState.Circling) && c.Height < 3 && V2.Distance(c.Pos, at) < 7 && A.Ground.Find(c.At)?.Kind is not (ThingKind.Hangar or ThingKind.JetHangar)).MinBy(c => V2.Distance(c.Pos, at)) is { } craft) return craft.Id;
        if (A.Trucks.Find(t => V2.Distance(t.Pos, at) < 4) is { } truck) return truck.Id;
        if (A.FuelTrucks.Find(t => V2.Distance(t.Pos, at) < 5) is { } fuel) return fuel.Id;
        return Pointed()?.Id ?? Called(m, m)?.Id ?? A.Ground.StripAt(m.X, m.Y)?.Id ?? 0;
    }
    void Hover()
    {
        int id = Under(); hovered = id; if (id == 0 || id == Chosen) return;
        Around(id, new(1, 1, 1, 0.55f)); HintPlain = true;
        if (A.Crafts.Find(c => c.Id == id) is { } c) { Hint = A.Pilots.Find(p => p.Id == c.Pilot)?.Name ?? A.Trips.Find(t => t.Id == c.Trip)?.Name ?? "Visitor"; HintMore = A.Describe(c); }
        else if (A.Trucks.Find(t => t.Id == id) is { } k) { Hint = "Builder truck"; HintMore = A.Describe(k); }
        else if (A.FuelTrucks.Find(t => t.Id == id) is { } u) { Hint = "Fuel truck"; HintMore = A.Describe(u); }
        else if (A.Ground.Find(id) is { } t) { Hint = t.Def.Name; HintMore = A.Ground.Lacks(t) ?? (A.Pilots.Find(p => p.Id == t.Pilot) is { } p ? $"Leased to {p.Name}" : t.Kind == ThingKind.JetHangar ? $"{Aerodrome.Bays - A.Locals.Where(p => p.Home == t.Id).Sum(p => p.Type.Size)} of {Aerodrome.Bays} spaces free" : t.Kind == ThingKind.Terminal ? $"Comfort {A.Comfort}, {A.InLounge} of {A.Seats} seats taken" : t.Parks ? A.Crafts.Exists(x => x.At == t.Id) ? "" : "Free" : ""); }
        else if (A.Ground.Strips.Find(s => s.Id == id) is { } s) { Hint = s.Name; HintMore = "Click for options"; }
        else if (A.Jobs.Find(j => j.Id == id) is { } j) { Hint = A.JobTitle(j); HintMore = $"Queue: {A.Jobs.IndexOf(j) + 1} of {A.Jobs.Count}"; }
    }

    Cover Surface() => Tool switch { FieldTool.DirtTaxiway => Cover.DirtTaxiway, FieldTool.Taxiway => Cover.Taxiway, _ => Cover.Road };

    /// <summary>Ordered work that this box touches.</summary>
    Work? Called(Vector2I a, Vector2I b) => A.Jobs.Find(j => Box(a, b).Any(c => j.Tiles.Skip(j.Done).Contains(c) || j.Kind != JobKind.Remove && j.Thing?.Covers(c % Grounds.W, c / Grounds.W) == true || j.Kind != JobKind.Pave && j.After?.Covers(c % Grounds.W, c / Grounds.W) == true && !A.Ground.Strips.Exists(s => s.Covers(c % Grounds.W, c / Grounds.W))));

    /// <summary>How letting go looks and sounds.</summary>
    void Feel(bool ok) { View.Plan.Hand.Release(ok); Sounds.Play(ok ? Sound.Place : Sound.Refuse); }

    void Commit(Vector2I a, Vector2I b)
    {
        switch (Tool)
        {
            case FieldTool.DirtTaxiway or FieldTool.Taxiway or FieldTool.Road: 
                {
                    List<int> way = stroke is null ? [Grounds.At(a.X, a.Y)] : [.. stroke.Tiles]; stroke = null; bool ok = Did(A.OrderSurface(way, Surface())); Feel(ok); int n = 0;
                    if (ok) foreach (var leg in Legs(way)) View.Plan.Hand.Flash(leg, PlanView.Tint(Fit.Ordered) with { A = 1 }, n++ * 0.03f); break;
                }
            case FieldTool.Thing:
                {
                    var row = anchor is null ? [Snap(Kind)] : InRow(anchor); anchor = null; int n = 0; string? why = null; foreach (var t in row) { var no = A.OrderThing(Kind, t.X, t.Y, t.Rot); if (no is null) { View.Plan.Hand.Flash(PlanView.Tiles(t.X, t.Y, t.W, t.H), PlanView.Tint(Fit.Ordered) with { A = 1 }, n * 0.045f); n++; } else why ??= no; }
                    Did(n == 0 ? why : null); Sounds.Play(n > 0 ? Sound.Place : Sound.Refuse); if (n > 0) { Rot = row[0].Rot; if (n > 1) Say($"{n} ordered."); } break;
                }
            case FieldTool.Move when moving == 0: if (Pointed() is { } o) { moving = o.Id; Rot = o.Rot; turned = false; Sounds.Play(Sound.Drop, 1.5f); } else Say("Click a building."); break;
            case FieldTool.Move: { var t = Snap(A.Ground.Find(moving)!.Kind, moving); bool ok = Did(A.OrderMove(moving, t.X, t.Y, t.Rot)); if (ok) { moving = 0; View.Plan.Hand.Flash(PlanView.Tiles(t.X, t.Y, t.W, t.H), PlanView.Tint(Fit.Ordered) with { A = 1 }); } Sounds.Play(ok ? Sound.Place : Sound.Refuse); break; }
            case FieldTool.Runway or FieldTool.PavedRunway: if (a == b) Say("Drag to draw a runway."); else Feel(Did(A.OrderStrip(GhostStrip(a, b), Tool == FieldTool.PavedRunway))); break;
            case FieldTool.Lengthen: { var (s, by, start) = Pull(a, b); if (s is null) Say("Drag from the end of a runway."); else Feel(Did(A.OrderLonger(s, by, start))); break; }
            case FieldTool.Remove:
                if (a == b && Pointed() is { } gone) { Feel(Did(A.OrderRemove(gone))); break; }
                if (Called(a, b) is { } job) { float back = MathF.Round(job.Cost * (1 - job.Progress)); A.Withdraw(job); Feel(true); Say($"Cancelled. {Ui.Money(back)} refunded."); hud.Refresh(); break; }
                Feel(Did(A.OrderClear(Box(a, b)))); break;
        }
    }

    void Click()
    {
        Chosen = Under();
        if (Chosen == 0 && A.Parties.Find(p => (p.State is PartyState.ToPlane or PartyState.Leaving or PartyState.Lounge or PartyState.Entering) && V2.Distance(p.Pos, Mouse()) < 4) is { } party) Say(A.Describe(party));
        if (A.Ground.Strips.Find(s => s.Id == Chosen) is { } s) hud.OpenRunway(s); else hud.CloseRunway();
        hud.Refresh();
    }

    void StartPath() => stroke = Paving && dragFrom is { } s && Grounds.In(s.X, s.Y) ? new(s.X, s.Y, way => A.PlanSurface(way, Surface()).why is null) : null;
    float rightMoved;
    /// <summary>Every move counts while drawing a path, not only where the mouse is once a frame.</summary>
    public override void _Input(InputEvent e) { if (stroke is not null && dragFrom is not null && e is InputEventMouseMotion) Follow(); }
    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } tap && Designing) { if (tap.Pressed) DesignPress(); else DesignRelease(); }
        else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            if (b.Pressed) { if (Tool == FieldTool.Select) Click(); else { dragFrom = Cell(); anchor = Tool == FieldTool.Thing ? Snap(Kind) : null; pressedAt = Mouse(); StartPath(); View.Plan.Hand.Press(new(pressedAt.X, pressedAt.Y)); Sounds.Play(Sound.Tick, 0.8f); } }
            else if (dragFrom is { } from) { Follow(); Commit(from, Cell()); dragFrom = null; anchor = null; rested = moving == 0 ? Cell() : null; }
        }
        // A right click puts the tool away. Dragging with the right button moves the camera.
        if (e is InputEventMouseMotion move && move.ButtonMask.HasFlag(MouseButtonMask.Right)) rightMoved += move.Relative.Length();
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right } r) { if (r.Pressed) rightMoved = 0; else if (rightMoved < 6) Back(); }
        if (e is InputEventKey { Pressed: true, Echo: false } q && Designing && q.Keycode is not (Key.Space or Key.H or (>= Key.Key1 and <= Key.Key6))) DesignKey(q);
        else if (e is InputEventKey { Pressed: true, Echo: false } k)
            switch (k.Keycode)
            {
                case Key.Space: Paused = !Paused; break;
                case >= Key.Key1 and <= Key.Key5: SetSpeed(Speeds[k.Keycode - Key.Key1].speed); break;
                case Key.R: Rot = (Rot + 1) & 3; turned = true; break;
                case Key.M: Pick(FieldTool.Move); break;
                case Key.X: Pick(FieldTool.Remove); break;
                case Key.B: hud.NextCategory(); break;
                case Key.H: hud.Visible = !hud.Visible; break;
                case Key.Escape: if (!Back() && !hud.Close()) hud.Open(FieldWindow.Menu); break;
                case Key.Z when k.CtrlPressed: CallOffLast(); break;
            }
    }
    public void CallOffLast()
    {
        if (A.Jobs.FindLast(j => !j.Started) is not { } last) { Say("Nothing to undo."); return; }
        if (last.Thing is { } t) View.Plan.Hand.Flash(PlanView.Tiles(t.X, t.Y, t.W, t.H), PlanView.Tint(Fit.Bad) with { A = 1 });
        A.Withdraw(last); Sounds.Play(Sound.Drop); Say($"Cancelled: {A.JobTitle(last)}."); hud.Refresh();
    }
    /// <summary>One step back: drop what is held, then the tool, then the choice.</summary>
    bool Back()
    {
        if (Designing) return DesignBack();
        if (dragFrom is not null) { dragFrom = null; stroke = null; anchor = null; View.Plan.Hand.Drop(); Sounds.Play(Sound.Drop); } else if (moving != 0) moving = 0; else if (Building) { Pick(FieldTool.Select); hud.OpenCategory(""); } else if (Chosen != 0) { Chosen = 0; hud.CloseRunway(); hud.Refresh(); } else return false;
        return true;
    }

    // ---- Hands-free runs for tests and screenshots ----

    async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    /// <summary>Builds a few things with a slow, visible mouse, to film with --write-movie.</summary>
    async System.Threading.Tasks.Task Demo()
    {
        var hand = new DemoHand(this, hud); Vector2 On(Vector2 t) { var p = Grounds.Mid(Grounds.At((int)t.X, (int)t.Y)); return OnScreen(p.X, p.Y); }
        await hand.Wait(10); await hand.Hit("Taxiways & roads"); await hand.Hit("Dirt taxiway"); await hand.Pull(On, new(50, 15), new(64, 15), new(70, 12));
        await hand.Hit("Buildings"); await hand.Hit("Small hangar"); await hand.Pull(On, new(54, 18), new(62, 18)); await hand.Hit("Remove"); await hand.Pull(On, new(51, 14), new(57, 16)); await hand.Hit("Select"); await hand.Wait(30);
    }

    async void Automate()
    {
        var a = Main.Args; hud.Close(); if (a.ContainsKey("storms")) A.Thunderstorms = true;      // --storms on allows thunderstorms, which are off otherwise
        if (a.ContainsKey("tryui")) { await TryUi(); return; }
        if (a.ContainsKey("beam")) A.Ground.Strips[0].Beam = true;      // --beam on starts with a landing beam, and --careless on approves everything
        Action think; if (A.Stage >= 2) { var p = new ExecutivePlayer(A, !a.ContainsKey("careless")); think = p.Think; } else if (A.Ranges) { var p = new RangePlayer(A, RangeStyle.StarOrGap); think = p.Think; } else { var p = new FieldPlayer(A, !a.ContainsKey("careless")); think = p.Think; } double until = 0;
        if (a.TryGetValue("days", out var days)) until = int.Parse(days) * 1440 + Aerodrome.StartMinute;
        if (a.TryGetValue("until", out var time) && time.Split(':') is [var h, var mm]) until = Math.Max(0, Math.Ceiling((until - Aerodrome.StartMinute) / 1440)) * 1440 + int.Parse(h) * 60 + int.Parse(mm);
        while (A.Now < until) { A.Step(); if (!a.ContainsKey("alone")) think(); }
        if (a.TryGetValue("wait", out var state)) for (int i = 0; i < 60000 && !A.Crafts.Exists(c => c.State.ToString().Equals(state, StringComparison.OrdinalIgnoreCase) && (state != "landing" || c.Height is > 0 and < 5)); i++) { A.Step(); if (!a.ContainsKey("alone")) think(); }
        if (a.TryGetValue("site", out var part)) { var s = part.Split(','); var what = s.Length > 1 ? Enum.Parse<ThingKind>(s[1], true) : ThingKind.Hangar; for (int i = 0; i < 600000 && !A.Jobs.Exists(j => j.Thing?.Kind == what && j.Started && j.Progress >= float.Parse(s[0])); i++) { A.Step(); if (!a.ContainsKey("alone")) think(); } }      // --site 0.5 runs until a hangar is half built, and --site 0.5,Terminal until a terminal is
        if (a.ContainsKey("impatient")) for (int i = 0; i < 400000 && !A.Impatient.Any(); i++) { think(); A.Step(); }      // --impatient waits for a jet that wants to leave while the runway is taken
        if (a.ContainsKey("guests")) for (int i = 0; i < 200000 && A.InLounge < 4; i++) { A.Step(); think(); }      // --guests waits for people in the terminal
        if (a.ContainsKey("risky")) for (int i = 0; i < 400000 && !A.Asking.Any(t => t.Jet && A.CantApprove(t) is null && A.Tight(t)?.StartsWith("Risky") == true); i++) { think(); A.Step(); }      // --risky waits for a jet that could use a stand whose guests may not have left
        if (a.ContainsKey("tight")) for (int i = 0; i < 400000 && !A.Asking.Any(t => t.Visitor && A.CantApprove(t) is null && A.Tight(t) is not null); i++) A.Step();      // --tight waits for a request that fits a tie-down with little time to spare
        if (a.TryGetValue("asking", out var many)) for (int i = 0; i < 60000 && A.Asking.Count() < (int.TryParse(many, out int n) ? n : 1); i++) A.Step();        // --asking 2 waits for two open requests
        if (a.TryGetValue("desk", out var took)) { A.AutoLocals = A.AutoVisitors = true; int n = int.Parse(took); var tell = A.DeskBooked!; A.DeskBooked = t => { n--; tell(t); }; for (int i = 0; i < 400000 && n > 0; i++) A.Step(); A.DeskBooked = tell; }      // --desk 1 waits for the front desk to book a flight
        foreach (var (l, _) in floating) l.QueueFree(); floating.Clear();
        if (a.TryGetValue("view", out var view)) { var v = view.Split(',').Select(float.Parse).ToArray(); Camera.Set(new(v[0], 0, v[1]), v[2], v[3], v[4]); }
        if (a.ContainsKey("nohud")) hud.Visible = false;
        if (a.TryGetValue("board", out var onto)) await ShowBoard(onto);      // --board on opens the plan of the trial, --board push holds a visit so that others slide aside
        if (a.TryGetValue("category", out var cat)) hud.OpenCategory(cat);
        if (a.TryGetValue("panel", out var panel)) { var w = Enum.Parse<FieldWindow>(panel, true); if (w == FieldWindow.Runway) hud.OpenRunway(A.Ground.Strips[0]); else hud.Open(w); }
        if (a.TryGetValue("trytime", out var later)) hud.Try(A.Asking.FirstOrDefault() ?? A.Trips.First(t => t.State == TripState.Booked && t.Next is { Started: false } m && m.At > A.Now + 60), int.Parse(later));      // --trytime 40 tries a flight 40 minutes later in the schedule
        if (a.TryGetValue("park", out var row) && A.Trips.FirstOrDefault(Aerodrome.CanSwitch) is { } guest)
        {   // --panel schedule --park 3 holds a visit over the third parking row
            if ((int)(guest.Moves[0].At / 1440) > (int)(A.Now / 1440)) hud.ShowTomorrow(); await Frames(20); double mid = guest.Moves[0].At + 10; var over = hud.OnPlace(A.Ground.Things.Where(t => t.Parks).OrderBy(t => t.Kind).ElementAt(int.Parse(row) - 1), mid); var on = hud.OnPlace(A.Spot(guest.Spot)!, mid);
            Point(on); await Frames(2); Input.ParseInputEvent(new InputEventMouseButton { Position = on, GlobalPosition = on, ButtonIndex = MouseButton.Left, Pressed = true }); await Frames(2); Point(on + new Vector2(0, 12)); await Frames(2); Point(over); await Frames(3);
        }
        if (a.TryGetValue("tool", out var use))
        {   // --tool DirtTaxiway,10,-105,199,-132 drags from one place to another and holds
            var at = use.Split(','); if (Enum.TryParse<FieldTool>(at[0], out var t)) Pick(t); else Pick(FieldTool.Thing, Enum.Parse<ThingKind>(at[0]));
            await Frames(3); Point(OnScreen(float.Parse(at[1]), float.Parse(at[2]))); if (at.Length > 3) { await Frames(1); dragFrom = Cell(); StartPath(); if (Tool == FieldTool.Thing) { anchor = Snap(Kind); pressedAt = Mouse(); } for (int i = 3; i + 1 < at.Length; i += 2) { Point(OnScreen(float.Parse(at[i]), float.Parse(at[i + 1]))); await Frames(2); } }
        }
        if (a.TryGetValue("design", out var steps)) await DrawSteps(steps, a.ContainsKey("holding"));      // --design build,150,10,158,18/lounge,154,14/door,154,10 draws in the terminal designer, and --holding on keeps the last drag going
        if (a.ContainsKey("jobs")) { A.Money += 9000; foreach (int x in new[] { 60, 64, 68 }) A.OrderThing(ThingKind.TieDown, x, 13, 2); Chosen = A.Jobs[^1].Id; }       // --jobs orders a few buildings and picks the last
        if (a.ContainsKey("demo")) { await Demo(); GetTree().Quit(); return; }
        if (a.ContainsKey("commit") && dragFrom is { } start) { Commit(start, Cell()); dragFrom = null; anchor = null; }
        if (a.TryGetValue("select", out var kind)) Chosen = A.Ground.Things.First(t => t.Kind == Enum.Parse<ThingKind>(kind, true)).Id;
        if (a.TryGetValue("near", out var close) && A.Ground.Find(Chosen) is { } mark) { var v = close.Split(',').Select(float.Parse).ToArray(); Camera.Set(new(mark.Center.X, 0, mark.Center.Y), v[0], v[1], v[2]); RenderingServer.RenderLoopEnabled = false; await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout); RenderingServer.RenderLoopEnabled = true; }      // --near 0,50,40 looks at what --select chose: which way, how steep, how far
        hud.Refresh(); if (a.ContainsKey("save")) Save();
        if (a.ContainsKey("measure")) SlowForRequests = false; if (a.TryGetValue("measure", out var rounds)) { if (a.TryGetValue("speed", out var pace)) Speed = steady = float.Parse(pace); Paused = false; AddChild(new FieldTest(hud, View, rounds.Length > 0 ? int.Parse(rounds) : 6)); return; }
        if (a.TryGetValue("run", out var length))
        {
            if (a.TryGetValue("speed", out var fast)) Speed = steady = float.Parse(fast); Paused = false; if (length.Length == 0) return;
            await ToSignal(GetTree().CreateTimer(double.Parse(length)), SceneTreeTimer.SignalName.Timeout); if (!a.ContainsKey("shot")) { GetTree().Quit(); return; }
        }
        if (a.ContainsKey("shot")) await Main.Shoot(a.TryGetValue("frames", out var fr) ? int.Parse(fr) : 12);
    }

    Vector2 OnScreen(float x, float y) => Camera.Cam.UnprojectPosition(new(x, 0, y)) * GetViewport().GetScreenTransform().Scale;
    static void Point(Vector2 p) { Input.WarpMouse(p); Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p }); }

    /// <summary>Clicks through the first day with real input events, to catch broken controls.</summary>
    async System.Threading.Tasks.Task TryUi()
    {
        void Press(Vector2 p, bool down) => Input.ParseInputEvent(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Left, Pressed = down });
        async System.Threading.Tasks.Task Drag(Vector2 a, Vector2 b) { Point(a); await Frames(2); Press(a, true); await Frames(2); Point(b); await Frames(2); Press(b, false); await Frames(3); }
        async System.Threading.Tasks.Task Draw(params (int x, int y)[] way) { Point(Tile(way[0].x, way[0].y)); await Frames(2); Press(Tile(way[0].x, way[0].y), true); foreach (var (x, y) in way) { Point(Tile(x, y)); await Frames(2); } Press(Tile(way[^1].x, way[^1].y), false); await Frames(3); }
        Button Find(string text) => hud.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(q => (q.Text.StartsWith(text) || q.Name == text.Replace(" ", "")) && q.IsVisibleInTree() && !q.Disabled) ?? throw new Exception($"There is no button \"{text}\".");
        async System.Threading.Tasks.Task Click(string text, bool last = false) { hud.Refresh(); await Frames(3); var p = (last ? hud.FindChildren("*", "Button", true, false).OfType<Button>().Last(q => (q.Text == text || q.Name == text.Replace(" ", "")) && q.IsVisibleInTree() && !q.Disabled) : Find(text)).GetGlobalRect().GetCenter() * GetViewport().GetScreenTransform().Scale; await Drag(p, p); }
        Vector2 Tile(int x, int y) { var p = Grounds.Mid(Grounds.At(x, y)); return OnScreen(p.X, p.Y); }
        RenderingServer.RenderLoopEnabled = false; GetViewport().Disable3D = true; int fails = 0; SlowForRequests = false;
        void Expect(bool ok, string what) { GD.Print((ok ? "ok    " : "FAIL  ") + what); if (!ok) fails++; }
        Trip? Visitor() { for (int i = 0; i < 40000; i++) { A.Step(); if (A.Asking.FirstOrDefault(t => t.Visitor && A.Clashes(t).Count == 0) is { } t) return t; } return null; }
        try
        {
            await Frames(5); Expect(Paused && A.Ticks == 0, "it starts paused");
            if (A.Stage >= 2) { await TryJets(Drag, x => Click(x), Tile, Expect); throw new OperationCanceledException(); }
            if (A.Ranges) { await TryBoard(Drag, x => Click(x), Press, Expect); throw new OperationCanceledException(); }
            Camera.Set(new(80, 0, -100), 0, 65, 260); await Frames(3);
            await Click("Taxiways"); await Click("Dirt taxiway"); Expect(Tool == FieldTool.DirtTaxiway, "pick the taxiway tool");
            await Draw((50, 15), (60, 15), (60, 13), (60, 15), (71, 15), (71, 12)); Expect(A.Jobs.Count == 1 && A.Jobs[0].Tiles.Count == 25 && A.Money < 6000, "a taxiway follows the mouse, and dragging back undoes a part");
            await Click("Buildings"); await Click("Small hangar"); await Drag(Tile(50, 18), Tile(50, 18)); Expect(A.Jobs.Count == 2 && A.WillReach(A.Jobs[1].Thing!), "order a hangar, which snaps to the planned taxiway");
            await Click("Tie-down"); await Drag(Tile(58, 17), Tile(62, 17)); Expect(A.Jobs.Count == 5, "drag a row of three tie-downs");
            for (int i = 0; i < 3; i++) { Input.ParseInputEvent(new InputEventKey { Keycode = Key.Z, CtrlPressed = true, Pressed = true }); await Frames(2); } Expect(A.Jobs.Count == 2, "Ctrl+Z calls them off");
            foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventMouseButton { Position = Tile(80, 25), GlobalPosition = Tile(80, 25), ButtonIndex = MouseButton.Right, Pressed = down }); await Frames(2); } Expect(Tool == FieldTool.Select, "a right click puts the tool away");
            await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout); Expect(hud.BarAtBottom, "the build bar is back at the bottom"); await Drag(Tile(50, 17), Tile(50, 17)); Expect(Chosen == A.Jobs[1].Id, "click a building site"); await Click("Earlier"); Expect(A.Jobs[0].Kind == JobKind.Build, "and put it earlier in line"); await Click("Later"); Expect(A.Jobs[1].Kind == JobKind.Build, "or later"); Chosen = 0;
            await Click("Builders"); await Frames(20); float far = Camera.Distance; foreach (var spot in new[] { hud.WindowMiddle, Tile(80, 5) }) { Point(spot); await Frames(3); for (int i = 0; i < 12; i++) foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventMouseButton { Position = spot, GlobalPosition = spot, ButtonIndex = MouseButton.WheelDown, Pressed = down, Factor = 1 }); await Frames(1); } if (spot == hud.WindowMiddle) Expect(Camera.Distance == far, "scrolling past the end of a menu doesn't zoom"); else Expect(Camera.Distance > far, "but over the field it does"); }
            Camera.Set(new(80, 0, -100), 0, 65, 260); await Click("Move to top", true); Expect(A.Jobs[0].Kind == JobKind.Build, "put it first in the queue"); await Click("Cancel"); Expect(A.Jobs.Count == 1, "call it off"); await Click("Close");
            await Click("Select"); await Click("10×"); await Frames(20); Expect(A.Ticks > 0 && !Paused && Speed == 10, "time runs"); await Click("Pause"); Expect(Paused, "pause");
            var t = Visitor()!; await Frames(30); await Click("Approve"); Expect(t.State == TripState.Booked || A.Trips.Any(x => x.State == TripState.Booked), "approve a landing");
            Visitor(); await Frames(30); int asking = A.Asking.Count(); await Click("Decline"); Expect(A.Asking.Count() == asking - 1, "decline one");
            await Click("Pilots"); int based = A.Locals.Count(); await Click("Lease "); Expect(A.Locals.Count() == based + 1, "lease a tie-down"); await Click("Close");
            // Drag a booked landing on the timeline to 20 minutes later, and ask.
            var plan = A.Trips.First(x => x.State == TripState.Booked && x.Next is { Started: false } n && n.At > A.Now + 40); plan.Limit = 2; await Click("Schedule"); await Frames(30); if (plan.Next!.At >= Math.Floor(A.Now / 1440 + 1) * 1440) await Click("Tomorrow"); double was = plan.Next!.At;
            await Drag(hud.OnTimeline(plan, was), hud.OnTimeline(plan, was + 20)); Expect(plan.Next!.At == was && hud.Moved, "dragging a bar only tries a time"); await Click("AskPilot"); Expect(plan.Next!.At == was + 20 && plan.State == TripState.Booked, "asking books it"); await Click("All 24 hours"); await Click("Close");
            if (Visitor() is { } ask) { ask.Limit = 0.4; await Frames(30); await Click("Reschedule"); await Frames(30); Expect(hud.Picked is not null, "pick a time from a request"); hud.PickFlight(ask); double first = ask.Moves[0].At; hud.TryTime(0, first + (int)(ask.Slack * 0.8 / 5) * 5, true); await Click("AskPilot"); Expect(ask.State == TripState.Asking && ask.Moves[0].At == first && ask.Noes == 1, "a no leaves the request open"); await Click("Close"); }
            List<Trip> two = []; for (int i = 0; i < 40000 && two.Count < 2; i++) { A.Step(); two = [.. A.Trips.Where(x => x.State is TripState.Booked or TripState.Asking && x.Moves.Count > 1 && x.Moves[0] is { Started: false, Done: false } n && n.At > A.Now + 30).Take(2)]; } Expect(two.Count == 2, "two flights to shuffle");
            if (two.Count == 2)
            {
                await Click("Schedule"); hud.PickFlight(two[0]); hud.TryTime(0, two[0].Moves[0].At + 10, false); hud.PickFlight(two[1]); hud.TryTime(1, two[1].Moves[^1].At + 10, false); hud.PickFlight(two[0]); await Frames(3);
                Expect(hud.Moved && hud.Draft(two[1]) is not null, "two flights can be tried at once"); await Click("Reset"); Expect(!hud.Moved && hud.Draft(two[1]) is not null, "resetting one keeps the other"); var was2 = two[1].State; two[1].State = TripState.Over; Expect(!hud.Drafted.Any(), "a flight that is over drops out"); two[1].State = was2; await Click("Close"); Expect(!hud.Drafted.Any(), "closing drops them");
            }
            var guest = A.Trips.FirstOrDefault(Aerodrome.CanSwitch); for (int i = 0; i < 60000 && guest is null; i++) { if (i % 50 == 0) foreach (var q in A.Asking.Where(q => q.Visitor && A.CantApprove(q) is null).ToList()) A.Approve(q); A.Step(); guest = A.Trips.FirstOrDefault(Aerodrome.CanSwitch); }
            A.Money += 1000; for (int n = 0; n < 31 * 9 * 4; n++) if (A.OrderThing(ThingKind.TieDown, 40 + n % 31, 12 + n / 31 % 9, n / 279) is null) { if (guest is not null && A.CantPark(guest, A.Jobs[^1].Thing!) is null) break; A.Withdraw(A.Jobs[^1]); }
            Expect(guest is not null, "a booked visitor"); if (guest is not null)
            {
                await Click("Schedule"); if ((int)(guest.Moves[0].At / 1440) > (int)(A.Now / 1440)) await Click("Tomorrow"); await Frames(20); double mid = guest.Moves[0].At + 10, at1 = guest.Moves[0].At; int had = guest.Spot; var goal = A.Jobs[^1].Thing!;
                await Drag(hud.OnPlace(A.Spot(had)!, mid), hud.OnPlace(goal, mid)); Expect(guest.Spot == goal.Id && guest.Moves[0].At == at1 && !hud.Moved, "drag a visit to another tie-down"); await Click("Close");
            }
            bool pop = Sounds.RequestPop; await Click("RequestSound"); Expect(Sounds.RequestPop != pop, "the request sound switches"); await Click("RequestSound"); Expect(Sounds.RequestPop == pop, "and back");
            await Click("Money"); await Click("Close"); await Click("Office"); await Click("Build front desk"); Expect(A.Jobs.Exists(j => j.Kind == JobKind.Desk), "order the front desk"); await Click("Close");
            Camera.Set(new(120, 0, -140), 0, 60, 120); await Frames(3); await Drag(Tile(62, 10), Tile(62, 10)); await Click("LaterCloseat"); await Click("SetClosing"); Expect(A.Ground.Strips[0].Closed == Closure.Open, "scheduling a closure asks first"); await Click("Back"); A.Money += 2000; await Click("Landing beam"); Expect(A.Jobs.Exists(j => j.Kind == JobKind.Beam), "order a landing beam"); A.Withdraw(A.Jobs.Find(j => j.Kind == JobKind.Beam)!); await Frames(30); await Click("Close now"); Expect(A.Ground.Strips[0].Closed == Closure.Open, "closing shows who it hits first"); await Click("Close runway"); Expect(A.Ground.Strips[0].ClosedAt(A.Now), "close the runway");
            await Click("Reopen"); Expect(!A.Ground.Strips[0].ClosedAt(A.Now), "open it again"); A.Money += 20_000; await Frames(30); await Click("Pave at night"); await Click("Pave"); Expect(A.Jobs.Exists(j => j.Kind == JobKind.Pave), "pave at night"); await Click("Close");
            await Click("Runways"); await Click("Extend runway"); Expect(Tool == FieldTool.Lengthen, "pick the lengthening tool"); await Click("Paved runway"); Expect(Tool == FieldTool.PavedRunway, "pick the paved runway tool"); int jobs = A.Jobs.Count; Camera.Set(new(95, 0, -170), 0, 65, 300); await Frames(3); await Drag(Tile(46, 4), Tile(72, 4)); Expect(A.Jobs.Count == jobs + 1 && A.Jobs[^1].After?.AllPaved != false, "draw a paved runway"); await Click("Select");
            var tie = A.Ground.Things.First(x => x.Kind == ThingKind.TieDown && A.Locals.All(p => p.Home != x.Id) && A.Trips.All(q => q.Spot != x.Id)); A.Withdraw(A.Jobs[^1]); Camera.Set(new(tie.Center.X, 0, tie.Center.Y), 0, 65, 160); await Frames(3); await Drag(OnScreen(tie.Center.X, tie.Center.Y), OnScreen(tie.Center.X, tie.Center.Y)); Expect(Chosen == tie.Id, "click a tie-down"); await Click("Sell $"); Expect(A.Jobs.Exists(j => j.Kind == JobKind.Remove && j.Thing!.Id == tie.Id), "sell it"); await Click("Select");
            // The clock slows down for a request, and goes back once it is answered.
            foreach (var q in A.Asking.ToList()) A.Decline(q); SlowForRequests = true; await Click("20×"); Expect(Speed == 20, "20×"); double real = Time.GetTicksMsec(); while (!A.Asking.Any() && Time.GetTicksMsec() - real < 60000) await Frames(1); await Frames(2);
            Expect(Speed == 1 && Resume == 20 && !Paused, "a request slows the clock"); foreach (var q in A.Asking.ToList()) A.Decline(q); await Frames(3); Expect(Speed == 20 && Resume == 0, "an answer speeds it up again");
            while (!A.Asking.Any() && Time.GetTicksMsec() - real < 90000) await Frames(1); await Frames(2); await Click("3×"); foreach (var q in A.Asking.ToList()) A.Decline(q); await Frames(3); Expect(Speed == 3, "a speed picked meanwhile stays"); SlowForRequests = false; await Click("10×");
            while (A.Day == 1) A.Step(); A.Trips.RemoveAll(x => x.State == TripState.Asking); while (!A.Quiet) A.Step(); await Frames(2); await Click("100×"); Expect(Speed == 100, "a faster speed at night");
            while (A.Quiet) A.Step(); await Frames(3); Expect(Speed == 10, "which drops back when someone is up");
            await Click("Menu"); var slider = hud.FindChildren("VolumeNature", "HSlider", true, false).OfType<HSlider>().First(); var bar = slider.GetGlobalRect(); float loud = Volumes.Get(Channel.Nature), screen = GetViewport().GetScreenTransform().Scale.X;
            await Drag(bar.GetCenter() * screen, new Vector2(bar.Position.X + bar.Size.X * 0.2f, bar.GetCenter().Y) * screen); Expect(Volumes.Get(Channel.Nature) is > 0.1f and < 0.3f, "turn nature down"); Volumes.Set(Channel.Nature, loud); await Click("Close");
            await Click("Pause"); Save(); var again = Aerodrome.Load(Saves.ReadAirport(slot, false)); Expect(again.Save() == A.Save(), "save and load");
        }
        catch (OperationCanceledException) { }      // the other stage has its own list
        catch (Exception e) { GD.PrintErr(e.Message); fails++; }
        // A scene that hangs nowhere is never freed, and can crash the game as it closes. Only a debug build counts them.
        await Frames(3); int lost = (int)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount); if (lost > 0) Node.PrintOrphanNodes(); Expect(lost == 0, $"nothing is left behind ({lost})");
        GD.Print(fails == 0 ? "All controls work." : $"{fails} controls failed."); GetTree().Quit(fails);
    }
}
