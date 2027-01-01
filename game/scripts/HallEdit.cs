using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

/// <summary>
/// Designing the terminal: rooms are dragged out on squares of one metre, doors snap to walls and furniture turns its back to them. All of it is a plan
/// that costs nothing until the player presses Build. The panels for it are in HallHud.
/// </summary>
public partial class FieldScreen
{
    /// <summary>The plan being drawn, or null when no one is designing. Every change makes a new one, so an old one is never touched.</summary>
    public Hall? Draft; public bool Designing => Draft is not null;
    /// <summary>What is in the hand: nothing (pick things up), "erase", or the name of a room or a piece of furniture.</summary>
    public string Piece = "";
    readonly Stack<Hall> undone = new(), past = new(); Hall? basis; (Hall? basis, Hall? order, Hall draft)? kept; Work? taken; int takenAt; (Hall? draft, string piece, Vector2I from, Vector2I to, Hall next, string? why) painted; Fitting? lifted; Hall? without; Vector2I? squareFrom; V2 squareAt; bool pulled; int pieceRot;
    public bool CanUndo => past.Count > 0; public bool CanRedo => undone.Count > 0; public bool Changed => Draft is { } d && Hall.Change(basis, d) is not (0, 0, 0);
    (Hall? hall, int ground, int jobs, HallReport? report) judged;
    /// <summary>What the plan would be good for.</summary>
    public HallReport Judged { get { if (judged.hall != Draft || judged.ground != A.GroundVersion || judged.jobs != A.Jobs.Count) judged = (Draft, A.GroundVersion, A.Jobs.Count, A.Judge(Draft!)); return judged.report!; } }

    public static bool IsRoom(string piece) => HallPlan.Now.Rooms.Exists(r => r.Id == piece); static bool IsFitting(string piece) => HallPlan.Now.Fittings.Exists(f => f.Id == piece);

    /// <summary>Starts designing: the terminal there is, a plan that was left lying, or an empty one.</summary>
    public void Design()
    {
        Hall? open = null;
        if (A.HallJob is { } job)
        {   // the order goes back to the drawing board
            if (job.Started || A.Terminal is not null && job.Kind == JobKind.Build) { Say("Work is already ordered."); return; }
            taken = job; takenAt = A.Jobs.IndexOf(job); var order = job.Thing!.Hall!; open = kept is { } mine && mine.basis == A.Terminal?.Hall && mine.order == order ? mine.draft : order.Copy(); A.Withdraw(job);
        }
        else if (A.Terminal is { } home && A.Jobs.Exists(j => j.Thing?.Id == home.Id)) { Say("Work is already ordered."); return; }
        Pick(FieldTool.Select); Chosen = 0; hud.Close(); basis = A.Terminal?.Hall; if (open is null && kept is { } gone && gone.basis != basis) Say("The terminal has changed since, so your old plan is gone."); Draft = open ?? (kept is { } k && k.basis == basis ? k.draft : basis?.Copy() ?? new Hall()); kept = null; past.Clear(); undone.Clear(); lifted = null; squareFrom = null; Piece = Draft.Empty ? "lounge" : "";
        if (!Draft.Empty) { var c = Hall.Corner(Draft.X, Draft.Y) + new V2(Draft.W, Draft.H) / 2; Camera.LookAtPlace(new(c.X, c.Y), 52); } else if (Camera.Distance > 95) { var (w, h) = (GetViewport().GetVisibleRect().Size.X / 2, GetViewport().GetVisibleRect().Size.Y / 2); var at = Camera.Ground(new(w, h)); Camera.LookAtPlace(new(at.X, at.Y), 85); }
        hud.OpenDesign(); hud.Refresh();
    }
    public void EndDesign(bool keep = true)
    {
        if (Draft is not { } d) return; bool drawn = Changed;
        if (keep && taken is not null)
        {   // it was ordered already, so that order goes back in line
            var order = taken.Thing!.Hall!; bool same = Hall.Change(order, d) is (0, 0, 0); A.Resume(taken, takenAt); Say(same ? "Order unchanged." : "Changes not ordered. Your earlier order still stands."); if (!same) kept = (basis, order, d);
        }
        else if (keep && drawn) { kept = (basis, null, d); Say("Plan kept until you quit."); }
        taken = null;
        Draft = null; Piece = ""; lifted = null; squareFrom = null; hud.OpenCategory(""); hud.Refresh();
    }
    public void BuildDesign()
    {
        if (Draft is not { } d) return; bool ok = Did(A.OrderHall(d)); if (ok && taken is not null) { A.PutAt(A.HallJob!, takenAt); taken = null; } Sounds.Play(ok ? Sound.Place : Sound.Refuse); if (!ok) return;
        View.Plan.Fine.Flash(Area(d.X, d.Y, d.W, d.H), PlanView.Tint(Fit.Ordered) with { A = 1 }); EndDesign(false);
    }
    public void ResetDesign() { if (Draft is null) return; Become(basis?.Copy() ?? new Hall()); Sounds.Play(Sound.Drop); }

