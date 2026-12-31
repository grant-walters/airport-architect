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
| `DrivePath.cs` | How vehicles really drive, for the picture only |
| `Planes.cs` | Runway, taxiway, stands and the turnaround |
| `Emergencies.cs` | Engine fires, fuel spills, fire trucks and response times |
| `Outdoors.cs` | The walk between a gate and its plane, round the building |
| `Construction.cs` | What the player has ordered but nobody has built yet |
| `Career.cs` | Everything that lasts longer than a day: money, loans, offers, contracts, trust, grants, stages |
| `data/grants.json` | The grants and what each one asks for |
| `AirportTitle.cs`, `data/titles.json` | What can follow the airport's name, and what unlocks each title |
| `AutoPlayer.cs` | Plays the campaign by itself, for tests and balancing |
| `SaveFile.cs` | Saves and loads |
| `Comfort.cs` | Noise, dirt, mood and cleaners |
| `Explain.cs` | Turns all of it into sentences: why a flight is late, alerts, the review |

### Moving a crowd

Each destination has one shared route map, which stores the distance and the next straight-line target for every tile. Everyone going there reads the same map, so 10,000 people cost no more to route than ten.

The crowd reads positions from one set of arrays and writes to another. That lets every core work at once without locks and without changing the result.

Speed must never change a result. `docs/performance.md` lists the shortcuts, what they save and how to check them.

### A career

`Career` owns the airport. The clock never stops: a `Simulation` runs from midnight to midnight, and the next one starts at once. A day that is still busy at midnight runs on until its last flight has gone. `Settle` puts earnings in the bank as each flight leaves and pays grants as soon as they are met. `FinishDay` charges upkeep at midnight, moves trust and brings new offers.

Flights can join or leave the running day until 20 minutes before they land. The practice mode and the tests use a shorter day that ends when the building is empty.

There are two layouts: `Career.Layout` is what the player has ordered and pays for, and `Career.Built` is what stands. `Construction` turns one into the other when the clock runs. Money is what the airport has earned minus what the current layout cost, so building, undo and refunds need no bookkeeping.

A save made in the middle of a day holds the layout and plan it started with, every change since with its time, and what is planned but not built. Loading replays the day to the same moment. If a newer version of the game would play it differently, the day starts again from the morning instead.

Security is judged gate by gate. A gate behind a security lane can take airlines. A gate that people can reach from the curb can take only private planes. Check-in and bag checks apply only when an airline flies.

### Rules for changes

- Decisions that use random numbers run on one thread, in a fixed order.
- A new kind of delay needs a sentence in `Explain.cs`.
- A new object needs an entry in `Catalog`, a model in `art/things.py` named in `ThingBatch.For`, a simple box shape in `game/scripts/Models.cs` for the building preview and, if it can stop the airport opening, a check in `SiteMap.Check`.

### The recreational airfield

The first campaign stage is its own simulation, in `sim/Field/`. It runs without a break from day to day, and changes go in while planes are moving. The airline stages still run one day at a time on the files above, and will move over to this one.

| File | Job |
| --- | --- |
| `FieldTuning.cs` | Every number of this stage |
| `Grounds.cs` | The land in 9 metre tiles: surfaces, buildings and runways |
| `Aerodrome.cs` | The whole state, the clock, midnight, leases, money, saving |
| `Requests.cs` | Who asks for what, what clashes, the nearest free time |
| `Traffic.cs` | Planes in the air and on the ground. A plane reserves its whole route before it moves, so two never meet head on |
| `People.cs` | Pilots, friends and their cars |
| `Works.cs` | Orders, builder trucks and runway closures |
| `Words.cs` | Turns it into sentences |
| `FieldPlayer.cs` | Plays it by itself, for tests and balancing |
| `data/field-planes.json`, `data/field-things.json`, `data/pilots.json` | Planes, buildings and pilots |

`Aerodrome.Save` writes the entire state, including the random numbers still to come, so a loaded airfield carries on exactly as it would have. A new field on any of its classes is saved without extra work.

## The game

