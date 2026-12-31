using System;
using System.Collections.Generic;
using System.Linq;
using AirportSim;
using Godot;
using V2 = System.Numerics.Vector2;

namespace AirportGame;

/// <summary>What the executive stage adds to the airfield: jet stands, the terminal with guests inside, fuel trucks, cars and runway lights.</summary>
public partial class FieldView
{
    ThingBatch roofs = null!; const float Wing = 17.05f;
    static V2 Side(V2 f) => new(-f.Y, f.X);
    bool roofOff; float roofLift;

    /// <summary>Buildings of this stage. Returns false for everything else.</summary>
    void DrawJetThing(Aerodrome a, Thing t, Color white, Color yellow)
    {
        var c = t.Center; var f = t.Front; var r = Side(f); float w = t.Def.W * Cell / 2, d = t.Def.H * Cell / 2;
        Vector2 P(float right, float ahead) => To(c + r * right + f * ahead);
        void Floor(Surface s, float inset = 0) { float x = t.W * Cell / 2 - inset, y = t.H * Cell / 2 - inset; paving.Fill(s, c.X - x, c.Y - y, c.X + x, c.Y + y); }
        switch (t.Kind)
        {
            case ThingKind.JetStand or ThingKind.LargeStand:
                Floor(Surface.Apron); float e = 1.2f;
                paving.Line([P(-w + e, d), P(-w + e, -d + e), P(w - e, -d + e), P(w - e, d)], 0.22f, white with { A = 0.8f });
                paving.Line([P(0, d), P(0, -d + 5)], 0.22f, yellow); paving.Line([P(-2.2f, -d + 5), P(2.2f, -d + 5)], 0.3f, yellow);
                foreach (float s in new[] { -1f, 1f }) Put("cone", At(c + r * s * (w - 0.6f) - f * (d - 0.6f)), f);
                break;
            case ThingKind.JetHangar: Floor(Surface.Apron); Put("jet_hangar", At(c), f); break;
            case ThingKind.FuelDepot: Floor(Surface.Gravel, 0.2f); Put("fuel_depot", At(c), f); break;
            case ThingKind.Terminal:
                paving.Fill(Surface.Apron, MathF.Min(P(-w, 6).X, P(w, d).X), MathF.Min(P(-w, 6).Y, P(w, d).Y), MathF.Max(P(-w, 6).X, P(w, d).X), MathF.Max(P(-w, 6).Y, P(w, d).Y));      // a walk along the front
                Put("terminal", At(c), f);
                if (t.Rooms.Contains("quiet")) Put("wing_quiet", At(c - r * Wing), f);
                if (t.Rooms.Contains("rooms")) Put("wing_rooms", At(c + r * Wing), f);
                break;
        }
    }

    void DrawEdgeLights(Strip s)
    {
        if (!s.Lit) return; foreach (var p in EdgeLights(s)) things.Add("edge_light", At(p), To(s.Along));
    }
    static IEnumerable<V2> EdgeLights(Strip s) { var side = Side(s.Along) * (s.Wide * Cell / 2 + 1); for (int i = 0; i <= s.Length; i += 4) { var m = s.Start + s.Along * (i * Cell); yield return m + side; yield return m - side; } }

