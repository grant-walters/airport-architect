using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>The schedule window. Flights and requests are bars on a timeline that can be dragged to another time. Nothing changes until the pilot has been asked.</summary>
public partial class FieldHud
{
    FieldChart? chart; bool tomorrow, fullDay; VBoxContainer? detail, flights; ScrollContainer? flightScroll; string detailKey = "", flightsKey = "";
    /// <summary>The flight picked in the schedule, and the times the player is trying out for it.</summary>
    internal Trip? Picked; internal double TryFirst, TrySecond; internal Trip? Pointed;
    static readonly Color Lands = new("7fb8ee"), Leaves = new("eec07a");

    internal bool Moved => Picked is { } t && (TryFirst != t.Moves[0].At || TrySecond != t.Moves[^1].At);
    /// <summary>Times being tried for flights that aren't picked just now, so several can be shuffled at once.</summary>
    readonly Dictionary<Trip, (double first, double second)> drafts = [];
    /// <summary>The times being tried for this flight, or null if none are.</summary>
    internal (double first, double second)? Draft(Trip t) => t.State == TripState.Over || t.Next is not { Started: false } ? null : t == Picked ? Moved ? (TryFirst, TrySecond) : null : drafts.TryGetValue(t, out var d) ? d : null;
    internal IEnumerable<Trip> Drafted => A.Trips.Where(t => Draft(t) is not null);
    /// <summary>Picks a flight, with what was tried for it before. Picking the same one again starts it over.</summary>
    internal void PickFlight(Trip? t)
    {
        if (Picked is { } p && p != t && Moved && p.State != TripState.Over) drafts[p] = (TryFirst, TrySecond); else if (Picked is { } q) drafts.Remove(q);
        foreach (var gone in drafts.Keys.Where(x => x.State == TripState.Over || x.Next is not { Started: false } || !A.Trips.Contains(x)).ToList()) drafts.Remove(gone);
        bool fresh = t != Picked; Picked = t; detailKey = ""; if (t is null) return; TryFirst = t.Moves[0].At; TrySecond = t.Moves[^1].At; if (fresh && drafts.TryGetValue(t, out var d)) (TryFirst, TrySecond) = (t.Moves[0].Done ? TryFirst : d.first, d.second);
    }
    /// <summary>Another parking spot for a booked visitor, dropped there by hand.</summary>
    internal void Switch(Trip t, Thing to) { var no = A.Park(t, to); said2 = no ?? $"{t.Name} moved to {A.PlaceName(to)}."; if (no is not null) g.Say(no); Sounds.Play(no is null ? Sound.Place : Sound.Refuse); detailKey = flightsKey = ""; Refresh(); }
    internal void ShowTomorrow() { tomorrow = true; windowKey = ""; Refresh(); }
    internal Vector2 OnPlace(Thing p, double at) => chart!.GetGlobalTransform() * chart.PlaceAt(p, at) * GetViewport().GetScreenTransform().Scale;
    /// <summary>Opens the schedule on the day of this request, ready to try other times.</summary>
    void PickTimeFor(Trip t) { Open(FieldWindow.Schedule); tomorrow = (int)(t.Moves[0].At / 1440) > (int)(A.Now / 1440); PickFlight(t); windowKey = ""; Refresh(); }

    /// <summary>For hands-free runs: tries a flight this many minutes later, and says where a time is on the timeline.</summary>
    internal void Try(Trip t, int later) { PickTimeFor(t); int half = t.Moves[0].Done ? 1 : 0; TryTime(half, (half == 0 ? TryFirst : TrySecond) + later, true); }
    internal Vector2 OnTimeline(Trip t, double at) => chart!.GetGlobalTransform() * chart.Spot(t, at) * GetViewport().GetScreenTransform().Scale;
    internal Vector2 WindowMiddle => windowBox.GetGlobalRect().GetCenter() * GetViewport().GetScreenTransform().Scale;
    internal bool BarAtBottom => bottom.GetGlobalRect().End.Y > root.Size.Y - 20 && bottom.Size.Y < 90;

    /// <summary>Tries a time for one half of the picked flight, or for both. The two halves keep a sensible distance.</summary>
    internal void TryTime(int half, double at, bool both)
    {
        if (Picked is not { } t) return; double step = FieldTuning.SlotStep; at = Math.Round(at / step) * step; bool two = t.Moves.Count > 1;
        double Day(double x) { double d = Math.Floor(x / 1440) * 1440; return d + Math.Clamp(x - d, A.Dawn, A.Dusk); }
        double soonest = Math.Ceiling((A.Now + FieldTuning.MoveNotice) / step) * step; at = Math.Max(Day(at), soonest); double was = half == 0 ? TryFirst : TrySecond;
        if (!two) TryFirst = TrySecond = at;
        else if (both && !t.Moves[0].Done) { double by = at - was; if (TryFirst + by < soonest) by = soonest - TryFirst; TryFirst = Day(TryFirst + by); TrySecond = Math.Max(TryFirst + FieldTuning.ShortestStay, Day(TrySecond + by)); }
        else if (half == 0) { TryFirst = at; TrySecond = Math.Max(TrySecond, at + FieldTuning.ShortestStay); }
        else if (t.Moves[0].Done) TrySecond = at;
        else { TrySecond = Math.Max(at, soonest + FieldTuning.ShortestStay); TryFirst = Math.Min(TryFirst, TrySecond - FieldTuning.ShortestStay); }
        if ((half == 0 ? TryFirst : TrySecond) != was) Sounds.Play(Sound.Tick); FillDetail();
    }
    internal static bool CanMove(Trip t, int half) => t.State != TripState.Over && t.Moves[half] is { Done: false, Started: false } && !(t.Moves[half].Guess && t.Moves[0].Done) && t.Next is { Started: false };

