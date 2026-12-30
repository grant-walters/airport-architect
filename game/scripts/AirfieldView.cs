using System;
using System.Collections.Generic;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>The part of the view outside the terminal: runway, stands, car park, fire station, fires and the airport's name.</summary>
public partial class WorldView
{
    string fieldKey = "";
    Layout shown = new();
    public string AirportName = "", AirportCode = "";
    readonly List<Label3D> signs = [];

    /// <summary>Redraws the ground when the airfield has changed. Ordinary building doesn't touch it.</summary>
    void BuildAirfield(Layout l)
    {
        SetSign(l);
        string key = $"{l.Stands} {l.LongRunway} {l.CarParks} {l.FireStation} {l.FireTrucks}";
        if (key == fieldKey) return;
        fieldKey = key; shown = l;
        Color asphalt = new("34373b"), concrete = new("85877f"), white = new("e8e8e0"), yellow = new("d9b02e"), taxi = new("3f4347");
        void Strip(float x0, float z0, float x1, float z1, Color c, float y) => field.Add(new((x0 + x1) / 2, y, (z0 + z1) / 2), new(MathF.Abs(x1 - x0), 0.04f, MathF.Abs(z1 - z0)), c);
        field.Begin(); fieldGlow.Begin();
        float ry = Airfield.RunwayY, rw = Airfield.RunwayWest - 30, re = Airfield.RunwayEast(l.LongRunway) + 40, link = Airfield.EastLink(l.LongRunway), apron = Layout.StandX(l.Stands - 1) + 32;
        Strip(rw - 8, ry - 27, re + 8, ry + 27, new("4c4f4c"), -0.03f);
        Strip(rw, ry - 22, re, ry + 22, asphalt, 0);
        for (float x = rw + 70; x < re - 70; x += 45) Strip(x, ry - 0.45f, x + 26, ry + 0.45f, white, 0.03f);
        foreach (float end in new[] { rw + 10, re - 34 }) for (int i = -5; i <= 5; i++) if (i != 0) Strip(end, ry + i * 3.4f - 0.9f, end + 24, ry + i * 3.4f + 0.9f, white, 0.03f);
        Strip(rw, ry - 21.3f, re, ry - 20.7f, white, 0.03f); Strip(rw, ry + 20.7f, re, ry + 21.3f, white, 0.03f);
        for (int s = -1; s <= 1; s += 2) Strip(Airfield.RunwayWest + 130, ry + s * 9 - 2, Airfield.RunwayWest + 175, ry + s * 9 + 2, white, 0.03f);
        float ty = Airfield.TaxiwayY;
        Strip(Airfield.WestLink - 13, ty - 12, link + 13, ty + 12, taxi, 0);
        foreach (float x in new[] { Airfield.WestLink, link }) { Strip(x - 12, ry + 22, x + 12, ty, taxi, 0.005f); Strip(x - 0.15f, ry + 10, x + 0.15f, ty, yellow, 0.035f); }
        Strip(Airfield.WestLink - 11, Airfield.HoldY - 21.4f, Airfield.WestLink + 11, Airfield.HoldY - 20.9f, yellow, 0.035f); Strip(Airfield.WestLink - 11, Airfield.HoldY - 20.3f, Airfield.WestLink + 11, Airfield.HoldY - 19.8f, yellow, 0.035f);
        Strip(Airfield.WestLink, ty - 0.15f, link, ty + 0.15f, yellow, 0.035f);
        Strip(-12, ty + 12, apron, 0, concrete, 0);
        for (float x = -12; x <= apron; x += 9.2f) Strip(x - 0.05f, ty + 12, x + 0.05f, 0, new("74766f"), 0.022f);
        for (float z = ty + 20; z < 0; z += 9.2f) Strip(-12, z - 0.05f, apron, z + 0.05f, new("74766f"), 0.022f);
        for (int s = 0; s < l.Stands; s++)
        {
            float x = Layout.StandX(s);
            Strip(x - 0.15f, ty, x + 0.15f, -11, yellow, 0.035f); Strip(x - 2, -11.2f, x + 2, -10.8f, yellow, 0.035f);
            foreach (float e in new[] { x - 19.5f, x + 19.5f }) Strip(e - 0.1f, -52, e + 0.1f, -9, new("b3422e"), 0.035f);
        }
        // Service road and depot
        Strip(-8.5f, -7.5f, W + 8.5f, -0.5f, asphalt, 0.01f); Strip(-8.5f, -7.5f, -1.2f, 52, asphalt, 0.01f); Strip(W + 1.2f, -7.5f, W + 8.5f, 52, asphalt, 0.01f);
        for (float x = -4; x < W + 4; x += 6) Strip(x, -4.1f, x + 3, -3.9f, white, 0.04f);
        for (float z = 0; z < 50; z += 6) { Strip(-5.1f, z, -4.9f, z + 3, white, 0.04f); Strip(W + 4.9f, z, W + 5.1f, z + 3, white, 0.04f); }
        Strip(-30, 1, -8.5f, 40, concrete, 0.005f);
        // Curb road and car park
        Strip(-140, 61.2f, 260, 70, asphalt, 0.01f); Strip(-140, 65.9f, 260, 66.1f, white, 0.04f);
        for (float x = 8; x < 124; x += 5.6f) Strip(x - 0.8f, 61.3f, x - 0.65f, 63.6f, white, 0.04f);
        if (l.CarParks > 0) Strip(0, 76, W, 77.5f + l.CarParks * 11.5f, asphalt, 0);
        var rng = new Random(3);
        for (int row = 0; row < l.CarParks; row++)
            for (int i = 0; i < 52; i++)
            {
                float x = 6 + i * 2.9f, z = 81 + row * 11.5f;
                Strip(x - 1.45f, z - 2.6f, x - 1.35f, z + 2.6f, white, 0.03f);
                if (rng.NextDouble() < 0.6) Models.Car.Stamp(field, field, new(x, 0, z), new(0, row % 2 == 0 ? 1 : -1), CarColors[rng.Next(CarColors.Length)]);
            }
        // Trees
        for (int i = 0; i < 260; i++)
        {
            float x = -330 + (float)rng.NextDouble() * 860, z = 79 + (float)rng.NextDouble() * 190;
            if (x > -8 && x < W + 8 && z < 130) continue;
            float h = 4 + (float)rng.NextDouble() * 5; var leaf = new Color("2f4a26").Lerp(new Color("5a6b2f"), (float)rng.NextDouble());
            field.Add(new(x, h * 0.2f, z), new(0.5f, h * 0.4f, 0.5f), new("4a3a2a"));
            field.Add(new(x, h * 0.55f, z), new(h * 0.55f, h * 0.45f, h * 0.55f), leaf); field.Add(new(x, h * 0.8f, z), new(h * 0.36f, h * 0.4f, h * 0.36f), leaf.Lightened(0.06f));
        }
        // Airfield lights
        for (float x = rw; x <= re; x += 30) foreach (float z in new[] { ry - 23.5f, ry + 23.5f }) fieldGlow.Add(new(x, 0.25f, z), new(0.45f, 0.4f, 0.45f), new("fff2c8"));
        for (float x = Airfield.WestLink - 12; x <= link + 12; x += 18) fieldGlow.Add(new(x, 0.2f, ty - 12.6f), new(0.4f, 0.35f, 0.4f), new("5a8cff"));
        // Tower
        field.Add(new(-52, 13, 24), new(7, 26, 7), new("cfd3cf")); field.Add(new(-52, 28, 24), new(11, 4, 11), new("27414f")); field.Add(new(-52, 30.6f, 24), new(12, 1, 12), new("dfe2de"));
        fieldGlow.Add(new(-52, 32.5f, 24), new(0.6f, 0.6f, 0.6f), new("ff4030"));
        if (l.FireStation is { } fs)
        {
            Strip(fs.X - 11, fs.Y - 12, fs.X + 11, fs.Y + 8, concrete, 0.006f); Strip(fs.X - 5, -80, fs.X + 5, fs.Y - 12, asphalt, 0.004f);
            Models.FireStation.Stamp(field, fieldGlow, new(fs.X, 0, fs.Y), new(0, -1));
        }
        field.End(); fieldGlow.End();
    }

