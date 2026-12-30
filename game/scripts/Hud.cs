using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>All panels. Rebuilt a few times a second from the game's state, so it never goes stale.</summary>
public partial class Hud : CanvasLayer
{
    readonly GameScreen g;
    Control root = null!;
    Label clock = null!, stats = null!, message = null!;
    Button go = null!, pause = null!, undo = null!, redo = null!;
    readonly List<(Button b, float speed)> speeds = [];
    readonly List<(Button b, Tool t, Kind k)> tools = [];
    OptionButton view = null!;
    VBoxContainer left = null!, right = null!, window = null!;
    PanelContainer leftBox = null!, rightBox = null!, windowBox = null!;
    double timer;
    string leftKey = "", rightKey = "";
    enum Window { None, Flights, Offers, Airlines, Grants, Money, Airport, Review, Menu, Help, Welcome }
    Window open;

    public Hud() : this(null!) { }
    public Hud(GameScreen game) => g = game;

    public override void _Ready()
    {
        root = new Control { Theme = Ui.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect); AddChild(root);

        // Top bar
        var top = Panel(Control.LayoutPreset.TopWide, 8, 8, -8, 0); var bar = new HBoxContainer(); bar.AddThemeConstantOverride("separation", 8); top.AddChild(bar);
        clock = Ui.Text("", 24, Ui.Gold); clock.CustomMinimumSize = new(150, 0); bar.AddChild(clock);
        go = Ui.Button("Start the day", g.Go); bar.AddChild(go);
        pause = Ui.Button("Pause", () => g.Paused = !g.Paused, true); pause.TooltipText = "Space"; bar.AddChild(pause);
        foreach (float s in new[] { 1f, 2f, 4f, 10f }) { float sp = s; var b = Ui.Button($"{s}×", () => { g.Speed = sp; g.Paused = false; }, true); b.TooltipText = $"Key {(s == 10 ? 4 : s == 4 ? 3 : (int)s)}"; bar.AddChild(b); speeds.Add((b, s)); }
        bar.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var strip = Panel(Control.LayoutPreset.CenterTop, 0, 62, 0, 0); strip.GrowHorizontal = Control.GrowDirection.Both; stats = Ui.Text("", 16, Ui.White); strip.AddChild(stats);
        view = new OptionButton { FocusMode = Control.FocusModeEnum.None, TooltipText = "Colored views of the terminal" };
        foreach (var (name, tip) in new[] { ("Normal view", ""), ("Secure areas", "Blue is public, green is past security, red is a gap between them"), ("Crowding", "Crowds and noise lower mood, and walls stop them"), ("Cleanliness", "Brown is dirty"), ("Sign cover", "Green: people can see a sign. Orange: they walk slower") })
        { view.AddItem(name); view.SetItemTooltip(view.ItemCount - 1, tip); }
        view.ItemSelected += n => g.World.Mode = (Overlay)(int)n; bar.AddChild(view);
        bar.AddChild(Ui.Button("Flights", () => Toggle(Window.Flights)));
        if (g.Career is not null) { bar.AddChild(Ui.Button("Offers", () => Toggle(Window.Offers))); bar.AddChild(Ui.Button("Grants", () => Toggle(Window.Grants))); bar.AddChild(Ui.Button("Money", () => Toggle(Window.Money))); bar.AddChild(Ui.Button("Airport", () => Toggle(Window.Airport))); }
         bar.AddChild(Ui.Button("Results", () => Toggle(Window.Review))); bar.AddChild(Ui.Button("Help", () => Toggle(Window.Help))); bar.AddChild(Ui.Button("Menu", ToggleMenu));

        // Build bar
        var bottom = Panel(Control.LayoutPreset.BottomWide, 8, 0, -8, -8); bottom.GrowVertical = Control.GrowDirection.Begin;
        var flow = new HFlowContainer(); flow.AddThemeConstantOverride("h_separation", 4); flow.AddThemeConstantOverride("v_separation", 6); bottom.AddChild(flow);
        undo = Ui.Button("Undo", g.Undo); undo.TooltipText = "Ctrl+Z"; redo = Ui.Button("Redo", g.Redo); redo.TooltipText = "Ctrl+Y";
        void Pick(string name, string tip, Tool t, Kind k = default) { var b = Ui.Button(name, () => g.PickTool(t, k), true); b.TooltipText = tip; flow.AddChild(b); tools.Add((b, t, k)); }
        Pick("Select", "Click a plane, vehicle or object to see what it is doing", Tool.Select);
        Pick("Room", "Drag out floor with walls round it. $4 a tile of floor, $20 a tile of wall", Tool.Room); Pick("Floor", "$4 a tile", Tool.Floor); Pick("Path", "Outdoor paving, from a door to the curb. $2 a tile", Tool.Path); Pick("Wall", "$20 a tile", Tool.Wall); Pick("Door", "Click a wall. $120", Tool.Door);
        Pick("Belt", "Drag the way bags should move, from behind check-in to a sorting room. $60 a tile. Belts pass through walls but people can't cross them", Tool.Belt);
        foreach (var d in Catalog.All) Pick(d.Name, $"{d.Name}, ${d.Cost:N0}" + (d.WagePerHour > 0 ? $", ${d.WagePerHour:N0} an hour" : "") + $"\n{d.Help}\nR turns it", Tool.Object, d.Kind);
        Pick("Cleaners", "Drag out an area for a cleaner. Click an area to add another. $300 each", Tool.Cleaners);
        Pick("Remove", "Click or drag. Key X. You get the full price back", Tool.Bulldoze);
        flow.AddChild(undo); flow.AddChild(redo);

        leftBox = Panel(Control.LayoutPreset.TopLeft, 8, 66, 0, 0); left = new VBoxContainer { CustomMinimumSize = new(290, 0) }; leftBox.AddChild(left);
        rightBox = Panel(Control.LayoutPreset.TopRight, 0, 66, -8, 0); rightBox.GrowHorizontal = Control.GrowDirection.Begin; right = new VBoxContainer { CustomMinimumSize = new(370, 0) }; rightBox.AddChild(right);
        windowBox = Panel(Control.LayoutPreset.Center, 0, 0, 0, 0); windowBox.GrowHorizontal = Control.GrowDirection.Both; windowBox.GrowVertical = Control.GrowDirection.Both; window = new VBoxContainer { CustomMinimumSize = new(640, 0) }; window.AddThemeConstantOverride("separation", 7); windowBox.AddChild(window); windowBox.Visible = false;
        message = Ui.Text("", 18, Ui.Gold); message.SetAnchorsPreset(Control.LayoutPreset.CenterTop); message.Position = new(0, 106); message.GrowHorizontal = Control.GrowDirection.Both; message.LabelSettings.OutlineSize = 6; message.LabelSettings.OutlineColor = new("0b1218"); root.AddChild(message);
        if (Main.Args.Count == 0 && g.Career is null && !Saves.Exists) Toggle(Window.Help);
    }

