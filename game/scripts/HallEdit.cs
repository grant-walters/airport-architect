using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

/// <summary>
/// Designing the terminal: the building is dragged out on squares of one metre, walls divide it, and a click says what a
/// walled-off part is for. Doors snap to walls and furniture turns its back to them. All of it is a plan
/// that costs nothing until the player presses Build. The panels for it are in HallHud.
/// </summary>
public partial class FieldScreen
{
    /// <summary>The plan being drawn, or null when no one is designing. Every change makes a new one, so an old one is never touched.</summary>
    public Hall? Draft; public bool Designing => Draft is not null;
    /// <summary>What is in the hand: nothing (pick things up), a tool ("build", "wall", "box", "clear", "erase"), or the name of a room, a floor or a piece of furniture.</summary>
    public string Piece = "";
    readonly Stack<Hall> undone = new(), past = new(); Hall? basis; (Hall? basis, Hall? order, Hall draft)? kept; Work? taken; List<int> ahead = []; (Hall? draft, string piece, Vector2I from, Vector2I to, Hall next, string? why) painted; Fitting? lifted; Hall? without; Vector2I? squareFrom; V2 squareAt; bool pulled; int pieceRot;
    /// <summary>Whether the plan is an order that was taken back for a change.</summary>
    public bool Reordering => taken is not null;
    public bool CanUndo => past.Count > 0; public bool CanRedo => undone.Count > 0; public bool Changed => Draft is { } d && Hall.Change(basis, d) is not (0, 0, 0);
    (Hall? hall, int ground, int jobs, HallReport? report) judged;
    /// <summary>What the plan would be good for.</summary>
    public HallReport Judged { get { if (judged.hall != Draft || judged.ground != A.GroundVersion || judged.jobs != A.Jobs.Count) judged = (Draft, A.GroundVersion, A.Jobs.Count, A.Judge(Draft!)); return judged.report!; } }

    public static bool IsRoom(string piece) => HallPlan.Now.Rooms.Exists(r => r.Id == piece); static bool IsFloor(string piece) => HallPlan.Floor(piece) >= 0; static bool IsWall(string piece) => piece is "wall" or "clear"; static bool IsFitting(string piece) => HallPlan.Now.Fittings.Exists(f => f.Id == piece);

