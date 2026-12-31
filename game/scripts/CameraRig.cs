using Godot;

namespace AirportGame;

/// <summary>Pan, turn, tilt and zoom, from the whole airfield down to eye level.</summary>
public partial class CameraRig : Node3D
{
    public Camera3D Cam = null!;
    Vector3 focus = new(78, 0, 26), focusNow;
    float yaw, pitch = 0.95f, dist = 88, yawNow, pitchNow, distNow;
    bool turning, dragging;
    public float Distance => dist;

    public override void _Ready()
    {
        Cam = new Camera3D { Fov = 50, Near = 0.15f, Far = 4000, Current = true };
        AddChild(Cam);
        Snap();
    }

    public void Set(Vector3 at, float yawDeg, float pitchDeg, float distance)
    { focus = at; yaw = Mathf.DegToRad(yawDeg); pitch = Mathf.DegToRad(pitchDeg); dist = distance; Snap(); }
    void Snap() { focusNow = focus; yawNow = yaw; pitchNow = pitch; distNow = dist; Place(); }

    /// <summary>Glides to a place, moving closer if far away.</summary>
    public void LookAtPlace(Vector2 p, float distance = 60) { focus = new(p.X, 0, p.Y); dist = Mathf.Min(dist, distance); if (pitch < 0.5f) pitch = 0.8f; }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            var m = Vector2.Zero;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) m.Y -= 1;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) m.Y += 1;
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) m.X -= 1;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) m.X += 1;
            if (m != Vector2.Zero) Pan(m.Normalized() * dt * Mathf.Clamp(dist, 8, 400) * 0.9f);
            if (Input.IsKeyPressed(Key.Q)) yaw += dt * 1.6f;
            if (Input.IsKeyPressed(Key.E)) yaw -= dt * 1.6f;
        }
        float k = 1 - Mathf.Exp(-dt * 12);
        focusNow = focusNow.Lerp(focus, k); yawNow = Mathf.Lerp(yawNow, yaw, k); pitchNow = Mathf.Lerp(pitchNow, pitch, k); distNow = Mathf.Lerp(distNow, dist, k);
        Place();
    }

    void Pan(Vector2 m)
    {
        focus += new Vector3(m.X * Mathf.Cos(yaw) + m.Y * Mathf.Sin(yaw), 0, -m.X * Mathf.Sin(yaw) + m.Y * Mathf.Cos(yaw));
        focus = new(Mathf.Clamp(focus.X, -400, 650), 0, Mathf.Clamp(focus.Z, -300, 200));
    }

    void Place()
    {
        var dir = new Vector3(Mathf.Sin(yawNow) * Mathf.Cos(pitchNow), Mathf.Sin(pitchNow), Mathf.Cos(yawNow) * Mathf.Cos(pitchNow));
        var at = focusNow + Vector3.Up * 1.4f;
        Cam.Position = at + dir * distNow;
        Cam.LookAt(at, Mathf.Abs(dir.Y) > 0.999f ? Vector3.Forward : Vector3.Up);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton b)
        {
            // A panel under the mouse keeps the wheel, also when there is nothing left to scroll in it.
            if (b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && GetViewport().GuiGetHoveredControl() is not null) return;
            if (b.ButtonIndex == MouseButton.WheelUp && b.Pressed) dist = Mathf.Max(3, dist * 0.88f);
            if (b.ButtonIndex == MouseButton.WheelDown && b.Pressed) dist = Mathf.Min(620, dist * 1.14f);
            if (b.ButtonIndex == MouseButton.Middle) turning = b.Pressed;
            if (b.ButtonIndex == MouseButton.Right) dragging = b.Pressed;
        }
        if (e is InputEventMouseMotion mm)
        {
            if (turning) { yaw -= mm.Relative.X * 0.006f; pitch = Mathf.Clamp(pitch + mm.Relative.Y * 0.005f, 0.03f, 1.54f); }
            else if (dragging) Pan(-mm.Relative * dist * 0.0012f);
        }
    }

    /// <summary>Where the mouse points on the ground.</summary>
    public Vector2 Ground(Vector2 mouse)
    {
        var from = Cam.ProjectRayOrigin(mouse); var dir = Cam.ProjectRayNormal(mouse);
        if (dir.Y > -0.001f) return new(-9999, -9999);
        var p = from + dir * (-from.Y / dir.Y);
        return new(p.X, p.Z);
    }
}
