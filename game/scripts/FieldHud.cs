using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

public enum FieldWindow { None, Welcome, Help, Menu, Schedule, Pilots, Builders, Office, Money, Runway, Next }

/// <summary>All panels of the recreational airfield. Panels are built once and only their texts change, so a button never moves under the mouse.</summary>
public partial class FieldHud : CanvasLayer
{
    readonly FieldScreen g; Aerodrome A => g.A;
    Control root = null!; Label clock = null!, money = null!, good = null!, message = null!, hint = null!, hintMore = null!, hintKeys = null!, about = null!; readonly Dictionary<FieldWindow, Button> doors = []; TodayStrip today = null!; Control tags = null!;
    Button pause = null!; VBoxContainer bottom = null!; PanelContainer hintBox = null!, shelf = null!, messageBox = null!, leftBox = null!, rightBox = null!, windowBox = null!;
    ScrollContainer leftScroll = null!, rightScroll = null!; VBoxContainer left = null!, right = null!, window = null!; HBoxContainer items = null!;
    readonly List<(Button b, (float speed, bool quietOnly) s)> speeds = []; readonly List<(Button b, string n)> categories = []; readonly List<(Button b, FieldTool t, ThingKind k)> tools = [];
    string category = "", leftKey = "", rightKey = "", windowKey = ""; double timer; FieldWindow open; int always, runway;
    /// <summary>Texts that change while a panel stays as it is.</summary>
    readonly List<Action> leftLive = [], rightLive = [], windowLive = [];

    public FieldHud() : this(null!) { }
    public FieldHud(FieldScreen screen) => g = screen;

    PanelContainer Panel(Control.LayoutPreset p, float l, float t, float r, float b) { var c = Ui.Glass(new PanelContainer()); root.AddChild(c); c.SetAnchorsPreset(p); c.OffsetLeft = l; c.OffsetTop = t; c.OffsetRight = r; c.OffsetBottom = b; return c; }

