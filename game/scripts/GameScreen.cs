using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

public enum Tool { Select, Room, Floor, Wall, Door, Belt, Object, Cleaners, Bulldoze }

/// <summary>Runs the day and turns mouse and keyboard into building. The HUD shows what it holds.</summary>
public partial class GameScreen : Node3D
{
    public readonly Main Main;
    public Layout Layout;
    public List<FlightPlan> Plan;
    public SiteMap Map;
    public Simulation? Sim;             // null while planning
    public bool Reviewed;
    public float Speed = 1;
    public bool Paused;
    public Tool Tool; public Kind Kind; public int Rot;
    public int SelectedObject; public int SelectedFlight = -1;
    public string Message = ""; public double MessageUntil;
    public List<Issue> Issues = [];
    public CameraRig Camera = null!;
    public WorldView World = null!;
    PeopleView people = null!;
    Hud hud = null!;
    readonly List<Layout> undo = [], redo = [];
    double carry, overlayTimer, idleMinute = Tuning.DayStartMinute;
    Vector2I? dragFrom;
    public int Budget => Tuning.StartingBudget - Layout.TotalCost();
    int seed = 1;

    public GameScreen() : this(null!, "starter") { }
    public GameScreen(Main main, string preset)
    {
        Main = main;
        Plan = Planner.StandardDay();
        Layout = new Layout();
        switch (preset)
        {
            case "saved":
                try { (Layout, Plan) = SaveFile.Load(Saves.Read()); }
                catch (Exception e) { GD.PrintErr(e.Message); Layout = Presets.Starter(); Say("Your saved airport could not be read, so this is the starter terminal."); }
                break;
            case "empty": break;
            case "thoughtful": Layout = Presets.Thoughtful(); break;
            case "openbox": Layout = Presets.OpenBox(); break;
            default: Layout = Presets.Starter(); break;
        }
        Map = new SiteMap(Layout);
    }

    public override void _Ready()
    {
        World = new WorldView(); AddChild(World);
        people = new PeopleView(6000) { Look = LookOf }; AddChild(people);
        Camera = new CameraRig(); AddChild(Camera);
        hud = new Hud(this); AddChild(hud);
        World.Rebuild(Layout);
        Recheck();
        if (Main.Args.Count > 1) Automate();
    }

    public void Say(string s) { Message = s; MessageUntil = Time.GetTicksMsec() / 1000.0 + 5; }
    public double Minute => Sim?.Minute ?? idleMinute;

    (Color, bool, bool) LookOf(int i)
    {
        ref var p = ref Sim!.P[i];
        if (p.Type == PersonType.Cleaner) return (new Color("e8a33d"), false, false);
        return (PeopleView.Palette[(i * 31 + 7) % PeopleView.Palette.Length], p.State == PState.Seated && Sim.Crowd.Mode[i] == Move.Still, p.HasBag && (p.Departing || p.State is PState.ToCurb) || !p.Departing && p.State == PState.ToCurb && p.BagNumber > 0);
    }

    // ---- The day ----

    public void StartDay()
    {
        Recheck();
        if (Issues.Any(i => i.Blocks)) { Say("Fix the problems on the left first."); return; }
        if (Budget < 0) { Say($"You are {Ui.Money(-Budget)} over budget."); return; }
        if (Plan.Count == 0) { Say("Accept at least one flight."); return; }
        Save();
        Sim = new Simulation(Layout, Plan, seed);
        Paused = false; Reviewed = false; carry = 0;
        hud.CloseWindows();
    }

    public void EndDay() { Sim = null; Reviewed = false; SelectedFlight = -1; Recheck(); hud.CloseWindows(); }

    public override void _Process(double delta)
    {
        float sdt = 0;
        if (Sim is not null && !Paused && !Sim.Finished)
        {
            carry += Math.Min(delta, 0.1) * Speed;
            sdt = (float)(Math.Min(delta, 0.1) * Speed);
            while (carry >= Tuning.Tick) { Sim.Step(); carry -= Tuning.Tick; }
        }
        if (Sim is { Finished: true } && !Reviewed)
        {
            Reviewed = true; Saves.AddResult(Sim.MakeReview().Result); hud.ShowReview();
        }
        float alpha = (float)Math.Clamp(carry / Tuning.Tick, 0, 1);
        World.SetTime(Sim is null ? 7 * 60 + 40 : Minute);
        World.Draw(Sim, alpha, sdt);
        if (Sim is not null) people.Draw(Sim.Crowd, alpha, Camera.Cam.GlobalPosition, sdt);
        people.Visible = Sim is not null;
        overlayTimer -= delta;
        if (overlayTimer <= 0) { overlayTimer = 0.3; World.UpdateOverlay(Sim?.Map ?? Map, Sim); }
        DrawGhost();
    }

