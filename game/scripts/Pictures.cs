using System;
using System.Collections.Generic;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>Small line icons, and pictures of buildable things taken from the real models.</summary>
public static class Pictures
{
    static readonly Dictionary<string, Texture2D> icons = [];
    /// <summary>Drawn on a 24 by 24 grid, in lines only.</summary>
    static string Lines(string name) => name switch
    {
        "select" => "<path d='M6 3l12 9-5.5 1L16 20l-3 1.4-3.2-7L6 18z'/>",
        "move" => "<path d='M12 3v18M3 12h18M9 6l3-3 3 3M9 18l3 3 3-3M6 9l-3 3 3 3M18 9l3 3-3 3'/>",
        "remove" => "<path d='M5 7h14M10 7V4h4v3M7 7l1 13h8l1-13M10.5 11v6M13.5 11v6'/>",
        "taxiways" => "<path d='M4 20h6a4 4 0 0 0 4-4V8a4 4 0 0 1 4-4h2M4 14h3a2 2 0 0 0 2-2V4'/>",
        "buildings" => "<path d='M3 20v-7a9 8 0 0 1 18 0v7zM8 20v-6h8v6'/>",
        "runways" => "<path d='M8 3L4 21M16 3l4 18M12 4v3M12 10.5v3M12 17v4'/>",
        "schedule" => "<rect x='4' y='5' width='16' height='15' rx='2'/><path d='M4 10h16M8 3v4M16 3v4M8 14h4'/>",
        "pilots" => "<circle cx='12' cy='8' r='4'/><path d='M4 21c0-5 3.500-7 8-7s8 2 8 7'/>",
        "builders" => "<path d='M4 15a8 8 0 0 1 16 0M2.500 15h19v3h-19zM10 7.500V5h4v2.500'/>",
        "office" => "<path d='M3 11l9-7 9 7M5.500 10v10h13V10M10 20v-6h4v6'/>",
        "money" => "<circle cx='12' cy='12' r='9'/><path d='M15 8.500c-1-1-5.500-1.400-5.500 1.200 0 3 5.500 1.600 5.500 4.500 0 2.700-4.800 2.400-6 1M12 6v12'/>",
        "help" => "<circle cx='12' cy='12' r='9'/><path d='M9.500 9.500c0-3.500 5.200-3.200 5.200 0 0 2-2.700 2.200-2.700 4.200M12 17v.4'/>",
        "guests" => "<path d='M4 12a3 3 0 0 1 3 3v2h10v-2a3 3 0 0 1 3-3M6 12V8a3 3 0 0 1 3-3h6a3 3 0 0 1 3 3v4M4 12v7h16v-7M7 19v2M17 19v2'/>",
        "private" => "<path d='M12 3c1.200 1.500 1.500 3 1.500 5v2l7.500 4v2l-7.500-2v4l2.500 2v1.500L12 20.500l-4 1V20l2.500-2v-4L3 16v-2l7.500-4V8c0-2 .3-3.500 1.500-5z'/>",
        "redo" => "<path d='M16 5l4 4-4 4M20 9H10a6 6 0 0 0 0 12h4'/>", "floors" => "<path d='M3 8l9-5 9 5-9 5zM3 12.500l9 5 9-5M3 17l9 5 9-5'/>", "rooms" => "<path d='M3 4h18v16H3zM12 4v6M12 14v6M3 12h5'/>",
        "undo" => "<path d='M8 5L4 9l4 4M4 9h10a6 6 0 0 1 0 12h-4'/>",
        "menu" => "<path d='M4 6h16M4 12h16M4 18h16'/>",
        "open" => "<path d='M6 9l6 6 6-6'/>", "closed" => "<path d='M9 6l6 6-6 6'/>",
        "done" => "<path d='M4 4h16v16H4zM8 12l3 3 5-6'/>", "todo" => "<path d='M4 4h16v16H4z'/>",
        "bell" => "<path d='M6 16V11a6 6 0 0 1 12 0v5l2 2H4zM10 21h4'/>", "muted" => "<path d='M6 16V11a6 6 0 0 1 12 0v5l2 2H4zM10 21h4M3 3l18 18'/>",
        "cross" => "<path d='M5 5l14 14M19 5L5 19'/>", "up" => "<path d='M12 20V5M6 11l6-6 6 6'/>", "down" => "<path d='M12 4v15M6 13l6 6 6-6'/>", "first" => "<path d='M5 4h14M12 21V9M6 14l6-6 6 6'/>",
        _ => "",
    };
    public static Texture2D Icon(string name, float size = 2.5f)
    {
        string key = name + size; if (icons.TryGetValue(key, out var t)) return t;
        var image = new Image(); image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24' fill='none' stroke='#eef3f6' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'>{Lines(name)}</svg>", size);
        return icons[key] = ImageTexture.CreateFromImage(image);
    }

