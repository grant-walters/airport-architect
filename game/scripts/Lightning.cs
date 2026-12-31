using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>
/// Lightning, mostly far off over the hills and now and then just beyond the field. Off until something sets <see cref="Amount"/>, or the game is started with "--lightning 1".
/// Each flash swells and fades once, softly, and the next is at least five seconds away, so the picture never flickers. Graphics.Flashes makes them
/// weaker or takes them away. <see cref="Weather.Flashed"/> tells the sound where each one was, even when it isn't shown.
/// </summary>
public partial class Lightning : Node3D
{
    /// <summary>0 none, 1 a flash about every nine seconds.</summary>
    public float Amount;
    /// <summary>How bright the current flash is, 0 to 1, and where it comes from.</summary>
    public float Light { get; private set; }
    public Vector3 From { get; private set; } = Vector3.Up;
    readonly Random rng = new(3), close = new(5); float wait = 2, age = 99, strength; bool struck; readonly ShaderMaterial look = new() { Shader = GD.Load<Shader>("res://shaders/bolt.gdshader") }; readonly MeshInstance3D bolt = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, CustomAabb = new Aabb(new(-9000, -10, -9000), new(18000, 2000, 18000)) };
    float near = 0.25f;      // how many land near. A guess: enough to hear a sharp crack now and then
    const float Rise = 0.09f, Fade = 0.85f;
    float? hold;      // "--flash 1" keeps one flash still, for pictures

    public override void _Ready() { AddChild(bolt); bolt.MaterialOverride = look; if (Main.Args.TryGetValue("lightning", out var a) && float.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out var n)) Amount = n; if (Main.Args.ContainsKey("flash")) hold = 1; if (Main.Args.TryGetValue("near", out var c) && float.TryParse(c, System.Globalization.CultureInfo.InvariantCulture, out var share)) near = share; }

    public void Step(float dt, bool still)
    {
        if ((!still || hold is not null) && (wait -= dt * (hold is null ? 1 : 99)) <= 0 && Amount > 0.01f && (hold is null || age > 90)) { Strike(); wait = 5 + -MathF.Log(1 - rng.NextSingle() * 0.95f) * 4 / Amount; }
        if (age > 90) { Light = 0; return; }
        age += dt; float k = age < Rise ? age / Rise : MathF.Exp(-(age - Rise) / (Fade * 0.35f)); if (hold is not null) k = 1;
        float shown = Graphics.Flashes switch { FlashLevel.Off => 0, FlashLevel.Soft => 0.35f, _ => 1 };
        Light = k * strength * shown; bolt.Visible = struck && shown > 0 && k > 0.02f; look.SetShaderParameter("light", MathF.Pow(k, 0.7f) * shown); if (age > 3 && hold is null) { age = 99; Light = 0; bolt.Visible = false; }
    }

    void Strike()
    {
        // Mostly to the north, where the camera usually looks and the hills are
        float way = (rng.NextSingle() + rng.NextSingle() - 1) * 2.2f, far = 2300 + rng.NextSingle() * 3200; if (close.NextSingle() < near) { far = 600 + close.NextSingle() * 400; way *= 0.4f; }      // beyond the field, short of the town
         var at = new Vector2(150 + MathF.Sin(way) * far, -80 - MathF.Cos(way) * far);
        strength = (0.55f + rng.NextSingle() * 0.45f) * Mathf.Clamp(1.25f - far / 9000, 0.5f, 1); struck = rng.NextSingle() < 0.65f || hold is not null; age = 0; From = new Vector3(at.X, 900, at.Y).Normalized();
        if (struck) Draw(at);
        Weather.Tell(at, strength);
    }

    void Draw(Vector2 at)
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); var eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero; var side = (new Vector3(at.X, 0, at.Y) - new Vector3(eye.X, 0, eye.Z)).Cross(Vector3.Up).Normalized(); float thin = Mathf.Clamp(eye.DistanceTo(new(at.X, eye.Y, at.Y)) / 2500, 0.2f, 1);      // as thick on screen as one far away
        var lines = new List<(Vector3 a, Vector3 b, float wide)>(); Fork(new Vector3(at.X, 0, at.Y) + side * (rng.NextSingle() - 0.5f) * 500 * thin + Vector3.Up * 1100, new(at.X, -5, at.Y), 1, 0);
        foreach (var (a, b, w) in lines) foreach (var (wide, core) in new[] { (70f * thin, 0f), (7f * thin, 1f) })
        {
            var along = (b - a).Normalized(); var out_ = along.Cross(side.Cross(Vector3.Up)).Normalized() * wide * w * 0.5f; var over = along * wide * w * 0.12f; Vector3[] p = [a - out_ - over, a + out_ - over, b + out_ + over, b - out_ + over]; float[] u = [0, 1, 1, 0];
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) { st.SetUV(new(u[i], core)); st.SetColor(new Color(1, 1, 1, w)); st.AddVertex(p[i]); }
        }
        bolt.Mesh = st.Commit();
        void Fork(Vector3 a, Vector3 b, float w, int depth)
        {
            var path = new List<Vector3> { a, b }; float off = a.DistanceTo(b) * 0.16f * Mathf.Lerp(0.5f, 1, thin);
            for (int k = 0; k < 5; k++, off *= 0.55f) for (int i = path.Count - 1; i > 0; i--) path.Insert(i, (path[i] + path[i - 1]) / 2 + side * (rng.NextSingle() - 0.5f) * 2 * off + Vector3.Up * (rng.NextSingle() - 0.5f) * off * 0.6f);
            for (int i = 1; i < path.Count; i++)
            {
                lines.Add((path[i - 1], path[i], w * (1 - 0.35f * i / path.Count)));
                if (depth < 2 && i > 3 && i < path.Count - 6 && rng.NextSingle() < 0.13f) { float left = path[i].Y * (0.25f + rng.NextSingle() * 0.4f); Fork(path[i], path[i] + side * (rng.NextSingle() < 0.5f ? -1 : 1) * left * (0.5f + rng.NextSingle() * 0.6f) - Vector3.Up * left, w * 0.45f, depth + 1); }
            }
        }
    }
}
