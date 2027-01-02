using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AirportSim;
using Godot;

namespace AirportGame;

// The trial of booking inside time ranges: a board on which visits are blocks. A block goes anywhere in its range, and the others slide aside.

public partial class FieldHud
{
    internal RangeBoard? Board;
    string PlannedKey() { if (!A.Ranges) return ""; var p = A.Asking.Where(t => t.Planned).ToList(); return p.Count == 0 ? "" : $"{p.Count} {p[0].Deadline} "; }

    void RangeWelcome()
    {
        Head(A.FullName, "A trial. Your airfield is filling up, and pilots now give you a time range instead of a fixed time.");
        Line("Plan", Ui.Head, 17); Line("Drag requests onto your 3 tie-downs, anywhere in their range. Visits that are already there slide aside if they can. Short stays pay more for their time, and some requests won't fit.");
        Line("Best time", Ui.Head, 17); Line("Gold marks the time a pilot pays more for. Outside the range you can go up to an hour further, for half the landing fee.");
        Line("The day", Ui.Head, 17); Line("Plans change: some visitors run late, and some call from the air and pay double. Requests for tomorrow come in the afternoon.");
        window.AddChild(Row(Ui.Main(Ui.Button("Plan today", () => Open(FieldWindow.Schedule))), Ui.Button("Later", () => Close())));
    }

    void CompareWelcome()
    {
        Head(A.FullName, "The airfield of the time range trial, with today's scheduling. Play it to compare the two.");
        Line("Requests", Ui.Head, 17); Line("Pilots ask for exact times. Approve, decline or reschedule them on the right. Your 3 tie-downs are for visitors, and the front desk books the locals.");
        window.AddChild(Row(Ui.Main(Ui.Button("Start", () => { Close(); g.SetSpeed(1); })), Ui.Button("Stay paused", () => Close())));
    }

    /// <summary>One card for everybody who wants to come tomorrow, so they don't crowd out the ones who want to come now.</summary>
    void FillPlanned()
    {
        if (!A.Ranges || g.Designing) return; var all = A.Asking.Where(t => t.Planned).ToList(); if (all.Count == 0) return; bool now = (int)(all[0].Moves[0].At / 1440) == (int)(A.Now / 1440);
        var v = Column(326); v.AddThemeConstantOverride("separation", 4); var head = Ui.Text(now ? "Today" : "Tomorrow", 16); head.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; double until = all[0].Deadline;
        v.AddChild(Row(head, Live(rightLive, () => $"{Aerodrome.Span(Math.Max(0, until - A.Now))} left", 13, Ui.Soft)));
        v.AddChild(Wide($"{all.Count} {(all.Count == 1 ? "request" : "requests")}, answer by {Planner.Clock(until % 1440)}", 14, Ui.Soft, 326));
        var b = Ui.Main(Ui.Button(now ? "Plan today" : "Plan tomorrow", () => { Open(FieldWindow.Schedule); tomorrow = !now; windowKey = ""; Refresh(); })); b.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin; v.AddChild(b); right.AddChild(Card(v));
    }