    /// <summary>Everything of this stage that moves or changes with the time of day. Cars go in the same batch as the others.</summary>
    void DrawJets(Aerodrome a, float alpha, float dt, Vector3 camera, int selected, Func<object, Vector3, float, (Vector3 at, float yaw)> between)
    {
        // Steps down from the door while guests are on their way
        foreach (var c in a.Crafts)
        {
            if (c.Type.Size == 0 || c.State != CraftState.Parked || a.Ground.Find(c.At)?.Kind == ThingKind.JetHangar && !a.Parties.Exists(p => p.Trip == c.Trip && p.State == PartyState.ToPlane)) continue;
            if (!a.Parties.Exists(p => p.Trip == c.Trip && p.State is PartyState.ToPlane or PartyState.Entering or PartyState.Lounge)) continue;
            var f = new V2(MathF.Cos(c.Heading), MathF.Sin(c.Heading)); var left = -Side(f); var door = PlaneFacts.Of(c.Type.Type.Shape).Door; cars.Add("airstairs", At(c.Pos + left * (0.03f - door.X) - f * door.Z), To(-f), null, door.Y);
        }
        foreach (var t in a.FuelTrucks)
        {
            bool busy = t.State is not FuelState.Idle; var (at, face) = Drive(t, VehicleShape.FuelTruck, t.Pos, t.Heading, t.Path, t.Leg, alpha, dt); cars.Add("fuel_truck", at, face, new("c23b2e"), 1, true, busy);
            if (t.State is FuelState.Filling && a.Ticks / 6 % 2 == 0) lamps.Add(at + new Vector3(0, 2.9f, 0), new("ffae2e"), 1.3f, 2.5f);
        }
        foreach (var r in a.Rides) { var (at, face) = Drive(r, VehicleShape.Car, r.Pos, r.Heading, r.Path, r.Leg, alpha, dt); cars.Add("car_suv", at, face, r.Paint % 3 == 0 ? new("e9e9e4") : new("16191d"), 1, true, Night > 0.2f); }
        foreach (var p in a.Parties) if (p.Cart && p.State is PartyState.ToPlane or PartyState.Entering) if (p.Cart) { var (at, h) = between(p, At(p.Pos, 0.02f), p.Heading); cars.Add("car_van", at, new(MathF.Cos(h), MathF.Sin(h)), new("1d2a3a"), 0.95f, true, Night > 0.2f); }

        // The roof comes off when you look closely or click the terminal.
        roofs.Begin();
        if (a.Terminal is { } home)
        {
            var c = home.Center; var f = home.Front; var r = Side(f); float far = camera.DistanceTo(At(c)); roofOff = selected == home.Id || far < (roofOff ? 78 : 70);
            roofLift = Mathf.MoveToward(roofLift, roofOff ? 1 : 0, (float)GetProcessDeltaTime() * 3.5f);
            if (roofLift < 1) { float up = roofLift * roofLift * 7, size = 1 - roofLift * 0.12f; if (roofLift < 0.75f) { roofs.Add("terminal_roof", At(c, up), To(f), null, size); if (home.Rooms.Contains("quiet")) roofs.Add("wing_roof", At(c - r * Wing, up), To(f), null, size); if (home.Rooms.Contains("rooms")) roofs.Add("wing_roof", At(c + r * Wing, up), To(f), null, size); } }
            if (home.Open("car") && !a.Parties.Exists(p => p.Cart)) cars.Add("car_van", At(c + r * 9.5f + f * 7.6f, 0.02f), To(r), new("1d2a3a"), 0.95f, true, false);
        }
        roofs.End();

        if (Night <= 0.1f) return;
        foreach (var s in a.Ground.Strips) if (s.Lit)
            {
                foreach (var p in EdgeLights(s)) lamps.Add(At(p, 0.45f), new("ffe9bd"), 1.5f * Night, 3.2f);
                var side = Side(s.Along); for (int k = -3; k <= 3; k++) { lamps.Add(At(s.Start - s.Along * 1.5f + side * k * 2.6f, 0.4f), new("38ff72"), 1.3f * Night, 3); lamps.Add(At(s.Start + s.Along * (s.Length * Cell + 1.5f) + side * k * 2.6f, 0.4f), new("ff3a2a"), 1.3f * Night, 3); }
            }
        foreach (var t in a.Ground.Things)
        {
            var (ahead, up, n) = t.Kind switch { ThingKind.Terminal => (8f, 3f, 3), ThingKind.JetHangar => (16f, 7.6f, 3), ThingKind.FuelDepot => (3f, 4.4f, 2), _ => (0f, 0f, 0) };
            for (int i = 0; i < n; i++) lamps.Add(At(t.Center + t.Front * ahead + Side(t.Front) * ((i - (n - 1) / 2f) * (t.Kind == ThingKind.JetHangar ? 18 : 7)), up), new("ffd9a0"), 2.4f * Night, 1.8f);
        }
    }

