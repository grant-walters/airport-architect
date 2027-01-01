using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace AirportGame;

/// <summary>
/// Entry point and title menu. For testing without hands, start with arguments after "--":
/// --play [field|executive|campaign|sandbox|starter|thoughtful|openbox|empty|saved], --days 5 (automatic player first), --load slot, --menu new|load|practice,
/// --menu new --name Tylero fills in the name and --titles opens the title list, --fire engine|spill, --until 06:15, --shot file.png, --view x,z,yaw,pitch,dist,
/// --run [seconds] keeps the clock going after --until instead of pausing, --speed 4 sets how fast, for clips with --write-movie,
/// --light 21:30 shows another hour, --weather rain|storm|fog|gale and more shows weather, --lights on gives the small airfield its lights,
/// --quality low|medium|high|ultra, --lightning 1 for thunderstorms, --near 0 to 1 for how many flashes land close, --flashes off|soft|full, --flash 1 holds a flash still, --town 0 to 6 for the size of the town,
/// --overlay crowding, --why SP210, --panel flights|offers|airlines|grants|money|airport|review, --crowdtest [seconds per step].
/// </summary>
public partial class Main : Node
{
    public static Dictionary<string, string> Args = [];
    public const string Version = "build 11, time range trial 1";
    Node? screen;

    public override void _Ready()
    {
        AddChild(new Sounds()); AddChild(new Music()); var a = OS.GetCmdlineUserArgs();
        for (int i = 0; i < a.Length; i++)
            if (a[i].StartsWith("--")) Args[a[i][2..]] = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[i + 1] : "";
        Graphics.Start();
        if (Args.ContainsKey("crowdtest")) Show(new CrowdTest(this));
        else if (Args.TryGetValue("play", out var preset) && preset is "campaign" or "sandbox")
        {
            var c = preset == "campaign" ? AirportSim.Career.New("Port Merrow", "PMR", AirportSim.GameMode.Campaign) : AirportSim.Career.New("Port Merrow", "PMR", AirportSim.GameMode.Sandbox, new(true, true, true), 2);
            Show(new GameScreen(this, c, "test-" + preset));
        }
        else if (preset == "field") Show(new FieldScreen(this, AirportSim.Aerodrome.New("Port Merrow", "PMR", Args.TryGetValue("seed", out var luck) ? int.Parse(luck) : 1), "test-field"));
        else if (preset is not null && AirportSim.Scenario.Get(preset) is { } ready) Show(new FieldScreen(this, ready.Make("Port Merrow", "PMR", Args.TryGetValue("seed", out var luck2) ? int.Parse(luck2) : 1, "field"), "test-" + preset));
        else if (Args.TryGetValue("load", out var slot)) Load(slot);
        else if (Args.ContainsKey("play")) Show(new GameScreen(this, preset!));
        else if (Args.TryGetValue("menu", out var page)) { if (page == "new") ShowNew(); else if (page == "load") ShowLoad(); else ShowPractice(); }
        else ShowMenu();
        if (Args.ContainsKey("shot") && !Args.ContainsKey("play") && !Args.ContainsKey("crowdtest")) _ = Shoot(8);
    }

    /// <summary>Closing the window saves, like going to the title screen does.</summary>
    public override void _Notification(int what) { if (what != NotificationWMCloseRequest || Args.Count > 0) return; if (screen is GameScreen { Career: not null } game) game.Save(); if (screen is FieldScreen field) field.Save(); }

    /// <summary>
    /// However the game is closed, work on other cores ends first. Godot 4.8 can wait forever while closing if small jobs, such as
    /// preparing shaders, are still in line (WorkerThreadPool::exit_languages_threads: threads that went to sleep while the line wasn't
    /// empty are never woken). Low priority jobs run in order, so once one at the end of the line is done, the line is empty.
    /// </summary>
    public override void _ExitTree()
    {
        if (!AirportSim.Background.Finish(3000)) GD.PrintErr("Closed while work on other cores was still going.");
        WorkerThreadPool.WaitForTaskCompletion(WorkerThreadPool.AddTask(Callable.From(() => { }), false, "last in line"));
    }

    /// <summary>The airport's title picks the music, and the player can change it at any time.</summary>
    public override void _Process(double delta) => Music.For(screen switch
    {
        FieldScreen f => AirportSim.AirportTitle.Tune(f.A.Name, f.A.Title, 1), GameScreen g => AirportSim.AirportTitle.Tune(g.Career?.Name ?? "", g.Career?.Title ?? "", g.Career?.Stage ?? 2), _ => "",
    });

