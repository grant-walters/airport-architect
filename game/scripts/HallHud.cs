using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>The panels for designing a terminal: cards for walls, rooms, floors and furniture, and a checklist with the price and the Build button.</summary>
public partial class FieldHud
{
    readonly List<(SoftButton b, string piece)> pieces = []; readonly List<(SoftButton b, string shelf)> shelves = []; PanelContainer mainDock = null!, designDock = null!; SoftButton undoDesign = null!, redoDesign = null!;
    static readonly string[] Shelves = ["Building", "Rooms", "Floors", "Furniture"];

    void MakeDesignDock()
    {
        designDock = Ui.Glass(new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, Visible = false }); bottom.AddChild(designDock); var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 6); designDock.AddChild(row);
        void Tool(string name, string icon, string tip, string piece) { var b = WithIcon(Ui.Button(name, () => g.Hold(piece), true), icon); Tall(b); b.Name = "Design" + name; b.TooltipText = tip; row.AddChild(b); pieces.Add((b, piece)); }
        Tool("Move", "move", "Move furniture and doors (M)", ""); Tool("Erase", "remove", "Erase pieces, walls and building (X)", "erase"); row.AddChild(new VSeparator());
        foreach (string s in Shelves) { var b = WithIcon(Ui.Button(s, () => OpenShelf(s), true), s switch { "Building" => "buildings", "Rooms" => "rooms", "Floors" => "floors", _ => "guests" }); Tall(b); b.TooltipText = "Next menu: B"; row.AddChild(b); shelves.Add((b, s)); }
        row.AddChild(new VSeparator()); undoDesign = WithIcon(Ui.Button("Undo", g.UndoDesign), "undo"); undoDesign.TooltipText = "Ctrl+Z"; redoDesign = WithIcon(Ui.Button("Redo", g.RedoDesign), "redo"); redoDesign.TooltipText = "Ctrl+Y"; foreach (var b in new[] { undoDesign, redoDesign }) { Tall(b); row.AddChild(b); }
        undoDesign.Name = "UndoDesign"; redoDesign.Name = "RedoDesign"; fixedPieces = pieces.Count;
    }
    int fixedPieces; string shelfNow = "";
    public void OpenDesign() { category = ""; OpenShelf("Building", false); }
    /// <summary>Opens the menu this piece is in.</summary>
    public void ShelfOf(string piece) { string s = FieldScreen.IsRoom(piece) ? "Rooms" : HallPlan.Floor(piece) >= 0 ? "Floors" : piece is "build" or "wall" or "box" or "clear" or "door" or "car" ? "Building" : piece is "" or "erase" ? shelfNow : "Furniture"; if (s != shelfNow) OpenShelf(s, false); }
    public void NextShelf() => OpenShelf(Shelves[(Array.IndexOf(Shelves, shelfNow) + 1) % Shelves.Length]);
    void OpenShelf(string name, bool drop = true)
    {
        if (drop) g.Hold(""); shelfNow = name; NewShelf(name); pieces.RemoveRange(fixedPieces, pieces.Count - fixedPieces);
        void Pick(string id, string label, string price, string tip)
        {
            var b = PictureCard(label, price, tip, Pictures.Piece(id, name == "Furniture" ? new(92, 56) : new(112, 60), this), () => g.Hold(id), name == "Furniture" ? new(100, 106) : new(122, 110)); b.Name = "Piece" + id; items.AddChild(b); pieces.Add((b, id));
        }
        var p = HallPlan.Now; void Fittings(bool doors) { foreach (var f in p.Fittings.Where(f => f.Door == doors)) Pick(f.Id, f.Name, $"${f.Cost:N0}", $"{f.Help}{(f.Wage > 0 ? $"\n{f.Staff}: {Ui.Money(f.Wage)}/day" : "")}{(f.In is { } where && f.Id != "plant" && !doors ? $"\nRoom: {string.Join(" or ", where.Select(k => HallPlan.Room(k).Name.ToLowerInvariant()))}" : "")}"); }
        switch (name)
        {
            case "Building":
                Pick("build", "Building", $"${p.BuildingCost} / m²", "Outside walls, a roof and bare concrete. Start inside a room to extend it, floor included."); items.AddChild(new VSeparator());
                Pick("wall", "Wall", "Free", "Drag a straight line inside the building. Doors go in walls."); Pick("box", "Walled room", "Free", "Four walls at once."); Pick("clear", "Remove walls", "Free", "Rooms that open up to each other become one."); items.AddChild(new VSeparator()); Fittings(true); break;
            case "Rooms": foreach (var r in p.Rooms.OrderBy(r => r.Id switch { "lounge" => 0, "hall" => 9, _ => 2 })) Pick(r.Id, r.Name, "", r.Help); break;
            case "Floors": foreach (var f in p.Floors) Pick(f.Id, f.Name, f.Cost > 0 ? $"${f.Cost:F0} / m²" : "Free", f.Help); break;
            default: Fittings(false); break;
        }
        items.AddChild(about); aboutNothing = about.Text = name switch { "Building" => "Drag out the building, then divide it with walls.", "Rooms" => "Click a walled-off part to say what it's for.", "Floors" => "Click to lay a whole room, or drag over a part.", _ => "Click to place one, drag to place a row." };
    }

    void UpdateDesign()
    {
        bool on = g.Designing; if (mainDock.Visible == on) { mainDock.Visible = !on; designDock.Visible = on; } if (!on) return;
        foreach (var (b, p) in pieces) b.SetPressedNoSignal(g.Piece == p); foreach (var (b, s) in shelves) b.SetPressedNoSignal(shelfNow == s); undoDesign.Disabled = !g.CanUndo; redoDesign.Disabled = !g.CanRedo;
        var card = tips.Keys.FirstOrDefault(b => b.IsHovered()) ?? pieces.Skip(fixedPieces).FirstOrDefault(x => x.piece == g.Piece).b; string text = card is null ? aboutNothing : tips[card]; if (about.Text != text) about.Text = text;
    }

    string DesignKey() => g.Draft is { } d ? $"design {d.GetHashCode()} {A.GroundVersion} {A.Jobs.Count} {A.Money >= Hall.Change(A.Terminal?.Hall, d).cost}" : "";
    /// <summary>The checklist beside the plan: how comfortable it is, what the next level needs, and what it costs.</summary>
    void FillDesign()
    {
        if (g.Draft is not { } d) return; var r = g.Judged; var v = Column(326); v.AddThemeConstantOverride("separation", 5);
        v.AddChild(Ui.Text("Private terminal", 18, Ui.Head)); v.AddChild(Ladder(r.Usable ? r.Level : 0, 326)); v.AddChild(new Control { CustomMinimumSize = new(0, 2) });
        Checklist(v, r, 326); if (r.Closed is { } closed && !d.Empty && r.Level > 0) v.AddChild(Wide(closed, 14, Ui.Bad, 326));
        if (!d.Empty)
        {
            v.AddChild(new HSeparator()); var (cost, hours, back) = Hall.Change(A.Terminal?.Hall, d); v.AddChild(Pair("Seats", $"{r.Seats}")); v.AddChild(Pair("Size", $"{d.Area} m²")); v.AddChild(Pair("Running costs", $"{Ui.Money(d.Wages + d.Upkeep)}/day")); if (hours > 0) v.AddChild(Pair("Build time", $"{Hours(hours / Math.Min(A.Terminal is null ? ThingDef.Get(ThingKind.Terminal).Crew : 6, A.Trucks.Count * FieldTuning.BuildersPerTruck))}")); if (back > 0) v.AddChild(Pair("Refund", Ui.Money(back))); if (cost > 0 && cost <= A.Money) v.AddChild(Row(Ui.Text("Money left", 14, Ui.Soft).With(l => l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill), Live(rightLive, () => Ui.Money(A.Money - cost), 14, Ui.White)));
            var no = A.CantBuild(d); bool poor = cost > A.Money; var build = Ui.Main(Ui.Button(cost > 0 ? $"Build {Ui.Money(cost)}" : "Build", g.BuildDesign)); build.Name = "BuildDesign"; build.CustomMinimumSize = new(150, 36); build.Disabled = no is not null || poor; build.TooltipText = no ?? (poor ? $"You have {Ui.Money(MathF.Max(0, A.Money))}" : !r.Usable ? "Guests can't use it yet" : "");
            var reset = Ui.Button("Reset", g.ResetDesign); reset.Disabled = !g.Changed; reset.TooltipText = A.Terminal is null ? "Clear the plan" : "Undo all changes"; v.AddChild(new Control { CustomMinimumSize = new(0, 2) }); v.AddChild(Row(build, reset, Ui.Button("Close", () => g.EndDesign()))); if (poor) v.AddChild(Wide($"Not enough money: {Ui.Money(cost - A.Money)} short", 14, Ui.Bad, 326));
        }
        else v.AddChild(g.Reordering ? Ui.Button("Close", () => g.EndDesign()) : Row(Ui.Button("Ready-made", ReadyMade), Ui.Button("Close", () => g.EndDesign())));
        right.AddChild(Card(v)); right.AddChild(new HSeparator());
    }
    void ReadyMade() { g.EndDesign(false); OpenCategory("Private jets"); g.Pick(FieldTool.Thing, ThingKind.Terminal); }
    static string Hours(double h) => h < 0.75 ? $"{Math.Max(10, Math.Round(h * 6) * 10):F0} minutes" : h < 1.5 ? "1 hour" : $"{h:F0} hours";
    static HBoxContainer Pair(string a, string b) { var l = Ui.Text(a, 14, Ui.Soft); l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; return Row(l, Ui.Text(b, 14)); }

    /// <summary>One step for each comfort level, lit up to the one that is reached.</summary>
    static Control Ladder(int level, float width)
    {
        var v = Column((int)width); v.AddThemeConstantOverride("separation", 4); var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 4);
        for (int i = 1; i <= ComfortPlan.Top; i++) { var p = new PanelContainer { CustomMinimumSize = new((width - 4 * (ComfortPlan.Top - 1)) / ComfortPlan.Top, 7) }; p.AddThemeStyleboxOverride("panel", Ui.Box(i <= level ? Ui.Accent : new(1, 1, 1, 0.1f), 0, 0, 4)); row.AddChild(p); }
        v.AddChild(Row(Wide("Comfort", 15, Ui.Soft, 62), Ui.Text(level == 0 ? "None" : Aerodrome.LevelName(level), 16, level > 0 ? Ui.Accent : Ui.Soft))); v.AddChild(row); return v;
    }

    /// <summary>What the next level needs, as a list to tick off. Levels that are reached or far off take one line.</summary>
    static void Checklist(VBoxContainer v, HallReport r, float width)
    {
        for (int level = 1; level <= ComfortPlan.Top; level++)
        {
            var needs = r.Needs.Where(n => n.Level == level).ToList(); bool done = level <= r.Level; if (needs.Count == 0) continue; string name = Aerodrome.LevelName(level);
            if (level > r.Level + 1) { v.AddChild(Wide(needs.All(n => n.Done) ? $"{name}: ready" : $"{name}: {string.Join(", ", needs.Where(n => !n.Done).Select(n => n.Text.ToLowerInvariant()))}", 13, Ui.Soft with { A = 0.75f }, width)); continue; }
            var head = Ui.Text(name, 16, done ? Ui.Good : Ui.White); head.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; v.AddChild(Row(head, Ui.Text($"{needs.Count(n => n.Done)}/{needs.Count}", 14, done ? Ui.Good : Ui.Soft))); if (done) continue;
            foreach (var n in needs) v.AddChild(Row(Ui.Text(n.Done ? "✓" : "○", 14, n.Done ? Ui.Good : Ui.Soft), Wide(n.Text, 14, n.Done ? Ui.Good : Ui.White, 0).With(l => l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill), Ui.Text(n.Detail, 13, Ui.Gold)));
        }
    }
}

static class Tweak { public static T With<T>(this T o, Action<T> change) { change(o); return o; } }