    public override void _Ready()
    {
        root = new Control { Theme = Ui.Theme, MouseFilter = Control.MouseFilterEnum.Ignore }; root.SetAnchorsPreset(Control.LayoutPreset.FullRect); AddChild(root);
        var top = Panel(Control.LayoutPreset.TopWide, 10, 10, -10, 0); var bar = new HBoxContainer(); bar.AddThemeConstantOverride("separation", 6); top.AddChild(bar);
        clock = Ui.Text("", 22, Ui.Head); clock.CustomMinimumSize = new(272, 0); bar.AddChild(clock);
        pause = Ui.Button("Pause", () => g.Paused = !g.Paused, true); pause.TooltipText = "Space"; bar.AddChild(pause);
        foreach (var s in GameScreen.Speeds) { var b = Ui.Button($"{s.speed}×", () => g.SetSpeed(s.speed), true); b.TooltipText = $"Key {speeds.Count + 1}" + (s.quietOnly ? ". For quiet hours. It slows down by itself when something happens" : ""); b.Slim(); bar.AddChild(b); speeds.Add((b, s)); }
        bar.AddChild(new VSeparator()); money = Ui.Text("", 20, Ui.Good); bar.AddChild(money); good = Ui.Text("", 16, Ui.White); good.TooltipText = "How pilots rate your airfield. It brings visitors and people who want to lease."; good.MouseFilter = Control.MouseFilterEnum.Pass; bar.AddChild(good);
        bar.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        foreach (var w in new[] { FieldWindow.Schedule, FieldWindow.Pilots, FieldWindow.Builders, FieldWindow.Office, FieldWindow.Money, FieldWindow.Help, FieldWindow.Menu }) { var b = WithIcon(Ui.Button(w.ToString(), () => { if (open == w) Close(); else Open(w); }, true), w.ToString().ToLowerInvariant()); b.Slim(); bar.AddChild(b); doors[w] = b; }

        // Build menu: a shelf of cards that slides up over a dock of buttons
        bottom = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; bottom.AddThemeConstantOverride("separation", 8); root.AddChild(bottom); bottom.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom); bottom.OffsetTop = bottom.OffsetBottom = -12; bottom.GrowHorizontal = Control.GrowDirection.Both; bottom.GrowVertical = Control.GrowDirection.Begin;
        shelf = Ui.Glass(new PanelContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }); bottom.AddChild(shelf); items = new HBoxContainer(); items.AddThemeConstantOverride("separation", 8); shelf.AddChild(items);
        var dock = Ui.Glass(new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }); bottom.AddChild(dock); var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 6); dock.AddChild(row);
        void Always(string name, string tip, FieldTool t) { var b = WithIcon(Ui.Button(name, () => { g.Pick(t); if (category.Length > 0) OpenCategory(""); }, true), name.ToLowerInvariant()); Tall(b); b.TooltipText = tip; row.AddChild(b); tools.Add((b, t, default)); }
        Always("Select", "Click a plane, building, truck or runway", FieldTool.Select); Always("Move", "Pick up a building and have it moved. Free, but it takes builders half the time. Key M", FieldTool.Move); Always("Remove", "Click a building, or drag over taxiways and roads. Also calls off work. Key X", FieldTool.Remove);
        row.AddChild(new VSeparator());
        foreach (string name in Categories) { string n = name; var b = WithIcon(Ui.Button(n, () => { if (category == n) { OpenCategory(""); g.Pick(FieldTool.Select); } else OpenCategory(n); }, true), n.Split(' ')[0].ToLowerInvariant()); Tall(b); b.TooltipText = "Key B goes through these. A right click puts a tool away"; row.AddChild(b); categories.Add((b, n)); }
        row.AddChild(new VSeparator()); var back = WithIcon(Ui.Button("Undo", g.CallOffLast), "undo"); Tall(back); back.TooltipText = "Calls off the last order that hasn't been started. Ctrl+Z"; row.AddChild(back);
        always = tools.Count; OpenCategory("");

        leftBox = Panel(Control.LayoutPreset.TopLeft, 10, 72, 0, 0); leftScroll = Side(leftBox, left = Column(300)); rightBox = Panel(Control.LayoutPreset.TopRight, 0, 72, -10, 0); rightBox.GrowHorizontal = Control.GrowDirection.Begin; rightScroll = Side(rightBox, right = Column(350));
        hintBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false }; var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; lines.AddThemeConstantOverride("separation", 1); hintBox.AddChild(lines); hint = Ui.Text("", 18); hintMore = Ui.Text("", 14); hintKeys = Ui.Text("", 13, Ui.Soft); foreach (var l in new[] { hint, hintMore, hintKeys }) lines.AddChild(l); 
        var sizes = new SizeTags(g.View.Plan.Hand, () => g.Camera.Cam); sizes.SetAnchorsPreset(Control.LayoutPreset.FullRect); root.AddChild(sizes); root.MoveChild(sizes, 0); tags = new SiteTags(g); tags.SetAnchorsPreset(Control.LayoutPreset.FullRect); root.AddChild(tags); root.MoveChild(tags, 0); root.AddChild(hintBox);
        today = new TodayStrip(A, () => Open(FieldWindow.Schedule)); root.AddChild(today);
        windowBox = Panel(Control.LayoutPreset.Center, 0, 0, 0, 0); windowBox.GrowHorizontal = windowBox.GrowVertical = Control.GrowDirection.Both; window = Column(700); windowBox.AddChild(window); windowBox.Visible = false;
        message = Ui.Text("", 16); messageBox = Panel(Control.LayoutPreset.CenterTop, 0, 124, 0, 0); messageBox.GrowHorizontal = Control.GrowDirection.Both; messageBox.MouseFilter = Control.MouseFilterEnum.Ignore; messageBox.AddChild(message); messageBox.Visible = false;
        news = A.News.LastOrDefault(); shownMoney = A.Money; Refresh();
    }
    static VBoxContainer Column(int width) { var v = new VBoxContainer { CustomMinimumSize = new(width, 0) }; v.AddThemeConstantOverride("separation", 6); return v; }
    static ScrollContainer Side(PanelContainer box, VBoxContainer inside) { var s = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; box.AddChild(s); s.AddChild(inside); return s; }
    Trip? hoverRequest;
    void Fit(PanelContainer box, ScrollContainer scroll, VBoxContainer inside)
    {
        float room = root.Size.Y - 72 - bottom.Size.Y - 44, want = inside.GetCombinedMinimumSize().Y, h = MathF.Max(30, MathF.Min(room, want)), w = inside.CustomMinimumSize.X + (want > room ? 12 : 0);
        if (scroll.CustomMinimumSize != new Vector2(w, h)) { scroll.CustomMinimumSize = new(w, h); box.ResetSize(); }
    }

    static readonly string[] Categories = ["Taxiways and roads", "Buildings", "Runways"];
    public void NextCategory() => OpenCategory(Categories[(Array.IndexOf(Categories, category) + 1) % Categories.Length]);
    static T WithIcon<T>(T b, string icon) where T : Button { b.Icon = Pictures.Icon(icon); b.ExpandIcon = false; b.AddThemeConstantOverride("icon_max_width", 19); b.AddThemeConstantOverride("h_separation", 7); return b; }
    static void Tall(SoftButton b) { b.CustomMinimumSize = new(0, 38); b.Rest = new(1, 1, 1, 0); }

    /// <summary>Opens a shelf of cards: a picture, a name and a price for each thing, and what it does beside them.</summary>
    public void OpenCategory(string name)
    {
        category = name; tools.RemoveRange(always, tools.Count - always); Ui.Reveal(shelf, name.Length > 0, new(0, 26), 0.24f);
        if (name.Length == 0) return;
        Ui.Clear(items); tips.Clear(); Callable.From(() => { shelf.ResetSize(); bottom.ResetSize(); }).CallDeferred();
        about = Ui.Text("", 15, Ui.Soft, true); about.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter; about.CustomMinimumSize = new(290, 0);
        string first = name switch { "Buildings" => "Point at a card to see what it does, then click it and click on the field. Drag to place a whole row.", "Runways" => "To pave or close a runway you have, click it on the field.", _ => "Pick one, then drag it out on the field. It can bend once, and R flips the bend." }; about.Text = first;
        void Pick(string label, string price, string tip, FieldTool t, ThingKind k = default)
        {
            var b = Ui.Button("", () => g.Pick(t, k), true); b.CustomMinimumSize = new(134, 116); b.Lift = 5; b.Round(11); b.Rest = new(1, 1, 1, 0.05f); b.Name = label.Replace(" ", ""); var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; v.AddThemeConstantOverride("separation", 0); v.SetAnchorsPreset(Control.LayoutPreset.FullRect); v.OffsetTop = 4; b.AddChild(v);
            v.AddChild(Pictures.Of(t, k, new(124, 62))); foreach (var l in new[] { Ui.Text(label, 14), Ui.Text(price, 13, Ui.Soft) }) { l.HorizontalAlignment = HorizontalAlignment.Center; l.MouseFilter = Control.MouseFilterEnum.Ignore; v.AddChild(l); }
            b.Labels = [.. v.GetChildren().OfType<Label>()]; tips[b] = tip;
            items.AddChild(b); tools.Add((b, t, k)); b.Appear(0.03f * tips.Count);
        }
        switch (name)
        {
            case "Taxiways and roads":
                Pick("Dirt taxiway", $"${FieldTuning.DirtTaxiCost} a tile", "Leads planes from the runway to where they park. Without one, planes roll back along the runway and block it.", FieldTool.DirtTaxiway);
                Pick("Paved taxiway", $"${FieldTuning.PavedTaxiCost} a tile", "Planes taxi faster on it. Drag over a dirt taxiway to pave it.", FieldTool.Taxiway); Pick("Road", $"${FieldTuning.RoadCost} a tile", "Gravel for cars and trucks. Car parks need one.", FieldTool.Road); break;
            case "Buildings": foreach (var d in ThingDef.All.Where(d => d.Cost > 0)) Pick(d.Name, $"${d.Cost:N0}", $"{d.Help} One truck needs {Time(d.Hours / 2)}, and up to {d.Crew} builders fit on the job.", FieldTool.Thing, d.Kind); break;
            case "Runways":
                Pick("Dirt runway", $"${FieldTuning.DirtRunwayCost * 2} for 9 m", "A second runway lets two planes land or take off at once. Drag it out in a straight line.", FieldTool.Runway); Pick("Longer runway", $"${FieldTuning.DirtRunwayCost * 2} for 9 m", "Adds dirt to one end of a runway you have. Bigger planes need more length.", FieldTool.Lengthen); break;
        }
        items.AddChild(about); aboutNothing = first;
    }
    readonly Dictionary<Button, string> tips = []; string aboutNothing = "";
    static string Time(double hours) => hours < 1 ? $"{Math.Max(5, Math.Round(hours * 12) * 5):F0} minutes" : hours < 1.5 ? "an hour" : $"{hours:F0} hours";

    // ---- Every frame ----

    FieldNews? news; float shownMoney; string said = "";
    public override void _Process(double delta)
    {
        if (g is null) return;
        clock.Text = $"{Aerodrome.DayName(A.Day)}, day {A.Day}   {Planner.Clock(Math.Floor(A.Minute))}"; shownMoney += (A.Money - shownMoney) * (1 - MathF.Exp(-(float)delta * 9)); if (MathF.Abs(A.Money - shownMoney) < 1) shownMoney = A.Money; money.Text = Ui.Money(MathF.Round(shownMoney)); money.LabelSettings.FontColor = A.Money < 0 ? Ui.Bad : Ui.Good; good.Text = $"Goodwill {A.Goodwill:F0}";
        pause.SetPressedNoSignal(g.Paused); foreach (var (b, s) in speeds) { b.Disabled = !g.CanUse(s); b.SetPressedNoSignal(!g.Paused && g.Speed == s.speed); }
        foreach (var (b, n) in categories) b.SetPressedNoSignal(category == n); foreach (var (b, t, k) in tools) b.SetPressedNoSignal(g.Tool == t && (t != FieldTool.Thing || g.Kind == k));
        // News turns up as a message for a moment, and stays on the left.
        if (A.News.Count > 0 && A.News[^1] != news) { news = A.News[^1]; g.Say(news.Text, news.Good < 0); }
        bool talk = Godot.Time.GetTicksMsec() / 1000.0 < g.MessageUntil && open == FieldWindow.None && g.Message.Length > 0; if (talk && said != g.Message) { message.Text = said = g.Message; messageBox.ResetSize(); }
        if (talk) message.LabelSettings.FontColor = g.MessageBad ? Ui.Bad : Ui.White; Ui.Reveal(messageBox, talk, new(0, -14));
        hintBox.Visible = g.Hint.Length > 0 && (open == FieldWindow.None || !g.HintPlain);
        if (hintBox.Visible) { if (hint.Text != g.Hint || hintMore.Text != g.HintMore || hintKeys.Text != g.HintKeys) { hint.Text = g.Hint; hintMore.Text = g.HintMore; hintKeys.Text = g.HintKeys; hintMore.Visible = g.HintMore.Length > 0; hintKeys.Visible = g.HintKeys.Length > 0; hintBox.ResetSize(); } hint.LabelSettings.FontColor = g.HintPlain ? Ui.White : g.HintFit switch { AirportGame.Fit.Bad => Ui.Bad, AirportGame.Fit.Warn => Ui.Gold, _ => Ui.Good }; var at = root.GetLocalMousePosition() + new Vector2(22, 18); hintBox.Position = new(MathF.Min(at.X, root.Size.X - hintBox.Size.X - 8), MathF.Min(at.Y, root.Size.Y - hintBox.Size.Y - 8)); }
        // While a tool is in hand the field matters more than the notes on the left.
        Ui.Reveal(leftBox, !g.Building, new(-24, 0), 0.22f); Fit(leftBox, leftScroll, left); Fit(rightBox, rightScroll, right);
        if (category.Length > 0) { var card = tips.Keys.FirstOrDefault(b => b.IsHovered()) ?? tools.Skip(always).FirstOrDefault(x => g.Tool == x.t && (x.t != FieldTool.Thing || x.k == g.Kind)).b; string text = card is null ? aboutNothing : tips[card]; if (about.Text != text) about.Text = text; }
        foreach (var (w, b) in doors) b.SetPressedNoSignal(open == w);
        today.Position = new(356, 72); today.Size = new(root.Size.X - 356 - 404, 42); today.Look = hoverRequest is { State: TripState.Asking } ? hoverRequest : null;
        timer -= delta; if (timer <= 0) { timer = 0.3; Refresh(); }
        chart?.QueueRedraw();
    }

    public void Refresh()
    {
        if (window is null) return;
        FillLeft(); FillRight(); if (open != FieldWindow.None) FillWindow();
        foreach (var l in leftLive.Concat(rightLive).Concat(windowLive)) l();
    }

    static Label Live(List<Action> live, Func<string> text, int size, Color c, bool wrap = false, float width = 0) { var l = Ui.Text(text(), size, c, wrap); if (width > 0) l.CustomMinimumSize = new(width, 0); live.Add(() => { var t = text(); if (l.Text != t) l.Text = t; }); return l; }
    static Control Card(VBoxContainer inside) { var p = new PanelContainer(); p.AddThemeStyleboxOverride("panel", Ui.Box(new(1, 1, 1, 0.055f), 12, 9, 10)); p.AddChild(inside); return p; }
    static HBoxContainer Row(params Control[] all) { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 6); foreach (var c in all) h.AddChild(c); return h; }
    static Label Wide(string s, int size, Color c, float width) { var l = Ui.Text(s, size, c, true); l.CustomMinimumSize = new(width, 0); l.SizeFlagsHorizontal = Control.SizeFlags.Fill; return l; }
    void Fly(System.Numerics.Vector2? at, int id = 0) { if (at is { } p) g.Camera.LookAtPlace(new(p.X, p.Y), 90); if (id != 0) { g.Chosen = id; Refresh(); } }

    // ---- Left: what needs attention, what comes next, what just happened ----

    void FillLeft()
    {
        var alerts = A.Alerts(); var next = A.NextStage(); var lately = A.News.TakeLast(4).Reverse().ToList();
        static string Plain(string s) => new([.. s.Where(c => !char.IsDigit(c))]);     // counting minutes shouldn't rebuild the panel
        string key = string.Join('|', alerts.Take(6).Select(a => Plain(a.Text))) + "#" + string.Join('|', next.Select(r => r.Done)) + "#" + string.Join('|', lately.Select(n => n.At + n.Text));
        if (key == leftKey) return;
        leftKey = key; Ui.Clear(left); leftLive.Clear();
        left.AddChild(Ui.Text(alerts.Any(a => a.Bad) ? "Needs attention" : alerts.Count > 0 ? "Good to know" : "All is well", 18, alerts.Any(a => a.Bad) ? Ui.Bad : Ui.Good));
        for (int i = 0; i < Math.Min(6, alerts.Count); i++)
        {
            int n = i; var a = alerts[i]; string Text() => A.Alerts().ElementAtOrDefault(n)?.Text ?? "";
            if (a.At is null && a.Craft == 0) left.AddChild(Live(leftLive, Text, 15, a.Bad ? Ui.White : Ui.Soft, true, 300));
            else { var b = (Button)Ui.LinkText(a.Text, a.Bad ? Ui.White : Ui.Soft, () => { if (A.Alerts().ElementAtOrDefault(n) is { } now) Fly(now.At, now.Craft); }, 300); leftLive.Add(() => { if (Text() is { Length: > 0 } t && b.Text != t) b.Text = t; }); left.AddChild(b); }
        }
        left.AddChild(new HSeparator()); left.AddChild(Fold("To become an executive airport", ref hideNext, () => hideNext = !hideNext));
        if (!hideNext) for (int i = 0; i < next.Count; i++) { int n = i; left.AddChild(Live(leftLive, () => { var r = A.NextStage()[n]; return r.Done ? $"✓ {r.Text}" : $"{r.Text}: {char.ToLower(r.Detail[0])}{r.Detail[1..]}"; }, 14, next[i].Done ? Ui.Good : Ui.Soft, true, 300)); }
        if (lately.Count == 0) return;
        left.AddChild(new HSeparator()); left.AddChild(Fold("Lately", ref hideNews, () => hideNews = !hideNews));
        if (!hideNews) foreach (var n in lately) left.AddChild(Ui.LinkText($"{Planner.Clock(n.At % 1440)}  {n.Text}", n.Good < 0 ? Ui.Bad : n.Good > 0 ? Ui.White : Ui.Soft, n.Where is null ? null : () => Fly(n.Where), 300));
    }

    bool hideNext, hideNews;
    /// <summary>A heading that hides or shows what is under it.</summary>
    Button Fold(string title, ref bool hidden, Action flip)
    {
        var b = WithIcon(Ui.Button(title, () => { flip(); leftKey = ""; Refresh(); }), hidden ? "closed" : "open"); b.Flat = true; b.Alignment = HorizontalAlignment.Left; b.AddThemeFontOverride("font", Ui.Strong); b.AddThemeFontSizeOverride("font_size", 15); return b;
    }

    // ---- Right: what is chosen, and who is asking ----

    static string PlaneName(string id) => AircraftType.Get(id).Name;
    void FillRight()
    {
        var asking = A.Asking.OrderBy(t => t.Deadline).ToList(); string key = $"{g.Chosen} {ChosenKey()} " + string.Join(',', asking.Select(t => t.Id));
        if (key == rightKey) return;
        rightKey = key; Ui.Clear(right); rightLive.Clear(); FillChosen();
        right.AddChild(Row(Ui.Text(asking.Count == 0 ? "No requests waiting" : asking.Count == 1 ? "1 request" : $"{asking.Count} requests", 18, asking.Count == 0 ? Ui.Soft : Ui.Gold)));
        if (asking.Count == 0) { right.AddChild(Wide("Pilots ask here when they want to land or fly. You can plan and build meanwhile.", 14, Ui.Soft, 350)); return; }
        foreach (var t in asking) right.AddChild(Request(t));
    }

    string Moment(double at, double than) => (int)(at / 1440) == (int)(than / 1440) ? Planner.Clock(at % 1440) : A.When(at).Replace("at ", "");
    Control Request(Trip t)
    {
        var v = Column(326); v.AddThemeConstantOverride("separation", 4);
        var name = Ui.Text(t.Name, 16); name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; v.AddChild(Row(name, Live(rightLive, () => $"{Math.Max(0, t.Deadline - A.Now):F0} min to answer", 13, Ui.Soft)));
        v.AddChild(Wide($"{(t.Visitor ? "Visitor" : "Based here")}, {PlaneName(t.Plane)}, {(t.People == 1 ? "alone" : t.People == 2 ? "with a friend" : $"with {t.People - 1} friends")}", 14, Ui.Soft, 326));
        string when = t.Visitor ? $"Lands {Moment(t.Moves[0].At, A.Now)}, leaves {Moment(t.Moves[1].At, t.Moves[0].At)}{(t.Nights > 0 ? $", {t.Nights} {(t.Nights == 1 ? "night" : "nights")}" : "")}" : $"Takes off {Moment(t.Moves[0].At, A.Now)}, back {Moment(t.Moves[1].At, t.Moves[0].At)}";
        v.AddChild(Wide(when + (t.Days > 1 ? $", {t.Days} days in a row" : ""), 16, Ui.White, 326));
        v.AddChild(Wide($"Pays {Ui.Money(A.Worth(t))}: landing {Ui.Money(t.Type.LandingFee)}{(t.WantsFuel ? $", fuel {Ui.Money(t.Type.FuelProfit)}" : "")}{(t.Visitor && t.Nights > 0 ? $", parking {Ui.Money(t.Nights * FieldTuning.VisitorNight)}" : "")}", 14, Ui.Good, 326));
        var clash = Wide("", 14, Ui.Bad, 326); v.AddChild(clash);
        var yes = Ui.Main(Ui.Button("Approve", () => { if (g.Did(A.Approve(t))) g.Say($"{t.Name} is booked."); })); var other = Ui.Button("", () => { g.Say(A.Offer(t)); Refresh(); }); var no = Ui.Button("Decline", () => { A.Decline(t); Refresh(); }); no.TooltipText = "Costs nothing, as long as you answer in time";
        var acts = new HFlowContainer(); foreach (var b in new[] { yes, other, no }) acts.AddChild(b); v.AddChild(acts);
        void Update()
        {
            if (t.State != TripState.Asking) return;
            var c = A.Clashes(t); clash.Text = c.Count > 0 ? c[0] : ""; clash.Visible = c.Count > 0; var cant = A.CantApprove(t); yes.Disabled = cant is not null; yes.Text = c.Count > 0 && cant is null ? "Approve anyway" : "Approve"; yes.TooltipText = c.Count > 0 && cant is null ? "Somebody will have to wait, and waits over 15 minutes cost goodwill" : "";
            var o = c.Count > 0 ? A.NearestFree(t) : null; other.Visible = o is not null; if (o is null) return;
            bool firstMoved = o.First != t.Moves[0].At; other.Text = $"Offer {Planner.Clock((firstMoved ? o.First : o.Second) % 1440)}"; clash.Text += firstMoved ? $" {(t.Visitor ? "Landing" : "Taking off")} at {Planner.Clock(o.First % 1440)} would work." : $" {(t.Visitor ? "Leaving" : "Coming back")} at {Planner.Clock(o.Second % 1440)} would work."; other.TooltipText = o.Likely ? $"{t.Name} can wait that long, and will say yes" : $"{t.Name} would rather not wait that long, and may say no";
            other.AddThemeColorOverride("font_color", o.Likely ? Ui.Good : Ui.Gold);
        }
        Update(); rightLive.Add(Update);
        var card = Card(v); card.MouseEntered += () => hoverRequest = t; card.MouseExited += () => { if (hoverRequest == t) hoverRequest = null; }; return card;
    }

    string ChosenKey() => A.Crafts.Find(c => c.Id == g.Chosen) is { } c ? "" : A.Ground.Find(g.Chosen) is { } t ? $"{t.Pilot} {A.Jobs.Exists(j => j.Thing?.Id == t.Id)}" : "";
    void FillChosen()
    {
        if (g.Chosen == 0) return;
        var v = Column(326); v.AddThemeConstantOverride("separation", 4);
        if (A.Crafts.Find(c => c.Id == g.Chosen) is { } c)
        {
            var t = A.Trips.Find(t => t.Id == c.Trip); var p = A.Pilots.Find(p => p.Id == c.Pilot);
            v.AddChild(Ui.Text(p?.Name ?? t?.Name ?? "Visitor", 18, Ui.Head)); v.AddChild(Wide($"{PlaneName(c.Plane)}, {(p is null ? "visiting" : "based here")}", 14, Ui.Soft, 326)); v.AddChild(Live(rightLive, () => A.Describe(c), 15, Ui.White, true, 326));
            if (p is not null) v.AddChild(Wide(p.Habits, 14, Ui.Soft, 326));
        }
        else if (A.Trucks.Find(t => t.Id == g.Chosen) is { } truck) { v.AddChild(Ui.Text("Builder truck", 18, Ui.Head)); v.AddChild(Live(rightLive, () => A.Describe(truck), 15, Ui.White, true, 326)); v.AddChild(Wide($"{FieldTuning.BuildersPerTruck} builders. ${FieldTuning.BuildersPerTruck * FieldTuning.BuilderWage:N0} a day.", 14, Ui.Soft, 326)); }
        else if (A.Ground.Find(g.Chosen) is { } t)
        {
            v.AddChild(Ui.Text(t.Def.Name, 18, Ui.Head)); if (A.Ground.Lacks(t) is { } lacks) v.AddChild(Wide(lacks, 15, Ui.Bad, 326));
            if (A.Pilots.Find(p => p.Id == t.Pilot) is { } p) { v.AddChild(Wide($"Leased to {p.Name} for {Ui.Money(p.Rent)} a day, until the end of day {p.Until}.", 15, Ui.White, 326)); v.AddChild(Live(rightLive, () => Mood(p), 14, Ui.Soft, true, 326)); }
            else if (t.Parks) { v.AddChild(Wide(t.Kind == ThingKind.TieDown ? "Free. Visitors can use it, or lease it to a local." : "Empty. Lease it to someone on the waiting list.", 15, Ui.White, 326)); v.AddChild(Ui.Button("See who is waiting", () => Open(FieldWindow.Pilots))); }
            else v.AddChild(Wide(t.Def.Help, 14, Ui.Soft, 326));
            if (t.Kind == ThingKind.Shed) v.AddChild(Ui.Button("Office", () => Open(FieldWindow.Office)));
            else if (A.CantRemove(t) is null) v.AddChild(Ui.Button($"Take it away, for {Ui.Money(t.Def.Cost * FieldTuning.SellShare)} back", () => g.Did(A.OrderRemove(t))));
        }
        else return;
        right.AddChild(Card(v)); right.AddChild(new HSeparator());
    }
    static string Mood(Pilot p) => $"{(p.Mood > 75 ? "Very happy here" : p.Mood > 55 ? "Happy here" : p.Mood >= FieldTuning.RenewMood ? "Not sure about this place" : "Unhappy, and won't renew like this")}. {p.Flights} {(p.Flights == 1 ? "flight" : "flights")} so far. {p.Habits}";

    // ---- Windows ----

    public void Open(FieldWindow w) { open = w; windowKey = ""; confirm = null; tomorrow = false; if (g.Building) { g.Pick(FieldTool.Select); OpenCategory(""); } moved = false; Refresh(); Ui.Reveal(windowBox, true, new(0, 14), 0.22f, 0, 0.97f); }
    public bool Close() { bool was = open != FieldWindow.None; open = FieldWindow.None; if (windowBox is not null) Ui.Reveal(windowBox, false, new(0, 10), 0.2f, 0, 0.98f); chart = null; windowLive.Clear(); return was; }
    public void CloseRunway() { if (open == FieldWindow.Runway) Close(); }
    public void OpenRunway(Strip s) { runway = s.Id; closeAt = Math.Ceiling(A.Now / 60 + 1) * 60; Open(FieldWindow.Runway); }
    int seenDay; public void DayOver() { seenDay = A.Day - 1; if (open == FieldWindow.None) g.Say($"Day {seenDay} is over. See Money for how it went."); }

    void FillWindow()
    {
        string key = open + " " + open switch
        {
            FieldWindow.Pilots => string.Join(',', A.Pilots.Select(p => $"{p.Id}:{p.Home}:{p.Until}")) + string.Join(',', A.FreeHomes.Select(h => h.Id)) + A.Trips.Count(t => t.State == TripState.Booked) + confirm,
            FieldWindow.Builders => string.Join(',', A.Jobs.Select(j => j.Id)) + "/" + A.Trucks.Count, FieldWindow.Office => $"{A.Shed.Desk}{A.Clerk}{A.Jobs.Exists(j => j.Kind == JobKind.Desk)}",
            FieldWindow.Money => $"{A.Day}", FieldWindow.Schedule => tomorrow + string.Join(',', A.Trips.Where(t => t.State == TripState.Booked).Select(t => $"{t.Id}{t.Next?.At}{t.Next?.Started}")),
            FieldWindow.Runway => A.Ground.Strips.Find(s => s.Id == runway) is { } s ? $"{s.Closed}{s.ClosedAt(A.Now)}{s.Length}{s.Paved.Sum(p => p)}{A.Jobs.Exists(j => j.Strip == s.Id)}{confirm}{closeAt}{A.Money > A.PavePrice(s).cost}" + string.Join(',', Hit(s).Select(t => $"{t.Id}{t.Next?.At}")) : "", _ => "",
        };
        if (key == windowKey) return;
        windowKey = key; Ui.Clear(window); windowLive.Clear(); chart = null;
        switch (open)
        {
            case FieldWindow.Welcome: Welcome(); break; case FieldWindow.Help: Help(); break; case FieldWindow.Menu: Menu(); break; case FieldWindow.Schedule: Schedule(); break; case FieldWindow.Pilots: Pilots(); break;
            case FieldWindow.Builders: Builders(); break; case FieldWindow.Office: Office(); break; case FieldWindow.Money: Money(); break; case FieldWindow.Runway: Runway(); break; case FieldWindow.Next: Next(); break;
        }
        windowBox.ResetSize(); Callable.From(() =>
        {   // the runway window keeps to the bottom, so the runway stays in view
            if (moved) return; windowBox.SetAnchorsAndOffsetsPreset(open == FieldWindow.Runway ? Control.LayoutPreset.CenterBottom : Control.LayoutPreset.Center); if (open == FieldWindow.Runway) { windowBox.OffsetTop -= bottom.Size.Y + 16; windowBox.OffsetBottom -= bottom.Size.Y + 16; }
        }).CallDeferred();
    }
    const int Wd = 700;
    bool moved;
    void Head(string title, string under = "")
    {
        var l = Ui.Text(title, 24, Ui.Head); l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; l.MouseFilter = Control.MouseFilterEnum.Stop; l.MouseDefaultCursorShape = Control.CursorShape.Move; l.TooltipText = "Drag to move this window";
        l.GuiInput += e => { if (e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Left)) { moved = true; windowBox.Position = (windowBox.Position + m.Relative).Clamp(new(-windowBox.Size.X + 120, 0), root.Size - new Vector2(120, 60)); } };
        window.AddChild(Row(l, Ui.Button("Close", () => Close()))); if (under.Length > 0) window.AddChild(Wide(under, 15, Ui.Soft, Wd)); }
    void Line(string s, Color? c = null, int size = 15) => window.AddChild(Wide(s, size, c ?? Ui.White, Wd));
    VBoxContainer List(float height) { var s = new ScrollContainer { CustomMinimumSize = new(Wd, height), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; var v = Column(Wd - 14); s.AddChild(v); window.AddChild(s); return v; }

    void Welcome()
    {
        Head($"Welcome to {A.FullName}");
        Line("A dirt strip, four tie-downs, a shed and a fuel pump. Two local pilots keep their planes here, and others drop in when they hear good things.");
        Line("Pilots ask to land or fly", Ui.Head, 17); Line("Requests appear on the right. Approve them, offer another time or decline. Landings pay a fee, and many buy fuel.");
        Line("Planes roll back along the runway", Ui.Head, 17); Line("There is no taxiway, so a plane that lands turns round and comes back the way it came. Nobody else can use the runway meanwhile. Your first taxiway changes that: drag one from the lane by the tie-downs to further along the runway.");
        Line("Two people are already waiting", Ui.Head, 17); Line("One wants a tie-down and one wants a hangar. Rent comes in every midnight. Keep some tie-downs free too, or visitors have nowhere to park.");
        Line("Everything you can build is in the bar at the bottom. Your builders drive to each job, and more of them finish it sooner.", Ui.Soft);
        window.AddChild(Row(Ui.Button("Start the day", () => { Close(); g.SetSpeed(1); }), Ui.Button("Look around first", () => Close())));
    }

    void Help()
    {
        Head("Help");
        foreach (var (a, b) in new[] { ("Camera", "WASD or right drag to move, wheel to zoom, middle drag or Q and E to turn"), ("Clock", "Space pauses. 1 to 4 set the speed. 5 and 6 are for quiet hours, and slow down by themselves"), ("Building", "B opens the build menu. Drag taxiways, roads and runways, or drag a building for a whole row. Buildings snap to taxiways by themselves, and R turns them. M moves, X removes, and a right click puts the tool away"), ("Colors", "Green fits. Yellow fits, but nobody could use it yet. Red doesn't fit. Blue is ordered and waiting for builders"), ("The runway", "Click it to pave or close it. Its color bars are in Schedule"), ("Landing direction", "Planes land and take off from left to right, so the left end is where takeoffs begin"), ("Goodwill", "Flights without long waits raise it. Unanswered requests, waits over 15 minutes, broken promises and turning landings away lower it"), ("Dark", "There are no runway lights, so everyone must be down by dusk") }) window.AddChild(Row(Wide(a, 15, Ui.Gold, 130), Wide(b, 15, Ui.White, Wd - 140)));
        Line("This game was created by AI.", Ui.Soft, 13);
    }

    void Menu()
    {
        Head(A.FullName); var slow = new CheckBox { Text = "Slow down to 1× whenever someone asks for something", ButtonPressed = g.SlowForRequests, FocusMode = Control.FocusModeEnum.None }; slow.Toggled += on => g.SlowForRequests = on; window.AddChild(slow); window.AddChild(Sounds.Switch());
        window.AddChild(Row(Ui.Text("Title after the name", 15, Ui.Soft), TitlePicker.Make(A.Title, t => Career.Unlocked(t, 1), id => { A.Title = id; A.GroundVersion++; windowKey = ""; Refresh(); })));
        window.AddChild(Ui.Button("Save", () => { g.Save(); Close(); g.Say("Saved."); })); window.AddChild(Ui.Button("Save and go to the title screen", () => { g.Save(); g.Main.ShowMenu(); }));
    }

    // Schedule

    FieldChart? chart; bool tomorrow;
    void Schedule()
    {
        Head("Schedule", "Every booking keeps the runway to itself for a while. The bars show how long. A taxiway off the runway makes landings shorter.");
        window.AddChild(Row(Ui.Button("Today", () => { tomorrow = false; Refresh(); }, true), Ui.Button("Tomorrow", () => { tomorrow = true; Refresh(); }, true))); ((Button)window.GetChild(window.GetChildCount() - 1).GetChild(tomorrow ? 1 : 0)).SetPressedNoSignal(true);
        chart = new FieldChart(A, tomorrow ? 1 : 0) { CustomMinimumSize = new(Wd, 40 + 24 * (A.Ground.Strips.Count + (A.Ground.Strips.Count > 1 ? 1 : 0) + A.Ground.Things.Count(t => t.Parks))) }; List(MathF.Min(330, chart.CustomMinimumSize.Y)).AddChild(chart);
        var list = List(200); double from = Math.Floor(A.Now / 1440 + (tomorrow ? 1 : 0)) * 1440;
        var moves = A.Trips.Where(t => t.State == TripState.Booked).SelectMany(t => t.Moves.Where(m => !m.Done && m.At >= from && m.At < from + 1440).Select(m => (t, m))).OrderBy(x => x.m.At).ToList();
        if (moves.Count == 0) list.AddChild(Ui.Text("Nothing is booked.", 15, Ui.Soft));
        foreach (var (t, m) in moves)
        {
            var row = Row(Wide(Planner.Clock(m.At % 1440), 15, Ui.White, 48), Wide(m.Landing ? "Lands" : "Takes off", 15, m.Landing ? new("8fc7ff") : new("ffd08a"), 76), Wide($"{t.Name}, {AircraftType.Get(t.Plane).Model}{(m.Started ? ", under way" : "")}", 15, Ui.White, 270)); list.AddChild(row);
            if (m.Started || t.Moves.Exists(x => x.Done || x.Started)) continue;
            row.AddChild(Ui.Button("Move it", () => { g.Say(A.Postpone(t, m.At + 10)); Refresh(); })); var off = Ui.Button("Cancel", () => { g.Did(A.Cancel(t)); }); off.TooltipText = "Breaking a promise costs goodwill, and more within three hours of the flight"; row.AddChild(off);
        }
    }

    // Pilots

    string? confirm;
    void Pilots()
    {
        Head("Pilots", $"Rent is paid at midnight, {Ui.Money(A.RentPerDay)} a day in all. A lease runs for {FieldTuning.LeaseDays} days and renews by itself if the pilot is happy.");
        var list = List(Math.Clamp(60 + 76 * (A.Waiting.Count() + A.Locals.Count()), 120, 500)); var waiting = A.Waiting.ToList(); list.AddChild(Ui.Text(waiting.Count == 0 ? "Nobody is on the waiting list. Goodwill brings more people." : "Waiting list", 18, Ui.Head));
        foreach (var p in waiting)
        {
            var v = Column(660); v.AddThemeConstantOverride("separation", 3); var home = A.FreeHomes.Where(h => A.CantLease(p, h) is null).OrderBy(h => p.WantsHangar == (h.Kind == ThingKind.Hangar) ? 0 : 1).FirstOrDefault();
            v.AddChild(Row(Wide(p.Name, 16, Ui.White, 180), Wide($"{PlaneName(p.Plane)}. Wants a {(p.WantsHangar ? "hangar" : "tie-down")}, pays {Ui.Money(p.Rent)} a day", 15, Ui.Good, 460)));
            var habits = Wide($"{p.Habits} Will wait until the end of day {p.Until}.", 14, Ui.Soft, 470);
            var give = Ui.Button(home is null ? p.WantsHangar ? "No free hangar" : "Nothing free" : $"Lease {(home.Kind == ThingKind.Hangar ? "the hangar" : "a tie-down")}", () => { g.Did(A.Lease(p, home!)); }); give.Disabled = home is null; v.AddChild(Row(habits, give)); list.AddChild(Card(v));
        }
        list.AddChild(Ui.Text($"Based here ({A.Locals.Count()})", 18, Ui.Head));
        foreach (var p in A.Locals)
        {
            var home = A.Ground.Find(p.Home); var v = Column(660); v.AddThemeConstantOverride("separation", 3); v.AddChild(Row(Wide(p.Name, 16, Ui.White, 180), Wide($"{PlaneName(p.Plane)}, {home?.Def.Name.ToLowerInvariant()}, {Ui.Money(p.Rent)} a day until day {p.Until}", 15, Ui.Good, 460)));
            var end = Ui.Button(confirm == p.Name ? "Really end it?" : "End the lease", () => { if (confirm != p.Name) { confirm = p.Name; Refresh(); } else { confirm = null; g.Did(A.Evict(p)); } }); end.TooltipText = "People hear about it, so it costs goodwill"; v.AddChild(Row(Live(windowLive, () => Mood(p), 14, Ui.Soft, true, 470), Ui.Button("Show", () => { Close(); Fly(home?.Center, home?.Id ?? 0); }), end)); list.AddChild(Card(v));
        }
    }

    // Builders

    void Builders()
    {
        int wage = (int)(FieldTuning.BuildersPerTruck * FieldTuning.BuilderWage); Head("Builders", $"Trucks take the first job that has room for them. Each brings {FieldTuning.BuildersPerTruck} builders and costs ${wage} a day.");
        var buy = Ui.Button($"Buy another truck, {Ui.Money(FieldTuning.TruckCost)}", () => g.Did(A.BuyTruck())); var sell = Ui.Button($"Sell one for {Ui.Money(FieldTuning.TruckCost * FieldTuning.SellShare)}", () => g.Did(A.SellTruck())); sell.Disabled = A.Trucks.Count < 2; window.AddChild(Row(Wide($"{A.Trucks.Count} {(A.Trucks.Count == 1 ? "truck" : "trucks")}, {A.Trucks.Count * FieldTuning.BuildersPerTruck} builders", 17, Ui.White, 230), buy, sell));
        var list = List(Math.Clamp(A.Jobs.Count * 92, 40, 400)); if (A.Jobs.Count == 0) list.AddChild(Ui.Text("Nothing to build. Pick something from the bar at the bottom.", 15, Ui.Soft));
        foreach (var j in A.Jobs)
        {
            var v = Column(660); v.AddThemeConstantOverride("separation", 3); var p = new ProgressBar { MaxValue = 1, ShowPercentage = false, CustomMinimumSize = new(150, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; windowLive.Add(() => p.Value = j.Progress); p.Value = j.Progress;
            v.AddChild(Row(Wide(A.JobTitle(j), 16, Ui.White, 300), p, Ui.Button("Show", () => { Close(); Fly(A.SiteOf(j)); })));
            v.AddChild(Row(Live(windowLive, () => { if (!A.Jobs.Contains(j)) return ""; int n = Math.Min(j.Crew, A.BuildersOn(j)); return j.Why.Length > 0 ? j.Why + "." : n > 0 ? $"{n} of up to {j.Crew} builders on it, about {Time(j.HoursLeft / n)} left." : A.Trucks.Exists(t => t.Job == j.Id) ? "Builders are on their way." : $"Waiting its turn. {j.HoursLeft:F1} builder hours of work, up to {j.Crew} builders."; }, 14, Ui.Soft, true, 420), Ui.Button("Do this first", () => { A.First(j); Refresh(); }), Ui.Button("Call it off", () => { A.Withdraw(j); Refresh(); }))); list.AddChild(Card(v));
        }
    }

    // Office

    void Office()
    {
        Head("Office");
        if (!A.Shed.Desk) { Line("With a front desk in the shed you can hire someone to answer simple requests for you."); if (A.Jobs.Exists(j => j.Kind == JobKind.Desk)) Line("The front desk is on the builders' list.", Ui.Good); else window.AddChild(Ui.Button("Build a front desk, $600", () => g.Did(A.OrderDesk()))); return; }
        if (!A.Clerk) { Line($"The desk is ready. Someone to sit at it costs {Ui.Money(FieldTuning.ClerkWage)} a day."); window.AddChild(Ui.Button("Hire someone", () => g.Did(A.Hire(true)))); return; }
        Line("Someone is at the desk, and answers what you allow. Anything that clashes still comes to you.");
        void Tick(string text, bool on, Action<bool> set) { var c = new CheckBox { Text = text, ButtonPressed = on, FocusMode = Control.FocusModeEnum.None }; c.Toggled += v => set(v); window.AddChild(c); }
        Tick("Approve locals whenever the runway is free", A.AutoLocals, v => A.AutoLocals = v); Tick("Approve visitors whenever the runway and a tie-down are free", A.AutoVisitors, v => A.AutoVisitors = v); window.AddChild(Ui.Button("Let them go", () => g.Did(A.Hire(false))));
    }

    // Money

    void Money()
    {
        Head("Money", "Landings, fuel and visitor parking pay at once. Rent, wages and upkeep settle at midnight.");
        var grid = new GridContainer { Columns = 6 }; grid.AddThemeConstantOverride("h_separation", 22); grid.AddThemeConstantOverride("v_separation", 5); window.AddChild(grid);
        var books = A.Books.TakeLast(5).ToList(); void Cell(string s, Color c, bool right = true) { var l = Ui.Text(s, 15, c); l.CustomMinimumSize = new(right ? 84 : 150, 0); if (right) l.HorizontalAlignment = HorizontalAlignment.Right; grid.AddChild(l); }
        void Line2(string name, Func<DayBook, string> text, Func<DayBook, Color> c, bool live = true) { Cell(name, Ui.Soft, false); for (int i = 0; i < 5; i++) { var b = i < books.Count ? books[i] : null; var l = Ui.Text(b is null ? "" : text(b), 15, b is null ? Ui.Soft : c(b)); l.CustomMinimumSize = new(84, 0); l.HorizontalAlignment = HorizontalAlignment.Right; grid.AddChild(l); if (b is not null && live) windowLive.Add(() => l.Text = text(b)); } }
        Line2("", b => b.Day == A.Day ? "Today" : $"Day {b.Day}", _ => Ui.Gold);
        foreach (var (k, name) in new[] { (MoneyKind.Landing, "Landing fees"), (MoneyKind.Fuel, "Fuel"), (MoneyKind.VisitorParking, "Visitor parking"), (MoneyKind.Rent, "Rent"), (MoneyKind.Wages, "Wages"), (MoneyKind.Upkeep, "Upkeep") }) Line2(name, b => b.Sums[(int)k] == 0 ? "-" : Ui.Money(b.Sums[(int)k]), b => b.Sums[(int)k] < 0 ? Ui.Bad : Ui.White);
        Line2("From running it", b => Ui.Money(b.Running), b => b.Running < 0 ? Ui.Bad : Ui.Good); Line2("Building", b => Ui.Money(b.Sums[(int)MoneyKind.Building] + b.Sums[(int)MoneyKind.Returned]), _ => Ui.Soft);
        Line2("Landings, takeoffs", b => $"{b.Landings}, {b.Takeoffs}", _ => Ui.White); Line2("Requests", b => $"{b.Requests}", _ => Ui.White); Line2("Turned down, ignored", b => $"{b.Declined}, {b.Ignored}", _ => Ui.White); Line2("Goodwill", b => $"{(b.Day == A.Day ? A.Goodwill : b.Goodwill):F0}", _ => Ui.White);
        window.AddChild(new HSeparator()); window.AddChild(Live(windowLive, () => $"Tonight: {Ui.Money(A.RentPerDay)} rent, less {Ui.Money(A.WagesPerDay)} wages and {Ui.Money(A.UpkeepPerDay)} upkeep, makes {Ui.Money(A.RentPerDay - A.WagesPerDay - A.UpkeepPerDay)}.", 16, Ui.White, true, Wd));
        Line("Upkeep: " + string.Join(", ", A.Ground.Things.Where(t => t.Def.Upkeep > 0).GroupBy(t => t.Kind).Select(k => $"{k.Count()} {(k.Count() == 1 ? k.First().Def.Name.ToLowerInvariant() : k.First().Def.Name.ToLowerInvariant() + "s")} {Ui.Money(k.Sum(t => t.Def.Upkeep))}")) + ".", Ui.Soft, 14);
    }

    // The runway

    double closeAt; List<Trip> Hit(Strip s) => confirm switch { "now" => A.Affected(s, A.Now, A.Now + 1440), "at" => A.Affected(s, closeAt, closeAt + 1440), "pave" => A.Affected(s, A.Now, A.DoneAt(A.PavePrice(s).hours, 8, Closure.From, A.Now)), _ => [] };
    void Runway()
    {
        if (A.Ground.Strips.Find(s => s.Id == runway) is not { } s) { Close(); return; }
        int paved = s.Paved.Count(p => p == 1); Head(s.Name, $"{s.Length * Grounds.Cell:F0} metres, {(paved == 0 ? "dirt" : paved == s.Length ? "paved" : $"{paved * Grounds.Cell:F0} of them paved")}.");
        foreach (var p in FieldPlane.All) Line(s.CantUse(p) is { } no ? no : $"The {p.Type.Model} can use it.", s.CantUse(p) is null ? Ui.Good : Ui.Soft);
        window.AddChild(new HSeparator()); var job = A.Jobs.Find(j => j.Strip == s.Id); void Sure(string what) { confirm = what; Refresh(); }
        if (confirm is not null)
        {   // first show who it hits
            var hit = Hit(s); double from = confirm == "at" ? closeAt : A.Now, done = confirm == "pave" ? A.DoneAt(A.PavePrice(s).hours, 8, Closure.From, A.Now) : from + 1440; var (cost, _) = A.PavePrice(s);
            if (confirm == "night") Line($"Builders work from {Planner.Clock(FieldTuning.NightWorkFrom)} to {Planner.Clock(FieldTuning.NightWorkTo)}, when nobody flies. It costs {Ui.Money(cost)} and should be done {A.When(A.DoneAt(A.PavePrice(s).hours, 8, Closure.Nights, 0))}.");
            else if (confirm == "pave") Line($"The runway stays closed until it is paved, about {A.When(done)}. It costs {Ui.Money(cost)}.");
            else Line($"The runway closes {(confirm == "now" ? "as soon as the last plane is off it" : A.When(closeAt))}, and stays closed until you open it.");
            if (confirm != "night") Line(hit.Count == 0 ? "No booked flight is affected." : $"{hit.Count} booked {(hit.Count == 1 ? "flight is" : "flights are")} affected{(confirm == "pave" ? "" : " in the first day")}:", hit.Count == 0 ? Ui.Good : Ui.Bad);
            if (hit.Count > 0)
            {
                var list = List(MathF.Min(190, hit.Count * 38)); foreach (var t in hit) { var row = Row(Wide($"{Planner.Clock(t.Next!.At % 1440)}  {t.Name} {(t.Next.Landing ? "lands" : "takes off")}", 15, Ui.White, 330)); list.AddChild(row); if (t.Moves.Exists(m => m.Done)) { row.AddChild(Ui.Text(t.Visitor ? "is here already" : "is in the air", 14, Ui.Soft)); } row.AddChild(Ui.Button("Another time", () => { g.Say(A.Postpone(t, done)); Refresh(); })); if (!t.Moves.Exists(m => m.Done || m.Started)) row.AddChild(Ui.Button("Cancel it", () => g.Did(A.Cancel(t)))); }
            }
            window.AddChild(Row(Ui.Button(confirm is "night" or "pave" ? "Yes, pave it" : "Yes, close it", () =>
            {
                string what = confirm!; confirm = null;
                if (what is "night" or "pave") { if (g.Did(A.OrderPaving(s, what == "night" ? Closure.Nights : Closure.From, A.Now))) g.Say("The builders have it on their list."); } else A.Close(s, Closure.From, from); Refresh();
            }), Ui.Button("No", () => { confirm = null; Refresh(); }))); return;
        }
        if (job is not null) { Line($"{A.JobTitle(job)} is on the builders' list."); window.AddChild(Live(windowLive, () => !A.Jobs.Contains(job) ? "" : $"{job.Progress * 100:F0}% done. {(job.Why.Length > 0 ? job.Why + "." : "")}", 15, Ui.Soft, true, Wd)); }
        else if (!s.AllPaved)
        {
            var (cost, hours) = A.PavePrice(s); Line($"Paving {(paved > 0 ? "the rest" : "it")} costs {Ui.Money(cost)} and takes {hours:F0} builder hours. A paved runway is faster to leave, and private jets will need one.");
            var night = Ui.Button("Pave it at night", () => Sure("night")); night.TooltipText = "Slower, but the runway stays open all day"; var now = Ui.Button("Close it and pave now", () => Sure("pave")); night.Disabled = now.Disabled = cost > A.Money; window.AddChild(Row(night, now));
        }
        window.AddChild(new HSeparator());
        if (s.Closed == Closure.Open) window.AddChild(Row(Ui.Button("Close it now", () => Sure("now")), Ui.Button($"Close it {A.When(closeAt)}", () => Sure("at")), Ui.Button("−1 hour", () => { closeAt = Math.Max(Math.Ceiling(A.Now / 60) * 60, closeAt - 60); Refresh(); }), Ui.Button("+1 hour", () => { closeAt += 60; Refresh(); })));
        else { Line(s.Closed == Closure.Nights ? "It closes every night, and opens for the day." : s.ClosedAt(A.Now) ? "It is closed." : $"It closes {A.When(s.ClosedFrom)}.", Ui.Bad); window.AddChild(Ui.Button("Open it again", () => { A.Close(s, Closure.Open); Refresh(); })); }
    }

    void Next()
    {
        Head("Your airfield has grown up"); Line($"{A.FullName} has done everything a small airfield can: happy pilots, full hangars, and a paved runway long enough for the Bybelcraft Jack Air.");
        Line("The next stage, with private planes, runway lights and a lounge, isn't in this version yet. You can keep playing here for as long as you like, and this airport is meant to carry on into it.");
        window.AddChild(Ui.Button("Keep playing", () => { Close(); g.Paused = false; }));
    }
}

/// <summary>One day drawn as bars: when each runway is taken and who is parked where, with a line for now.</summary>
public partial class FieldChart : Control
{
    readonly Aerodrome a; readonly int ahead; const float Left = 112, RowH = 24, From = 6 * 60, To = 20 * 60;
    public FieldChart() : this(null!, 0) { }
    public FieldChart(Aerodrome a, int ahead) { this.a = a; this.ahead = ahead; }
    public override void _Draw()
    {
        var font = Ui.Font; double day = (Math.Floor(a.Now / 1440) + ahead) * 1440; float w = Size.X - Left - 6; float X(double minute) => Left + w * (float)Math.Clamp((minute - day - From) / (To - From), 0, 1); float y = 22;
        DrawRect(new(Left, y, w, Size.Y - y - 6), Ui.Well); foreach (var (f, t) in new[] { (From, (float)FieldTuning.Dawn), (FieldTuning.Dusk, To) }) DrawRect(new(X(day + f), y, X(day + t) - X(day + f), Size.Y - y - 6), new(0.16f, 0.2f, 0.36f, 0.6f));
        for (int h = 6; h <= 20; h += 2) { DrawLine(new(X(day + h * 60), y), new(X(day + h * 60), Size.Y - 6), new(1, 1, 1, 0.08f)); DrawString(font, new(X(day + h * 60) - 8, 15), $"{h}", HorizontalAlignment.Left, -1, 13, Ui.Soft); }
        void Name(string s) => DrawString(font, new(0, y + 17), s, HorizontalAlignment.Left, Left - 6, 13, Ui.Soft);
        void Bar(double f, double t, Color c, string s) { float x0 = X(f), x1 = MathF.Max(x0 + 3, X(t)); if (t <= day + From || f >= day + To) return; DrawRect(new(x0, y + 3, x1 - x0, RowH - 6), c); if (x1 - x0 > 30) DrawString(font, new(x0 + 4, y + 17), s, HorizontalAlignment.Left, x1 - x0 - 6, 12, Ui.Ink); }
        var booked = a.Trips.Where(t => t.State == TripState.Booked).ToList();
        // Planes pick a free runway when the time comes, so with several runways the flights get a row of their own.
        bool several = a.Ground.Strips.Count > 1; void Flights() { foreach (var t in booked) foreach (var m in t.Moves) if (!m.Done) Bar(m.At, m.At + m.Takes, m.Landing ? new("7fb8ee") : new("eec07a"), ""); }
        if (several) { Name("Flights"); Flights(); y += RowH; }
        foreach (var s in a.Ground.Strips)
        {
            Name(s.Name); if (s.Closed == Closure.From) Bar(Math.Max(s.ClosedFrom, day), day + 1440, new("8a3b34"), "closed"); if (s.Closed == Closure.Nights) { Bar(day, day + FieldTuning.NightWorkTo, new("8a3b34"), ""); Bar(day + FieldTuning.NightWorkFrom, day + 1440, new("8a3b34"), "work"); }
            if (!several) Flights(); y += RowH;
        }
        int ties = 0, hangars = 0; foreach (var p in a.Ground.Things.Where(t => t.Parks).OrderBy(t => t.Kind))
        {
            Name(p.Kind == ThingKind.Hangar ? $"Hangar {++hangars}" : $"Tie-down {++ties}");
            if (a.Pilots.Find(x => x.Id == p.Pilot) is { } owner) Bar(day, day + 1440, new("5d7a68"), owner.Name); else foreach (var t in booked.Where(t => t.Spot == p.Id && t.Moves.Count > 1)) Bar(t.Moves[0].At, t.Moves[1].At, new("b79be0"), t.Name);
            y += RowH;
        }
        if (ahead == 0) { float x = X(a.Now); DrawLine(new(x, 18), new(x, Size.Y - 6), Ui.Gold, 2); }
    }
}

/// <summary>Today at a glance, always in view: when the runway is taken, what is being asked for, and where in the day it is. A click opens the schedule.</summary>
public partial class TodayStrip : Control
{
    readonly Aerodrome a; readonly Action open; public Trip? Look; const float From = 6 * 60, To = 20 * 60;
    public TodayStrip() : this(null!, () => { }) { }
    public TodayStrip(Aerodrome a, Action open) { this.a = a; this.open = open; MouseDefaultCursorShape = CursorShape.PointingHand; TooltipText = "Today. Blue is a landing, orange a takeoff, and white outlines are requests. Click for the schedule."; }
    public override void _GuiInput(InputEvent e) { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { open(); AcceptEvent(); } }
    int drawn;
    public override void _Process(double delta)
    {   // drawn again only when the clock moved or a flight changed
        var h = new HashCode(); h.Add(a.Ticks); h.Add(Size); h.Add(Look?.Id); foreach (var s in a.Ground.Strips) { h.Add(s.Closed); h.Add(s.ClosedFrom); }
        foreach (var t in a.Trips) { h.Add(t.Id); h.Add(t.State); foreach (var m in t.Moves) { h.Add(m.At); h.Add(m.Takes); h.Add(m.Done); } }
        int now = h.ToHashCode(); if (now != drawn) { drawn = now; QueueRedraw(); }
    }
    public override void _Draw()
    {
        if (Size.X < 100) return; var font = Ui.Font; double day = Math.Floor(a.Now / 1440) * 1440; const float pad = 10; float w = Size.X - pad * 2; float X(double at) => pad + w * (float)Math.Clamp((at - day - From) / (To - From), 0, 1);
        DrawStyleBox(Ui.Theme.GetStylebox("panel", "PanelContainer"), new(0, 0, Size.X, Size.Y)); DrawRect(new(pad, 18, w, 15), Ui.Well);
        foreach (var (f, t) in new[] { (From, (float)FieldTuning.Dawn), (FieldTuning.Dusk, To) }) DrawRect(new(X(day + f), 18, X(day + t) - X(day + f), 15), new(0.2f, 0.25f, 0.45f, 0.7f));
        for (int h = 6; h <= 20; h += 1) { float x = X(day + h * 60); DrawLine(new(x, 18), new(x, 33), new(1, 1, 1, 0.10f)); if (h % 2 == 0) DrawString(font, new(Math.Clamp(x - 8, 4, Size.X - 22), 14), $"{h}", HorizontalAlignment.Left, -1, 12, Ui.Soft); }
        if (a.Ground.Strips.TrueForAll(s => s.ClosedAt(a.Now) && s.Closed == Closure.From)) DrawRect(new(X(a.Now), 18, X(day + To) - X(a.Now), 15), new("8a3b34"));
        foreach (var t in a.Trips) if (t.State != TripState.Over) foreach (var m in t.Moves)
        {
            if (m.At + m.Takes < day + From || m.At > day + To) continue; var c = m.Landing ? new Color("7fb8ee") : new Color("eec07a"); var r = new Rect2(X(m.At), 19, MathF.Max(4, X(m.At + m.Takes) - X(m.At)), 13);
            if (t.State == TripState.Booked) DrawRect(r, m.Done ? c with { A = 0.3f } : c); else { bool lit = t == Look; DrawRect(r, lit ? Colors.White : new(1, 1, 1, 0.18f)); DrawRect(r.Grow(lit ? 2 : 0), Colors.White, false, lit ? 2 : 1); }
        }
        float now = X(a.Now); DrawLine(new(now, 15), new(now, 36), Ui.Gold, 2); DrawColoredPolygon([new(now - 5, 11), new(now + 5, 11), new(now, 17)], Ui.Gold);
    }
}

/// <summary>Small labels over the field: how far each job is, and measurements while planning.</summary>
public partial class SiteTags : Control
{
    static readonly StyleBoxFlat back = Ui.Box(Ui.Ink with { A = 0.92f }, 0, 0, 7);
    readonly FieldScreen g; public SiteTags() : this(null!) { }
    public SiteTags(FieldScreen g) { this.g = g; MouseFilter = MouseFilterEnum.Ignore; }
    bool any; public override void _Process(double delta) { bool now = g.A.Jobs.Count + g.Tags.Count > 0; if (now || any) QueueRedraw(); any = now; }
    public override void _Draw()
    {
        var font = Ui.Font; var cam = g.Camera.Cam;
        foreach (var j in g.A.Jobs)
        {
            var p = g.A.SiteOf(j); var at = new Vector3(p.X, j.Thing?.Kind == ThingKind.Hangar ? 8 : 2.5f, p.Y); if (cam.IsPositionBehind(at) || cam.GlobalPosition.DistanceTo(at) > 420) continue;
            var s = cam.UnprojectPosition(at); int n = Math.Min(j.Crew, g.A.BuildersOn(j)), turn = g.A.Jobs.IndexOf(j) + 1;
            string text = n > 0 ? $"{j.Progress * 100:F0}%" : j.Why.Length > 0 ? j.Why : g.A.Trucks.Exists(t => t.Job == j.Id) ? "Builders on their way" : j.Progress > 0 ? $"{j.Progress * 100:F0}%, waiting" : $"Number {turn} in line"; float w = MathF.Max(64, font.GetStringSize(text, fontSize: 13).X + 16);
            var r = new Rect2(s.X - w / 2, s.Y - 34, w, 27); DrawStyleBox(back, r); DrawString(font, new(r.Position.X, r.Position.Y + 15), text, HorizontalAlignment.Center, w, 13, n > 0 ? Ui.White : Ui.Soft);
            DrawRect(new(r.Position.X + 6, r.End.Y - 7, w - 12, 3), new(1, 1, 1, 0.15f)); DrawRect(new(r.Position.X + 6, r.End.Y - 7, (w - 12) * j.Progress, 3), Ui.Good);
        }
        foreach (var (at, text, fit) in g.Tags)
        {
            if (!cam.IsPositionBehind(at)) Ui.Pill(this, cam.UnprojectPosition(at), text, fit == Fit.Bad ? Ui.Bad : Ui.White, 17);
        }
    }
}
