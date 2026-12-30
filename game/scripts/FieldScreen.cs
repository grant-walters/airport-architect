using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

public enum FieldTool { Select, Move, Remove, DirtTaxiway, Taxiway, Road, Thing, Runway, Lengthen }

/// <summary>Plays the recreational airfield: runs the clock and turns mouse and keyboard into orders. The panels are in FieldHud.</summary>
public partial class FieldScreen : Node3D
{
    public readonly Main Main; public Aerodrome A; readonly string slot;
    public CameraRig Camera = null!; public FieldView View = null!; FieldHud hud = null!;
    public float Speed = 1; float steady = 1; public bool Paused = true;
    /// <summary>Drops to 1× whenever somebody asks for something.</summary>
    public bool SlowForRequests;
    double carry; const double StepBudget = 14;
    public FieldTool Tool; public ThingKind Kind; public int Rot;
    /// <summary>What is chosen: a plane, a thing, a truck or a runway, by id.</summary>
    public int Chosen; int moving, asked;
    public string Message = "", Hint = ""; public double MessageUntil; public bool HintBad, MessageBad;
    Vector2I? dragFrom; bool elbow;
    readonly List<(Label3D label, double born)> floating = [];

    public FieldScreen() : this(null!, Aerodrome.New("Port Merrow", "PMR"), "test") { }
    public FieldScreen(Main main, Aerodrome a, string slot) { Main = main; A = a; this.slot = slot; }

