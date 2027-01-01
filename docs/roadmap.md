# Roadmap

Each step should end with a version that is playable and worth keeping. If the prototype isn't fun, the design changes before anything else is built.

| Step | What it adds | Status |
| --- | --- | --- |
| Prototype | One runway, four stands, a terminal you draw, one busy morning | Built |
| 1. Small airport | Private airfield and regional stages, money, grants, airline offers, fire station, basic sandbox | Built and playtested once. Being reworked after it |
| 1b. Recreational airfield | A smaller, livelier start: a dirt strip, landing requests through the day, hangars and tie-downs, runways drawn in tiles, builders who take time | Played once. Scheduling and taxiing rebuilt from what the playtest showed |
| 1c. Executive airport | Private planes, a lounge, runway lights, closing part of a runway. Then the airline stages are moved onto the same foundation | First draft built, not played yet |
| Trial: time ranges | Visitors name a range instead of a time, and booked visits can slide. Separate from the normal game. See `range-trial.md` | Built, not played yet |
| 2. Busy airport | Multiple floors, piers and bridges, basement belts, tag sorting, vehicle depots, weather for the airline stages, basic threats | |
| 3. International | Passport control, second runway, serious attacks, flight map | |
| 4. Hub | Connections, trains, automated baggage, full campaign | |
| 5. Polish | Decoration tools, better models and sound, city challenges | |

## What step 1 left for later

- The airline stages still use a fixed runway, instant building and the older day-by-day simulation.
- Choosing where car parks go. They fill one area, a row at a time.
- The number balance has been checked only with an automatic player, not with people.

## Known limits of the recreational airfield

- The money has been checked mostly with an automatic player, which needs 6 to 9 days for the stage. The aim is that a person who saves for it paves the first runway after about two hours of play. Prices were raised and paving made cheaper after the first long playtest, and nobody has played with the new ones yet.
- The longest quiet stretch between daytime requests is still up to about three game hours, a minute and a half at 10×.
- Planes always land and take off in the same direction, whatever the wind. Weather has been checked with an automatic player and nobody has played with it yet.
- The sounds are made by code and balanced by measuring. The weather and jet sounds haven't been judged by ear yet.
- The five music tracks have been listened to and approved. How loud they are against other sounds in the game, and how long the quiet between plays lasts, are still guesses.
- Runways can't cross, and nor can roads and taxiways.
- Closing only part of a runway, and using a taxiway as a temporary one, wait for the next stage.

## Known limits of the executive draft

- Nobody has played it. An automatic player needs 10 to 12 days for it.
- Comfort levels, short notice, prices, what guests spend and star rules are first guesses.
- At average goodwill, each comfort step with the stands and runway it needs pays for itself in 6 to 8 days. `SimRunner executive payback` measures it.
- An automatic player that answers requests carelessly finishes about as fast as a careful one, so good answers may matter too little.
- Players draw their own terminal: a building, walls, rooms, floors and furniture. Nobody has played with that yet, and all its numbers are guesses: prices, sizes, how much space guests need, what floors do.
- An airport can have only one private terminal, on one floor. While it's being changed all of it stays in use, and the change appears at once when it's done.
- Guests walk to a seat and wait. They don't yet get up for a coffee or the toilet, and don't mind noise or the view.
- Walls run along the two directions of the grid only.
- Not in it yet: closing part of a runway, using a taxiway as a runway, wingtip room beside taxiways, and the choice between airlines and private planes.
- The stage after it isn't built, so an airport that reaches it just carries on.

## Known limits of the airline stages

- Building takes no time yet. Orders already wait in a queue (`Construction.cs`), so build times and crews can be added there.
- Longer or shorter runways wait until no plane is moving. Runways can't be closed on purpose yet.
- The fast night speeds are guesses, and so is how far apart fire stations and planes must be.
- Passengers walk across the service road without vehicles slowing for them.
- Arriving passengers leave from the curb without a car picking them up.
- Everyone who misses a flight is rebooked onto a later one with a free seat, or goes home.
- Lines form in a fixed strip behind each station. You can't draw them yet.
- Only building and buttons make sounds.