    public void Hold(string piece) { PutBack(); Piece = piece; squareFrom = null; turned = false; pieceRot = 0; rested = null; }
    void Become(Hall next) { past.Push(Draft!); undone.Clear(); Swap(next); }
    void Swap(Hall next) { Draft = next; lifted = null; without = null; hud.Refresh(); }
    public void UndoDesign() { if (past.Count == 0) return; undone.Push(Draft!); Swap(past.Pop()); Sounds.Play(Sound.Drop); }
    public void RedoDesign() { if (undone.Count == 0) return; past.Push(Draft!); Swap(undone.Pop()); Sounds.Play(Sound.Drop, 1.3f); }
    void PutBack() { lifted = null; without = null; }

    static Rect2 Area(int x, int y, int w, int h) => new(Grounds.X0 + x, Grounds.Y0 + y, w, h);
    static Rect2 Area(Vector2I a, Vector2I b) => Area(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);
    static Vector2 Flat(V2 v) => new(v.X, v.Y);
    Vector2I Square() { var (x, y) = Hall.SquareOf(Mouse()); return new(x, y); }
    string? NoRoom(Hall plan) => plan.Empty ? null : A.CantPlace(A.Planned(plan), A.Terminal?.Id ?? 0);

    /// <summary>The door in the wall nearest to the mouse, if it's close.</summary>
    static Fitting? DoorNear(Hall h, V2 at) => h.Fittings.Where(f => f.Def.Door && V2.Distance(f.Center, at) < 0.75f).MinBy(f => V2.Distance(f.Center, at));
    Fitting? PieceAt(Hall h, V2 at) { var (x, y) = Hall.SquareOf(at); return DoorNear(h, at) ?? h.At(x, y); }

