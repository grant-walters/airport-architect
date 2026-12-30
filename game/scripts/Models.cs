using System.Collections.Generic;
using AirportSim;
using Godot;

namespace AirportGame;

/// <summary>Shapes for everything except people and planes. "ff00ff" means: paint in the owner's colour.</summary>
public static class Models
{
    const string Paint = "ff00ff";
    public static readonly BoxModel FuelTruck = new BoxModel()
        .Box(0, 1.45f, -2.6f, 2.3f, 1.9f, 1.7f, "e9e6dc").Box(0, 1.8f, -3.3f, 2.1f, 0.8f, 0.4f, "20303c")
        .Box(0, 1.7f, 0.9f, 2.3f, 1.7f, 4.9f, "e3b23c").Box(0, 1.7f, 0.9f, 2.34f, 0.35f, 4.94f, "b3422e").Box(0, 0.6f, 0, 2.0f, 0.5f, 6.6f, "2a2d31")
        .Box(-1, 0.45f, -2.4f, 0.35f, 0.9f, 0.9f, "15171a").Box(1, 0.45f, -2.4f, 0.35f, 0.9f, 0.9f, "15171a").Box(-1, 0.45f, 2.2f, 0.35f, 0.9f, 0.9f, "15171a").Box(1, 0.45f, 2.2f, 0.35f, 0.9f, 0.9f, "15171a");
    public static readonly BoxModel BagCart = new BoxModel()
        .Box(0, 0.7f, -2.4f, 1.4f, 0.8f, 1.9f, "d8dde2").Box(0, 1.6f, -2.1f, 1.3f, 0.1f, 1.3f, "2f6690").Box(0, 1.2f, -1.6f, 1.2f, 0.8f, 0.1f, "2a2d31")
        .Box(0, 0.45f, 0.4f, 1.5f, 0.15f, 2.6f, "4a4f55").Box(0, 1.75f, 0.4f, 1.6f, 0.08f, 2.7f, "2f6690").Box(-0.75f, 1.1f, 1.7f, 0.08f, 1.3f, 0.08f, "2a2d31").Box(0.75f, 1.1f, 1.7f, 0.08f, 1.3f, 0.08f, "2a2d31")
        .Box(-0.75f, 1.1f, -0.9f, 0.08f, 1.3f, 0.08f, "2a2d31").Box(0.75f, 1.1f, -0.9f, 0.08f, 1.3f, 0.08f, "2a2d31").Box(0, 0.25f, -0.8f, 1.5f, 0.35f, 5f, "15171a");
    public static readonly BoxModel Tug = new BoxModel()
        .Box(0, 0.75f, 0, 2.6f, 0.9f, 4.6f, "e3b23c").Box(0, 1.6f, 0.9f, 2.0f, 0.9f, 1.4f, "20303c").Box(0, 2.1f, 0.9f, 2.1f, 0.12f, 1.6f, "e3b23c").Box(0, 0.3f, 0, 2.7f, 0.4f, 3.8f, "15171a");
    public static readonly BoxModel Car = new BoxModel()
        .Box(0, 0.65f, 0, 1.8f, 0.65f, 4.3f, Paint).Box(0, 1.2f, 0.25f, 1.6f, 0.55f, 2.3f, "1c2830").Box(0, 1.5f, 0.3f, 1.5f, 0.06f, 1.9f, Paint)
        .Box(0, 0.3f, -1.35f, 1.86f, 0.55f, 0.65f, "15171a").Box(0, 0.3f, 1.35f, 1.86f, 0.55f, 0.65f, "15171a")
        .Box(-0.65f, 0.72f, -2.16f, 0.35f, 0.16f, 0.05f, "fff3cf", true).Box(0.65f, 0.72f, -2.16f, 0.35f, 0.16f, 0.05f, "fff3cf", true)
        .Box(-0.65f, 0.78f, 2.16f, 0.35f, 0.14f, 0.05f, "d0301c", true).Box(0.65f, 0.78f, 2.16f, 0.35f, 0.14f, 0.05f, "d0301c", true);
    public static readonly BoxModel FireTruck = new BoxModel()
        .Box(0, 1.75f, -3.2f, 2.6f, 2.2f, 2.0f, "c9d63a").Box(0, 2.2f, -4.1f, 2.4f, 1.1f, 0.35f, "1c2830").Box(0, 1.8f, 1.0f, 2.6f, 2.0f, 6.2f, "c9d63a").Box(0, 1.5f, 1.0f, 2.66f, 0.35f, 6.26f, "f4f1e6")
        .Box(0, 3.0f, 0.4f, 0.5f, 0.5f, 1.6f, "7d868c").Box(0, 3.15f, -1.2f, 0.25f, 0.25f, 2.4f, "7d868c").Box(0, 2.95f, -3.1f, 1.8f, 0.2f, 0.4f, "b3261e").Box(0, 0.75f, 0, 2.3f, 0.5f, 8.4f, "2a2d31")
        .Box(-1.15f, 0.6f, -2.8f, 0.45f, 1.2f, 1.2f, "15171a").Box(1.15f, 0.6f, -2.8f, 0.45f, 1.2f, 1.2f, "15171a").Box(-1.15f, 0.6f, 1.6f, 0.45f, 1.2f, 1.2f, "15171a").Box(1.15f, 0.6f, 1.6f, 0.45f, 1.2f, 1.2f, "15171a")
        .Box(-1.15f, 0.6f, 3.0f, 0.45f, 1.2f, 1.2f, "15171a").Box(1.15f, 0.6f, 3.0f, 0.45f, 1.2f, 1.2f, "15171a");
    /// <summary>Three open bays facing north, a crew room and a hose tower.</summary>
    public static readonly BoxModel FireStation = new BoxModel()
        .Box(0, 2.6f, 5.6f, 17, 5.2f, 0.5f, "a8412f").Box(-8.2f, 2.6f, 0.5f, 0.6f, 5.2f, 10.6f, "a8412f").Box(8.2f, 2.6f, 0.5f, 0.6f, 5.2f, 10.6f, "a8412f")
        .Box(-2.6f, 2.6f, -4.6f, 0.6f, 5.2f, 0.6f, "e8e3d6").Box(2.6f, 2.6f, -4.6f, 0.6f, 5.2f, 0.6f, "e8e3d6").Box(0, 4.7f, -4.6f, 17, 1.0f, 0.6f, "e8e3d6").Box(0, 5.3f, 0.5f, 17.4f, 0.3f, 11.2f, "5a6167")
        .Box(0, 4.7f, -4.95f, 6, 0.5f, 0.05f, "ff6b4a", true).Box(-5.2f, 4.1f, 0, 0.3f, 0.1f, 6, "fff1d0", true).Box(0, 4.1f, 0, 0.3f, 0.1f, 6, "fff1d0", true).Box(5.2f, 4.1f, 0, 0.3f, 0.1f, 6, "fff1d0", true)
        .Box(11.4f, 1.8f, 1.5f, 6, 3.6f, 8, "a8412f").Box(11.4f, 3.7f, 1.5f, 6.4f, 0.25f, 8.4f, "5a6167").Box(11.4f, 1.9f, -2.55f, 3.6f, 1.2f, 0.05f, "ffe3a8", true).Box(10, 5, 4, 2.8f, 10, 2.8f, "e8e3d6").Box(10, 10.1f, 4, 3.2f, 0.3f, 3.2f, "5a6167");
    public static readonly BoxModel Stairs = MakeStairs();
    static BoxModel MakeStairs()
    {
        var m = new BoxModel();
        for (int i = 0; i < 9; i++) m.Box(0, 0.3f + i * 0.33f, 3.6f - i * 0.42f, 1.5f, 0.12f, 0.45f, "aab2b8");
        m.Box(0, 3.2f, -0.6f, 1.6f, 0.12f, 1.3f, "aab2b8");
        for (int s = -1; s <= 1; s += 2) for (int i = 0; i < 5; i++) m.Box(s * 0.8f, 1.2f + i * 0.7f, 3.4f - i * 0.9f, 0.07f, 1.2f, 0.95f, "dfe4e7");
        return m;
    }

