using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

// The screen for directing planes live, which is a trial: a picture of the circuit, cards for whoever needs an answer, and how the day went.

public partial class FieldScreen
{
    bool wasBusy, toMorning; readonly HashSet<int> asking = []; 
    /// <summary>The clock while somebody needs an answer. Planes give more time to think than requests do, so it stays quicker than 1×.</summary>
    float SlowSpeed => A.Live ? 3 : 1;

    public void Direct(Craft c, bool go)
    {
        string what = A.LiveWish(c), name = A.NameFor(c); if (A.Order(c, go) is { } why) { Say(why, true); Sounds.Play(Sound.Refuse); return; }
        Sounds.Play(go ? Sound.Place : Sound.Drop, go ? 1.25f : 1); Say($"{name}: {(go ? what switch { "Landing" => "cleared to land", "Takeoff" => "cleared for takeoff", _ => "cleared for a touch-and-go" } : "wait")}."); hud.Refresh();
    }
    /// <summary>The plane nearest the mouse that can be directed. Planes in the air count where they are drawn, not where their shadow is.</summary>
    Craft? Pointed2()
    {
        var mouse = Pointer; Craft? best = null; float near = 42;
        foreach (var c in A.Crafts.Where(A.CanOrder)) { var at = new Vector3(c.Pos.X, c.Height + 1.5f, c.Pos.Y); if (Camera.Cam.IsPositionBehind(at)) continue; float d = Camera.Cam.UnprojectPosition(at).DistanceTo(mouse); if (d < near) { near = d; best = c; } }
        return best;
    }
    public void NextAsker()
    {
        var all = A.Askers.OrderBy(c => c.Due).ToList(); if (all.Count == 0) { Say("Nobody is waiting for an answer."); return; }
        var c = all[(all.FindIndex(x => x.Id == Chosen) + 1) % all.Count]; Chosen = c.Id; hud.Refresh();
    }
    /// <summary>Notices who started asking, slows the clock for them, and ends the day when everybody is down.</summary>
    void MindLive()
    {
        if (!A.Live) return;
        if (toMorning && (Paused || Speed != 20 && Resume == 0 || A.Minute < A.Dusk && A.Minute > A.Dawn)) toMorning = false; else if (toMorning && A.Quiet && Resume == 0) { toMorning = false; SetSpeed(100); steady = 3; }
        bool busy = A.NeedsDirecting; if (busy && !wasBusy) Slow(); wasBusy = busy;
        foreach (var c in A.Askers) if (asking.Add(c.Id)) Sounds.Request(); asking.RemoveWhere(id => !A.Crafts.Exists(c => c.Id == id && c.Asks));
        if (!Paused && A.DayFlown && !A.LiveToday.Shown) { A.LiveToday.Shown = true; Paused = true; hud.Open(FieldWindow.Results); }
    }
    /// <summary>Runs on to the morning as fast as it may, and goes back to 3× when planes move again.</summary>
    public void ToMorning() { hud.Close(); SetSpeed(20); toMorning = true; }

