using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace AirportGame;

/// <summary>Shared look and movement for buttons, panels and text.</summary>
public static class Ui
{
    /// <summary>Gold is only for things that need a look. Headings are white.</summary>
    public static readonly Color Gold = new("ffcc66"), Soft = new("9fabb8"), Bad = new("ff8a7a"), Good = new("7fe3a6"), White = new("f3f6f9"), Head = White, Ink = new("12181f"), Accent = new("5fd08f"), Well = new(0, 0, 0, 0.32f);
    static Theme? theme; static Font? font, strong;
    public static Theme Theme => theme ??= Make();
    /// <summary>The computer's own clean typeface, so no font has to come with the game.</summary>
    public static Font Font => font ??= new SystemFont { FontNames = ["Segoe UI", "Inter", "SF Pro Text", "Noto Sans", "sans-serif"], FontWeight = 400, Antialiasing = TextServer.FontAntialiasing.Gray };
    public static Font Strong => strong ??= new SystemFont { FontNames = ["Segoe UI", "Inter", "SF Pro Text", "Noto Sans", "sans-serif"], FontWeight = 600, Antialiasing = TextServer.FontAntialiasing.Gray };

    public static StyleBoxFlat Box(Color c, float across = 12, float down = 6, int radius = 9) => new()
    {
        BgColor = c, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius, CornerDetail = 8,
        ContentMarginLeft = across, ContentMarginRight = across, ContentMarginTop = down, ContentMarginBottom = down,
    };
    static StyleBoxFlat Edged(StyleBoxFlat b, float light, int shadow) { b.BorderWidthLeft = b.BorderWidthRight = b.BorderWidthTop = b.BorderWidthBottom = 1; b.BorderColor = new(1, 1, 1, light); b.BorderBlend = false; b.ShadowColor = new(0, 0, 0, 0.22f); b.ShadowSize = shadow; b.ShadowOffset = new(0, 3); return b; }