    internal static string Range(Trip t) => $"between {Planner.Clock(t.Early % 1440)} and {Planner.Clock(t.Late % 1440)}";
    /// <summary>"45 min", or for somebody who sleeps over "1 night, 15 h".</summary>
    static string Stay(Trip t) => t.Nights > 0 ? $"1 night, {Aerodrome.Span(t.Length)}" : Aerodrome.Span(t.Length);
    Control RangedRequest(Trip t)
    {
        var v = Column(326); v.AddThemeConstantOverride("separation", 4); var name = Ui.Text(t.Name, 16); name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; double given = t.Deadline - t.Asked;
        v.AddChild(Row(name, Live(rightLive, () => $"{Aerodrome.Span(Math.Max(0, t.Deadline - A.Now))} left", 13, Ui.Soft))); v.AddChild(new Fuse(() => (float)((t.Deadline - A.Now) / given)));
        v.AddChild(Wide($"{(t.DropIn ? "Drop-in, pays double" : t.Visitor ? "Visitor" : "Local")}  ·  {PlaneName(t.Plane)}", 14, t.DropIn ? Ui.Gold : Ui.Soft, 326));
        bool other = (int)(t.Early / 1440) != (int)(A.Now / 1440); v.AddChild(Wide($"{(t.Visitor ? "Land" : "Take off")} {(other ? "tomorrow " : "")}{Range(t)}", 16, Ui.White, 326));
        v.AddChild(Wide($"{(t.Visitor ? "Stay" : "Flight")}: {Stay(t)}", 14, Ui.Soft, 326)); if (t.Best > 0) v.AddChild(Wide($"Best time {Planner.Clock(t.Best % 1440)}: {Ui.Money(A.LandingPay(t, t.Best) - t.Type.LandingFee)} more", 14, Ui.Gold, 326));
        v.AddChild(Wide(Ui.Money(A.WorthAt(t, t.Best > 0 ? t.Best : t.Early)) + (t.Best > 0 ? " at the best time" : ""), 14, Ui.Good, 326)); var fits = Wide("", 14, Ui.Soft, 326); v.AddChild(fits);
        var place = Ui.Main(Ui.Button("Find a place", () => { Open(FieldWindow.Schedule); tomorrow = (int)(t.Moves[0].At / 1440) > (int)(A.Now / 1440); windowKey = ""; Refresh(); if (Board is { } b) b.Picked = t; })); var no = Ui.Button("Decline", () => { A.Decline(t); Refresh(); }); v.AddChild(Row(place, no));
        string seen = ""; void Update()
        {   // worked out again only when something on the board has changed, or once in a while as time passes
            if (t.State != TripState.Asking) return; string now = $"{(int)(A.Now / 5)} " + string.Join(',', A.Trips.Where(o => o.State == TripState.Booked).Select(o => $"{o.Id}{o.Spot}{o.Moves[0].At}")); if (now == seen) return; seen = now;
            int drags = A.Drags(t); fits.Text = drags switch { 0 => "Fits", 1 => "Fits if others slide aside", 2 => "Fits if one visit moves elsewhere first", _ => A.OneDrag(t, outside: true) is not null ? "Full. Fits outside the range, for half the landing fee" : "Full" }; fits.LabelSettings.FontColor = drags == 0 ? Ui.Good : drags < 3 ? Ui.Gold : Ui.Bad;
        }
        Update(); rightLive.Add(Update); var card = Card(v); cards.Add((card, t)); return card;
    }

    void BoardWindow()
    {
        Head("Schedule"); int wide = Wide2; Board = new RangeBoard(this, A) { CustomMinimumSize = new(wide, 100) };
        var a = Ui.Button("Today", () => { tomorrow = false; windowKey = ""; Refresh(); }, true); var b = Ui.Button("Tomorrow", () => { tomorrow = true; windowKey = ""; Refresh(); }, true); a.SetPressedNoSignal(!tomorrow); b.SetPressedNoSignal(tomorrow);
        var total = Live(windowLive, () => { double from = ShownDay; var day = A.Trips.Where(t => t.Visitor && (t.State == TripState.Booked || t.Moves[0].Done) && t.Moves[0].At >= from && t.Moves[0].At < from + 1440).ToList(); int stay = A.Trips.Count(t => t.Visitor && (t.State == TripState.Booked || t.Moves[0].Done) && t.Moves[0].At < from && t.Moves[^1].At > from); return $"{(stay > 0 ? $"{stay} from the night before  ·  " : "")}{day.Count} {(day.Count == 1 ? "visit" : "visits")}  ·  {Ui.Money(day.Sum(t => A.WorthAt(t, t.Moves[0].At)))}"; }, 16, Ui.Good); total.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; total.HorizontalAlignment = HorizontalAlignment.Right;
        window.AddChild(Row(a, b, total)); var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; scroll.AddChild(Board); window.AddChild(scroll);
        void Fit() { float h = Board!.Need(), most = root.Size.Y - 360; if (Board.CustomMinimumSize.Y == h && scroll.CustomMinimumSize.Y == MathF.Min(h, most)) return; Board.CustomMinimumSize = new(wide, h); scroll.CustomMinimumSize = new(wide, MathF.Min(h, most)); windowBox.ResetSize(); } Fit(); windowLive.Add(Fit);
        var about = Row(); about.CustomMinimumSize = new(wide, 34); window.AddChild(about); string shown = "-";
        void About()
        {
            var t = Board!.Shown; if (t is not null && (t.State == TripState.Over || !A.Trips.Contains(t))) t = null; bool can = t is { State: TripState.Booked } && !t.Moves.Exists(m => m.Done || m.Started);
            string text = t is null ? Board.AnyAsking ? "Drag a request onto a tie-down" : "" : string.Join("  ·  ", new[] { t.Name, PlaneName(t.Plane), t.Ranged && !t.Outside ? $"{(t.Visitor ? "lands" : "takes off")} {Range(t)}" : $"{(t.Visitor ? "lands" : "takes off")} {Planner.Clock(t.Moves[0].At % 1440)}", $"{(t.Visitor ? "stays" : "flies")} {Stay(t)}", t.Best > 0 ? $"best time {Planner.Clock(t.Best % 1440)}" : "", Ui.Money(A.WorthAt(t, t.Moves[0].At)), t.RunsLate > 0 ? $"{t.RunsLate} min late" : "" }.Where(s => s.Length > 0));
            string key = text + can + t?.State + (t is not null && A.CanUnbook(t)); if (key == shown) return; shown = key; Ui.Clear(about); var l = Ui.Text(text, 15, t is null ? Ui.Soft : Ui.White); l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; l.ClipText = true; about.AddChild(l); if (t is null) return;
            if (t.State == TripState.Asking) about.AddChild(Ui.Button("Decline", () => { A.Decline(t); Board!.Picked = null; Refresh(); }));
            else if (A.CanUnbook(t)) about.AddChild(Ui.Button("Take out", () => { A.Unbook(t); Refresh(); }));
            else if (can) { var off = Ui.Danger(Ui.Button("Cancel flight", () => { if (g.Did(A.Cancel(t))) Board!.Picked = null; Refresh(); })); off.TooltipText = "Costs goodwill, and more within 3 hours of the flight"; about.AddChild(off); }
        }
        About(); windowLive.Add(About);
    }
    internal void Dropped(Trip t, string? no, float gain, bool best) { if (no is null) Sounds.Play(Sound.Place, best ? 1.25f : 1); else { Sounds.Play(Sound.Refuse); g.Say(no); } if (no is null && gain != 0) g.Say($"{t.Name}: {(gain > 0 ? "+" : "")}{Ui.Money(gain)}"); Refresh(); }
}