    PanelContainer Panel(Control.LayoutPreset p, float l, float t, float r, float b)
    {
        var c = new PanelContainer(); root.AddChild(c); c.SetAnchorsPreset(p);
        c.OffsetLeft = l; c.OffsetTop = t; c.OffsetRight = r; c.OffsetBottom = b;
        return c;
    }

    public override void _Process(double delta)
    {
        if (g is null) return;
        var sim = g.Sim;
        clock.Text = sim is null ? g.Career is null ? "Planning" : $"Day {g.Career.Day}" : Planner.Clock(sim.Minute);
        go.Text = sim is null ? "Start the day" : sim.Finished ? g.Career is null ? "Plan again" : "Next day" : g.Career is null ? "Stop and replan" : "Restart the day";
        pause.Disabled = sim is null; pause.SetPressedNoSignal(g.Paused);
        foreach (var (b, s) in speeds) { b.Disabled = sim is null; b.SetPressedNoSignal(!g.Paused && g.Speed == s); }
        foreach (var (b, t, k) in tools) b.SetPressedNoSignal(g.Tool == t && (t != Tool.Object || g.Kind == k));
        if (view.Selected != (int)g.World.Mode) view.Selected = (int)g.World.Mode;
        undo.Disabled = !g.CanUndo; redo.Disabled = !g.CanRedo;
        message.Text = Time.GetTicksMsec() / 1000.0 < g.MessageUntil ? g.Message : "";
        string money = g.Career is { Rules.FreeMoney: true } ? "Unlimited money" : g.Career is not null ? Ui.Money(g.Budget) : $"{Ui.Money(g.Budget)} " + (sim is null ? "left to build" : "left");
        if (g.Career is { } cr) money = $"{cr.Code}   ·   {money}" + (sim is null ? $"   ·   reputation {cr.Reputation:F0}" : "");
        stats.Text = sim is null ? $"{money}   ·   {g.Plan.Count} flights planned"
            : $"{money}   ·   {sim.PeopleInside:N0} people   ·   {sim.Flights.Count(f => f.PushedAt >= 0)} of {sim.Flights.Length} departed, {sim.Flights.Count(f => f.OnTime)} on time   ·   {sim.TotalMissed} missed";
        timer -= delta;
        if (timer <= 0) { timer = 0.4; Refresh(false); }
    }

