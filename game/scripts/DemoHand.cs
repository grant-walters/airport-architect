using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace AirportGame;

/// <summary>A slow, visible mouse that uses the real buttons and tools, to film building with Godot's --write-movie.</summary>
public sealed class DemoHand
{
    readonly Node screen; readonly CanvasLayer hud; readonly TextureRect arrow; Vector2 at = new(400, 300);
    public DemoHand(Node screen, CanvasLayer hud)
    {
        this.screen = screen; this.hud = hud; var layer = new CanvasLayer { Layer = 50 }; screen.AddChild(layer);
        arrow = new() { Texture = Pictures.Icon("select"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Size = new(30, 30), MouseFilter = Control.MouseFilterEnum.Ignore }; layer.AddChild(arrow);
    }
    float Scale => screen.GetViewport().GetScreenTransform().Scale.X;
    public async Task Wait(int frames) { for (int i = 0; i < frames; i++) await screen.ToSignal(screen.GetTree(), SceneTree.SignalName.ProcessFrame); }
    void Press(bool down) => Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down });
    async Task Go(Vector2 to, int frames)
    {
        var from = at; for (int i = 1; i <= frames; i++) { at = from.Lerp(to, Mathf.SmoothStep(0, 1, i / (float)frames)); Input.WarpMouse(at); Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at }); arrow.Position = at / Scale - new Vector2(7, 3); await Wait(1); }
    }
    /// <summary>Clicks the button with this text or name.</summary>
    public async Task Hit(string text)
    {
        var b = hud.FindChildren("*", "Button", true, false).OfType<Button>().First(q => (q.Text.StartsWith(text) || q.Name == text.Replace(" ", "")) && q.IsVisibleInTree());
        await Go(b.GetGlobalRect().GetCenter() * Scale, 22); Press(true); await Wait(4); Press(false); await Wait(14);
    }
    /// <summary>Drags from one place on the ground through others, and lets go at the last.</summary>
    public async Task Pull(Func<Vector2, Vector2> onScreen, params Vector2[] way)
    {
        await Go(onScreen(way[0]), 26); await Wait(8); Press(true); await Wait(6); foreach (var p in way.Skip(1)) { await Go(onScreen(p), 38); await Wait(8); } Press(false); await Wait(40);
    }
}
