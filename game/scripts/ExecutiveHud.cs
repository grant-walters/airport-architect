using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>Panels of the executive stage: what jet guests expect, jets that want to leave now, fuel trucks and jet hangars.</summary>
public partial class FieldHud
{
    /// <summary>Next to the requests: jets whose guests want to leave while the runway is taken.</summary>
    void FillImpatient()
    {
        foreach (var t in A.Impatient.OrderBy(t => t.DecideBy))
        {
            var v = Column(326); v.AddThemeConstantOverride("separation", 4); double given = Math.Max(1, t.DecideBy - A.Now); var others = A.InFrontOf(t);
            v.AddChild(Row(Wide($"{t.Name} wants to leave now", 16, Ui.Gold, 326))); v.AddChild(new Fuse(() => (float)((t.DecideBy - A.Now) / given)));
            v.AddChild(Wide($"{PlaneName(t.Plane)}  ·  wants {Planner.Clock(t.Wanted % 1440)}, next free {Planner.Clock(t.Next!.At % 1440)}", 14, Ui.White, 326));
            if (others.Count > 0) v.AddChild(Wide($"Runway taken by {string.Join(", ", others.Select(o => $"{o.trip.Name}, {(o.move.Landing ? "landing" : "taking off")} at {Planner.Clock(o.move.At % 1440)}"))}", 14, Ui.Soft, 326));
            var first = Ui.Main(Ui.Button("Let go first", () => { if (g.Did(A.LetFirst(t))) g.Say($"{t.Name} leaves at {Planner.Clock(t.Next!.At % 1440)}, the others move."); rightKey = ""; Refresh(); })); first.TooltipText = "Moves the others back. Costs a little goodwill";
            var wait = Ui.Button("Wait", () => { A.LetWait(t); rightKey = ""; Refresh(); }); wait.TooltipText = "More than 10 minutes late costs a star";
            v.AddChild(Row(first, wait, Ui.Button("Show", () => Fly(A.Ground.Find(t.Spot)?.Center, t.Craft)))); right.AddChild(Card(v));
        }
    }

    /// <summary>For a chosen building of this stage. Returns false for all others.</summary>
    bool FillJetThing(VBoxContainer v, Thing t)
    {
        void Take() { if (A.CantRemove(t) is null) v.AddChild(Sell(t)); }
        switch (t.Kind)
        {
            case ThingKind.JetStand or ThingKind.LargeStand:
                v.AddChild(Live(rightLive, () => { var o = A.Trips.Where(x => x.State == TripState.Booked && x.Spot == t.Id).OrderBy(x => x.Moves[0].At).FirstOrDefault(); return o is null ? "Free for visiting private planes" : o.Moves[0].Done ? $"{o.Name} is here, {(o.Next is { Guess: true } n ? $"and leaves about {Moment(n.At, A.Now)}" : $"and leaves at {Moment(o.Moves[1].At, A.Now)}")}." : $"{o.Name} comes at {Moment(o.Moves[0].At, A.Now)}."; }, 15, Ui.White, true, 326)); Take(); return true;
            case ThingKind.JetHangar:
                foreach (var p in A.Locals.Where(p => p.Home == t.Id)) v.AddChild(Wide($"{p.Name}, {PlaneName(p.Plane)}, {Ui.Money(p.Rent)}/day", 15, Ui.White, 326));
                int left = Aerodrome.Bays - A.Locals.Where(p => p.Home == t.Id).Sum(p => p.Type.Size); v.AddChild(Wide($"{left} of {Aerodrome.Bays} spaces free", 14, Ui.Soft, 326)); v.AddChild(Ui.Button("Waiting list", () => Open(FieldWindow.Pilots))); Take(); return true;
            case ThingKind.Terminal:
                v.AddChild(Live(rightLive, () => $"{A.InLounge} / {A.Seats} seats taken", 15, Ui.White, true, 326)); v.AddChild(Ladder(A.Comfort, 326)); foreach (var r_ in t.Hall!.Rooms.Where(r_ => A.Report?.Holds.ContainsKey(r_.Id) == true)) { int id = r_.Id; v.AddChild(Live(rightLive, () => $"{r_.Def.Name}{(A.Report?.Spacious.Contains(id) == true ? ", spacious" : "")}: {A.GuestsIn(id)} / {A.Report?.Holds.GetValueOrDefault(id)}, {A.Fullness(id).ToLowerInvariant()}", 14, Ui.Soft, true, 326)); } if (A.Crowded) v.AddChild(Wide($"Too crowded: comfort is 1 level lower until {Moment(A.CrowdedUntil, A.Now)}", 14, Ui.Bad, 326)); if (A.Report is { } r) Checklist(v, r, 326); v.AddChild(new HSeparator()); Staff(v, 326); v.AddChild(Pair("Running costs", $"{Ui.Money(t.Hall!.Wages + t.Upkeep)}/day"));
                var edit = Ui.Main(Ui.Button("Edit terminal", g.Design)); edit.Disabled = A.HallJob is { Started: true } || A.Jobs.Exists(j => j.Thing?.Id == t.Id && j.Kind != JobKind.Hall); edit.TooltipText = edit.Disabled ? "Work is already ordered" : ""; var acts = Row(edit, Ui.Button("Guests", () => Open(FieldWindow.Guests))); if (A.CantRemove(t) is null) acts.AddChild(Sell(t)); v.AddChild(acts); return true;
            case ThingKind.FuelDepot:
                foreach (var f in A.FuelTrucks.Where(f => f.Depot == t.Id)) v.AddChild(Live(rightLive, () => A.Describe(f), 14, Ui.White, true, 326));
                var buy = Ui.Button($"Buy fuel truck {Ui.Money(ExecutiveTuning.TruckCost)}", () => { g.Did(A.BuyFuelTruck(t)); rightKey = ""; Refresh(); }); buy.Disabled = A.FuelTrucks.Count(f => f.Depot == t.Id) >= ExecutiveTuning.MostTrucks; buy.TooltipText = $"{Ui.Money(ExecutiveTuning.TruckWage)}/day each, up to {ExecutiveTuning.MostTrucks} per depot"; v.AddChild(buy); Take(); return true;
        }
        return false;
    }


