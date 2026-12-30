# Roadmap

Each step should end with a version that is playable and worth keeping. If the prototype isn't fun, the design changes before anything else is built.

| Step | What it adds | Status |
| --- | --- | --- |
| Prototype | One runway, four stands, a terminal you draw, one busy morning | Built |
| 1. Small airport | Private airfield and regional stages, money, grants, airline offers, fire station, basic sandbox | Built and playtested once. Being reworked after it |
| 1b. Recreational airfield | A smaller, livelier start: a dirt strip, landing requests through the day, hangars and tie-downs, runways drawn in tiles, builders who take time | Next |
| 2. Busy airport | Multiple floors, piers and bridges, basement belts, tag sorting, vehicle depots, weather, basic threats | |
| 3. International | Passport control, second runway, serious attacks, flight map | |
| 4. Hub | Connections, trains, automated baggage, full campaign | |
| 5. Polish | Decoration tools, better models and sound, city challenges | |

## What step 1 left for later

- Hangars and overnight parking for private planes. The local pilots are one customer for now.
- Drawing your own runway and taxiways. The runway has two lengths and a fixed place.
- Choosing where car parks go. They fill one area, a row at a time.
- The number balance has been checked only with an automatic player, not with people.

## Known limits

- Building takes no time yet. Orders already wait in a queue (`Construction.cs`), so build times and crews can be added there.
- Longer or shorter runways wait until no plane is moving. Runways can't be closed on purpose yet.
- The fast night speeds are guesses, and so is how far apart fire stations and planes must be.
- Passengers walk across the service road without vehicles slowing for them.
- Arriving passengers leave from the curb without a car picking them up.
- Everyone who misses a flight is rebooked onto a later one with a free seat, or goes home.
- Lines form in a fixed strip behind each station. You can't draw them yet.
- There is no sound.