/// <summary>A day of visits as blocks on the tie-downs, with the requests below them. Dragging shows at once what slides aside and what it pays.</summary>
public partial class RangeBoard : Control
{
    readonly Aerodrome a; readonly FieldHud h; const float Left = 112, Tall = 36, Lane = 26, Slim = 30, Top = 22, Gap = 10;
    public RangeBoard() : this(null!, null!) { }
    public RangeBoard(FieldHud h, Aerodrome a) { this.h = h; this.a = a; MouseDefaultCursorShape = CursorShape.Arrow; }

    public Trip? Picked; Trip? over, held; double grab; Vector2 mouse, pressed; bool lifted;
    /// <summary>What would happen if the block were dropped now.</summary>
    List<Put>? plan; string why = ""; double first; int spot; bool back; string planKey = "";
    readonly List<(Rect2 r, Trip t)> hits = [];
    /// <summary>Where blocks are drawn. They glide to where they belong.</summary>
    readonly Dictionary<int, (double first, float y)> drawn = [];
    public Trip? Shown => held ?? over ?? Picked;

    static double From => 6 * 60; double To => Math.Max(20 * 60, a.Dusk + 30);
    float X(double minute) => Left + (Size.X - Left - 8) * (float)Math.Clamp((minute - h.ShownDay - From) / (To - From), 0, 1);
    double At(float x) => h.ShownDay + From + (x - Left) / (Size.X - Left - 8) * (To - From);
    bool Seen(double from, double to) => to > h.ShownDay + From && from < h.ShownDay + To;

