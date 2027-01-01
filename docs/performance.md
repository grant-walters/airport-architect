# Making it fast without changing it

The game should handle very large crowds. This page lists the shortcuts the simulation takes, what each one saves, what was tried and dropped, and what to do when other parts grow.

## The rule

A shortcut may never change a result, not even in the last decimal place. A day played with it must match the same day played without it: every step of every person, every bag, every late plane. Two things check this:

- `tests/SameResultTests.cs` keeps the plain, slow version of the crowd and the route maps, and compares them with the fast ones number by number.
- `dotnet run --project tools/SimRunner -c Release -- fingerprint` plays 30 test runs, including rush days, days of constant building, a campaign, two packed halls, airfields with up to 200 planes and a town with up to 200 vehicles, and prints one number for each. `fingerprint field` plays only the airfield and vehicle ones. Run it before and after a change on the same computer. Every line must match.

`-- bench` shows where the time goes, and `-- bench field` and `-- bench vehicles` do the same for the airfield and for driving. Run it several times, because single runs vary by 20% or more.

## What is in the game

Measured on a 4-thread cloud machine, middle of three runs. A desktop with more cores will show different numbers. None of this has been measured on a gaming PC yet.

| Test | Before | After |
| --- | --- | --- |
| Building one wall while 1,400 people are inside | 22.1 ms | 6.5 ms |
| The same, slowest 1% | 39.6 ms | 26.1 ms |
| 15,000 people, all walking | 2.4 ms | 1.5 ms |
| 5,000 people, all walking | 0.96 ms | 0.93 ms (no real change) |
| 15,000 people, 70% in lines | 1.8 ms | 1.1 ms |
| 5,000 people, 70% in lines | 0.61 ms | 0.34 ms |
| One step of a very busy morning, 1,400 people | 0.29 ms | 0.19 ms |

At 60 frames a second there are 16.7 ms for each frame, so the first row used to cause a visible hitch with every wall.

| Shortcut | How it works | Why it can't change anything |
| --- | --- | --- |
| Keep route maps | After building, a route map is made again only if the change touches somewhere it can reach. A wall in the public hall leaves every map of the secure area alone | The search only looks at tiles it reached and the tiles next to them |
| Pausable route maps | A cleaner's map stops growing when it reaches the cleaner. It carries on only if someone asks about a tile farther away | The search settles tiles for good, nearest first |
| Line of sight by rows | "Can I walk straight there?" asks once per row of tiles whether a wall comes first, not once per tile. This made one map about 1.8 times faster | Checked against the tile-by-tile version on 240,000 random lines |
| Remember the signpost | A walker asks the route map only on entering a new tile. Saves about a quarter of the crowd step | A route map never changes once made |
| Neighbors side by side | Positions are copied into tile order, so everyone near you is in three short stretches of memory | Same people, same order |
| Sort in bands | With over 3,000 people, each core sorts its own strip of the map | People on a tile stay in the same order |
| Ready-made lists | Stations by type, and benches by distance from each gate, are listed once for each layout. This halved the time spent on passenger decisions | Same order as the full search |
| Noise in blocks | Noise spreads through several tiles at once. Walls hold exactly zero, so they can be added without checking | Adding zero changes nothing |

## Tried and dropped

- **Letting still people sleep.** Someone who didn't move, with nobody moving nearby, gets the same answer again and can be skipped. It was exact, but saved nothing we could measure. About 70% of people in lines could be skipped, but people waiting at a gate never stop jostling: of 800, only 12 could. If a rule change ever lets gate crowds settle, try this again.
- **Checking eight neighbors at once** with the processor's vector instructions. No faster, because most people have only a few neighbors.

## When other parts grow

