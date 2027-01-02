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
| `Requests.cs` | Who asks for what, what clashes, and asking a pilot to come at another time |
| `Sky.cs` | The forecast, what weather stops, and flights that wait it out |
| `Traffic.cs` | Planes in the air and on the ground. Where two routes meet, the planes agree who goes first before the second one sets off, see below |
| `People.cs` | Pilots, friends and their cars |
| `Works.cs` | Orders, builder trucks and runway closures |
| `Words.cs` | Turns it into sentences |
| `FieldPlayer.cs` | Plays it by itself, for tests and balancing |
| `Scenarios.cs` | Ready-made starts, listed under New airport. Each is made by code, so it can't go out of date. Add an entry to add one |
| `Ranges.cs`, `RangeTuning.cs`, `RangePlayer.cs` | A trial of booking inside time ranges, its numbers and its automatic players. See `range-trial.md` |
| `Delays.cs` | Why a flight was late: the walk, the taxiing, fuel or a queue. Also how far a parking place is from people and runway, before it is built |
| `PlayLog.cs` | Notes what the player does, see below |
| `data/field-planes.json`, `data/field-things.json`, `data/pilots.json` | Planes, buildings and pilots |

`Aerodrome.Save` writes the entire state, including the random numbers still to come, so a loaded airfield carries on exactly as it would have. A new field on any of its classes is saved without extra work.

#### The play log

The game writes a small table beside each airfield's save, `user://airports/<airport>.log.csv`: what was ordered and finished, answers to requests and how long they took, money, goodwill, speeds, pauses and a summary of each day. It is for tuning the game to how people really play. It stays on the player's computer, nothing is ever sent, and deleting the airport deletes it. `PlayLog` only watches, which a test checks. Runs started with `--play` keep none unless `--log` is given.

#### The executive stage

The second stage runs on the same `Aerodrome`, from `BeginExecutive` onward (`Stage` is 2). It is a draft.

| File | Job |
| --- | --- |
| `ExecutiveTuning.cs` | Its numbers. All are guesses |
| `data/comfort.json`, `data/terminal.json` | The comfort levels and what guests spend, and the rooms, furniture, prices and wages of a terminal. They can be changed without touching code |
| `Hall.cs`, `HallCheck.cs`, `HallDesigns.cs` | The shape of a terminal, what it is good for, and ready-made ones |
| `Comfort.cs` | The comfort level the airport has now, and ordering changes to the terminal |
| `Executive.cs` | Which jets come, leaving at short notice, jet owners and what the next stage asks for |
| `Guests.cs` | Guests in the terminal, their stars and what they say |
| `FuelTrucks.cs`, `Lights.cs` | Fuel trucks from the depot, and runway lights with their longer day |
| `ExecutivePlayer.cs` | Plays the stage by itself |

What each plane expects is `expects` in `data/field-planes.json`. A visiting jet gives only a rough leaving time (`Slot.Guess`). When the guests are done, the pilot calls with the real one. If the runway is taken then, the player decides who waits.

The same stand can be booked again from that rough time on. `Tight` in `Requests.cs` then says how likely it is that the stand is still taken (`StillThere` in `Executive.cs`), and the next jet circles if it is. The front desk never takes that risk by itself.

Without a terminal, guests can only use the shed. Then only the plane that expects least comes, and seldom (`ShedShare`).

#### Private terminals

Players draw their own terminal. They pay for the building by its size and for its floors, and divide it for free. `Hall` stores squares of one metre in three lists: which room each square belongs to (0 is outside), which inner walls stand on its north and west side, and which floor lies on it. The outside wall is never stored: it is wherever a square has nothing beside it. Doors are holes in a wall and furniture stands on squares (`Fitting`).

After every change of shape `Hall.Tidy` finds the rooms again, by filling each part that walls close off. Doors count as closed. A room cut in two becomes two of its kind, and where rooms become one the largest that has a name keeps it. A part without a name is a hallway.

A room holds as many guests as it has both seats and space for. A group in a fuller room finds one comfort level less, and a group alone in a spacious private room one more (`Felt` in `Comfort.cs`). That is the only thing extra size does.

`HallMap.Judge` reads a plan and says which comfort level it reaches, what the next one needs, how many guests each room holds and whether anybody can use it at all. The designer calls it for a plan and the simulation for the real building, so the checklist can't promise something else than what guests find. Seats only count when people can reach them, and every seated guest needs some floor.