    /// <summary>All there is to say about one landing or takeoff.</summary>
    internal string About(Trip t, Slot m)
    {
        string C(double x) => Planner.Clock(x % 1440); string where = A.Whereabouts(t, m); bool asks = t.State == TripState.Asking;
        string what = m.Done || m.Started && m.From > 0 ? $"{(m.Landing ? "landed" : "took off")} at {C(m.Landing && m.From > 0 ? m.From + m.Lead : m.From > 0 ? m.From : m.At)}" : m.Guess ? $"{(asks ? "would leave" : "leaves")} about {C(m.At)}. The guests call when they are done" : $"{(asks ? m.Landing ? "asks to land" : "asks to take off" : m.Landing ? "lands" : "takes off")} at {C(m.At)}";
        if (m.Started && !m.Done && m.From == 0) what += m.Landing ? ", on the way in" : ", on the way to the runway";
        string taken = m.Guess ? "Nothing holds the runway for it yet" : m.To > 0 ? $"Runway taken {C(m.From)} to {C(m.To)}" : $"Needs the runway {C(m.At - m.Lead)} to {C(m.At + m.Takes)}{(m.Landing ? ", from the final approach on" : "")}";
        var other = t.Moves.Find(x => x != m); string then = other is null ? "" : $"\n{(other.Landing ? t.Visitor ? "Landed" : "Back" : t.Moves[0] == other ? "Took off" : "Leaves")} {(other.Done || t.Moves[0] != other ? "" : "planned ")}{Moment(other.At, m.At)}";
        if (m.HeldBy.Length > 0) then += $"\nMoved from {C(m.HeldFrom)} by the {m.HeldBy}"; else if (!m.Done && !m.Started && A.InTheSky(t, m, m.At) is { } sky) then += "\n" + sky;
        return $"{t.Name} {what}\n{PlaneName(t.Plane)}, {(t.Visitor ? "visitor" : t.MovingIn ? "moving in" : "based here")}{(where.Length > 0 ? ", " + where : "")}\n{taken}{then}";
    }

