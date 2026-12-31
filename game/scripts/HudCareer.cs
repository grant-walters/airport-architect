using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>Windows that only a career has: flights and offers, airlines, grants, money and the airport itself.</summary>
public partial class Hud
{
    Career C => g.Career!;
    static Color Paint(Airline a) => new Color(a.Color).Lerp(Colors.White, 0.45f);

    void Title(string s, string under = "")
    {
        window.AddChild(Ui.Text(s, 26, Ui.Head));
        if (under.Length > 0) { var t = Ui.Text(under, 15, Ui.Soft, true); t.CustomMinimumSize = new(700, 0); window.AddChild(t); }
    }
    VBoxContainer Scroll(int width, int height)
    {
        var s = new ScrollContainer { CustomMinimumSize = new(width, height), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; window.AddChild(s);
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; box.AddThemeConstantOverride("separation", 5); s.AddChild(box);
        return box;
    }
    void Heading(Container box, string s) => box.AddChild(Ui.Text(s, 18, Ui.Head));
    static Label Cell(string s, int width, Color? c = null) { var l = Ui.Text(s, 15, c); l.CustomMinimumSize = new(width, 0); l.ClipText = true; l.TooltipText = s; l.MouseFilter = Control.MouseFilterEnum.Pass; return l; }
    static Button Small(string s, Action go, string tip = "", bool off = false) { var b = Ui.Button(s, go); b.TooltipText = tip; b.Disabled = off; return b; }

    /// <summary>Does something to the career, says why if it can't, and redraws the open window.</summary>
    void Do(Func<string?> act) { if (act() is { } why) g.Say(why); g.PlanChanged(); Again(open); }

    public void ShowWelcome() { CloseWindows(); Toggle(Window.Welcome); }
    public void ShowPanel(string name)
    {
        CloseWindows();
        Toggle(name switch { "flights" => Window.Flights, "offers" => Window.Offers, "airlines" => Window.Airlines, "grants" => Window.Grants, "money" => Window.Money, "airport" => Window.Airport, "help" => Window.Help, "welcome" => Window.Welcome, "menu" => Window.Menu, _ => Window.Review });
    }

    void Welcome()
    {
        Title($"Welcome to {C.FullName}");
        string[] lines = C.Stage == 1
            ? ["You have two parking stands, a short runway and an office with two gates. The first customers are local pilots with small planes.",
               "1. Open Offers and accept some flights. Each one flies every day until its contract ends.",
               "2. Open Grants and take two or three. They pay part of the money at once and the rest when you finish them.",
               "3. The clock is paused. Plan as long as you like, then press Space or a speed. Every plane needs passengers, fuel and a free stand, and pays when it leaves. At night, 30× and 100× pass the quiet hours.",
               "Your goal is in Airport: a longer runway, a fire station and a real terminal bring the airlines."]
            : ["This airport is ready for airlines, with a small terminal and two stands.", "1. Open Offers and accept some flights.", "2. Press Space to start the clock, watch what runs late, and fix it.", "Everything you can build is in the menu at the bottom."];
        foreach (string s in lines) { var t = Ui.Text(s, 16, Ui.White, true); t.CustomMinimumSize = new(640, 0); window.AddChild(t); }
        window.AddChild(Ui.Button("See the offers", () => ShowPanel("offers")));
    }

    // ---- Flights and offers ----

    void Timeline()
    {
        const int from = 6 * 60, to = 20 * 60 + 30;
        int stands = g.Layout.Stands; float high = stands * 30;
        var chart = new Control { CustomMinimumSize = new(1080, 24 + high) }; window.AddChild(chart);
        float X(double m) => 62 + (float)((m - from) / (to - from)) * 1010;
        for (int hr = 6; hr <= 20; hr++) { var t = Ui.Text($"{hr}:00", 12, Ui.Soft); t.Position = new(X(hr * 60) - 14, 0); chart.AddChild(t); chart.AddChild(new ColorRect { Color = new(1, 1, 1, 0.08f), Position = new(X(hr * 60), 16), Size = new(1, high) }); }
        for (int s = 0; s < stands; s++) { var t = Ui.Text($"Stand {s + 1}", 12, Ui.Soft); t.Position = new(0, 22 + s * 30); chart.AddChild(t); }
        foreach (var c in C.Contracts)
        {
            var f = c.Plan; float wide = X(f.Departs) - X(f.Arrives) - 1; bool gone = c.From <= C.Day && g.Sim!.Minute > f.Departs;
            var r = new ColorRect { Color = new Color(f.Owner.Color, gone ? 0.45f : 1), Position = new(X(f.Arrives), 18 + f.Stand * 30), Size = new(wide, 27), ClipContents = true, TooltipText = $"{f.Code} to {f.City}\n{f.Type.Name}, {f.Seats} seats\nLands {Planner.Clock(f.Arrives)}, leaves {Planner.Clock(f.Departs)}" };
            var t = Ui.Text(f.Code, 11); t.Position = new(3, -1); r.AddChild(t);
            if (wide > 58) { var u = Ui.Text($"{Planner.Clock(f.Arrives)}–{Planner.Clock(f.Departs)}", 10, new(1, 1, 1, 0.8f)); u.Position = new(3, 12); r.AddChild(u); }
            chart.AddChild(r);
        }
        // Where the day has got to
        var now = new ColorRect { Color = Ui.Gold, Size = new(2, high + 4), MouseFilter = Control.MouseFilterEnum.Ignore }; chart.AddChild(now);
        var clock = Ui.Text("now", 12, Ui.Gold); chart.AddChild(clock);
        nowLine = m => { bool on = m > from && m < to; now.Visible = clock.Visible = on; now.Position = new(X(m), 16); clock.Position = new(X(m) + 4, 12 + high - 8); };
        nowLine(g.Sim!.Minute);
    }
    Action<double>? nowLine;

    void Contracts()
    {
        const bool fixedNow = false;
        Title("Flights every day", $"Each bar is a plane on its stand, from landing to leaving. You can move a flight up to {CareerTuning.MaxShift} minutes. Contracts renew themselves if enough flights leave on time.");
        Timeline();
        foreach (var c in Planner.Clashes(g.Plan).Take(2)) window.AddChild(Ui.Text(c, 15, Ui.Bad));
        var box = Scroll(1080, Math.Min(430, 40 + C.Contracts.Count * 38));
        if (C.Contracts.Count == 0) box.AddChild(Ui.Text("No flights yet. Accept some offers.", 16, Ui.Soft));
        foreach (var c in C.Contracts.OrderBy(c => c.Departs).ToList())
        {
            var f = c.Plan; var row = new HBoxContainer(); box.AddChild(row);
            row.AddChild(Cell(f.Code, 62, Paint(f.Owner))); row.AddChild(Cell(f.City, 105)); row.AddChild(Cell($"{f.Type.Name}, {f.Seats}", 140, Ui.Soft));
            row.AddChild(Small("−", () => Do(() => C.Move(c, -5) ?? Replanned(c)), "5 minutes earlier", fixedNow)); row.AddChild(Cell($"lands {Planner.Clock(f.Arrives)}, leaves {Planner.Clock(c.Departs)}", 192)); row.AddChild(Small("+", () => Do(() => C.Move(c, 5) ?? Replanned(c)), "5 minutes later", fixedNow));
            row.AddChild(Small($"Stand {c.Stand + 1}", () => Do(() =>
            {
                string? why = null;
                for (int k = 1; k < g.Layout.Stands; k++) if ((why = C.UseStand(c, (c.Stand + k) % g.Layout.Stands)) is null) { foreach (var x in C.Contracts.ToList()) if (x != c && x.From <= C.Day) C.ReplanToday(x, g.Sim!); return Replanned(c); }
                return why ?? "There is only one stand.";
            }), "Click to use another stand", fixedNow));
            row.AddChild(Cell($"${f.Fee * f.Seats + f.Type.LandingFee + f.Type.FuelProfit:N0} full", 90, Ui.Good));
            row.AddChild(Cell(c.From > C.Day ? "from tomorrow" : c.Flown == 0 ? "new" : $"{c.OnTime} of {c.Flown} on time", 105, c.Flown > 0 && c.OnTime < c.Flown * c.Terms.OnTimeTarget ? Ui.Bad : Ui.Soft));
            row.AddChild(Cell(c.DaysLeft == 1 ? "last day" : $"{c.DaysLeft} days left", 85, Ui.Soft));
            row.AddChild(Small(c.Renew ? "Renews" : "Will end", () => Do(() => { c.Renew = !c.Renew; return null; }), "Whether to carry on when the contract runs out", fixedNow));
            bool back = C.CanHandBack(c, g.Sim);
            if (back) row.AddChild(Small("Undo", () => Do(() => { C.Cancel(c, g.Sim); return null; }), "Signed today, so you can still hand it back for free", fixedNow));
            else row.AddChild(Small("Cancel", () => Do(() => { C.Cancel(c, g.Sim); g.Say($"{f.Owner.Name} is unhappy that you broke the contract."); return null; }), "Ends it now. The airline trusts you less", fixedNow));
        }
        window.AddChild(Ui.Button($"See {C.Offers.Count} offers", () => ShowPanel("offers")));
    }

    /// <summary>Takes a changed flight into the running day, or says that it counts from tomorrow.</summary>
    string? Replanned(Contract c) => C.ReplanToday(c, g.Sim!) ? null : "Changed from tomorrow. Today's flight is already under way.";

    void OffersPage()
    {
        Title("Offers", "Accepting an offer adds a flight every day, from today if there is still time. You may ask for one change to each offer. Asking for money can end the talks.");
        Timeline();
        var box = Scroll(1080, Math.Min(500, 60 + C.Offers.Count * 78));
        if (C.Offers.Count == 0) box.AddChild(Ui.Text("No offers today. More arrive tomorrow.", 16, Ui.Soft));
        foreach (var o in C.Offers.OrderBy(o => o.Departs).ToList())
        {
            var card = new VBoxContainer(); box.AddChild(card);
            var row = new HBoxContainer(); card.AddChild(row);
            row.AddChild(Cell(o.Owner.Name, 140, Paint(o.Owner))); row.AddChild(Cell($"to {o.City}", 140)); row.AddChild(Cell($"{o.Type.Name}, {o.Type.Seats} seats", 180, Ui.Soft));
            row.AddChild(Cell($"lands {Planner.Clock(o.Arrives)}, leaves {Planner.Clock(o.Departs)}", 192));
            row.AddChild(Cell($"${o.Fee * o.Type.Seats + o.Type.LandingFee + o.Type.FuelProfit:N0} when full", 130, Ui.Good)); row.AddChild(Cell($"{o.Days} days", 65, Ui.Soft)); row.AddChild(Cell($"wants {o.OnTimeTarget:P0} on time", 145, Ui.Soft));
            var act = new HBoxContainer(); card.AddChild(act);
            string? no = C.CantAccept(o);
            act.AddChild(Small("Accept", () => Do(() => { var why = C.Accept(o, g.Sim); if (why is null && C.Contracts[^1].From > C.Day) g.Say("Signed. It is too late for today, so it starts tomorrow."); return why; }), "", no is not null));
            if (o.Countered) act.AddChild(Cell("Already answered once", 200, Ui.Soft));
            else foreach (var (name, ask, tip) in new[] { ("Ask for 10% more", Counter.MoreMoney, "A gamble: if they say no, they may take the flight elsewhere. Airlines that trust you are kinder"), ("Ask for 1 hour earlier", Counter.Earlier, ""), ("Ask for 1 hour later", Counter.Later, ""), ("Ask for twice as long", Counter.LongerContract, "") })
                act.AddChild(Small(name, () => Do(() => C.CounterOffer(o, ask).answer), tip));
            if (no is not null) act.AddChild(Cell(no, 420, Ui.Bad));
            card.AddChild(new HSeparator());
        }
        var foot = new HBoxContainer(); window.AddChild(foot);
        foot.AddChild(Ui.Button("Today's flights", () => ShowPanel("flights"))); foot.AddChild(Ui.Button("About the airlines", () => ShowPanel("airlines")));
    }

    void Airlines()
    {
        Title("Airlines", $"On-time flights build trust. Late ones, lost bags and passengers left behind cost it. Your reputation is {C.Reputation:F0} of 100, the average of everyone who has flown here.");
        foreach (var a in Airline.All.Values)
        {
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 12); window.AddChild(row);
            row.AddChild(Cell(a.Name, 140, Paint(a)));
            row.AddChild(new ProgressBar { MaxValue = 100, Value = C.Trust[a.Id], ShowPercentage = false, CustomMinimumSize = new(140, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
            row.AddChild(Cell($"{C.Trust[a.Id]:F0}", 32));
            string when = C.Stage < a.Stage ? " Comes once you are a regional airport." : C.Reputation < a.MinReputation ? $" Waits until your reputation is {a.MinReputation:F0}." : C.Trust[a.Id] < 15 ? " Has stopped calling." : "";
            var t = Ui.Text(a.About + when, 15, Ui.Soft, true); t.CustomMinimumSize = new(560, 0); row.AddChild(t);
        }
    }

    // ---- Grants ----

    void Grants()
    {
        Title("Grants", C.Mode == GameMode.Sandbox ? "Grants are part of the campaign." : $"Paid goals. Part of the money comes when you take one, the rest the moment you finish. If you sell what a grant paid for, you pay it back. You can work on {Career.MaxGrants} at once.");
        void Row(Grant gr, bool active)
        {
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10); window.AddChild(row);
            var t = new VBoxContainer { CustomMinimumSize = new(520, 0) }; row.AddChild(t);
            t.AddChild(Ui.Text(gr.Name, 16, active ? Ui.Gold : Ui.White)); var b = Ui.Text(gr.Text, 14, Ui.Soft, true); b.CustomMinimumSize = new(520, 0); t.AddChild(b);
            row.AddChild(Cell(gr.Advance > 0 ? $"${gr.Advance:N0} now, ${gr.Reward:N0} when done" : $"${gr.Reward:N0} when done", 275, Ui.Good));
            if (active) { float p = C.Progress(gr); row.AddChild(Cell(p >= gr.Target ? "Finished" : $"{p:F0} of {gr.Target:F0}", 105, p >= gr.Target ? Ui.Good : null)); row.AddChild(Small("Give up", () => Do(() => C.DropGrant(gr)), $"You pay back the ${gr.Advance:N0}")); }
            else row.AddChild(Small("Take it", () => Do(() => C.TakeGrant(gr))));
        }
        var now = Grant.All.Where(x => C.ActiveGrants.Contains(x.Id)).ToList();
        if (now.Count > 0) { Heading(window, "Working on"); foreach (var x in now) Row(x, true); }
        var next = C.OpenGrants.ToList();
        if (next.Count > 0) { Heading(window, "Available"); foreach (var x in next) Row(x, false); }
        if (C.DoneGrants.Count > 0) window.AddChild(Ui.Text($"{C.DoneGrants.Count} finished so far.", 15, Ui.Soft));
    }

    // ---- Money ----

    void MoneyPage()
    {
        Title("Money", C.Rules.FreeMoney ? "This sandbox has unlimited money." : $"You have {Ui.Money(C.Money)}. Flights pay as they leave. Staff are paid by the hour from {Planner.Clock(Tuning.OpeningMinute)} until the last flight has gone. Upkeep is paid at midnight.");
        Costs();
        if (C.History.Count > 0)
        {
            Heading(window, "Daily result");
            var days = C.History.TakeLast(20).ToList(); float top = MathF.Max(1, days.Max(d => MathF.Abs(d.Result))); bool loss = days.Exists(d => d.Result < 0);
            var chart = new Control { CustomMinimumSize = new(700, loss ? 190 : 125) }; window.AddChild(chart);
            for (int i = 0; i < days.Count; i++)
            {
                var d = days[i]; float h = MathF.Max(2, MathF.Abs(d.Result) / top * 85);
                chart.AddChild(new ColorRect { Color = d.Result >= 0 ? new("4f9d7a") : new("c0604c"), Position = new(i * 35, d.Result >= 0 ? 90 - h : 90), Size = new(29, h), TooltipText = $"Day {d.Day}: {Ui.Money(d.Result)}\n{d.OnTime} of {d.Flights} flights on time\n{d.Passengers:N0} passengers" });
                var t = Ui.Text($"{d.Day}", 12, Ui.Soft); t.Position = new(i * 35 + 8, loss ? 174 : 96); chart.AddChild(t);
            }
            window.AddChild(Ui.Text($"Best day {Ui.Money(C.History.Max(d => d.Result))}. Last day {Ui.Money(C.History[^1].Result)}, before upkeep and interest.", 15, Ui.Soft));
        }
        Heading(window, "Bank loan");
        window.AddChild(Ui.Text($"You owe {Ui.Money(C.Loan)}. The bank lends up to {Ui.Money(C.LoanLimit)} at {CareerTuning.LoanInterest * 100:F1}% a day.", 15));
        var row = new HBoxContainer(); window.AddChild(row);
        row.AddChild(Small("Borrow $5,000", () => Do(() => C.Borrow(5000)))); row.AddChild(Small("Borrow $20,000", () => Do(() => C.Borrow(20000)))); row.AddChild(Small("Repay $5,000", () => Do(() => C.Repay(5000)), "", C.Loan <= 0)); row.AddChild(Small("Repay all", () => Do(() => C.Repay(C.Loan)), "", C.Loan <= 0));
        if (C.LevyDays > 0) window.AddChild(Ui.Text($"The city takes {CareerTuning.RescueLevy:P0} of profits for {C.LevyDays} more days.", 15, Ui.Bad));
    }

    /// <summary>Where the running costs come from.</summary>
    void Costs()
    {
        var both = new HBoxContainer(); both.AddThemeConstantOverride("separation", 40); window.AddChild(both);
        VBoxContainer Column(string head) { var v = new VBoxContainer { CustomMinimumSize = new(330, 0) }; both.AddChild(v); Heading(v, head); return v; }
        void Line(VBoxContainer v, string name, string sum, Color? c = null) { var h = new HBoxContainer(); v.AddChild(h); h.AddChild(Cell(name, 230, c ?? Ui.Soft)); h.AddChild(Cell(sum, 95, c)); }
        var l = g.Layout; var a = Column($"Upkeep, {Ui.Money(l.TotalCost() * CareerTuning.UpkeepShare)} a day");
        foreach (var (name, cost) in l.Costs().Where(x => x.Cost > 0).OrderByDescending(x => x.Cost)) Line(a, name, Ui.Money(cost * CareerTuning.UpkeepShare));
        var note = Ui.Text($"Repairs, power and cleaning supplies: {CareerTuning.UpkeepShare * 100:F1}% a day of what each thing cost.", 14, Ui.Soft, true); note.CustomMinimumSize = new(330, 0); a.AddChild(note);
        var b = Column($"Staff, {Ui.Money(l.WagesPerHour())} an hour");
        foreach (var (name, count, sum) in l.Wages().Where(x => x.PerHour > 0).OrderByDescending(x => x.PerHour)) Line(b, $"{name}, {count}", Ui.Money(sum));
        if (g.Sim is { } s) Line(b, "Paid so far today", Ui.Money(s.Totals().Wages), Ui.White);
    }

    // ---- The airport ----

    void AirportPage()
    {
        Title($"{C.FullName} ({C.Code})", $"{C.StageName}, day {C.Day}. {C.FlightsHandled:N0} flights handled.");
        var titled = new HBoxContainer(); window.AddChild(titled); titled.AddChild(Cell("Title after the name", 190));
        titled.AddChild(TitlePicker.Make(C.Title, C.Unlocked, id => { g.Retitle(id); Again(Window.Airport); }));
        var need = C.NextStage();
        if (need.Count > 0)
        {
            Heading(window, "To pass the FAA inspection and become a regional airport");
            foreach (var r in need)
            {
                var row = new HBoxContainer(); window.AddChild(row);
                row.AddChild(Cell(r.Done ? "Done" : "To do", 58, r.Done ? Ui.Good : Ui.Gold)); row.AddChild(Cell(r.Text, 400)); var d = Ui.Text(r.Detail, 15, Ui.Soft, true); d.CustomMinimumSize = new(330, 0); row.AddChild(d);
            }
            window.AddChild(Small("Ask for the inspection and open to airlines", () => Do(() => { var why = C.Advance(); if (why is null) { g.ForgetUndo(); g.Say("You passed. Welcome to regional flying. Airlines are calling. You can now use the title Regional Airport."); } return why; }), "", need.Exists(r => !r.Done)));
        }
        foreach (var r in C.Ambitions())
        {
            if (r == C.Ambitions()[0]) Heading(window, "What to aim for next");
            var row = new HBoxContainer(); window.AddChild(row);
            row.AddChild(Cell(r.Done ? "Done" : "To do", 58, r.Done ? Ui.Good : Ui.Gold)); row.AddChild(Cell(r.Text, 400)); row.AddChild(Ui.Text(r.Detail, 15, Ui.Soft));
        }
    }

    // ---- After a day ----

    void Report()
    {
        var r = g.Sim!.Totals();
        Title($"Day {C.Day} so far", $"{g.Sim.Flights.Count(f => f.PushedAt >= 0)} flights gone, {g.Sim.Flights.Count(f => f.OnTime)} of them on time. {Ui.Money(r.Result)} so far.");
        if (g.Report is { } d && g.Yesterday is { } y)
        {
            window.AddChild(Ui.Text($"Day {d.Result.Day}: grade {y.Grade}, {Ui.Money(y.Result)}", 22, y.Result >= 0 ? Ui.Good : Ui.Bad));
            window.AddChild(Ui.Text($"{y.OnTime} of {y.Flights} flights on time.  {y.Boarded:N0} of {y.Passengers:N0} passengers flew.  {y.Missed} missed a flight.  Average mood {y.MoodAverage:F0} of 100.", 16));
            window.AddChild(Ui.Text(MoneyLine(y), 15, Ui.Soft));
            if (y.Lines.Count > 0) window.AddChild(Ui.Text("What went wrong, most expensive first", 18, Ui.Head));
            foreach (var l in y.Lines.Take(5)) { var line = l; window.AddChild(Ui.LinkText($"{Ui.Money(l.Cost)}   {l.Text}", Ui.White, l.At is null ? null : () => { CloseWindows(); Fly(line.At)?.Invoke(); }, 700)); }
            CareerResults(d);
        }
        if (C.History.Count > 1) { Heading(window, "Earlier days"); window.AddChild(Ui.Text(string.Join("\n", C.History.SkipLast(1).TakeLast(3).Reverse().Select(h => $"Day {h.Day}: grade {h.Grade}, {Ui.Money(h.Result)}, {h.OnTime} of {h.Flights} flights on time, {h.Missed} missed a flight")), 15, Ui.Soft)); }
        if (C.History.Count == 0) window.AddChild(Ui.Text("The first full report comes at midnight.", 15, Ui.Soft));
    }

    void CareerResults(DayReport d)
    {
        void Line(string name, float v, bool cost = false) { if (MathF.Abs(v) < 0.5f) return; var h = new HBoxContainer(); window.AddChild(h); h.AddChild(Cell(name, 200, Ui.Soft)); h.AddChild(Cell(Ui.Money(cost ? -v : v), 100, cost || v < 0 ? Ui.Bad : Ui.Good)); }
        Line("Upkeep", d.Upkeep, true); Line("Loan interest", d.Interest, true); Line("The city's share", d.Levy, true); if (!C.Rules.FreeMoney) Line("In the bank tonight", d.Money, false);
        var box = Scroll(760, Math.Min(230, 62 + 26 * (d.Trust.Count + d.News.Count)));
        if (d.Trust.Count > 0) Heading(box, "What the airlines think");
        foreach (var t in d.Trust)
        {
            var a = Airline.Get(t.Airline); var row = new HBoxContainer(); box.AddChild(row); int by = (int)MathF.Round(t.After) - (int)MathF.Round(t.Before);
            row.AddChild(Cell(a.Name, 150, Paint(a))); row.AddChild(Cell($"{t.After:F0} ({(by >= 0 ? "+" : "−")}{Math.Abs(by)})", 80, t.After >= t.Before ? Ui.Good : Ui.Bad)); row.AddChild(Cell(t.Why, 470, Ui.Soft));
        }
        if (d.News.Count > 0) Heading(box, "News");
        foreach (string s in d.News) { var t = Ui.Text(s, 15, Ui.White, true); t.CustomMinimumSize = new(700, 0); box.AddChild(t); }
        if (C.Bankrupt)
        {
            window.AddChild(Ui.Text("This airport has closed. You can go back a day from the load screen.", 17, Ui.Bad));
            window.AddChild(Ui.Button("To the title screen", () => g.Main.ShowMenu()));
        }
    }
}
