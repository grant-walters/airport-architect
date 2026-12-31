using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

public enum Tool { Select, Move, Room, Floor, Path, Wall, Door, Belt, Object, Cleaners, Bulldoze, FireStation }

/// <summary>Runs the day and turns mouse and keyboard into building. The HUD shows what it holds.</summary>
public partial class GameScreen : Node3D
{
    public readonly Main Main;
    public Layout Layout;
    public List<FlightPlan> Plan;
    /// <summary>The airport being run over many days, or null on a practice morning.</summary>
    public Career? Career;
    public DayReport? Report;           // set when a career day has just ended
    readonly string slot = "";
    Layout? morning;                    // what the running day started with
    List<FlightPlan> dayPlan = [];
    bool dayFires;
    /// <summary>What has been ordered but not built, because the clock is stopped.</summary>
    public readonly Construction Work = new();
    int batch = 1;
    /// <summary>The review of the last day that ended at midnight.</summary>
    public Review? Yesterday;
    /// <summary>Clock speeds. The fast ones are only offered while nothing is going on.</summary>
    public static readonly (float speed, bool quietOnly)[] Speeds = [(1, false), (2, false), (4, false), (10, false), (30, true), (100, true)];
    float steady = 1;                   // the speed to fall back to when something happens
    const double StepBudget = 14;       // most milliseconds a frame may spend on the simulation
    int departed; double nextSettle;
    /// <summary>What the last flight brought in, shown beside the money for a moment.</summary>
    public string Pay = ""; public double PayUntil;
    public SiteMap Map;
    public Simulation? Sim;             // null while planning
    public bool Reviewed;
    public float Speed = 1;
    public bool Paused;
    public Tool Tool; public Kind Kind; public int Rot;
    public int SelectedObject; public int SelectedFlight = -1; public int SelectedPerson = -1;
    int moving;                         // the object the Move tool has picked up
    public string Message = ""; public double MessageUntil;
    public List<Issue> Issues = [];
    public CameraRig Camera = null!;
    public WorldView World = null!;
    PeopleView people = null!;
    Hud hud = null!;
    readonly List<Layout> undo = [], redo = [];
    double carry, overlayTimer, idleMinute = 7 * 60 + 40;
    Vector2I? dragFrom, rested; int ticked = -1; public readonly Stretch Hand = new(1, default);
    public float Budget => Career?.Money ?? Tuning.StartingBudget - Layout.TotalCost();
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

    /// <summary>Opens a career, in the middle of a day if it was saved there.</summary>
    public GameScreen(Main main, Career career, string slot, SaveFile.Loaded? saved = null)
    {
        Main = main; Career = career; this.slot = slot;
        Layout = career.Layout; Plan = career.Plan(); Map = new SiteMap(Layout); Paused = true;
        if (saved?.Sim is { } running)
        {
            Sim = running; morning = saved.Start; dayPlan = saved.Plan!; dayFires = career.EmergenciesToday; Work = saved.Work;
            batch = Work.Any ? Work.Jobs[^1].Batch + 1 : 1; career.Built = running.Layout; departed = running.Flights.Count(f => f.PushedAt >= 0);
        }
        else BeginDay(6 * 60);
    }

    /// <summary>Starts the clock on a new career day.</summary>
    void BeginDay(int from)
    {
        dayFires = Career!.EmergenciesToday; dayPlan = Career.Plan();
        Sim = Career.StartWholeDay(from); morning = Sim.Layout.Copy(); Career.Built = Sim.Layout;
        departed = 0; carry = 0; nextSettle = 0; SelectedFlight = SelectedPerson = -1;
    }

    public override void _Ready()
    {
        World = new WorldView { AirportName = Career?.FullName ?? "", AirportCode = Career?.Code ?? "" }; AddChild(World);
        people = new PeopleView(6000) { Look = LookOf }; AddChild(people); people.Under(World.Weather); World.TownSize = Career is { Stage: 1 } ? 2 : 3; AddChild(Hand);
        Camera = new CameraRig(); AddChild(Camera);
        hud = new Hud(this); AddChild(hud);
        World.Rebuild(Sim?.Layout ?? Layout); PlanBoxes();
        Recheck();
        if (Career is { Stage: 1 }) Camera.Set(new(40, 0, 6), 0, 50, 72);
        if (Career is { Day: 1 } && Sim!.Ticks == 0) hud.ShowWelcome();
        if (Main.Args.Count > 1) Automate();
    }

    public string Slot => slot;
    public void Say(string s) { Message = s; MessageUntil = Time.GetTicksMsec() / 1000.0 + 5; }
    public double Minute => Sim?.Minute ?? idleMinute;

    (Color, bool, bool) LookOf(int i)
    {
        ref var p = ref Sim!.P[i];
        if (p.Type == PersonType.Cleaner) return (new Color("e8a33d"), false, false);
        return (PeopleView.Palette[(i * 31 + 7) % PeopleView.Palette.Length], p.State == PState.Seated && Sim.Crowd.Mode[i] == Move.Still, p.HasBag && (p.Departing || p.State is PState.ToCurb) || !p.Departing && p.State == PState.ToCurb && p.BagNumber > 0);
    }

    // ---- The day ----

    /// <summary>Opens a practice morning. A career's clock never stops, so it has nothing to start.</summary>
    public void StartDay()
    {
        if (Career is not null) { Paused = false; return; }
        Recheck();
        if (Issues.Any(i => i.Blocks)) { Say("Fix the problems on the left first."); return; }
        if (Budget < 0) { Say($"You are {Ui.Money(-Budget)} over budget."); return; }
        if (Plan.Count == 0) { Say("Put at least one flight on the plan."); return; }
        Save();
        undo.Clear(); redo.Clear();
        Sim = new Simulation(Layout, Plan, seed);
        Paused = false; Reviewed = false; carry = 0;
        hud.CloseWindows();
    }