    void Schedule()
    {
        if (A.Ranges) { BoardWindow(); return; }
        Head("Schedule"); int wide = Wide2; chart = new FieldChart(this, A) { CustomMinimumSize = new(wide - 14, 100) };
        var a = Ui.Button("Today", () => { tomorrow = false; windowKey = ""; Refresh(); }, true); var b = Ui.Button("Tomorrow", () => { tomorrow = true; windowKey = ""; Refresh(); }, true); a.SetPressedNoSignal(!tomorrow); b.SetPressedNoSignal(tomorrow);
        var day = Ui.Button("All 24 hours", () => { fullDay = !fullDay; windowKey = ""; Refresh(); }, true); day.SetPressedNoSignal(fullDay); day.TooltipText = "Show the night too";
        var legend = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.End }; legend.AddThemeConstantOverride("separation", 6);
        foreach (var (c, s) in new[] { (Lands, "Landing"), (Leaves, "Takeoff"), (new Color(1, 1, 1, 0.35f), "Request"), (Ui.Bad, "Conflict") }) { legend.AddChild(new ColorRect { Color = c, CustomMinimumSize = new(12, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }); legend.AddChild(Ui.Text(s + "  ", 13, Ui.Soft)); }
        window.AddChild(Row(a, b, day, legend));
        var scroll = new ScrollContainer { CustomMinimumSize = new(wide, 100), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; scroll.AddChild(chart); window.AddChild(scroll);
        void Fit() { var h = chart!.Need(); if (chart.CustomMinimumSize.Y != h) { chart.CustomMinimumSize = new(wide - 14, h); scroll.CustomMinimumSize = new(wide, MathF.Min(h, root.Size.Y < 850 ? 250 : 330)); windowBox.ResetSize(); } }
        Fit(); windowLive.Add(Fit);
        window.AddChild(Live(windowLive, () => A.Forecast(A.Day + (tomorrow ? 1 : 0)) is { } s ? A.Explain(s) : "Clear weather", 14, Ui.Soft, true, wide));
        detail = new VBoxContainer { CustomMinimumSize = new(wide, 92) }; window.AddChild(detail);
        flightScroll = new ScrollContainer { CustomMinimumSize = new(wide, 146), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; flights = Column(wide - 14); flights.AddThemeConstantOverride("separation", 2); flightScroll.AddChild(flights); window.AddChild(flightScroll);
        detailKey = flightsKey = ""; windowLive.Add(FillDetail); windowLive.Add(FillFlights); FillDetail(); FillFlights();
    }
    int Wide2 => (int)Math.Clamp(root.Size.X - 404 - 48, 700, 1120);
    internal double ShownDay => (Math.Floor(A.Now / 1440) + (tomorrow ? 1 : 0)) * 1440;
    internal bool FullDay => fullDay;

    /// <summary>A small digital clock with a plus above a minus.</summary>
    static Control Stepper(string name, Func<string> text, Action<int> step, List<Action> live, bool on = true)
    {
        var face = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; face.AddThemeStyleboxOverride("panel", Ui.Box(new(0, 0, 0, 0.5f), 10, 2, 7)); var digits = Live(live, text, 22, on ? Ui.Accent : Ui.Soft); face.AddChild(digits);
        var row = Row(Ui.Text(name, 15, Ui.Soft), face); if (!on) return row;
        var keys = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; keys.AddThemeConstantOverride("separation", 2); foreach (var (s, by) in new[] { ("+", 1), ("−", -1) }) { var b = Ui.Button(s, () => { step(by); digits.Text = text(); }); b.Tiny(); b.CustomMinimumSize = new(26, 19); b.Name = (by > 0 ? "Later" : "Earlier") + name.Replace(" ", "").Replace(":", ""); keys.AddChild(b); }
        row.AddChild(keys); return row;
    }

    /// <summary>Under the timeline: the picked flight, the times being tried, and what the pilot would say.</summary>
    void FillDetail()
    {
        if (detail is null || open != FieldWindow.Schedule) return;
        if (Picked is { } gone && (gone.State == TripState.Over || !A.Trips.Contains(gone))) PickFlight(null);
        if (Picked is { } t0 && t0.Next is { } n0 && t0.State != TripState.Over && !Moved) { TryFirst = t0.Moves[0].At; TrySecond = t0.Moves[^1].At; }
        string? Clash(Trip t, bool second) { var m = second ? t.Moves[^1] : t.Moves[0]; double at = second ? TrySecond : TryFirst; if (m.Done) return null; if (A.InTheSky(t, m, at) is { } sky) return at != m.At ? null : t.State == TripState.Asking ? sky : $"{sky} It waits until then unless you move it."; var x = A.Meets(t, m, at); if (x.Count < Math.Max(1, A.Ground.Strips.Count(s => s.CantUse(t.Type) is null && !s.ClosedAt(at)))) return null; var (o, y) = x[0]; return $"{o.Name} {(y.Landing ? "lands" : "takes off")} at {Planner.Clock(y.At % 1440)} and needs the runway too."; }
        string? Tight(Trip t) => t.State == TripState.Over || (Moved ? A.CantPropose(t, TryFirst, TrySecond) : t.State == TripState.Asking ? A.CantApprove(t) : null) is not null ? null : A.Tight(t, TryFirst, TrySecond);
        string key = Picked is not { } k ? "none" : $"{k.Id} {TryFirst} {TrySecond} {k.State} {k.Noes} {k.Next?.Started} {k.Moves[0].Done} {Clash(k, false)} {Clash(k, true)} {Tight(k)} {A.CantPropose(k, TryFirst, TrySecond)} {A.CantApprove(k)}";
        if (key == detailKey) return; detailKey = key; Ui.Clear(detail);
        if (Picked is not { } t) { detail.AddChild(Card(Fixed("Drag a flight or request to try another time, then ask the pilot."))); return; }
        bool asks = t.State == TripState.Asking; var v = Column(Wide2 - 24); v.AddThemeConstantOverride("separation", 5); var cant = Moved ? A.CantPropose(t, TryFirst, TrySecond) : null;
        var name = Ui.Text(t.Name, 18, Ui.Head); name.CustomMinimumSize = new(170, 0); var top = Row(name); top.AddThemeConstantOverride("separation", 14);
        for (int i = 0; i < t.Moves.Count; i++) { int half = i; top.AddChild(Stepper(t.Moves[i].Done ? t.Moves[i].Landing ? "Landed" : "Took off" : t.Moves[i].Landing ? "Lands" : t.Moves[i].Guess ? "Leaves about" : "Takes off", () => Moment(half == 0 ? TryFirst : TrySecond, half == 0 ? A.Now : TryFirst), by => TryTime(half, (half == 0 ? TryFirst : TrySecond) + by * FieldTuning.SlotStep, false), [], CanMove(t, i))); }
        top.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); v.AddChild(top);
        void Say(string s) { g.Say(s); said2 = s; }
        if (Moved)
        {
            var ask = Ui.Main(Ui.Button("Ask pilot", () => { var (yes, words) = A.Propose(t, TryFirst, TrySecond); Say(words); Sounds.Play(yes ? Sound.Place : Sound.Refuse); if (yes || t.State == TripState.Over) PickFlight(t.State == TripState.Over ? null : t); detailKey = flightsKey = ""; Refresh(); })); ask.Disabled = cant is not null || A.Chance(t, TryFirst, TrySecond) <= 0; ask.Name = "AskPilot"; top.AddChild(ask);
            top.AddChild(Ui.Button("Reset", () => { PickFlight(t); FillDetail(); }));
        }
        else if (asks) { var yes = Ui.Main(Ui.Button("Approve", () => { if (g.Did(A.Approve(t))) Say($"{t.Name} is booked."); detailKey = ""; Refresh(); })); yes.Disabled = A.CantApprove(t) is not null; top.AddChild(yes); top.AddChild(Ui.Button("Decline", () => { A.Decline(t); Refresh(); })); }
        else if (!t.Moves.Exists(m => m.Done || m.Started)) { var off = Ui.Danger(Ui.Button("Cancel flight", () => { if (g.Did(A.Cancel(t))) Say($"{t.Name}'s flight is cancelled."); })); off.TooltipText = "Costs goodwill, and more within 3 hours of the flight"; top.AddChild(off); }
        var clash = Clash(t, false) ?? Clash(t, true); double p = A.Chance(t, TryFirst, TrySecond); string first = t.Name.Split(' ')[0];
        string wanted = t.Moves[0].Asked != t.Moves[0].At || t.Moves[^1].Asked != t.Moves[^1].At || Moved ? $"  ·  asked for {string.Join(" to ", t.Moves.Where(m => !m.Done).Select(m => Planner.Clock(m.Asked % 1440)))}" : "";
        var line = Row(); line.AddThemeConstantOverride("separation", 14); void Add(string s, Color c) { var l = Ui.Text(s, 15, c); line.AddChild(l); }
        if (cant is not null) Add(cant, Ui.Bad);
        else if (Moved) Add(p >= 0.995 ? "Will accept" : p <= 0 ? t.Noes > 0 ? "Already refused" : "Will refuse: too far from the times they want" : $"{p * 100:F0}% chance to accept", p >= 0.75 ? Ui.Good : p >= 0.35 ? Ui.Gold : Ui.Bad);
        else if (asks && A.CantApprove(t) is { } no) Add(no, Ui.Bad);
        else Add(asks ? $"Request  ·  {(t.Visitor ? "stay" : "flight")} {Aerodrome.Span(TrySecond - TryFirst)}" : t.Next is { Started: true } ? "Under way" : $"Booked, {A.Whereabouts(t, t.Next ?? t.Moves[^1])}", Ui.Soft);
        if (clash is not null) Add(clash, Ui.Bad); v.AddChild(line); if (Tight(t) is { } tight) v.AddChild(Ui.Text(tight, 15, Ui.Gold));
        v.AddChild(Ui.Text((said2.Length > 0 && !Moved ? said2 : $"{PlaneName(t.Plane)}, {(t.Visitor ? "visitor" : "local")}{(A.Cares(t) is { Length: > 0 } cares ? $"  ·  {cares}" : "")}{wanted}{(asks && t.Noes > 0 ? "  ·  One more no and they leave" : "")}{(t.Moves.Count > 1 && !t.Moves[0].Done ? "  ·  Shift + drag moves both times" : "")}{(Aerodrome.CanSwitch(t) ? "  ·  Drag the parking bar up or down to switch spots" : "")}"), 13, Ui.Soft)); said2 = "";
        detail.AddChild(Card(v));
    }
    string said2 = "";
    VBoxContainer Fixed(string s) { var v = Column(Wide2 - 24); v.CustomMinimumSize = new(Wide2 - 24, 72); v.Alignment = BoxContainer.AlignmentMode.Center; v.AddChild(Wide(s, 15, Ui.Soft, Wide2 - 40)); return v; }

    /// <summary>The same day as a list. What has happened stays, dimmed.</summary>
    void FillFlights()
    {
        if (flights is null || open != FieldWindow.Schedule) return; double from = ShownDay;
        var moves = A.Trips.Where(t => t.State != TripState.Asking && (t.State == TripState.Booked || t.Off.Length > 0 || t.Moves.Exists(m => m.Done))).SelectMany(t => t.Moves.Where(m => m.At >= from && m.At < from + 1440).Select(m => (t, m))).OrderBy(x => x.m.At).ToList();
        string key = from + string.Join(',', moves.Select(x => $"{x.t.Id}{x.m.At}{x.m.Started}{x.m.Done}{x.m.From}{x.t.Off}{x.t.Spot}")) + Picked?.Id; if (key == flightsKey) return; bool fresh = flightsKey.Length == 0 && flights.GetChildCount() == 0; flightsKey = key; Ui.Clear(flights);
        if (moves.Count == 0) flights.AddChild(Ui.Text(tomorrow ? "No flights tomorrow" : "No flights today", 15, Ui.Soft)); int past = 0;
        foreach (var (t, m) in moves)
        {
            bool off = !m.Done && t.State == TripState.Over, over = m.Done || off; if (over) past++;
            var b = Ui.Button("", () => { if (Picked != t) PickFlight(t); FillDetail(); FillFlights(); }, true); b.Slim(4); b.CustomMinimumSize = new(Wide2 - 20, 27); b.SetPressedNoSignal(false); if (Picked == t) b.Rest = new(1, 1, 1, 0.13f); b.On = new(1, 1, 1, 0.16f); b.MouseEntered += () => Pointed = t; b.MouseExited += () => { if (Pointed == t) Pointed = null; };
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; row.SetAnchorsPreset(Control.LayoutPreset.FullRect); row.OffsetLeft = 8; b.AddChild(row);
            void Cell(string s, float w, Color c) { var l = Ui.Text(s, 15, c); l.CustomMinimumSize = new(w, 0); l.ClipText = true; l.VerticalAlignment = VerticalAlignment.Center; l.SizeFlagsVertical = Control.SizeFlags.ExpandFill; l.MouseFilter = Control.MouseFilterEnum.Ignore; row.AddChild(l); }
            string real = m.Done ? Planner.Clock((m.Landing ? m.From + m.Lead : m.From) % 1440) : ""; if (m.From == 0) real = "";
            Cell(Planner.Clock(m.At % 1440), 58, Ui.White); Cell(m.Done ? m.Landing ? "Landed" : "Took off" : m.Landing ? "Lands" : m.Guess ? "About" : "Takes off", 84, m.Landing ? Lands : Leaves); Cell(t.Name, 180, Ui.White); Cell(AircraftType.Get(t.Plane).Model, 90, Ui.Soft); Cell(A.Whereabouts(t, m), 330, Ui.White);
            Cell(off ? $"Cancelled: {t.Off}" : real.Length > 0 ? $"at {real}" : m.Started ? "under way" : m.HeldBy.Length > 0 ? $"moved from {Planner.Clock(m.HeldFrom % 1440)} by the {m.HeldBy}" : !m.Done && A.InTheSky(t, m, m.At) is not null ? "in bad weather, will wait" : t.MovingIn ? "moving in" : "", 300, off ? Ui.Bad : m.HeldBy.Length > 0 || !m.Done && !m.Started && A.InTheSky(t, m, m.At) is not null ? Ui.Gold : Ui.Soft); if (over) row.Modulate = new(1, 1, 1, 0.5f); flights.AddChild(b);
        }
        if (fresh && past > 2) { var s = flightScroll!; Callable.From(() => { if (IsInstanceValid(s)) s.ScrollVertical = (past - 2) * 29; }).CallDeferred(); }
    }
}

/// <summary>One day drawn as bars: when the runway is taken, who is asking for it, and who is parked where. Bars can be dragged.</summary>
public partial class FieldChart : Control
{
    readonly Aerodrome a; readonly FieldHud h; const float Left = 112, RowH = 22, Tall = 30, Top = 22;
    readonly List<(Rect2 r, Trip? t, int half, Func<string> text)> hits = []; (int half, double grab)? drag; bool pressed;
    /// <summary>A parked visit held by its bar. Sideways moves its times, up or down moves it to another spot.</summary>
    (Trip t, Vector2 from, bool lifted)? held; Vector2 mouse; float firstPlace;
    public FieldChart() : this(null!, null!) { }
    public FieldChart(FieldHud h, Aerodrome a) { this.h = h; this.a = a; }
    double From => h.FullDay ? 0 : Math.Min(6 * 60, a.Dawn - 30); double To => h.FullDay ? 1440 : Math.Max(20 * 60, a.Dusk + 30);
    /// <summary>Room under the requests for the times being tried.</summary>
    const float TagRow = 20;
    public float Need() => Top + RowH + Tall * (a.Ground.Strips.Count > 1 ? 1 : 0) + Tall * a.Ground.Strips.Count + Tall + TagRow + RowH * Places().Count() + 8;
    /// <summary>Everywhere planes park, also what builders are still working on.</summary>
    IEnumerable<Thing> Places() => a.Ground.Things.Where(t => t.Parks).Concat(a.Jobs.Where(j => j.Kind == JobKind.Build && j.Thing!.Parks).Select(j => j.Thing!)).OrderBy(t => t.Kind);
    float X(double minute) => Left + (Size.X - Left - 6) * (float)Math.Clamp((minute - h.ShownDay - From) / (To - From), 0, 1);
    double At(float x) => h.ShownDay + From + (x - Left) / (Size.X - Left - 6) * (To - From);