    /// <summary>Tries the controls for directing planes with real input events.</summary>
    async System.Threading.Tasks.Task TryLive(Func<Vector2, Vector2, System.Threading.Tasks.Task> drag, Func<string, System.Threading.Tasks.Task> click, Action<bool, string> expect)
    {
        bool Until(Func<bool> done) { for (int i = 0; i < 60000 && !done(); i++) A.Step(); return done(); }
        async System.Threading.Tasks.Task Right(Vector2 p) { Point(p); await Frames(2); foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Right, Pressed = down }); await Frames(2); } }
        float scale = GetViewport().GetScreenTransform().Scale.X; async System.Threading.Tasks.Task Press(Key k) { Input.ParseInputEvent(new InputEventKey { Keycode = k, Pressed = true }); await Frames(2); }
        expect(Until(() => A.Askers.Count() >= 2), "two planes want the runway at once"); await Frames(30); var two = A.Askers.Take(2).ToList();
        await Press(Key.Tab); expect(A.Askers.Any(c => c.Id == Chosen), "Tab picks somebody who asks"); await Press(Key.Tab); await Right(hud.OnBoard(two[0]) * scale); expect(two[0].Told == Told.Wait, "right click on the picture: wait");
        await drag(hud.OnBoard(two[1]) * scale, hud.OnBoard(two[1]) * scale); expect(two[1].Told == Told.Go, "click on the picture: go");
        expect(Until(() => A.Askers.Any()), "somebody else asks"); await Frames(30); var c = A.Askers.First(); await click(A.LiveWish(c) switch { "Landing" => "Land", "Takeoff" => "Take off", _ => "Clear" }); expect(c.Told == Told.Go || A.Crafts.Exists(x => x.Told == Told.Go), "the button on a card clears a plane");
        expect(Until(() => A.Crafts.Exists(x => x.State == CraftState.Holding && x.Told != Told.Go)), "somebody waits at the runway"); var h = A.Crafts.First(x => x.State == CraftState.Holding && x.Told != Told.Go); Camera.Set(new(h.Pos.X, 0, h.Pos.Y), 0, 60, 110); await Frames(4);
        await Right(OnScreen(h.Pos.X, h.Pos.Y)); expect(h.Told == Told.Wait, "right click on a plane: wait"); await drag(OnScreen(h.Pos.X, h.Pos.Y), OnScreen(h.Pos.X, h.Pos.Y)); expect(h.Told == Told.Go, "click on a plane: go");
        SlowForRequests = true; Until(() => !A.NeedsDirecting && !A.Asking.Any()); await click("20×"); double real = Time.GetTicksMsec(); while (!A.NeedsDirecting && Time.GetTicksMsec() - real < 60000) await Frames(1); await Frames(2); expect(Speed == 3 && Resume == 20, "the clock drops to 3× when planes meet");
        real = Time.GetTicksMsec(); Resume = 20; Until(() => !A.NeedsDirecting && !A.Asking.Any()); await Frames(4); expect(Speed == 20 || A.NeedsDirecting, "and goes back after it"); SlowForRequests = false; Paused = true;
        await click("1Student"); expect(A.Students == 1, "one student at a time"); await click("3Students"); expect(A.Students == 3, "or three");
        expect(Until(() => A.DayFlown), "the day ends"); Paused = false; await Frames(20); expect(Paused && hud.Showing == "results", "and shows how it went"); await click("Skip to morning"); foreach (var q in A.Asking.ToList()) A.Decline(q); real = Time.GetTicksMsec(); while (Speed != 100 && Time.GetTicksMsec() - real < 30000) await Frames(1); expect(!Paused && Speed == 100, "on to the morning");
        Paused = true; Save(); var again = Aerodrome.Load(Saves.ReadAirport(slot, false)); expect(again.Save() == A.Save() && again.Live, "save and load");
    }
}

public partial class FieldHud
{
    CircuitBoard? board;
    public Vector2 OnBoard(Craft c) => board!.GlobalPosition + board.Spot(c);
    void MakeLive()
    {
        today.Visible = false; var over = new LiveTags(g); over.SetAnchorsPreset(Control.LayoutPreset.FullRect); root.AddChild(over); root.MoveChild(over, 0);
        board = new CircuitBoard(g); root.AddChild(board); root.MoveChild(board, today.GetIndex()); messageBox.OffsetTop += CircuitBoard.Tall - 40; doors[FieldWindow.Schedule].Visible = false;
    }