    /// <summary>Back to planning the practice morning.</summary>
    public void EndDay() { Sim = null; Reviewed = false; SelectedFlight = SelectedPerson = -1; Recheck(); hud.CloseWindows(); }

    public bool CanUse((float speed, bool quietOnly) s) => Sim is not null && (!s.quietOnly || Sim.Quiet);
    public void SetSpeed(float s)
    {
        var pick = Array.Find(Speeds, x => x.speed == s);
        if (!CanUse(pick)) { if (Sim is not null) Say($"{s}× is for quiet hours, when nobody is here."); return; }
        if (!pick.quietOnly) steady = s;
        Speed = s; Paused = false;
    }

    /// <summary>Moves the clock on by up to this many simulated seconds.</summary>
    void Run(double seconds)
    {
        carry += seconds; double stopAt = Time.GetTicksUsec() / 1000.0 + StepBudget;
        while (carry >= Tuning.Tick && !Sim!.Finished)
        {
            bool calm = Sim.Emergency is null or { Stage: FireStage.Coming }; Sim.Step(); carry -= Tuning.Tick;
            if (calm && Sim.Emergency is { Stage: FireStage.Burning } fire)
            {   // an emergency is easy to miss at high speed
                Speed = steady = 1; carry = 0; hud.Refresh(true);
                Say((fire.Kind == FireKind.EngineFire ? "An engine is on fire on the runway." : "Fuel has spilled at a stand.") + " Slowed to 1×. Click it under Needs attention to look.");
            }
            if (Speed > 10 && !Sim.Quiet) { Speed = steady; carry = 0; Say($"The airport is waking up. Back to {steady}×."); }
            if (Time.GetTicksUsec() / 1000.0 > stopAt && !Main.Args.ContainsKey("run")) carry = Math.Min(carry, Tuning.Tick);    // this computer can't keep up, so time slows down instead of the picture
        }
    }

    /// <summary>Puts earnings in the bank when a flight leaves, and every ten game minutes for wages.</summary>
    void Bank()
    {
        int gone = Sim!.Flights.Count(f => f.PushedAt >= 0);
        if (gone == departed && Sim.Minute < nextSettle) return;
        float before = Career!.Funds; int left = gone - departed; departed = gone; nextSettle = Sim.Minute + 10;
        var grants = Career.Settle(Sim);
        float gain = Career.Funds - before - grants.Sum(g => (float)g.Reward);
        if (left > 0) { Pay = (gain >= 0 ? "+" : "") + Ui.Money(gain); PayUntil = Time.GetTicksMsec() / 1000.0 + 4; }
        foreach (var g in grants) { Say($"Grant finished: {g.Name}. {Ui.Money(g.Reward)} is in the bank."); hud.Refresh(true); }
    }

    /// <summary>Midnight: the day is added up, the airlines have their say, and the next day follows at once.</summary>
    void Midnight()
    {
        double over = Sim!.Minute - 24 * 60;
        Career!.Settle(Sim); Save(); Saves.KeepPrevious(slot);
        Yesterday = Sim.MakeReview(); Report = Career.FinishDay(Sim); Career.Layout = Layout; Plan = Career.Plan();
        BeginDay((int)Math.Max(0, over));
        Save(); Recheck(); Reviewed = true;
        if (Career.Bankrupt) { Paused = true; hud.ShowReview(); }
        else Say($"Day {Report.Result.Day} is over: {Ui.Money(Report.Result.Result - Report.Upkeep - Report.Interest - Report.Levy)} after upkeep. {(Report.News.Count > 0 ? "There is news in Results." : "The full report is in Results.")}");
    }

    public override void _Process(double delta)
    {
        float sdt = 0;
        if (Sim is not null && !Paused && !Sim.Finished)
        {
            batch++;
            if (Work.Any && Work.Step(Sim)) { Career!.Built = Sim.Layout; World.Rebuild(Sim.Layout); PlanBoxes(); nextSettle = 0; hud.Refresh(true); }
            Run(Math.Min(delta, 0.1) * Speed);
            sdt = (float)(Math.Min(delta, 0.1) * Speed);
            if (Career is not null) Bank();
        }
        if (Sim is { Finished: true })
        {
            if (Career is not null) { if (!Career.Bankrupt) Midnight(); }
            else if (!Reviewed) { Reviewed = true; Saves.AddResult(Sim.MakeReview().Result); hud.ShowReview(); }
        }
        if (SelectedPerson >= 0 && (Sim is null || Sim.Crowd.Mode[SelectedPerson] == Move.None)) { SelectedPerson = -1; hud.Refresh(true); }
        float alpha = (float)Math.Clamp(carry / Tuning.Tick, 0, 1);
        World.SetTime(Minute % (24 * 60));
        World.Draw(Sim, alpha, sdt);
        if (Sim is not null) people.Draw(Sim.Crowd, alpha, Camera.Cam.GlobalPosition, sdt, Sim.Ticks + ((long)Sim.Changes.Count << 32) + ((long)(Career?.Day ?? 0) << 48));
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
        if (costly && spend > 0 && spend > Budget) { Say(TooDear(spend)); return; }
        undo.Add(Layout); redo.Clear();
        if (undo.Count > 100) undo.RemoveAt(0);
        Use(next);
    }
    string TooDear(int spend) => $"That costs {Ui.Money(spend)}, and you have {Ui.Money(Math.Max(0, Budget))}.";