    (Rect2 r, Trip? t, int half, Func<string> text)? Hit(Vector2 p)
    {   // the bar that is nearest, with a little room around thin ones
        var all = hits.Where(x => x.r.GrowIndividual(MathF.Max(2, (12 - x.r.Size.X) / 2), 1, MathF.Max(2, (12 - x.r.Size.X) / 2), 1).HasPoint(p)).ToList(); return all.Count == 0 ? null : all.MinBy(x => (x.t is null ? 1000 : x.half < 0 ? 500 : 0) + MathF.Abs(x.r.GetCenter().X - p.X));
    }
    internal Vector2 Spot(Trip t, double at) => new(X(at), Top + RowH + Tall / 2 + (t.State == TripState.Asking ? Tall * (a.Ground.Strips.Count + (a.Ground.Strips.Count > 1 ? 1 : 0)) : 0));
    /// <summary>What to say about the place under the mouse.</summary>
    public string Under(Vector2 p) => drag is not null || held is { lifted: true } ? "" : Hit(p)?.text() ?? "";

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            if (!b.Pressed)
            {
                if (held is { lifted: true } up && Row(b.Position.Y) is { } to && to.Id != up.t.Spot) h.Switch(up.t, to);
                held = null; drag = null; pressed = false; QueueRedraw(); return;
            }
            pressed = true; var hit = Hit(b.Position); if (hit?.t is not { State: not TripState.Over } t) return;
            if (h.Picked != t) h.PickFlight(t); int half = hit.Value.half < 0 ? 0 : hit.Value.half; bool both = hit.Value.half < 0; if (both && t.Moves[0].Done) { half = 1; both = false; }
            if (FieldHud.CanMove(t, half)) drag = (both ? 2 : half, At(b.Position.X) - (half == 0 ? h.TryFirst : h.TrySecond));
            held = hit.Value.half < 0 && Aerodrome.CanSwitch(t) ? (t, b.Position, false) : null; mouse = b.Position; h.Refresh(); AcceptEvent();
        }
        if (e is InputEventMouseMotion m)
        {
            mouse = m.Position;
            if (held is { } g && pressed)
            {
                if (g.lifted) { QueueRedraw(); AcceptEvent(); return; }
                var way = m.Position - g.from; if (way.Length() < 6) { AcceptEvent(); return; }
                if (MathF.Abs(way.Y) > MathF.Abs(way.X)) { held = (g.t, g.from, true); drag = null; MouseDefaultCursorShape = CursorShape.Drag; QueueRedraw(); AcceptEvent(); return; }
                held = null;
            }
            if (drag is { } d && pressed) { h.TryTime(d.half == 1 ? 1 : 0, At(m.Position.X) - d.grab, d.half == 2 || m.ShiftPressed); AcceptEvent(); return; }
            var hit = Hit(m.Position); h.Pointed = hit?.t; MouseDefaultCursorShape = hit is { t: { State: not TripState.Over } t } && FieldHud.CanMove(t, Math.Max(0, hit.Value.half)) ? CursorShape.Hsize : CursorShape.Arrow;
        }
    }
    /// <summary>The parking place whose row this is.</summary>
    Thing? Row(float y) => y < firstPlace ? null : Places().ElementAtOrDefault((int)((y - firstPlace) / RowH));
    /// <summary>For the control check: the middle of a parking place's row, on screen, at this time.</summary>
    internal Vector2 PlaceAt(Thing p, double at) => new(X(at), firstPlace + RowH * (Places().ToList().IndexOf(p) + 0.5f));
    public override void _Process(double delta)
    {   // near the edge of the window the list scrolls along
        if (held is not { lifted: true } || GetParent() is not ScrollContainer s) return; float y = s.GetLocalMousePosition().Y, by = y < 24 ? -1 : y > s.Size.Y - 24 ? 1 : 0;
        if (by != 0) { s.ScrollVertical += (int)MathF.Round(by * MathF.Max(1, (float)delta * 260)); mouse = GetLocalMousePosition(); QueueRedraw(); }
    }
    public override void _Notification(int what) { if (what == NotificationMouseExit && h is not null) h.Pointed = null; }

    public override void _Draw()
    {
        hits.Clear(); var font = Ui.Font; double day = h.ShownDay; float y = Top; Color land = new("7fb8ee"), go = new("eec07a"), closed = new("8a3b34");
        DrawRect(new(Left, y, Size.X - Left - 6, Size.Y - y - 6), Ui.Well);
        foreach (var (f, t) in new[] { (From, (double)a.Dawn), (a.Dusk, To) }) DrawRect(new(X(day + f), y, X(day + t) - X(day + f), Size.Y - y - 6), new(0.16f, 0.2f, 0.36f, 0.6f));
        for (int q = (int)Math.Ceiling(From / 60); q <= To / 60; q++) { float x = X(day + q * 60); DrawLine(new(x, y), new(x, Size.Y - 6), new(1, 1, 1, q % 2 == 0 ? 0.09f : 0.04f)); if (q % 2 == 0 || !h.FullDay) DrawString(font, new(x - 8, 15), $"{q}", HorizontalAlignment.Left, -1, 13, Ui.Soft); }
        void Name(string s, float tall) => DrawString(font, new(0, y + tall / 2 + 5), s, HorizontalAlignment.Left, Left - 6, 13, Ui.Soft);
        bool Seen(double f, double t) => t > day + From && f < day + To;
        void Plain(double f, double t, Color c, string s, Func<string> text) { if (!Seen(f, t)) return; var r = new Rect2(X(f), y + 3, MathF.Max(3, X(t) - X(f)), RowH - 6); DrawRect(r, c); hits.Add((r, null, 0, text)); if (r.Size.X > 30) DrawString(font, new(r.Position.X + 5, y + 16), s, HorizontalAlignment.Left, r.Size.X - 7, 12, Ui.Ink); }
        // The forecast: a named bar on top, and its color faintly over everything below it.
        Name("Weather", RowH); var spell = a.Forecast((int)(day / 1440) + 1);
        if (spell is { } sky && Seen(sky.From, sky.To)) { var c = Tone(sky.Kind); DrawRect(new(X(sky.From), y, X(sky.To) - X(sky.From), Size.Y - y - 6), c with { A = 0.16f }); Plain(sky.From, sky.To, c, sky.Kind == SkyKind.Wind ? $"Wind, {sky.Knots} knots" : char.ToUpper(sky.Word[0]) + sky.Word[1..], () => a.Explain(sky)); }
        else DrawString(font, new(Left + 6, y + 16), "Clear", HorizontalAlignment.Left, -1, 12, Ui.Soft);
        y += RowH;
        // A landing or takeoff: the lighter part is the final approach, when the runway has to be clear already.
        Rect2? Move(Trip t, Slot m, double at, float height, bool ghost)
        {
            double f = m.From > 0 ? m.From : at - m.Lead, e = m.To > 0 ? m.To : m.From > 0 ? Math.Max(a.Now, at + m.Takes) : at + m.Takes; if (!Seen(f, e)) return null; var c = m.Landing ? land : go; bool asks = t.State == TripState.Asking;
            if (m.Guess) { var q = new Rect2(X(f), y + 4, MathF.Max(5, X(e) - X(f)), height); for (float d = 0; d < height; d += 6) DrawRect(new(q.Position.X, q.Position.Y + d, q.Size.X, 3), c with { A = ghost ? 0.2f : 0.55f }); if ((t == h.Pointed || t == h.Picked) && !ghost) DrawRect(q.Grow(2), Colors.White, false, 1); return q; }
            var r = new Rect2(X(f), y + 4, MathF.Max(4, X(e) - X(f)), height); float dim = m.Done ? 0.32f : ghost ? 0.35f : 1, mid = X(at);
            if (asks) { DrawRect(r, c with { A = 0.28f * dim }); DrawRect(r, Colors.White with { A = 0.75f * dim }, false, 1); }
            else { if (m.Landing && !m.Done && mid > r.Position.X) { DrawRect(new(r.Position, mid - r.Position.X, height), c with { A = 0.5f * dim }); DrawRect(new(mid, r.Position.Y, r.End.X - mid, height), c with { A = dim }); } else DrawRect(r, c with { A = dim }); }
            if (!m.Done && a.WetGap(m, at) is > 0 and var wet) DrawRect(new(r.End.X, r.Position.Y + height / 2 - 1, X(e + wet) - r.End.X, 2), c with { A = 0.7f * dim });      // room to leave in the rain
            if ((t == h.Pointed || t == h.Picked) && !ghost) DrawRect(r.Grow(2), Colors.White, false, 2); return r;
        }
        void Link(Rect2? p, Rect2? q, float at) { if (p is { } l && q is { } s && s.Position.X > l.End.X) DrawLine(new(l.End.X + 2, at), new(s.Position.X - 2, at), new(1, 1, 1, 0.45f), 1); }
        void Lane(bool asks)
        {
            foreach (var t in a.Trips.Where(t => asks ? t.State == TripState.Asking : t.State == TripState.Booked || t.Moves.Exists(m => m.Done)))
            {
                bool trying = h.Draft(t) is not null; var rs = new Rect2?[2];
                for (int i = 0; i < t.Moves.Count; i++) { var m = t.Moves[i]; if (!m.Done && t.State == TripState.Over) continue; int half = i; rs[i] = Move(t, m, m.At, Tall - 10, trying && !m.Done); if (rs[i] is { } r) hits.Add((r, t, half, () => h.About(t, m))); }
                if (t == h.Pointed || t == h.Picked && !trying) Link(rs[0], rs[1], y + Tall / 2 - 1);
            }
            foreach (var p in h.Drafted.Where(p => (p.State == TripState.Asking) == asks))
            {   // the times being tried
                var rs = new Rect2?[2];
                for (int i = 0; i < p.Moves.Count; i++)
                {
                    var m = p.Moves[i]; if (m.Done) continue; var d = h.Draft(p)!.Value; double at = i == 0 ? d.first : d.second; if (Move(p, m, at, Tall - 10, false) is not { } r) continue; rs[i] = r; hits.Add((r, p, i, () => h.About(p, m)));
                    bool bad = a.Meets(p, m, at).Count > 0 || a.InTheSky(p, m, at) is not null; DrawRect(r.Grow(2), bad ? Ui.Bad : Ui.Accent, false, 2); tags.Add((new(r.GetCenter().X, asks ? y + Tall + 5 : y - 6), Planner.Clock(at % 1440), bad ? Ui.Bad : Ui.White));
                }
                Link(rs[0], rs[1], y + Tall / 2 - 1);
            }
        }
        tags.Clear(); bool several = a.Ground.Strips.Count > 1;
        void Overlaps()
        {   // where more flights need a runway than there are
            var all = a.Trips.Where(t => t.State == TripState.Booked).SelectMany(t => t.Moves.Where(m => !m.Done && !m.Guess).Select((m) => (f: At2(t, m) - m.Lead, e: At2(t, m) + m.Takes, wet: a.WetGap(m, At2(t, m)), m.Landing))).OrderBy(x => x.f).ToList(); int runways = a.Ground.Strips.Count;
            for (int i = 0; i < all.Count; i++) { var later = all.Skip(i + 1).Where(x => x.f < all[i].e + (x.Landing ? all[i].wet : 0)).ToList(); if (later.Count < runways || runways == 0) continue; double f = later[runways - 1].f, e = Math.Max(f, Math.Min(all[i].e + all[i].wet, later[runways - 1].e)); if (Seen(f, e)) DrawRect(new(X(f), y + Tall - 7, MathF.Max(3, X(e) - X(f)), 4), Ui.Bad); }
        }
        double At2(Trip t, Slot m) => h.Draft(t) is { } d ? m == t.Moves[0] ? d.first : d.second : m.At;
        void Shut(Strip s) { if (s.Closed == Closure.From) Plain(Math.Max(s.ClosedFrom, day), day + 1440, closed, "closed", () => $"{s.Name} is closed"); if (s.Closed == Closure.Nights) { Plain(day, day + s.WorkTo, closed, "work", () => "Runway work"); Plain(day + s.WorkFrom, day + 1440, closed, "work", () => "Runway work"); } }
        // Planes pick a free runway when the time comes, so with several runways the flights get a row of their own.
        if (several) { Name("Flights", Tall); Lane(false); Overlaps(); y += Tall; }
        foreach (var s in a.Ground.Strips) { Name(s.Name, Tall); Shut(s); if (!several) { Lane(false); Overlaps(); } y += Tall; }
        Name("Requests", Tall); Lane(true); y += Tall + TagRow;
        firstPlace = y;
        foreach (var p in Places())
        {
            Name(a.PlaceName(p).Replace("Small h", "H"), RowH); string place = a.PlaceName(p);
            if (!a.Ground.Things.Contains(p)) { double ready = a.ReadyAt(a.Jobs.Find(j => j.Thing == p)!); if (Seen(day, ready)) Plain(day, ready, new("6f6a4a"), "being built", () => $"{place}: ready {a.When(ready)} at the earliest"); }
            if (a.Pilots.Find(x => x.Id == p.Pilot) is { } owner)
            {
                Plain(day, day + 1440, new("5d7a68"), owner.Name, () => $"{place}: leased to {owner.Name}");
                foreach (var t in a.Trips.Where(t => t.Pilot == owner.Id && t.Moves.Count > 1 && (t.State == TripState.Booked || t.Moves[0].Done)))
                { double f = t.Moves[0].Done && t.Moves[0].From > 0 ? t.Moves[0].From : At2(t, t.Moves[0]), e = At2(t, t.Moves[1]); if (!Seen(f, e)) continue; var r = new Rect2(X(f), y + 3, X(e) - X(f), RowH - 6); DrawRect(r, new(0.1f, 0.14f, 0.13f, 0.72f)); DrawString(font, new(r.Position.X + 5, y + 16), "away", HorizontalAlignment.Left, r.Size.X - 6, 12, Ui.Soft); hits.Add((r, t, -1, () => $"{owner.Name} is away flying, {Planner.Clock(f % 1440)} to {Planner.Clock(e % 1440)}")); }
            }
            else foreach (var t in a.Trips.Where(t => t.Spot == p.Id && t.Moves.Count > 1 && t.Visitor && (t.State == TripState.Booked || t.Moves[0].Done)))
            {
                double f = At2(t, t.Moves[0]), e = t.Moves[1].Done && t.Moves[1].From > 0 ? t.Moves[1].From : At2(t, t.Moves[1]); if (!Seen(f, e)) continue; bool lit = t == h.Pointed || t == h.Picked;
                Plain(f, e, new Color("b79be0") with { A = t.State == TripState.Over ? 0.35f : 1 }, t.Name, () => ""); var r = hits[^1].r; hits[^1] = (r, t, -1, () => $"{t.Name} parks at {place}\n{h.Moments(f, e)}"); if (lit) DrawRect(r.Grow(1), Colors.White, false, 2);
            }
            y += RowH;
        }
        if (held is { lifted: true } up)
        {   // the visit in hand, on the row it would go to
            var t = up.t; double f = t.Moves[0].At, e = t.Moves[^1].At; if (Row(mouse.Y) is { } to)
            {
                bool same = to.Id == t.Spot; var no = same ? null : a.CantPark(t, to); var warn = same || no is not null ? null : a.TightAt(t, to); var c = no is not null ? Ui.Bad : warn is not null ? Ui.Gold : Ui.Accent;
                var r = new Rect2(X(f), firstPlace + RowH * Places().ToList().IndexOf(to) + 2, MathF.Max(6, X(e) - X(f)), RowH - 4); DrawRect(r, c with { A = 0.45f }); DrawRect(r.Grow(1), c, false, 2); DrawString(font, new(r.Position.X + 5, r.Position.Y + 14), t.Name, HorizontalAlignment.Left, r.Size.X - 7, 12, Ui.White);
                string said = no ?? (warn is not null ? $"{a.PlaceName(to)}: tight" : a.PlaceName(to)); float half = Ui.Strong.GetStringSize(said, fontSize: 13).X / 2 + 14; Ui.Pill(this, new(Math.Clamp(mouse.X, Left + half, Size.X - half - 4), r.Position.Y > firstPlace + RowH * 1.5f ? r.Position.Y - 15 : r.End.Y + 15), said, c, 13);
            }
        }
        if (a.Now >= day + From && a.Now < day + To) { float x = X(a.Now); DrawLine(new(x, 18), new(x, Size.Y - 6), Ui.Gold, 2); }
        var put = new List<Vector2>();
        foreach (var (at, text, c) in tags.OrderBy(t => t.at.X))
        {
            var p = new Vector2(MathF.Min(at.X, Size.X - 34), MathF.Max(12, at.Y)); if (put.FindLast(o => MathF.Abs(o.Y - p.Y) < 5) is { Y: > 0 } o && p.X - o.X < 58) p.X = o.X + 58;      // side by side, never on top of each other
            put.Add(p); Ui.Pill(this, p, text, c, 13);
        }
    }
    readonly List<(Vector2 at, string text, Color c)> tags = [];
    internal static Color Tone(SkyKind k) => k switch { SkyKind.Fog => new("cdd5da"), SkyKind.Rain => new("6b86d6"), SkyKind.Wind => new("7fcfae"), _ => new("e3d45c") };
}