| File | Job |
| --- | --- |
| `FieldScreen.cs` | The recreational airfield: clock, tools and the control test |
| `FieldHud.cs` | Its panels |
| `FieldView.cs` | Draws it: ground, buildings, building sites, planes, people, and the farmland around it |
| `FieldModels.cs` | Hands out one model at a time, for previews and pictures |
| `Scatter.cs` | Trees, grass and other things that never move, in squares so that what is far away or out of view costs little |
| `PlanView.cs` | What is only planned: the grid, previews made from the real models, blueprints of ordered work, outlines |
| `Stretch.cs` | The area being dragged out, in both games: edges on springs, its lengths, and what letting go looks like |
| `Ui.cs` | The shared look: colors, typeface, frosted panels, buttons, and how panels come and go |
| `Sounds.cs` | Building and button sounds, made from sine waves when the game starts, so there are no sound files |
| `SoundMaker.cs` | Works out every airfield sound from sine waves and random noise when a game starts. Knows nothing about Godot |
| `FieldSound.cs` | Plays them: what is heard from where the camera is, and how it changes with the hour and the game speed |
| `Volumes.cs` | The volume sliders, one for each kind of sound and one for everything. Halfway is the balance the game was made with |
| `DemoHand.cs` | A visible mouse for filming: `--demo` with Godot's `--write-movie` |
| `Pictures.cs` | Icons, and the pictures on the build menu, taken from the real models when the menu opens |
| `GameScreen.cs` | Runs the day, building tools, undo |
| `WorldView.cs` | Ground, building, vehicles, bags |
| `PlaneView.cs` | Plane models, airline paint, and every small lamp |
| `Things.cs` | Vehicles, cars and furniture, one draw call for each kind |
| `Paving.cs` | The ground: runway, taxiways, apron, roads, and the lines and numbers on them |
| `Daylight.cs` | Sun, moon, sky and apron floodlights for any hour |
| `Showroom.cs` | A test scene for looking at plane models |
| `Batches.cs` | Draws thousands of boxes or people in one go |
| `AirfieldView.cs` | Runway, stands, fire station, fire trucks, fires, the name on the building |
| `Hud.cs`, `HudCareer.cs` | Panels. The second one holds offers, contracts, grants, money and the airport page |
| `Main.cs` | Title pages, starting and loading airports, save files |
| `CrowdTest.cs` | The performance test on the title screen |

The airfield's sounds fade at the pace of a real clock, whatever the game speed. Machines get quieter as the clock speeds up, and at most about ten short sounds start each second. While paused, machines stop and the countryside goes on. Nature has places too: leaves rustle in the real trees, gusts travel over the open grass, and each bird sings from one tree or meadow for a while. To check a change without hearing it, record a run with `--write-movie`, which keeps the sound, and measure it. The airline stages have only the building and button sounds.

People are one mesh with two levels of detail. They are sent to the graphics card once a simulation step, and it animates them and fills in the frames between. `docs/performance.md` explains how.

### Measured performance

The goal is 60 frames a second with 10,000 people. Build 6 passes it on a Windows gaming desktop with a dedicated graphics card and 20 processor threads, measured on 30 December 2026. The last two columns are from the same computer earlier that day, at 2560 × 1369, before the crowd was drawn in the way `docs/performance.md` describes. The window size of the build 6 run was not noted, so compare the two with care.

| People | View | Average fps | Worst 1% fps | Average before | Worst 1% before |
| --- | --- | --- | --- | --- | --- |
| 5,000 | Whole hall | 419 | 392 | 393 | 360 |
| 5,000 | Close to a crowd | 319 | 300 | 295 | 270 |
| 5,000 | Eye level | 346 | 330 | 325 | 150 |
| 10,000 | Whole hall | 337 | 330 | 317 | 300 |
| 10,000 | Close to a crowd | 228 | 216 | 199 | 150 |
| 10,000 | Eye level | 250 | 240 | 214 | 210 |
| 15,000 | Whole hall | 293 | 280 | 273 | 261 |
| 15,000 | Close to a crowd | 185 | 176 | 188 | 180 |
| 15,000 | Eye level | 198 | 190 | 210 | 200 |

In build 6 one crowd step took 0.6 to 1.3 ms, and the game used about 1.3 GB of memory at its peak. The recreational airfield on day 6, at 10× speed, ran at 502 to 557 frames a second, 529 on average.