    void Show(Node n) { screen?.QueueFree(); screen = n; AddChild(n); }
    public void StartGame(string preset) => Show(new GameScreen(this, preset));

    public async System.Threading.Tasks.Task Shoot(int frames)
    {
        for (int i = 0; i < frames; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GD.Print($"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1000:F0}k triangles with shadows");
        GetViewport().GetTexture().GetImage().SavePng(Args["shot"]);
        GetTree().Quit();
    }

    // ---- Title screens ----

    VBoxContainer Page(string title, string under, int width = 560)
    {
        var menu = new Control(); menu.SetAnchorsPreset(Control.LayoutPreset.FullRect); menu.Theme = Ui.Theme;
        var back = new ColorRect { Color = new("111a22") }; back.SetAnchorsPreset(Control.LayoutPreset.FullRect); menu.AddChild(back);
        var col = new VBoxContainer { CustomMinimumSize = new(width, 0) }; col.AddThemeConstantOverride("separation", 9);
        var center = new CenterContainer(); center.SetAnchorsPreset(Control.LayoutPreset.FullRect); center.AddChild(col); menu.AddChild(center);
        col.AddChild(Ui.Text(title, 42, Ui.Head));
        var t = Ui.Text(under, 16, Ui.Soft, true); t.CustomMinimumSize = new(width, 0); col.AddChild(t);
        col.AddChild(new Control { CustomMinimumSize = new(0, 8) });
        Show(menu);
        return col;
    }
    static Button Item(Container col, string text, string help, Action go, int width = 560)
    { var b = Ui.Button(text, go); b.CustomMinimumSize = new(width, 44); b.TooltipText = help; col.AddChild(b); return b; }

    public void ShowMenu()
    {
        var col = Page("Airport Architect", $"{char.ToUpper(Version[0])}{Version[1..]}, with a trial of scheduling by time ranges under New airport, Scenarios. This game was created by AI.");
        var saved = Saves.Airports();
        if (saved.Count > 0) { var last = saved[0]; Item(col, $"Continue {last.Name} ({last.Code}), day {last.Day}", "Your most recent airport", () => Load(last.Slot)); }
        Item(col, "New airport", "Start a campaign or a sandbox", ShowNew);
        if (saved.Count > 0) Item(col, "Load an airport", "", ShowLoad);
        Item(col, "Practice mornings", "One busy morning to play again and again, from the first prototype", ShowPractice);
        Item(col, "Crowd test (about 2 minutes)", "Measures frame rate with 5,000, 10,000 and 15,000 people", () => Show(new CrowdTest(this)));
        Item(col, "Quit", "", () => GetTree().Quit());
    }

    void ShowPractice()
    {
        var col = Page("Practice mornings", "The same 12 flights every time, with a fixed budget. Find what makes them late, fix it, and beat your last result.");
        if (Saves.Exists) Item(col, "Continue my practice terminal", "Your last saved layout and flight plan", () => StartGame("saved"));
        Item(col, "Starter terminal", "It works, but not well enough for the morning rush", () => StartGame("starter"));
        Item(col, "Empty plot", "Draw everything yourself", () => StartGame("empty"));
        Item(col, "Look at a well-planned terminal", "An example that runs every flight on time", () => StartGame("thoughtful"));
        Item(col, "Back", "", ShowMenu);
    }

    void ShowLoad()
    {
        var col = Page("Load an airport", "Airports save themselves every midnight, and when you leave.", 760);
        foreach (var a in Saves.Airports().Take(9))
        {
            var row = new HBoxContainer(); col.AddChild(row);
            Item(row, $"{a.Name} ({a.Code}), day {a.Day}, {a.Kind}", "", () => Load(a.Slot), 500);
            if (Saves.HasPrevious(a.Slot)) Item(row, "Go back a day", "Loads this airport as it was just before its last midnight", () => Load(a.Slot, true), 125);
            Button del = null!; del = Item(row, "Delete", "", () => { if (del.Text == "Delete") del.Text = "Really?"; else { Saves.Delete(a.Slot); ShowLoad(); } }, 110);
        }
        Item(col, "Back", "", ShowMenu, 760);
    }

    public void Load(string slot, bool previous = false)
    {
        try
        {
            string json = Saves.ReadAirport(slot, previous);
            if (AirportSim.Aerodrome.IsField(json)) { Show(new FieldScreen(this, AirportSim.Aerodrome.Load(json), slot)); return; }
            var saved = AirportSim.SaveFile.LoadCareer(json);
            var g = new GameScreen(this, saved.Career, slot, saved); Show(g);
            if (saved.DayLost) g.Say("The game has changed since you saved, so this day starts again from the morning.");
        }
        catch (Exception e)
        {
            GD.PrintErr(e.Message);
            var col = Page("That airport couldn't be loaded", e.Message); Item(col, "Back", "", ShowMenu);
        }
    }

    void ShowNew()
    {
        var col = Page("New airport", "Choose its name and three-letter code.");
        LineEdit Field(string label, string hint, int max)
        {
            col.AddChild(Ui.Text(label, 15, Ui.Soft));
            var e = new LineEdit { PlaceholderText = hint, MaxLength = max, CustomMinimumSize = new(560, 42) }; col.AddChild(e); return e;
        }
        var name = Field("Name", "For example, Port Merrow", 40);
        col.AddChild(Ui.Text("Title after the name (you can change it later)", 15, Ui.Soft)); var titles = new HBoxContainer(); col.AddChild(titles);
        var full = Ui.Text("", 19, Ui.Head, true); full.CustomMinimumSize = new(560, 0); col.AddChild(full);
        string title = "", usual = "municipal"; bool own = false;
        var code = Field("Code", "Three letters", 3);
        bool typed = false; code.TextChanged += t => { typed = t.Length > 0; int at = code.CaretColumn; code.Text = t.ToUpperInvariant(); code.CaretColumn = at; };
        col.AddChild(Ui.Text("Mode", 15, Ui.Soft));
        var modes = new HBoxContainer(); col.AddChild(modes);
        var options = new VBoxContainer(); var campaign = Ui.Button("Campaign", () => { }, true); var jets = Ui.Button("Scenarios", () => { }, true); var later = Ui.Button("Airline stages", () => { }, true); var sandbox = Ui.Button("Sandbox", () => { }, true);
        foreach (var b in new[] { campaign, jets, later, sandbox }) { b.CustomMinimumSize = new(135, 40); modes.AddChild(b); }
        var about = Ui.Text("", 15, Ui.Soft, true); about.CustomMinimumSize = new(560, 0); col.AddChild(about); col.AddChild(options);
        var starts = new HBoxContainer(); col.AddChild(starts); col.MoveChild(starts, about.GetIndex()); var chosen = AirportSim.Scenario.All[0]; const string Ready = "Port Merrow", ReadyCode = "PMR";
        CheckBox Tick(string text, bool on) { var c = new CheckBox { Text = text, ButtonPressed = on, FocusMode = Control.FocusModeEnum.None }; options.AddChild(c); return c; }
        var free = Tick("Unlimited money", true); var regional = Tick("Start as a regional airport, with a small airline terminal", true); var keen = Tick("Every airline already trusts you", true); var fires = Tick("Fires and fuel spills can happen", true);
        int Stage() => sandbox.ButtonPressed && regional.ButtonPressed ? 2 : 1;
        // Follows the usual title for the start chosen, until the player picks one. A title typed in the name wins over the usual one.
        void ShowTitle()
        {
            usual = AirportSim.AirportTitle.Starting(Stage());
            if (own && title.Length > 0 && !AirportSim.Career.Unlocked(AirportSim.AirportTitle.All.First(t => t.Id == title), Stage())) own = false;
            if (!own) title = AirportSim.AirportTitle.IsTyped(name.Text) ? "" : usual;
            foreach (var old in titles.GetChildren()) { titles.RemoveChild(old); old.QueueFree(); }
            var list = TitlePicker.Make(title, t => AirportSim.Career.Unlocked(t, Stage()), id => { own = true; title = id; ShowTitle(); });
            list.CustomMinimumSize = new(560, 40); titles.AddChild(list);
            bool empty = name.Text.Trim().Length == 0;
            full.Text = AirportSim.AirportTitle.Full(empty ? "Your Name" : name.Text, title); full.Modulate = new(1, 1, 1, empty ? 0.5f : 1);
        }
        name.TextChanged += t => { if (!typed) code.Text = AirportSim.Career.SuggestCode(t); ShowTitle(); };
        regional.Pressed += ShowTitle;
        void Pick(int mode)
        {
            campaign.SetPressedNoSignal(mode == 0); later.SetPressedNoSignal(mode == 1); sandbox.SetPressedNoSignal(mode == 2); jets.SetPressedNoSignal(mode == 3); options.Visible = mode == 2; starts.Visible = mode == 3;
            if (mode == 3 && name.Text.Length == 0) { name.Text = Ready; code.Text = ReadyCode; } else if (mode != 3 && name.Text == Ready) { name.Text = ""; if (!typed) code.Text = ""; }      // a scenario can start right away
            foreach (Button b in starts.GetChildren()) b.SetPressedNoSignal(b.Name == chosen.Id);
            about.Text = mode == 0 ? "Start with a dirt strip, a shed and two local pilots, and make it a place people want to fly to. This is the first stage, and the first jets come later."
                : mode == 3 ? chosen.About
                : mode == 1 ? "The airport from build 4: a small office with two stands, then airlines. It will be reworked to follow on from the campaign." : "The airport from build 4, with what you like switched on.";
            ShowTitle();
        }
        foreach (var x in AirportSim.Scenario.All) { var b = Ui.Button(x.Name, () => { chosen = x; Pick(3); }, true); b.Name = x.Id; b.CustomMinimumSize = new(181, 40); starts.AddChild(b); }
        campaign.Pressed += () => Pick(0); later.Pressed += () => Pick(1); jets.Pressed += () => Pick(3); sandbox.Pressed += () => Pick(2); Pick(0);
        var problem = Ui.Text("", 15, Ui.Bad); col.AddChild(problem);
        var start = Item(col, "Open the airport", "", () =>
        {
            if (AirportSim.Career.CheckName(name.Text, code.Text) is { } why) { problem.Text = why; return; }
            bool sand = sandbox.ButtonPressed; int luck = 1 + (int)(GD.Randi() % 100000);
            if (jets.ButtonPressed)
            {   // some take a few seconds to get ready, so the work happens on another core
                string called = name.Text, letters = code.Text, slot = Saves.NewSlot(letters.Trim().ToUpperInvariant()), with = title; Page("Getting the airport ready", chosen.About);
                System.Threading.Tasks.Task.Run(() => { 
                    AirportSim.Aerodrome? made = null; string why = ""; try { made = chosen.Make(called, letters, luck, with); } catch (Exception e) { why = e.Message; }
                    Callable.From(() => { if (made is null) { GD.PrintErr(why); Item(Page("That scenario couldn't be made", why), "Back", "", ShowMenu); return; } var f = new FieldScreen(this, made, slot); Show(f); f.Save(); }).CallDeferred();
                }); return;
            }
            if (campaign.ButtonPressed) { var f = new FieldScreen(this, AirportSim.Aerodrome.New(name.Text, code.Text, luck, title), Saves.NewSlot(code.Text.Trim().ToUpperInvariant())); Show(f); f.Save(); return; }
            var c = AirportSim.Career.New(name.Text, code.Text, sand ? AirportSim.GameMode.Sandbox : AirportSim.GameMode.Campaign,
                sand ? new(free.ButtonPressed, fires.ButtonPressed, keen.ButtonPressed) : null, Stage(), luck, title);
            var g = new GameScreen(this, c, Saves.NewSlot(c.Code)); Show(g); g.Save();
        });
        Item(col, "Back", "", ShowMenu);
        if (Args.TryGetValue("name", out var given)) { name.Text = given; code.Text = AirportSim.Career.SuggestCode(given); ShowTitle(); }
        if (Args.TryGetValue("scenarios", out var which)) { chosen = AirportSim.Scenario.Get(which) ?? chosen; Pick(3); if (Args.ContainsKey("open")) start.EmitSignal(Button.SignalName.Pressed); }      // --menu new --scenarios busy --open on
        if (Args.ContainsKey("titles")) titles.GetChild<OptionButton>(0).CallDeferred(OptionButton.MethodName.ShowPopup);
        name.GrabFocus();
    }
}

/// <summary>The list of airport titles. Locked ones are grey and say what unlocks them.</summary>
public static class TitlePicker
{
    public static OptionButton Make(string chosen, Func<AirportSim.AirportTitle, bool> unlocked, Action<string> pick)
    {
        var b = new OptionButton { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new(390, 0) }; var ids = new List<string>();
        void Add(string id, string text, bool off = false) { b.AddItem(text); b.SetItemDisabled(ids.Count, off); ids.Add(id); }
        if (chosen.Length == 0) Add("", "As typed");
        foreach (var t in AirportSim.AirportTitle.All) { bool open = unlocked(t); Add(t.Id, open ? t.Text : $"{t.Text} (unlocks {t.Hint})", !open); }
        b.Select(Math.Max(0, ids.IndexOf(chosen)));
        b.ItemSelected += i => Callable.From(() => pick(ids[(int)i])).CallDeferred();
        return b;
    }
}

public static class Saves
{
    const string Path = "user://airport.json", BestPath = "user://results.txt", Folder = "user://airports";
    public static bool Exists => FileAccess.FileExists(Path);
    public static void Write(string json) => Put(Path, json);
    public static string Read() => Get(Path);
    static string Get(string path) { using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read); return f.GetAsText(); }