    static Theme Make()
    {
        var t = new Theme { DefaultFontSize = 15, DefaultFont = Font }; var panel = Ink with { A = 0.95f };
        t.SetStylebox("panel", "PanelContainer", Edged(Box(panel, 14, 10, 14), 0.09f, 10)); t.SetStylebox("panel", "PopupMenu", Edged(Box(panel with { A = 0.99f }, 8, 8, 10), 0.1f, 8)); t.SetStylebox("panel", "TooltipPanel", Edged(Box(new("0a0e13", 0.97f), 11, 7, 8), 0.1f, 6));
        foreach (var kind in new[] { "Button", "OptionButton" })
        {
            t.SetStylebox("normal", kind, Box(new(1, 1, 1, 0.07f))); t.SetStylebox("hover", kind, Box(new(1, 1, 1, 0.14f))); t.SetStylebox("pressed", kind, Box(kind == "Button" ? White : new(1, 1, 1, 0.18f))); t.SetStylebox("disabled", kind, Box(new(1, 1, 1, 0.03f))); t.SetStylebox("focus", kind, new StyleBoxEmpty());
            t.SetColor("font_color", kind, White); t.SetColor("font_hover_color", kind, White); t.SetColor("font_disabled_color", kind, new(1, 1, 1, 0.28f)); t.SetColor("icon_disabled_color", kind, new(1, 1, 1, 0.28f));
        }
        foreach (var s in new[] { "font_pressed_color", "font_hover_pressed_color", "icon_pressed_color", "icon_hover_pressed_color" }) t.SetColor(s, "Button", Ink);
        // Switches: the theme that comes with the engine flashes bright and dark boxes behind them.
        foreach (var kind in new[] { "CheckBox", "CheckButton" })
        {
            foreach (var s in new[] { "normal", "pressed", "disabled", "focus" }) t.SetStylebox(s, kind, Box(new(1, 1, 1, 0), 6, 5)); foreach (var s in new[] { "hover", "hover_pressed" }) t.SetStylebox(s, kind, Box(new(1, 1, 1, 0.07f), 6, 5));
            foreach (var s in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" }) t.SetColor(s, kind, White);
            if (kind == "CheckBox") { t.SetIcon("checked", kind, Pictures.Icon("done", 0.9f)); t.SetIcon("unchecked", kind, Pictures.Icon("todo", 0.9f)); }
        }
        t.SetStylebox("hover_pressed", "OptionButton", Box(new(1, 1, 1, 0.18f))); foreach (var s in new[] { "font_pressed_color", "font_hover_pressed_color", "font_focus_color" }) t.SetColor(s, "OptionButton", White); t.SetColor("font_hover_color", "PopupMenu", White);
        t.SetStylebox("normal", "LineEdit", Box(Well, 12, 8)); t.SetStylebox("focus", "LineEdit", Edged(Box(Well, 12, 8), 0.5f, 0)); t.SetFontSize("font_size", "LineEdit", 18);
        t.SetStylebox("hover", "PopupMenu", Box(new(1, 1, 1, 0.12f), 4, 3, 6)); t.SetColor("font_disabled_color", "PopupMenu", Soft); t.SetColor("font_color", "Label", White); t.SetColor("font_color", "TooltipLabel", White);
        t.SetStylebox("background", "ProgressBar", Box(Well, 2, 2, 5)); t.SetStylebox("fill", "ProgressBar", Box(Accent, 2, 2, 5));
        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = new(1, 1, 1, 0.09f), Thickness = 1 }); t.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = new(1, 1, 1, 0.12f), Thickness = 1, Vertical = true, GrowBegin = -4, GrowEnd = -4 });
        t.SetStylebox("scroll", "VScrollBar", Box(new(1, 1, 1, 0.03f), 3, 0, 3)); foreach (var (s, a) in new[] { ("grabber", 0.18f), ("grabber_highlight", 0.32f), ("grabber_pressed", 0.45f) }) t.SetStylebox(s, "VScrollBar", Box(new(1, 1, 1, a), 3, 0, 3));
        return t;
    }

    static ShaderMaterial? frost; static readonly List<WeakReference<Control>> glazed = []; static bool frosted = true;
    /// <summary>Can be turned off to measure what the blur costs.</summary>
    public static bool Frosted { set { frosted = value; foreach (var g in glazed) if (g.TryGetTarget(out var c) && GodotObject.IsInstanceValid(c)) c.Material = value ? frost : null; } }
    /// <summary>Makes a panel frosted glass.</summary>
    public static T Glass<T>(T panel) where T : Control { frost ??= new() { Shader = GD.Load<Shader>("res://shaders/frost.gdshader") }; if (frosted) panel.Material = frost; glazed.Add(new(panel)); return panel; }

    public static Label Text(string s, int size = 15, Color? c = null, bool wrap = false)
    {
        var l = new Label { Text = s, LabelSettings = new LabelSettings { FontSize = size, FontColor = c ?? White, Font = size >= 16 ? Strong : Font } };
        if (wrap) { l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; }
        return l;
    }
    public static SoftButton Button(string s, Action go, bool toggle = false)
    {
        var b = new SoftButton { Text = s, ToggleMode = toggle, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += () => { Sounds.Play(Sound.Tap); go(); };
        return b;
    }
    /// <summary>The button most people will want, filled with color.</summary>
    public static SoftButton Main(SoftButton b) { b.Rest = Accent; b.Lit = Accent.Lightened(0.22f); foreach (var s in new[] { "font_color", "font_hover_color", "font_pressed_color" }) b.AddThemeColorOverride(s, Ink); b.AddThemeFontOverride("font", Strong); return b; }
    /// <summary>A button that sells, removes, cancels or ends something.</summary>
    public static SoftButton Danger(SoftButton b) { b.Rest = Bad with { A = 0.85f }; b.Lit = Bad.Lightened(0.15f); foreach (var s in new[] { "font_color", "font_hover_color", "font_pressed_color" }) b.AddThemeColorOverride(s, Ink); b.AddThemeFontOverride("font", Strong); return b; }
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

    static readonly StyleBoxFlat pill = Edged(Box(Ink with { A = 0.93f }, 10, 4, 13), 0.12f, 4);
    /// <summary>A small label with round ends, drawn onto a control.</summary>
    public static void Pill(CanvasItem on, Vector2 middle, string text, Color c, int size = 15) { float w = Strong.GetStringSize(text, fontSize: size).X + 22, h = size + 11; middle = middle.Round(); on.DrawStyleBox(pill, new(middle.X - w / 2, middle.Y - h / 2, w, h)); on.DrawString(Strong, new(middle.X - w / 2, middle.Y + size * 0.36f), text, HorizontalAlignment.Center, w, size, c); }

    sealed class Shown { public bool On; public Tween? Move; }
    static readonly ConditionalWeakTable<Control, Shown> states = [];
    /// <summary>Fades and slides something in or out. Can be called every frame: it only acts when the answer changes.</summary>
    /// <param name="from">Where it comes from and goes to, in pixels from its place.</param>
    public static void Reveal(Control c, bool on, Vector2 from, float seconds = 0.2f, float wait = 0, float small = 1)
    {
        if (!states.TryGetValue(c, out var s)) { s = new() { On = c.Visible && !on }; states.Add(c, s); }
        if (s.On == on) { if (!on && s.Move is null) c.Visible = false; return; }
        s.On = on; s.Move?.Kill(); s.Move = null; c.MouseBehaviorRecursive = on ? Control.MouseBehaviorRecursiveEnum.Inherited : Control.MouseBehaviorRecursiveEnum.Disabled;
        if (!c.IsInsideTree()) { c.Visible = on; return; }
        c.OffsetTransformEnabled = c.OffsetTransformVisualOnly = true; c.OffsetTransformPivotRatio = new(0.5f, 0.5f);
        if (on && (!c.Visible || wait > 0 || c.Modulate.A > 0.99f)) { c.Modulate = c.Modulate with { A = 0 }; c.OffsetTransformPosition = from; c.OffsetTransformScale = Vector2.One * small; }
        if (on) c.Visible = true;
        var t = s.Move = c.CreateTween().SetParallel(); float length = on ? seconds : seconds * 0.6f; t.TweenProperty(c, "modulate:a", on ? 1f : 0f, length).SetDelay(wait);
        t.TweenProperty(c, "offset_transform_position", on ? Vector2.Zero : from * 0.6f, length).SetDelay(wait).SetTrans(on ? Tween.TransitionType.Back : Tween.TransitionType.Quad).SetEase(on ? Tween.EaseType.Out : Tween.EaseType.In);
        t.TweenProperty(c, "offset_transform_scale", Vector2.One * (on ? 1 : small), length).SetDelay(wait).SetTrans(Tween.TransitionType.Cubic).SetEase(on ? Tween.EaseType.Out : Tween.EaseType.In);
        t.Finished += () => { s.Move = null; if (!s.On) c.Visible = false; };
    }
}