    /// <summary>Starts designing: the terminal there is, a plan that was left lying, or an empty one.</summary>
    public void Design()
    {
        Hall? open = null;
        if (A.HallJob is { } job)
        {   // the order goes back to the drawing board
            if (job.Started || A.Terminal is not null && job.Kind == JobKind.Build) { Say("Work is already ordered."); return; }
            taken = job; ahead = [.. A.Jobs.TakeWhile(j => j != job).Select(j => j.Id)]; var order = job.Thing!.Hall!; open = kept is { } mine && mine.basis == A.Terminal?.Hall && mine.order == order ? mine.draft : order.Copy(); A.Withdraw(job);
        }
        else if (A.Terminal is { } home && A.Jobs.Exists(j => j.Thing?.Id == home.Id)) { Say("Work is already ordered."); return; }
        Pick(FieldTool.Select); Chosen = 0; hud.Close(); basis = A.Terminal?.Hall; if (open is null && kept is { } gone && gone.basis != basis) Say("The terminal has changed since, so your old plan is gone."); Draft = open ?? (kept is { } k && k.basis == basis ? k.draft : basis?.Copy() ?? new Hall()); kept = null; past.Clear(); undone.Clear(); lifted = null; squareFrom = null; Piece = Draft.Empty ? "build" : "";
        if (!Draft.Empty) { var c = Hall.Corner(Draft.X, Draft.Y) + new V2(Draft.W, Draft.H) / 2; Camera.LookAtPlace(new(c.X, c.Y), 52); } else if (Camera.Distance > 95) { var (w, h) = (GetViewport().GetVisibleRect().Size.X / 2, GetViewport().GetVisibleRect().Size.Y / 2); var at = Camera.Ground(new(w, h)); Camera.LookAtPlace(new(at.X, at.Y), 85); }
        hud.OpenDesign(); hud.Refresh();
    }
    public void EndDesign(bool keep = true)
    {
        if (Draft is not { } d) return; bool drawn = Changed;
        if (keep && taken is not null)
        {   // it was ordered already, so that order goes back in line
            var order = taken.Thing!.Hall!; bool same = Hall.Change(order, d) is (0, 0, 0); A.Resume(taken, A.Behind(ahead)); Say(same ? "Order unchanged." : "Changes not ordered. Your earlier order still stands."); if (!same && !d.Empty) kept = (basis, order, d);
        }
        else if (keep && drawn && !d.Empty) { kept = (basis, null, d); Say("Plan kept."); }
        taken = null; ShowNames(null);
        Draft = null; Piece = ""; lifted = null; squareFrom = null; hud.OpenCategory(""); hud.Refresh();
    }
    /// <summary>A plan that was drawn but not ordered, for the save.</summary>
    Hall? Unfinished() => Draft is { } d ? Changed && !d.Empty && (taken is null || Hall.Change(taken.Thing!.Hall!, d) is not (0, 0, 0)) ? d : null : kept is { } k && k.basis == A.Terminal?.Hall && k.order == A.HallJob?.Thing!.Hall ? k.draft : null;
    public void BuildDesign()
    {
        if (Draft is not { } d) return; bool ok = Did(A.OrderHall(d)); if (ok && taken is not null) { A.PutAt(A.HallJob!, A.Behind(ahead)); taken = null; } Sounds.Play(ok ? Sound.Place : Sound.Refuse); if (!ok) return;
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
    /// <summary>The corner of squares nearest to the mouse, for walls.</summary>
    static Vector2I CornerAt(V2 at) => new((int)MathF.Round(at.X - Grounds.X0), (int)MathF.Round(at.Y - Grounds.Y0));
    /// <summary>The square or corner at the mouse. A click that slips a little stays a click.</summary>
    Vector2I Aim() => squareFrom is { } from && V2.Distance(Mouse(), squareAt) < 0.4f ? from : IsWall(Piece) ? CornerAt(Mouse()) : Square();
    /// <summary>The inner wall right under the mouse, as two corners.</summary>
    static (int x0, int y0, int x1, int y1)? WallNear(Hall h, V2 at)
    {
        float x = at.X - Grounds.X0, y = at.Y - Grounds.Y0; int cx = (int)MathF.Round(x), cy = (int)MathF.Round(y); float dx = MathF.Abs(x - cx), dy = MathF.Abs(y - cy); if (MathF.Min(dx, dy) > 0.32f) return null;
        var flat = h.Run((int)MathF.Floor(x), cy, 0); var tall = h.Run(cx, (int)MathF.Floor(y), 3); return dy <= 0.32f && flat is not null && (dy <= dx || tall is null) ? flat : dx <= 0.32f ? tall : null;
    }
    /// <summary>What letting go would do with any tool but furniture.</summary>
    (Hall next, string? why) Shape(Vector2I a, Vector2I b, V2 pressed)
    {
        var next = Draft!.Copy(); string? why = Piece switch
        {
            "build" => next.Build(a.X, a.Y, b.X, b.Y) ?? NoRoom(next), "wall" => a == b ? "Drag to draw a wall" : next.Line(a.X, a.Y, b.X, b.Y), "box" => a == b ? "Drag to draw a room" : next.Box(a.X, a.Y, b.X, b.Y),
            "clear" => a != b ? next.Clear(a.X, a.Y, b.X, b.Y) : WallNear(Draft, pressed) is { } w ? next.Clear(w.x0, w.y0, w.x1, w.y1) : "No inner wall here.",
            "erase" => a != b ? next.Erase(a.X, a.Y, b.X, b.Y) : PieceAt(Draft, pressed) is { } f ? next.Take(f.Id) : WallNear(Draft, pressed) is { } w ? next.Clear(w.x0, w.y0, w.x1, w.y1) : next.Erase(a.X, a.Y, a.X, a.Y),
            _ when IsFloor(Piece) => a == b ? next.LayRoom(Piece, a.X, a.Y) : next.Lay(Piece, a.X, a.Y, b.X, b.Y), _ => next.Name(Piece, b.X, b.Y),
        };
        return (next, why ?? TooDear(next));
    }
    /// <summary>Plans can't grow past the money there is. One that is too dear already can still be changed into a cheaper one.</summary>
    string? TooDear(Hall next) { int cost = Hall.Change(basis, next).cost; return cost > A.Money && cost > Hall.Change(basis, Draft!).cost ? $"Not enough money: {Ui.Money(cost - A.Money)} short" : null; }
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
    (Hall next, string? why, List<Fitting> placed, bool poor) Try(string piece, V2 to)
    {
        var next = Draft!.Copy(); var placed = new List<Fitting>(); string? why = null; bool poor = false;
        void One(int x, int y, int rot) { var no = next.Put(piece, x, y, rot); if (no is null && TooDear(next) is { } dear) { next.Take(next.Fittings[^1].Id); no = dear; poor = true; } placed.Add(new() { Kind = piece, X = x, Y = y, Rot = rot, Id = no is null ? 1 : 0 }); why ??= no; }
        var from = squareFrom is null ? to : squareAt; var first = Seek(next, piece, from); why = first.why; One(first.x, first.y, first.rot); var def = HallPlan.Fitting(piece); var d = to - from;
        if (squareFrom is not null && !def.Door)
        {   // a row of them
            bool flat = MathF.Abs(d.X) >= MathF.Abs(d.Y); int size = (first.rot % 2 == 0) == flat ? def.W : def.H; float far = flat ? d.X : d.Y; int n = Math.Min(15, (int)(MathF.Abs(far) / size + 0.35f)); for (int i = 1; i <= n; i++) One(first.x + (flat ? MathF.Sign(far) * i * size : 0), first.y + (flat ? 0 : MathF.Sign(far) * i * size), first.rot);
        }
        return (next, placed.Exists(p => p.Id == 1) ? null : why, placed, poor);
    }

    void DrawDesign()
    {
        var plan = View.Plan; var d = Draft!; if ((A.Terminal?.Hall) != basis) { EndDesign(false); Say("The terminal has changed."); plan.End(); return; }
        ShowNames(d); View.Plans = without ?? d; bool overUi = GetViewport().GuiGetHoveredControl() is not null, drag = squareFrom is not null; plan.Orders(A); plan.Grid(true, Mouse(), true); var m = Aim(); var from = squareFrom ?? m; var at = Mouse(); var mouse = Flat(at); if (rested is { } r && r != m) rested = null;
        if (Piece == "build") plan.Taken(at, Blocked()); if (overUi && !drag) { plan.End(); return; } void Note(string main, Fit fit, string more = "", string keys = "") { Hint = main; HintFit = fit; HintMore = more; HintKeys = keys; HintPlain = false; } Color Line(Fit f) => PlanView.Tint(f) with { A = 1 };
        void Tick(int size) { if (drag && size != ticked && ticked >= 0) Sounds.Tick(size); ticked = drag ? size : -1; }
        string Extra(Hall next) { float c = Hall.Change(basis, next).cost - Hall.Change(basis, d).cost; return c > 0 ? $"+{Ui.Money(c)}" : c < 0 ? $"-{Ui.Money(-c)}" : "Free"; }
        void Floors(int room, Color c) { foreach (var (x, y, w, h) in HallView.Plates(d, (i, j) => d[i, j] == room)) plan.Box(Hall.Corner(x, y) + new V2(w, h) / 2, w, h, c, 0.02f, 0.1f); }
        void Bar((int x0, int y0, int x1, int y1) w, Color c) => plan.Box((Hall.Corner(w.x0, w.y0) + Hall.Corner(w.x1, w.y1)) / 2, w.x1 - w.x0 + 0.3f, w.y1 - w.y0 + 0.3f, c, 1.2f, 0.05f);
        (Hall next, string? why) Seen(V2 pressed) { if ((painted.draft, painted.piece, painted.from, painted.to) != (d, Piece, from, m)) { var (made, no) = Shape(from, m, pressed); painted = (d, Piece, from, m, made, no); } return (painted.next, painted.why); }
        // How many guests would have space in what is being drawn, before walls and furniture.
        string Room(Hall next) { int id = next[from.X, from.Y]; var def = id == 0 || next.KindAt(from.X, from.Y) == "hall" ? HallPlan.Room("lounge") : HallPlan.Room(next.KindAt(from.X, from.Y)); int n = id == 0 || def.Space == 0 ? 0 : (int)(next.AreaOf(id) / def.Space); return n == 0 ? "" : $"\n{(next.KindAt(from.X, from.Y) == "hall" ? "As a lounge: " : "Space for ")}{n} {(n == 1 ? "guest" : "guests")}"; }
        string Cost(Hall next) { int lost = d.Fittings.Count(f => !next.Fittings.Exists(o => o.Id == f.Id)); return Extra(next) + (lost > 0 ? $"\nRemoves {lost} {(lost == 1 ? "piece" : "pieces")}" : ""); }
        if (Piece == "build")
        {
            if (drag && from != m) (from, m) = Snug(from, m); var box = Area(from, m); int w = (int)box.Size.X, h = (int)box.Size.Y; Tick(w * 100 + h); string into = d.KindAt(from.X, from.Y);
            if (!drag && into.Length == 0 && A.Taken((int)MathF.Floor(m.X / Grounds.Cell), (int)MathF.Floor(m.Y / Grounds.Cell), A.Terminal?.Id ?? 0) is { } no) { plan.Fine.Show(box, null, Line(Fit.Bad), mouse, false, true); Note(no, Fit.Bad); plan.End(); return; }
            if (!drag) { if (rested is not null) { plan.End(); return; } plan.Fine.Show(box, null, Line(Fit.Good), mouse, false, true); Note(into.Length == 0 ? "Building" : HallPlan.Room(into).Name, Fit.Good, into.Length == 0 ? "Drag to build" : "Drag outward to extend"); plan.End(); return; }
            var (next, why) = Seen(at); var fit = why is null ? Fit.Good : Fit.Bad; plan.Fine.Show(box, null, Line(fit), mouse, true, true, 1.1f); Note(why ?? $"+{next.Area - d.Area} m²", fit, why is null ? Cost(next) + Room(next) : "");
        }
        else if (Piece == "wall")
        {
            if (MathF.Abs(m.X - from.X) >= MathF.Abs(m.Y - from.Y)) m.Y = from.Y; else m.X = from.X; var bar = (Math.Min(from.X, m.X), Math.Min(from.Y, m.Y), Math.Max(from.X, m.X), Math.Max(from.Y, m.Y)); Tick((m - from).LengthSquared());
            if (!drag || from == m) { if (rested is not null && !drag) { plan.End(); return; } Bar(bar, Line(Fit.Good) with { A = 0.7f }); Note("Wall", Fit.Good, "Drag to draw"); }
            else { var (next, why) = Seen(at); if (why is null) View.Plans = next; Bar(bar, Line(why is null ? Fit.Good : Fit.Bad) with { A = 0.45f }); int n = (int)(m - from).Length(); Note(why ?? $"Wall, {n} m", why is null ? Fit.Good : Fit.Bad, why is null ? Cost(next) + Parts(next) : ""); }
        }
        else if (Piece == "box")
        {
            var box = Area(from, m); int w = (int)box.Size.X, h = (int)box.Size.Y; Tick(w * 100 + h); if (!drag) { if (rested is not null) { plan.End(); return; } plan.Fine.Show(box, null, Line(Fit.Good), mouse, false, true); Note("Walled room", Fit.Good, "Drag inside the building"); plan.End(); return; }
            var (next, why) = Seen(at); if (why is null) View.Plans = next; plan.Fine.Show(box, null, Line(why is null ? Fit.Good : Fit.Bad), mouse, true, true); Note(why ?? $"{w * h} m²", why is null ? Fit.Good : Fit.Bad, why is null ? Cost(next) : "");
        }
        else if (Piece == "clear")
        {
            Tick(m.X * 1000 + m.Y); if (!drag || from == m) { if (WallNear(d, drag ? squareAt : at) is { } run) { Bar(run, Line(Fit.Bad) with { A = 0.6f }); var next = d.Copy(); next.Clear(run.x0, run.y0, run.x1, run.y1); Note("Remove this wall", Fit.Bad, Cost(next) + Parts(next)); } else Note("Click a wall, or drag over several", Fit.Bad); }
            else { var (next, why) = Seen(at); if (why is null) View.Plans = next; var box = new Rect2(Grounds.X0 + Math.Min(from.X, m.X), Grounds.Y0 + Math.Min(from.Y, m.Y), Math.Abs(m.X - from.X), Math.Abs(m.Y - from.Y)).Grow(0.15f); plan.Fine.Show(box, null, Line(Fit.Bad), mouse, true, true, 0, false); Note(why ?? "Remove these walls", Fit.Bad, why is null ? Cost(next) + Parts(next) : ""); }
        }
        else if (Piece == "erase")
        {
            Tick(m.X * 1000 + m.Y); var box = Area(from, m); bool click = !drag || from == m; var one = click ? PieceAt(d, drag ? squareAt : at) : null;
            if (one is not null) { Mark(one, Fit.Bad); Note($"Remove the {one.Def.Name.ToLowerInvariant()}", Fit.Bad); }
            else if (click && WallNear(d, drag ? squareAt : at) is { } run) { Bar(run, Line(Fit.Bad) with { A = 0.6f }); Note("Remove this wall", Fit.Bad); }
            else { plan.Fine.Show(box, null, Line(Fit.Bad), mouse, drag, true); Note(drag ? "Remove this part" : "Click a piece or wall, or drag over the building", Fit.Bad); }
        }
        else if (IsRoom(Piece))
        {
            var def = HallPlan.Room(Piece); int room = d[m.X, m.Y]; if (room == 0) { Note(def.Name, Fit.Good, d.Empty ? "Build first" : "Click a room"); plan.End(); return; }
            from = m; var (next, why) = Seen(at); Floors(room, Line(Fit.Good) with { A = why is null ? 0.3f : 0.14f }); bool same = d.KindAt(m.X, m.Y) == Piece; Note($"{def.Name}, {d.AreaOf(room)} m²", Fit.Good, same ? "" : d.AreaOf(room) < 4 ? "" : Cost(next) is var c && c.StartsWith("Free\n") ? c[5..] : "");
        }
        else if (IsFloor(Piece))
        {
            var box = Area(from, m); Tick((int)box.Size.X * 100 + (int)box.Size.Y); bool click = !drag || from == m; var def = HallPlan.Now.Floors[HallPlan.Floor(Piece)]; int room = d[m.X, m.Y];
            if (click && room == 0) { Note(def.Name, Fit.Good, d.Empty ? "Build first" : "Click a room, or drag"); plan.End(); return; }
            var (next, why) = Seen(at); if (click) { Floors(room, Line(Fit.Good) with { A = 0.22f }); Note(why ?? $"{def.Name}, {d.AreaOf(room)} m²", Fit.Good, why is null ? Extra(next) : ""); }
            else { if (why is null) View.Plans = next; plan.Fine.Show(box, null, Line(why is null ? Fit.Good : Fit.Bad), mouse, true, true); Note(why ?? def.Name, why is null ? Fit.Good : Fit.Bad, why is null ? Extra(next) : ""); }
        }
        else if (IsFitting(Piece))
        {
            if (rested is not null && !drag) { plan.End(); return; } var (next, why, placed, poor) = Try(Piece, at); Tick(placed.Count); foreach (var p in placed) Ghost(next, p, p.Id == 1 ? Fit.Good : Fit.Bad); int n = placed.Count(p => p.Id == 1); var def = HallPlan.Fitting(Piece);
            Note(why ?? (n > 1 ? $"{n} for {Extra(next)}" : Extra(next)), why is null ? Fit.Good : Fit.Bad, poor && n > 0 ? $"Enough money for {n}" : "", drag || def.Door ? "" : "R: rotate  ·  Drag: place a row");
        }
        else if (lifted is { } f)
        {
            var (x, y, rot, why) = Seek(without!, f.Kind, at); var ghost = f.Copy(); (ghost.X, ghost.Y, ghost.Rot) = (x, y, rot); Ghost(without!, ghost, why is null ? Fit.Good : Fit.Bad); Note(why ?? f.Def.Name, why is null ? Fit.Good : Fit.Bad, "", f.Def.Door ? "Del: remove" : "R: rotate  ·  Del: remove");
        }
        else if (PieceAt(d, at) is { } over) { Mark(over, Fit.Good); Note(over.Def.Name, Fit.Good, over.Def.Seats > 1 ? $"{over.Def.Seats} seats" : over.Def.Wage > 0 ? $"{over.Def.Staff}, {Ui.Money(over.Def.Wage)}/day" : "", "Click to move"); }
        else if (d[m.X, m.Y] is > 0 and var room)
        {
            int area = d.AreaOf(room), seats = d.Fittings.Where(o => d.RoomOf(o) == room).Sum(o => o.Def.Seats), holds = Judged.Holds.GetValueOrDefault(room); Hint = HallPlan.Room(d.KindAt(m.X, m.Y)).Name; HintPlain = true;
            HintMore = $"{area} m², {HallPlan.Now.Floors[d.FloorAt(m.X, m.Y)].Name.ToLowerInvariant()}" + (seats == 0 || HallPlan.Room(d.KindAt(m.X, m.Y)).Space == 0 ? "" : holds == 0 ? Judged.Needs.Count > 0 && area < HallPlan.Room(d.KindAt(m.X, m.Y)).Space ? ", too small" : ", can't be reached" : holds < seats ? $"\n{seats} seats, space for {holds}" : $"\n{seats} seats") + (Judged.Spacious.Contains(room) ? "\nSpacious" : "");
        }
        plan.End();

        // What a change of walls does to the rooms.
        string Parts(Hall next) => next.Rooms.Count == d.Rooms.Count ? "" : next.Rooms.Count > d.Rooms.Count ? $"\n{next.Rooms.Count} rooms" : d.Rooms.Where(r => r.Kind != "hall" && !next.Rooms.Exists(o => o.Id == r.Id)).Select(r => r.Def.Name).FirstOrDefault() is { } gone ? $"\n{gone} joins the next room" : "\nJoins the rooms";
        void Ghost(Hall h, Fitting f, Fit fit) { var face = Grounds.Dir(f.Rot); if (f.Def.Door && h.Outer(f) && h[f.Sides.Item1.x, f.Sides.Item1.y] != 0) face = -face; plan.Hold(PlanView.PieceOf(h, f), f.Center, face, fit); if (!f.Def.Door) plan.Fine.Under(Area(f.X, f.Y, f.W, f.H), Line(fit)); }
        void Mark(Fitting f, Fit fit) => plan.Fine.Under(f.Def.Door ? new(Flat(f.Center) - Vector2.One * 0.6f, Vector2.One * 1.2f) : Area(f.X, f.Y, f.W, f.H), Line(fit));
    }

    bool[] blocked = []; (int ground, int jobs, int home) blockedFor = (-1, 0, 0);
    /// <summary>The tiles where no terminal can stand. The one that is there now doesn't count.</summary>
    bool[] Blocked()
    {
        int home = A.Terminal?.Id ?? 0, jobs = A.Jobs.Aggregate(17, (k, j) => HashCode.Combine(k, j.Id)); if (blockedFor == (A.GroundVersion, jobs, home)) return blocked;
        blockedFor = (A.GroundVersion, jobs, home); blocked = new bool[Grounds.Cells]; for (int c = 0; c < blocked.Length; c++) blocked[c] = A.Taken(c % Grounds.W, c / Grounds.W, home) is not null; return blocked;
    }

    Hall? named;
    /// <summary>Writes what each room is for on its floor, while the terminal is being designed.</summary>
    void ShowNames(Hall? d)
    {
        if (d == named) return; named = d; var names = View.Plan.Fine.Names; names.Clear(); if (d is null) return;
        foreach (var r in d.Rooms)
        {
            var own = HallView.Plates(d, (i, j) => d[i, j] == r.Id).MaxBy(p => Math.Min(p.w, p.d) * 100 + p.w * p.d); if (Math.Min(own.w, own.d) < 2) continue;
            var c = Hall.Corner(own.x, own.y) + new V2(own.w, own.d) / 2; int holds = Judged.Holds.GetValueOrDefault(r.Id); names.Add((new(c.X, 0.4f, c.Y), r.Def.Name + (holds > 0 && own.w >= 7 ? $", {holds} guests" : ""), r.Kind != "hall"));
        }
    }

    void DesignPress()
    {
        var at = Mouse(); squareFrom = null; squareFrom = Aim(); squareAt = at; pulled = false; View.Plan.Fine.Press(Flat(at)); Sounds.Play(Sound.Tick, 0.8f);
        if (Piece.Length == 0 && lifted is null)
        {
            if (PieceAt(Draft!, at) is not { } f) { squareFrom = null; return; }
            lifted = f; pieceRot = f.Rot; turned = false; without = Draft!.Copy(); without.Take(f.Id); pulled = true; Sounds.Play(Sound.Drop, 1.5f);
        }
    }
    (Vector2I, Vector2I) Snug(Vector2I a, Vector2I b) { var (x0, y0, x1, y1) = Draft!.Snug(a.X, a.Y, b.X, b.Y); return (new(x0, y0), new(x1, y1)); }
    void DesignRelease()
    {
        if (squareFrom is not { } a) return; var b = Aim(); var at = Mouse(); var next = Draft!.Copy(); string? why; View.Draft.Ripple = Flat(at); bool shape = false;
        if (Piece.Length > 0 && !IsFitting(Piece))
        {
            if (Piece == "build" && a != b) (a, b) = Snug(a, b); if (Piece is "wall" or "box" && a == b) { squareFrom = null; return; }
            (next, why) = Shape(a, b, squareAt); shape = Piece is "build" or "box" || a != b && Piece != "wall" && !IsRoom(Piece);
        }
        else if (IsFitting(Piece)) (next, why, _, _) = Try(Piece, at);
        else if (lifted is { } f)
        {
            if (pulled && a == b) { pulled = false; squareFrom = null; return; }      // only picked up; the next click puts it down
            var (x, y, rot, no) = Seek(without!, f.Kind, at); why = no; if (no is null && (x, y, rot) == (f.X, f.Y, f.Rot)) { PutBack(); squareFrom = null; Sounds.Play(Sound.Drop); return; }
            why ??= next.PutAgain(f, x, y, rot);
        }
        else { squareFrom = null; return; }
        squareFrom = null; if (shape) View.Plan.Fine.Release(why is null); Sounds.Play(why is null ? Piece is "erase" or "clear" ? Sound.Drop : Sound.Place : Sound.Refuse); rested = b; if (why is null) Become(next); else Say(why, true);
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

    /// <summary>For screenshots and tests: opens the designer and draws from one place to another. A step is tool,x,y or tool,x,y,x,y in metres on the field. A question mark after the tool only points there.</summary>
    async System.Threading.Tasks.Task DrawSteps(string steps, bool hold)
    {
        RenderingServer.RenderLoopEnabled = false; Design(); await Frames(3); var all = steps.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < all.Length; i++)
        {
            var s = all[i].Split(','); string tool = s[0].TrimEnd('?'); Hold(tool == "move" ? "" : tool); hud.ShelfOf(Piece); float[] v = [.. s.Skip(1).Select(float.Parse)]; Point(OnScreen(v[0], v[1])); await Frames(2); if (s[0].EndsWith('?')) { await Frames(20); continue; } DesignPress(); if (v.Length > 2) Point(OnScreen(v[2], v[3])); await Frames(hold && i == all.Length - 1 ? 14 : 2); if (!hold || i < all.Length - 1) DesignRelease();
        }
        RenderingServer.RenderLoopEnabled = true;      // nothing is drawn before this, to save time
    }
}