    string LiveKey() => !A.Live ? "" : string.Join(',', A.Askers.OrderBy(c => c.Id).Select(c => $"{c.Id}{A.LiveNote(c)}")) + $"|{A.Students}|{A.Crafts.Find(c => c.Id == g.Chosen && A.CanOrder(c))?.Told}";
    static Color Patience(Aerodrome a, Craft c) { double w = a.Now - c.Due; return w > LiveTuning.Lap ? Ui.Bad : w > LiveTuning.Prompt ? Ui.Gold : Ui.Soft; }
    static string GoWord(string wish) => wish switch { "Landing" => "Land", "Takeoff" => "Take off", _ => "Clear" };
    void FillLive()
    {
        if (!A.Live) return; var ask = A.Askers.OrderBy(c => c.Due).ToList();
        right.AddChild(Ui.Text(ask.Count == 0 ? "Runway: nobody waiting" : ask.Count == 1 ? "Runway: 1 plane asks" : $"Runway: {ask.Count} planes ask", 18, ask.Count == 0 ? Ui.Soft : Ui.Gold));
        foreach (var c in ask)
        {
            var v = Column(326); v.AddThemeConstantOverride("separation", 4); string wish = A.LiveWish(c); var name = Ui.Text(A.NameFor(c), 16); name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var wait = Live(rightLive, () => A.LiveWait(c), 14, Ui.Soft); rightLive.Add(() => wait.LabelSettings.FontColor = Patience(A, c)); v.AddChild(Row(name, wait)); v.AddChild(Wide($"{wish}  ·  {PlaneName(c.Plane)}", 14, Ui.Soft, 326));
            if (A.LiveNote(c) is { Length: > 0 } note) v.AddChild(Wide(note, 14, Ui.Gold, 326));
            v.AddChild(Row(Ui.Main(Ui.Button(GoWord(wish), () => g.Direct(c, true))), Ui.Button("Wait", () => g.Direct(c, false)))); right.AddChild(Card(v));
        }
        var row = Row(Ui.Text("Students", 14, Ui.Soft)); for (int i = 0; i <= LiveTuning.MostStudents; i++) { int n = i; var b = Ui.Button($"{n}", () => { A.Students = n; rightKey = ""; Refresh(); }, true); b.Slim(); b.Name = $"{n}Student{(n == 1 ? "" : "s")}"; b.SetPressedNoSignal(A.Students == n); b.TooltipText = "Student pilots practising at once in rush hours. $10 per touch-and-go. More is busier"; row.AddChild(b); }
        right.AddChild(row); right.AddChild(new HSeparator());
    }
    void LiveButtons(VBoxContainer v, Craft c) { if (A.Live && A.CanOrder(c)) v.AddChild(Row(Ui.Main(Ui.Button(GoWord(A.LiveWish(c)), () => g.Direct(c, true))), Ui.Button("Wait", () => g.Direct(c, false)))); }

    void LiveWelcome()
    {
        Head(A.FullName, "A trial: no timetable. Planes turn up, and you say who goes next.");
        Line("Clear or wait", Ui.Head, 17); Line("Left click a plane to clear it. Right click makes it wait. Use the picture of the circuit, the cards on the right or the planes themselves. Tab picks the next one.");
        Line("When it matters", Ui.Head, 17); Line("A plane with the runway to itself goes by itself. Two planes that want it at once turn yellow and ask. Clear one, and the other fits in behind it. With no answer they wait, and go when there is a gap.");
        Line("Waiting", Ui.Head, 17); Line($"Up to {LiveTuning.Prompt:F0} minutes is good, over {LiveTuning.Lap:F0} costs goodwill. A plane in the air loses a whole lap, a plane on the ground only minutes.");
        Line("The day", Ui.Head, 17); Line("Rush hours are 8 to 11 and 14:30 to 17:30. In between you can fast forward: the clock drops to 3× when planes meet. Build whenever you like, for example after dark.");
        window.AddChild(Row(Ui.Main(Ui.Button("Start", () => { Close(); g.SetSpeed(3); })), Ui.Button("Stay paused", () => Close())));
    }