The crowd test is one hall full of people. A full airport with planes, bags and vehicles at that size has not been measured.

## Running it without hands

Anything after `--` is read by the game. This plays to 06:50, selects a flight and saves a picture:

```
godot --path game -- --play starter --until 06:50 --why MA118 --shot out.png
```

`--play campaign` and `--play sandbox` start an airport. `--days 9` lets the automatic player run it for nine days first, `--fire engine --until fire` stages an emergency, `--save` and `--load test-campaign` try a save, and `--menu new` opens a title page.

`--play field` starts the recreational airfield, and takes the same `--days`, `--until`, `--view`, `--panel` and `--tryui`. `--alone` leaves the automatic player out, `--wait landing` runs until a plane is doing that, `--site 0.5` until a hangar is half built, and `--tool DirtTaxiway,10,-105,199,-132` holds a drag, which `--commit` lets go of.

`--tryui` clicks through the building tools, or through a first campaign day, and says which work. `--view x,z,turn,tilt,distance` places the camera, `--overlay crowding` colors the floor, `--panel review` opens a window and `--crowdtest 12` runs the performance test with 12 seconds a step.

`--light 21:30` shows any hour of the day without changing the simulation, and `--nohud` hides the panels.

## Models and airline paint

All of them are made by scripts, so a change is an edit and a rerun, not a new download.

| Run | Makes |
| --- | --- |
| `python art/planes.py` | A model for each plane in `game/models/planes/`, and `planes.json` with door, lamp and size facts |
| `python art/things.py` | Vehicles, cars and furniture in `game/models/things/` |
| `python art/field.py` | Everything on and around the small airfield: hangars and their half-built stages, office, pump, builder truck, fences, trees, homes and barns. Also in `game/models/things/` |
| `python art/liveries.py` | Pictures for each airline in `game/liveries/<airline id>/`, and `liveries.json` with colors |

Any airline fits any plane, because paint is placed by share of the body and not by model. To add an airline, give it a folder with `body.png` and `tail.png`, an optional `title.png`, and an entry in `liveries.json`. `aircraft.json` picks the model with `shape`.

Parked planes line up by their front door, so stairs and passengers meet the door whatever the size. See `PlaneView.StandShift`.

## How vehicles drive

The simulation moves vehicles along straight lines with square corners. That is all its timing needs, and it keeps a day exactly repeatable. `DrivePath.cs` turns each trip into something a driver could steer, and the game draws that. It never changes the outcome of a day.

- **Turning circles.** Each kind has its own size and tightest turn (guesses, close to real ones): 3.4 m for a bag cart, 6.5 m for a fuel truck, 8.5 m for a fire truck.
- **A planned path.** For each trip it tries several hundred ways and takes the best one that touches nothing: back out or make a three-point turn if needed, join the right-hand lane, follow it, turn off, and back in where that is wanted. Light poles, parked planes and stopped vehicles are in the way, and wheels stay on the paving. If every way touches something, it takes the one that gets furthest first. This happens on another processor core, because it can take longer than a frame.
- **Speed.** Vehicles speed up, brake before bends, stop to change gear and keep a gap behind the one ahead. They hurry a little when they fall behind the simulation.
- **Parking.** At the depot each vehicle has its own bay, a few meters from its spot in the simulation. Fire trucks go home by the taxiway and back down their drive. On the way to a fire they may cross the grass.

Moving vehicles going different ways do not avoid each other yet, and nobody slows down for people on foot.

## Runways, taxiways and roads

`Paving.cs` keeps a grid of 1 metre squares for each kind of surface. `Fill` paves squares, `Line` and `Number` paint on them, and `End` works out how far every point is from an edge. The ground shader uses that distance to draw shoulders, edge lines and rounded corners, so any shape made of squares looks finished without extra work. Gaps in a taxiway narrower than 30 metres are filled in as a rounded corner.

To look at models without playing:

```
godot --path game res://showroom.tscn -- --shots "a.png;tylero_939@pluto-airways@0@0@0;15:00;-30,12,-30,0,3,0"
```