    /// <summary>Models in each object's own space: X and Z from its north-west corner, public side toward +Z.</summary>
    public static BoxModel For(Kind k)
    {
        var m = new BoxModel();
        switch (k)
        {
            case Kind.CheckIn:
                m.Box(1, 0.55f, 1.55f, 1.7f, 1.1f, 0.6f, "f0ede4").Box(1, 1.12f, 1.55f, 1.8f, 0.06f, 0.75f, "34495a").Box(1.55f, 1.35f, 1.4f, 0.4f, 0.35f, 0.05f, "15202a")
                 .Box(0.3f, 0.2f, 0.9f, 0.6f, 0.4f, 1.8f, "3a4046").Box(1, 2.6f, 1.1f, 1.7f, 0.5f, 0.12f, "17324a").Box(1, 2.6f, 1.17f, 1.5f, 0.32f, 0.02f, "ffd36b", true).Box(1, 1.3f, 1.05f, 0.06f, 2.4f, 0.06f, "8a949c");
                break;
            case Kind.Security:
                m.Box(0.35f, 0.4f, 2.5f, 0.65f, 0.8f, 4.8f, "9aa5ad").Box(0.4f, 1.05f, 2.6f, 0.95f, 1.1f, 1.7f, "e8ebed").Box(0.4f, 1.05f, 2.6f, 0.97f, 0.25f, 1.72f, "2f6690")
                 .Box(1.05f, 1.15f, 2.5f, 0.16f, 2.3f, 0.7f, "dfe4e7").Box(2.0f, 1.15f, 2.5f, 0.16f, 2.3f, 0.7f, "dfe4e7").Box(1.52f, 2.35f, 2.5f, 1.12f, 0.18f, 0.7f, "dfe4e7").Box(1.52f, 2.35f, 2.86f, 0.6f, 0.1f, 0.02f, "7df0a0", true)
                 .Box(2.6f, 0.55f, 3.2f, 0.6f, 1.1f, 1.2f, "f0ede4").Box(2.6f, 1.5f, 1.2f, 0.7f, 3f, 0.12f, "c9d2d8").Box(0.4f, 2.6f, 1.2f, 1.2f, 0.8f, 0.12f, "c9d2d8");
                break;
            case Kind.ExitLane:
                m.Box(0.08f, 1.2f, 1.5f, 0.12f, 2.4f, 2.8f, "c9d2d8").Box(1.92f, 1.2f, 1.5f, 0.12f, 2.4f, 2.8f, "c9d2d8").Box(1, 2.55f, 1.5f, 2, 0.3f, 2.8f, "dfe4e7").Box(1, 2.55f, 0.08f, 1.4f, 0.2f, 0.02f, "7df0a0", true).Box(1, 2.55f, 2.92f, 1.4f, 0.2f, 0.02f, "ff6b57", true);
                break;
            case Kind.Toilet:
                m.Box(2.5f, 1.35f, 0.1f, 5, 2.7f, 0.18f, "dce5e8").Box(0.1f, 1.35f, 2, 0.18f, 2.7f, 4, "dce5e8").Box(4.9f, 1.35f, 2, 0.18f, 2.7f, 4, "dce5e8").Box(1.1f, 1.35f, 3.9f, 2.2f, 2.7f, 0.18f, "dce5e8").Box(4.4f, 1.35f, 3.9f, 1.2f, 2.7f, 0.18f, "dce5e8");
                for (int i = 0; i < 4; i++) m.Box(0.7f + i * 1.2f, 0.4f, 0.55f, 0.45f, 0.8f, 0.6f, "ffffff").Box(1.25f + i * 1.2f, 0.95f, 0.8f, 0.06f, 1.9f, 1.2f, "5f8792");
                m.Box(1.1f, 2.2f, 4.01f, 0.9f, 0.7f, 0.03f, "2f6690").Box(0.9f, 2.2f, 4.04f, 0.14f, 0.45f, 0.02f, "ffffff", true).Box(1.3f, 2.2f, 4.04f, 0.14f, 0.45f, 0.02f, "ffffff", true);
                break;
            case Kind.Food:
                m.Box(2, 0.55f, 2.6f, 3.8f, 1.1f, 0.6f, "9b4a2f").Box(2, 1.12f, 2.6f, 3.9f, 0.06f, 0.75f, "ead9b8").Box(2, 1.3f, 0.3f, 3.8f, 2.6f, 0.5f, "5a3a2c").Box(2, 2.75f, 1.6f, 4, 0.14f, 3, "c8553d").Box(2, 2.75f, 1.6f, 4.02f, 0.05f, 3.02f, "f4e4c4")
                 .Box(0.1f, 1.4f, 2.8f, 0.12f, 2.7f, 0.12f, "3a2a22").Box(3.9f, 1.4f, 2.8f, 0.12f, 2.7f, 0.12f, "3a2a22").Box(1.1f, 1.9f, 0.57f, 1.3f, 0.7f, 0.03f, "ffd9a0", true).Box(2.8f, 1.9f, 0.57f, 1.3f, 0.7f, 0.03f, "ffd9a0", true).Box(3.2f, 1.35f, 2.6f, 0.5f, 0.4f, 0.4f, "d8dde2");
                break;
            case Kind.Seats:
                for (int i = 0; i < 4; i++) m.Box(0.5f + i, 0.44f, 0.5f, 0.86f, 0.1f, 0.6f, "2d4a5e").Box(0.5f + i, 0.8f, 0.2f, 0.86f, 0.65f, 0.09f, "2d4a5e");
                m.Box(2, 0.3f, 0.45f, 3.7f, 0.08f, 0.12f, "a7b0b6").Box(0.5f, 0.15f, 0.45f, 0.08f, 0.3f, 0.6f, "a7b0b6").Box(3.5f, 0.15f, 0.45f, 0.08f, 0.3f, 0.6f, "a7b0b6");
                break;
            case Kind.Gate:
                m.Box(1.1f, 0.6f, 1.5f, 1.6f, 1.2f, 0.6f, "f0ede4").Box(1.1f, 1.22f, 1.5f, 1.7f, 0.06f, 0.75f, "17324a").Box(0.2f, 1.5f, 0.15f, 0.4f, 3, 0.3f, "c9d2d8").Box(3.55f, 1.5f, 0.15f, 0.25f, 3, 0.3f, "c9d2d8").Box(4.9f, 1.5f, 0.15f, 0.2f, 3, 0.3f, "c9d2d8")
                 .Box(2.5f, 2.75f, 0.2f, 5, 0.6f, 0.35f, "17324a").Box(1.6f, 2.75f, 0.4f, 2.4f, 0.4f, 0.03f, "ffd36b", true).Box(4.2f, 2.75f, 0.4f, 0.8f, 0.3f, 0.03f, "7df0a0", true);
                break;
            case Kind.SortRoom:
                m.Box(3, 0.45f, 2.5f, 4.4f, 0.14f, 2.6f, "3a4046").Box(3, 0.45f, 2.5f, 3, 0.18f, 1.4f, "8a949c").Box(5.4f, 0.7f, 0.8f, 0.9f, 1.4f, 0.9f, "e3b23c").Box(0.5f, 1.3f, 0.12f, 1, 2.6f, 0.2f, "8a949c").Box(5.5f, 1.3f, 4.88f, 1, 2.6f, 0.2f, "8a949c").Box(0.5f, 1.3f, 4.88f, 1, 2.6f, 0.2f, "8a949c").Box(5.5f, 1.3f, 0.12f, 1, 2.6f, 0.2f, "8a949c");
                break;
            case Kind.Claim:
                m.Box(4, 0.25f, 2.5f, 6.6f, 0.5f, 3.6f, "c3ccd2").Box(4, 0.52f, 2.5f, 6.4f, 0.06f, 3.4f, "23282d").Box(4, 0.62f, 2.5f, 4.4f, 0.3f, 1.5f, "c3ccd2").Box(4, 2.1f, 2.5f, 1.8f, 0.8f, 0.2f, "17324a").Box(4, 1.2f, 2.5f, 0.12f, 1.6f, 0.12f, "8a949c").Box(4, 2.1f, 2.61f, 1.6f, 0.6f, 0.02f, "ffd36b", true);
                break;
            case Kind.Sign:
                m.Box(0.5f, 2.7f, 0.5f, 1.9f, 0.45f, 0.12f, "17324a").Box(0.5f, 2.7f, 0.57f, 1.7f, 0.3f, 0.02f, "ffd36b", true).Box(0.5f, 2.7f, 0.43f, 1.7f, 0.3f, 0.02f, "ffd36b", true).Box(0.5f, 1.3f, 0.5f, 0.07f, 2.6f, 0.07f, "6b757d");
                break;
        }
        return m;
    }

    /// <summary>An airline's paint, from its id.</summary>
    public static Color Airline(string id) => new(AirportSim.Airline.Get(id).Color);
}