    public override void _Ready()
    {
        View = new FieldView(); AddChild(View); Camera = new CameraRig(); AddChild(Camera);
        var park = A.Ground.Things.Find(t => t.Kind == ThingKind.TieDown)?.Center ?? default; Camera.Set(new(park.X + 45, 0, park.Y - 8), 0, 47, 150);
        hud = new FieldHud(this); AddChild(hud);
        A.Paid = (at, sum) => { if (IsInsideTree()) Float(at, sum); };
        asked = A.Trips.Count > 0 ? A.Trips.Max(t => t.Id) : 0;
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

    // ---- The clock ----

    public bool CanUse((float speed, bool quietOnly) s) => !s.quietOnly || A.Quiet;
    public void SetSpeed(float s)
    {
        var pick = Array.Find(GameScreen.Speeds, x => x.speed == s);
        if (!CanUse(pick)) { Say($"{s}× is for quiet hours, when nobody is about."); return; }
        if (!pick.quietOnly) steady = s; Speed = s; Paused = false;
    }

    public void Save() => Saves.WriteAirport(slot, A.Save());

    public override void _Process(double delta)
    {
        float sdt = 0;
        if (!Paused)
        {
            sdt = (float)(Math.Min(delta, 0.1) * Speed); carry += sdt; double stopAt = Time.GetTicksUsec() / 1000.0 + StepBudget; int day = A.Day;
            while (carry >= Tuning.Tick)
            {
                A.Step(); carry -= Tuning.Tick;
                if (A.Trips.Count > 0 && A.Trips[^1] is { State: TripState.Asking } t && t.Id > asked)
                {
                    asked = t.Id;
                    if (Speed > 10 || SlowForRequests && Speed > 1) { Speed = Speed > 10 ? steady : 1; if (SlowForRequests) Speed = steady = 1; carry = 0; }
                }
                if (Speed > 10 && !A.Quiet) { Speed = steady; carry = 0; }
                if (A.Day != day) { day = A.Day; Save(); Saves.KeepPrevious(slot); hud.DayOver(); }
                if (Time.GetTicksUsec() / 1000.0 > stopAt) carry = Math.Min(carry, Tuning.Tick);
            }
            if (!A.StageDone && A.Ticks % 50 < 5 && A.NextStage().All(r => r.Done)) { A.StageDone = true; Paused = true; hud.Open(FieldWindow.Next); }
        }
        View.Draw(A, (float)Math.Clamp(carry / Tuning.Tick, 0, 1), sdt, Camera.Cam.GlobalPosition, Chosen);
        double now = Time.GetTicksMsec() / 1000.0;
        for (int i = floating.Count - 1; i >= 0; i--) { var (l, born) = floating[i]; float k = (float)(now - born) / 2.2f; if (k >= 1) { l.QueueFree(); floating.RemoveAt(i); continue; } l.Position += Vector3.Up * (float)delta * 5; l.Modulate = Ui.Good with { A = 1 - k * k }; }
        DrawGhost();
    }

    // ---- Tools ----

    public void Pick(FieldTool t, ThingKind k = default) { Tool = t; Kind = k; moving = 0; dragFrom = null; Hint = ""; if (t != FieldTool.Select) Chosen = 0; if (t is FieldTool.Thing) Rot = k == ThingKind.CarPark ? 2 : 0; }

    V2 Mouse() { var g = Camera.Ground(GetViewport().GetMousePosition()); return new(g.X, g.Y); }
    Vector2I Cell() { var (x, y) = Grounds.CellOf(Mouse()); return new(x, y); }

    /// <summary>Tiles along an L from a to b. R bends it the other way.</summary>
    IEnumerable<int> Bend(Vector2I a, Vector2I b)
    {
        bool flat = Math.Abs(b.X - a.X) >= Math.Abs(b.Y - a.Y); if (elbow) flat = !flat; var corner = flat ? new Vector2I(b.X, a.Y) : new Vector2I(a.X, b.Y);
        IEnumerable<Vector2I> Leg(Vector2I p, Vector2I q) { var d = (q - p).Sign(); for (var c = p; ; c += d) { yield return c; if (c == q) yield break; } }
        foreach (var c in Leg(a, corner).Concat(Leg(corner, b))) if (Grounds.In(c.X, c.Y)) yield return Grounds.At(c.X, c.Y);
    }
    IEnumerable<int> Box(Vector2I a, Vector2I b) { for (int y = Math.Min(a.Y, b.Y); y <= Math.Max(a.Y, b.Y); y++) for (int x = Math.Min(a.X, b.X); x <= Math.Max(a.X, b.X); x++) if (Grounds.In(x, y)) yield return Grounds.At(x, y); }

    Thing GhostThing(ThingKind k, V2 at, int rot) { var t = new Thing { Kind = k, Rot = rot }; var (x, y) = Grounds.CellOf(at - new V2((t.W - 1) / 2f, (t.H - 1) / 2f) * Grounds.Cell); t.X = x; t.Y = y; return t; }
    static Strip GhostStrip(Vector2I a, Vector2I b)
    {
        bool up = Math.Abs(b.Y - a.Y) > Math.Abs(b.X - a.X);
        return new Strip { Upright = up, X = up ? a.X : Math.Min(a.X, b.X), Y = up ? Math.Min(a.Y, b.Y) : a.Y, Length = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) + 1, Paved = [] };
    }
    /// <summary>Which runway end a drag pulls, and how far.</summary>
    (Strip? s, int by, bool atStart) Pull(Vector2I from, Vector2I to)
    {
        var s = A.Ground.Strips.Where(s => s.Near(from.X, from.Y)).FirstOrDefault(); if (s is null) return (null, 0, false);
        int along = s.Upright ? from.Y - s.Y : from.X - s.X, there = s.Upright ? to.Y - s.Y : to.X - s.X; bool start = along < s.Length / 2;
        return (s, start ? -there : there - s.Length + 1, start);
    }
    static string Fits(Strip s, bool paved)
    {
        var can = FieldPlane.All.Where(p => (!p.Paved || paved) && s.Length >= p.NeedsSections(paved)).Select(p => p.Type.Model).ToList();
        return can.Count == 0 ? "Too short for any plane" : "Long enough for: " + string.Join(", ", can);
    }

