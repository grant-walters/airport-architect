using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace AirportGame;

/// <summary>
/// A plain apron for looking at plane models. Not part of the game. Each --shot is
/// "file;plane@airline@x@z@turn, more planes;hh:mm;camera x,y,z,target x,y,z[;run]", and several can be joined with "|".
/// godot --path game res://showroom.tscn -- --shots "a.png;tylero_939@pluto-airways@0@0@0;15:00;-30,12,-30,0,3,0"
/// </summary>
public partial class Showroom : Node3D
{
    public override async void _Ready()
    {
        var a = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < a.Length; i += 2) Main.Args[a[i][2..]] = a[i + 1];
        var day = new Daylight { Scenery = false }; AddChild(day);
        var cam = new Camera3D { Fov = 40, Near = 0.2f, Far = 4000, Current = true }; AddChild(cam);
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new(4000, 4000) }, Position = new(0, -0.05f, 0), MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") } });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new(420, 260) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new("85877f"), Roughness = 0.9f } });
        var lamps = LightPoints.Make(this); var things = ThingBatch.Make(this); var masts = new ApronLights(); AddChild(masts); masts.Place([new(-24, 26), new(24, 26)]);
        float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        foreach (var shot in Main.Args["shots"].Split('|'))
        {
            var p = shot.Trim().Split(';'); var here = new List<PlaneView>(); things.Begin();
            foreach (var item in p[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var q = item.Split('@');
                if (ThingBatch.Has(q[0]))
                {   // vehicles and furniture take a paint color in place of an airline
                    float turn = Mathf.DegToRad(F(q[4])); things.Add(q[0], new(F(q[2]), 0, F(q[3])), new(-MathF.Sin(turn), -MathF.Cos(turn)), q[1] == "" ? null : new Color(q[1]));
                    continue;
                }
                var v = new PlaneView(q[0], q[1]) { Position = new(F(q[2]), 0, F(q[3])), RotationDegrees = new(0, F(q[4]), 0), Running = p.Length > 4 };
                AddChild(v); here.Add(v);
            }
            things.End();
            day.SetTime(TimeSpan.Parse(p[2], CultureInfo.InvariantCulture).TotalMinutes); masts.SetNight(day.Night);
            var c = p[3].Split(',').Select(F).ToArray();
            cam.LookAtFromPosition(new(c[0], c[1], c[2]), new(c[3], c[4], c[5]), Vector3.Up);
            for (int i = 0; i < 9; i++)
            {
                lamps.Begin(); foreach (var v in here) { v.Animate(0.016f, day.Night); v.AddLamps(lamps); }
                if (day.Night > 0.1f) masts.AddLamps(lamps);
                lamps.End();
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            GD.Print($"{p[0]}: {here.Count} planes, {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1000:F0}k triangles with shadows");
            GetViewport().GetTexture().GetImage().SavePng(p[0]);
            foreach (var v in here) v.QueueFree();
        }
        GetTree().Quit();
    }
}