Changing a terminal is one job (`JobKind.Hall`) that holds the whole new plan. `Hall.Change` compares both plans: only what is new costs money, what goes pays half back, and moving furniture only takes work. The terminal stays in use until the builders are done. An airport can have one terminal for now, but nothing about its size or shape is fixed, so it can grow part by part.

Guests walk to their room over the same squares. Older saves are converted in `ShapeTerminals`. The oldest had a fixed list of rooms and get the ready-made terminal with the same ones. Later ones had shapes but no stored walls or floors, and get a wall wherever two rooms met and the usual floor in each (`Hall.Modernize`).

#### Who goes first on a taxiway

A plane plans its whole route before it moves (`InTheWay` in `Traffic.cs`). For each plane already on the move it looks up the stretches of taxiway both will use and when each will get there. If the new plane is through before the other arrives, it goes, and the other promises to stop short in case it is early. If not, the new plane promises to stop short, or stays parked when it couldn't stop or would wait long. The promises are kept in `Craft.Lets` and forgotten once the other plane, tail included, is past.

Before setting off, a plane follows who waits for whom: promises, planes queued in front, and planes waiting for a runway someone else has. If that leads back to itself it stays parked, so planes can't wait for each other in a circle. A test runs 60 made-up fields with far too many flights and checks that nobody touches and nobody stands still for long.

`SimRunner -- tight` prints a busy day on a small field rebuilt from one a player made, with a turn-off near each end of one dirt runway. With a landing every 16 minutes, flights were 10.5 minutes late on average and 65 at worst when a plane reserved its whole route. Now it is 3 and 7.

#### Moving a flight

`Propose` asks a pilot for two exact times. Each pilot has a limit, drawn once when they ask for the flight, so asking the same thing twice gets the same answer. `Chance` gives the odds as far as the player can know them from earlier answers. A few minutes always works, and further gets less likely in a straight line. A no changes nothing. After two noes a booked pilot won't discuss it again, and someone who only asked goes elsewhere.

#### Weather and flights

`Sky.cs` works out each day's weather from the day number and one saved number, `SkyLuck`. It takes nothing from the airfield's other random numbers, so changing the weather doesn't change who asks for what. A day has one spell at most, and the first two days are always clear. The forecast covers today and tomorrow and is always right. All the numbers are together in `FieldTuning.cs`.

| Weather | What it does |
| --- | --- |
| Strong wind | A plane can't land or take off in more wind than `wind` in `data/field-planes.json`, in knots. For the two smallest planes the limit is the crosswind that real planes of the same size were shown to handle, plus one. The others are guesses, and wind here never gets strong enough for the largest jet |
| Fog | Nobody can land unless a runway has a landing beam (`Strip.Beam`). Takeoffs go ahead, which is kinder than life |
| Rain | Landings need five more minutes between them |
| Thunderstorm | No landings, takeoffs, fueling or building outside. Work inside the terminal goes on. Off unless `Aerodrome.Thunderstorms` is set, which is meant as a sandbox option. There is no switch in the menus yet |

`Clash` names the weather like any other reason a time doesn't fit. A booked flight still due in it an hour before gets the first time afterwards that fits (`WaitOut`), with a message, a note in the schedule and a small loss of goodwill. It is never cancelled. When the player asks a pilot to move out of bad weather, only the minutes beyond it count against their patience. A plane that would reach the runway too late stays parked. One caught at the runway turns back, or takes off after all if planes behind it leave it no way back for ten minutes. A plane already circling when the weather arrives still lands.

A visitor that has to stay longer keeps its parking place, and whoever is booked on it next gets another one (`MakeRoom`), or comes later if there is none. A visiting jet whose guests call during bad weather gets the first time after it, and they don't blame the airport.

`ClearSkies` switches weather off. `SimRunner -- pace 24` measures how long the stage takes over 24 starts, `-clear` without weather and `-storms` with thunderstorms. In the game, `--storms on` allows them.

## The game

