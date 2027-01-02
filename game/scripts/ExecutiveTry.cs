using System;
using System.Linq;
using AirportSim;
using Godot;
using System.Threading.Tasks;

namespace AirportGame;

/// <summary>Clicks through the controls of the executive stage, for --play executive --tryui.</summary>
public partial class FieldScreen
{
    async Task TryJets(Func<Vector2, Vector2, Task> drag, Func<string, Task> click, Func<int, int, Vector2> tile, Action<bool, string> expect)
    {
        async Task Place(string card, int x, int y) { await click(card); await drag(tile(x, y), tile(x, y)); }
        int Of(ThingKind k) => A.Jobs.Count(j => j.Thing?.Kind == k);
        void Until(Func<bool> done, int steps = 400000) { for (int i = 0; i < steps && !done(); i++) A.Step(); }
        A.Money += 200_000; Camera.Set(new(165, 0, -40), 0, 65, 330); await Frames(3);
        await click("Taxiways"); await click("Paved taxiway"); await drag(tile(72, 15), tile(80, 15)); await click("Road"); await drag(tile(53, 25), tile(80, 25)); expect(A.Jobs.Count == 2, $"drag a taxiway and a road ({A.Jobs.Count} jobs)");
        await click("Private jets"); await Place("Jet stand", 74, 17); expect(Of(ThingKind.JetStand) == 1, "order a jet stand");
        await TryDesign(drag, click, expect);
        await Place("Fuel depot", 70, 23); expect(Of(ThingKind.FuelDepot) == 1, "order a fuel depot"); await click("Select");
        Until(() => A.Jobs.Count == 0); expect(A.Terminal is not null && A.Comfort > 0, "the builders finish, and comfort goes up"); await Frames(3);

        // Change it: a kitchen, and close the desk for a moment
        Chosen = A.Terminal!.Id; hud.Refresh(); await click("Edit terminal"); expect(Designing && !Draft!.Empty, "edit the finished terminal"); await Frames(20); await click("Piecebuild"); await drag(OnScreen(254, -39), OnScreen(258, -35)); await click("Rooms"); await click("Piecekitchen"); await drag(OnScreen(256, -37), OnScreen(256, -37)); await click("Floors"); await click("Piecetile"); await drag(OnScreen(256, -37), OnScreen(256, -37)); await click("Building"); await click("Piecedoor"); await drag(OnScreen(253.6f, -36.5f), OnScreen(253.6f, -36.5f)); await click("Furniture"); await click("Piecearmchair"); await drag(OnScreen(244, -29.5f), OnScreen(246, -29.5f)); await click("Piecestove"); await drag(OnScreen(255, -38.6f), OnScreen(255, -38.6f)); await click("Piececounter"); await drag(OnScreen(258, -38.6f), OnScreen(258, -38.6f));
        expect(Judged.Level == 2, $"with a kitchen it is comfortable ({string.Join(", ", Judged.Needs.Where(n => n.Level <= 2 && !n.Done).Select(n => $"{n.Text}: {n.Detail}"))})"); await click("Build $"); expect(A.HallJob is { Kind: JobKind.Hall }, "order the change"); await Frames(3); Chosen = A.HallJob!.Id; hud.Refresh(); await click("Edit plan"); expect(Designing && A.HallJob is null && Judged.Level == 2, "take the order back to the drawing board"); Save(); expect(Aerodrome.Load(Saves.ReadAirport(slot, false)).HallJob is not null && A.HallJob is null, "a save keeps the order that is being edited"); await click("Build $");
        Until(() => A.Jobs.Count == 0); expect(A.Comfort == 2, "the kitchen counts once it's built"); Chosen = A.Terminal.Id; var desk = A.Terminal.Hall!.Fittings.First(f => f.Kind == "desk"); hud.Refresh(); await click("Staff" + desk.Id); expect(desk.Shut && A.Comfort == 0, "close the host desk"); await click("Staff" + desk.Id); expect(!desk.Shut && A.Comfort == 2, "open it again"); await click("Guests"); await Frames(3); await click("Guests");

        Chosen = A.Ground.Things.First(t => t.Kind == ThingKind.FuelDepot).Id; int trucks = A.FuelTrucks.Count; await click("Buy fuel truck"); expect(A.FuelTrucks.Count == trucks + 1, "buy a fuel truck"); Chosen = 0;
        Camera.Set(new(120, 0, -140), 0, 60, 120); await Frames(3); await drag(tile(62, 10), tile(62, 10)); await click("Lights"); expect(A.Jobs.Exists(j => j.Kind == JobKind.Lights), "order runway lights"); await click("Close");
        double dusk = A.Dusk; Until(() => A.Jobs.Count == 0); expect(A.Dusk > dusk, "lights make the day longer");

        // The front desk says what it books, and a click on that opens the schedule there.
        A.AutoVisitors = A.AutoLocals = true; Trip? told = null; var tell = A.DeskBooked!; A.DeskBooked = t => { told = t; tell(t); }; Until(() => told is not null); await Frames(12); expect(hud.DeskSays.StartsWith("Front desk booked"), $"the front desk says what it books ({hud.DeskSays})"); await drag(hud.DeskAt, hud.DeskAt); expect(hud.Picked == told, "a click on it shows the flight"); A.DeskBooked = tell; await click("Close");

        // Let a jet meet a taken runway, once for each answer.
        A.AutoVisitors = A.AutoLocals = true; var player = new ExecutivePlayer(A) { OnlyDesk = true };
        foreach (bool first in new[] { true, false })
        {
            for (int i = 0; i < 1_200_000 && !A.Impatient.Any(); i++) { A.Step(); if (!A.Impatient.Any()) player.Think(); }
            var t = A.Impatient.FirstOrDefault(); if (t is null) { expect(false, "a jet wants to leave while the runway is taken"); break; }
            double was = t.Next!.At; await Frames(30); await click(first ? "Let go first" : "Wait"); expect(!A.Impatient.Contains(t) && (first ? t.Next!.At < was : t.Next!.At == was), first ? "let a jet go first" : "let a jet wait");
        }
        Save(); var again = Aerodrome.Load(Saves.ReadAirport(slot, false)); expect(again.Save() == A.Save(), "save and load");
    }

