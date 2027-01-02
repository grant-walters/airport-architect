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
        }
    }

    /// <summary>The terminal as it stands, the plan the player is drawing, and one that is being built.</summary>
    public HallView Built = null!, Draft = null!, Rising = null!;
    /// <summary>The player is working on the terminal, so the plan is shown in its place.</summary>
    public Hall? Plans;

    /// <summary>Tells the weather where the terminal stands, so that it doesn't rain inside when the roof comes off.</summary>
    void Shelter(Aerodrome a)
    {
        var dry = new List<Rect2>(); if ((Plans ?? a.Terminal?.Hall) is { } h) foreach (var (x, y, w, d) in HallView.Plates(h, (i, j) => h[i, j] != 0)) dry.Add(new Rect2(To(Hall.Corner(x, y)), w, d).Grow(0.2f));
        Weather.Shelter(dry); sheltered = Plans;
    }
    Hall? sheltered; bool sawTerminal;

    void DrawHalls(Aerodrome a, Vector3 camera, int selected)
    {
        if (sheltered != Plans) Shelter(a); float dt = (float)GetProcessDeltaTime(); var home = a.Terminal; Built.Visible = Plans is null; Draft.Visible = Plans is not null; Built.Show(home?.Hall, !sawTerminal || !Built.Visible); sawTerminal = true; Draft.Show(Plans, Draft.Shown is null && Plans is { Empty: false });
        if (Plans is not null) { roofLift = Mathf.MoveToward(roofLift, 1, dt * 3.5f); Draft.Set(roofLift, Night); roofOff = true; }
        else if (home is not null)
        {
            float far = camera.DistanceTo(At(home.Center)) - MathF.Max(home.Hall!.W, home.Hall.H) * 0.4f; roofOff = selected == home.Id || far < (roofOff ? 70 : 62);
            roofLift = Mathf.MoveToward(roofLift, roofOff ? 1 : 0, dt * 3.5f); Built.Set(roofLift, Night);
        }
        var job = a.Jobs.Find(j => j.Kind == JobKind.Build && j.Thing!.Kind == ThingKind.Terminal && j.Started); Rising.Show(job?.Thing!.Hall, true); if (job is not null) Rising.Set(0, 0, MathF.Min(0.99f, job.Progress));
        if (Plans is null && roofLift > 0.5f && a.HallJob is { Kind: JobKind.Hall } change) Plan.Blueprint(change.Thing!.Hall!, Fit.Ordered);
        Weather.Unroofed = home is null && Plans is null ? 1 : roofLift; if (shutKey != (shutKey = string.Join(',', home?.Hall?.Fittings.Where(f => f.Shut).Select(f => f.Id) ?? []))) Built.Changed();
    }
    string shutKey = "";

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

        if (a.Terminal is { Hall: { } hall } && a.Report?.Car is { } ramp && !a.Parties.Exists(p => p.Cart))
        {   // the car waits under its canopy
            var (p, q) = ramp.Sides; var away = Hall.Mid(p.x, p.y) - Hall.Mid(q.x, q.y); if (hall[p.x, p.y] != 0) away = -away; cars.Add("car_van", At(ramp.Center + away * 3.9f + Side(away) * 0.2f, 0.02f), To(Side(away)), new("1d2a3a"), 0.95f, true, false);
        }
        DrawHalls(a, camera, selected);

        if (Night <= 0.1f) return;
        if (a.Terminal?.Hall is { } lit) foreach (var f in lit.Fittings) if (f.Def.Door && lit.Outer(f)) lamps.Add(At(f.Center, 2.5f), new("ffd9a0"), 0.9f * Night, 1.6f);
        foreach (var t in a.Ground.Things)
        {
            var (ahead, up, n) = t.Kind switch { ThingKind.JetHangar => (16f, 7.6f, 3), ThingKind.FuelDepot => (3f, 4.4f, 2), _ => (0f, 0f, 0) };
            for (int i = 0; i < n; i++) lamps.Add(At(t.Center + t.Front * ahead + Side(t.Front) * ((i - (n - 1) / 2f) * (t.Kind == ThingKind.JetHangar ? 18 : 7)), up), new("ffd9a0"), 0.9f * Night, 1.6f);
        }
    }

    // ---- People in the terminal ----

    /// <summary>A seat someone took, and the way there. Without a seat they stand.</summary>
    sealed class Seated { public int Fitting = -1, Place; public List<V2> Way = []; public int Leg; public V2 Look; public Hall? Hall; }
    readonly Dictionary<long, Seated> seatOf = []; readonly HashSet<int> sits = [];

    Seated Sit(Aerodrome a, Party p, long key, V2 from)
    {
        var h = a.Terminal!.Hall!; var s = new Seated { Hall = h, Look = new(0, -1) }; var taken = seatOf.Where(o => o.Key != key && o.Value.Hall == h).Select(o => (o.Value.Fitting, o.Value.Place)).ToHashSet(); var map = a.Report?.Map; if (map is null) { s.Way = [from]; return s; }
        // Their own room first, then the closest free seat anywhere
        var free = h.Fittings.Where(f => f.Def.Seats > 0 && !f.Shut).SelectMany(f => f.Places().Select((q, i) => (f, i, q.at, q.face))).Where(q => !taken.Contains((q.f.Id, q.i))).OrderBy(q => (h.RoomOf(q.f) == p.Room ? 0 : 1000) + V2.Distance(q.at, p.Pos)).ToList(); int start = map.Near(from);
        foreach (var q in free.Take(3))
        {
            int by = map.Near(q.at + q.face * 0.8f, h.RoomOf(q.f)); if (by < 0 || map.Way(start, i => i == by, null, true) is not { } way) continue;
            s.Fitting = q.f.Id; s.Place = q.i; s.Look = q.face; s.Way = [.. map.Points(way), q.at]; return s;
        }
        float turn = key % 7 * 0.9f; var spot = map.Near(p.Pos + new V2(MathF.Cos(turn), MathF.Sin(turn)) * (1 + key % 3 * 0.7f), p.Room); s.Way = [spot < 0 ? p.Pos : map.Mid(spot)]; return s;
    }

    /// <summary>One guest in the lounge, on the way to a seat or in it.</summary>
    void Lounger(Aerodrome a, Party p, int i)
    {
        long key = (long)p.Trip * 32 + i; if (a.Terminal?.Hall is not { } h) return; var at = who.TryGetValue(key, out int id) ? new V2(crowd.X[id], crowd.Y[id]) : p.Pos;
        if (!seatOf.TryGetValue(key, out var s) || s.Hall != h) seatOf[key] = s = Sit(a, p, key, at);
        float step = FieldTuning.Walk * Tuning.Tick * 1.2f; while (s.Leg < s.Way.Count - 1 && V2.Distance(at, s.Way[s.Leg]) <= step) s.Leg++; var way = s.Way[s.Leg] - at; bool there = s.Leg == s.Way.Count - 1 && way.Length() <= step;
        Person(key, there ? s.Way[^1] : way.LengthSquared() < 1e-6f ? at : at + V2.Normalize(way) * MathF.Min(step, way.Length()), there ? 0 : FieldTuning.Walk, there ? s.Look : way.LengthSquared() < 1e-6f ? s.Look : V2.Normalize(way), PeopleView.Palette[(p.Trip * 7 + i * 5) % PeopleView.Palette.Length], false);
        if (who.TryGetValue(key, out id)) { if (there && s.Fitting >= 0) sits.Add(id); else sits.Remove(id); }
    }
    void SeatsLeft(Aerodrome a)
    {
        if (seatOf.Count > 0) foreach (var k in seatOf.Keys.Where(k => !a.Parties.Exists(p => p.Trip == k / 32 && p.State == PartyState.Lounge)).ToList()) { seatOf.Remove(k); if (who.TryGetValue(k, out int id)) sits.Remove(id); }
        // Whoever works there: behind a desk, in front of a stove
        if (a.Terminal?.Hall is { } h && (a.Minute is > 300 and < 1380 || a.InLounge > 0)) foreach (var f in h.Fittings) if (f.Def.Staff.Length > 0 && !f.Shut)
        {
            var front = Grounds.Dir(f.Rot); bool behind = f.Kind is "desk" or "concierge", door = f.Def.Door; if (door && h[f.X, f.Y] == 0) front = -front; var at = f.Center + (door ? -front * 0.9f + Side(front) * 0.7f : front * (behind ? -0.27f : 0.95f)); if (door) front = -front;
            Person(1L << 40 | (long)f.Id, at, 0, behind || door ? front : -front, f.Kind is "stove" or "catering" ? new("f1f1ee") : new("1f3346"), false);
        }
    }
}
