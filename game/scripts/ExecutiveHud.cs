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
            v.AddChild(Wide($"The guests of this {PlaneName(t.Plane)} are ready for {Planner.Clock(t.Wanted % 1440)}, but the runway is taken. Its first free time is {Planner.Clock(t.Next!.At % 1440)}.", 14, Ui.White, 326));
            if (others.Count > 0) v.AddChild(Wide($"In the way: {string.Join(", ", others.Select(o => $"{o.trip.Name}, {(o.move.Landing ? "landing" : "taking off")} at {Planner.Clock(o.move.At % 1440)}"))}.", 14, Ui.Soft, 326));
            var first = Ui.Main(Ui.Button("Let them go first", () => { if (g.Did(A.LetFirst(t))) g.Say($"{t.Name} leaves at {Planner.Clock(t.Next!.At % 1440)}, and the others make way."); rightKey = ""; Refresh(); })); first.TooltipText = "Moves the others to the next free time. Each of them likes you a little less for it";
            var wait = Ui.Button("Let them wait", () => { A.LetWait(t); rightKey = ""; Refresh(); }); wait.TooltipText = "More than ten minutes late costs them a star";
            v.AddChild(Row(first, wait, Ui.Button("Show", () => Fly(A.Ground.Find(t.Spot)?.Center, t.Craft)))); right.AddChild(Card(v));
        }
    }

    /// <summary>For a chosen building of this stage. Returns false for all others.</summary>
    bool FillJetThing(VBoxContainer v, Thing t)
    {
        void Take() { if (A.CantRemove(t) is null) v.AddChild(Ui.Button($"Take it away, for {Ui.Money(t.Def.Cost * FieldTuning.SellShare)} back", () => g.Did(A.OrderRemove(t)))); }
        switch (t.Kind)
        {
            case ThingKind.JetStand or ThingKind.LargeStand:
                v.AddChild(Live(rightLive, () => { var o = A.Trips.Where(x => x.State == TripState.Booked && x.Spot == t.Id).OrderBy(x => x.Moves[0].At).FirstOrDefault(); return o is null ? "Free. Only visiting jets use it." : o.Moves[0].Done ? $"{o.Name} is here, {(o.Next is { Guess: true } n ? $"and leaves about {Moment(n.At, A.Now)}" : $"and leaves at {Moment(o.Moves[1].At, A.Now)}")}." : $"{o.Name} comes at {Moment(o.Moves[0].At, A.Now)}."; }, 15, Ui.White, true, 326)); Take(); return true;
            case ThingKind.JetHangar:
                foreach (var p in A.Locals.Where(p => p.Home == t.Id)) v.AddChild(Wide($"{p.Name}, {PlaneName(p.Plane)}, {Ui.Money(p.Rent)} a day", 15, Ui.White, 326));
                int left = Aerodrome.Bays - A.Locals.Where(p => p.Home == t.Id).Sum(p => p.Type.Size); v.AddChild(Wide(left == 0 ? "All three spaces are leased." : $"{left} of {Aerodrome.Bays} spaces free. Lease them to jet owners on the waiting list.", 14, Ui.Soft, 326)); v.AddChild(Ui.Button("See who is waiting", () => Open(FieldWindow.Pilots))); Take(); return true;
            case ThingKind.Terminal:
                v.AddChild(Live(rightLive, () => $"Comfort {A.Comfort} of {ComfortPlan.Top}, {Aerodrome.LevelName(A.Comfort).ToLowerInvariant()}. {A.InLounge} of {A.Seats} seats taken.", 15, Ui.White, true, 326)); v.AddChild(Ui.Main(Ui.Button("Rooms and guests", () => Open(FieldWindow.Guests)))); Take(); return true;
            case ThingKind.FuelDepot:
                foreach (var f in A.FuelTrucks.Where(f => f.Depot == t.Id)) v.AddChild(Live(rightLive, () => A.Describe(f), 14, Ui.White, true, 326));
                var buy = Ui.Button($"Buy a fuel truck, {Ui.Money(ExecutiveTuning.TruckCost)}", () => { g.Did(A.BuyFuelTruck(t)); rightKey = ""; Refresh(); }); buy.Disabled = A.FuelTrucks.Count(f => f.Depot == t.Id) >= ExecutiveTuning.MostTrucks; buy.TooltipText = $"A depot has room for {ExecutiveTuning.MostTrucks}. Each costs {Ui.Money(ExecutiveTuning.TruckWage)} a day"; v.AddChild(buy); Take(); return true;
        }
        return false;
    }

    // ---- Guests ----

    string GuestsKey() => $"{A.BuiltComfort}{A.Comfort}{A.Reviews.Count}{A.Reviews.LastOrDefault()?.At}{string.Join(',', A.Terminal?.Rooms ?? [])}/{string.Join(',', A.Terminal?.Shut ?? [])}{A.Jobs.Count(j => j.Kind == JobKind.Room)}{string.Join('|', Aerodrome.Jets.SelectMany(p => A.Wish(p).Lacks))}{ComfortPlan.Now.Rooms.Count(r => r.Cost <= A.Money)}";
    static string Stars(int n) => new string('★', n) + new string('☆', 5 - n);

    void Guests()
    {
        int level = A.Comfort; Head("Guests", "Private planes choose where they land. Comfort decides which of them come here, and goodwill decides how many.");
        if (A.Terminal is null) { Line("There is no private terminal yet, so guests would wait in the shed. Build one next to a road, close to the jet stands.", Ui.Gold); window.AddChild(Ui.Button("Show me the buildings", () => { Close(); OpenCategory("Private jets"); })); }

        // The comfort ladder
        var ladder = new HBoxContainer(); ladder.AddThemeConstantOverride("separation", 6); window.AddChild(ladder);
        for (int i = 0; i <= ComfortPlan.Top; i++)
        {
            var p = new PanelContainer { CustomMinimumSize = new((Wd - 6 * ComfortPlan.Top) / (ComfortPlan.Top + 1), 0) }; bool on = i == level; p.AddThemeStyleboxOverride("panel", Ui.Box(on ? Ui.Accent : i < level ? Ui.Accent with { A = 0.28f } : new(1, 1, 1, 0.055f), 9, 5, 9));
            var t = Ui.Text($"{i}  {Aerodrome.LevelName(i)}", 15, on ? Ui.Ink : i < level ? Ui.White : Ui.Soft); t.HorizontalAlignment = HorizontalAlignment.Center; p.AddChild(t); ladder.AddChild(p);
        }
        if (A.Crowded) Line($"The rooms are good for {Aerodrome.LevelName(A.BuiltComfort).ToLowerInvariant()}, but guests had to stand, so until {Moment(A.CrowdedUntil, A.Now)} comfort counts one level lower.", Ui.Bad, 14);
        else if (A.Terminal is not null && level < ComfortPlan.Top) Line($"For {Aerodrome.LevelName(level + 1).ToLowerInvariant()}: {string.Join(", ", A.MissingFor(level + 1).Select(r => r.Name.ToLowerInvariant()))}.", Ui.Soft, 14);

        float spend = ComfortPlan.Now.Spend[level]; if (A.Terminal is not null) Line($"Each guest of a visiting plane spends about {Ui.Money(spend)} in the terminal{(level < ComfortPlan.Top ? $", and would spend {Ui.Money(ComfortPlan.Now.Spend[level + 1])} at {Aerodrome.LevelName(level + 1).ToLowerInvariant()}" : "")}.", Ui.Soft, 14);

        var list = List(MathF.Min(470, root.Size.Y - 355)); list.AddChild(Ui.Text("Who would come", 18, Ui.Head));
        foreach (var plane in Aerodrome.Jets)
        {
            var w = A.Wish(plane); var v = Column(660); v.AddThemeConstantOverride("separation", 2);
            v.AddChild(Row(Wide(PlaneName(plane.Id), 16, Ui.White, 230), Wide(w.Comes ? w.Curious ? "A few try you" : "They come" : "They stay away", 15, w.Comes ? w.Curious ? Ui.Gold : Ui.Good : Ui.Bad, 130), Wide($"Landing {Ui.Money(plane.LandingFee)}, fuel {Ui.Money(plane.FuelProfit)}, night {Ui.Money(plane.Night)}", 14, Ui.Soft, 280)));
            v.AddChild(Wide(w.Comes ? w.Curious ? $"Guests expect comfort {plane.Expects}, so they will miss something and many go elsewhere." : $"Guests expect comfort {plane.Expects}, and find it here." : string.Join(" ", w.Lacks), 14, w.Comes ? Ui.Soft : Ui.White, 650)); list.AddChild(Card(v));
        }

        list.AddChild(Ui.Text("Rooms and services in the terminal", 18, Ui.Head));
        foreach (var r in ComfortPlan.Now.Rooms.OrderBy(r => r.Level))
        {
            var v = Column(660); v.AddThemeConstantOverride("separation", 2); bool has = A.Terminal?.Rooms.Contains(r.Id) == true, on = A.Terminal?.Open(r.Id) == true, coming = A.Jobs.Exists(j => j.Kind == JobKind.Room && j.Room == r.Id); var cant = A.CantAddRoom(r);
            float day = r.Wage + r.Upkeep; SoftButton b;
            if (has) { b = Ui.Button(on ? "Close it" : "Open it", () => { A.SetOpen(r, !on); Refresh(); }); b.TooltipText = on ? $"Saves {Ui.Money(r.Wage)} a day in wages from tomorrow, but guests will miss it. Today is paid either way" : $"Costs {Ui.Money(r.Wage)} a day in wages"; b.Visible = r.Wage > 0; }
            else { b = Ui.Button(coming ? "Being built" : $"Build, {Ui.Money(r.Cost)}", () => g.Did(A.OrderRoom(r))); b.Disabled = coming || cant is not null || r.Cost > A.Money; b.TooltipText = cant ?? (r.Cost > A.Money ? "You can't afford it yet" : ""); if (!b.Disabled) Ui.Main(b); }
            b.Name = "Room" + r.Id;
            v.AddChild(Row(Wide(r.Name, 16, has && !on ? Ui.Soft : Ui.White, 190), Wide(has ? on ? $"Open, {Ui.Money(day)} a day" : "Closed" : $"Counts for comfort {r.Level}, {Ui.Money(day)} a day", 14, has ? on ? Ui.Good : Ui.Bad : Ui.Soft, 300), new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }, b));
            var brings = Aerodrome.Jets.Where(p => p.Expects == r.Level).ToList(); string who = has || brings.Count == 0 ? "" : $" {Aerodrome.LevelName(r.Level)} is what guests of the {string.Join(" and the ", brings.Select(p => $"{AircraftType.Get(p.Id).Model} expect, about {Ui.Money(p.LandingFee + p.FuelProfit)} a visit"))}.";
            v.AddChild(Wide(r.Help + (r.Seats > 0 ? $" {r.Seats} seats." : "") + who + (cant is not null && !has && !coming && A.Terminal is not null ? " " + cant : ""), 14, Ui.Soft, 650)); list.AddChild(Card(v));
        }

        list.AddChild(Ui.Text(A.Reviews.Count == 0 ? "No guest has told you what they thought yet." : "What guests said", 18, Ui.Head));
        foreach (var n in A.Reviews.TakeLast(12).Reverse()) list.AddChild(Row(Wide(Stars(n.Stars), 16, n.Stars >= 4 ? Ui.Gold : n.Stars == 3 ? Ui.Soft : Ui.Bad, 96), Wide($"{n.Name}, {AircraftType.Get(n.Plane).Model}", 14, Ui.Soft, 200), Wide(n.Text, 15, Ui.White, 350)));
    }

    void JetWelcome()
    {
        Head($"Welcome to {A.FullName}"); Line("Your small airfield has a paved runway, full hangars and a good name. Now private jets have heard of you. Fewer of them come than small planes, but each one pays several times as much and expects a lot more.");
        Line("Give jets a place", Ui.Head, 17); Line("Private jets has its own button at the bottom. Start with a jet stand on a taxiway, and a private terminal with a road behind it. A shed won't do for most of these guests.");
        Line("Comfort decides who comes", Ui.Head, 17); Line("Guests shows what each plane needs before it visits. Rooms in the terminal raise comfort, and longer runways and larger stands let bigger jets in.");
        Line("Guests change their minds", Ui.Head, 17); Line("A jet tells you roughly when it leaves. When the guests are done they call, and want to go in about half an hour. If the runway is taken then, you choose who waits.");
        Line("The front desk already answers simple requests. Change that in Office.", Ui.Soft); window.AddChild(Row(Ui.Button("Start the day", () => { Close(); g.SetSpeed(1); }), Ui.Button("Look around first", () => Close())));
    }
}
