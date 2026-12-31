using System;
using System.Collections.Generic;
using System.Linq;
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
        Color white = new("e2e2da"), yellow = new("cf9f22"), red = new("a83a28"), rubber = new(0.02f, 0.02f, 0.022f, 0.5f);
        field.Begin(); fieldGlow.Begin(); parked.Begin(); paving.Begin();
        foreach (var n in boards) n.QueueFree();
        boards.Clear();
        float ry = Airfield.RunwayY, rw = Airfield.RunwayWest - 30, re = Airfield.RunwayEast(l.LongRunway) + 40, link = Airfield.EastLink(l.LongRunway), apron = Layout.StandX(l.Stands - 1) + 32, ty = Airfield.TaxiwayY;
        // What is paved. Shoulders, rounded corners and edge lines come from the shape itself.
        paving.Fill(Surface.Runway, rw, ry - 22, re, ry + 22);
        paving.Fill(Surface.Taxiway, Airfield.WestLink - 12, ty - 12, link + 12, ty + 12);
        foreach (float x in new[] { Airfield.WestLink, link }) paving.Fill(Surface.Taxiway, x - 12, ry + 22, x + 12, ty);
        paving.Fill(Surface.Apron, -12, ty + 12, apron, 0);
        paving.Fill(Surface.Apron, -30, 1, -9, 40);     // depot
        // Runway markings, the same from both ends
        float bar = rw + 78;
        for (float x = bar; x + 26 < re - 74; x += 45) paving.Line(x, ry, x + 26, ry, 0.9f, white);
        for (int end = 0; end < 2; end++)
        {
            float from = end == 0 ? rw : re, d = end == 0 ? 1 : -1; var up = new Vector2(d, 0);
            for (int i = -6; i <= 6; i++) if (i != 0) paving.Line(from + d * 8, ry + i * 2.9f, from + d * 34, ry + i * 2.9f, 1.6f, white);
            paving.Number(end == 0 ? "09" : "27", new(from + d * 52, ry), up, 18, white);
            for (int side = -1; side <= 1; side += 2)
            {
                paving.Line(from + d * 150, ry + side * 9.5f, from + d * 190, ry + side * 9.5f, 5, white);
                for (int i = 0; i < 3; i++) paving.Line(from + d * 100, ry + side * (7 + i * 2.4f), from + d * 120, ry + side * (7 + i * 2.4f), 1.4f, white);
            }
        }
        var marks = new Random(5);
        for (int i = 0; i < 46; i++)
        {   // rubber where planes touch down
            float x = rw + 60 + marks.NextSingle() * 90, z = ry + (marks.Next(2) * 2 - 1) * (2.6f + marks.NextSingle() * 1.6f), long1 = 25 + marks.NextSingle() * 45;
            paving.Line([new(x, z), new(x + 8, z), new(x + long1, z)], 0.35f + marks.NextSingle() * 0.4f, rubber with { A = 0.1f + marks.NextSingle() * 0.3f }, rubber with { A = 0 });
        }
        // Yellow lines to follow, curved the way planes turn
        void Follow(params System.Numerics.Vector2[] pts) => paving.Line(Array.ConvertAll(Airfield.Smooth(26, pts), v => new Vector2(v.X, v.Y)), 0.3f, yellow);
        Follow(new(Airfield.WestLink + 70, ry + 1.2f), new(Airfield.WestLink, ry + 1.2f), new(Airfield.WestLink, ty), new(link, ty), new(link, ry + 1.2f), new(link - 70, ry + 1.2f));
        foreach (float x in new[] { Airfield.WestLink, link })
        {   // where planes must stop and ask before the runway
            float z = Airfield.HoldY - 21;
            for (int i = 0; i < 2; i++) paving.Line(x - 11.5f, z + 1.2f + i * 0.6f, x + 11.5f, z + 1.2f + i * 0.6f, 0.3f, yellow);
            for (int i = 0; i < 2; i++) for (float k = -11.5f; k < 11; k += 1.8f) paving.Line(x + k, z - i * 0.6f, x + k + 0.9f, z - i * 0.6f, 0.3f, yellow);
            Board(new(x - 20, Airfield.HoldY - 12), "9-27");
        }
        for (int s = 0; s < l.Stands; s++)
        {
            float x = Layout.StandX(s);
            Follow(new(x + 45, ty), new(x, ty), new(x, -11)); Follow(new(x - 45, ty), new(x, ty), new(x, -50));
            paving.Line(x - 2, -11, x + 2, -11, 0.4f, yellow);
            paving.Number($"{s + 1}", new(x - 5.5f, -62), new(0, 1), 5, yellow);
            foreach (float e in new[] { x - 19.5f, x + 19.5f }) paving.Line(e, -56, e, -10, 0.2f, red);
        }
        // Service road and depot
        paving.Fill(Surface.Road, -9, -8, W + 9, 0); paving.Fill(Surface.Road, -9, -8, -1, 52); paving.Fill(Surface.Road, W + 1, -8, W + 9, 52);
        for (float x = -4; x < W + 2; x += 6) paving.Line(x, -4, x + 3, -4, 0.18f, white);
        for (float z = 0; z < 50; z += 6) { paving.Line(-5, z, -5, z + 3, 0.18f, white); paving.Line(W + 5, z, W + 5, z + 3, 0.18f, white); }
        // Curb road and car park
        paving.Fill(Surface.Road, -140, 61, 260, 70);
        for (float x = -138; x < 258; x += 7) paving.Line(x, 66, x + 3.5f, 66, 0.16f, white);
        for (float x = 8; x < 124; x += 5.6f) paving.Line(x - 0.7f, 61.3f, x - 0.7f, 63.6f, 0.14f, white);
        if (l.CarParks > 0) paving.Fill(Surface.Road, 0, 76, W, 77.5f + l.CarParks * 11.5f);
        var rng = new Random(3);
        for (int row = 0; row < l.CarParks; row++)
            for (int i = 0; i < 52; i++)
            {
                float x = 6 + i * 2.9f, z = 81 + row * 11.5f;
                paving.Line(x - 1.4f, z - 2.6f, x - 1.4f, z + 2.6f, 0.12f, white);
                if (rng.NextDouble() < 0.6) parked.Add(ThingBatch.Car(rng.Next(1000)), new(x, 0.02f, z), new(0, row % 2 == 0 ? 1 : -1), CarColors[rng.Next(CarColors.Length)], 1, true, false);
            }
        if (l.FireStation is { } pad) { paving.Fill(Surface.Apron, pad.X - 11, pad.Y - 12, pad.X + 11, pad.Y + 8); paving.Fill(Surface.Road, pad.X - 7.5f, -80, pad.X + 7.5f, pad.Y - 12); }
        paving.End();
        // Trees
        grove.Begin();
        for (int i = 0; i < 260; i++)
        {
            float x = -330 + (float)rng.NextDouble() * 860, z = 79 + (float)rng.NextDouble() * 190;
            if (x > -8 && x < W + 8 && z < 130) continue;
            float r = (float)rng.NextDouble(); grove.Add(r < 0.5f ? "tree1" : r < 0.75f ? "tree2" : "tree3", x, z, r * 60, 0.8f + (float)rng.NextDouble() * 0.6f, Colors.White.Darkened(r * 0.2f), 0.9f + (float)rng.NextDouble() * 0.3f);
        }
        grove.End();
        // Airfield lights. A taxiway joins the runway on its south side, so no lamp stands there.
        lights.Begin();
        lights.Runway(new(rw, ry), new(1, 0), re - rw, 23.5f, 30, true, 8, (a, side) => side > 0 && (MathF.Abs(rw + a - Airfield.WestLink) < 26 || MathF.Abs(rw + a - link) < 26));
        foreach (float z in new[] { ty - 13, ty + 13 })
            for (float x = Airfield.WestLink - 6; x <= link + 6; x += 18) Edge(x, z);
        foreach (float x in new[] { Airfield.WestLink, link }) for (float z = ry + 40; z < ty - 24; z += 12) { Edge(x - 13, z); Edge(x + 13, z); }
        void Edge(float x, float z) { if (paving.Depth(Surface.Taxiway, x, z) is < 0 and > -3) lights.TaxiEdge(new(x, z)); }     // blue lamps only where there is grass
        for (float x = Airfield.WestLink + 24; x <= link - 24; x += 15) lights.Glow(new(x, 0.1f, ty), new("35e06a"), 0.5f, 1.5f);
        for (float x = -126; x < 250; x += 28) lights.Street(new(x, 72.4f), new(0, -1));      // over the curb road
        for (int row = 1; row <= l.CarParks; row += 2) for (float x = 20; x < W; x += 40) lights.Street(new(x, 73 + row * 11.5f), new(0, 1));
        lights.Beacon(new(-84, 6)); outside.Begin(); outside.Add("sock", new(rw + 95, 0, ry + 42), new(0, -1)); outside.End();
        foreach (var m in Driving.Masts(l.Stands)) lights.Hang(new(m.X, 16.6f, m.Y - 0.4f), 16.6f, 15, new("ffe6bd"), new(0, -13));
        for (float x = 6; x < W; x += 12) { lights.Spill(new(x, -3.2f), 9, new("ffc27a"), 2.6f); lights.Spill(new(x, 59.5f), 8, new("ffc27a"), 2.2f); }      // rooms behind the glass
        lights.End();
        this.apron.Place(Driving.Masts(l.Stands).Select(m => new Vector2(m.X, m.Y)));
        // Tower
        field.Add(new(-52, 13, 24), new(7, 26, 7), new("cfd3cf")); field.Add(new(-52, 28, 24), new(11, 4, 11), new("27414f")); field.Add(new(-52, 30.6f, 24), new(12, 1, 12), new("dfe2de"));
        fieldGlow.Add(new(-52, 32.5f, 24), new(0.6f, 0.6f, 0.6f), new("ff4030"));
        if (l.FireStation is { } fs)
        {
            Models.FireStation.Stamp(field, fieldGlow, new(fs.X, 0, fs.Y), new(0, -1));
        }
        field.End(); fieldGlow.End(); parked.End();
    }

    public void Rename(string name, Layout l) { AirportName = name; SetSign(l); }

    readonly List<Node3D> boards = [];

    /// <summary>A red sign beside the line where planes wait for the runway.</summary>
    void Board(Vector2 at, string text)
    {
        var b = new Node3D { Position = new(at.X, 0, at.Y) };
        b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(4.2f, 1.5f, 0.35f) }, Position = new(0, 1.2f, 0), MaterialOverride = new StandardMaterial3D { AlbedoColor = new("b3201a"), EmissionEnabled = true, Emission = new("7a120e"), EmissionEnergyMultiplier = 0.5f } });
        foreach (float x in new[] { -1.4f, 1.4f }) b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.12f, 0.5f, 0.12f) }, Position = new(x, 0.25f, 0), MaterialOverride = new StandardMaterial3D { AlbedoColor = new("4b5257") } });
        b.AddChild(new Label3D { Text = text, FontSize = 96, PixelSize = 0.0115f, OutlineSize = 0, Position = new(0, 1.2f, 0.19f), DoubleSided = false, Shaded = false });
        AddChild(b); boards.Add(b);
    }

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
        signs[1].Text = AirportCode; signs[1].Position = new((nx0 + nx1) / 2, high, ny + 0.2f); signs[1].RotationDegrees = new(0, 180, 0); signs[0].RotationDegrees = new(-35, 0, 0);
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
        for (int i = 0; i < shown.FireCover; i++) { var h = TruckHome(shown, i); traffic.Add("fire_truck", new(h.X, 0.03f, h.Y), new(0, -1), null, 1, true, false); }
    }

    /// <summary>Fire trucks turn like the other vehicles, and back into the station.</summary>
    (System.Numerics.Vector2 pos, System.Numerics.Vector2 face) Drive(Simulation sim, FireTruck f, float alpha, float dt)
    {
        if (!trips.TryGetValue(f, out var t)) { trips[f] = t = new Trip { Driver = new(VehicleShape.FireTruck) }; t.Driver.Put(f.Pos, f.Face); }
        var d = t.Driver; float left = Remaining(f.Pos, f.Route); bool home = f.State == TruckState.Returning;
        if (f.Route.Count > 0 && (!t.Moving || t.To != f.Route[^1]))
        {
            var way = new List<System.Numerics.Vector2> { d.Middle }; way.AddRange(home ? f.Route.GetRange(0, f.Route.Count - 1).Select(p => new System.Numerics.Vector2(p.X, MathF.Min(p.Y, -87))) : f.Route);      // home by the taxiway, past the station's drive, and then back down it
            if (home) way.Add(new(f.Home.X + (d.Middle.X > f.Home.X ? -14 : 14), -87));
            // On the way to a fire they take the grass if it is shorter. Going home they keep to the paving, and only drive through their own door.
            var space = Obstacles(sim, f); var paved = space.Open; var place = f.Home; var station = sim.Layout.FireStation ?? new(place.X, place.Y);
            space.Open = !home ? _ => true : p => paved(p) && (MathF.Abs(p.X - station.X) > 9 || p.Y < station.Y - 5.5f || p.Y > station.Y + 8 || MathF.Abs(p.X - place.X) < 2.3f);
            d.Go(way, home ? f.Route[^1] : null, [new(0, -1)], space, cut: t.Moving, backIn: home, aside: true); (t.To, t.Length, t.Wait) = (f.Route[^1], MathF.Max(left, 0.1f), home ? f.Id * 6f : 0);      // they leave a fire one after the other
        }
        t.Moving = f.Route.Count > 0;
        if ((t.Wait -= dt) < 0) d.Advance(dt, t.Moving ? 1 - MathF.Max(0, left - alpha * (home ? 9 : Tuning.FireTruckSpeed) * Tuning.Tick) / t.Length : 1, home ? 1 : 1.8f);
        return (d.Middle, d.Now.Face);
    }

    void DrawFire(Simulation sim, float alpha, float dt)
    {
        bool blink = (sim.Ticks / 4) % 2 == 0;
        foreach (var t in sim.FireTrucks)
        {
            var (pos, face) = Drive(sim, t, alpha, dt);
            traffic.Add("fire_truck", new(pos.X, 0.03f, pos.Y), new(face.X, face.Y), null, 1, true, t.State != TruckState.Ready); if (t.State != TruckState.Ready) Beams(new(pos.X, pos.Y), new(face.X, face.Y), 5.6f);
            if (t.State is TruckState.Driving or TruckState.Working)
            {
                var side = new Vector2(-face.Y, face.X) * (blink ? 0.7f : -0.7f);
                lamps.Add(new(pos.X + face.X * 3 + side.X, 3.45f, pos.Y + face.Y * 3 + side.Y), blink ? new("ff3020") : new("4a90ff"), 2.2f, 4);
            }
            if (t.State == TruckState.Working && sim.Emergency is { } w)
            {   // an arc of foam from the roof cannon
                var from = new Vector3(pos.X + face.X * 5.3f, 3.65f, pos.Y + face.Y * 5.3f); var to = FireSource(w);
                for (int i = 0; i < 34; i++)
                {
                    float k = (i + (sim.Ticks % 6) / 6f) / 34; var at = from.Lerp(to, k);
                    puffs.Add(at + new Vector3(0, MathF.Sin(k * MathF.PI) * 2.6f, 0), Vector3.One * (0.35f + k * 1.5f), new(0.93f, 0.96f, 0.97f, 0.75f - k * 0.35f));
                }
            }
        }
        if (sim.Emergency is not { Stage: FireStage.Burning or FireStage.Out } e) return;
        float left = Mathf.Clamp(e.WorkLeft / Tuning.FireFightSeconds, 0.15f, 1); double s = sim.Time;
        if (e.Kind == FireKind.FuelSpill)
        {
            moving.Add(new(e.At.X, 0.06f, e.At.Y), new(9, 0.05f, 7), e.Stage == FireStage.Out ? new("dfe6e8") : new("2a2433")); moving.Add(new(e.At.X + 3, 0.055f, e.At.Y + 2), new(6, 0.05f, 6), e.Stage == FireStage.Out ? new("e6ecee") : new("352d40"));
            return;
        }
        var source = FireSource(e);
        for (int i = 0; i < 60; i++)
        {   // smoke drifting downwind, and flames under it while it burns
            float k = (float)((s * 0.16 + i / 60.0) % 1), wob = MathF.Sin(i * 2.4f + (float)s * 0.7f) * (0.2f + k * 2.2f);
            var c = new Color("26262a").Lerp(new("85868a"), MathF.Sqrt(k)); c.A = 0.7f * MathF.Min(1, k * 10) * (1 - k) * (e.Stage == FireStage.Out ? 0.45f : 0.6f + left * 0.4f);
            puffs.Add(source + new Vector3(wob + k * day.Weather.Wind.X * 3, 0.5f + k * 19, MathF.Cos(i * 1.7f) * (0.2f + k * 2) + k * day.Weather.Wind.Y * 3), Vector3.One * (0.9f + k * 5.5f), c);
        }
        if (e.Stage != FireStage.Burning) return;
        for (int i = 0; i < 12; i++)
        {
            float k = (float)((s * 1.3 + i / 12.0) % 1);
            flames.Add(source + new Vector3(MathF.Sin(i * 2.4f) * 0.5f, 0.1f + k * 1.6f, MathF.Cos(i * 3.1f) * 0.5f), Vector3.One * (1.7f - k) * (0.5f + left * 0.5f), new(1, 1, 1, 1 - k * 0.7f));
        }
        lamps.Add(source + new Vector3(0, 0.6f, 0), new("ff8a2a"), 3.5f * left, 2);
    }

    /// <summary>Where it burns: the right engine of the plane, which is the side the fire trucks come from.</summary>
    Vector3 FireSource(Fire e)
    {
        if (e.Kind == FireKind.EngineFire)
            foreach (var (p, view) in planes) if (p.Flight.Index == e.Flight) return view.Body.GlobalTransform * (view.Facts.Engine + new Vector3(0, 0.3f, 1.2f));
        return new(e.At.X, 0.3f, e.At.Y);
    }

    /// <summary>Preview of the fire station while choosing its place.</summary>
    public void GhostStation(Vector2 at, bool ok) =>
        Models.FireStation.Stamp(ghost, ghost, new(at.X, 0.05f, at.Y), new(0, -1), null, 1, ok ? new Color(0.4f, 0.95f, 0.6f, 0.55f) : new Color(1, 0.35f, 0.3f, 0.55f));
}