    /// <summary>The places visitors can use, also those the builders are still working on.</summary>
    List<Thing> Spots() => [.. a.Ground.Things.Where(t => t.Kind == ThingKind.TieDown && t.Pilot == 0), .. a.Jobs.Where(j => j.Kind == JobKind.Build && j.Thing!.Kind == ThingKind.TieDown).Select(j => j.Thing!)];
    List<Trip> Tray() => [.. a.Asking.Where(t => !t.Jet && Seen(t.Early, t.Late + 1)).OrderBy(t => t.Early).ThenBy(t => t.Id)];
    public bool AnyAsking => Tray().Count > 0;
    /// <summary>Visitors whose tie-down is gone. They get a row of their own, so they can be dragged to another.</summary>
    bool Homeless(Trip t) => t.Visitor && t.State == TripState.Booked && !t.Moves[0].Done && a.Spot(t.Spot) is null;
    int Rows => Spots().Count + (a.Trips.Exists(Homeless) ? 1 : 0);
    float TrayTop => Top + Tall * Rows + Lane + Gap;
    public float Need() => TrayTop + Slim * Math.Max(3, Tray().Count) + 8;
    internal Vector2 OnSpot(int place, double at) => new(X(at), Top + Tall * (Spots().FindIndex(s => s.Id == place) + 0.5f));
    internal Vector2 InTray(Trip t) => new(X(t.Moves[0].At) + 8, TrayTop + Slim * (Tray().IndexOf(t) + 0.5f));
    internal Vector2 BlockOf(Trip t) => hits.Find(x => x.t == t).r.GetCenter();

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            if (b.Pressed)
            {
                mouse = pressed = b.Position; lifted = false; var hit = hits.FindLast(x => x.r.Grow(2).HasPoint(b.Position)).t; Picked = hit;
                if (hit is not null && Movable(hit)) { held = hit; grab = At(b.Position.X) - hit.Moves[0].At; planKey = ""; }
            }
            else if (held is { } t)
            {
                if (lifted) { Plan(t); if (back) { a.Unbook(t); h.Dropped(t, null, 0, false); } else if (spot != 0) { float was = (float)(plan is null ? 0 : a.Gain(plan)); bool asks = t.State == TripState.Asking; var no = plan is null ? why : a.Carry(plan); h.Dropped(t, no, asks ? a.WorthAt(t, t.Moves[0].At) : was, t.AtBest(t.Moves[0].At)); } }
                held = null; plan = null; lifted = false; planKey = "";
            }
            AcceptEvent();
        }
        if (e is InputEventMouseMotion m)
        {
            mouse = m.Position; if (held is not null && !lifted && (mouse - pressed).Length() > 5) { lifted = true; Sounds.Play(Sound.Tick); }
            over = held is null ? hits.FindLast(x => x.r.Grow(2).HasPoint(mouse)).t : null; MouseDefaultCursorShape = held is not null ? CursorShape.Drag : over is not null && Movable(over) ? CursorShape.PointingHand : CursorShape.Arrow; AcceptEvent();
        }
    }
    public override void _Notification(int what) { if (what == NotificationMouseExit) over = null; }
    bool Movable(Trip t) => t.State != TripState.Over && t.Ranged && !t.Moves[0].Done && !t.Moves[0].Started;

    /// <summary>Works out where the held block would go: near the mouse, kept inside its range until it's pulled well past the end, and drawn to the best time.</summary>
    void Plan(Trip t)
    {
        double want = At(mouse.X) - grab; var (from, to) = a.CanStart(t); bool asks = t.State == TripState.Asking; const double Sticks = 20;
        if (a.Fixed(t) && !asks) want = t.Moves[0].At;
        else if (want < from) want = asks && from <= t.Early && want < from - Sticks ? Math.Max(want, t.Early - RangeTuning.OutsideMost) : from;
        else if (want > to) want = asks && want > to + Sticks ? Math.Min(want, t.Late + RangeTuning.OutsideMost) : to;
        if (t.Best > 0 && Math.Abs(want - t.Best) < 12 && t.Best >= from && a.RunwayFree(t, t.Best)) want = t.Best; else if (!a.Fixed(t) || asks) want = a.Snap(t, want);
        var spots = Spots(); int row = (int)MathF.Floor((mouse.Y - Top) / Tall); bool below = mouse.Y > TrayTop - Gap; int place = !t.Visitor ? below ? 0 : t.Spot : below || spots.Count == 0 ? 0 : spots[Math.Clamp(row, 0, spots.Count - 1)].Id; bool out1 = below && a.CanUnbook(t);
        string key = $"{want} {place} {out1} {a.Ticks}"; if (key == planKey) return; bool moved = want != first || place != spot; planKey = key; (first, spot, back) = (want, place, out1); why = "";
        plan = place == 0 ? null : a.Squeeze(t, want, place, out why); if (moved && lifted) Sounds.Tick(12);
    }

    public override void _Process(double delta)
    {
        if (held is { } t) { if (!Movable(t) || !a.Trips.Contains(t)) { held = null; plan = null; } else if (lifted) Plan(t); }
        if (lifted && GetParent() is ScrollContainer s) { float y = s.GetLocalMousePosition().Y; int by = y < 20 ? -1 : y > s.Size.Y - 20 ? 1 : 0; if (by != 0) s.ScrollVertical += by * 4; }
        float k = 1 - MathF.Exp(-(float)delta * 18); var spots = Spots();
        foreach (var x in a.Trips.Where(x => x.Visitor && (x.State == TripState.Booked || x.Moves[0].Done)))
        {
            int row = Homeless(x) ? spots.Count : spots.FindIndex(s => s.Id == x.Spot); double to = x.Moves[0].Done && x.Moves[0].From > 0 ? x.Moves[0].From : x.Moves[0].At; if (plan is not null && lifted && x != held && plan.FindIndex(p => p.Trip == x) is >= 0 and var i) to = plan[i].First;
            float y = Top + Tall * row; if (!drawn.TryGetValue(x.Id, out var d)) { drawn[x.Id] = (to, y); continue; }
            drawn[x.Id] = (Math.Abs(to - d.first) < 0.3 ? to : d.first + (to - d.first) * k, MathF.Abs(y - d.y) < 0.4f ? y : d.y + (y - d.y) * k);
        }
        foreach (int id in drawn.Keys.Where(id => !a.Trips.Exists(x => x.Id == id && x.State != TripState.Asking)).ToList()) drawn.Remove(id);
        QueueRedraw();
    }

    static readonly Color Visit = new("b79be0"), Asks = new("8fb8d8"), Hurry = new("f0a860"), Lands = new("7fb8ee"), Leaves = new("eec07a");
    public override void _Draw()
    {
        hits.Clear(); double day = h.ShownDay; var font = Ui.Font; var spots = Spots(); var tray = Tray(); float right = Size.X - 8, lane = Top + Tall * Rows;
        DrawRect(new(Left, Top, right - Left, lane + Lane - Top), Ui.Well); DrawRect(new(Left, TrayTop, right - Left, Size.Y - TrayTop - 4), Ui.Well);
        foreach (var (f, t) in new[] { (From, (double)a.Dawn), (a.Dusk, To) }) DrawRect(new(X(day + f), Top, X(day + t) - X(day + f), Size.Y - Top - 4), new(0.16f, 0.2f, 0.36f, 0.6f));
        for (int q = (int)Math.Ceiling(From / 60); q <= To / 60; q++) { float x = X(day + q * 60); DrawLine(new(x, Top), new(x, Size.Y - 4), new(1, 1, 1, q % 2 == 0 ? 0.1f : 0.045f)); DrawString(font, new(x - 8, 15), $"{q}", HorizontalAlignment.Left, -1, 13, Ui.Soft); }
        void Name(string s, float y, float tall) => DrawString(font, new(0, y + tall / 2 + 5), s, HorizontalAlignment.Left, Left - 8, 13, Ui.Soft);
        for (int i = 0; i < spots.Count; i++) { Name(a.PlaceName(spots[i]), Top + Tall * i, Tall); if (i > 0) DrawLine(new(Left, Top + Tall * i), new(right, Top + Tall * i), new(1, 1, 1, 0.06f)); if (a.Jobs.Find(j => j.Thing == spots[i]) is { } job && a.ReadyAt(job) is var ready && Seen(day, ready)) { DrawRect(new(X(day), Top + Tall * i + 4, X(ready) - X(day), Tall - 8), new("6f6a4a")); DrawString(font, new(X(day) + 6, Top + Tall * i + 23), "being built", HorizontalAlignment.Left, -1, 12, Ui.Ink); } }
        if (Rows > spots.Count) Name("No tie-down", Top + Tall * spots.Count, Tall); Name("Runway", lane, Lane); Name(tray.Count == 1 ? "1 request" : $"{tray.Count} requests", TrayTop, Slim);

        // The range of the block in hand, over all tie-downs
        if (Shown is { Ranged: true } show && show.State != TripState.Over && !show.Outside && !show.Moves[0].Done && Seen(show.Early, show.Late + show.Length))
        {
            float l = X(show.Early), r = X(show.Late + show.Length); DrawRect(new(l, Top, r - l, lane - Top), Ui.Accent with { A = 0.09f }); foreach (float x in new[] { l, r }) DrawLine(new(x, Top), new(x, lane), Ui.Accent with { A = 0.55f }, 1);
            if (show.Best > 0 && Seen(show.Best, show.Best + 1)) { DrawLine(new(X(show.Best), Top), new(X(show.Best), lane), Ui.Gold with { A = 0.9f }, 2); Star(new(X(show.Best), Top), 6); }
        }

        // Booked visits
        foreach (var t in a.Trips.Where(t => t.Visitor && (t.State == TripState.Booked || t.Moves[0].Done) && (Homeless(t) || spots.Exists(s => s.Id == t.Spot))).OrderBy(t => t == held))
        {
            if (t == held && lifted || !drawn.TryGetValue(t.Id, out var d)) continue; double end = t.Moves[^1].Done && t.Moves[^1].From > 0 ? t.Moves[^1].From : d.first + (t.Moves[^1].At - t.Moves[0].At); if (t.Moves[0].Done && t.Moves[^1] is { Done: false } m) end = Math.Max(m.At, a.Now); if (!Seen(d.first, end)) continue;
            bool pushed = lifted && plan is not null && plan.Exists(p => p.Trip == t); if (pushed) DrawRect(new(X(t.Moves[0].At), d.y + 4, X(t.Moves[^1].At) - X(t.Moves[0].At), Tall - 8), Visit with { A = 0.5f }, false, 1); float fade = t.Moves[^1].Done || t.State == TripState.Over ? 0.35f : 1; Block(t, d.first, end, d.y, Tall, pushed ? Visit.Lightened(0.3f) : Visit, fade, lifted && pushed ? plan!.Find(p => p.Trip == t).First : t.Moves[0].At);
        }
        foreach (var (x, y) in a.ParkingClashes()) { int row = spots.FindIndex(s => s.Id == y.Spot); double until = Math.Min(Math.Max(x.Moves[^1].At, a.Now), y.Moves[^1].At); if (row >= 0 && Seen(y.Moves[0].At, until)) DrawRect(new(X(y.Moves[0].At), Top + Tall * row + 2, MathF.Max(3, X(until) - X(y.Moves[0].At)), Tall - 4), Ui.Bad with { A = 0.75f }); }

        // The runway: every landing and takeoff
        foreach (var t in a.Trips.Where(t => t.State == TripState.Booked || t.Moves.Exists(m => m.Done)))
        {
            double by = lifted && plan is not null && plan.FindIndex(p => p.Trip == t) is >= 0 and var i ? plan[i].First - t.Moves[0].At : 0; if (t == held && lifted && plan is null) continue;
            foreach (var m in t.Moves) { if (!m.Done && t.State == TripState.Over) continue; Mark(m.From > 0 ? m.From : m.At + by - m.Lead, m.To > 0 ? m.To : (m.From > 0 ? m.From : m.At + by) + m.Takes, m.Landing, m.Done ? 0.3f : 1); }
        }
        if (lifted && plan is not null && held is { State: TripState.Asking } now) foreach (var m in now.Moves) { double by = first - now.Moves[0].At; Mark(m.At + by - m.Lead, m.At + by + m.Takes, m.Landing, 1); }
        void Mark(double f, double e, bool landing, float fade) { if (Seen(f, e)) DrawRect(new(X(f), lane + 5, MathF.Max(3, X(e) - X(f)), Lane - 10), (landing ? Lands : Leaves) with { A = fade }); }

        // Requests, each with its range
        for (int i = 0; i < tray.Count; i++)
        {
            var t = tray[i]; float y = TrayTop + Slim * i; if (i > 0) DrawLine(new(Left, y), new(right, y), new(1, 1, 1, 0.05f)); float l = X(t.Early), r = X(t.Late + t.Length); var c = t.DropIn ? Hurry : Asks;
            DrawRect(new(l, y + 4, r - l, Slim - 8), c with { A = 0.13f }); DrawRect(new(l, y + 4, r - l, Slim - 8), c with { A = 0.4f }, false, 1);
            if (!(t == held && lifted)) Block(t, t.Moves[0].At, t.Moves[^1].At, y, Slim, c, 1, t.Moves[0].At); if (t.Best > 0) Star(new(X(t.Best), y + Slim / 2), 5);
        }
        if (tray.Count == 0) DrawString(font, new(Left + 10, TrayTop + 20), h.ShownDay > a.Now ? "Requests for tomorrow come in the afternoon" : "No requests", HorizontalAlignment.Left, -1, 13, Ui.Soft);
        if (a.Now >= day + From && a.Now < day + To) { float x = X(a.Now); DrawLine(new(x, 18), new(x, Size.Y - 4), Ui.Gold, 2); }

        if (held is null || !lifted) return;
        // The block in hand
        {
            var t = held; int row = spots.FindIndex(s => s.Id == spot); bool outside = first < t.Early || first > t.Late, runway = plan is null || a.RunwayFree(t, first, null, plan), tight = plan is not null && t.Visitor && Close(t); var c = back ? Ui.Soft : spot == 0 ? Ui.Soft : plan is null ? Ui.Bad : outside || tight || !runway ? Ui.Gold : Ui.Accent;
            float y = row >= 0 ? Top + Tall * row : t.Visitor ? mouse.Y - Tall / 2 : lane + (Lane - Tall) / 2; var r = new Rect2(X(first), y + 3, MathF.Max(8, X(first + t.Length) - X(first)), Tall - 6); DrawRect(r, c with { A = 0.5f }); DrawRect(r.Grow(1), c, false, 2);
            DrawString(Ui.Strong, new(r.Position.X + 6, y + Tall / 2 + 5), t.Name, HorizontalAlignment.Left, r.Size.X - 8, 13, Ui.White);
            float worth = a.WorthAt(t, first), lost = plan is null ? 0 : (float)plan.Skip(1).Sum(p => a.LandingPay(p.Trip, p.First) - a.LandingPay(p.Trip, p.Trip.Moves[0].At));
            string said = back ? "Take out" : spot == 0 ? "Drop it on a tie-down" : plan is null ? why : $"{Planner.Clock(first % 1440)}  {Ui.Money(worth)}{(t.AtBest(first) ? ", best time" : outside ? ", outside the range" : "")}{(lost != 0 ? $", others {(lost > 0 ? "+" : "")}{Ui.Money(lost)}" : "")}{(!runway ? ", runway busy" : tight ? ", tight" : "")}";
            // Above the board, where it hides no other visit
            float half = Ui.Strong.GetStringSize(said, fontSize: 13).X / 2 + 14; Ui.Pill(this, new(Math.Clamp(r.GetCenter().X, Left + half, MathF.Max(Left + half, right - half)), 11), said, c, 13);
        }
    }
    /// <summary>Whether somebody on the same place comes or goes within a few minutes of the block in hand, after everything has slid.</summary>
    bool Close(Trip t)
    {
        double end = first + t.Length; foreach (var o in a.Trips) if (o != t && o.Visitor && o.State == TripState.Booked && (plan!.Exists(p => p.Trip == o) ? plan.Find(p => p.Trip == o).First : o.Spot == spot ? o.Moves[0].At : -1) is >= 0 and var f && o.Spot == spot && f < end + RangeTuning.Room && first < f + o.Length + RangeTuning.Room) return true; return false;
    }

    void Block(Trip t, double f, double e, float y, float tall, Color c, float fade, double at)
    {
        var r = new Rect2(X(f), y + 4, MathF.Max(6, X(e) - X(f)), tall - 8); hits.Add((r, t)); DrawRect(r, c with { A = fade }); DrawRect(new(r.Position, 2, r.Size.Y), c.Darkened(0.55f) with { A = fade }); DrawRect(new(r.End.X - 1, r.Position.Y, 1, r.Size.Y), c.Darkened(0.55f) with { A = fade }); if (t == over || t == Picked) DrawRect(r.Grow(1), Colors.White, false, 2); bool asks = t.State == TripState.Asking, best = t.AtBest(at) && !asks; float room = r.Size.X - 8, x = r.Position.X + 6; if (t.Nights > 0) Moon(new(MathF.Min(r.End.X, Size.X - 8) - 11, r.GetCenter().Y), c); if (t.Nights > 0) { room -= 18; } float mid = r.GetCenter().Y + 5;
        if (!asks && fade == 1 && a.Fixed(t) && room > 14) { Lock(new(x + 4, r.GetCenter().Y)); x += 14; room -= 14; } if (best && room > 14) { Star(new(x + 5, r.GetCenter().Y), 6); x += 15; room -= 15; }
        string money = Ui.Money(asks ? a.WorthAt(t, t.Best > 0 ? t.Best : at) : a.WorthAt(t, at)); float w = Ui.Font.GetStringSize(money, fontSize: 12).X; if (room > w) { DrawString(Ui.Strong, new(r.End.X - w - (t.Nights > 0 ? 24 : 8), mid), money, HorizontalAlignment.Left, -1, 12, Ui.Ink); room -= w + 8; } string name = Ui.Font.GetStringSize(t.Name, fontSize: 12).X <= room ? t.Name : t.Name.Split(' ')[0]; if (room > 22) DrawString(Ui.Font, new(x, mid), name, HorizontalAlignment.Left, room, 12, Ui.Ink);
    }
    void Star(Vector2 p, float size) { var v = new Vector2[10]; for (int i = 0; i < 10; i++) v[i] = p + Vector2.Up.Rotated(i * MathF.PI / 5) * (i % 2 == 0 ? size : size * 0.45f); DrawColoredPolygon(v, Ui.Gold); DrawPolyline([.. v, v[0]], Ui.Ink with { A = 0.6f }, 1); }
    /// <summary>Marks a visitor who stays the night.</summary>
    void Moon(Vector2 p, Color behind) { DrawCircle(p, 6, Ui.Ink); DrawCircle(p + new Vector2(3, -2), 5, behind); }
    void Lock(Vector2 p) { DrawRect(new(p.X - 4, p.Y - 1, 8, 6), Ui.Ink); DrawArc(p + new Vector2(0, -1), 3, MathF.PI, MathF.Tau, 8, Ui.Ink, 1.5f); }
}