    void Results()
    {
        var d = A.LiveToday; var book = A.Today; var old = A.LiveDays!.Count > 1 ? A.LiveDays[^2] : null; var before = A.Books.Count > 1 ? A.Books[^2] : null; Head($"Day {A.Day} done");
        void Number(string what, string now, string was = "") { var l = Wide(what, 16, Ui.Soft, 250); window.AddChild(Row(l, Wide(now, 17, Ui.White, 190), Ui.Text(was.Length > 0 ? $"Day {A.Day - 1}: {was}" : "", 14, Ui.Soft))); }
        Number("Landings and takeoffs", $"{d.Flights}", old is null ? "" : $"{old.Flights}"); Number("Touch-and-goes", $"{d.Touches}", old is null ? "" : $"{old.Touches}"); Number("Busiest hour", $"{d.Best} on the runway", old is null ? "" : $"{old.Best}");
        Number("Average wait", $"{d.Average:F0} min", old is null ? "" : $"{old.Average:F0} min"); if (d.Worst > LiveTuning.Prompt) Number("Longest wait", $"{d.Worst:F0} min, {d.WorstName}", old is null ? "" : $"{old.Worst:F0} min");
        Number("Go-arounds", $"{d.GoArounds}", old is null ? "" : $"{old.GoArounds}"); if (d.TurnedAway > 0) Number("Turned away", $"{d.TurnedAway}, no free tie-down"); Number("Goodwill", $"{A.Goodwill - book.Goodwill:+0.0;-0.0;0}");
        Number("Landing fees and fuel", Ui.Money(book.Sums[0] + book.Sums[1]), before is null ? "" : Ui.Money(before.Sums[0] + before.Sums[1]));
        Line("The field is quiet until dawn. A good time to build.", Ui.Soft); window.AddChild(Row(Ui.Main(Ui.Button("Build", () => Close())), Ui.Button("Skip to morning", g.ToMorning)));
    }
}