/// <summary>Today at a glance, always in view: when the runway is taken, what is being asked for, and where in the day it is. A click opens the schedule.</summary>
public partial class TodayStrip : Control
{
    readonly Aerodrome a; readonly FieldHud h; readonly Action open; public Trip? Look; float From => Math.Min(6 * 60, a.Dawn - 30); float To => Math.Max(20 * 60, a.Dusk + 30);
    readonly List<(Rect2 r, Trip t, Slot m)> hits = []; (Rect2 r, Spell s)? sky;
    public TodayStrip() : this(null!, null!, () => { }) { }
    public TodayStrip(FieldHud h, Aerodrome a, Action open) { this.h = h; this.a = a; this.open = open; MouseDefaultCursorShape = CursorShape.PointingHand; }
    public override void _GuiInput(InputEvent e) { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { open(); AcceptEvent(); } }
    /// <summary>How far along the strip a time is.</summary>
    public float PlaceOf(double at) => 10 + (Size.X - 20) * (float)Math.Clamp((at - Math.Floor(a.Now / 1440) * 1440 - From) / (To - From), 0, 1);
    int drawn;
    public override void _Process(double delta)
    {   // drawn again only when the clock moved or a flight changed
        var h = new HashCode(); h.Add(a.Ticks); h.Add(Size); h.Add(Look?.Id); foreach (var s in a.Ground.Strips) { h.Add(s.Closed); h.Add(s.ClosedFrom); }
        foreach (var t in a.Trips) { h.Add(t.Id); h.Add(t.State); foreach (var m in t.Moves) { h.Add(m.At); h.Add(m.Lead); h.Add(m.Takes); h.Add(m.From); h.Add(m.To); h.Add(m.Done); } }
        int now = h.ToHashCode(); if (now != drawn) { drawn = now; QueueRedraw(); }
    }
    public string Under(Vector2 p)
    {
        var near = hits.Where(x => x.r.Grow(4).HasPoint(p)).ToList(); if (near.Count > 0) { var (_, t, m) = near.MinBy(x => MathF.Abs(x.r.GetCenter().X - p.X)); return h.About(t, m); }
        if (sky is { } b && b.r.HasPoint(p)) return a.Explain(b.s);
        return "Blue: landing. Orange: takeoff. White: request.\nClick to open Schedule.";
    }
    public override void _Draw()
    {
        if (Size.X < 100) return; hits.Clear(); var font = Ui.Font; double day = Math.Floor(a.Now / 1440) * 1440; const float pad = 10; float w = Size.X - pad * 2; float X(double at) => pad + w * (float)Math.Clamp((at - day - From) / (To - From), 0, 1);
        DrawStyleBox(Ui.Theme.GetStylebox("panel", "PanelContainer"), new(0, 0, Size.X, Size.Y)); DrawRect(new(pad, 18, w, 15), Ui.Well);
        foreach (var (f, t) in new[] { (From, (float)a.Dawn), (a.Dusk, To) }) DrawRect(new(X(day + f), 18, X(day + t) - X(day + f), 15), new(0.2f, 0.25f, 0.45f, 0.7f));
        sky = null; if (a.Forecast(a.Day) is { } s) { var r = new Rect2(X(s.From), 17, X(s.To) - X(s.From), 22); var c = FieldChart.Tone(s.Kind); sky = (r, s); DrawRect(new(r.Position.X, 18, r.Size.X, 15), c with { A = 0.4f }); DrawRect(new(r.Position.X, 35, r.Size.X, 3), c); }
        for (int h = (int)MathF.Ceiling(From / 60); h <= To / 60; h += 1) { float x = X(day + h * 60); DrawLine(new(x, 18), new(x, 33), new(1, 1, 1, 0.10f)); if (h % 2 == 0) DrawString(font, new(Math.Clamp(x - 8, 4, Size.X - 22), 14), $"{h}", HorizontalAlignment.Left, -1, 12, Ui.Soft); }
        if (a.Ground.Strips.TrueForAll(s => s.ClosedAt(a.Now) && s.Closed == Closure.From)) DrawRect(new(X(a.Now), 18, X(day + To) - X(a.Now), 15), new("8a3b34"));
        foreach (var t in a.Trips) foreach (var m in t.Moves)
        {
            if (t.State == TripState.Over && !m.Done || m.Guess) continue; double f = m.From > 0 ? m.From : m.At - m.Lead, e = m.To > 0 ? m.To : m.At + m.Takes;
            if (e < day + From || f > day + To) continue; var c = m.Landing ? new Color("7fb8ee") : new Color("eec07a"); var r = new Rect2(X(f), 19, MathF.Max(4, X(e) - X(f)), 13); hits.Add((r, t, m)); bool lit = t == Look;
            if (t.State != TripState.Asking) { DrawRect(r, m.Done ? c with { A = 0.3f } : c); if (lit) DrawRect(r.Grow(2), Colors.White, false, 2); } else { DrawRect(r, lit ? Colors.White : new(1, 1, 1, 0.18f)); DrawRect(r.Grow(lit ? 2 : 0), Colors.White, false, lit ? 2 : 1); }
        }
        float now = X(a.Now); DrawLine(new(now, 15), new(now, 36), Ui.Gold, 2); DrawColoredPolygon([new(now - 5, 11), new(now + 5, 11), new(now, 17)], Ui.Gold);
    }
}