    static (SubViewport view, Control picture) Scene(Vector2I size)
    {
        var view = new SubViewport { Size = size * 2, OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        var picture = new TextureRect { CustomMinimumSize = size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore };
        picture.AddChild(view); picture.Texture = view.GetTexture();
        view.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new(0, 0, 0, 0), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new("c8d6e6"), AmbientLightEnergy = 0.7f, TonemapMode = Godot.Environment.ToneMapper.Filmic } });
        view.AddChild(new DirectionalLight3D { RotationDegrees = new(-48, 148, 0), LightEnergy = 1.25f });
        return (view, picture);
    }
    static void Look(SubViewport view, float far, float up) { var cam = new Camera3D { Fov = 30, Current = true }; view.AddChild(cam); var look = new Vector3(0, up, 0); cam.LookAtFromPosition(look + new Vector3(-0.55f, 0.72f, -0.95f).Normalized() * far * 1.08f, look, Vector3.Up); }

    static readonly Dictionary<(string, Vector2I), SubViewport> taken = [];
    /// <summary>A card for the terminal designer: a piece of furniture, a small room, or a whole terminal. Each picture is taken once and then kept.</summary>
    /// <param name="keeper">What the pictures live in. They go when it goes.</param>
    public static Control Piece(string id, Vector2I size, Node keeper)
    {
        if (!taken.TryGetValue((id, size), out var had) || !GodotObject.IsInstanceValid(had)) { var made = Piece(id, size); had = taken[(id, size)] = made.GetChild<SubViewport>(0); made.RemoveChild(had); keeper.AddChild(had); made.QueueFree(); }
        return new TextureRect { Texture = had.GetTexture(), CustomMinimumSize = size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore };
    }
    static Control Piece(string id, Vector2I size)
    {
        var (view, picture) = Scene(size); void Inside(Hall h, float far) { var v = HallView.Make(view); v.Set(1, 0); v.Show(h, true); var c = Hall.Corner(h.X, h.Y); v.Position = new(-c.X - h.W / 2f, 0, -c.Y - h.H / 2f); Look(view, far, 0.4f); }
        if (id == "terminal") { Inside(HallDesigns.Make("seats"), 29); return picture; }
        if (FieldScreen.IsRoom(id))
        {
            var h = new Hall(); h.Paint(id, 10, 10, id == "hall" ? 16 : 14, id == "hall" ? 12 : 13); void Put(string kind, int x, int y, int rot) => h.Put(kind, x, y, rot);
            switch (id) { case "lounge": Put("sofa", 12, 13, 0); Put("armchair", 14, 11, 3); Put("plant", 14, 13, 0); break; case "kitchen": Put("stove", 12, 13, 0); Put("counter", 10, 13, 0); break; case "quiet": Put("armchair", 11, 13, 0); Put("armchair", 13, 13, 0); Put("plant", 12, 13, 0); break; case "private": Put("table", 11, 11, 0); break; }
            Inside(h, id == "hall" ? 14 : 12.5f); return picture;
        }
        if (id is "build" or "wall" or "box" or "clear")
        {
            var h = new Hall(); h.Build(10, 10, 15, 14); if (id == "wall") h.Line(13, 10, 13, 15); else if (id == "box") h.Box(12, 12, 15, 14); else if (id == "clear") { h.Line(13, 10, 13, 11); h.Line(13, 14, 13, 15); } else h.Put("door", 12, 10, 0); Inside(h, 15); return picture;
        }
        if (HallPlan.Floor(id) >= 0) { var h = new Hall(); h.Build(10, 10, 13, 12); h.Lay(id, 10, 10, 13, 12); var v = HallView.Make(view); v.Set(1, 0, 0.3f); v.Show(h, true); var c = Hall.Corner(10, 10); v.Position = new(-c.X - 2, 0, -c.Y - 1.5f); Look(view, 9, 0); return picture; }
        var d = HallPlan.Fitting(id); float wide = MathF.Max(d.W, d.H); view.AddChild(new MeshInstance3D { Mesh = FieldModels.Get(id == "car" ? "hall_car_door" : "hall_" + id), RotationDegrees = new(0, 20, 0) }); Look(view, id == "door" ? 6.5f : id == "car" ? 11 : 2.6f + wide * 2.1f, id is "door" or "car" ? 1.1f : 0.45f); return picture;
    }

    /// <summary>Sets up a tiny scene for one menu card and takes its picture once.</summary>
    public static Control Of(FieldTool tool, ThingKind kind, Vector2I size)
    {
        if (kind == ThingKind.Terminal && tool == FieldTool.Thing) return Piece("terminal", size);      // before a scene is made: one that nobody uses is never freed
        var (view, picture) = Scene(size);
        void Slab(float x, float z, float w, float d, string c, float y = 0) => view.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(w, 0.25f, d) }, Position = new(x, y - 0.13f, z), MaterialOverride = new StandardMaterial3D { AlbedoColor = new(c), Roughness = 1 } });
        void Model(string name) => view.AddChild(new MeshInstance3D { Mesh = FieldModels.Get(name) });
        float far = 34; const string grass = "6f8a45", dirt = "a5805f", gravel = "a9a296", tar = "4a4e52", white = "e8e8e0";
        switch (tool)
        {
            case FieldTool.Thing:
                float lawn = kind == ThingKind.Bench ? 7 : ThingDef.Get(kind) is { Stage: > 1 } big ? Math.Max(big.W, big.H) * 9 : 18; Slab(0, 0, lawn, lawn, grass);
                if (kind == ThingKind.CarPark) { Slab(0, 0, 17, 17, gravel, 0.06f); for (int i = 0; i <= 4; i++) foreach (float z in new[] { -4.8f, 4.8f }) Slab(-8.2f + i * 4.1f, z, 0.35f, 5.2f, white, 0.12f); foreach (var (x, z, c) in new[] { (-6.1f, -4.8f, "8b1e24"), (2.1f, 4.8f, "35506b") }) { Slab(x, z, 1.9f, 4.3f, c, 0.9f); Slab(x, z, 1.6f, 2.2f, "22262a", 1.4f); Slab(x, z, 1.9f, 4.3f, c, 0.65f); } }
                if (kind == ThingKind.TieDown) { foreach (float x in new[] { -8.3f, 8.3f }) Slab(x, 0, 0.4f, 16.4f, white, 0.08f); Slab(0, 8.2f, 17, 0.4f, white, 0.08f); Model("tie"); view.AddChild(new PlaneView(FieldPlane.All[0].Type.Shape, Liveries.For("local-pilots", 3)) { RotationDegrees = new(0, 180, 0) }); }
                if (kind == ThingKind.Hangar) { Model("hangar"); far = 37; } if (kind == ThingKind.Pump) { Slab(0, 0, 17, 17, dirt, 0.06f); Model("pump"); far = 27; } if (kind == ThingKind.Bench) { Model("bench"); far = 14; }
                if (kind is ThingKind.JetStand or ThingKind.LargeStand) { float s = lawn; Slab(0, 0, s, s, "8d9091", 0.06f); foreach (float x in new[] { -s / 2 + 1.2f, s / 2 - 1.2f }) Slab(x, 0, 0.5f, s, white, 0.1f); Slab(0, 0, 0.5f, s - 8, "e0ab25", 0.1f); view.AddChild(new PlaneView(FieldPlane.Get(kind == ThingKind.JetStand ? "guzzy-violation" : "waltstream-w560").Type.Shape, Liveries.For("local-pilots", 2))); far = s * 1.5f; }
                if (kind == ThingKind.JetHangar) { Model("jet_hangar"); far = 84; } if (kind == ThingKind.FuelDepot) { Model("fuel_depot"); far = 44; } 
                break;
            case FieldTool.Runway: case FieldTool.PavedRunway: case FieldTool.Lengthen: Slab(0, 0, 36, 18, grass); Slab(tool == FieldTool.Lengthen ? -6 : 0, 0, tool == FieldTool.Lengthen ? 24 : 36, 11, tool == FieldTool.PavedRunway ? tar : dirt, 0.08f); for (int i = -1; i < 2; i++) Slab(i * 11, 0, 5, 0.6f, tool == FieldTool.PavedRunway ? white : "7a5a40", 0.14f); if (tool == FieldTool.Lengthen) { for (int i = 0; i < 4; i++) Slab(15 - i * 0.9f, 0, 0.9f, 1.5f + i * 2, "f4c95d", 0.2f); Slab(9.5f, 0, 5, 1.8f, "f4c95d", 0.2f); } far = 46; break;
            default:
                Slab(0, 0, 18, 18, grass); string way = tool == FieldTool.Road ? gravel : tool == FieldTool.Taxiway ? tar : dirt; float wide = tool == FieldTool.Road ? 5 : 8; Slab(-9 + (9 + wide / 2) / 2, 0, 9 + wide / 2, wide, way, 0.06f); Slab(0, (9 - wide / 2) / 2 + wide / 4, wide, 9 + wide / 2 - wide / 4 * 2, way, 0.06f);
                if (tool == FieldTool.Taxiway) { Slab(-4.5f, 0, 9.3f, 0.5f, "e0ab25", 0.1f); Slab(0, 4.5f, 0.5f, 9, "e0ab25", 0.1f); } far = 32; break;
        }
        var cam = new Camera3D { Fov = 30, Current = true }; view.AddChild(cam); var look = new Vector3(0, far < 20 ? 0.3f : 1, 0); cam.LookAtFromPosition(look + new Vector3(-0.55f, 0.72f, -0.95f).Normalized() * far * 1.08f, look, Vector3.Up);
        return picture;
    }
}