    // ---- Guests in the terminal ----

    /// <summary>Places to sit, in the model's own metres, and which way one faces there: 0 the planes, 1 right, 2 the street, 3 left.</summary>
    static readonly (float x, float z, int face, string room)[] Places =
    [
        (-8, .35f, 0, ""), (-7, .35f, 0, ""), (-9.4f, -1, 1, ""), (-9.4f, -2.3f, 1, ""), (-4.6f, -1, 3, ""), (-4.6f, -2.3f, 3, ""), (-6, .35f, 0, ""), (-7, -3.55f, 2, ""),
        (-8, -3.55f, 2, "seats"), (-6, -3.55f, 2, "seats"), (-10, 3.55f, 0, "seats"), (-8.9f, 3.55f, 0, "seats"), (-7.8f, 3.55f, 0, "seats"), (-6.7f, 3.55f, 0, "seats"),
        (-Wing - 2.6f, -3, 1, "quiet"), (-Wing - 2.6f, -1, 1, "quiet"), (-Wing + 2.6f, -3, 3, "quiet"), (-Wing + 2.6f, -1, 3, "quiet"), (-Wing - 2.6f, 1, 1, "quiet"), (-Wing + 2.6f, 1, 3, "quiet"),
        (Wing - 1, -4.05f, 2, "rooms"), (Wing - 1, -1.55f, 0, "rooms"), (Wing + 1.1f, -4.05f, 2, "rooms"), (Wing + 1.1f, -1.55f, 0, "rooms"), (Wing + .1f, -4.05f, 2, "rooms"), (Wing + .1f, -1.55f, 0, "rooms"),
    ];
    readonly Dictionary<long, int> seatOf = []; readonly HashSet<int> sits = [];

    /// <summary>One guest in the lounge, on the way to a seat or in it.</summary>
    void Lounger(Aerodrome a, Party p, int i)
    {
        long key = (long)p.Trip * 32 + i; if (a.Terminal is not { } home) return;
        if (!seatOf.TryGetValue(key, out int seat)) { seat = Array.FindIndex(Places, s => (s.room.Length == 0 || home.Rooms.Contains(s.room)) && !seatOf.ContainsValue(Array.IndexOf(Places, s))); seatOf[key] = seat; }
        var f = home.Front; var r = Side(f); V2 goal, look;
        if (seat < 0) { float turn = (float)(key % 7); goal = Aerodrome.In(home, -1.4f + turn * 0.7f, -3.6f + key % 3); look = f; }      // nowhere to sit
        else { var s = Places[seat]; goal = Aerodrome.In(home, s.x, s.z); look = s.face switch { 0 => f, 1 => r, 2 => -f, _ => -r }; }
        var at = who.TryGetValue(key, out int id) ? new V2(crowd.X[id], crowd.Y[id]) : p.Pos; var way = goal - at; float step = FieldTuning.Walk * Tuning.Tick * 1.2f; bool there = way.Length() <= step;
        Person(key, there ? goal : at + V2.Normalize(way) * step, there ? 0 : FieldTuning.Walk, there ? look : V2.Normalize(way), PeopleView.Palette[(p.Trip * 7 + i * 5) % PeopleView.Palette.Length], false);
        if (who.TryGetValue(key, out id)) { if (there && seat >= 0) sits.Add(id); else sits.Remove(id); }
    }
    void SeatsLeft(Aerodrome a) { if (seatOf.Count > 0) foreach (var k in seatOf.Keys.Where(k => !a.Parties.Exists(p => p.Trip == k / 32 && p.State == PartyState.Lounge)).ToList()) { seatOf.Remove(k); if (who.TryGetValue(k, out int id)) sits.Remove(id); } }
}