| File | Job |
| --- | --- |
| `FieldScreen.cs` | The recreational airfield: clock, tools and the control test |
| `FieldHud.cs` | Its panels |
| `DeskNotice.cs` | The small note under the timeline when the front desk books a flight by itself |
| `HallEdit.cs`, `HallHud.cs`, `HallView.cs` | Designing a terminal: the mouse and keys, the cards and checklist, and drawing its floors, walls, furniture and roof |
| `ExecutiveHud.cs`, `ExecutiveView.cs`, `ExecutiveTry.cs` | The panels, the drawing and the control test of the executive stage |
| `FieldSchedule.cs` | The schedule window and its draggable timeline, the strip with today at the top, and the bar on a request that burns down |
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
| `Music.cs` | Plays the track that goes with the airport's title: twice round, then a quiet stretch |
| `DemoHand.cs` | A visible mouse for filming: `--demo` with Godot's `--write-movie` |
| `Pictures.cs` | Icons, and the pictures on the build menu, taken from the real models when the menu opens |
| `GameScreen.cs` | Runs the day, building tools, undo |
| `WorldView.cs` | Ground, building, vehicles, bags |
| `PlaneView.cs` | Plane models, airline paint, and every small lamp |
| `Things.cs` | Vehicles, cars and furniture, one draw call for each kind |
| `Paving.cs` | The ground: runway, taxiways, apron, roads, and the lines and numbers on them |
| `Daylight.cs` | Sun, moon, sky and apron floodlights for any hour, and what clouds and fog do to them |
| `AirfieldLights.cs` | Lamps that stay in place, the turning beacon, and light on the ground |
| `Weather.cs` | Rain, wet ground, fog and wind, as a picture only |
| `Showroom.cs` | A test scene for looking at plane models |
| `Batches.cs` | Draws thousands of boxes or people in one go |
| `AirfieldView.cs` | Runway, stands, fire station, fire trucks, fires, the name on the building |
| `Hud.cs`, `HudCareer.cs` | Panels. The second one holds offers, contracts, grants, money and the airport page |
| `Main.cs` | Title pages, starting and loading airports, save files |
| `CrowdTest.cs` | The performance test on the title screen |

The airfield's sounds fade at the pace of a real clock, whatever the game speed. Machines get quieter as the clock speeds up, and at most about ten short sounds start each second. While paused, machines stop and the countryside goes on. Cars and trucks are heard as they move in the picture (`FieldView.UnderWay`), which steers, brakes and waits, and not as the simulation has them. Gravel only crunches on gravel and dirt, and close by. Nature has places too: leaves rustle in the real trees, gusts travel over the open grass, and each bird sings from one tree or meadow for a while. Rain is heard on the ground and drumming on roofs, strong wind rises in the gusts, and birds go quiet. Thunder comes three seconds after a flash for each kilometre and matches that distance: within about two kilometres it cracks and lands with a heavy blow, and farther out only a deep rumble swells in and echoes off the hills. The rain makes way for a close strike for a few seconds. To check a change without hearing it, record a run with `--write-movie`, which keeps the sound, and measure it. The airline stages have only the building and button sounds.

Music is made ahead of time, unlike the other sounds. `python3 art/music.py field` writes `game/music/field.ogg`, and without a name it writes all five in about a minute (it needs numpy, scipy and ffmpeg). Each title has a song of its own, with its own tune, chords, rhythm and pace. An early version used one tune for all five, and they sounded like the same song. `art/band.py` holds the instruments. A piece is written into a circle, so echoes at the end carry on at the start and the loop has no seam. The script also reports clashing notes. Each part is set to a measured loudness, and whole tracks to about -20 LUFS. `AirportTitle.Tune` picks the track, and falls back to the usual title for the stage when none is chosen.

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

`--play` also takes the name of a scenario: `executive`, `terminal` or `busy`. `--play field` starts the recreational airfield, and takes the same `--days`, `--until`, `--view`, `--panel` and `--tryui`. `--alone` leaves the automatic player out, `--wait landing` runs until a plane is doing that, `--site 0.5` until a hangar is half built, `--site 0.5,Terminal` until a terminal is, and `--tool DirtTaxiway,10,-105,199,-132` holds a drag, which `--commit` lets go of.