public partial class FieldScreen
{
    async Task ShowBoard(string how)
    {
        hud.Open(FieldWindow.Schedule); await Frames(30); if (how == "tomorrow") { hud.ShowTomorrow(); await Frames(20); } if (how is not ("push" or "tray")) return; var b = hud.Board!; float scale = GetViewport().GetScreenTransform().Scale.X; Vector2 On(Vector2 p) => b.GetGlobalTransform() * p * scale;
        if (how == "push") foreach (var t in A.Asking.Where(t => t.Visitor).OrderBy(t => t.Id % 5).Take(6).ToList()) if (A.OneDrag(t) is { } w) A.Carry(w); await Frames(5);
        foreach (var t in A.Asking.Where(t => t.Visitor).ToList()) foreach (var s in A.Ground.Things.Where(s => s.Kind == ThingKind.TieDown && s.Pilot == 0)) for (double x = A.CanStart(t).from; x <= t.Late; x += 5)
        {
            if (how == "push" && A.Squeeze(t, x, s.Id, out _) is not { Count: > 1 }) continue; var from = On(b.InTray(t)); var to = On(b.OnSpot(s.Id, x) + new Vector2(8, 0)); Point(from); await Frames(3);
            Input.ParseInputEvent(new InputEventMouseButton { Position = from, GlobalPosition = from, ButtonIndex = MouseButton.Left, Pressed = true }); await Frames(2); Point(from + new Vector2(0, -12)); await Frames(2); Point(to); await Frames(40); return;
        }
    }

