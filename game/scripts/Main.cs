using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace AirportGame;

/// <summary>
/// Entry point and title menu. For testing without hands, start with arguments after "--":
/// --play [starter|thoughtful|openbox|empty|saved], --until 06:15, --shot file.png, --view x,z,yaw,pitch,dist,
/// --overlay crowding, --why BL210, --panel flights|review, --crowdtest [seconds per step].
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
        else if (Args.TryGetValue("play", out var preset)) Show(new GameScreen(this, preset));
        else ShowMenu();
        if (Args.ContainsKey("shot") && !Args.ContainsKey("play") && !Args.ContainsKey("crowdtest")) _ = Shoot(8);
    }

    void Show(Node n) { screen?.QueueFree(); screen = n; AddChild(n); }
    public void StartGame(string preset) => Show(new GameScreen(this, preset));

    public async System.Threading.Tasks.Task Shoot(int frames)
    {
        for (int i = 0; i < frames; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(Args["shot"]);
        GetTree().Quit();
    }

    public void ShowMenu()
    {
        var menu = new Control(); menu.SetAnchorsPreset(Control.LayoutPreset.FullRect); menu.Theme = Ui.Theme;
        var back = new ColorRect { Color = new("111a22") }; back.SetAnchorsPreset(Control.LayoutPreset.FullRect); menu.AddChild(back);
        var col = new VBoxContainer { CustomMinimumSize = new(520, 0) }; col.AddThemeConstantOverride("separation", 10);
        var center = new CenterContainer(); center.SetAnchorsPreset(Control.LayoutPreset.FullRect); center.AddChild(col); menu.AddChild(center);
        col.AddChild(Ui.Text("Airport Architect", 46, Ui.Gold));
        col.AddChild(Ui.Text("First prototype. One runway, four stands, one busy morning.\nThis game was created by AI.", 17, Ui.Soft));
        col.AddChild(new Control { CustomMinimumSize = new(0, 14) });
        void Item(string t, string help, Action go) { var b = Ui.Button(t, go); b.CustomMinimumSize = new(520, 46); b.TooltipText = help; col.AddChild(b); }
        if (Saves.Exists) Item("Continue my airport", "Your last saved layout and flight plan", () => StartGame("saved"));
        Item("Starter terminal", "It works, but not well enough for the morning rush", () => StartGame("starter"));
        Item("Empty plot", "Draw everything yourself", () => StartGame("empty"));
        Item("Look at a well-planned terminal", "An example that runs every flight on time", () => StartGame("thoughtful"));
        Item("Crowd test (about 2 minutes)", "Measures frame rate with 5,000, 10,000 and 15,000 people", () => Show(new CrowdTest(this)));
        Item("Quit", "", () => GetTree().Quit());
        Show(menu);
    }
}

public static class Saves
{
    const string Path = "user://airport.json", BestPath = "user://results.txt";
    public static bool Exists => FileAccess.FileExists(Path);
    public static void Write(string json) { using var f = FileAccess.Open(Path, FileAccess.ModeFlags.Write); f?.StoreString(json); }
    public static string Read() { using var f = FileAccess.Open(Path, FileAccess.ModeFlags.Read); return f.GetAsText(); }
    public static List<float> Results()
    {
        if (!FileAccess.FileExists(BestPath)) return [];
        using var f = FileAccess.Open(BestPath, FileAccess.ModeFlags.Read);
        return [.. f.GetAsText().Split('\n').Select(s => float.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : float.NaN).Where(v => !float.IsNaN(v))];
    }
    public static void AddResult(float r)
    {
        var all = Results(); all.Add(r);
        using var f = FileAccess.Open(BestPath, FileAccess.ModeFlags.Write);
        f?.StoreString(string.Join('\n', all.Select(v => v.ToString("F0", System.Globalization.CultureInfo.InvariantCulture))));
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