/// <summary>A thin bar that burns down until a request runs out, and turns yellow and then red.</summary>
public partial class Fuse : Control
{
    readonly Func<float> left; public Fuse() : this(() => 1) { }
    public Fuse(Func<float> left) { this.left = left; CustomMinimumSize = new(0, 5); MouseFilter = MouseFilterEnum.Ignore; }
    float drawn = -1; public override void _Process(double delta) { float f = left(); if (f != drawn || f <= 0.2f) { drawn = f; QueueRedraw(); } }      // a new size draws it again by itself
    public override void _Draw()
    {
        float f = Math.Clamp(left(), 0, 1); var c = f > 0.5f ? Ui.Accent : f > 0.2f ? Ui.Gold : Ui.Bad; if (f <= 0.2f) c = c with { A = 0.65f + 0.35f * MathF.Sin(Time.GetTicksMsec() * 0.009f) };
        DrawStyleBox(back, new(0, 0, Size.X, Size.Y)); if (f * Size.X > 2) { fill.BgColor = c; DrawStyleBox(fill, new(0, 0, Size.X * f, Size.Y)); }
    }
    static readonly StyleBoxFlat back = Ui.Box(new(1, 1, 1, 0.1f), 0, 0, 2); readonly StyleBoxFlat fill = Ui.Box(Ui.Accent, 0, 0, 2);
}