    /// <param name="back">This is an undo, so an order that is still waiting is withdrawn instead of adding another.</param>
    void Use(Layout l, bool back = false)
    {
        var before = Layout; Layout = l; Map = new SiteMap(l);
        if (Career is null) { World.Rebuild(l); if (Running) Sim!.ApplyLayout(l); }
        else
        {
            Career.Layout = l;
            if (l.SameBuilding(before))
            {   // hiring, buying vehicles and opening hours need no builders
                Work.PassOrders(l); var now = Sim!.Layout.Copy(); now.TakeOrdersFrom(l); Sim.ApplyLayout(Work.Any ? now : l);
                Career.Built = Sim.Layout; World.Rebuild(Sim.Layout);
            }
            else if (!back || !Work.Withdraw(before)) Work.Order(l, batch);
        }
        if (l.Find(SelectedObject) is null) SelectedObject = 0;
        PlanBoxes(); Recheck();
    }
    public bool Running => Sim is { Finished: false };
    public bool CanUndo => undo.Count > 0; public bool CanRedo => redo.Count > 0;

    // What is planned but not built, as boxes: blue to build, red to take away.
    readonly List<(float x, float y, float w, float h, bool build)> boxes = [];
    readonly List<PlacedObject> planned = [];
    readonly List<Sheet> plates = []; readonly List<(int x, int y)> plannedWalls = [];
    void PlanBoxes()
    {
        boxes.Clear(); planned.Clear(); plannedWalls.Clear();
        if (Career is null || !Work.Any) return;
        var was = Sim!.Layout; var l = Layout;
        for (int y = 0; y < Layout.H; y++)
            for (int x = 0; x < Layout.W; x++)
            {   // one box for each run of changed tiles
                int from = x; bool build = l[x, y] != Tile.Ground;
                while (x < Layout.W && (l[x, y] != was[x, y] || l.Floors[0].Belts[Layout.At(x, y)] != was.Floors[0].Belts[Layout.At(x, y)]) && l[x, y] != Tile.Ground == build) x++;
                if (x > from) { boxes.Add((from, y, x - from, 1, build)); x--; }
            }
        for (int y = 0; y < Layout.H; y++) for (int x = 0; x < Layout.W; x++) if (l[x, y] == Tile.Wall && was[x, y] != Tile.Wall) plannedWalls.Add((x, y));
        for (int i = 0; i < boxes.Count; i++)     // rows of the same width join into one area
            for (int j = i + 1; j < boxes.Count; j++)
                if (boxes[j].x == boxes[i].x && boxes[j].w == boxes[i].w && boxes[j].build == boxes[i].build && boxes[j].y == boxes[i].y + boxes[i].h) { boxes[i] = boxes[i] with { h = boxes[i].h + boxes[j].h }; boxes.RemoveAt(j); j = i; }
        planned.AddRange(l.Objects.Where(o => was.Find(o.Id) is null));
        foreach (var o in was.Objects) if (l.Find(o.Id) is null) boxes.Add((o.X, o.Y, o.W, o.H, false));
        for (int s = Math.Min(l.Stands, was.Stands); s < Math.Max(l.Stands, was.Stands); s++) boxes.Add((Layout.StandX(s) - 18, -46, 36, 44, l.Stands > was.Stands));
        if (l.LongRunway != was.LongRunway) { float a = Airfield.RunwayEast(false), b = Airfield.RunwayEast(true); boxes.Add((a, Airfield.RunwayY - 15, b - a, 30, l.LongRunway)); }
        if (l.FireStation != was.FireStation)
        {
            if (was.FireStation is { } gone) boxes.Add((gone.X - 11, gone.Y - 12, 22, 20, false));
            if (l.FireStation is { } come) boxes.Add((come.X - 11, come.Y - 12, 22, 20, true));
        }
    }

    /// <summary>Undo stops here, because something has happened that can't be undone.</summary>
    public void ForgetUndo() { undo.Clear(); redo.Clear(); }
    /// <summary>After anything about flights changes.</summary>
    public void Retitle(string id) { Career!.Title = id; World.Rename(Career.FullName, Layout); }
    public void PlanChanged() { if (Career is null) return; Plan = Career.Plan(); nextSettle = 0; Recheck(); }
    public void Undo() => Step(undo, redo);
    public void Redo() => Step(redo, undo);
    void Step(List<Layout> from, List<Layout> to)
    {
        if (from.Count == 0) return;
        var l = from[^1]; int spend = l.TotalCost() - Layout.TotalCost();
        if (spend > 0 && spend > Budget) { Say(TooDear(spend)); return; }    // putting back what was sold costs money again
        from.RemoveAt(from.Count - 1); to.Add(Layout); Use(l, from == undo);
    }

    public void Recheck() { Issues = Map.Check(Plan); hud?.Refresh(true); }
    public void Save()
    {
        if (Career is null) { Saves.Write(SaveFile.Write(Layout, Plan)); return; }
        Saves.WriteAirport(slot, Running ? SaveFile.Write(Career, Sim, morning, dayPlan, dayFires, Work) : SaveFile.Write(Career));
    }
    public void PickTool(Tool t, Kind k = default) { Tool = t; Kind = k; dragFrom = rested = null; moving = 0; costKey = default; hud.Refresh(true); }
    /// <summary>Picks up something already built, to put it somewhere else.</summary>
    public void PickUp(int id) { if (Layout.Find(id) is not { } o) return; PickTool(Tool.Move, o.Kind); moving = id; Rot = o.Rot; }

    Vector2I MouseTile() { var g = Camera.Ground(GetViewport().GetMousePosition()); return new(Mathf.FloorToInt(g.X), Mathf.FloorToInt(g.Y)); }

