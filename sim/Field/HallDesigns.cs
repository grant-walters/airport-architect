namespace AirportSim;

/// <summary>Ready-made terminals, put together from the same parts as the player's own.</summary>
public static class HallDesigns
{
    /// <summary>What can be added to the ready-made lounge. The names are those that saves from before custom terminals used for its rooms.</summary>
    public static readonly string[] Extras = ["seats", "kitchen", "quiet", "rooms", "catering", "car"];

    /// <summary>
    /// A terminal that fits on five by two airfield tiles, with planes to the north and the road to the south. Its lounge has the door to the road 4 metres
    /// from the south edge, so a road right behind it is close enough.
    /// </summary>
    public static Hall Make(params IEnumerable<string> extras)
    {
        var with = extras.ToHashSet(); bool Has(string s) => with.Contains(s); var h = new Hall(); void Do(string? no) { if (no is not null) throw new InvalidOperationException(no); }
        bool wide = Has("seats"); int left = wide ? 14 : 19;
        Do(h.Paint("lounge", left, 6, 25, 12)); Do(h.Put("door", 22, 6, 0)); Do(h.Put("door", 22, 13, 0)); if (Has("car")) Do(h.Put("car", 25, 6, 0));
        Do(h.Put("desk", 20, 12, 0)); Do(h.Put("drinks", 24, 12, 0)); Do(h.Put("toilet", 23, 8, 2)); foreach (int x in new[] { 19, 20 }) Do(h.Put("armchair", x, 6, 2)); foreach (int y in new[] { 7, 8, 9 }) Do(h.Put("armchair", 21, y, 3)); foreach (int y in new[] { 8, 9, 10 }) Do(h.Put("armchair", 19, y, 1));
        if (wide) { foreach (int x in new[] { 15, 17 }) { Do(h.Put("sofa", x, 6, 2)); Do(h.Put("sofa", x, 11, 0)); } Do(h.Put("plant", 14, 6, 0)); Do(h.Put("plant", 14, 12, 0)); }
        if (Has("quiet"))
        {
            if (!wide) Do(h.Paint("hall", 14, 10, 18, 11)); Do(h.Paint("quiet", 8, 6, 13, 12)); Do(h.Put("door", 14, wide ? 9 : 10, 3)); if (!wide) Do(h.Put("door", 19, 11, 3));
            Do(h.Put("concierge", 11, 12, 0)); Do(h.Put("buffet", 9, 12, 0)); foreach (int x in new[] { 9, 10, 12 }) Do(h.Put("armchair", x, 6, 2)); foreach (int y in new[] { 7, 9, 10 }) Do(h.Put("armchair", 8, y, 1)); Do(h.Put("plant", 13, 6, 0));
        }
        if (Has("kitchen") || Has("rooms") || Has("catering"))
        {
            Do(h.Paint("hall", 26, 10, Has("rooms") ? 37 : 29, 11)); Do(h.Put("door", 26, 11, 3));
            if (Has("kitchen") || Has("catering")) { Do(h.Paint("kitchen", 26, 6, 29, 9)); Do(h.Put("door", 27, 10, 0)); if (Has("kitchen")) { Do(h.Put("stove", 26, 6, 2)); Do(h.Put("counter", 28, 6, 2)); } if (Has("catering")) Do(h.Put("catering", 29, 8, 3)); }
            if (Has("rooms")) foreach (int x in new[] { 30, 34 }) { Do(h.Paint("private", x, 6, x + 3, 9)); Do(h.Put("door", x + 3, 10, 0)); Do(h.Put("table", x, 6, 0)); }
        }
        return h;
    }

    /// <summary>A ready-made terminal on the field, turned so that its front faces the given way.</summary>
    public static Thing Place(int id, int x, int y, int rot, params IEnumerable<string> extras)
    {
        var h = Make(extras); int l = h.X, t = h.Y, w = 45, d = 18;
        for (int i = 0; i < (rot & 3); i++) { (l, t) = (d - t - h.H, l); h = h.Turned(); (w, d) = (d, w); }
        h.Shift(x * 9 + l - h.X, y * 9 + t - h.Y); return new Thing { Id = id, Kind = ThingKind.Terminal, Rot = rot, Hall = h }.Settled();
    }
    /// <summary>The ready-made terminal of the build menu, near the corner of the land.</summary>
    public static Thing Ready(int rot) => Place(0, 0, 0, rot);

    /// <summary>This terminal, if it is still a ready-made one that faces north, with one more thing added. What it has already stays the same piece.</summary>
    public static Hall Upgrade(Thing home, string extra)
    {
        var had = home.Hall!; var with = Extras.Where(e => e == extra || Made(e)).ToList(); var base_ = Make(); var h = Make(with); var desk = had.Fittings.Find(f => f.Kind == "desk")!; var first = base_.Fittings.Find(f => f.Kind == "desk")!;
        h.Shift(desk.X - first.X, desk.Y - first.Y); h.NextFitting = had.NextFitting; foreach (var f in h.Fittings) f.Id = had.Fittings.Find(o => o.Kind == f.Kind && (o.X, o.Y, o.Rot) == (f.X, f.Y, f.Rot))?.Id ?? h.NextFitting++;
        return h;
        bool Made(string e) => e switch { "seats" => had.Fittings.Exists(f => f.Kind == "sofa"), "kitchen" => had.Fittings.Exists(f => f.Kind == "stove"), "rooms" => had.Fittings.Exists(f => f.Kind == "table"), "quiet" => had.Rooms.Exists(r => r.Kind == "quiet"), _ => had.Fittings.Exists(f => f.Kind == e) };
    }
}

public sealed partial class Thing
{
    /// <summary>A new building of this kind, with the ready-made inside if it's a terminal.</summary>
    public static Thing New(ThingKind kind, int x, int y, int rot) => kind == ThingKind.Terminal ? HallDesigns.Ready(rot).At(x, y, rot) : new Thing { Kind = kind, X = x, Y = y, Rot = rot };
}

public sealed partial class Aerodrome
{
    /// <summary>Saves from before players shaped their terminals: gives each terminal the same rooms in the new form, and pays rooms back that weren't finished.</summary>
    void ShapeTerminals()
    {
        foreach (var t in Ground.Things.Concat(Jobs.Select(j => j.Thing!))) t?.Hall?.Modernize(); Sketch?.Modernize();
        bool old = Ground.Things.Exists(t => t.Kind == ThingKind.Terminal && t.Hall is null);
        foreach (var t in Ground.Things.Concat(Jobs.Select(j => j.Thing!).Where(t => t is not null)).Where(t => t.Kind == ThingKind.Terminal && t.Hall is null))
        {
            var had = Ground.Find(t.Id) ?? t; var made = HallDesigns.Place(t.Id, t.X, t.Y, t.Rot, had.Rooms ?? t.Rooms ?? []); t.Hall = made.Hall; t.Settled();
            foreach (string s in had.Shut ?? []) foreach (var f in made.Hall!.Fittings.Where(f => s switch { "kitchen" => f.Kind == "stove", "quiet" => f.Kind == "concierge", _ => f.Kind == s })) f.Shut = true;
        }
        foreach (var t in Ground.Things) t.Rooms = t.Shut = null; foreach (var j in Jobs) if (j.Thing is { } t) t.Rooms = t.Shut = null;
        foreach (var j in Jobs.Where(j => j.Kind == JobKind.Room).ToList()) { Withdraw(j); Tell("You can now shape the terminal yourself, so the room that was being built has been paid back.", 1, Terminal?.Center); }
        if (old && Terminal is { } home) Redirect(home);
    }
}