`--play executive` starts straight in the executive stage and takes the same options. `--impatient` waits for a jet that wants to leave while the runway is taken, and `--guests` for people in the terminal. `--design build,140,-40,152,-31/lounge,146,-35/door,146,-40` opens the terminal designer and draws, each step from one place in metres to another, and `--holding on` keeps the last drag going. A tool with a question mark, such as `build?,235,-42`, only points there. `--desk 1` waits until the front desk has booked a flight. `--select Terminal --near 0,55,42` looks at the terminal: which way, how steep and how far.

`--tryui` clicks through the building tools, or through a first campaign day, and says which work. `--view x,z,turn,tilt,distance` places the camera, `--overlay crowding` colors the floor, `--panel review` opens a window and `--crowdtest 12` runs the performance test with 12 seconds a step.

`--light 21:30` shows any hour of the day without changing the simulation, `--weather rain` shows a kind of weather (see below), `--lights on` gives the small airfield its lights, and `--quality`, `--lightning` and `--town` are explained below, and `--nohud` hides the panels.

## Models and airline paint

All of them are made by scripts, so a change is an edit and a rerun, not a new download.

| Run | Makes |
| --- | --- |
| `python art/planes.py` | A model for each plane in `game/models/planes/`, and `planes.json` with door, lamp and size facts |
| `python art/things.py` | Vehicles, cars and furniture in `game/models/things/` |
| `python art/executive.py` | A private plane's folding steps |
| `python art/hall.py` | Doors and furniture for private terminals. The game draws the floors, walls and roof itself, from the player's plan |
| `python art/lights.py` | Airfield lamps, slope lights, the beacon, street lamps and the windsock. Also in `game/models/things/` |
| `python art/field.py` | Everything on and around the small airfield: hangars and their half-built stages, office, pump, builder truck, fences, trees, homes and barns. Also in `game/models/things/` |
| `python art/liveries.py` | Pictures for each airline in `game/liveries/<airline id>/`, and `liveries.json` with colors |

Any airline fits any plane, because paint is placed by share of the body and not by model. To add an airline, give it a folder with `body.png` and `tail.png`, an optional `title.png`, and an entry in `liveries.json`. `aircraft.json` picks the model with `shape`.

Parked planes line up by their front door, so stairs and passengers meet the door whatever the size. See `PlaneView.StandShift`.

## Night and weather