    /// <summary>Where an object lands when the mouse is at its middle.</summary>
    PlacedObject GhostAt(Vector2I m)
    {
        PlacedObject At(int rot, int dx, int dy)
        {
            var o = new PlacedObject { Kind = Kind, Rot = rot };
            return new() { Kind = Kind, Rot = rot, X = m.X - o.W / 2 + dx, Y = m.Y - o.H / 2 + dy };
        }
        var plain = At(Rot, 0, 0);
        if (Kind is Kind.SortRoom or Kind.Claim)
        {   // snap to a nearby edge
            int x = plain.X, y = plain.Y;
            if (x < 5) x = 0; else if (x + plain.W > Layout.W - 5) x = Layout.W - plain.W; else if (y < 5) y = 0;
            return new() { Kind = Kind, Rot = Rot, X = x, Y = y };
        }
        if (Kind != Kind.Gate) return plain;
        // A gate jumps into the nearest outside wall and turns to fit it.
        var l = moving != 0 ? Without(moving) : Layout;
        for (int far = 0; far <= 4; far++)
            for (int k = 0; k < 4; k++)
                foreach (int d in new[] { far, -far })
                {
                    int rot = (Rot + k) & 3; var o = rot % 2 == 0 ? At(rot, 0, d) : At(rot, d, 0);
                    if (l.CanPlace(o.Kind, o.X, o.Y, o.Rot) is null) return o;
                }
        return plain;
    }
    Layout Without(int id) { var l = Layout.Copy(); if (l.Find(id) is { } o) l.Remove(o); return l; }