    /// <summary>
    /// The best place near the mouse for a piece. A door jumps to the nearest wall. Furniture looks for a way round that fits, with its back to a wall if
    /// there is one, unless the player turned it by hand.
    /// </summary>
    (int x, int y, int rot, string? why) Seek(Hall h, string kind, V2 at, int ignore = 0)
    {
        var d = HallPlan.Fitting(kind); (int, int, int, string?) best = (0, 0, 0, "Must be inside the terminal."); float least = float.MaxValue;
        if (d.Door)
        {
            var (mx, my) = Hall.SquareOf(at);
            for (int y = my - 2; y <= my + 2; y++) for (int x = mx - 2; x <= mx + 2; x++) foreach (int side in new[] { 0, 3 })
            {
                var c = Hall.Corner(x, y) + (side == 0 ? new V2(0.5f, 0) : new V2(0, 0.5f)); float far = V2.Distance(c, at); if (far > 2.4f) continue; var no = h.CantPut(kind, x, y, side, ignore); far += no is null ? 0 : h.Wall(x, y, side) ? 1.2f : 5; if (far < least) { least = far; best = (x, y, side, no); }
            }
            return best;
        }
        for (int turn = 0; turn < (turned ? 1 : 4); turn++)
        {
            int rot = pieceRot + turn & 3, w = rot % 2 == 0 ? d.W : d.H, l = rot % 2 == 0 ? d.H : d.W; var (px, py) = Hall.SquareOf(at - new V2(w - 1, l - 1) / 2);
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                int x = px + dx, y = py + dy; var no = h.CantPut(kind, x, y, rot, ignore); float far = V2.Distance(Hall.Corner(x, y) + new V2(w, l) / 2, at) + turn * 0.05f + (no is null ? 0 : 6); if (far - 0.9f >= least) continue;
                if (kind is not ("plant" or "table") && no is null)
                {   // a wall behind it is worth a step to the side
                    int back = 0, n = rot % 2 == 0 ? w : l, room = h[x, y]; for (int i = 0; i < n; i++) { var (bx, by) = rot switch { 0 => (x + i, y + l), 1 => (x - 1, y + i), 2 => (x + i, y - 1), _ => (x + w, y + i) }; if (h[bx, by] != room) back++; }
                    far -= 0.85f * back / n;
                }
                if (far < least) { least = far; best = (x, y, rot, no); }
            }
        }
        return best;
    }

    /// <summary>What letting go now would do: the new plan, or why not, and the pieces to show.</summary>
    (Hall next, string? why, List<Fitting> placed) Try(string piece, V2 to)
    {
        var next = Draft!.Copy(); var placed = new List<Fitting>(); string? why = null;
        void One(int x, int y, int rot) { var no = next.CantPut(piece, x, y, rot); placed.Add(new() { Kind = piece, X = x, Y = y, Rot = rot, Id = no is null ? 1 : 0 }); if (no is null) next.Put(piece, x, y, rot); else why ??= no; }
        var from = squareFrom is null ? to : squareAt; var first = Seek(next, piece, from); why = first.why; One(first.x, first.y, first.rot); var def = HallPlan.Fitting(piece); var d = to - from;
        if (squareFrom is not null && !def.Door)
        {   // a row of them
            bool flat = MathF.Abs(d.X) >= MathF.Abs(d.Y); int size = (first.rot % 2 == 0) == flat ? def.W : def.H; float far = flat ? d.X : d.Y; int n = Math.Min(15, (int)(MathF.Abs(far) / size + 0.35f)); for (int i = 1; i <= n; i++) One(first.x + (flat ? MathF.Sign(far) * i * size : 0), first.y + (flat ? 0 : MathF.Sign(far) * i * size), first.rot);
        }
        return (next, placed.Exists(p => p.Id == 1) ? null : why, placed);
    }

    void DrawDesign()
    {
        var plan = View.Plan; var d = Draft!; if ((A.Terminal?.Hall) != basis) { EndDesign(false); Say("The terminal has changed."); plan.End(); return; }
        View.Plans = without ?? d; bool overUi = GetViewport().GuiGetHoveredControl() is not null, drag = squareFrom is not null; plan.Orders(A); plan.Grid(true, Mouse(), true); var m = Square(); var from = squareFrom ?? m; var at = Mouse(); var mouse = Flat(at); if (rested is { } r && r != m) rested = null;
        if (overUi && !drag) { plan.End(); return; } void Note(string main, Fit fit, string more = "", string keys = "") { Hint = main; HintFit = fit; HintMore = more; HintKeys = keys; HintPlain = false; } Color Line(Fit f) => PlanView.Tint(f) with { A = 1 };
        void Tick(int size) { if (drag && size != ticked && ticked >= 0) Sounds.Tick(size); ticked = drag ? size : -1; }
        string Extra(Hall next) { float c = Hall.Change(basis, next).cost - Hall.Change(basis, d).cost; return c > 0 ? $"+{Ui.Money(c)}" : c < 0 ? $"-{Ui.Money(-c)}" : "Free"; }
        if (IsRoom(Piece))
        {
            var def = HallPlan.Room(Piece); if (drag && from != m) (from, m) = Snug(from, m); var box = Area(from, m); int w = (int)box.Size.X, h = (int)box.Size.Y, area = w * h; Tick(w * 100 + h);
            if (!drag) { if (rested is not null) { plan.End(); return; } plan.Fine.Show(box, null, Line(Fit.Good), mouse, false, true); Note(def.Name, Fit.Good, d.KindAt(m.X, m.Y) == Piece ? "Drag to extend" : "Drag to draw", ""); plan.End(); return; }
            if ((painted.draft, painted.piece, painted.from, painted.to) != (d, Piece, from, m)) { var made = d.Copy(); var no = made.Paint(Piece, from.X, from.Y, m.X, m.Y) ?? NoRoom(made); painted = (d, Piece, from, m, made, no); }
            var (next, why) = (painted.next, painted.why); var fit = why is null ? Fit.Good : Fit.Bad; plan.Fine.Show(box, null, Line(fit), mouse, true, true, 1.1f); int lost = d.Fittings.Count(f => !next.Fittings.Exists(o => o.Id == f.Id));
            int id = why is null ? next[from.X, from.Y] : 0, total = id > 1 ? next.AreaOf(id) : area; Note(why ?? $"{def.Name}, {total} m²", fit, why is null ? Extra(next) + (lost > 0 ? $"\nRemoves {lost} {(lost == 1 ? "piece" : "pieces")}" : "") : "");
        }
        else if (Piece == "erase")
        {
            Tick(m.X * 1000 + m.Y); var box = Area(from, m); var one = !drag || from == m ? PieceAt(d, drag ? squareAt : at) : null;
            if (one is not null) { Mark(one, Fit.Bad); Note($"Remove the {one.Def.Name.ToLowerInvariant()}", Fit.Bad); }
            else { plan.Fine.Show(box, null, Line(Fit.Bad), mouse, drag, true); Note(drag ? "Remove this part" : "Click a piece, or drag over the floor", Fit.Bad); }
        }
        else if (IsFitting(Piece))
        {
            if (rested is not null && !drag) { plan.End(); return; } var (next, why, placed) = Try(Piece, at); Tick(placed.Count); foreach (var p in placed) Ghost(next, p, p.Id == 1 ? Fit.Good : Fit.Bad); int n = placed.Count(p => p.Id == 1); var def = HallPlan.Fitting(Piece);
            Note(why ?? (n > 1 ? $"{n} for {Extra(next)}" : Extra(next)), why is null ? Fit.Good : Fit.Bad, "", drag || def.Door ? "" : "R: rotate  ·  Drag: place a row");
        }
        else if (lifted is { } f)
        {
            var (x, y, rot, why) = Seek(without!, f.Kind, at); var ghost = f.Copy(); (ghost.X, ghost.Y, ghost.Rot) = (x, y, rot); Ghost(without!, ghost, why is null ? Fit.Good : Fit.Bad); Note(why ?? f.Def.Name, why is null ? Fit.Good : Fit.Bad, "", f.Def.Door ? "Del: remove" : "R: rotate  ·  Del: remove");
        }
        else if (PieceAt(d, at) is { } over) { Mark(over, Fit.Good); Note(over.Def.Name, Fit.Good, over.Def.Seats > 1 ? $"{over.Def.Seats} seats" : over.Def.Wage > 0 ? $"{over.Def.Staff}, {Ui.Money(over.Def.Wage)}/day" : "", "Click to move"); }
        else if (d[m.X, m.Y] is > 0 and var room)
        {
            int area = room == Hall.Open ? 0 : d.AreaOf(room), seats = d.Fittings.Where(o => d.RoomOf(o) == room).Sum(o => o.Def.Seats), holds = Judged.Holds.GetValueOrDefault(room); Hint = HallPlan.Room(d.KindAt(m.X, m.Y)).Name; HintPlain = true;
            HintMore = room == Hall.Open ? "" : $"{area} m²" + (seats == 0 ? "" : holds == 0 ? ", can't be reached" : holds < seats ? $", {seats} seats but space for {holds}" : $", {seats} seats");
        }
        plan.End();

        void Ghost(Hall h, Fitting f, Fit fit) { var face = Grounds.Dir(f.Rot); if (f.Def.Door && h.Outer(f) && h[f.Sides.Item1.x, f.Sides.Item1.y] != 0) face = -face; plan.Hold(PlanView.PieceOf(h, f), f.Center, face, fit); if (!f.Def.Door) plan.Fine.Under(Area(f.X, f.Y, f.W, f.H), Line(fit)); }
        void Mark(Fitting f, Fit fit) => plan.Fine.Under(f.Def.Door ? new(Flat(f.Center) - Vector2.One * 0.6f, Vector2.One * 1.2f) : Area(f.X, f.Y, f.W, f.H), Line(fit));
    }

    void DesignPress()
    {
        var at = Mouse(); squareFrom = Square(); squareAt = at; pulled = false; View.Plan.Fine.Press(Flat(at)); Sounds.Play(Sound.Tick, 0.8f);
        if (Piece.Length == 0 && lifted is null)
        {
            if (PieceAt(Draft!, at) is not { } f) { squareFrom = null; return; }
            lifted = f; pieceRot = f.Rot; turned = false; without = Draft!.Copy(); without.Take(f.Id); pulled = true; Sounds.Play(Sound.Drop, 1.5f);
        }
    }
    (Vector2I, Vector2I) Snug(Vector2I a, Vector2I b) { var (x0, y0, x1, y1) = Draft!.Snug(a.X, a.Y, b.X, b.Y); return (new(x0, y0), new(x1, y1)); }
    void DesignRelease()
    {
        if (squareFrom is not { } a) return; var b = Square(); var at = Mouse(); var next = Draft!.Copy(); string? why; View.Draft.Ripple = Flat(at); bool shape = false;
        if (IsRoom(Piece)) { if (a != b) (a, b) = Snug(a, b); why = next.Paint(Piece, a.X, a.Y, b.X, b.Y) ?? NoRoom(next); shape = true; }
        else if (Piece == "erase") { if (a == b && PieceAt(Draft, squareAt) is { } f) why = next.Take(f.Id); else { why = next.Erase(a.X, a.Y, b.X, b.Y); shape = true; } }
        else if (IsFitting(Piece)) (next, why, _) = Try(Piece, at);
        else if (lifted is { } f)
        {
            if (pulled && a == b) { pulled = false; squareFrom = null; return; }      // only picked up; the next click puts it down
            var (x, y, rot, no) = Seek(without!, f.Kind, at); why = no; if (no is null && (x, y, rot) == (f.X, f.Y, f.Rot)) { PutBack(); squareFrom = null; Sounds.Play(Sound.Drop); return; }
            why ??= next.PutAgain(f, x, y, rot);
        }
        else { squareFrom = null; return; }
        squareFrom = null; if (shape) View.Plan.Fine.Release(why is null); Sounds.Play(why is null ? Piece == "erase" ? Sound.Drop : Sound.Place : Sound.Refuse); rested = b; if (why is null) Become(next); else Say(why, true);
    }
    void DropLifted() { if (lifted is not { } f || Draft is not { } d) return; var next = d.Copy(); next.Take(f.Id); Become(next); Sounds.Play(Sound.Drop); }

    bool DesignBack()
    {
        if (squareFrom is not null) { squareFrom = null; View.Plan.Fine.Drop(); PutBack(); Sounds.Play(Sound.Drop); } else if (lifted is not null) PutBack(); else if (Piece.Length > 0) Hold(""); else EndDesign();
        return true;
    }
    void DesignKey(InputEventKey k)
    {
        switch (k.Keycode)
        {
            case Key.R: if (lifted is not null || IsFitting(Piece)) { pieceRot = (turned ? pieceRot : Seek(without ?? Draft!, lifted?.Kind ?? Piece, Mouse()).rot) + 1 & 3; turned = true; } break;
            case Key.M: Hold(""); break; case Key.X: Hold("erase"); break; case Key.B: hud.NextShelf(); break;
            case Key.Delete or Key.Backspace: DropLifted(); break;
            case Key.Z when k.CtrlPressed && !k.ShiftPressed: UndoDesign(); break; case Key.Z when k.CtrlPressed: case Key.Y when k.CtrlPressed: RedoDesign(); break;
            case Key.Escape: DesignBack(); break;
        }
    }

    /// <summary>For screenshots and tests: opens the designer and draws from one place to another. A step is piece,x,y or piece,x,y,x,y in metres on the field.</summary>
    async System.Threading.Tasks.Task DrawSteps(string steps, bool hold)
    {
        RenderingServer.RenderLoopEnabled = false; Design(); await Frames(3); var all = steps.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < all.Length; i++)
        {
            var s = all[i].Split(','); Hold(s[0] == "move" ? "" : s[0]); float[] v = [.. s.Skip(1).Select(float.Parse)]; Point(OnScreen(v[0], v[1])); await Frames(2); DesignPress(); if (v.Length > 2) Point(OnScreen(v[2], v[3])); await Frames(hold && i == all.Length - 1 ? 14 : 2); if (!hold || i < all.Length - 1) DesignRelease();
        }
        RenderingServer.RenderLoopEnabled = true;      // nothing is drawn before this, to save time
    }
}