    /// <summary>Everyone who works in the terminal, each with a switch that saves the wage.</summary>
    void Staff(VBoxContainer v, float width)
    {
        foreach (var f in A.Terminal?.Hall?.Fittings.Where(f => f.Def.Wage > 0).OrderBy(f => f.Def.Wage) ?? Enumerable.Empty<Fitting>())
        {
            var b = Ui.Button(f.Shut ? "Open" : "Close", () => { A.SetOpen(f, f.Shut); rightKey = windowKey = ""; Refresh(); }); b.Name = $"Staff{f.Id}"; b.TooltipText = f.Shut ? "" : $"Saves {Ui.Money(f.Def.Wage)}/day from tomorrow"; b.CustomMinimumSize = new(64, 0); var name = Wide(f.Def.Name, 14, f.Shut ? Ui.Soft : Ui.White, 0); name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; var row = Row(name, Ui.Text(f.Shut ? "Closed" : $"{Ui.Money(f.Def.Wage)}/day", 14, f.Shut ? Ui.Bad : Ui.Soft), b); row.CustomMinimumSize = new(width, 0); v.AddChild(row);
        }
    }

    // ---- Guests ----

    string GuestsKey() => $"{A.BuiltComfort}{A.Comfort}{A.Reviews.Count}{A.Reviews.LastOrDefault()?.At}{A.Terminal?.Hall?.GetHashCode()}/{string.Join(',', A.Terminal?.Hall?.Fittings.Where(f => f.Shut).Select(f => f.Id) ?? [])}/{A.HallJob?.Started}{string.Join('|', Aerodrome.Jets.SelectMany(p => A.Wish(p).Lacks))}";
    static string Stars(int n) => new string('★', n) + new string('☆', 5 - n);