    // The change under the mouse, tried out on a copy so its price or problem can be shown before clicking.
    (Tool, Kind, int, Vector2I, Vector2I?, Layout?, float) costKey; PlacedObject? ghostObject;
    public string Hint = ""; public bool HintBad, HintSoft;
    void WeighUp(Vector2I m)
    {
        var from = dragFrom; var key = (Tool, Kind, Rot, m, from, Layout, Budget);
        if (key == costKey) return;
        costKey = key; Hint = ""; HintBad = HintSoft = false; ghostObject = null;
        if (Tool == Tool.Object || Tool == Tool.Move && moving != 0) ghostObject = GhostAt(m);
        if (Tool == Tool.Move && moving == 0) { Hint = StationNear() ? "Click to move the fire station" : Layout.ObjectAt(m.X, m.Y) is { } o ? $"Click to pick up: {o.Def.Name}" : "Click something to move it. It's free"; return; }
        if (Tool == Tool.Select || ChangeFor(from ?? m, m) is not { } change) return;
        var next = Layout.Copy(); var why = change(next); int spend = next.TotalCost() - Layout.TotalCost();
        HintSoft = Tool == Tool.Room && why is not null && from is { } f && (Math.Abs(f.X - m.X) < 2 || Math.Abs(f.Y - m.Y) < 2) || Tool == Tool.Room && from is null;
        HintBad = why is not null || spend > 0 && spend > Budget;
        Hint = why ?? (spend > 0 && spend > Budget ? TooDear(spend) : spend < 0 ? $"Returns {Ui.Money(-spend)}" : spend > 0 ? Ui.Money(spend) : "Free");
        if (Tool is Tool.Object or Tool.Move && why is null) Hint += "   R turns it";
        if (Tool == Tool.FireStation && why is null && next.FireStation is { } at)
        {
            float minutes = FireRoute.ResponseMinutes(at, Layout.LongRunway);
            Hint += $"\n{minutes:F1} minutes to the middle of the runway. {(minutes <= Tuning.FireResponseMinutes ? "Close enough" : $"Too far: {Tuning.FireResponseMinutes:F0} is the most allowed")}";
        }
    }
    bool StationNear() => Layout.FireStation is { } s && Camera.Ground(GetViewport().GetMousePosition()).DistanceTo(new(s.X, s.Y - 2)) < 10;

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
        int plate = 0; foreach (var (x, y, w, h, build) in boxes) { if (plate == plates.Count) plates.Add(new(Hand, 1, default)); var area = new Rect2(x, y, w, h); plates[plate++].Set(area, area, PlanView.Tint(build ? Fit.Ordered : Fit.Bad) with { A = 1 }, 0.3f, 1, 0, null, 0, false, 0.13f); }
        for (; plate < plates.Count; plate++) plates[plate].Hide();
        if (Career is not null && Work.Any && Sim is not null) foreach (var (x, y) in plannedWalls) World.GhostBox(x, y, 1, 1, new(0.45f, 0.74f, 1, 0.28f), 0.8f);
        foreach (var o in planned) World.GhostObject(o, true);
        if (SelectedPerson >= 0 && Sim is not null) { var p = Sim.Crowd.Pos(SelectedPerson); World.GhostBox(p.X - 0.5f, p.Y - 0.5f, 1, 1, new(1, 0.85f, 0.35f, 0.6f), 0.03f); }
        if (m != rested) rested = null; if (rested is not null && dragFrom is null) overUi = true;     // just let go here: show the result, not the next preview
        if (overUi || Tool == Tool.Select) { Hint = ""; costKey = default; } else WeighUp(m);
        if (!overUi && Tool != Tool.Select)
        {
            var good = new Color(0.4f, 0.95f, 0.6f, 0.45f); var from = dragFrom ?? m;
            switch (Tool)
            {
                case Tool.Object or Tool.Move:
                    if (ghostObject is not { } o) break;
                    World.GhostObject(o, !HintBad);
                    World.GhostBox(o.X, o.Y, o.W, o.H, !HintBad ? good : new(1, 0.3f, 0.25f, 0.4f), 0.02f);
                    if (o.Def.QueueWidth > 0) { var a = o.ToWorld((o.Def.W - o.Def.QueueWidth) / 2f, o.Def.H); var b = o.ToWorld((o.Def.W + o.Def.QueueWidth) / 2f, o.Def.H + 5); World.GhostBox(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y), new(0.5f, 0.8f, 1, 0.25f), 0.02f); }
                    break;
                case Tool.FireStation:
                    var spot = Camera.Ground(GetViewport().GetMousePosition()); World.GhostStation(spot, !HintBad);
                    // the road its trucks will take
                    var last = new System.Numerics.Vector2(spot.X, spot.Y);
                    foreach (var p in FireRoute.To(last, new(MathF.Max(Airfield.RunwayWest, MathF.Min(spot.X, Airfield.RunwayEast(Layout.LongRunway))), Airfield.RunwayY)))
                    { World.GhostBox(MathF.Min(last.X, p.X) - 3, MathF.Min(last.Y, p.Y) - 3, MathF.Abs(p.X - last.X) + 6, MathF.Abs(p.Y - last.Y) + 6, new(0.5f, 0.8f, 1, 0.25f), 0.04f); last = p; }
                    break;
                default:
                    bool line = Tool is Tool.Wall or Tool.Belt or Tool.Door, area = !line, drag = dragFrom is not null; var end = m; if (line) { if (Math.Abs(m.X - from.X) >= Math.Abs(m.Y - from.Y)) end.Y = from.Y; else end.X = from.X; }
                    int x = Math.Min(from.X, end.X), y = Math.Min(from.Y, end.Y), w = Math.Abs(from.X - end.X) + 1, h = Math.Abs(from.Y - end.Y) + 1; bool small = Tool == Tool.Room && (w < 3 || h < 3);
                    var tint = Tool == Tool.Bulldoze ? PlanView.Tint(Fit.Bad) : small || Tool == Tool.Cleaners && !HintBad ? PlanView.Tint(Fit.Warn) : HintBad ? PlanView.Tint(Fit.Bad) : PlanView.Tint(Fit.Good);
                    Hand.Show(new(x, y, w, h), null, tint with { A = 1 }, Camera.Ground(GetViewport().GetMousePosition()), drag, area, Tool is Tool.Room or Tool.Wall ? 1.9f : 0, Tool != Tool.Bulldoze);
                    if (drag && ticked >= 0 && ticked != w * h) Sounds.Tick(w + h); ticked = drag ? w * h : -1; break;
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
            if (b.Pressed) { dragFrom = m; if (Tool == Tool.Select) Click(m); else { Hand.Press(Camera.Ground(GetViewport().GetMousePosition())); Sounds.Play(Sound.Tick, 0.8f); } }
            else if (dragFrom is { } from) { dragFrom = null; if (Tool != Tool.Select) { Commit(from, m); rested = moving == 0 ? m : null; } }
        }
        if (e is InputEventKey { Pressed: true, Echo: false } k)
            switch (k.Keycode)
            {
                case Key.Space: if (Sim is not null) Paused = !Paused; break;
                case >= Key.Key1 and <= Key.Key6: SetSpeed(Speeds[k.Keycode - Key.Key1].speed); break;
                case Key.M: PickTool(Tool.Move); break;
                case Key.R: Rot = (Rot + 1) & 3; break;
                case Key.Escape: if (dragFrom is not null && Tool != Tool.Select) { dragFrom = null; Hand.Drop(); Sounds.Play(Sound.Drop); } else if (Tool != Tool.Select) PickTool(Tool.Select); else if (!hud.CloseWindows()) hud.ToggleMenu(); break;
                case Key.Z when k.CtrlPressed && k.ShiftPressed: Redo(); break;
                case Key.Z when k.CtrlPressed: Undo(); break;
                case Key.Y when k.CtrlPressed: Redo(); break;
                case Key.X: PickTool(Tool.Bulldoze); break;
                case Key.V: World.LowWalls = !World.LowWalls; World.Rebuild(Sim?.Layout ?? Layout); break;
                case Key.H: hud.Visible = !hud.Visible; break;
                case Key.Delete when SelectedObject != 0: { int id = SelectedObject; Edit(l => { l.Remove(l.Find(id)!); return null; }); break; }
            }
    }

    void Click(Vector2I m)
    {
        SelectedObject = 0; SelectedFlight = SelectedPerson = -1;
        if (Sim is not null)
        {
            var at = Camera.Ground(GetViewport().GetMousePosition());
            foreach (var p in Sim.Planes) if (new Vector2(p.Pos.X, p.Pos.Y).DistanceTo(at) < 19) SelectedFlight = p.Flight.Index;
            if (SelectedFlight < 0 && Sim.Vehicles.Find(v => new Vector2(v.Pos.X, v.Pos.Y).DistanceTo(at) < 4) is { } v2)
            { Say($"{char.ToUpper(Simulation.VehicleName(v2.Kind)[0])}{Simulation.VehicleName(v2.Kind)[1..]}: {v2.Describe()}."); if (v2.Flight is not null) SelectedFlight = v2.Flight.Index; }
            if (SelectedFlight < 0) SelectedPerson = Sim.PersonAt(new(at.X, at.Y));
        }
        if (SelectedFlight < 0 && SelectedPerson < 0 && Layout.ObjectAt(m.X, m.Y) is { } o) SelectedObject = o.Id;
        hud.Refresh(true);
    }

    void Commit(Vector2I a, Vector2I b)
    {
        if (Tool == Tool.Move && moving == 0)
        {
            if (StationNear()) PickTool(Tool.FireStation); else if (Layout.ObjectAt(b.X, b.Y) is { } o) PickUp(o.Id); else Say("Click something you have already built.");
            return;
        }
        costKey = default; dragFrom = a; WeighUp(b); dragFrom = null;      // settles where the object under the mouse goes
        if (ChangeFor(a, b) is not { } change) return;
        var before = Layout; Edit(change); bool ok = Layout != before; if (ok && ghostObject is { } put) Hand.Flash(new(put.X, put.Y, put.W, put.H), PlanView.Tint(Fit.Good) with { A = 1 }); else Hand.Release(ok); Sounds.Play(ok ? Sound.Place : Sound.Refuse);
        if (Layout != before && Tool is Tool.Move or Tool.FireStation) PickTool(Tool == Tool.Move ? Tool.Move : Tool.Select);
    }

    /// <summary>What letting go of the mouse at b would do, having pressed it at a.</summary>
    Func<Layout, string?>? ChangeFor(Vector2I a, Vector2I b)
    {
        int x0 = Math.Min(a.X, b.X), y0 = Math.Min(a.Y, b.Y), x1 = Math.Max(a.X, b.X), y1 = Math.Max(a.Y, b.Y);
        static string? Changed(int n) => n > 0 ? null : "Nothing can go there.";
        static void Each(int x0, int y0, int x1, int y1, Action<int, int> f) { for (int y = Math.Max(0, y0); y <= Math.Min(Layout.H - 1, y1); y++) for (int x = Math.Max(0, x0); x <= Math.Min(Layout.W - 1, x1); x++) f(x, y); }
        switch (Tool)
        {
            case Tool.FireStation:
                var spot = Camera.Ground(GetViewport().GetMousePosition()); var at = new System.Numerics.Vector2(spot.X, spot.Y);
                return l => { if (l.CanPlaceFireStation(at) is { } no) return no; l.FireStation = at; if (l.FireTrucks == 0) l.FireTrucks = 1; return null; };
            case Tool.Path: return l => { int n = 0; Each(x0, y0, x1, y1, (x, y) => { if (l[x, y] == Tile.Ground && l.SetTile(x, y, Tile.Pavement)) n++; }); return Changed(n); };
            case Tool.Object: { var g = ghostObject ?? GhostAt(b); return l => l.Place(g.Kind, g.X, g.Y, g.Rot, out _); }
            case Tool.Move: { if (moving == 0) return null; var g = ghostObject ?? GhostAt(b); int id = moving; return l => l.Move(id, g.X, g.Y, g.Rot, out _); }
            case Tool.Room: return l => { if (x1 - x0 < 2 || y1 - y0 < 2) return "Drag out a room, at least 3 by 3."; l.Room(x0, y0, x1, y1); return null; };
            case Tool.Floor: return l => { int n = 0; Each(x0, y0, x1, y1, (x, y) => { if (l[x, y] is Tile.Ground or Tile.Pavement && l.SetTile(x, y, Tile.Floor)) n++; }); return Changed(n); };
            case Tool.Wall: return l => Changed(Line(a, b).Count(t => l.SetTile(t.X, t.Y, Tile.Wall)));
            case Tool.Door: return l => Line(a, b).Count(t => Layout.InLot(t.X, t.Y) && l[t.X, t.Y] == Tile.Wall && l.SetTile(t.X, t.Y, Tile.Door)) > 0 ? null : "Doors go in walls.";
            case Tool.Belt:
                if (a == b) return _ => "Drag in the direction the bags should move.";
                bool flat = Math.Abs(b.X - a.X) >= Math.Abs(b.Y - a.Y);
                var dir = flat ? b.X > a.X ? BeltDir.East : BeltDir.West : b.Y > a.Y ? BeltDir.South : BeltDir.North;
                return l => Changed(Line(a, b).Count(t => l.SetBelt(t.X, t.Y, dir)));
            case Tool.Bulldoze: return l => { int n = 0; Each(x0, y0, x1, y1, (x, y) => { if (l.Bulldoze(x, y)) n++; }); return n > 0 ? null : "Nothing to remove here."; };
            case Tool.Cleaners:
                x0 = Math.Clamp(x0, 0, Layout.W - 1); x1 = Math.Clamp(x1, 0, Layout.W - 1); y0 = Math.Clamp(y0, 0, Layout.H - 1); y1 = Math.Clamp(y1, 0, Layout.H - 1);
                if (a == b) return l =>
                {   // click an area: add a cleaner
                    int i = l.Zones.FindLastIndex(z => a.X >= z.X && a.Y >= z.Y && a.X < z.X + z.W && a.Y < z.Y + z.H);
                    if (i < 0) return "Drag out an area for a cleaner to look after.";
                    if (l.Zones[i].Cleaners >= 4) return "Four cleaners is the most one area needs.";
                    l.Zones[i] = l.Zones[i] with { Cleaners = l.Zones[i].Cleaners + 1 }; return null;
                };
                return l => { l.Zones.Add(new(l.NextId++, 0, x0, y0, x1 - x0 + 1, y1 - y0 + 1, 1)); return null; };
            default: return null;
        }
    }

    // ---- Hands-free runs for tests and screenshots ----

    async void Automate()
    {
        var a = Main.Args;
        if (a.TryGetValue("days", out var days) && Career is not null)
        {   // let the automatic player run the airport for a while first
            Career.Built = null; for (int i = 0; i < int.Parse(days); i++) AutoPlayer.PlayDay(Career);
            AutoPlayer.Prepare(Career); Plan = Career.Plan(); Layout = Career.Layout; Map = new SiteMap(Layout); Career.Built = null; BeginDay(0); Recheck(); World.Rebuild(Layout); hud.CloseWindows();
        }
        if (a.ContainsKey("tryui")) { await TryUi(); return; }
        if (a.TryGetValue("until", out var until))
        {
            StartDay();
            if (Career is not null && !a.ContainsKey("days")) { AutoPlayer.Prepare(Career); Career.Built = null; Layout = Career.Layout; Plan = Career.Plan(); Map = new SiteMap(Layout); BeginDay(0); World.Rebuild(Layout); hud.CloseWindows(); }
            if (Sim is null) { foreach (var i in Issues) GD.PrintErr(i.Text); GetTree().Quit(1); return; }
            int min = until == "fire" ? 0 : until.Split(':') is [var h, var mm] ? int.Parse(h) * 60 + int.Parse(mm) : 24 * 60;
            if (a.TryGetValue("fire", out var burning)) Sim.PlanFire(burning == "spill" ? FireKind.FuelSpill : FireKind.EngineFire, Sim.Flights.First(f => !f.Plan.Private).Index);
            if (until == "fire") { while (!Sim.Finished && Sim.Emergency is not { Stage: not FireStage.Coming }) Sim.Step(); double from = Sim.Minute; while (!Sim.Finished && Sim.Minute < from + 3) Sim.Step(); if (Sim.Emergency is { } e) Camera.Set(new(e.At.X, 0, e.At.Y), 30, 30, 60); }
            else while (Sim.Minute < min && !Sim.Finished) { Sim.Step(); if (Career is not null) Bank(); }
            Paused = true;
        }
        if (a.TryGetValue("overlay", out var ov)) World.Mode = Enum.Parse<Overlay>(ov, true);
        if (a.TryGetValue("why", out var code) && Sim is not null) SelectedFlight = Sim.Flights.First(f => f.Plan.Code == code).Index;
        if (a.TryGetValue("view", out var view)) { var v = view.Split(',').Select(float.Parse).ToArray(); Camera.Set(new(v[0], 0, v[1]), v[2], v[3], v[4]); }
        if (a.TryGetValue("select", out var kind)) SelectedObject = Layout.Objects.First(o => o.Kind == Enum.Parse<Kind>(kind, true)).Id;
        if (a.TryGetValue("tool", out var use))
        {   // for example --tool Gate,60,5 holds a gate over that tile, and --plan first plans a room and a fire station
            if (a.ContainsKey("plan")) { Paused = true; Edit(l => { l.Room(68, 2, 84, 11); l.Place(Kind.Seats, 72, 6, 0, out _); l.FireStation = new(100, -121); l.FireTrucks = 1; return null; }, false); }
            var at = use.Split(','); if (Enum.TryParse<Tool>(at[0], out var t)) PickTool(t); else PickTool(Tool.Object, Enum.Parse<Kind>(at[0]));
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var spot = Camera.Cam.UnprojectPosition(new(float.Parse(at[1]), 0, float.Parse(at[2]))) * GetViewport().GetScreenTransform().Scale;
            Input.WarpMouse(spot); Input.ParseInputEvent(new InputEventMouseMotion { Position = spot, GlobalPosition = spot });
        }
        if (a.TryGetValue("category", out var cat)) hud.OpenCategory(cat);
        if (a.ContainsKey("demo"))
        {   // draws two rooms with a visible mouse, for filming
            hud.CloseWindows(); var hand = new DemoHand(this, hud); Vector2 On(Vector2 p) => Camera.Cam.UnprojectPosition(new(p.X, 0, p.Y)) * GetViewport().GetScreenTransform().Scale;
            await hand.Wait(10); await hand.Hit("Room"); await hand.Pull(On, new(62.5f, 20.5f), new(74.5f, 25.5f), new(80.5f, 30.5f)); await hand.Hit("Wall"); await hand.Pull(On, new(70.5f, 21.5f), new(70.5f, 29.5f)); await hand.Hit("Remove"); await hand.Pull(On, new(74.5f, 24.5f), new(80.5f, 30.5f)); await hand.Wait(20); GetTree().Quit(); return;
        }
        if (a.ContainsKey("nohud")) hud.Visible = false;
        if (a.TryGetValue("panel", out var panel)) { if (Sim is { Finished: true } && !Reviewed) for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); hud.ShowPanel(panel); }
        hud.Refresh(true);
        if (a.ContainsKey("save")) Save();
        if (a.TryGetValue("run", out var length))
        {   // lets the clock run on for this many seconds, for recording a clip with Godot's --write-movie
            if (a.TryGetValue("speed", out var fast)) Speed = steady = float.Parse(fast);
            if (Sim is null) StartDay();
            Paused = false; if (length.Length == 0) return;
            await ToSignal(GetTree().CreateTimer(double.Parse(length)), SceneTreeTimer.SignalName.Timeout);
            if (!a.ContainsKey("shot")) { GetTree().Quit(); return; }
        }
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
        GetViewport().Disable3D = true;
        int fails = 0;
        void Expect(bool ok, string what) { GD.Print((ok ? "ok    " : "FAIL  ") + what); if (!ok) fails++; }
        await Frames(5);
        Button Named(string text) => hud.FindChildren("*", "Button", true, false).OfType<Button>().First(q => q.Text.StartsWith(text) && q.IsVisibleInTree());
        Vector2 Starts(string text) => Named(text).GetGlobalRect().GetCenter() * GetViewport().GetScreenTransform().Scale;
        if (Career is { } c)
        {
            Expect(Sim is not null && Paused, "the clock is there from the start, paused");
            await Click(Button("See the offers")); int offers = c.Offers.Count; Expect(offers > 0, "there are offers");
            await Click(Button("Accept")); Expect(c.Contracts.Count == 1 && c.Offers.Count == offers - 1, "accept an offer"); Expect(Sim!.Flights.Length == 1, "it flies today");
            if (c.Offers.Count > 0) { await Click(Button("Ask for 10% more")); Expect(c.Offers.Any(o => o.Countered) || c.Offers.Count < offers - 1, "ask for more money"); }
            await Click(Button("Close")); await Click(Button("Grants")); double cash = c.Money;
            await Click(Button("Take it")); Expect(c.Money > cash, "take a grant");
            await Click(Button("Close")); int stands = Layout.Stands; double at = Sim.Time;
            await Click(Button("Airfield")); await Click(Button("+ stand")); Expect(Layout.Stands == stands + 1 && Sim.Layout.Stands == stands && Work.Any, "plan a stand while paused");
            await Click(Button("Undo")); Expect(Layout.Stands == stands && !Work.Any, "take it back"); await Click(Button("Redo")); Expect(Sim.Time == at, "no time has passed");
            await Click(Button("1×")); await Frames(4); Expect(!Paused && Sim.Layout.Stands == stands + 1 && !Work.Any, "it gets built once the clock runs");
            await Click(Button("Pause")); Expect(Paused, "pause");
            await Click(Button("Airport"));
            var list = hud.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>().First(q => q.Text == "Municipal Airport"); float zoom = GetViewport().GetScreenTransform().Scale.Y;
            await Click(Button("Municipal Airport")); await Frames(20); var menu = list.GetPopup();
            await Click(((Vector2)menu.Position + new Vector2(60, menu.Size.Y * 1.5f / menu.ItemCount)) * zoom); await Frames(20); Expect(c.Title == "field" && World.AirportName == "Port Merrow Field", "choose another title");
            await Click(Button("Close"));
            await Click(Button("10×")); Expect(Speed == 10 && !Paused, "set the speed");
            while (!Sim.Quiet) Sim.Step(); await Click(Button("100×")); Expect(Speed == 100, "a faster speed when it is quiet");
            while (Sim.Quiet) Sim.Step(); await Frames(3); Expect(Speed == 10, "which drops back when something happens");
            float funds = c.Funds; while (Sim.Flights.Any(f => f.PushedAt < 0)) Sim.Step(); await Frames(4); Expect(c.Funds > funds, "the flight pays as it leaves");
            Expect(Sim.PersonAt(new(-500, -500)) < 0, "nobody is out in the fields");
            while (!Sim.Finished) Sim.Step(); await Frames(6);
            Expect(Report is not null && c.Day == 2 && Sim.Minute < 60 && !Paused, "midnight passes and day 2 begins by itself");
            await Click(Button("Results")); Expect(Named("Close").IsVisibleInTree(), "read the report"); await Click(Button("Close"));
            await Click(Button("Pause")); c.Funds += 200_000; Recheck();
            await Click(Starts("Fire station")); Camera.Set(new(100, 0, -121), 0, 50, 90); await Frames(3);
            await Click(OnScreen(100, -121)); Expect(Layout.FireStation is not null, "place a fire station between the runway and the taxiway");
            await Click(Button("Ready-made")); await Click(Starts("Small airline terminal")); Expect(Layout.Objects.Any(o => o.Kind == Kind.Security), "put up a ready-made terminal");
            var lane = Layout.Objects.First(o => o.Kind == Kind.Security); Camera.Set(new(lane.Center.X, 0, lane.Center.Y), 0, 60, 60); await Frames(3);
            await Click(Button("Move")); await Click(OnScreen(lane.Center.X, lane.Center.Y)); await Click(OnScreen(lane.Center.X - 6, lane.Center.Y));
            Expect(Layout.Find(lane.Id) is null && Layout.Objects.Count(o => o.Kind == Kind.Security) == 1 && Layout.Objects.First(o => o.Kind == Kind.Security).X < lane.X, "move a security lane");
            int jobs = Work.Jobs.Count, wide = Sim.Layout.Objects.Count; Camera.Set(new(70, 0, 24), 0, 60, 60); await Frames(3); await Click(Button("Building"));
            await Click(Starts("Floor")); await Drag(OnScreen(104.5f, 20.5f), OnScreen(107.5f, 22.5f)); await Drag(OnScreen(104.5f, 26.5f), OnScreen(107.5f, 28.5f)); Expect(Paused && Work.Jobs.Count == jobs + 2, "planning a second thing keeps the first");
            await Click(Button("Undo")); Expect(Work.Jobs.Count == jobs + 1, "undo takes back only the last");
            Save(); var again = SaveFile.LoadCareer(Saves.ReadAirport(slot, false)); Expect(!again.DayLost && again.Work.Jobs.Count == Work.Jobs.Count && again.Sim!.Ticks == Sim.Ticks, "save and load, plans included");
            GD.Print(fails == 0 ? "All controls work." : $"{fails} controls failed."); GetTree().Quit(fails); return;
        }
        int objects = Layout.Objects.Count;
        await Click(Button("Passengers")); await Click(Starts("Seats")); Expect(Tool == Tool.Object && Kind == Kind.Seats, "pick a tool");
        await Click(OnScreen(80.5f, 40.5f)); Expect(Layout.Objects.Count == objects + 1, "place seats");
        await Click(Button("Undo")); Expect(Layout.Objects.Count == objects, "undo");
        await Click(Button("Redo")); Expect(Layout.Objects.Count == objects + 1, "redo");
        await Click(Button("Building")); await Click(Starts("Wall")); await Drag(OnScreen(70.5f, 44.5f), OnScreen(80.5f, 44.5f)); Expect(Layout[75, 44] == Tile.Wall, "drag a wall");
        await Click(Starts("Door")); await Click(OnScreen(75.5f, 44.5f)); Expect(Layout[75, 44] == Tile.Door, "put a door in it");
        await Click(Button("Remove")); await Click(OnScreen(80.5f, 40.5f)); Expect(Layout.Objects.Count == objects, "remove seats");
        await Click(Button("Select")); var food = Layout.Objects.First(o => o.Kind == Kind.Food);
        await Click(OnScreen(food.Center.X, food.Center.Y)); Expect(SelectedObject == food.Id, "select the food stall");
        await Click(Button("Close it")); Expect(!Layout.Find(food.Id)!.Open, "close it");
        await Click(Button("Start the day")); Expect(Sim is not null, "start the day");
        await Click(Button("4×")); Expect(Speed == 4, "set the speed");
        double before = Sim?.Time ?? 0; await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout); Expect(Sim?.Time > before, "time passes");
        await Click(Button("Stop and replan")); Expect(Sim is null, "back to planning");
        GD.Print(fails == 0 ? "All controls work." : $"{fails} controls failed."); GetTree().Quit(fails);
    }
}