    void DrawGhost()
    {
        View.GhostBegin(); Hint = ""; HintBad = false;
        bool overUi = GetViewport().GuiGetHoveredControl() is not null; var m = Cell(); var from = dragFrom ?? m;
        Color good = new(0.4f, 0.95f, 0.6f, 0.42f), bad = new(1, 0.35f, 0.3f, 0.45f);
        if (Chosen != 0)
        {
            if (A.Ground.Find(Chosen) is { } t) View.GhostOutline(t.Center, t.W * Grounds.Cell, t.H * Grounds.Cell);
            else if (A.Crafts.Find(c => c.Id == Chosen) is { Height: < 3 } c) View.GhostOutline(c.Pos, c.Plane == "guzzy-127" ? 13 : 18, 13);
            else if (A.Trucks.Find(c => c.Id == Chosen) is { } k) View.GhostOutline(k.Pos, 7, 7);
            else if (A.Ground.Strips.Find(s => s.Id == Chosen) is { } s) View.GhostOutline((s.Section(0) + s.Section(s.Length - 1)) / 2, s.W * Grounds.Cell, s.H * Grounds.Cell);
        }
        void Price(string? why, float cost, string more = "") { HintBad = why is not null || cost > A.Money; Hint = why ?? (cost > A.Money ? $"{Ui.Money(cost)}, and you have {Ui.Money(MathF.Max(0, A.Money))}" : cost > 0 ? Ui.Money(cost) : "Free") + more; }
        if (!overUi && Tool != FieldTool.Select && (Grounds.In(m.X, m.Y) || dragFrom is not null))
            switch (Tool)
            {
                case FieldTool.DirtTaxiway or FieldTool.Taxiway or FieldTool.Road:
                    { var to = Surface(); var (tiles, cost, why) = A.PlanSurface(Bend(from, m), to); foreach (int c in tiles) View.GhostTile(c, good); if (why is not null) foreach (int c in Bend(from, m)) if (!tiles.Contains(c) && A.Ground[c] == Cover.Grass) View.GhostTile(c, bad); Price(tiles.Count == 0 ? why : null, cost, tiles.Count > 0 ? $"   {tiles.Count} tiles{(why is not null ? $". {why}" : "")}{(dragFrom is not null ? "   R bends it the other way" : "")}" : ""); break; }
                case FieldTool.Thing: { var t = GhostThing(Kind, Mouse(), Rot); var why = A.CantPlace(t); View.GhostThing(t, why is null && t.Def.Cost <= A.Money); Price(why, t.Def.Cost, "   R turns it" + (why is null && A.Ground.Lacks(t) is not null ? $"\nIts open side doesn't touch a {t.Def.Needs} yet" : "")); break; }
                case FieldTool.Move when moving == 0: Hint = A.Ground.ThingAt(m.X, m.Y) is { } o ? $"Click to pick up: {o.Def.Name}" : "Click something to move it. It's free, but builders need time"; break;
                case FieldTool.Move: { var o2 = A.Ground.Find(moving); if (o2 is null) { moving = 0; break; } var t = GhostThing(o2.Kind, Mouse(), Rot); var why = A.CantPlace(t, moving); View.GhostThing(t, why is null); Price(why, 0, "   R turns it"); break; }
                case FieldTool.Runway: { var s = GhostStrip(from, m); s.Paved = new byte[s.Length]; var why = A.CantStrip(s); for (int i = 0; i < s.Length; i++) foreach (int c in s.SectionCells(i)) if (c >= 0 && c < Grounds.Cells) View.GhostTile(c, why is null ? good : bad); Price(why, Aerodrome.StripCost(s), $"\n{s.Length * Grounds.Cell:F0} metres of dirt. {Fits(s, false)}"); break; }
                case FieldTool.Lengthen:
                    { var (s, by, start) = Pull(from, m); if (s is null) { Hint = "Drag from the end of a runway, away from it"; break; } if (dragFrom is null) { Hint = "Drag away from the runway"; break; } var why = A.CantLengthen(s, by, start); if (by > 0) { var l = Aerodrome.Longer(s, by, start); for (int i = 0; i < by; i++) foreach (int c in l.SectionCells(start ? i : l.Length - 1 - i)) if (c >= 0 && c < Grounds.Cells) View.GhostTile(c, why is null ? good : bad); Price(why, by * s.Wide * FieldTuning.DirtRunwayCost, $"\n{l.Length * Grounds.Cell:F0} metres in all. Once paved: {Fits(l, true).ToLowerInvariant()}"); } else { Hint = why ?? ""; HintBad = true; } break; }
                case FieldTool.Remove: { if (dragFrom is null && A.Ground.ThingAt(m.X, m.Y) is { } old) { View.GhostThing(old, false); var why = A.CantRemove(old); HintBad = why is not null; Hint = why ?? $"Take away the {old.Def.Name.ToLowerInvariant()}. Returns {Ui.Money(old.Def.Cost * FieldTuning.SellShare)}"; } else { foreach (int c in Box(from, m)) View.GhostTile(c, bad); Hint = "Clears taxiways and roads, and calls off work"; } break; }
            }
        View.GhostEnd();
    }
    Cover Surface() => Tool switch { FieldTool.DirtTaxiway => Cover.DirtTaxiway, FieldTool.Taxiway => Cover.Taxiway, _ => Cover.Road };