/// <summary>
/// The circuit seen from above, always in view: the runway, the way round it, and a dot for every plane. Left click clears a plane, right click makes it wait.
/// Under it stands how much traffic is still expected in each half hour.
/// </summary>
public partial class CircuitBoard : Control
{
    public const float Tall = 200; const float Low = 150, Pad = 14; readonly FieldScreen g; Aerodrome A => g.A; int over;
    public CircuitBoard() : this(null!) { }
    public CircuitBoard(FieldScreen g) { this.g = g; }
    Strip? S => A.Ground.Strips.Find(s => !s.ClosedAt(A.Now)) ?? A.Ground.Strips.FirstOrDefault(); float Length => (S?.Length ?? 30) * Grounds.Cell;
    const float Squeeze = 0.4f, Back = LiveTuning.TurnIn + (LiveTuning.FlyOn + 60) * Squeeze; float Front => Length + LiveTuning.Beyond + 130;
    Vector2 At(float a, float b)
    {   // the outer parts, where planes join and fly on, are squeezed
        if (a < -LiveTuning.TurnIn) a = -LiveTuning.TurnIn + (a + LiveTuning.TurnIn) * Squeeze;
        float x = Pad + (Size.X - Pad * 2) * Mathf.Clamp((a + Back) / (Back + Front), 0, 1), y = Low - 40 - 78 * Mathf.Min(b, LiveTuning.Wide) / LiveTuning.Wide - (b > LiveTuning.Wide ? 16 * Mathf.Min(1, (b - LiveTuning.Wide) / LiveTuning.JoinFrom) : 0); return new(x, y);
    }
    readonly Dictionary<int, Vector2> spots = [];
    /// <summary>Where a plane is drawn. On the ground they line up under the runway, so that none hides another.</summary>
    public Vector2 Spot(Craft c) { Place(); return spots.GetValueOrDefault(c.Id); }
    static bool Shows(Aerodrome a, Craft c) => c.State is CraftState.Circuit or CraftState.Touching or CraftState.Landing or CraftState.TakingOff or CraftState.Holding || c.State == CraftState.Taxiing || a.CanOrder(c);
    void Place()
    {
        spots.Clear(); if (S is not { } s) return; var row = new List<float>();
        foreach (var c in A.Crafts.Where(c => Shows(A, c)).OrderBy(c => c.Id))
        {
            var (a, b) = Aerodrome.Beside(s, c.Pos); if (c.State is CraftState.Circuit or CraftState.Touching or CraftState.Landing or CraftState.TakingOff || c.Strip != 0) { var p = At(a, Math.Max(0, b)); while (spots.Values.Any(o => o.DistanceTo(p) < 15)) p.Y += 15; spots[c.Id] = p; continue; }
            float x = At(a, 0).X; while (row.Exists(o => MathF.Abs(o - x) < 20)) x += 20; row.Add(x); spots[c.Id] = new(MathF.Min(x, Size.X - Pad), Low - 18);
        }
    }
    Craft? Near(Vector2 p) { Place(); return A.Crafts.Where(c => spots.ContainsKey(c.Id) && spots[c.Id].DistanceTo(p) < 20).OrderBy(c => A.CanOrder(c) ? 0 : 1).ThenBy(c => spots[c.Id].DistanceTo(p)).FirstOrDefault(); }
    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } b) return; AcceptEvent();
        if (Near(b.Position) is not { } c) return; g.Chosen = c.Id; g.Direct(c, b.ButtonIndex == MouseButton.Left);
    }
    public string Under(Vector2 p) => Near(p) is { } c ? $"{A.NameFor(c)}\n{A.Describe(c)}{(A.LiveNote(c) is { Length: > 0 } n ? $"\n{n}" : "")}{(A.CanOrder(c) ? "\nLeft click: clear. Right click: wait" : "")}" : p.Y > Low ? "Landings and takeoffs expected in each half hour. Lighter: rush hours" : "";
    public override void _Process(double delta) { over = Near(GetLocalMousePosition())?.Id ?? 0; MouseDefaultCursorShape = over != 0 ? CursorShape.PointingHand : CursorShape.Arrow; QueueRedraw(); }

    public override void _Draw()
    {
        if (Size.X < 200 || S is not { } s) return; var font = Ui.Font; DrawStyleBox(Ui.Theme.GetStylebox("panel", "PanelContainer"), new(0, 0, Size.X, Size.Y)); Place();
        // The way round, with arrows, and where planes turn in by themselves
        float far = Length + LiveTuning.Beyond; var line = new Color(1, 1, 1, 0.2f); Vector2 a = At(far, 0), b = At(far, LiveTuning.Wide), c = At(-LiveTuning.TurnIn, LiveTuning.Wide), d = At(-LiveTuning.TurnIn, 0);
        DrawLine(At(Length, 0), a, line, 2); DrawLine(a, b, line, 2); DrawLine(b, c, line, 2); DrawLine(c, d, line, 2); DrawLine(d, At(0, 0), line, 2); DrawDashedLine(c, At(-LiveTuning.TurnIn - LiveTuning.FlyOn, LiveTuning.Wide), line, 1, 6);
        void Arrow(Vector2 at, Vector2 to) { var n = new Vector2(-to.Y, to.X); DrawColoredPolygon([at + to * 6, at - to * 4 + n * 4, at - to * 4 - n * 4], new(1, 1, 1, 0.35f)); }
        Arrow((b + c) / 2, Vector2.Left); Arrow((c + d) / 2, Vector2.Down); Arrow((a + b) / 2, Vector2.Up);
        bool used = A.Crafts.Exists(x => x.Strip == s.Id); DrawRect(new(At(0, 0) - new Vector2(0, 6), new(At(Length, 0).X - At(0, 0).X, 12)), used ? new("b98a4e") : new("6f6558"));
        // Two that want the runway at once are joined by a line. With more of them, only for the one that is looked at
        int few = A.Askers.Count(); foreach (var x in A.Askers.Where(x => few <= 2 || x.Id == over || over == 0 && x.Id == g.Chosen)) foreach (var o in A.Rivals(x)) if (spots.TryGetValue(x.Id, out var p) && spots.TryGetValue(o.Id, out var q) && (few > 2 || !o.Asks || o.Id > x.Id)) DrawDashedLine(p, q, Ui.Gold with { A = 0.45f }, 1.5f, 5);
        foreach (var x in A.Crafts)
        {
            if (!spots.TryGetValue(x.Id, out var p)) continue; var t = A.Trips.Find(t => t.Id == x.Trip); bool air = x.State == CraftState.Circuit, ground = !air && x.Strip == 0; bool student = t?.Student == true;
            var tone = x.Asks ? Ui.Gold : x.Told == Told.Go || x.State is CraftState.Landing or CraftState.TakingOff or CraftState.Touching ? Ui.Good : x.Told == Told.Wait ? Ui.Bad : Ui.White; float r = student ? 6 : 8;
            if (x.Id == over || x.Id == g.Chosen) DrawCircle(p, r + 5, new(1, 1, 1, x.Id == over ? 0.3f : 0.18f)); if (x.Asks) DrawCircle(p, r + 5 + 3 * MathF.Sin(Time.GetTicksMsec() * 0.006f), Ui.Gold with { A = 0.25f });
            // A plane points the way it flies. Students are rings.
            var way = A.CanOrder(x) || air || x.Moves ? Heading(s, x) : Vector2.Right; var n = new Vector2(-way.Y, way.X); DrawColoredPolygon([p + way * (r + 3), p - way * r + n * r, p - way * (r * 0.4f), p - way * r - n * r], student && !x.Asks ? tone with { A = 0.6f } : tone);
            double wait = x.Due > 0 ? A.Now - x.Due : 0; if (wait > 1 && A.CanOrder(x)) DrawArc(p, r + 6, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * (float)Math.Min(1, wait / LiveTuning.Lap), 24, wait > LiveTuning.Lap ? Ui.Bad : Ui.Gold, 2.5f, true);
            if (x.Asks || x.Id == over || x.Id == g.Chosen) { string who = A.NameFor(x).Split(' ')[0]; float wide = font.GetStringSize(who, fontSize: 13).X; DrawString(font, p + (ground ? new Vector2(12, 5) : x.Flies is CircuitLeg.Joining or CircuitLeg.Downwind ? new Vector2(-wide / 2, 25) : new Vector2(12, 16)), who, HorizontalAlignment.Left, -1, 13, x.Asks ? Ui.Gold : Ui.White); }
            string tag = t?.LowFuel == true && air ? "Low fuel" : t?.FirstSolo == true && air ? "First solo" : ""; if (tag.Length > 0) DrawString(font, p + new Vector2(14, -8), tag, HorizontalAlignment.Left, -1, 12, t!.LowFuel ? Ui.Bad : Ui.Gold);
        }
        Traffic(font);
    }
    static Vector2 Heading(Strip s, Craft c) { var v = new V2(MathF.Cos(c.Heading), MathF.Sin(c.Heading)); return new Vector2(V2.Dot(v, s.Along), -V2.Dot(v, new V2(s.Along.Y, -s.Along.X))).Normalized(); }

    void Traffic(Font font)
    {
        const int from = 12, to = 38; float w = (Size.X - Pad * 2) / (to - from), foot = Tall - 20; var n = A.Expected(); int most = Math.Max(6, n.Max());
        for (int i = from; i < to; i++) { bool wave = Aerodrome.InWave(i * 30 + 15); var r = new Rect2(Pad + (i - from) * w, foot - 26, w - 2, 26); DrawRect(r, new(1, 1, 1, wave ? 0.1f : 0.035f)); float h = 24f * n[i] / most; if (n[i] > 0) DrawRect(new(r.Position.X, foot - h, w - 2, h), new Color("7fb8ee") with { A = 0.8f }); if (i % 4 == 0) DrawString(font, new(r.Position.X, foot + 14), $"{i / 2}:00", HorizontalAlignment.Left, -1, 12, Ui.Soft); }
        float now = Pad + (float)Math.Clamp(A.Minute / 30 - from, 0, to - from) * w; DrawLine(new(now, foot - 29), new(now, foot + 2), Ui.Gold, 2);
    }
}

/// <summary>Short words over planes that wait for an answer, where they stand or fly.</summary>
public partial class LiveTags : Control
{
    readonly FieldScreen g; public LiveTags() : this(null!) { }
    public LiveTags(FieldScreen g) { this.g = g; MouseFilter = MouseFilterEnum.Ignore; }
    public override void _Process(double delta) => QueueRedraw();
    public override void _Draw()
    {
        if (g is null) return;
        foreach (var c in g.A.Crafts.Where(c => c.Asks || g.A.CanOrder(c) && c.Told != Told.Nothing))
        {
            var at = new Vector3(c.Pos.X, c.Height + 4, c.Pos.Y); if (g.Camera.Cam.IsPositionBehind(at)) continue; string wish = g.A.LiveWish(c) switch { "Landing" => "Land", "Takeoff" => "Take off", _ => "Touch-and-go" };
            Ui.Pill(this, g.Camera.Cam.UnprojectPosition(at) + new Vector2(0, -24), c.Asks ? $"{wish}?" : c.Told == Told.Go ? "Cleared" : "Waiting", c.Asks ? Ui.Gold : c.Told == Told.Go ? Ui.Good : Ui.Bad);
        }
    }
}