| Part | Today | Tested bigger | What to do |
| --- | --- | --- | --- |
| Bags on belts | About 1 µs a step | 3,700 bags on 7,400 belt tiles: 13 µs | Nothing yet. If belts ever get slow, store the gaps between bags instead of their positions, as [Factorio does](https://cf-www.factorio.com/blog/post/fff-176), so a freely moving belt changes only two numbers |
| Ground vehicles | About 1 µs | 200 driving: 26 µs. 500: 171 µs | Done. Each vehicle now checks only those within a few meters (`Nearby` in `Vehicles.cs`) and gets exactly the same answer. Checking every other one took 125 and 580 µs. Deciding who gives way takes 0.15 ms for 50 vehicles, 0.65 ms for 200 and 1.9 ms for 500 (see the airfield section below) |
| Planes | About 4 µs | Not tested | They check each other too, but even a hub has few enough |
| Bigger maps, more floors | 160 × 64 tiles | 240 × 240 in the crowd test | Route maps are the main cost. Give each floor its own maps, joined at stairs and lifts, so building on one floor leaves the others alone |

## The airfield

The recreational airfield has its own simulation and picture. Tested with 100 and 200 based planes, about ten times what a player has today. Same 4-thread cloud machine, single runs.

| Test | Before | After |
| --- | --- | --- |
| Longest single step from 8:00 to 12:00, 101 planes | 38 to 58 ms | 1 to 7 ms |
| The same with 200 planes | 81 to 96 ms | about 2 ms |
| Average step, 200 planes | 0.2 ms | 0.08 ms |
| Every step while a building site can't be reached, 200 planes | 47 ms | 0.4 ms |
| Who gives way, 50 vehicles | 0.24 ms | 0.15 ms |
| Who gives way, 200 vehicles | 1.4 ms | 0.65 ms |
| Who gives way, 500 vehicles | 5.1 ms | 1.9 ms |
| Game code for each frame, ordinary airfield | 0.93 ms | 0.38 ms |
| Game code for each frame, 200 planes | 1.24 ms | 0.28 ms |

The frame times come from an optimized build with drawing turned off, before night lights and weather were added (with them, 200 planes take 0.39 ms), and part of the first one is particular to Linux. What a gaming PC says is further down.

| Shortcut | How it works | Why it can't change anything |
| --- | --- | --- |
| One set of notes for every search | A route search reuses the same arrays instead of building tables of its own (`Search.cs`) | Same order of tiles, and ties are broken the same way |
| "Can it be reached at all?" | Before a builder looks for a way to a site, a map of connected ground says whether there is one. Orders out of reach used to be searched for by every truck, over and over | It only skips searches that would find nothing |
| Time flights once | When a job ends, every booked flight is timed again. Flights with the same plane and place share the answer | Nothing on the ground changes in between |
| Paths laid out once | Where each vehicle will be is worked out once and compared by every core at the same time. The decisions are then taken one by one in the old order. Below 120 vehicles one core is faster and does it alone | Only the comparing is shared out |
| Send only what changed | Lamps, vehicles, labels, the sky and the day strip are sent or drawn again only when something in them changed | Same content on the screen |
| Leave parked planes alone | A plane that stands still keeps its place, propeller and lamps | Same content on the screen |

Pictures from before and after were compared at several moments by day, at night, in rain and in fog. They were identical, apart from a few pixels where a lamp blinks: when it blinks depends on a number Godot hands out.

**To find out where a frame goes**, start the game with `--play field --days 6 --speed 10 --measure 6`. It shows the airfield complete, without the blur behind the panels and without the panels, six times each in turn, then without the 3D world, and prints the frame rate and times. `--scripts` leaves out the drawing. Its numbers need a real graphics card to say anything about drawing. `SimRunner -- busyfield 200 big.json` writes a save with 200 planes to load in the game.

**On a gaming PC** (a Windows desktop with a dedicated graphics card, the ordinary airfield, two runs each, alternating), milliseconds a frame:

| | Before | After |
| --- | --- | --- |
| Everything | 1.77 and 1.79 | 1.84 and 1.76 |
| Of that, game code | 0.13 and 0.13 | 0.08 and 0.08 |

The game code got about 40% faster, but the frame rate, around 560, didn't change, because the graphics card sets the pace there. The gain is for bigger airfields and slower processors.

**Two traps when measuring.** Compare only runs that alternate, or parts within one run: the same build gave 478 frames a second one time and 739 another, for reasons nobody has found. And whatever was measured right after the 3D world came back ran slower, which made the blur behind the panels look two or three times as costly as it is. `--measure` now leaves the 3D world on until everything else has been measured. Turning the panels back on may still have a small effect of the same kind, so treat differences below 0.1 ms with care.

**Tried and dropped:** a blur that works only on the pixels under the panels, instead of making smaller and smaller blurred copies of the whole screen. It looked the same, but whichever of the two came first in the test was the slower one, so it wasn't shown to be faster. The blur costs roughly 0.1 to 0.2 ms a frame, so there is little to win.

**Not done:** finding the nearest free time for a request takes about 0.15 ms per request, several times a second while the panels are open. It is fine for today's handful of requests, but would be the next thing to look at.

## Drawing the crowd

The game used to work out where everyone is for every frame and send all of it to the graphics card. Now it sends each person once a simulation step, ten times a second at normal speed, with where they were, where they are and how fast they walk. The person shader fills in the frames between. Godot has built-in blending for this, but it [works on the processor and still sends everything each frame](https://github.com/godotengine/godot/pull/91818).

Close people get a detailed figure and distant ones a simple one. When the camera moves, people keep crossing the line between the two, which would mean sending everyone again. So anyone within 4 meters of the line is sent as both, and the shader hides the wrong one. Until the camera has moved 4 meters, nothing needs sending.

Processor time to send the crowd, average per frame in the crowd test at a pretended 300 frames a second, on the same 4-thread cloud machine without a graphics card. One run each:

| People | View | Before | After |
| --- | --- | --- | --- |
| 5,000 | Whole hall | 1.6 ms | 0.08 ms |
| 5,000 | Eye level | 2.7 ms | 0.07 ms |
| 15,000 | Whole hall | 2.3 ms | 0.12 ms |
| 15,000 | Eye level | 4.4 ms | 0.14 ms |

- The saving is in the frames between steps. A frame with a new step still sends everyone, so the slowest frames gain little. The fewer frames there are between steps, as at 10× speed, the smaller the saving.
- Frame rates on a real graphics card before and after are in `docs/architecture.md`, under measured performance. With 5,000 and 10,000 people the average rose by 6 to 17%. With 15,000 it rose by 7% for the whole hall and fell by 2 to 6% in the closer views. Each is a single run. The crowd test now reports the sending time too.
- Pictures from both versions were compared at the same 12 moments, with the camera still and moving. At most 12 of 230,400 pixels differed, nearly all by one or two shades out of 255, which is rounding.

**Not done:** skipping people who are off screen. It would help most at eye level, but anyone whose shadow can still be seen must stay, and turning the camera would mean sending again.