    // ---- Building ----

    /// <summary>Runs an edit as one undoable step, if it changes anything and the money is there.</summary>
    public void Edit(Func<Layout, string?> change, bool costly = true)
    {
        var next = Layout.Copy();
        if (change(next) is { } why) { if (why.Length > 0) Say(why); return; }
        int spend = next.TotalCost() - Layout.TotalCost();
        if (costly && spend > 0 && spend > Budget) { Say($"That costs {Ui.Money(spend)}, and you have {Ui.Money(Math.Max(0, Budget))} left."); return; }
        undo.Add(Layout); redo.Clear();
        if (undo.Count > 100) undo.RemoveAt(0);
        Use(next);
    }

    void Use(Layout l)
    {
        Layout = l;
        Map = new SiteMap(l);
        World.Rebuild(l);
        Sim?.ApplyLayout(l);
        if (l.Find(SelectedObject) is null) SelectedObject = 0;
        Recheck();
    }
    public bool CanUndo => undo.Count > 0; public bool CanRedo => redo.Count > 0;
    public void Undo() { if (!CanUndo) return; redo.Add(Layout); var l = undo[^1]; undo.RemoveAt(undo.Count - 1); Use(l); }
    public void Redo() { if (!CanRedo) return; undo.Add(Layout); var l = redo[^1]; redo.RemoveAt(redo.Count - 1); Use(l); }

    public void Recheck() { Issues = Map.Check([.. Plan.Select(f => f.Stand).Distinct()]); hud?.Refresh(true); }
    public void Save() { Saves.Write(SaveFile.Write(Layout, Plan)); }
    public void PickTool(Tool t, Kind k = default) { Tool = t; Kind = k; dragFrom = null; hud.Refresh(true); }

