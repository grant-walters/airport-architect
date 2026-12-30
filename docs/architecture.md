# Architecture

## Two halves

`sim/` is the airport. It has no Godot code, so it can be tested quickly and run without a screen. `game/` draws it and turns clicks into edits. The game reads the simulation's public state every frame and never changes it, except through `Simulation.Step`, `Simulation.ApplyLayout` and the start of a new day.

## The simulation

Time moves in steps of 0.1 seconds. At 4× speed the game runs more steps, not longer ones, so results don't depend on speed or frame rate. The same layout, plan and seed always give the same day.

| File | Job |
| --- | --- |
| `Tuning.cs` | Every number a designer might change |
| `data/aircraft.json`, `data/airlines.json` | Plane types and airlines: invented names, seats, fees, colors, which model to draw |
| `Layout.cs` | What the player built. Plain data, so a copy is an undo step or a save |
| `Navigation.cs` | Route maps, secure zones, lines, belts and the pre-opening check |
| `Crowd.cs` | Moves every person, split over all processor cores |
| `Passengers.cs` | What each person wants next, lines, missed flights |
| `Baggage.cs` | Belts, sorting and ground vehicles |
| `Planes.cs` | Runway, taxiway, stands and the turnaround |
| `Comfort.cs` | Noise, dirt, mood and cleaners |
| `Explain.cs` | Turns all of it into sentences: why a flight is late, alerts, the review |

### Moving a crowd

Each destination has one shared route map, which stores the distance and the next straight-line target for every tile. Everyone going there reads the same map, so 10,000 people cost no more to route than ten.

The crowd reads positions from one set of arrays and writes to another. That lets every core work at once without locks and without changing the result.

### Rules for changes

- Decisions that use random numbers run on one thread, in a fixed order.
- A new kind of delay needs a sentence in `Explain.cs`.
- A new object needs an entry in `Catalog`, a model in `art/things.py` named in `ThingBatch.For`, a simple box shape in `game/scripts/Models.cs` for the building preview and, if it can stop the airport opening, a check in `SiteMap.Check`.

## The game

| File | Job |
| --- | --- |
| `GameScreen.cs` | Runs the day, building tools, undo |
| `WorldView.cs` | Ground, building, vehicles, bags |
| `PlaneView.cs` | Plane models, airline paint, and every small lamp |
| `Things.cs` | Vehicles, cars and furniture, one draw call for each kind |
| `Daylight.cs` | Sun, moon, sky and apron floodlights for any hour |
| `Showroom.cs` | A test scene for looking at plane models |
| `Batches.cs` | Draws thousands of boxes or people in one go |
| `Hud.cs` | Panels |
| `CrowdTest.cs` | The performance test on the title screen |

People are one mesh with two levels of detail, animated on the graphics card.

## Running it without hands

Anything after `--` is read by the game. This plays to 06:50, selects a flight and saves a picture:

```
godot --path game -- --play starter --until 06:50 --why PL342 --shot out.png
```

`--tryui` clicks through the building tools and says which work. `--view x,z,turn,tilt,distance` places the camera, `--overlay crowding` colors the floor, `--panel review` opens a window and `--crowdtest 12` runs the performance test with 12 seconds a step.

`--light 21:30` shows any hour of the day without changing the simulation, and `--nohud` hides the panels.

## Models and airline paint

All of them are made by scripts, so a change is an edit and a rerun, not a new download.

| Run | Makes |
| --- | --- |
| `python art/planes.py` | A model for each plane in `game/models/planes/`, and `planes.json` with door, lamp and size facts |
| `python art/things.py` | Vehicles, cars and furniture in `game/models/things/` |
| `python art/liveries.py` | Pictures for each airline in `game/liveries/<airline id>/`, and `liveries.json` with colors |

Any airline fits any plane, because paint is placed by share of the body and not by model. To add an airline, give it a folder with `body.png` and `tail.png`, an optional `title.png`, and an entry in `liveries.json`. `aircraft.json` picks the model with `shape`.

Parked planes line up by their front door, so stairs and passengers meet the door whatever the size. See `PlaneView.StandShift`.

To look at models without playing:

```
godot --path game res://showroom.tscn -- --shots "a.png;tylero_939@pluto-airways@0@0@0;15:00;-30,12,-30,0,3,0"
```