/// <summary>A button whose color flows from one state to the next, and which gives a little under a press.</summary>
public partial class SoftButton : Button
{
    readonly StyleBoxFlat box = Ui.Box(new(1, 1, 1, 0.07f)); float hover, on, down; bool held;
    public Color Rest = new(1, 1, 1, 0.07f), Lit = new(1, 1, 1, 0.16f), On = Ui.White;
    /// <summary>How far it rises under the mouse, for cards.</summary>
    public float Lift;
    public SoftButton()
    {
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) AddThemeStyleboxOverride(s, box);
        ButtonDown += () => held = true; ButtonUp += () => held = false; OffsetTransformEnabled = OffsetTransformVisualOnly = true; OffsetTransformPivotRatio = new(0.5f, 0.5f); box.BgColor = Rest;
    }
    /// <summary>Texts inside the button that turn dark when it is lit up.</summary>
    public Label[] Labels = []; Color[] plain = [];
    float arrive = 1, wait;
    /// <summary>Comes up from below, after a moment. Used for cards, one after another.</summary>
    public void Appear(float after) { arrive = 0; wait = after; Modulate = Modulate with { A = 0 }; }
    /// <summary>Narrower, and without a fill until it is touched, for a bar of many.</summary>
    public SoftButton Slim(float across = 9) { box.ContentMarginLeft = box.ContentMarginRight = across; Rest = Rest with { A = 0 }; return this; }
    /// <summary>With hardly any edge around the text, for small buttons.</summary>
    public SoftButton Tiny() { box.ContentMarginLeft = box.ContentMarginRight = 5; box.ContentMarginTop = box.ContentMarginBottom = 0; return this; }
    public void Round(int radius) => box.CornerRadiusTopLeft = box.CornerRadiusTopRight = box.CornerRadiusBottomLeft = box.CornerRadiusBottomRight = radius;
    static bool Ease(ref float v, bool up, float k) { float to = up ? 1 : 0; if (v == to) return false; v += (to - v) * k; if (MathF.Abs(v - to) < 0.004f) v = to; return true; }
    public override void _Process(double delta)
    {
        float k = 1 - MathF.Exp(-(float)delta * 20); bool a = Ease(ref hover, !Disabled && IsHovered(), k), b = Ease(ref on, ToggleMode && ButtonPressed, k), c = Ease(ref down, held && !Disabled, 1 - MathF.Exp(-(float)delta * 34));
        var want = Disabled ? Rest with { A = Rest.A * 0.45f } : Rest.Lerp(Lit, hover).Lerp(On, on); if (box.BgColor != want) box.BgColor = want;
        if (b && Labels.Length > 0) { if (plain.Length == 0) plain = Array.ConvertAll(Labels, l => l.LabelSettings.FontColor); for (int i = 0; i < Labels.Length; i++) Labels[i].LabelSettings.FontColor = plain[i].Lerp(Ui.Ink, on); }
        if (arrive < 1 && (wait -= (float)delta) <= 0) { arrive = MathF.Min(1, arrive + (float)delta / 0.22f); Modulate = Modulate with { A = arrive }; a = true; }
        if (Lift > 0 || c) if (a || b || c) { OffsetTransformScale = Vector2.One * (1 - 0.045f * down); if (Lift > 0) OffsetTransformPosition = new(0, -Lift * hover + 22 * MathF.Pow(1 - arrive, 3)); }
    }
}
