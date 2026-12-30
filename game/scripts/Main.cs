using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace AirportGame;

/// <summary>
/// Entry point and title menu. For testing without hands, start with arguments after "--":
/// --play [campaign|sandbox|starter|thoughtful|openbox|empty|saved], --days 5 (automatic player first), --load slot, --menu new|load|practice,
/// --fire engine|spill, --until 06:15, --shot file.png, --view x,z,yaw,pitch,dist,
/// --overlay crowding, --why SP210, --panel flights|offers|airlines|grants|money|airport|review, --crowdtest [seconds per step].
/// </summary>
public partial class Main : Node
{
    public static Dictionary<string, string> Args = [];
    Node? screen;

    public override void _Ready()
    {
        var a = OS.GetCmdlineUserArgs();
        for (int i = 0; i < a.Length; i++)
            if (a[i].StartsWith("--")) Args[a[i][2..]] = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[i + 1] : "";
        if (Args.ContainsKey("crowdtest")) Show(new CrowdTest(this));
        else if (Args.TryGetValue("play", out var preset) && preset is "campaign" or "sandbox")
        {
            var c = preset == "campaign" ? AirportSim.Career.New("Port Merrow Regional", "PMR", AirportSim.GameMode.Campaign) : AirportSim.Career.New("Port Merrow Regional", "PMR", AirportSim.GameMode.Sandbox, new(true, true, true), 2);
            Show(new GameScreen(this, c, "test-" + preset));
        }
        else if (Args.TryGetValue("load", out var slot)) Load(slot);
        else if (Args.ContainsKey("play")) Show(new GameScreen(this, preset!));
        else if (Args.TryGetValue("menu", out var page)) { if (page == "new") ShowNew(); else if (page == "load") ShowLoad(); else ShowPractice(); }
        else ShowMenu();
        if (Args.ContainsKey("shot") && !Args.ContainsKey("play") && !Args.ContainsKey("crowdtest")) _ = Shoot(8);
    }

    /// <summary>Closing the window saves, like going to the title screen does.</summary>
    public override void _Notification(int what) { if (what == NotificationWMCloseRequest && screen is GameScreen { Career: not null } game && Args.Count == 0) game.Save(); }

    void Show(Node n) { screen?.QueueFree(); screen = n; AddChild(n); }
    public void StartGame(string preset) => Show(new GameScreen(this, preset));