    /// <summary>Writes beside the old file first, so a crash or a full disk can't destroy a save.</summary>
    static void Put(string path, string text)
    {
        using (var f = FileAccess.Open(path + ".new", FileAccess.ModeFlags.Write)) { if (f is null || !f.StoreString(text)) { GD.PrintErr($"Could not save {path}: {FileAccess.GetOpenError()}"); return; } }
        DirAccess.RenameAbsolute(path + ".new", path);
    }

    // ---- Airports ----

    public sealed record Entry(string Slot, string Name, string Code, int Day, string Kind, ulong When);
    static string FileOf(string slot) => $"{Folder}/{slot}.json";
    static string PreviousOf(string slot) => $"{Folder}/{slot}.previous";
    public static string NewSlot(string code) => $"{code}-{(long)Time.GetUnixTimeFromSystem()}";
    public static void WriteAirport(string slot, string json) { DirAccess.MakeDirRecursiveAbsolute(Folder); Put(FileOf(slot), json); }
    public static string ReadAirport(string slot, bool previous) => Get(previous ? PreviousOf(slot) : FileOf(slot));
    public static bool HasPrevious(string slot) => FileAccess.FileExists(PreviousOf(slot));
    public static void KeepPrevious(string slot) { if (FileAccess.FileExists(FileOf(slot))) DirAccess.CopyAbsolute(FileOf(slot), PreviousOf(slot)); }
    public static void Delete(string slot) { DirAccess.RemoveAbsolute(FileOf(slot)); if (HasPrevious(slot)) DirAccess.RemoveAbsolute(PreviousOf(slot)); if (FileAccess.FileExists(LogOf(slot))) DirAccess.RemoveAbsolute(LogOf(slot)); }