    void Commit(Vector2I a, Vector2I b)
    {
        switch (Tool)
        {
            case FieldTool.DirtTaxiway or FieldTool.Taxiway or FieldTool.Road: Did(A.OrderSurface(Bend(a, b), Surface())); break;
            case FieldTool.Thing: { var t = GhostThing(Kind, Mouse(), Rot); Did(A.OrderThing(Kind, t.X, t.Y, Rot)); break; }
            case FieldTool.Move when moving == 0: if (A.Ground.ThingAt(b.X, b.Y) is { } o) { moving = o.Id; Rot = o.Rot; } else Say("Click something you have built."); break;
            case FieldTool.Move: { var t = GhostThing(A.Ground.Find(moving)!.Kind, Mouse(), Rot); if (Did(A.OrderMove(moving, t.X, t.Y, Rot))) moving = 0; break; }
            case FieldTool.Runway: Did(A.OrderStrip(GhostStrip(a, b))); break;
            case FieldTool.Lengthen: { var (s, by, start) = Pull(a, b); if (s is null) Say("Drag from the end of a runway."); else Did(A.OrderLonger(s, by, start)); break; }
            case FieldTool.Remove:
                if (a == b && A.Ground.ThingAt(b.X, b.Y) is { } gone) { Did(A.OrderRemove(gone)); break; }
                if (A.Jobs.Find(j => Box(a, b).Any(c => j.Tiles.Skip(j.Done).Contains(c) || j.Thing?.Covers(c % Grounds.W, c / Grounds.W) == true || j.Kind != JobKind.Pave && j.After?.Covers(c % Grounds.W, c / Grounds.W) == true && !A.Ground.Strips.Exists(s => s.Covers(c % Grounds.W, c / Grounds.W)))) is { } job) { A.Withdraw(job); Say("Called off. What wasn't built yet is paid back."); break; }
                Did(A.OrderClear(Box(a, b))); break;
        }
    }

