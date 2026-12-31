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
        await Place("Private terminal", 76, 23); expect(Of(ThingKind.Terminal) == 1 && A.WillReach(A.Jobs.First(j => j.Thing?.Kind == ThingKind.Terminal).Thing!), "order a terminal, which reaches the road");
        await Place("Fuel depot", 70, 23); expect(Of(ThingKind.FuelDepot) == 1, "order a fuel depot"); await click("Select");
        Until(() => A.Jobs.Count == 0); expect(A.Terminal is not null && A.Comfort > 0, "the builders finish, and comfort goes up"); await Frames(3);

        await click("Guests"); var room = ComfortPlan.Now.Rooms.First(r => r.Cost > 0 && r.Wage > 0 && A.CantAddRoom(r) is null); await click("Room" + room.Id); expect(A.Jobs.Exists(j => j.Kind == JobKind.Room && j.Room == room.Id), $"order a room: {room.Name}");
        Until(() => A.Jobs.Count == 0); hud.Refresh(); await click("Room" + room.Id); expect(!A.Terminal!.Open(room.Id), "close it"); await click("Room" + room.Id); expect(A.Terminal!.Open(room.Id), "open it again"); await click("Close");

        Chosen = A.Ground.Things.First(t => t.Kind == ThingKind.FuelDepot).Id; int trucks = A.FuelTrucks.Count; await click("Buy a fuel truck"); expect(A.FuelTrucks.Count == trucks + 1, "buy a fuel truck"); Chosen = 0;
        Camera.Set(new(120, 0, -140), 0, 60, 120); await Frames(3); await drag(tile(62, 10), tile(62, 10)); await click("Lights"); expect(A.Jobs.Exists(j => j.Kind == JobKind.Lights), "order runway lights"); await click("Close");
        double dusk = A.Dusk; Until(() => A.Jobs.Count == 0); expect(A.Dusk > dusk, "lights make the day longer");

        // Let a jet meet a taken runway, once for each answer.
        A.AutoVisitors = A.AutoLocals = true; var player = new ExecutivePlayer(A) { OnlyDesk = true };
        foreach (bool first in new[] { true, false })
        {
            for (int i = 0; i < 1_200_000 && !A.Impatient.Any(); i++) { A.Step(); if (!A.Impatient.Any()) player.Think(); }
            var t = A.Impatient.FirstOrDefault(); if (t is null) { expect(false, "a jet wants to leave while the runway is taken"); break; }
            double was = t.Next!.At; await Frames(30); await click(first ? "Let them go first" : "Let them wait"); expect(!A.Impatient.Contains(t) && (first ? t.Next!.At < was : t.Next!.At == was), first ? "let a jet go first" : "let a jet wait");
        }
        Save(); var again = Aerodrome.Load(Saves.ReadAirport(slot, false)); expect(again.Save() == A.Save(), "save and load");
    }
}