    public async System.Threading.Tasks.Task Shoot(int frames)
    {
        for (int i = 0; i < frames; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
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
        col.AddChild(Ui.Text(title, 42, Ui.Gold));
        var t = Ui.Text(under, 16, Ui.Soft, true); t.CustomMinimumSize = new(width, 0); col.AddChild(t);
        col.AddChild(new Control { CustomMinimumSize = new(0, 8) });
        Show(menu);
        return col;
    }
    static Button Item(Container col, string text, string help, Action go, int width = 560)
    { var b = Ui.Button(text, go); b.CustomMinimumSize = new(width, 44); b.TooltipText = help; col.AddChild(b); return b; }

    public void ShowMenu()
    {
        var col = Page("Airport Architect", "Build 2, the small airport stage. This game was created by AI.");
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
        var col = Page("Load an airport", "Airports save themselves every morning and evening, and when you leave.", 760);
        foreach (var a in Saves.Airports().Take(9))
        {
            var row = new HBoxContainer(); col.AddChild(row);
            Item(row, $"{a.Name} ({a.Code}), day {a.Day}, {a.Kind}", "", () => Load(a.Slot), 500);
            if (Saves.HasPrevious(a.Slot)) Item(row, "Go back a day", "Loads this airport as it was before its last day ended", () => Load(a.Slot, true), 125);
            Button del = null!; del = Item(row, "Delete", "", () => { if (del.Text == "Delete") del.Text = "Really?"; else { Saves.Delete(a.Slot); ShowLoad(); } }, 110);
        }
        Item(col, "Back", "", ShowMenu, 760);
    }

    public void Load(string slot, bool previous = false)
    {
        try
        {
            var (career, sim, morning, lost) = AirportSim.SaveFile.LoadCareer(Saves.ReadAirport(slot, previous));
            var g = new GameScreen(this, career, slot, sim, morning); Show(g);
            if (lost) g.Say("The game has changed since you saved, so this day starts again from the morning.");
        }
        catch (Exception e)
        {
            GD.PrintErr(e.Message);
            var col = Page("That airport couldn't be loaded", e.Message); Item(col, "Back", "", ShowMenu);
        }
    }

    void ShowNew()
    {
        var col = Page("New airport", "Choose its name and three-letter code. Both appear on the building.");
        LineEdit Field(string label, string hint, int max)
        {
            col.AddChild(Ui.Text(label, 15, Ui.Soft));
            var e = new LineEdit { PlaceholderText = hint, MaxLength = max, CustomMinimumSize = new(560, 42) }; col.AddChild(e); return e;
        }
        var name = Field("Name", "For example, Port Merrow Regional", 40); var code = Field("Code", "Three letters", 3);
        bool typed = false; code.TextChanged += t => { typed = t.Length > 0; int at = code.CaretColumn; code.Text = t.ToUpperInvariant(); code.CaretColumn = at; };
        name.TextChanged += t => { if (!typed) code.Text = AirportSim.Career.SuggestCode(t); };
        col.AddChild(Ui.Text("Mode", 15, Ui.Soft));
        var modes = new HBoxContainer(); col.AddChild(modes);
        var options = new VBoxContainer(); var campaign = Ui.Button("Campaign", () => { }, true); var sandbox = Ui.Button("Sandbox", () => { }, true);
        foreach (var b in new[] { campaign, sandbox }) { b.CustomMinimumSize = new(276, 40); modes.AddChild(b); }
        var about = Ui.Text("", 15, Ui.Soft, true); about.CustomMinimumSize = new(560, 0); col.AddChild(about); col.AddChild(options);
        CheckBox Tick(string text, bool on) { var c = new CheckBox { Text = text, ButtonPressed = on, FocusMode = Control.FocusModeEnum.None }; options.AddChild(c); return c; }
        var free = Tick("Unlimited money", true); var regional = Tick("Start as a regional airport, with a small airline terminal", true); var keen = Tick("Every airline already trusts you", true); var fires = Tick("Fires and fuel spills can happen", true);
        void Pick(bool sand)
        {
            campaign.SetPressedNoSignal(!sand); sandbox.SetPressedNoSignal(sand); options.Visible = sand;
            about.Text = sand ? "Build what you like. Choose what to switch on." : "Start with two parking stands and a small office. Win over the local pilots, then open to airlines.";
        }
        campaign.Pressed += () => Pick(false); sandbox.Pressed += () => Pick(true); Pick(false);
        var problem = Ui.Text("", 15, Ui.Bad); col.AddChild(problem);
        Item(col, "Open the airport", "", () =>
        {
            if (AirportSim.Career.CheckName(name.Text, code.Text) is { } why) { problem.Text = why; return; }
            bool sand = sandbox.ButtonPressed;
            var c = AirportSim.Career.New(name.Text, code.Text, sand ? AirportSim.GameMode.Sandbox : AirportSim.GameMode.Campaign,
                sand ? new(free.ButtonPressed, fires.ButtonPressed, keen.ButtonPressed) : null, sand && regional.ButtonPressed ? 2 : 1, 1 + (int)(GD.Randi() % 100000));
            var g = new GameScreen(this, c, Saves.NewSlot(c.Code)); Show(g); g.Save();
        });
        Item(col, "Back", "", ShowMenu);
        name.GrabFocus();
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
    public static void Delete(string slot) { DirAccess.RemoveAbsolute(FileOf(slot)); if (HasPrevious(slot)) DirAccess.RemoveAbsolute(PreviousOf(slot)); }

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
                list.Add(new(file[..^5], c.GetProperty("Name").GetString()!, c.GetProperty("Code").GetString()!, c.GetProperty("Day").GetInt32(),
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

/// <summary>Shared look for buttons, panels and text.</summary>
public static class Ui
{
    public static readonly Color Gold = new("f4c95d"), Soft = new("a9b8c4"), Bad = new("ff8f7a"), Good = new("8fe0a8"), White = new("eef3f6");
    static Theme? theme;
    public static Theme Theme => theme ??= Make();

    static StyleBoxFlat Box(string c, float a, int pad = 10, int radius = 8) => new()
    {
        BgColor = new Color(c, a), CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = pad, ContentMarginRight = pad, ContentMarginTop = pad * 0.6f, ContentMarginBottom = pad * 0.6f,
    };

    static Theme Make()
    {
        var t = new Theme { DefaultFontSize = 15 };
        t.SetStylebox("panel", "PanelContainer", Box("16222d", 0.93f, 12));
        t.SetStylebox("normal", "Button", Box("263846", 1, 8)); t.SetStylebox("hover", "Button", Box("34506a", 1, 8)); t.SetStylebox("pressed", "Button", Box("a87a1c", 1, 8));
        t.SetStylebox("disabled", "Button", Box("1c2831", 1, 8)); t.SetStylebox("focus", "Button", new StyleBoxEmpty());
        t.SetStylebox("normal", "LineEdit", Box("0e171f", 1, 10)); t.SetStylebox("focus", "LineEdit", Box("1c2f3f", 1, 10)); t.SetFontSize("font_size", "LineEdit", 18);
        foreach (var st in new[] { "normal", "hover", "pressed", "disabled" }) t.SetStylebox(st, "OptionButton", t.GetStylebox(st == "pressed" ? "hover" : st, "Button"));
        t.SetStylebox("focus", "OptionButton", new StyleBoxEmpty()); t.SetStylebox("panel", "PopupMenu", Box("16222d", 0.98f)); t.SetStylebox("hover", "PopupMenu", Box("34506a", 1, 4, 4));
        t.SetColor("font_color", "Button", White); t.SetColor("font_color", "Label", White); t.SetColor("font_disabled_color", "Button", new("5c6b76"));
        t.SetStylebox("panel", "TooltipPanel", Box("0b1218", 0.97f)); t.SetColor("font_color", "TooltipLabel", White);
        t.SetStylebox("background", "ProgressBar", Box("0e171f", 1, 2, 4)); t.SetStylebox("fill", "ProgressBar", Box("4f9d7a", 1, 2, 4));
        return t;
    }

    public static Label Text(string s, int size = 15, Color? c = null, bool wrap = false)
    {
        var l = new Label { Text = s, LabelSettings = new LabelSettings { FontSize = size, FontColor = c ?? White } };
        if (wrap) { l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; }
        return l;
    }
    public static Button Button(string s, Action go, bool toggle = false)
    {
        var b = new Button { Text = s, ToggleMode = toggle, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += go;
        return b;
    }
    /// <summary>A wrapped line of text that can be clicked.</summary>
    public static Control LinkText(string s, Color c, Action? go, int width)
    {
        if (go is null) { var plain = Text(s, 15, c, true); plain.CustomMinimumSize = new(width, 0); return plain; }
        var b = Button(s, go); b.Alignment = HorizontalAlignment.Left; b.AutowrapMode = TextServer.AutowrapMode.WordSmart; b.CustomMinimumSize = new(width, 0);
        b.AddThemeColorOverride("font_color", c);
        return b;
    }
    public static void Clear(Node n) { foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); } }
    public static string Money(float v) => (v < 0 ? "-$" : "$") + MathF.Abs(v).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
}