    /// <summary>The play log of an airport. It opens in any spreadsheet.</summary>
    public static string LogOf(string slot) => $"{Folder}/{slot}.log.csv";
    public static void AppendLog(string slot, string lines)
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder); string path = LogOf(slot); bool old = FileAccess.FileExists(path);
        using var f = FileAccess.Open(path, old ? FileAccess.ModeFlags.ReadWrite : FileAccess.ModeFlags.Write); if (f is null) { GD.PrintErr($"Could not write {path}: {FileAccess.GetOpenError()}"); return; }
        if (old) f.SeekEnd(); else f.StoreString(AirportSim.PlayLog.Columns + "\n"); f.StoreString(lines);
    }

    /// <summary>Saved airports, newest first. Files that can't be read are left out.</summary>
    public static List<Entry> Airports()
    {
        var list = new List<Entry>();
        if (!DirAccess.DirExistsAbsolute(Folder)) return list;
        foreach (string file in DirAccess.GetFilesAt(Folder))
        {
            if (!file.EndsWith(".json")) continue;
            try
            {
                using var d = System.Text.Json.JsonDocument.Parse(Get($"{Folder}/{file}")); var c = d.RootElement.GetProperty("Career");
                list.Add(new(file[..^5], AirportSim.AirportTitle.Full(c.GetProperty("Name").GetString()!, c.TryGetProperty("Title", out var title) ? title.GetString()! : ""), c.GetProperty("Code").GetString()!, c.GetProperty("Day").GetInt32(),
                    c.GetProperty("Mode").GetString()!.ToLowerInvariant(), FileAccess.GetModifiedTime($"{Folder}/{file}")));
            }
            catch (Exception e) { GD.PrintErr($"{file}: {e.Message}"); }
        }
        return [.. list.OrderByDescending(e => e.When)];
    }

    // ---- Practice results ----

    public static List<float> Results()
    {
        if (!FileAccess.FileExists(BestPath)) return [];
        return [.. Get(BestPath).Split('\n').Select(s => float.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : float.NaN).Where(v => !float.IsNaN(v))];
    }
    public static void AddResult(float r)
    {
        var all = Results(); all.Add(r);
        Put(BestPath, string.Join('\n', all.Select(v => v.ToString("F0", System.Globalization.CultureInfo.InvariantCulture))));
    }
}