    public void Rename(string name, Layout l) { AirportName = name; SetSign(l); }

    /// <summary>The name over the public side of the building, and the code where pilots can see it.</summary>
    void SetSign(Layout l)
    {
        if (AirportName.Length == 0) return;
        if (signs.Count == 0)
            for (int i = 0; i < 2; i++)
            {
                var s = new Label3D { PixelSize = 0.02f, FontSize = 110, OutlineSize = 0, Modulate = new("ffe9b0"), DoubleSided = false, Shaded = false };
                s.AddChild(new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = new StandardMaterial3D { AlbedoColor = new("17324a") } });
                AddChild(s); signs.Add(s);
            }
        // Find the wall nearest the curb, and the span of building along it and along the north edge.
        (float x0, float x1, int y) Edge(int from, int step)
        {
            for (int y = from; y >= 0 && y < Layout.PavementY; y += step)
            {
                int a = -1, b = -1;
                for (int x = 0; x < W; x++) if (l[x, y] is Tile.Wall or Tile.Door) { if (a < 0) a = x; b = x; }
                if (a >= 0 && b - a >= 5) return (a, b + 1, y);
            }
            return (0, 0, -1);
        }
        var (sx0, sx1, sy) = Edge(Layout.PavementY - 1, -1); var (nx0, nx1, ny) = Edge(0, 1);
        signs[0].Visible = sy >= 0; signs[1].Visible = ny >= 0;
        float high = LowWalls ? 1.9f : 4.5f;
        signs[0].Text = AirportName; signs[0].Position = new((sx0 + sx1) / 2, high, sy + 0.75f);
        signs[0].PixelSize = Mathf.Min(0.02f, (sx1 - sx0) * 0.9f / Mathf.Max(1, AirportName.Length * 60f));
        signs[1].Text = AirportCode; signs[1].Position = new((nx0 + nx1) / 2, high, ny + 0.2f); signs[1].RotationDegrees = new(-35, 180, 0); signs[0].RotationDegrees = new(-35, 0, 0);
        foreach (var s in signs)
        {   // a dark board just behind the letters
            var size = ThemeDB.FallbackFont.GetStringSize(s.Text, fontSize: s.FontSize) * s.PixelSize; var board = s.GetChild<MeshInstance3D>(0);
            board.Scale = new(size.X + 1.2f, MathF.Max(0.5f, size.Y * 0.95f), 0.12f); board.Position = new(0, 0, -0.12f);
        }
    }

    // ---- Fire ----

    static Vector2 TruckHome(Layout l, int n) => new(l.FireStation!.Value.X - 5.2f + n % 3 * 5.2f, l.FireStation.Value.Y + n / 3 * 2f);

    void DrawParkedTrucks()
    {
        for (int i = 0; i < shown.FireCover; i++) { var h = TruckHome(shown, i); Models.FireTruck.Stamp(moving, movingGlow, new(h.X, 0.03f, h.Y), new(0, -1)); }
    }

    void DrawFire(Simulation sim)
    {
        bool blink = (sim.Ticks / 4) % 2 == 0;
        foreach (var t in sim.FireTrucks)
        {
            Models.FireTruck.Stamp(moving, movingGlow, new(t.Pos.X, 0.03f, t.Pos.Y), new(t.Face.X, t.Face.Y));
            if (t.State is TruckState.Driving or TruckState.Working)
            {
                var side = new Vector2(-t.Face.Y, t.Face.X) * (blink ? 0.7f : -0.7f);
                movingGlow.Add(new(t.Pos.X + t.Face.X * 3 + side.X, 3.55f, t.Pos.Y + t.Face.Y * 3 + side.Y), new(0.5f, 0.35f, 0.5f), blink ? new("ff3020") : new("4a90ff"));
            }
            if (t.State == TruckState.Working && sim.Emergency is { } w)
                for (int i = 0; i < 9; i++)
                {   // an arc of foam
                    float k = (i + (sim.Ticks % 6) / 6f) / 9; var at = t.Pos + (w.At - t.Pos) * k;
                    puffs.Add(new(at.X, 3 + MathF.Sin(k * MathF.PI) * 2.5f - k * 2, at.Y), Vector3.One * (0.35f + k * 0.8f), new("eef4f6"));
                }
        }
        if (sim.Emergency is not { Stage: FireStage.Burning or FireStage.Out } e) return;
        float left = Mathf.Clamp(e.WorkLeft / Tuning.FireFightSeconds, 0.15f, 1); double s = sim.Time;
        if (e.Kind == FireKind.FuelSpill)
        {
            moving.Add(new(e.At.X, 0.06f, e.At.Y), new(9, 0.05f, 7), e.Stage == FireStage.Out ? new("dfe6e8") : new("2a2433")); moving.Add(new(e.At.X + 3, 0.055f, e.At.Y + 2), new(6, 0.05f, 6), e.Stage == FireStage.Out ? new("e6ecee") : new("352d40"));
            return;
        }
        for (int i = 0; i < 22; i++)
        {   // smoke, and flames below it while it burns
            float k = (float)((s * 0.22 + i / 22.0) % 1), wob = MathF.Sin(i * 2.4f + (float)s) * (0.6f + k * 3);
            puffs.Add(new(e.At.X + 5.5f + wob + k * 7, 2.4f + k * 20, e.At.Y + 5 + MathF.Cos(i * 1.7f) * (0.5f + k * 2)), Vector3.One * (0.7f + k * 3.2f) * (e.Stage == FireStage.Out ? 0.5f : 0.6f + left * 0.4f), new Color("3a3a3c").Lerp(new("8b8b8d"), k));
            if (e.Stage == FireStage.Burning && i < 9) flames.Add(new(e.At.X + 5.5f + wob * 0.5f, 1.8f + k * 2.6f, e.At.Y + 5), Vector3.One * (1 - k) * 1.5f * left, i % 2 == 0 ? new("ff7a1a") : new("ffc83a"));
        }
    }

    /// <summary>Preview of the fire station while choosing its place.</summary>
    public void GhostStation(Vector2 at, bool ok) =>
        Models.FireStation.Stamp(ghost, ghost, new(at.X, 0.05f, at.Y), new(0, -1), null, 1, ok ? new Color(0.4f, 0.95f, 0.6f, 0.55f) : new Color(1, 0.35f, 0.3f, 0.55f));
}