    Vector2I MouseTile() { var g = Camera.Ground(GetViewport().GetMousePosition()); return new(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Y)); }

    /// <summary>Where an object lands when the mouse is at its middle.</summary>
    PlacedObject GhostAt(Vector2I m)
    {
        var o = new PlacedObject { Kind = Kind, Rot = Kind == Kind.Gate ? 0 : Rot };
        int x = m.X - o.W / 2, y = m.Y - o.H / 2;
        if (Kind == Kind.Gate && m.Y < 8) y = 0;
        if (Kind is Kind.SortRoom or Kind.Claim)
        {   // snap to a nearby edge
            if (x < 5) x = 0; else if (x + o.W > Layout.W - 5) x = Layout.W - o.W; else if (y < 5) y = 0;
        }
        return new PlacedObject { Kind = Kind, Rot = o.Rot, X = x, Y = y };
    }

    static IEnumerable<Vector2I> Line(Vector2I a, Vector2I b)
    {   // straight along the longer direction
        if (Math.Abs(b.X - a.X) >= Math.Abs(b.Y - a.Y)) for (int x = a.X; ; x += Math.Sign(b.X - a.X)) { yield return new(x, a.Y); if (x == b.X) yield break; }
        for (int y = a.Y; ; y += Math.Sign(b.Y - a.Y)) { yield return new(a.X, y); if (y == b.Y) yield break; }
    }

    void DrawGhost()
    {
        World.GhostBegin();
        var m = MouseTile();
        bool overUi = GetViewport().GuiGetHoveredControl() is not null;
        if (SelectedObject != 0 && Layout.Find(SelectedObject) is { } sel)
        {
            var c = new Color(1, 0.85f, 0.35f, 0.9f);
            World.GhostBox(sel.X, sel.Y, sel.W, 0.12f, c); World.GhostBox(sel.X, sel.Y + sel.H - 0.12f, sel.W, 0.12f, c); World.GhostBox(sel.X, sel.Y, 0.12f, sel.H, c); World.GhostBox(sel.X + sel.W - 0.12f, sel.Y, 0.12f, sel.H, c);
            if (Map.QueueSlots.TryGetValue(sel.Id, out var slots)) foreach (var s in slots) World.GhostBox(s.X - 0.12f, s.Y - 0.12f, 0.24f, 0.24f, new(1, 0.85f, 0.35f, 0.5f), 0.02f);
        }
        if (!overUi && Tool != Tool.Select)
        {
            var good = new Color(0.4f, 0.95f, 0.6f, 0.45f); var from = dragFrom ?? m;
            switch (Tool)
            {
                case Tool.Object:
                    var o = GhostAt(m);
                    bool ok = Layout.CanPlace(o.Kind, o.X, o.Y, o.Rot) is null;
                    World.GhostObject(o, ok);
                    World.GhostBox(o.X, o.Y, o.W, o.H, ok ? good : new(1, 0.3f, 0.25f, 0.4f), 0.02f);
                    if (o.Def.QueueWidth > 0) { var a = o.ToWorld((o.Def.W - o.Def.QueueWidth) / 2f, o.Def.H); var b = o.ToWorld((o.Def.W + o.Def.QueueWidth) / 2f, o.Def.H + 5); World.GhostBox(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y), new(0.5f, 0.8f, 1, 0.25f), 0.02f); }
                    break;
                case Tool.Wall or Tool.Belt or Tool.Door:
                    foreach (var t in Line(from, m)) World.GhostBox(t.X, t.Y, 1, 1, good, Tool == Tool.Wall ? 1.5f : 0.3f);
                    break;
                default:
                    int x = Math.Min(from.X, m.X), y = Math.Min(from.Y, m.Y);
                    World.GhostBox(x, y, Math.Abs(from.X - m.X) + 1, Math.Abs(from.Y - m.Y) + 1, Tool == Tool.Bulldoze ? new(1, 0.35f, 0.25f, 0.4f) : Tool == Tool.Cleaners ? new(0.95f, 0.65f, 0.25f, 0.35f) : good, 0.05f);
                    break;
            }
        }
        if (Tool == Tool.Cleaners) foreach (var z in Layout.Zones) World.GhostBox(z.X, z.Y, z.W, z.H, new(0.95f, 0.65f, 0.25f, 0.22f), 0.02f);
        World.GhostEnd();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            var m = MouseTile();
            if (b.Pressed) { dragFrom = m; if (Tool == Tool.Select) Click(m); }
            else if (dragFrom is { } from) { dragFrom = null; if (Tool != Tool.Select) Commit(from, m); }
        }
        if (e is InputEventKey { Pressed: true, Echo: false } k)
            switch (k.Keycode)
            {
                case Key.Space: Paused = !Paused; break;
                case Key.Key1: Speed = 1; Paused = false; break;
                case Key.Key2: Speed = 2; Paused = false; break;
                case Key.Key3: Speed = 4; Paused = false; break;
                case Key.R: Rot = (Rot + 1) & 3; break;
                case Key.Escape: if (Tool != Tool.Select) PickTool(Tool.Select); else if (!hud.CloseWindows()) hud.ToggleMenu(); break;
                case Key.Z when k.CtrlPressed && k.ShiftPressed: Redo(); break;
                case Key.Z when k.CtrlPressed: Undo(); break;
                case Key.Y when k.CtrlPressed: Redo(); break;
                case Key.X: PickTool(Tool.Bulldoze); break;
                case Key.V: World.LowWalls = !World.LowWalls; World.Rebuild(Layout); break;
                case Key.H: hud.Visible = !hud.Visible; break;
                case Key.Delete when SelectedObject != 0: { int id = SelectedObject; Edit(l => { l.Objects.RemoveAll(o => o.Id == id); return null; }); break; }
            }
    }

    void Click(Vector2I m)
    {
        SelectedObject = 0; SelectedFlight = -1;
        if (Sim is not null)
        {
            var at = Camera.Ground(GetViewport().GetMousePosition());
            foreach (var p in Sim.Planes) if (new Vector2(p.Pos.X, p.Pos.Y).DistanceTo(at) < 19) SelectedFlight = p.Flight.Index;
            if (SelectedFlight < 0 && Sim.Vehicles.Find(v => new Vector2(v.Pos.X, v.Pos.Y).DistanceTo(at) < 4) is { } v2)
            { Say($"{char.ToUpper(Simulation.VehicleName(v2.Kind)[0])}{Simulation.VehicleName(v2.Kind)[1..]}: {v2.Describe()}."); if (v2.Flight is not null) SelectedFlight = v2.Flight.Index; }
        }
        if (SelectedFlight < 0 && Layout.ObjectAt(m.X, m.Y) is { } o) SelectedObject = o.Id;
        hud.Refresh(true);
    }

    void Commit(Vector2I a, Vector2I b)
    {
        int x0 = Math.Min(a.X, b.X), y0 = Math.Min(a.Y, b.Y), x1 = Math.Max(a.X, b.X), y1 = Math.Max(a.Y, b.Y);
        string? Changed(Layout l, int n) => n > 0 ? null : "Nothing can go there.";
        switch (Tool)
        {
            case Tool.Object:
                var g = GhostAt(b);
                Edit(l => l.Place(g.Kind, g.X, g.Y, g.Rot, out _));
                break;
            case Tool.Room:
                if (x1 - x0 < 2 || y1 - y0 < 2) { Say("Drag out a larger room."); break; }
                Edit(l => { l.Room(x0, y0, x1, y1); return null; }); break;
            case Tool.Floor: Edit(l => { int n = 0; Each(x0, y0, x1, y1, (x, y) => { if (l[x, y] == Tile.Ground && l.SetTile(x, y, Tile.Floor)) n++; }); return Changed(l, n); }); break;
            case Tool.Wall: Edit(l => Changed(l, Line(a, b).Count(t => l.SetTile(t.X, t.Y, Tile.Wall)))); break;
            case Tool.Door: Edit(l => Line(a, b).Count(t => Layout.InLot(t.X, t.Y) && l[t.X, t.Y] == Tile.Wall && l.SetTile(t.X, t.Y, Tile.Door)) > 0 ? null : "Doors go in walls."); break;
            case Tool.Belt:
                if (a == b) { Say("Drag in the direction the bags should move."); break; }
                bool flat = Math.Abs(b.X - a.X) >= Math.Abs(b.Y - a.Y);
                var dir = flat ? b.X > a.X ? BeltDir.East : BeltDir.West : b.Y > a.Y ? BeltDir.South : BeltDir.North;
                Edit(l => Changed(l, Line(a, b).Count(t => l.SetBelt(t.X, t.Y, dir)))); break;
            case Tool.Bulldoze: Edit(l => { int n = 0; Each(x0, y0, x1, y1, (x, y) => { if (l.Bulldoze(x, y)) n++; }); return n > 0 ? null : ""; }); break;
            case Tool.Cleaners:
                x0 = Math.Clamp(x0, 0, Layout.W - 1); x1 = Math.Clamp(x1, 0, Layout.W - 1); y0 = Math.Clamp(y0, 0, Layout.H - 1); y1 = Math.Clamp(y1, 0, Layout.H - 1);
                if (a == b)
                {   // click an area: add a cleaner
                    Edit(l => { int i = l.Zones.FindLastIndex(z => a.X >= z.X && a.Y >= z.Y && a.X < z.X + z.W && a.Y < z.Y + z.H); if (i < 0) return "Drag out an area for a cleaner to look after."; if (l.Zones[i].Cleaners >= 4) return "Four cleaners is the most one area needs."; l.Zones[i] = l.Zones[i] with { Cleaners = l.Zones[i].Cleaners + 1 }; return null; });
                    break;
                }
                Edit(l => { l.Zones.Add(new(l.NextId++, 0, x0, y0, x1 - x0 + 1, y1 - y0 + 1, 1)); return null; }); break;
        }
        static void Each(int x0, int y0, int x1, int y1, Action<int, int> f) { for (int y = Math.Max(0, y0); y <= Math.Min(Layout.H - 1, y1); y++) for (int x = Math.Max(0, x0); x <= Math.Min(Layout.W - 1, x1); x++) f(x, y); }
    }

    // ---- Hands-free runs for tests and screenshots ----

    async void Automate()
    {
        var a = Main.Args;
        if (a.ContainsKey("tryui")) { await TryUi(); return; }
        if (a.TryGetValue("until", out var until))
        {
            StartDay();
            if (Sim is null) { foreach (var i in Issues) GD.PrintErr(i.Text); GetTree().Quit(1); return; }
            int min = until.Split(':') is [var h, var mm] ? int.Parse(h) * 60 + int.Parse(mm) : 24 * 60;
            while (Sim.Minute < min && !Sim.Finished) Sim.Step();
            Paused = true;
        }
        if (a.TryGetValue("overlay", out var ov)) World.Mode = Enum.Parse<Overlay>(ov, true);
        if (a.TryGetValue("why", out var code) && Sim is not null) SelectedFlight = Sim.Flights.First(f => f.Plan.Code == code).Index;
        if (a.TryGetValue("view", out var view)) { var v = view.Split(',').Select(float.Parse).ToArray(); Camera.Set(new(v[0], 0, v[1]), v[2], v[3], v[4]); }
        if (a.TryGetValue("select", out var kind)) SelectedObject = Layout.Objects.First(o => o.Kind == Enum.Parse<Kind>(kind, true)).Id;
        if (a.ContainsKey("nohud")) hud.Visible = false;
        if (a.TryGetValue("panel", out var panel)) { if (panel == "flights") hud.ShowFlights(); else hud.ShowReview(); }
        hud.Refresh(true);
        if (a.ContainsKey("shot")) await Main.Shoot(a.TryGetValue("frames", out var fr) ? int.Parse(fr) : 12);
    }

    /// <summary>Clicks through building, undo and starting a day with real input events, to catch broken controls.</summary>
    async System.Threading.Tasks.Task TryUi()
    {
        async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        void Move(Vector2 p) { Input.WarpMouse(p); Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p }); }
        void Press(Vector2 p, bool down) => Input.ParseInputEvent(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Left, Pressed = down });
        async System.Threading.Tasks.Task Drag(Vector2 a, Vector2 b) { Move(a); await Frames(2); Press(a, true); await Frames(2); Move(b); await Frames(2); Press(b, false); await Frames(3); }
        Vector2 OnScreen(float x, float y) => Camera.Cam.UnprojectPosition(new(x, 0, y)) * GetViewport().GetScreenTransform().Scale;
        Vector2 Button(string text) => hud.FindChildren("*", "Button", true, false).OfType<Button>().First(q => q.Text == text && q.IsVisibleInTree()).GetGlobalRect().GetCenter() * GetViewport().GetScreenTransform().Scale;
        async System.Threading.Tasks.Task Click(Vector2 p) => await Drag(p, p);
        RenderingServer.RenderLoopEnabled = false;  // nothing is saved here, and drawing is slow without a graphics card
        int fails = 0;
        void Expect(bool ok, string what) { GD.Print((ok ? "ok    " : "FAIL  ") + what); if (!ok) fails++; }
        await Frames(5);
        int objects = Layout.Objects.Count;
        await Click(Button("Seats")); Expect(Tool == Tool.Object && Kind == Kind.Seats, "pick a tool");
        await Click(OnScreen(80.5f, 40.5f)); Expect(Layout.Objects.Count == objects + 1, "place seats");
        await Click(Button("Undo")); Expect(Layout.Objects.Count == objects, "undo");
        await Click(Button("Redo")); Expect(Layout.Objects.Count == objects + 1, "redo");
        await Click(Button("Wall")); await Drag(OnScreen(70.5f, 44.5f), OnScreen(80.5f, 44.5f)); Expect(Layout[75, 44] == Tile.Wall, "drag a wall");
        await Click(Button("Door")); await Click(OnScreen(75.5f, 44.5f)); Expect(Layout[75, 44] == Tile.Door, "put a door in it");
        await Click(Button("Remove")); await Click(OnScreen(80.5f, 40.5f)); Expect(Layout.Objects.Count == objects, "remove seats");
        await Click(Button("Select")); var food = Layout.Objects.First(o => o.Kind == Kind.Food);
        await Click(OnScreen(food.Center.X, food.Center.Y)); Expect(SelectedObject == food.Id, "select the food stall");
        await Click(Button("Close it")); Expect(!Layout.Find(food.Id)!.Open, "close it");
        await Click(Button("Start the day")); Expect(Sim is not null, "start the day");
        await Click(Button("4×")); Expect(Speed == 4, "set the speed");
        double before = Sim?.Time ?? 0; await Frames(10); Expect(Sim?.Time > before, "time passes");
        await Click(Button("Stop and replan")); Expect(Sim is null, "back to planning");
        GD.Print(fails == 0 ? "All controls work." : $"{fails} controls failed."); GetTree().Quit(fails);
    }
}
