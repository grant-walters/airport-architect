using System;
using System.Collections.Generic;
using Godot;

namespace AirportGame;

/// <summary>Buildings and trucks of the small airfield, made in code from flat faces. Each is one mesh with colored corners. Fronts face -Z.</summary>
public static class FieldModels
{
    sealed class Maker
    {
        readonly SurfaceTool st = new(); public Maker() => st.Begin(Mesh.PrimitiveType.Triangles);
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {   // corners clockwise as seen from outside
            var n = (c - a).Cross(b - a).Normalized(); if (n == Vector3.Zero) n = (d - a).Cross(c - a).Normalized();
            foreach (var p in new[] { a, b, c, a, c, d }) { st.SetNormal(n); st.SetColor(col); st.AddVertex(p); }
        }
        public void Box(float x, float y, float z, float w, float h, float d, string color)
        {
            var c = new Color(color); float x0 = x - w / 2, x1 = x + w / 2, y0 = y - h / 2, y1 = y + h / 2, z0 = z - d / 2, z1 = z + d / 2;
            Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), c); Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y0, z0), new(x0, y0, z0), c);
            Quad(new(x0, y0, z1), new(x0, y1, z1), new(x1, y1, z1), new(x1, y0, z1), c); Quad(new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), new(x0, y0, z0), c);
            Quad(new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), new(x1, y0, z0), c); Quad(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), c);
        }
        public void Wheel(float x, float y, float z, float r, float w)
        {
            var c = new Color("17191b"); var hub = new Color("8d949a");
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.Tau, b = (i + 1) / 12f * Mathf.Tau; Vector3 P(float t, float s, float k) => new(x + s * w / 2, y + MathF.Cos(t) * r * k, z + MathF.Sin(t) * r * k);
                Quad(P(a, -1, 1), P(b, -1, 1), P(b, 1, 1), P(a, 1, 1), c);
                foreach (float s in new[] { -1f, 1f }) { if (s > 0) { Quad(P(a, s, 1), P(b, s, 1), P(b, s, 0.5f), P(a, s, 0.5f), c); Quad(P(a, s, 0.5f), P(b, s, 0.5f), new(x + s * w / 2, y, z), new(x + s * w / 2, y, z), hub); } else { Quad(P(b, s, 1), P(a, s, 1), P(a, s, 0.5f), P(b, s, 0.5f), c); Quad(P(b, s, 0.5f), P(a, s, 0.5f), new(x + s * w / 2, y, z), new(x + s * w / 2, y, z), hub); } }
            }
        }
        public ArrayMesh Done()
        {
            var m = st.Commit(); m.SurfaceSetMaterial(0, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.7f, CullMode = BaseMaterial3D.CullModeEnum.Disabled }); return m;
        }
    }

    static readonly Dictionary<string, ArrayMesh> made = [];
    public static ArrayMesh Get(string name) => made.TryGetValue(name, out var m) ? m : made[name] = name switch
    {
        "hangar" => Hangar(new("9aa6a4"), new("8a3b2e")), "hangar2" => Hangar(new("8fa08a"), new("3f5d6b")), "hangar3" => Hangar(new("b3a58c"), new("5b6d3f")),
        "shed" => Shed(), "pump" => Pump(), "truck" => Truck(), "bench" => Bench(), "sock" => Windsock(), "cone" => Marker(), "tie" => Ties(), _ => throw new ArgumentException(name),
    };

    /// <summary>A half-round corrugated hangar, open at the front.</summary>
    static ArrayMesh Hangar(Color skin, Color trim)
    {
        var m = new Maker(); const float R = 8.6f, Rise = 5.6f, Wall = 0.9f, Front = -8.6f, Back = 8.6f; const int Bends = 28, Ribs = 23;
        Vector3 P(int i, float z, float k) { float a = MathF.PI * i / Bends; return new(-MathF.Cos(a) * R * k, Wall + MathF.Sin(a) * Rise * k, z); }
        for (int r = 0; r < Ribs; r++)
        {
            float z0 = Mathf.Lerp(Front, Back, r / (float)Ribs), z1 = Mathf.Lerp(Front, Back, (r + 1f) / Ribs); float k = r % 2 == 0 ? 1 : 0.985f;
            for (int i = 0; i < Bends; i++)
            {
                var c = skin * (r % 2 == 0 ? 1f : 0.9f); if (r % 7 == 3 && i is > 10 and < 13) c = new("dfe8e6"); if ((i * 7 + r * 13) % 41 == 0) c = c.Lerp(new("8a5a3c"), 0.35f); c.A = 1;
                m.Quad(P(i, z1, k), P(i, z0, k), P(i + 1, z0, k), P(i + 1, z1, k), c);
            }
            foreach (float s in new[] { -1f, 1f }) m.Box(s * R * 0.995f, Wall / 2, (z0 + z1) / 2, 0.25f, Wall, z1 - z0, "8d8f8b");
        }
        for (int i = 0; i < Bends; i++)
        {
            m.Quad(P(i, Front - 0.05f, 1.03f), P(i, Front - 0.05f, 0.93f), P(i + 1, Front - 0.05f, 0.93f), P(i + 1, Front - 0.05f, 1.03f), trim);
            Vector3 a = P(i, Back, 0.99f), b = P(i + 1, Back, 0.99f); m.Quad(new(a.X, 0, Back), a, b, new(b.X, 0, Back), skin * new Color(0.86f, 0.86f, 0.86f));
        }
        m.Box(0, 0.03f, 0, 17, 0.06f, 17, "97948b"); m.Box(-6.4f, 0.5f, 7.6f, 2.6f, 1, 0.8f, "7a5a3a"); m.Box(-6.6f, 1.2f, 7.7f, 1, 0.5f, 0.5f, "b3422e"); m.Box(6.6f, 0.6f, 7.4f, 1.1f, 1.2f, 0.9f, "2f5f78"); m.Box(5.2f, 0.45f, 7.6f, 0.7f, 0.9f, 0.7f, "3c4a3a");
        return m.Done();
    }

    /// <summary>A wooden office shed with a porch.</summary>
    static ArrayMesh Shed()
    {
        var m = new Maker(); Color roof = new("6b3a30"), wood = new("d8cdb4");
        m.Box(0, 0.15f, 0, 12, 0.3f, 7.6f, "8f8a7f"); m.Box(0, 1.7f, 0.8f, 11, 2.8f, 5.2f, "d8cdb4"); for (int i = 0; i < 8; i++) m.Box(0, 0.5f + i * 0.35f, 0.8f, 11.06f, 0.05f, 5.26f, "bfb398");
        foreach (float x in new[] { -5.2f, -1.8f, 1.8f, 5.2f }) m.Box(x, 1.6f, -3.3f, 0.16f, 2.7f, 0.16f, "f0ebdd"); m.Box(0, 0.95f, -3.3f, 0.1f, 0.1f, 0.1f, "f0ebdd");
        foreach (float x in new[] { -3.5f, 3.5f }) m.Box(x, 0.95f, -3.3f, 3.4f, 0.1f, 0.1f, "f0ebdd");
        m.Quad(new(-6.2f, 2.8f, -3.9f), new(-6.2f, 4.6f, 0.8f), new(6.2f, 4.6f, 0.8f), new(6.2f, 2.8f, -3.9f), roof); m.Quad(new(6.2f, 2.9f, 3.8f), new(6.2f, 4.6f, 0.8f), new(-6.2f, 4.6f, 0.8f), new(-6.2f, 2.9f, 3.8f), roof);
        foreach (float s in new[] { -1f, 1f }) { var a = new Vector3(s * 5.5f, 3.1f, -1.8f); var b = new Vector3(s * 5.5f, 4.5f, 0.8f); var c = new Vector3(s * 5.5f, 3.1f, 3.4f); m.Quad(a, b, c, c, wood); }
        m.Box(0, 1.35f, -1.85f, 1.1f, 2.1f, 0.08f, "35586a"); foreach (float x in new[] { -3.4f, 3.4f }) { m.Box(x, 1.8f, -1.85f, 1.9f, 1.2f, 0.06f, "26343d"); m.Box(x, 1.15f, -1.95f, 2.1f, 0.12f, 0.2f, "f0ebdd"); m.Box(x, 1.8f, -1.9f, 0.08f, 1.2f, 0.06f, "f0ebdd"); }
        m.Box(3.9f, 0.55f, -2.9f, 1.6f, 0.1f, 0.5f, "8a5f3c"); m.Box(-3, 4.6f, 2, 0.6f, 1.6f, 0.6f, "8c4a3a"); m.Box(5.2f, 5.6f, 2.6f, 0.07f, 3.4f, 0.07f, "9aa1a6"); m.Box(5.2f, 7, 2.6f, 1.2f, 0.05f, 0.05f, "9aa1a6");
        return m.Done();
    }

    static ArrayMesh Pump()
    {
        var m = new Maker();
        m.Box(6.6f, 0.12f, 3.5f, 3.4f, 0.24f, 7, "a7a398"); m.Box(6.2f, 1, 0.8f, 0.9f, 1.7f, 0.7f, "c9402e"); m.Box(6.2f, 1.95f, 0.8f, 1, 0.25f, 0.8f, "f1ede2"); m.Box(5.72f, 1.35f, 0.8f, 0.05f, 0.5f, 0.45f, "f1ede2"); m.Box(5.65f, 0.7f, 1.05f, 0.12f, 0.9f, 0.12f, "17191b");
        // tank on its side
        for (int i = 0; i < 14; i++) { float a = i / 14f * Mathf.Tau, b = (i + 1) / 14f * Mathf.Tau; Vector3 P(float t, float z) => new(6.7f + MathF.Sin(t) * 1.25f, 1.75f + MathF.Cos(t) * 1.25f, z); m.Quad(P(a, 6.8f), P(a, 2.2f), P(b, 2.2f), P(b, 6.8f), new("eceae2")); m.Quad(P(a, 2.2f), new(6.7f, 1.75f, 2.2f), new(6.7f, 1.75f, 2.2f), P(b, 2.2f), new("d6d3c8")); m.Quad(P(b, 6.8f), new(6.7f, 1.75f, 6.8f), new(6.7f, 1.75f, 6.8f), P(a, 6.8f), new("d6d3c8")); }
        m.Box(6.7f, 1.75f, 4.5f, 2.56f, 0.4f, 1.6f, "c9402e"); foreach (float z in new[] { 3f, 6f }) m.Box(6.7f, 0.4f, z, 1.8f, 0.7f, 0.3f, "6d747a");
        foreach (float z in new[] { -0.3f, 7.3f }) m.Box(4.9f, 0.5f, z, 0.22f, 1, 0.22f, "e3b23c");
        return m.Done();
    }

    /// <summary>A builder's pickup with a rack of planks.</summary>
    static ArrayMesh Truck()
    {
        var m = new Maker();
        m.Box(0, 0.75f, 0, 2, 0.45f, 5.6f, "e08a26"); m.Box(0, 1.1f, -2.05f, 1.95f, 0.45f, 1.5f, "e08a26"); m.Box(0, 1.5f, -0.6f, 1.85f, 0.9f, 1.7f, "e08a26"); m.Box(0, 1.6f, -0.6f, 1.9f, 0.5f, 1.35f, "1d2a33"); m.Box(0, 1.6f, -1.2f, 1.6f, 0.52f, 0.6f, "1d2a33"); m.Box(0, 1.99f, -0.6f, 1.8f, 0.08f, 1.6f, "f4efe2");
        foreach (float s in new[] { -1f, 1f }) { m.Box(s * 0.95f, 1.15f, 1.6f, 0.1f, 0.5f, 2.4f, "e08a26"); m.Box(s * 0.65f, 0.95f, -2.82f, 0.4f, 0.22f, 0.06f, "fff3cf"); m.Box(s * 0.75f, 0.95f, 2.82f, 0.3f, 0.2f, 0.06f, "c02a1c"); m.Box(s * 0.9f, 1.9f, 0.5f, 0.07f, 1.1f, 0.07f, "4a4f55"); m.Box(s * 0.9f, 1.9f, 2.6f, 0.07f, 1.1f, 0.07f, "4a4f55"); foreach (float z in new[] { -1.75f, 1.75f }) m.Wheel(s * 0.95f, 0.42f, z, 0.42f, 0.28f); }
        m.Box(0, 1.15f, 2.78f, 1.9f, 0.5f, 0.08f, "e08a26"); m.Box(-0.25f, 2.5f, 1.2f, 0.7f, 0.12f, 4.4f, "c79a5b"); m.Box(0.45f, 2.5f, 1.3f, 0.35f, 0.16f, 4, "b5863f"); m.Box(0, 1.15f, 1.3f, 1.5f, 0.4f, 1.2f, "5d6a72"); m.Box(0, 2.12f, -0.5f, 0.9f, 0.14f, 0.24f, "ffb02e");
        return m.Done();
    }

    static ArrayMesh Bench()
    {
        var m = new Maker(); m.Box(0, 0.75f, 0, 1.9f, 0.08f, 0.8f, "a9763f"); foreach (float z in new[] { -0.75f, 0.75f }) m.Box(0, 0.45f, z, 1.9f, 0.07f, 0.3f, "a9763f"); foreach (float x in new[] { -0.7f, 0.7f }) { m.Box(x, 0.38f, 0, 0.1f, 0.72f, 0.12f, "7a5530"); m.Box(x, 0.4f, 0, 0.1f, 0.08f, 1.6f, "7a5530"); }
        m.Box(0, 1.6f, 0, 0.06f, 1.8f, 0.06f, "dfe2e0"); for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.Tau, b = (i + 1) / 8f * Mathf.Tau; m.Quad(new(MathF.Cos(a) * 1.5f, 2.2f, MathF.Sin(a) * 1.5f), new(0, 2.8f, 0), new(0, 2.8f, 0), new(MathF.Cos(b) * 1.5f, 2.2f, MathF.Sin(b) * 1.5f), i % 2 == 0 ? new("d9553d") : new("f3ecdc")); }
        return m.Done();
    }

    static ArrayMesh Windsock()
    {
        var m = new Maker(); m.Box(0, 3, 0, 0.12f, 6, 0.12f, "e8e8e4"); for (int i = 0; i < 5; i++) { float r0 = 0.5f - i * 0.06f, r1 = r0 - 0.06f, x0 = 0.1f + i * 0.7f, x1 = x0 + 0.7f, y = 5.7f - i * i * 0.05f; for (int k = 0; k < 8; k++) { float a = k / 8f * Mathf.Tau, b = (k + 1) / 8f * Mathf.Tau; m.Quad(new(x0, y + MathF.Cos(a) * r0, MathF.Sin(a) * r0), new(x1, y - 0.05f + MathF.Cos(a) * r1, MathF.Sin(a) * r1), new(x1, y - 0.05f + MathF.Cos(b) * r1, MathF.Sin(b) * r1), new(x0, y + MathF.Cos(b) * r0, MathF.Sin(b) * r0), i % 2 == 0 ? new("ff6a1f") : new("f7f3ea")); } }
        return m.Done();
    }
    /// <summary>White boards that show pilots the sides of a dirt runway.</summary>
    static ArrayMesh Marker() { var m = new Maker(); m.Quad(new(-1.1f, 0.05f, -0.5f), new(-1.1f, 0.5f, 0), new(1.1f, 0.5f, 0), new(1.1f, 0.05f, -0.5f), new("f2efe6")); m.Quad(new(1.1f, 0.05f, 0.5f), new(1.1f, 0.5f, 0), new(-1.1f, 0.5f, 0), new(-1.1f, 0.05f, 0.5f), new("e4e0d4")); return m.Done(); }
    /// <summary>Tires and rope that hold a parked plane.</summary>
    static ArrayMesh Ties() { var m = new Maker(); foreach (float x in new[] { -4.2f, 4.2f }) { m.Wheel(x, 0.12f, 0.5f, 0.42f, 0.24f); m.Box(x, 0.12f, 0.5f, 0.2f, 0.26f, 0.2f, "e3b23c"); } m.Box(0, 0.12f, 6, 0.4f, 0.24f, 0.4f, "e3b23c"); return m.Done(); }
}