    /// <summary>Clicks and drags through the trial of time ranges, for --play ranges --tryui.</summary>
    async Task TryBoard(Func<Vector2, Vector2, Task> drag, Func<string, Task> click, Action<Vector2, bool> press, Action<bool, string> expect)
    {
        hud.Open(FieldWindow.Welcome); int asking = A.Asking.Count(t => t.Planned); expect(asking > 4, $"requests for today are waiting ({asking})"); await click("Plan today"); await Frames(20); float scale = GetViewport().GetScreenTransform().Scale.X; RangeBoard B() => hud.Board!; Vector2 On(Vector2 p) => B().GetGlobalTransform() * p * scale;
        var spots = A.Ground.Things.Where(s => s.Kind == ThingKind.TieDown && s.Pilot == 0).ToList(); var t = A.Asking.First(t => t.Visitor && t.Nights == 0 && t.Best > 0); double best = t.Best;
        await drag(On(B().InTray(t)), On(B().OnSpot(spots[1].Id, best) + new Vector2(8, 0))); expect(t.State == TripState.Booked && t.Spot == spots[1].Id && t.Moves[0].At == best, $"drag a request to its best time ({Planner.Clock(t.Moves[0].At % 1440)}, {t.Spot})"); await Frames(30);
        await drag(On(B().BlockOf(t)), On(B().BlockOf(t) + new Vector2(0, 36))); expect(t.Spot == spots[2].Id && t.Moves[0].At == best, "drag it to another tie-down"); await Frames(40);
        await drag(On(B().BlockOf(t)), On(B().BlockOf(t) + new Vector2(4000, 0) * 0 + new Vector2(0, 110))); expect(t.State == TripState.Asking, "drag it back to the requests"); await Frames(20);
        var auto = new RangePlayer(A, RangeStyle.StarOrGap); bool pushed = false;
        foreach (var x in A.Asking.Where(x => x.Visitor).ToList())
        {   // books them one by one with the mouse, and keeps an eye out for one that has to push
            List<Put>? way = null; foreach (var s in spots) for (double at = A.CanStart(x).from; at <= x.Late; at += 5) if (A.Snap(x, at) == at && (x.Best == 0 || Math.Abs(at - x.Best) >= 12) && A.Squeeze(x, at, s.Id, out _) is { } w && (way is null || w.Count > way.Count)) way = w;
            if (way is null) continue; var others = way.Skip(1).ToList(); await drag(On(B().InTray(x)), On(B().OnSpot(way[0].Spot, way[0].First) + new Vector2(8, 0))); expect(x.State == TripState.Booked && A.ParkingClashes().Count == 0, $"{x.Name} goes in, and {others.Count} slide aside"); if (others.Count > 0) { pushed = true; expect(others.All(p => p.Trip.Moves[0].At == p.First), "to where the preview showed them"); } await Frames(20);
        }
        expect(pushed, "at least one visit slid aside"); var left = A.Asking.FirstOrDefault(x => x.Planned); if (left is not null) { B().Picked = left; await Frames(25); await click("Decline"); expect(left.State == TripState.Over, "decline one"); }
        await click("Close"); Save(); var again = Aerodrome.Load(Saves.ReadAirport(slot, false)); expect(again.Ranges && again.Save() == A.Save(), "save and load");
        while (A.Day == 1 && !A.Asking.Any(x => x.Planned && x.Moves[0].At > 1440)) { A.Step(); auto.Think(); if (A.Minute > 15 * 60) break; } await Frames(5); await click("Plan tomorrow"); await Frames(20); expect(B().Need() > 0 && hud.ShownDay == 1440, "tomorrow's requests open on tomorrow");
    }
}