    /// <summary>Draws a small terminal from nothing, in the way a player would.</summary>
    async Task TryDesign(Func<Vector2, Vector2, Task> drag, Func<string, Task> click, Action<bool, string> expect)
    {
        Vector2 At(float x, float z) => OnScreen(x, z); async Task Tap(float x, float z) => await drag(At(x, z), At(x, z)); async Task Key_(Key k, bool ctrl = false) { Input.ParseInputEvent(new InputEventKey { Keycode = k, CtrlPressed = ctrl, Pressed = true }); await Frames(3); }
        float had = A.Money; await click("Private terminal"); expect(Designing && Piece == "build", "open the terminal designer"); Camera.Set(new(248, 0, -32), 0, 65, 60); await Frames(3);
        A.Money = 1000; await drag(At(241, -39), At(253, -29)); expect(Draft!.Empty, "a building that costs too much is refused"); A.Money = had; await drag(At(241, -39), At(253, -29)); expect(Draft!.Area == 143 && Draft.Rooms.Count == 1, $"drag out a building ({Draft.Area} m²)");
        await Key_(Key.Z, true); expect(Draft!.Empty, "undo it"); await Key_(Key.Y, true); expect(Draft!.Area == 143, "and redo it");
        float cost = Hall.Change(null, Draft).cost; await click("Piecewall"); await drag(At(247, -40), At(247.2f, -27.8f)); expect(Draft!.Rooms.Count == 2 && Hall.Change(null, Draft).cost == cost, "a wall divides it, for free"); await click("Piececlear"); await Tap(247, -35); expect(Draft!.Rooms.Count == 1, "click the wall away"); await click("Piecebox"); await drag(At(250.5f, -38.5f), At(252.5f, -36.5f)); expect(Draft!.Rooms.Count == 2, "a box of walls makes a room"); await click("DesignErase"); await Tap(251, -36); expect(Draft!.Wall(Hall.SquareOf(new(251, -35.9f)).x, Hall.SquareOf(new(251, -35.9f)).y, 0) is false, "erase takes walls away too"); await click("UndoDesign"); await click("UndoDesign");
        await click("Rooms"); await click("Piecelounge"); await Tap(246, -34); expect(Draft!.Rooms[0].Kind == "lounge" && Hall.Change(null, Draft).cost == cost, "name it, for free"); await click("Floors"); await click("Piecetile"); await Tap(246, -34); await click("Piecewood"); await drag(At(241.5f, -38.5f), At(243.5f, -37.5f)); expect(Hall.Change(null, Draft!).cost == cost + 137 * 10 + 6 * 60, "lay tiles in all of it, and wood in a corner"); await click("Building");
        await click("Piecedoor"); await Tap(248, -40.2f); await Tap(247, -28.4f); expect(Draft.Fittings.Count == 2 && Judged.Needs[0].Done && Judged.Needs[1].Done, "doors snap to the walls, one to the road and one to the planes");
        await click("Furniture"); await click("Piecearmchair"); await drag(At(241.5f, -38.6f), At(246, -38.6f)); int seats = Judged.Seats; A.Money = Hall.Change(null, Draft).cost + 2.5f * HallPlan.Fitting("plant").Cost; int pieces = Draft.Fittings.Count; await click("Pieceplant"); await drag(At(243, -33.5f), At(250, -33.5f)); expect(Draft.Fittings.Count == pieces + 2, "a row stops where the money ends"); await click("UndoDesign"); A.Money = had; expect(seats >= 5 && Draft.Fittings.Where(f => f.Kind == "armchair").All(f => f.Rot == 2), $"drag a row of armchairs along a wall, and they turn their backs to it ({seats})");
        await click("Piecesofa"); await drag(At(241.5f, -36), At(241.5f, -31)); await click("Piecedesk"); await Tap(250, -29); await click("Piecedrinks"); await Tap(252.6f, -32); await click("Piecetoilet"); await Tap(252, -38);
        expect(Judged.Level == 1 && Judged.Usable, $"with a desk, coffee and toilets it is a basic terminal ({string.Join(", ", Judged.Needs.Where(n => n.Level == 1 && !n.Done).Select(n => $"{n.Text}: {n.Detail}"))}{Judged.Closed})");
        await click("DesignMove"); var sofa = Draft.Fittings.Last(f => f.Kind == "sofa"); var was = (sofa.X, sofa.Y); var c = sofa.Center; await drag(At(c.X, c.Y), At(247, -33)); expect(Draft!.Fittings.Find(f => f.Id == sofa.Id) is { } moved && (moved.X, moved.Y) != was, "drag a sofa elsewhere");
        await click("DesignErase"); int before = Draft.Fittings.Count; await Tap(247, -33); expect(Draft!.Fittings.Count == before - 1, "erase it"); await drag(At(243, -34), At(260, -20)); expect(Draft.Area < 143, "erase a corner"); await click("UndoDesign"); expect(Draft!.Area == 143, "and undo that");
        Point(At(245, -20)); await Frames(3); await Key_(Key.Escape); await Key_(Key.Escape); expect(!Designing, "Escape leaves"); Save(); expect(Aerodrome.Load(Saves.ReadAirport(slot, false)).Sketch?.Area == 143, "and the plan is in the save"); await click("Private jets"); await click("Private terminal"); expect(Draft?.Area == 143, "and the plan is still there"); await click("Build $"); expect(!Designing && A.HallJob is { Kind: JobKind.Build }, "order it"); Camera.Set(new(165, 0, -40), 0, 65, 330); await click("Private jets"); await Frames(3);
    }
}