    /// <summary>Rebuilds the side panels when what they say has changed.</summary>
    public void Refresh(bool force)
    {
        if (left is null) return;
        var l = LeftRows(); string key = string.Join('|', l.Select(r => r.text + r.c));
        if (force || key != leftKey) { leftKey = key; Fill(left, l, 290); leftBox.ResetSize(); }
        leftBox.Visible = open == Window.None;
        var r = RightRows(out var extra); key = string.Join('|', r.Select(x => x.text)) + g.SelectedFlight + g.SelectedObject + g.Layout.FuelTrucks + g.Layout.BagCarts + g.Layout.Tugs;
        if (force || key != rightKey)
        {
            rightKey = key; Fill(right, r, 370); extra?.Invoke(right);
            rightBox.ResetSize();
        }
        rightBox.Visible = open == Window.None && right.GetChildCount() > 0;
    }

    readonly record struct Row(string text, Color c, Action? go = null, int size = 15, float progress = -1);

    static void Fill(VBoxContainer box, List<Row> rows, int width)
    {
        Ui.Clear(box);
        foreach (var r in rows)
        {
            if (r.progress >= 0)
            {
                var h = new HBoxContainer(); var t = Ui.Text(r.text, 14, r.c); t.CustomMinimumSize = new(width - 95, 0); h.AddChild(t);
                var p = new ProgressBar { MaxValue = 1, Value = r.progress, ShowPercentage = false, CustomMinimumSize = new(85, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; h.AddChild(p); box.AddChild(h);
            }
            else if (r.size != 15) box.AddChild(Ui.Text(r.text, r.size, r.c));
            else box.AddChild(Ui.LinkText(r.text, r.c, r.go, width));
        }
    }

    Action? Fly(System.Numerics.Vector2? at, int flight = -1, int obj = 0) => at is null && flight < 0 ? null : () =>
    {
        if (at is { } p) g.Camera.LookAtPlace(new(p.X, p.Y), flight >= 0 ? 75 : 40);
        if (flight >= 0) { g.SelectedFlight = flight; g.SelectedObject = 0; } else if (obj != 0) { g.SelectedObject = obj; g.SelectedFlight = -1; }
        Refresh(true);
    };

    List<Row> LeftRows()
    {
        var rows = new List<Row>();
        if (g.Sim is not { } sim)
        {
            var stop = g.Issues.Where(i => i.Blocks).ToList(); var warn = g.Issues.Where(i => !i.Blocks).ToList();
            rows.Add(new(stop.Count == 0 ? "Ready to open" : "Before you can open", stop.Count == 0 ? Ui.Good : Ui.Bad, null, 18));
            foreach (var i in stop.Take(7)) rows.Add(new(i.Text, Ui.White, Fly(i.At)));
            foreach (var i in warn.GroupBy(i => i.Text).Take(5)) rows.Add(new((i.Count() > 1 ? $"{i.Count()} times: " : "") + i.Key, Ui.Soft, Fly(i.First().At)));
            foreach (var c in Planner.Clashes(g.Plan).Take(4)) rows.Add(new(c, Ui.Bad, ShowFlights));
            return rows;
        }
        var alerts = sim.Alerts();
        rows.Add(new(alerts.Count == 0 ? "All running smoothly" : "Needs attention", alerts.Count == 0 ? Ui.Good : Ui.Gold, null, 18));
        foreach (var a in alerts.Take(5)) rows.Add(new(a.text, Ui.White, Fly(a.at, a.flight, a.obj)));
        rows.Add(new("Flights", Ui.Gold, null, 18));
        foreach (var f in sim.Flights.Where(f => f.Phase != FlightPhase.Gone || f.TookOffAt > sim.Time - 60).Take(7))
        {
            double late = sim.Minute - f.Plan.Departs;
            bool bad = f.PushedAt < 0 ? late > 1 : !f.OnTime;
            rows.Add(new($"{f.Plan.Code}  {Planner.Clock(f.Plan.Departs)}  stand {f.Plan.Stand + 1}\n{(f.PushedAt < 0 && late > 1 && f.Blocker is { } b ? $"{Math.Round(late)} min late: {Simulation.CauseName(b)}" : sim.Status(f))}", bad ? Ui.Bad : Ui.White, Fly(Airfield.Stand(f.Plan.Stand), f.Index)));
        }
        return rows;
    }

    List<Row> RightRows(out Action<VBoxContainer>? extra)
    {
        var rows = new List<Row>(); extra = null;
        if (g.Sim is { } sim && g.SelectedFlight >= 0)
        {
            var f = sim.Flights[g.SelectedFlight];
            rows.Add(new($"{f.Plan.Code} to {f.Plan.City}", Ui.Gold, null, 20));
            rows.Add(new($"{f.Plan.Owner.Name}, {f.Plan.Type.Name}, {f.Plan.Seats} seats. {sim.Status(f)}.", Ui.Soft));
            foreach (var (name, p, detail) in sim.Checklist(f)) rows.Add(new($"{name}: {detail}", p >= 1 ? Ui.Good : Ui.White, null, 15, Mathf.Clamp(p, 0, 1)));
            bool late = f.PushedAt < 0 ? sim.Minute > f.Plan.Departs : !f.OnTime;
            rows.Add(new(late ? "Why is it late?" : "How is it going?", Ui.Gold, null, 18));
            int n = 0;
            foreach (var link in sim.Why(f)) rows.Add(new((n++ == 0 || !late ? "" : "because: ") + link.Text, n == 1 ? Ui.White : Ui.Soft, Fly(link.At, link.FlightIndex == f.Index ? -1 : link.FlightIndex, link.ObjectId)));
            if (f.PushedAt < 0 && f.Expected > 0)
            {
                rows.Add(new("Where its passengers are", Ui.Gold, null, 18));
                foreach (var (label, count, at, id) in sim.Whereabouts(f).Take(6)) rows.Add(new($"{count} {label}", Ui.Soft, Fly(at)));
            }
            return rows;
        }
        if (g.SelectedObject != 0 && g.Layout.Find(g.SelectedObject) is { } o)
        {
            rows.Add(new(o.Def.Name, Ui.Gold, null, 20));
            rows.Add(new(o.Def.Help, Ui.Soft));
            if (g.Sim is { } s && s.Layout.Find(o.Id) is { } live) foreach (var t in s.Describe(live)) rows.Add(new(t, Ui.White));
            if (o.Def.WagePerHour > 0) rows.Add(new($"${o.Def.WagePerHour * (o.Kind == Kind.SortRoom ? o.Workers : 1):N0} an hour" + (o.Open ? "" : ", closed"), Ui.Soft));
            int id = o.Id;
            extra = box =>
            {
                var h = new HBoxContainer(); box.AddChild(h);
                void Set(string name, Action<PlacedObject> change) => h.AddChild(Ui.Button(name, () => g.Edit(l => { change(l.Find(id)!); return null; }, false)));
                if (o.Def.WagePerHour > 0) Set(o.Open ? "Close it" : "Open it", x => x.Open = !x.Open);
                if (o.Kind == Kind.SortRoom) { if (o.Workers < 4) Set("Add a sorter", x => x.Workers++); if (o.Workers > 1) Set("Remove a sorter", x => x.Workers--); }
                if (o.Kind == Kind.Gate) for (int k = 0; k < g.Layout.Stands; k++) { int st = k; var b = Ui.Button($"Stand {k + 1}", () => g.Edit(l => { var me = l.Find(id)!; var other = l.Objects.Find(q => q.Kind == Kind.Gate && q.Stand == st); if (other is not null) other.Stand = me.Stand; me.Stand = st; return null; }, false)); b.Disabled = o.Stand == k; h.AddChild(b); }
                h.AddChild(Ui.Button("Remove", () => g.Edit(l => { l.Objects.RemoveAll(q => q.Id == id); return null; })));
            };
            return rows;
        }
        if (g.Sim is null)
        {
            rows.Add(new("Ground vehicles", Ui.Gold, null, 18));
            rows.Add(new("They are sent out automatically and shared by all stands.", Ui.Soft));
        }
        else rows.Add(new("Ground vehicles", Ui.Gold, null, 18));
        extra = Fleet;
        return rows;
    }

    void Fleet(VBoxContainer box)
    {
        void Line(string name, VehicleKind k, Func<Layout, int> get, Action<Layout, int> set)
        {
            var h = new HBoxContainer(); box.AddChild(h);
            var t = Ui.Text($"{name}: {get(g.Layout)}", 15); t.CustomMinimumSize = new(210, 0); h.AddChild(t);
            var less = Ui.Button("Sell", () => g.Edit(l => { if (get(l) == 0) return "There are none to sell."; if (get(l) == 1 && (g.Career is null || k == VehicleKind.FuelTruck || g.Plan.Any(f => !f.Private))) return k == VehicleKind.FuelTruck ? "Every plane needs fuel, so keep at least one." : "Airliners need at least one."; set(l, get(l) - 1); return null; })); h.AddChild(less);
            h.AddChild(Ui.Button($"Buy ${Catalog.VehicleCost(k):N0}", () => g.Edit(l => { if (get(l) >= 6) return "The depot only holds six of each."; set(l, get(l) + 1); return null; })));
        }
        Line("Fuel trucks", VehicleKind.FuelTruck, l => l.FuelTrucks, (l, n) => l.FuelTrucks = n);
        Line("Bag carts", VehicleKind.BagCart, l => l.BagCarts, (l, n) => l.BagCarts = n);
        Line("Tugs", VehicleKind.Tug, l => l.Tugs, (l, n) => l.Tugs = n);
    }

    // ---- Windows ----

    public bool CloseWindows() { bool was = open != Window.None; open = Window.None; if (windowBox is not null) windowBox.Visible = false; if (was) Refresh(true); return was; }
    public void ToggleMenu() => Toggle(Window.Menu);
    public void ShowFlights() { CloseWindows(); Toggle(Window.Flights); }
    public void ShowReview() { CloseWindows(); Toggle(Window.Review); }

    void Toggle(Window w)
    {
        if (open == w) { CloseWindows(); return; }
        open = w; Ui.Clear(window);
        switch (w)
        {
            case Window.Flights when g.Career is not null: Contracts(); break; case Window.Offers: OffersPage(); break; case Window.Airlines: Airlines(); break;
            case Window.Grants: Grants(); break; case Window.Money: MoneyPage(); break; case Window.Airport: AirportPage(); break; case Window.Welcome: Welcome(); break;
            case Window.Flights: Flights(); break; case Window.Review: Results(); break; case Window.Menu: MenuPage(); break; case Window.Help: Help(); break; }
        window.AddChild(Ui.Button("Close", () => CloseWindows()));
        windowBox.Visible = true; windowBox.ResetSize(); Callable.From(() => windowBox.ResetSize()).CallDeferred(); Refresh(true);
    }

    void Again(Window w) { open = Window.None; Toggle(w); }

    void Flights()
    {
        window.AddChild(Ui.Text("Flight plan", 26, Ui.Gold));
        window.AddChild(Ui.Text(g.Sim is null ? "Each plane needs its stand for an hour. Move flights apart to spread the rush, or drop ones you can't handle." : "The plan is fixed while the airport is running.", 15, Ui.Soft));
        var all = Planner.StandardDay(); bool edit = g.Sim is null;
        void Change(int number, Func<FlightPlan, FlightPlan?> f)
        {
            int i = g.Plan.FindIndex(p => p.Number == number);
            if (f(i >= 0 ? g.Plan[i] : all.First(p => p.Number == number)) is not { } n) { if (i >= 0) g.Plan.RemoveAt(i); }
            else if (i >= 0) g.Plan[i] = n; else g.Plan.Add(n);
            g.Recheck(); Again(Window.Flights);
        }
        // Timeline: one row per stand
        var chart = new Control { CustomMinimumSize = new(820, 118) }; window.AddChild(chart);
        float X(double m) => 60 + (float)((m - 300) / (12.75 * 60 - 300)) * 750;
        for (int hr = 5; hr <= 12; hr++) { var t = Ui.Text($"{hr}:00", 12, Ui.Soft); t.Position = new(X(hr * 60) - 14, 0); chart.AddChild(t); chart.AddChild(new ColorRect { Color = new(1, 1, 1, 0.08f), Position = new(X(hr * 60), 16), Size = new(1, 100) }); }
        for (int s = 0; s < 4; s++) { var t = Ui.Text($"Stand {s + 1}", 12, Ui.Soft); t.Position = new(0, 20 + s * 25); chart.AddChild(t); }
        foreach (var f in g.Plan)
        {
            var r = new ColorRect { Color = Models.Airline(f.Airline), Position = new(X(f.Arrives), 18 + f.Stand * 25), Size = new(X(f.Departs) - X(f.Arrives), 21), TooltipText = $"{f.Code} to {f.City}, {f.Seats} seats" };
            var t = Ui.Text(f.Code, 12); t.Position = new(5, 1); r.AddChild(t); chart.AddChild(r);
        }
        foreach (var c in Planner.Clashes(g.Plan).Take(3)) window.AddChild(Ui.Text(c, 15, Ui.Bad));
        var grid = new GridContainer { Columns = 6 }; grid.AddThemeConstantOverride("h_separation", 14); grid.AddThemeConstantOverride("v_separation", 3); window.AddChild(grid);
        foreach (var std in all)
        {
            var f = g.Plan.Find(p => p.Number == std.Number); bool on = f is not null; var show = f ?? std;
            var c = on ? Ui.White : new Color("5c6b76");
            grid.AddChild(Ui.Text(show.Code, 15, on ? Models.Airline(show.Airline).Lightened(0.45f) : c)); grid.AddChild(Ui.Text(show.City, 15, c)); grid.AddChild(Ui.Text($"{show.Type.Name}, {show.Seats} seats", 15, c));
            var time = new HBoxContainer(); grid.AddChild(time);
            if (edit && on) time.AddChild(Ui.Button("−", () => Change(std.Number, p => p with { Departs = Math.Max(6 * 60 + 15, p.Departs - 5) })));
            time.AddChild(Ui.Text($"leaves {Planner.Clock(show.Departs)}", 15, c));
            if (edit && on) time.AddChild(Ui.Button("+", () => Change(std.Number, p => p with { Departs = Math.Min(12 * 60 + 30, p.Departs + 5) })));
            var stand = Ui.Button($"Stand {show.Stand + 1}", () => Change(std.Number, p => p with { Stand = (p.Stand + 1) % 4 })); stand.Disabled = !edit || !on; stand.TooltipText = "Click to change"; grid.AddChild(stand);
            var take = Ui.Button(on ? "Drop" : "Accept", () => Change(std.Number, p => on ? null : p)); take.Disabled = !edit; grid.AddChild(take);
        }
    }

    void Results()
    {
        if (g.Sim is null)
        {
            window.AddChild(Ui.Text("Results", 26, Ui.Gold));
            if (g.Career is not null) { window.AddChild(Ui.Text(g.Career.History.Count == 0 ? "No finished days yet." : string.Join("\n", g.Career.History.TakeLast(8).Reverse().Select(d => $"Day {d.Day}: grade {d.Grade}, {Ui.Money(d.Result)}, {d.OnTime} of {d.Flights} flights on time, {d.Missed} missed a flight")), 16, Ui.Soft)); return; }
            var past = Saves.Results();
            window.AddChild(Ui.Text(past.Count == 0 ? "No finished days yet." : $"Best day {Ui.Money(past.Max())}. Last five: {string.Join(", ", past.TakeLast(5).Select(Ui.Money))}", 16, Ui.Soft));
            return;
        }
        var r = g.Sim.MakeReview(); var res = Saves.Results();
        window.AddChild(Ui.Text(g.Sim.Finished ? $"{(g.Report is { } rep ? $"Day {rep.Result.Day}" : "Morning review")}: grade {r.Grade}" : "So far today", 26, Ui.Gold));
        window.AddChild(Ui.Text($"{r.OnTime} of {r.Flights} flights on time.  {r.Boarded:N0} of {r.Passengers:N0} passengers flew.  {r.Missed} missed a flight.  Average mood {r.MoodAverage:F0} of 100.", 16));
        window.AddChild(Ui.Text($"Result {Ui.Money(r.Result)}", 22, r.Result >= 0 ? Ui.Good : Ui.Bad));
        window.AddChild(Ui.Text($"Passenger fees {Ui.Money(r.Fees)}, landing {Ui.Money(r.Landing)}, fuel {Ui.Money(r.Fuel)}, parking {Ui.Money(r.Parking)}, food {Ui.Money(r.Food)}. \nStaff and vehicles {Ui.Money(r.Wages)}, delays {Ui.Money(r.DelayCosts)}, missed flights {Ui.Money(r.MissedCosts)}, lost bags {Ui.Money(r.BagCosts)}{(r.EmergencyCosts > 0 ? $", emergencies {Ui.Money(r.EmergencyCosts)}" : "")}.", 15, Ui.Soft));
        if (g.Career is null && g.Sim.Finished && res.Count > 1) { float before = res.Take(res.Count - 1).Max(); window.AddChild(Ui.Text(r.Result > before ? $"New best, up {Ui.Money(r.Result - before)}." : $"Your best is {Ui.Money(before)}.", 17, Ui.Gold)); }
        window.AddChild(Ui.Text("What went wrong, most expensive first", 18, Ui.Gold));
        if (r.Lines.Count == 0) window.AddChild(Ui.Text("Nothing worth mentioning.", 15, Ui.Good));
        foreach (var l in r.Lines.Take(g.Career is null ? 8 : 5)) { var line = l; window.AddChild(Ui.LinkText($"{Ui.Money(l.Cost)}   {l.Text}", Ui.White, l.At is null ? null : () => { CloseWindows(); Fly(line.At, line.FlightIndex)?.Invoke(); }, 700)); }
        if (g.Report is { } day) CareerResults(day);
        else if (g.Sim.Finished) window.AddChild(Ui.Button("Change the airport and play the same morning again", g.EndDay));
    }

    void MenuPage()
    {
        window.AddChild(Ui.Text("Menu", 26, Ui.Gold));
        window.AddChild(Ui.Button("Save this airport", () => { g.Save(); g.Say("Saved."); CloseWindows(); }));
        window.AddChild(Ui.Button("Save and go to the title screen", () => { g.Save(); g.Main.ShowMenu(); }));
        window.AddChild(Ui.Button("Go to the title screen without saving", () => g.Main.ShowMenu()));
        window.AddChild(Ui.Button("Quit without saving", () => GetTree().Quit()));
    }

    void Help()
    {
        window.AddChild(Ui.Text("Get every flight out on time", 26, Ui.Gold));
        foreach (var s in new[]
        {
            "A plane leaves when its passengers, its bags and the plane itself are all ready. When one runs late, click it and read why. Each reason is a link to the place.",
            "Departing: curb, check-in, security, toilets or food, gate. Arriving: gate, exit lane, baggage claim, curb.",
            "Plan and build, then press Start the day. You can also build while it runs, but the airfield and the flight plan are fixed until evening.",
            "Afterward, the review ranks what went wrong. Fix one thing, then see if the next day runs better.",
            "Camera: WASD or right-drag to move, wheel to zoom, middle-drag or Q and E to turn and tilt. Zoom right in for eye level.",
            "Keys: Space pause, 1 2 3 4 speed, R turn an object, X remove, V low walls, H hide the panels, Ctrl+Z undo, Esc cancel.",
        }) { var t = Ui.Text(s, 16, Ui.White, true); t.CustomMinimumSize = new(640, 0); window.AddChild(t); }
    }
}