    void Click()
    {
        var at = Mouse(); var m = Cell(); Chosen = 0;
        if (A.Crafts.Where(c => c.State is not (CraftState.Away or CraftState.Circling) && V2.Distance(c.Pos, at) < 8).MinBy(c => V2.Distance(c.Pos, at)) is { } craft) Chosen = craft.Id;
        else if (A.Trucks.Find(t => V2.Distance(t.Pos, at) < 4) is { } truck) Chosen = truck.Id;
        else if (A.Parties.Find(p => p.State is PartyState.ToPlane or PartyState.Leaving && V2.Distance(p.Pos, at) < 4) is { } party) Say(A.Describe(party));
        else if (A.Ground.ThingAt(m.X, m.Y) is { } t) Chosen = t.Id;
        else if (A.Ground.StripAt(m.X, m.Y) is { } s) { Chosen = s.Id; hud.OpenRunway(s); }
        hud.Refresh();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            if (b.Pressed) { dragFrom = Cell(); if (Tool == FieldTool.Select) { dragFrom = null; Click(); } }
            else if (dragFrom is { } from) { dragFrom = null; Commit(from, Cell()); }
        }
        if (e is InputEventKey { Pressed: true, Echo: false } k)
            switch (k.Keycode)
            {
                case Key.Space: Paused = !Paused; break;
                case >= Key.Key1 and <= Key.Key6: SetSpeed(GameScreen.Speeds[k.Keycode - Key.Key1].speed); break;
                case Key.R: Rot = (Rot + 1) & 3; elbow = !elbow; break;
                case Key.M: Pick(FieldTool.Move); break;
                case Key.X: Pick(FieldTool.Remove); break;
                case Key.H: hud.Visible = !hud.Visible; break;
                case Key.Escape: if (dragFrom is not null) dragFrom = null; else if (Tool != FieldTool.Select) Pick(FieldTool.Select); else if (!hud.Close()) hud.Open(FieldWindow.Menu); break;
                case Key.Z when k.CtrlPressed: if (A.Jobs.FindLast(j => !j.Started) is { } last) { A.Withdraw(last); Say($"Called off: {A.JobTitle(last)}."); } break;
            }
    }

    // ---- Hands-free runs for tests and screenshots ----

    async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async void Automate()
    {
        var a = Main.Args; hud.Close();
        if (a.ContainsKey("tryui")) { await TryUi(); return; }
        var player = new FieldPlayer(A); double until = 0;
        if (a.TryGetValue("days", out var days)) until = int.Parse(days) * 1440 + Aerodrome.StartMinute;
        if (a.TryGetValue("until", out var time) && time.Split(':') is [var h, var mm]) until = Math.Max(0, Math.Ceiling((until - Aerodrome.StartMinute) / 1440)) * 1440 + int.Parse(h) * 60 + int.Parse(mm);
        while (A.Now < until) { A.Step(); if (!a.ContainsKey("alone")) player.Think(); }
        if (a.TryGetValue("wait", out var state)) for (int i = 0; i < 60000 && !A.Crafts.Exists(c => c.State.ToString().Equals(state, StringComparison.OrdinalIgnoreCase) && (state != "landing" || c.Height is > 0 and < 5)); i++) { A.Step(); if (!a.ContainsKey("alone")) player.Think(); }
        foreach (var (l, _) in floating) l.QueueFree(); floating.Clear();
        if (a.TryGetValue("view", out var view)) { var v = view.Split(',').Select(float.Parse).ToArray(); Camera.Set(new(v[0], 0, v[1]), v[2], v[3], v[4]); }
        if (a.ContainsKey("nohud")) hud.Visible = false;
        if (a.TryGetValue("category", out var cat)) hud.OpenCategory(cat);
        if (a.TryGetValue("panel", out var panel)) { var w = Enum.Parse<FieldWindow>(panel, true); if (w == FieldWindow.Runway) hud.OpenRunway(A.Ground.Strips[0]); else hud.Open(w); }
        if (a.TryGetValue("tool", out var use))
        {   // --tool DirtTaxiway,10,-105,199,-132 drags from one place to another and holds
            var at = use.Split(','); if (Enum.TryParse<FieldTool>(at[0], out var t)) Pick(t); else Pick(FieldTool.Thing, Enum.Parse<ThingKind>(at[0]));
            await Frames(3); Point(OnScreen(float.Parse(at[1]), float.Parse(at[2]))); if (at.Length > 3) { await Frames(1); dragFrom = Cell(); Point(OnScreen(float.Parse(at[3]), float.Parse(at[4]))); }
        }
        if (a.TryGetValue("select", out var kind)) Chosen = A.Ground.Things.First(t => t.Kind == Enum.Parse<ThingKind>(kind, true)).Id;
        hud.Refresh(); if (a.ContainsKey("save")) Save();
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
        Button Find(string text) => hud.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(q => q.Text.StartsWith(text) && q.IsVisibleInTree() && !q.Disabled) ?? throw new Exception($"There is no button \"{text}\".");
        async System.Threading.Tasks.Task Click(string text, bool last = false) { hud.Refresh(); await Frames(3); var p = (last ? hud.FindChildren("*", "Button", true, false).OfType<Button>().Last(q => q.Text == text && q.IsVisibleInTree()) : Find(text)).GetGlobalRect().GetCenter() * GetViewport().GetScreenTransform().Scale; await Drag(p, p); }
        Vector2 Tile(int x, int y) { var p = Grounds.Mid(Grounds.At(x, y)); return OnScreen(p.X, p.Y); }
        RenderingServer.RenderLoopEnabled = false; GetViewport().Disable3D = true; int fails = 0;
        void Expect(bool ok, string what) { GD.Print((ok ? "ok    " : "FAIL  ") + what); if (!ok) fails++; }
        Trip? Visitor() { for (int i = 0; i < 40000; i++) { A.Step(); if (A.Asking.FirstOrDefault(t => t.Visitor && A.Clashes(t).Count == 0) is { } t) return t; } return null; }
        try
        {
            await Frames(5); Expect(Paused && A.Ticks == 0, "it starts paused");
            Camera.Set(new(80, 0, -100), 0, 65, 260); await Frames(3);
            await Click("Taxiways"); await Click("Dirt taxiway"); Expect(Tool == FieldTool.DirtTaxiway, "pick the taxiway tool");
            await Drag(Tile(50, 15), Tile(71, 12)); Expect(A.Jobs.Count == 1 && A.Jobs[0].Tiles.Count == 25 && A.Money < 6000, "drag a taxiway with a bend");
            await Click("Buildings"); await Click("Small hangar"); await Drag(Tile(50, 17), Tile(50, 17)); Expect(A.Jobs.Count == 2, "order a hangar");
            await Click("Builders"); await Click("Do this first", true); Expect(A.Jobs[0].Kind == JobKind.Build, "put it first in the queue"); await Click("Call it off"); Expect(A.Jobs.Count == 1, "call it off"); await Click("Close");
            await Click("Select"); await Click("10×"); await Frames(20); Expect(A.Ticks > 0 && !Paused && Speed == 10, "time runs"); await Click("Pause"); Expect(Paused, "pause");
            var t = Visitor()!; await Frames(30); await Click("Approve"); Expect(t.State == TripState.Booked || A.Trips.Any(x => x.State == TripState.Booked), "approve a landing");
            Visitor(); await Frames(30); int asking = A.Asking.Count(); await Click("Decline"); Expect(A.Asking.Count() == asking - 1, "decline one");
            await Click("Pilots"); int based = A.Locals.Count(); await Click("Lease "); Expect(A.Locals.Count() == based + 1, "lease a tie-down"); await Click("Close");
            await Click("Schedule"); await Click("Close"); await Click("Money"); await Click("Close"); await Click("Office"); await Click("Build a front desk"); Expect(A.Jobs.Exists(j => j.Kind == JobKind.Desk), "order the front desk"); await Click("Close");
            Camera.Set(new(120, 0, -140), 0, 60, 120); await Frames(3); await Drag(Tile(62, 10), Tile(62, 10)); await Click("Close it now"); Expect(A.Ground.Strips[0].Closed == Closure.Open, "closing shows who it hits first"); await Click("Yes, close"); Expect(A.Ground.Strips[0].ClosedAt(A.Now), "close the runway");
            await Click("Open it again"); Expect(!A.Ground.Strips[0].ClosedAt(A.Now), "open it again"); A.Money += 20_000; await Frames(30); await Click("Pave it at night"); await Click("Yes, pave"); Expect(A.Jobs.Exists(j => j.Kind == JobKind.Pave), "pave at night"); await Click("Close");
            await Click("Runways"); await Click("Make a runway longer"); Expect(Tool == FieldTool.Lengthen, "pick the lengthening tool"); await Click("Select");
            while (A.Day == 1) A.Step(); A.Trips.RemoveAll(x => x.State == TripState.Asking); while (!A.Quiet) A.Step(); await Frames(2); await Click("100×"); Expect(Speed == 100, "a faster speed at night");
            while (A.Quiet) A.Step(); await Frames(3); Expect(Speed == 10, "which drops back when someone is up");
            await Click("Pause"); Save(); var again = Aerodrome.Load(Saves.ReadAirport(slot, false)); Expect(again.Save() == A.Save(), "save and load");
        }
        catch (Exception e) { GD.PrintErr(e.Message); fails++; }
        GD.Print(fails == 0 ? "All controls work." : $"{fails} controls failed."); GetTree().Quit(fails);
    }
}
