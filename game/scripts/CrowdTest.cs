using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>
/// The performance question from the design: 10,000 people with full lighting at 60 frames a second.
/// Walks 5,000, 10,000 and 15,000 people round a large hall from three camera distances and reports.
/// </summary>
public partial class CrowdTest : Node3D
{
    const int Size = 240, Goals = 60;
    static readonly int[] Steps = [5000, 10000, 15000];
    static readonly (string name, float dist, float pitch)[] Views = [("Whole hall", 210, 0.9f), ("Close to a crowd", 45, 0.6f), ("Eye level", 7, 0.05f)];
    readonly Main main;
    readonly NavGrid nav = new(Size, Size);
    Crowd crowd = null!;
    FlowField[] fields = [];
    readonly System.Random rng = new(7);
    readonly List<float> times = [];
    readonly StringBuilder report = new();
    int step, view; double clock, carry, simMs, drawMs; int simSteps, frames; long ticks; float seconds = 12;
    PeopleView people = null!; WorldView? light; CameraRig rig = null!; Label label = null!;
    bool done;
    float[] waitUntil = [];
    double time;

    public CrowdTest() : this(null!) { }
    public CrowdTest(Main m) => main = m;

    public override void _Ready()
    {
        if (Main.Args.TryGetValue("crowdtest", out var s) && float.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out float sec)) seconds = sec;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        light = new WorldView(); AddChild(light); light.SetTime(8 * 60 + 20); light.Position = new(Size / 2f - 80, 0, Size + 20);
        BuildHall();
        people = new PeopleView(15000); AddChild(people);
        rig = new CameraRig(); AddChild(rig); rig.SetProcess(true);
        var layer = new CanvasLayer(); AddChild(layer);
        var box = new PanelContainer { Theme = Ui.Theme, Position = new(12, 12) }; layer.AddChild(box);
        var col = new VBoxContainer(); box.AddChild(col); label = Ui.Text("", 18); col.AddChild(label);
        col.AddChild(Ui.Button("Back to the title screen", () => { DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled); main.ShowMenu(); }));
        var screen = DisplayServer.WindowGetSize();
        report.AppendLine($"Crowd test, {screen.X} x {screen.Y}, {RenderingServer.GetVideoAdapterName()}, {System.Environment.ProcessorCount} processor threads");
        crowd = new Crowd(nav, 15000); waitUntil = new float[15000];
        Begin();
    }

    void BuildHall()
    {
        Array.Fill(nav.Walk, true);
        var solid = BoxBatch.Make(this); var glow = BoxBatch.Make(this, glow: true); solid.Begin(); glow.Begin();
        void Wall(int x0, int y0, int x1, int y1, float h, Color c)
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) nav.Walk[y * Size + x] = false;
            solid.Add(new((x0 + x1 + 1) / 2f, h / 2, (y0 + y1 + 1) / 2f), new(x1 - x0 + 1, h, y1 - y0 + 1), c);
        }
        for (int y = 0; y < Size; y += 6) for (int x = 0; x < Size; x += 6) solid.Add(new(x + 3, 0, y + 3), new(6, 0.1f, 6), (x / 6 + y / 6) % 2 == 0 ? new("c9c5b8") : new("bfbbad"));
        var w = new Color("dcdcd4");
        Wall(0, 0, Size - 1, 0, 3, w); Wall(0, Size - 1, Size - 1, Size - 1, 3, w); Wall(0, 1, 0, Size - 2, 3, w); Wall(Size - 1, 1, Size - 1, Size - 2, 3, w);
        for (int k = 1; k < 4; k++) for (int seg = 0; seg < 6; seg++) { Wall(seg * 40 + 9, k * 60, seg * 40 + 31, k * 60, 3, w); Wall(k * 60, seg * 40 + 9, k * 60, seg * 40 + 31, 3, w); }
        for (int i = 0; i < 150; i++)
        {
            int x = 6 + rng.Next(Size - 14), y = 6 + rng.Next(Size - 14);
            Wall(x, y, x + 3, y + 1, 1.2f, i % 3 == 0 ? new("9b4a2f") : new("2d4a5e"));
            if (i % 3 == 0) glow.Add(new(x + 2, 1.35f, y + 1), new(3, 0.25f, 1.5f), new("ffd9a0"));
        }
        solid.End(); glow.End();
        var spots = new List<int>();
        while (spots.Count < Goals) { int t = (4 + rng.Next(Size - 8)) * Size + 4 + rng.Next(Size - 8); if (nav.Walk[t]) spots.Add(t); }
        fields = new FlowField[Goals];
        System.Threading.Tasks.Parallel.For(0, Goals, i => fields[i] = nav.Build(Enumerable.Range(-2, 5).SelectMany(dy => Enumerable.Range(-2, 5).Select(dx => spots[i] + dy * Size + dx)).Where(t => t > 0 && t < nav.Walk.Length)));
    }

    void Begin()
    {
        while (crowd.Count < Steps[step])
        {
            int t = rng.Next(nav.Walk.Length); if (!nav.Walk[t]) continue;
            int i = crowd.Add(nav.Center(t), 1.2f + rng.NextSingle() * 0.8f); crowd.Follow(i, fields[rng.Next(Goals)]);
        }
        clock = -1.5; times.Clear(); simMs = drawMs = 0; simSteps = frames = 0;     // short pause so loading does not count
    }

    public override void _Process(double delta)
    {
        var v = Views[view];
        rig.Set(new(Size / 2f + 20 * Mathf.Sin((float)clock * 0.2f), 0, Size / 2f), 25 + (float)clock * 5, Mathf.RadToDeg(v.pitch), v.dist);
        carry += Math.Min(delta, 0.1); time += delta;
        while (carry >= Tuning.Tick)
        {
            carry -= Tuning.Tick;
            long a = System.Diagnostics.Stopwatch.GetTimestamp();
            crowd.Step(Tuning.Tick); ticks++;
            for (int i = 0; i < crowd.High; i++)
            {
                if (crowd.Mode[i] == Move.Follow && crowd.Arrived[i]) { crowd.Stop(i); waitUntil[i] = (float)time + rng.NextSingle() * 6; }
                else if (crowd.Mode[i] == Move.Still && waitUntil[i] < time) crowd.Follow(i, fields[rng.Next(Goals)]);
            }
            simMs += System.Diagnostics.Stopwatch.GetElapsedTime(a).TotalMilliseconds; simSteps++;
        }
        long b = System.Diagnostics.Stopwatch.GetTimestamp();
        people.Draw(crowd, (float)(carry / Tuning.Tick), rig.Cam.GlobalPosition, (float)Math.Min(delta, 0.1), ticks);
        drawMs += System.Diagnostics.Stopwatch.GetElapsedTime(b).TotalMilliseconds; frames++;
        light!.Draw(null, 0, 0);
        if (done) return;
        clock += delta;
        if (clock > 0) times.Add((float)delta);
        label.Text = $"{Steps[step]:N0} people, {v.name.ToLowerInvariant()}: {Engine.GetFramesPerSecond():F0} frames a second\n\n{report}";
        if (clock < seconds) return;
        times.Sort();
        float avg = times.Count / times.Sum(), low = 1 / times[(int)(times.Count * 0.99f)];
        report.AppendLine($"{Steps[step],6:N0} people, {v.name,-17} {avg,4:F0} fps average, {low,4:F0} fps at worst 1%, crowd step {simMs / Math.Max(1, simSteps):F1} ms, sending people {drawMs / Math.Max(1, frames):F2} ms a frame");
        simMs = drawMs = 0; simSteps = frames = 0;
        if (++view < Views.Length) { clock = -0.7; times.Clear(); return; }
        view = 0;
        if (++step < Steps.Length) { Begin(); return; }
        done = true; step--;
        label.Text = report + "\nFinished. Saved as crowd_test.txt in the game's data folder.\nPlease send Claude a screenshot of this.";
        GD.Print(report.ToString());
        using (var f = FileAccess.Open("user://crowd_test.txt", FileAccess.ModeFlags.Write)) f?.StoreString(report.ToString());
        if (Main.Args.ContainsKey("shot")) { view = 1; _ = main.Shoot(3); }
    }
}
