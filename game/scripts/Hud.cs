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
    Label clock = null!, stats = null!, message = null!, pay = null!, hint = null!;
    PanelContainer hintBox = null!, messageBox = null!, shelf = null!; VBoxContainer bottom = null!;
    ScrollContainer leftScroll = null!, rightScroll = null!;
    Button go = null!, pause = null!, undo = null!, redo = null!;
    readonly List<(Button b, (float speed, bool quietOnly) s)> speeds = [];
    readonly List<(Button b, string name)> categories = [];
    readonly List<(Label l, Func<string> text)> counts = [];
    HFlowContainer items = null!; string category = "";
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
        clock = Ui.Text("", 24, Ui.Head); clock.CustomMinimumSize = new(g.Career is null ? 110 : 160, 0); bar.AddChild(clock);
        go = Ui.Button("Start the day", () => { if (g.Sim is null) g.StartDay(); else g.EndDay(); }); go.Visible = g.Career is null; bar.AddChild(go);
        pause = Ui.Button("Pause", () => g.Paused = !g.Paused, true); pause.TooltipText = "Space"; bar.AddChild(pause);
        foreach (var s in GameScreen.Speeds)
        {
            var b = Ui.Button($"{s.speed}×", () => g.SetSpeed(s.speed), true); b.TooltipText = $"Key {speeds.Count + 1}" + (s.quietOnly ? ". For quiet hours. It slows down by itself when something happens" : ""); b.Slim(); bar.AddChild(b); speeds.Add((b, s));
        }
        bar.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var strip = Panel(Control.LayoutPreset.CenterTop, 0, 62, 0, 0); strip.GrowHorizontal = Control.GrowDirection.Both; stats = Ui.Text("", 16, Ui.White); var line = new HBoxContainer(); line.AddThemeConstantOverride("separation", 10); strip.AddChild(line); pay = Ui.Text("", 16, Ui.Good); line.AddChild(pay); line.AddChild(stats);
        view = new OptionButton { FocusMode = Control.FocusModeEnum.None, TooltipText = "Colored views of the terminal" };
        foreach (var (name, tip) in new[] { ("Normal view", ""), ("Secure areas", "Blue is public, green is past security, red is a gap between them"), ("Crowding", "Crowds and noise lower mood, and walls stop them"), ("Cleanliness", "Brown is dirty"), ("Sign cover", "Green: people can see a sign. Orange: they walk slower") })
        { view.AddItem(name); view.SetItemTooltip(view.ItemCount - 1, tip); }
        view.ItemSelected += n => g.World.Mode = (Overlay)(int)n; bar.AddChild(view);
        bar.AddChild(Ui.Button("Flights", () => Toggle(Window.Flights)).Slim());
        if (g.Career is not null) { bar.AddChild(Ui.Button("Offers", () => Toggle(Window.Offers)).Slim()); bar.AddChild(Ui.Button("Grants", () => Toggle(Window.Grants)).Slim()); bar.AddChild(Ui.Button("Money", () => Toggle(Window.Money)).Slim()); bar.AddChild(Ui.Button("Airport", () => Toggle(Window.Airport)).Slim()); }
         bar.AddChild(Ui.Button("Results", () => Toggle(Window.Review)).Slim()); bar.AddChild(Ui.Button("Help", () => Toggle(Window.Help)).Slim()); bar.AddChild(Ui.Button("Menu", ToggleMenu).Slim());

        // Build bar: categories below, what is in the open one above
        bottom = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; bottom.AddThemeConstantOverride("separation", 8); root.AddChild(bottom); bottom.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom); bottom.OffsetTop = bottom.OffsetBottom = -12; bottom.GrowHorizontal = Control.GrowDirection.Both; bottom.GrowVertical = Control.GrowDirection.Begin;
        shelf = Ui.Glass(new PanelContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }); bottom.AddChild(shelf); items = new HFlowContainer { CustomMinimumSize = new(1040, 0), Alignment = FlowContainer.AlignmentMode.Center }; items.AddThemeConstantOverride("h_separation", 6); items.AddThemeConstantOverride("v_separation", 6); shelf.AddChild(items);
        var dock = Ui.Glass(new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }); bottom.AddChild(dock); var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 5); dock.AddChild(row);
        var sizes = new SizeTags(g.Hand, () => g.Camera.Cam); sizes.SetAnchorsPreset(Control.LayoutPreset.FullRect); root.AddChild(sizes); root.MoveChild(sizes, 0);
        static SoftButton Dock(string s, Action go) { var b = Ui.Button(s, go, true); b.Rest = new(1, 1, 1, 0); b.CustomMinimumSize = new(0, 38); return b; }
        void Always(string name, string tip, Tool t) { var b = Dock(name, () => g.PickTool(t)); b.TooltipText = tip; row.AddChild(b); tools.Add((b, t, default)); }
        Always("Select", "Click a plane, vehicle, person or object to see what it is doing", Tool.Select);
        Always("Move", "Pick up something you have built and put it elsewhere, for free. Key M", Tool.Move);
        Always("Remove", "Click or drag. Key X. You get the full price back", Tool.Bulldoze);
        row.AddChild(new VSeparator());
        foreach (string name in new[] { "Building", "Passengers", "Gates and bags", "Airfield", "Vehicles", "Staff", "Ready-made" })
        { string n = name; var b = Dock(n, () => OpenCategory(category == n ? "" : n)); row.AddChild(b); categories.Add((b, n)); }
        row.AddChild(new VSeparator());
        undo = Ui.Button("Undo", g.Undo); undo.TooltipText = "Ctrl+Z"; redo = Ui.Button("Redo", g.Redo); redo.TooltipText = "Ctrl+Y"; row.AddChild(undo); row.AddChild(redo);
        always = tools.Count; OpenCategory("Building");

        leftBox = Panel(Control.LayoutPreset.TopLeft, 8, 66, 0, 0); leftScroll = Side(leftBox, left = new VBoxContainer { CustomMinimumSize = new(290, 0) });
        rightBox = Panel(Control.LayoutPreset.TopRight, 0, 66, -8, 0); rightBox.GrowHorizontal = Control.GrowDirection.Begin; rightScroll = Side(rightBox, right = new VBoxContainer { CustomMinimumSize = new(370, 0) });
        hintBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false }; hint = Ui.Text("", 16); hintBox.AddChild(hint); root.AddChild(hintBox);
        windowBox = Panel(Control.LayoutPreset.Center, 0, 0, 0, 0); windowBox.GrowHorizontal = Control.GrowDirection.Both; windowBox.GrowVertical = Control.GrowDirection.Both; window = new VBoxContainer { CustomMinimumSize = new(640, 0) }; window.AddThemeConstantOverride("separation", 7); windowBox.AddChild(window); windowBox.Visible = false;
        message = Ui.Text("", 16); messageBox = Panel(Control.LayoutPreset.CenterTop, 0, 112, 0, 0); messageBox.GrowHorizontal = Control.GrowDirection.Both; messageBox.MouseFilter = Control.MouseFilterEnum.Ignore; messageBox.AddChild(message); messageBox.Visible = false;
        if (Main.Args.Count == 0 && g.Career is null && !Saves.Exists) Toggle(Window.Help);
    }

    int always;
    static ScrollContainer Side(PanelContainer box, VBoxContainer inside)
    {
        var s = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; box.AddChild(s); s.AddChild(inside); return s;
    }
    /// <summary>A side panel is as tall as what's in it, but never reaches the build menu. Longer lists scroll.</summary>
    void Fit(PanelContainer box, ScrollContainer scroll, VBoxContainer inside)
    {
        float room = root.Size.Y - 66 - bottom.Size.Y - 42, want = inside.GetCombinedMinimumSize().Y, h = MathF.Max(40, MathF.Min(room, want));
        float w = inside.CustomMinimumSize.X + (want > room ? 12 : 0);
        if (scroll.CustomMinimumSize != new Vector2(w, h)) { scroll.CustomMinimumSize = new(w, h); box.ResetSize(); }
    }

    // ---- The build menu ----

    public void OpenCategory(string name)
    {
        category = name; Ui.Reveal(shelf, name.Length > 0, new(0, 26), 0.24f); tools.RemoveRange(always, tools.Count - always); counts.Clear();
        if (name.Length == 0) return; Ui.Clear(items); Callable.From(() => { items.CustomMinimumSize = new(MathF.Min(1040, items.GetChildren().OfType<Control>().Sum(c => c.GetCombinedMinimumSize().X + 6)), 0); shelf.ResetSize(); bottom.ResetSize(); }).CallDeferred();
        void Pick(string label, string price, string tip, Tool t, Kind k = default) { var b = Ui.Button($"{label}  {price}", () => g.PickTool(t, k), true); b.TooltipText = tip; items.AddChild(b); tools.Add((b, t, k)); b.CustomMinimumSize = new(0, 36); b.Lift = 2; b.Appear(0.02f * items.GetChildCount()); }
        void Things(params Kind[] kinds)
        {
            foreach (var k in kinds) { var d = new PlacedObject { Kind = k }.Def; Pick(d.Name, $"${d.Cost:N0}", d.Help + (d.WagePerHour > 0 ? $"\nStaff cost ${d.WagePerHour:N0} an hour." : "") + "\nR turns it", Tool.Object, k); }
        }
        // Things that are counted rather than placed: how many there are, one fewer, one more.
        void Count(string thing, string tip, int cost, Func<Layout, int> get, Func<Layout, string?> more, Func<Layout, string?> fewer)
        {
            var h = new HBoxContainer { TooltipText = tip, MouseFilter = Control.MouseFilterEnum.Pass }; items.AddChild(h);
            var l = Ui.Text("", 15); h.AddChild(l); counts.Add((l, () => $"  {char.ToUpper(thing[0])}{thing[1..]}s: {get(g.Layout)}"));
            var minus = Ui.Button("−", () => g.Edit(fewer)); minus.TooltipText = $"Sell one for ${cost:N0}, the full price"; h.AddChild(minus);
            var plus = Ui.Button($"+ {thing}", () => g.Edit(more)); plus.TooltipText = tip; h.AddChild(plus); h.AddChild(Ui.Text($"${cost:N0}", 15, Ui.Good));
        }
        var career = g.Career;
        switch (name)
        {
            case "Building":
                Pick("Room", "$4 floor, $20 wall", "Drag out floor with walls round it. Prices are for each tile", Tool.Room); Pick("Floor", "$4", "For each tile", Tool.Floor); Pick("Wall", "$20", "For each tile", Tool.Wall);
                Pick("Door", "$120", "Click a wall", Tool.Door); Pick("Path", "$2", "Outdoor paving, from a door to the curb. For each tile", Tool.Path); break;
            case "Passengers": Things(Kind.CheckIn, Kind.Security, Kind.ExitLane, Kind.Seats, Kind.Toilet, Kind.Food, Kind.Sign); break;
            case "Gates and bags":
                Things(Kind.Gate, Kind.SortRoom, Kind.Claim);
                Pick("Belt", "$60", "Drag the way bags should move, from behind check-in to a sorting room. For each tile. Belts pass through walls, but people can't cross them", Tool.Belt); break;
            case "Airfield":
                Count("stand", "A parking place for one plane. Each needs its own gate in the building", Catalog.StandCost, l => l.Stands, l => { if (l.Stands >= Layout.StandCount) return "There is no room for more stands yet."; l.Stands++; return null; },
                    l =>
                    {
                        if (career is null) return "Practice mornings always have four stands."; if (l.Stands <= 1) return "Keep at least one.";
                        int s = l.Stands - 1; if (career.Contracts.Exists(c => c.Stand == s)) return $"Stand {s + 1} still has flights.";
                        foreach (var o in l.Objects.Where(o => o.Kind == Kind.Gate && o.Stand == s).ToList()) l.Remove(o); l.Stands--; return null;
                    });
                if (career is not null) Count("runway extension", "Airliners need the longer runway. The work waits for a moment when no plane is moving", Catalog.LongRunwayCost, l => l.LongRunway ? 1 : 0,
                    l => { if (l.LongRunway) return "The runway is as long as it can be."; if (l.CantExtendRunway() is { } no) return no; l.LongRunway = true; return null; },
                    l => { if (!l.LongRunway) return "It is already short."; if (career.Stage > 1 || career.Contracts.Exists(c => c.Terms.Type.LongRunway)) return "Airliners need the longer runway."; l.LongRunway = false; return null; });
                Pick("Fire station", $"${Catalog.FireStationCost + Catalog.FireTruckCost:N0} with a truck", $"Airliners may not land without one. Trucks must reach the middle of the runway within {Tuning.FireResponseMinutes:F0} minutes. Placing it again moves it for free", Tool.FireStation);
                Count("car park row", $"{Tuning.CarParkSpaces} spaces. About one passenger in three drives here and pays ${Tuning.ParkingFee:N0}", Catalog.CarParkCost, l => l.CarParks, l => { if (l.CarParks >= 4) return "The car park is full size."; l.CarParks++; return null; }, l => { if (l.CarParks <= 0) return "There are none."; l.CarParks--; return null; });
                break;
            case "Vehicles":
                void Fleet(string thing, string tip, VehicleKind k, Func<Layout, int> get, Action<Layout, int> set) => Count(thing, tip + $". Drivers cost ${Tuning.VehicleCostPerHour:N0} an hour", Catalog.VehicleCost(k), get,
                    l => { if (get(l) >= 6) return "The depot only holds six of each."; set(l, get(l) + 1); return null; },
                    l =>
                    {
                        if (get(l) == 0) return "There are none to sell.";
                        if (get(l) == 1 && (career is null || k == VehicleKind.FuelTruck || g.Plan.Any(f => !f.Private))) return k == VehicleKind.FuelTruck ? "Every plane needs fuel, so keep at least one." : "Airliners need at least one.";
                        set(l, get(l) - 1); return null;
                    });
                Fleet("fuel truck", "Fills every plane. Sent out automatically", VehicleKind.FuelTruck, l => l.FuelTrucks, (l, n) => l.FuelTrucks = n);
                Fleet("bag cart", "Carries airline bags between planes and the terminal", VehicleKind.BagCart, l => l.BagCarts, (l, n) => l.BagCarts = n);
                Fleet("tug", "Pushes airliners back from their stand", VehicleKind.Tug, l => l.Tugs, (l, n) => l.Tugs = n);
                Count("fire truck", "Large jets need two ready, so a third keeps them flying during a fire", Catalog.FireTruckCost, l => l.FireStation is null ? 0 : l.FireTrucks,
                    l => { if (l.FireStation is null) return "Build a fire station first, under Airfield."; if (l.FireTrucks >= 6) return "The station holds six."; l.FireTrucks++; return null; },
                    l => { int left = l.FireTrucks - 1; if (l.FireStation is null || left < 1) return "Keep at least one."; if (career?.Contracts.Exists(c => c.Terms.Type.FireRating > left) == true) return "Planes under contract need that many trucks."; l.FireTrucks--; return null; });
                break;
            case "Staff":
                Pick("Cleaner", $"${Catalog.CleanerCost:N0}", $"Drag out an area for a cleaner to look after. Click an area to add another. ${Tuning.CleanerWagePerHour:N0} an hour each", Tool.Cleaners);
                items.AddChild(Ui.Text("  Desks, lanes and shops come with their own staff. Click one to close it, or to add sorters to a sorting room.", 15, Ui.Soft)); break;
            case "Ready-made":
                void Ready(string label, string tip, Func<Layout> plan)
                {
                    var b = Ui.Button(label, () => g.Edit(x => { Presets.UseBuilding(x, plan()); return null; })); b.TooltipText = tip; items.AddChild(b);
                    var l = Ui.Text("", 15, Ui.Good); items.AddChild(l); Layout? seen = null; string text = "";
                    counts.Add((l, () => { if (seen != g.Layout) { seen = g.Layout; var n = seen.Copy(); Presets.UseBuilding(n, plan()); int cost = n.TotalCost() - seen.TotalCost(); text = cost < 0 ? $"returns {Ui.Money(-cost)}" : Ui.Money(cost); } return text; }));
                }
                Ready("Small airline terminal", "One belt, one security lane, and a gate at each of your stands", () => Presets.SmallTerminal(g.Layout.Stands));
                if (g.Layout.Stands == Layout.StandCount) Ready("Large terminal", "Eight desks, five security lanes and four gates", Presets.Thoughtful);
                if (career is { Stage: 1 }) Ready("Pilots' office", "The small office you started with", Presets.Office);
                items.AddChild(Ui.Text("  These replace your whole building. What you have now is sold for its full price. The airfield stays.", 15, Ui.Soft)); break;
        }
    }

    PanelContainer Panel(Control.LayoutPreset p, float l, float t, float r, float b)
    {
        var c = Ui.Glass(new PanelContainer()); root.AddChild(c); c.SetAnchorsPreset(p);
        c.OffsetLeft = l; c.OffsetTop = t; c.OffsetRight = r; c.OffsetBottom = b;
        return c;
    }

    public override void _Process(double delta)
    {
        if (g is null) return;
        var sim = g.Sim;
        clock.Text = sim is null ? "Planning" : (g.Career is { } day ? $"Day {day.Day}   " : "") + Planner.Clock(sim.Minute);
        go.Text = sim is null ? "Start the day" : sim.Finished ? "Plan again" : "Stop and replan";
        pause.Disabled = sim is null; pause.SetPressedNoSignal(g.Paused);
        foreach (var (b, s) in speeds) { b.Disabled = !g.CanUse(s); b.SetPressedNoSignal(!g.Paused && g.Speed == s.speed); }
        foreach (var (b, n) in categories) b.SetPressedNoSignal(category == n);
        foreach (var (l, text) in counts) if (text() is var now && l.Text != now) l.Text = now;
        foreach (var (b, t, k) in tools) b.SetPressedNoSignal(g.Tool == t && (t != Tool.Object || g.Kind == k));
        if (view.Selected != (int)g.World.Mode) view.Selected = (int)g.World.Mode;
        undo.Disabled = !g.CanUndo; redo.Disabled = !g.CanRedo;
        string say = Time.GetTicksMsec() / 1000.0 < g.MessageUntil ? g.Message : g.Work.WaitingForRunway ? "Building waits until no plane is moving" : g.Work.Any ? "Planned. It gets built when you unpause" : ""; if (say.Length > 0 && message.Text != say) { message.Text = say; messageBox.ResetSize(); } Ui.Reveal(messageBox, say.Length > 0, new(0, -14));
        pay.Text = Time.GetTicksMsec() / 1000.0 < g.PayUntil ? g.Pay : "";
        hintBox.Visible = g.Hint.Length > 0 && open == Window.None;
        if (hintBox.Visible)
        {
            if (hint.Text != g.Hint) { hint.Text = g.Hint; hintBox.ResetSize(); }
            hint.LabelSettings.FontColor = g.HintSoft ? Ui.White : g.HintBad ? Ui.Bad : Ui.Good;
            var at = root.GetLocalMousePosition() + new Vector2(22, 18); hintBox.Position = new(MathF.Min(at.X, root.Size.X - hintBox.Size.X - 8), at.Y);
        }
        Fit(leftBox, leftScroll, left); Fit(rightBox, rightScroll, right);
        string money = g.Career is { Rules.FreeMoney: true } ? "Unlimited money" : g.Career is not null ? Ui.Money(g.Budget) : $"{Ui.Money(g.Budget)} " + (sim is null ? "left to build" : "left");
        if (g.Career is { } cr) money = $"{cr.Code}   ·   {money}" + (sim is null ? $"   ·   reputation {cr.Reputation:F0}" : "");
        stats.Text = sim is null ? $"{money}   ·   {g.Plan.Count} flights planned"
            : $"{money}   ·   {sim.PeopleInside:N0} people   ·   {sim.Flights.Count(f => f.PushedAt >= 0)} of {sim.Flights.Count(f => !f.Dropped)} departed, {sim.Flights.Count(f => f.OnTime)} on time   ·   {sim.TotalMissed} missed";
        if (open is Window.Flights or Window.Offers && sim is not null) nowLine?.Invoke(sim.Minute);
        timer -= delta;
        if (timer <= 0) { timer = 0.4; Refresh(false); }
    }

    /// <summary>Rebuilds the side panels when what they say has changed.</summary>
    public void Refresh(bool force)
    {
        if (left is null) return;
        var l = LeftRows(); string key = string.Join('|', l.Select(r => r.text + r.c));
        if (force || key != leftKey) { leftKey = key; Fill(left, l, 290); }
        leftBox.Visible = open == Window.None;
        var r = RightRows(out var extra); key = string.Join('|', r.Select(x => x.text + x.progress)) + g.SelectedFlight + g.SelectedObject + g.SelectedPerson;
        if (force || key != rightKey)
        {
            rightKey = key; Fill(right, r, 370); extra?.Invoke(right);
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
        if (flight >= 0) { g.SelectedFlight = flight; g.SelectedObject = 0; g.SelectedPerson = -1; } else if (obj != 0) { g.SelectedObject = obj; g.SelectedFlight = g.SelectedPerson = -1; }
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
        if (g.Work.Any)
        {   // what the plan would leave broken, before it is built
            var bad = g.Issues.Where(i => i.Blocks && !sim.Broken.Exists(b => b.Text == i.Text)).ToList();
            if (bad.Count > 0) rows.Add(new("Once your plan is built", Ui.Head, null, 18));
            foreach (var i in bad.Take(5)) rows.Add(new(i.Text, Ui.White, Fly(i.At)));
        }
        rows.Add(new("Flights", Ui.Head, null, 18));
        var today = sim.Flights.Where(f => !f.Dropped && (f.Phase != FlightPhase.Gone || f.TookOffAt > sim.Time - 60)).OrderBy(f => f.Phase == FlightPhase.Expected ? f.Plan.Arrives : 0).ThenBy(f => f.Plan.Departs).ToList();
        if (today.Count == 0) rows.Add(new(g.Career is null ? "All gone." : g.Career.Contracts.Count == 0 ? "None yet. Look in Offers." : "No more today.", Ui.Soft));
        foreach (var f in today)
        {
            double late = sim.Minute - f.Plan.Departs;
            bool bad = f.PushedAt < 0 ? late > 1 : !f.OnTime;
            string times = f.Phase == FlightPhase.Expected ? $"lands {Planner.Clock(f.Plan.Arrives)}, leaves {Planner.Clock(f.Plan.Departs)}" : f.PushedAt < 0 ? $"leaves {Planner.Clock(f.Plan.Departs)}" : "gone";
            string state = f.PushedAt < 0 && late > 1 && f.Blocker is { } b ? $"{Math.Round(late)} min late: {Simulation.CauseName(b)}" : sim.Status(f);
            rows.Add(new($"{f.Plan.Code}  stand {f.Plan.Stand + 1}  " + (f.Phase == FlightPhase.Expected ? $"\n{times}" : $"{times}\n{state}"), bad ? Ui.Bad : f.Phase == FlightPhase.Expected ? Ui.Soft : Ui.White, Fly(Airfield.Stand(f.Plan.Stand), f.Index)));
        }
        return rows;
    }

    List<Row> RightRows(out Action<VBoxContainer>? extra)
    {
        var rows = new List<Row>(); extra = null;
        if (g.Sim is { } sim && g.SelectedFlight >= 0)
        {
            var f = sim.Flights[g.SelectedFlight];
            rows.Add(new($"{f.Plan.Code} to {f.Plan.City}", Ui.Head, null, 20));
            rows.Add(new($"{f.Plan.Owner.Name}, {f.Plan.Type.Name}, {f.Plan.Seats} seats. {sim.Status(f)}.", Ui.Soft));
            foreach (var (name, p, detail) in sim.Checklist(f)) rows.Add(new($"{name}: {detail}", p >= 1 ? Ui.Good : Ui.White, null, 15, Mathf.Clamp(p, 0, 1)));
            bool late = f.PushedAt < 0 ? sim.Minute > f.Plan.Departs : !f.OnTime;
            rows.Add(new(late ? "Why is it late?" : "How is it going?", Ui.Head, null, 18));
            int n = 0;
            foreach (var link in sim.Why(f)) rows.Add(new((n++ == 0 || !late ? "" : "because: ") + link.Text, n == 1 ? Ui.White : Ui.Soft, Fly(link.At, link.FlightIndex == f.Index ? -1 : link.FlightIndex, link.ObjectId)));
            if (f.PushedAt < 0 && f.Expected > 0)
            {
                rows.Add(new("Where its passengers are", Ui.Head, null, 18));
                foreach (var (label, count, at, id) in sim.Whereabouts(f).Take(6)) rows.Add(new($"{count} {label}", Ui.Soft, Fly(at)));
            }
            return rows;
        }
        if (g.Sim is { } crowd && g.SelectedPerson >= 0 && crowd.Crowd.Mode[g.SelectedPerson] != Move.None)
        {
            var (who, about, flight) = crowd.DescribePerson(g.SelectedPerson);
            rows.Add(new(who, Ui.Head, null, 20));
            foreach (string t in about) rows.Add(new(t, Ui.White));
            if (flight >= 0) rows.Add(new($"See {crowd.Flights[flight].Plan.Code}", Ui.Soft, Fly(null, flight)));
            return rows;
        }
        if (g.SelectedObject != 0 && g.Layout.Find(g.SelectedObject) is { } o)
        {
            rows.Add(new(o.Def.Name, Ui.Head, null, 20));
            rows.Add(new(o.Def.Help, Ui.Soft));
            if (g.Sim is { } s && s.Layout.Find(o.Id) is { } live) foreach (var t in s.Describe(live)) rows.Add(new(t, Ui.White));
            if (o.Def.WagePerHour > 0) rows.Add(new($"${o.Def.WagePerHour * (o.Kind == Kind.SortRoom ? o.Workers : 1):N0} an hour" + (o.Open ? "" : ", closed"), Ui.Soft));
            int id = o.Id;
            extra = box =>
            {
                var h = new HFlowContainer(); box.AddChild(h);
                void Set(string name, Action<PlacedObject> change) => h.AddChild(Ui.Button(name, () => g.Edit(l => { change(l.Find(id)!); return null; }, false)));
                if (o.Def.WagePerHour > 0) Set(o.Open ? "Close it" : "Open it", x => x.Open = !x.Open);
                if (o.Kind == Kind.SortRoom) { if (o.Workers < 4) Set("Add a sorter", x => x.Workers++); if (o.Workers > 1) Set("Remove a sorter", x => x.Workers--); }
                if (o.Kind == Kind.Gate) for (int k = 0; k < g.Layout.Stands; k++) { int st = k; var b = Ui.Button($"Stand {k + 1}", () => g.Edit(l => { var me = l.Find(id)!; var other = l.Objects.Find(q => q.Kind == Kind.Gate && q.Stand == st); if (other is not null) other.Stand = me.Stand; me.Stand = st; return null; }, false)); b.Disabled = o.Stand == k; h.AddChild(b); }
                h.AddChild(Ui.Button("Move", () => g.PickUp(id))); h.AddChild(Ui.Button("Remove", () => g.Edit(l => { l.Remove(l.Find(id)!); return null; })));
            };
            return rows;
        }
        if (g.Career is { Mode: GameMode.Campaign } c)
        {
            rows.Add(new("Objectives", Ui.Head, null, 18));
            foreach (var gr in Grant.All.Where(x => c.ActiveGrants.Contains(x.Id)))
            {
                float p = c.Progress(gr);
                rows.Add(new(gr.Name + (gr.Target > 1 ? $"  {MathF.Min(p, gr.Target):F0} of {gr.Target:F0}" : ""), Ui.White, null, 15, Mathf.Clamp(p / gr.Target, 0, 1)));
                rows.Add(new($"{gr.Text} Pays ${gr.Reward:N0}.", Ui.Soft));
            }
            if (c.ActiveGrants.Count == 0 && c.OpenGrants.Any()) rows.Add(new("No grants taken. Each one is a goal that pays.", Ui.Soft, () => ShowPanel("grants")));
            var need = c.NextStage();
            if (need.Count > 0) rows.Add(new($"To become a regional airport: {need.Count(x => x.Done)} of {need.Count} done", Ui.White, () => ShowPanel("airport")));
            foreach (var x in need.Where(x => !x.Done).Take(3)) rows.Add(new("•  " + x.Text, Ui.Soft));
        }
        return rows;
    }

    // ---- Windows ----

    public bool CloseWindows() { bool was = open != Window.None; open = Window.None; nowLine = null; if (windowBox is not null) Ui.Reveal(windowBox, false, new(0, 10), 0.2f, 0, 0.98f); if (was) Refresh(true); return was; }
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
        Ui.Reveal(windowBox, true, new(0, 14), 0.22f, 0, 0.97f); windowBox.ResetSize(); Callable.From(() => windowBox.ResetSize()).CallDeferred(); Refresh(true);
    }

    void Again(Window w) { open = Window.None; Toggle(w); }

    void Flights()
    {
        window.AddChild(Ui.Text("Flight plan", 26, Ui.Head));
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
        if (g.Career is not null) { Report(); return; }
        if (g.Sim is null)
        {
            window.AddChild(Ui.Text("Results", 26, Ui.Head));
            var past = Saves.Results();
            window.AddChild(Ui.Text(past.Count == 0 ? "No finished days yet." : $"Best day {Ui.Money(past.Max())}. Last five: {string.Join(", ", past.TakeLast(5).Select(Ui.Money))}", 16, Ui.Soft));
            return;
        }
        var r = g.Sim.MakeReview(); var res = Saves.Results();
        window.AddChild(Ui.Text(g.Sim.Finished ? $"Morning review: grade {r.Grade}" : "So far today", 26, Ui.Head));
        window.AddChild(Ui.Text($"{r.OnTime} of {r.Flights} flights on time.  {r.Boarded:N0} of {r.Passengers:N0} passengers flew.  {r.Missed} missed a flight.  Average mood {r.MoodAverage:F0} of 100.", 16));
        window.AddChild(Ui.Text($"Result {Ui.Money(r.Result)}", 22, r.Result >= 0 ? Ui.Good : Ui.Bad));
        window.AddChild(Ui.Text(MoneyLine(r), 15, Ui.Soft));
        if (g.Sim.Finished && res.Count > 1) { float before = res.Take(res.Count - 1).Max(); window.AddChild(Ui.Text(r.Result > before ? $"New best, up {Ui.Money(r.Result - before)}." : $"Your best is {Ui.Money(before)}.", 17, Ui.Head)); }
        window.AddChild(Ui.Text("What went wrong, most expensive first", 18, Ui.Head));
        if (r.Lines.Count == 0) window.AddChild(Ui.Text("Nothing worth mentioning.", 15, Ui.Good));
        foreach (var l in r.Lines.Take(8)) { var line = l; window.AddChild(Ui.LinkText($"{Ui.Money(l.Cost)}   {l.Text}", Ui.White, l.At is null ? null : () => { CloseWindows(); Fly(line.At, line.FlightIndex)?.Invoke(); }, 700)); }
        if (g.Sim.Finished) window.AddChild(Ui.Button("Change the airport and play the same morning again", g.EndDay));
    }

    static string MoneyLine(Review r) => $"Passenger fees {Ui.Money(r.Fees)}, landing {Ui.Money(r.Landing)}, fuel {Ui.Money(r.Fuel)}, parking {Ui.Money(r.Parking)}, food {Ui.Money(r.Food)}. \nStaff and vehicles {Ui.Money(r.Wages)}, delays {Ui.Money(r.DelayCosts)}, missed flights {Ui.Money(r.MissedCosts)}, lost bags {Ui.Money(r.BagCosts)}{(r.EmergencyCosts > 0 ? $", emergencies {Ui.Money(r.EmergencyCosts)}" : "")}.";

    void MenuPage()
    {
        window.AddChild(Ui.Text("Menu", 26, Ui.Head)); window.AddChild(Volumes.Sliders(Channel.Everything, Channel.Buttons));
        window.AddChild(Ui.Button("Save this airport", () => { g.Save(); g.Say("Saved."); CloseWindows(); }));
        window.AddChild(Ui.Button("Save and go to the title screen", () => { g.Save(); g.Main.ShowMenu(); }));
        window.AddChild(Ui.Button("Go to the title screen without saving", () => g.Main.ShowMenu()));
        window.AddChild(Ui.Button("Quit without saving", () => GetTree().Quit()));
    }

    void Help()
    {
        window.AddChild(Ui.Text("Get every flight out on time", 26, Ui.Head));
        foreach (var s in new[]
        {
            "A plane leaves when its passengers, its bags and the plane itself are all ready. When one runs late, click it and read why. Each reason is a link to the place.",
            "Departing: curb, check-in, security, toilets or food, gate. Arriving: gate, exit lane, baggage claim, curb.",
            g.Career is null ? "Plan and build, then press Start the day. You can also build while it runs." : "The clock never stops by itself. Pause to plan: what you order shows in blue and is built once the clock runs again. Every flight pays as it leaves, and the day is added up at midnight.",
            "Results ranks what went wrong. Fix one thing, then see if the next day runs better.",
            "Camera: WASD or right-drag to move, wheel to zoom, middle-drag or Q and E to turn and tilt. Zoom right in for eye level.",
            "Keys: Space pause, 1 to 6 speed, R turn an object, M move, X remove, V low walls, H hide the panels, Ctrl+Z undo, Esc cancel.",
        }) { var t = Ui.Text(s, 16, Ui.White, true); t.CustomMinimumSize = new(640, 0); window.AddChild(t); }
    }
}
