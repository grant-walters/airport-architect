using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace AirportGame;

/// <summary>
/// Measures the airfield with and without parts of the picture: --play field --days 6 --speed 10 --measure. It switches between
/// them every second while the clock runs, because two separate runs differ by more than most parts cost.
/// </summary>
public partial class FieldTest : Node
{
    sealed class Part(string name, Action<bool> without) { public readonly string Name = name; public readonly Action<bool> Without = without; public readonly List<double> Frames = []; public double Scripts, Send, Card; public int Seen; }
    readonly Part[] parts; readonly int rounds; int at = -1; double clock = 1e9; bool draw = true; long began, last; readonly First first;
    /// <summary>Notes when a frame's scripts begin. This node itself runs last.</summary>
    sealed partial class First : Node { public long At; public override void _Process(double delta) => At = Stopwatch.GetTimestamp(); }

    public FieldTest() : this(null!, null!, 1) { }
    public FieldTest(CanvasLayer hud, Node3D world, int rounds)
    {
        this.rounds = rounds; ProcessPriority = int.MaxValue; first = new() { ProcessPriority = int.MinValue }; AddChild(first);
        parts =
        [
            new("Everything", _ => { }),
            new("Without the blur behind panels", off => Ui.Frosted = !off),
            new("Without any panels", off => { hud.Visible = !off; hud.ProcessMode = off ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit; }),
            new("Without the 3D world", off => world.GetViewport().Disable3D = off),
        ];
    }
    /// <summary>The parts take turns, except the last one: right after the 3D world comes back everything runs slower for a while, which would count against whatever is measured next.</summary>
    Part Turn => at < rounds * (parts.Length - 1) ? parts[at % (parts.Length - 1)] : parts[^1];
    public override void _Ready() { DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled); Engine.MaxFps = 0; if (Main.Args.ContainsKey("scripts")) draw = false; RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true); began = Stopwatch.GetTimestamp(); }

    public override void _Process(double delta)
    {
        // Godot's own number stops at 0.13 seconds
        const double Skip = 0.25, Length = 1.25; RenderingServer.RenderLoopEnabled = draw; double gap = Stopwatch.GetElapsedTime(last).TotalSeconds; last = Stopwatch.GetTimestamp(); clock += gap; var view = GetViewport().GetViewportRid();
        if (clock > Length)
        {
            if (at >= 0) Turn.Without(false);
            if (++at >= rounds * parts.Length) { Report(); return; }
            Turn.Without(true); clock = 0; return;
        }
        if (clock < Skip) return;      // the first moments after a switch don't count
        var p = Turn; p.Frames.Add(gap * 1000); p.Seen++; p.Scripts += Stopwatch.GetElapsedTime(first.At).TotalMilliseconds;
        p.Send += RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu(); p.Card += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view);
    }

    void Report()
    {
        SetProcess(false); var size = GetViewport().GetVisibleRect().Size * GetViewport().GetScreenTransform().Scale; GD.Print($"{size.X:F0} x {size.Y:F0}, {RenderingServer.GetVideoAdapterName()}, {Stopwatch.GetElapsedTime(began).TotalSeconds:F0} seconds. All times in milliseconds a frame");
        foreach (var p in parts)
        {
            p.Frames.Sort(); double avg = p.Frames.Average();
            GD.Print($"{p.Name,-32} {1000 / avg,5:F0} fps, worst 1% {1000 / p.Frames[(int)(p.Frames.Count * 0.99)],5:F0}. Frame {avg:F3}: scripts {p.Scripts / p.Seen:F3}, drawing commands {p.Send / p.Seen:F3}, graphics card {p.Card / p.Seen:F3}");
        }
        GetTree().Quit();
    }
}