Lights are a picture only. What weather does to flights is under [Weather and flights](#weather-and-flights), and the small airfield's sky follows its forecast. The airline stages are always clear.

- **Lights.** The airline stages always have theirs. The small airfield has none until something sets `FieldView.HasLights`, which is meant for the moment night flying is unlocked. Dirt runways get edge and end lamps. Runways that are paved all the way also get approach lamps and the four slope lights that turn from white to red when seen from too low.
- **Colors** follow real American airfields: blue along taxiways, white along runways with amber near the end you are heading for, green at the start and red at the end. A lamp can show another color to each side. The distances between lamps and how bright they are were chosen by eye.
- **Light on the ground** is drawn as flat shapes that multiply what is under them, not as real light sources, so hundreds cost a few draw calls. They don't light up people or vehicles.
- **Weather.** Set `Weather.Target` to a `Conditions` and the sky changes over in some seconds. `Conditions.Named` lists clear, calm, breezy, overcast, drizzle, rain, storm, fog, haze and gale. `--weather "rain 14 180"` adds a wind speed in m/s and the direction it comes from. The default is clear.
- **Rain** is moved by the graphics card, in one box near the camera and a larger one behind it. Drops under a lamp catch its light. Splashes land on paving near where the camera looks, vehicles and fast planes throw up spray, and most people outdoors open an umbrella. The ground takes 18 seconds to get wet and 70 to dry. Buildings that are shown without their roof stay dry. `Weather.Shelter` gets their outline whenever something is built: a map of tiles for the airline terminal, rectangles for the private terminal and its wings. No drop falls inside, and rain and fog are left out wherever a room is what you see behind them, which `shelter.gdshaderinc` works out from the depth picture. `Weather.Unroofed` turns that second part off while a roof is drawn.
- **Wet ground** mirrors the world. `WetMirror` draws the scene a second time from below the ground, and the ground shader lays that over itself, sharp in puddles and blurred on damp paving. Things on `Graphics.Unmirrored` are left out. It only runs while the ground is wet.
- **Fog** gets thinner when the camera is high up, so the airport can still be run in it. At night the airport's lamps light it, and show the cones of their light.
- **Wind** turns and lifts the windsock, which stands straight out at about 15 knots like real ones, and moves grass, trees, leaves, clouds and their shadows, smoke, fog and rain.
- **Lightning** is off until something sets `Weather.Lightning.Amount` (0 to 1, about how often), or the game starts with `--lightning 1`. A flash swells and fades once in about a second, and the next comes at least five seconds later. About one in four lands 600 to 1,000 m away, just beyond the field, and `--near 0` to `--near 1` changes that share. `Graphics.Flashes` makes them softer or hides them (`--flashes soft`). `Weather.Flashed` is raised at each flash with its place and strength, also when it is hidden, so that thunder can follow. `--flash 1` holds one flash still for a picture.
- **Horizon.** `Horizon.cs` makes hills, mountains and a town to the north. The hills stay low to the east and west, where runways point. `TownSize` on `FieldView` and `WorldView` goes from 1, a village, to 6, a big city. The meaning of each number is in the code: one for each stage, recreational to hub. `--town 5` shows one. The same plan is used at every size, so the town grows around what was there.

### Quality levels

`Graphics.cs` has four settings, each Low, Medium, High (the default) or Ultra. They can change at any time, so a settings menu only has to set them. `--quality low` sets all of them.

| Setting | Low | Medium | High | Ultra |
| --- | --- | --- | --- | --- |
| Rain | Few drops, no splashes | About half | Most | All |
| Reflections | Shiny ground only | Lamps are mirrored | Everything, at half size | Everything, at full size |
| Fog | By distance only | Drifting banks, light cones | Same | Same |
| Light | Hard shadows | Soft shadows and corners | Softer shadows | Softest, with bounced light |

A rainy noon at the starter terminal takes 167 draw calls on Low, 228 on Medium and 419 on High. Reflections are the largest part, because they draw the scene twice, and they cost nothing when it is dry.

None of this has been measured on a real graphics card yet.

## How vehicles drive

The simulation moves vehicles along straight lines with square corners. That is all its timing needs, and it keeps a day exactly repeatable. `DrivePath.cs` turns each trip into something a driver could steer, and the game draws that. It never changes the outcome of a day.

- **Turning circles.** Each kind has its own size and tightest turn (guesses, close to real ones): 3.4 m for a bag cart, 7.2 m for a fuel truck, 8.5 m for a fire truck.
- **Room to spare.** A path keeps clear of light poles and parked planes. If a slightly longer one stays another 0.65 m away, the driver takes that.
- **A planned path.** For each trip it tries several hundred ways and takes the best one that touches nothing: back out or make a three-point turn if needed, join the right-hand lane, follow it, turn off, and back in where that is wanted. Light poles, parked planes and stopped vehicles are in the way, and wheels stay on the paving. If every way touches something, it takes the one that gets furthest first. This happens on another processor core, because it can take longer than a frame.
- **Speed.** Vehicles speed up, slow down for bends as a loaded truck would, stop to change gear and keep a gap behind the one ahead. They hurry a little when they fall behind the simulation.
- **Parking.** At the depot each vehicle has its own bay, a few meters from its spot in the simulation. Fire trucks go home by the taxiway and back down their drive. On the way to a fire they may cross the grass.

- **Giving way.** `RightOfWay` decides about twelve times a second. Everyone looks a braking distance ahead along their own path. Where two paths cross, whoever gets there first goes first. Nobody is made to wait for someone who is waiting for them, directly or through others, so vehicles cannot lock each other in.
- **People and planes.** Drivers stop for people on foot and for moving planes. A steady stream of boarding passengers can't hold them for ever: after about 8 seconds (a guess) they edge through at walking pace.

Vehicles can still brush past each other in a tight jam, and people don't step aside for a vehicle that edges through.

## Runways, taxiways and roads

`Paving.cs` keeps a grid of 1 metre squares for each kind of surface. `Fill` paves squares, `Line` and `Number` paint on them, and `End` works out how far every point is from an edge. The ground shader uses that distance to draw shoulders, edge lines and rounded corners, so any shape made of squares looks finished without extra work. Gaps in a taxiway narrower than 30 metres are filled in as a rounded corner.

To look at models without playing:

```
godot --path game res://showroom.tscn -- --shots "a.png;tylero_939@pluto-airways@0@0@0;15:00;-30,12,-30,0,3,0"
```