    void Guests()
    {
        int level = A.Comfort; Head("Guests", "Comfort decides which planes visit. Goodwill decides how many.");
        if (A.Terminal is null) { Line("No private terminal. Only the odd Jack Air will visit until you build one.", Ui.Gold); window.AddChild(Ui.Main(Ui.Button("Design a terminal", g.Design))); }

        // The comfort ladder
        var ladder = new HBoxContainer(); ladder.AddThemeConstantOverride("separation", 6); window.AddChild(ladder);
        for (int i = 0; i <= ComfortPlan.Top; i++)
        {
            var p = new PanelContainer { CustomMinimumSize = new((Wd - 6 * ComfortPlan.Top) / (ComfortPlan.Top + 1), 0) }; bool on = i == level; p.AddThemeStyleboxOverride("panel", Ui.Box(on ? Ui.Accent : i < level ? Ui.Accent with { A = 0.28f } : new(1, 1, 1, 0.055f), 9, 5, 9));
            var t = Ui.Text($"{i}  {Aerodrome.LevelName(i)}", 15, on ? Ui.Ink : i < level ? Ui.White : Ui.Soft); t.HorizontalAlignment = HorizontalAlignment.Center; p.AddChild(t); ladder.AddChild(p);
        }
        if (A.Crowded) Line($"Too crowded: comfort is 1 level lower until {Moment(A.CrowdedUntil, A.Now)}", Ui.Bad, 14);
        else if (A.Terminal is not null && level < ComfortPlan.Top) Line($"Needed for {Aerodrome.LevelName(level + 1)}: {string.Join(", ", A.MissingFor(level + 1).Select(n => n.Text.ToLowerInvariant()))}", Ui.Soft, 14);

        float spend = ComfortPlan.Now.Spend[level]; if (A.Terminal is not null) Line($"Spending per guest: {Ui.Money(spend)}{(level < ComfortPlan.Top ? $" ({Ui.Money(ComfortPlan.Now.Spend[level + 1])} at {Aerodrome.LevelName(level + 1)})" : "")}", Ui.Soft, 14);

        var list = List(MathF.Min(470, root.Size.Y - 355)); list.AddChild(Ui.Text("Planes", 18, Ui.Head));
        foreach (var plane in Aerodrome.Jets)
        {
            var w = A.Wish(plane); var v = Column(660); v.AddThemeConstantOverride("separation", 2);
            v.AddChild(Row(Wide(PlaneName(plane.Id), 16, Ui.White, 230), Wide(w.Comes ? w.Shed ? "Now and then" : w.Curious ? "Few visits" : "Visits" : "Won't visit", 15, w.Comes ? w.Curious || w.Shed ? Ui.Gold : Ui.Good : Ui.Bad, 130), Wide($"Landing {Ui.Money(plane.LandingFee)}, fuel {Ui.Money(plane.FuelProfit)}, night {Ui.Money(plane.Night)}", 14, Ui.Soft, 280)));
            v.AddChild(Wide(w.Comes ? w.Shed ? "Build a terminal for more visits" : w.Curious ? $"Wants comfort {plane.Expects}, 1 more than you have" : $"Wants comfort {plane.Expects}" : string.Join(" ", w.Lacks), 14, w.Comes ? Ui.Soft : Ui.White, 650)); list.AddChild(Card(v));
        }

        if (A.Terminal is not null) { var v = Column(660); v.AddThemeConstantOverride("separation", 4); list.AddChild(Row(Ui.Text("Terminal", 18, Ui.Head), new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }, Ui.Button("Edit terminal", g.Design))); Staff(v, 650); list.AddChild(Card(v)); }

        list.AddChild(Ui.Text(A.Reviews.Count == 0 ? "No reviews yet" : "Reviews", 18, Ui.Head));
        foreach (var n in A.Reviews.TakeLast(12).Reverse()) list.AddChild(Row(Wide(Stars(n.Stars), 16, n.Stars >= 4 ? Ui.Gold : n.Stars == 3 ? Ui.Soft : Ui.Bad, 96), Wide($"{n.Name}, {AircraftType.Get(n.Plane).Model}", 14, Ui.Soft, 200), Wide(n.Text, 15, Ui.White, 350)));
    }

    void JetWelcome()
    {
        Head(A.FullName, "Private planes pay far more and expect far more.");
        Line("Start here", Ui.Head, 17); Line("Build a jet stand on a taxiway and a private terminal beside a road. Without a terminal only the odd Jack Air visits.");
        Line("Comfort", Ui.Head, 17); Line("Rooms and furniture in the terminal raise comfort, and comfort attracts bigger jets. See Guests for what each plane needs.");
        Line("Departures", Ui.Head, 17); Line("Jets leave when their guests are done, about 30 minutes after they call. If the runway is taken, you choose who waits.");
        window.AddChild(Row(Ui.Main(Ui.Button("Start", () => { Close(); g.SetSpeed(1); })), Ui.Button("Stay paused", () => Close())));
    }
}
