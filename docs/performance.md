# Making it fast without changing it

The game should handle very large crowds. This page lists the shortcuts the simulation takes, what each one saves, what was tried and dropped, and what to do when other parts grow.

## The rule

A shortcut may never change a result, not even in the last decimal place. A day played with it must match the same day played without it: every step of every person, every bag, every late plane. Two things check this:

- `tests/SameResultTests.cs` keeps the plain, slow version of the crowd and the route maps, and compares them with the fast ones number by number.
- `dotnet run --project tools/SimRunner -c Release -- fingerprint` plays 19 test runs, including rush days, days of constant building, a campaign and two packed halls, and prints one number for each. Run it before and after a change on the same computer. Every line must match.

`-- bench` shows where the time goes. Run it several times, because single runs vary by 20% or more.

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
| Ground vehicles | About 1 µs | 200 driving: 105 µs. 500: 583 µs | Every vehicle checks every other one. Before going past about 100, keep vehicles in order along each road, so each checks only the one ahead |
| Planes | About 4 µs | Not tested | They check each other too, but even a hub has few enough |
| Bigger maps, more floors | 160 × 64 tiles | 240 × 240 in the crowd test | Route maps are the main cost. Give each floor its own maps, joined at stairs and lifts, so building on one floor leaves the others alone |

## Drawing: ideas, not built or measured

1. **Send positions once a step, not once a frame.** The game now works out where everyone is between two steps for every frame and sends it all to the graphics card. Sending the last two positions ten times a second and letting the card blend them would look the same. Godot has built-in blending for this, but it [works on the processor and still sends everything each frame](https://github.com/godotengine/godot/pull/91818), so ours would go in the person shader.
2. **Send only what is used.** Room for the largest possible crowd is sent each time, even when few people are inside.
3. **Skip people who are off screen.** This helps most at eye level. Anyone whose shadow can still be seen must stay.
