# Game design

You build and run one American airport, from a private airfield to an international hub. Every flight needs its passengers, its bags and its plane ready at the same moment. When one is late, the game shows you why, and fixing it is the fun.

The terminal, the baggage system and the airfield each play differently and have their own depth. A ready-made version of each means nobody has to master all three.

Only the parts listed under [Recreational airfield](#recreational-airfield), [First prototype](#first-prototype) and [Small airport](#small-airport) exist so far. Numbers are starting values, to be changed by playtesting.

## The loop

1. **Plan.** Accept flights and place them in open time slots.
2. **Prepare.** Build, buy vehicles, set how many stations are open. This also works while the airport is running.
3. **Run.** The rush tests the plan. Follow problems to their source.
4. **Review.** A report ranks the day's delays and missed passengers by cause.

Each fix lets the airport take more flights, which exposes the next weak point.

## Rules for every system

- **Every problem explains itself.** A late plane says: waiting for bags, because the sorting room is full, because two flights share it.
- **Every system can run itself.** Ready-made versions and automatic settings do a decent job. Going deeper earns speed, savings or capacity.
- **An open box must never be the best terminal.** Secure areas need walls, people slow down when they can't see where to go, and noise spreads through open space.

## Time and crowds

One game hour lasts 5 real minutes at normal speed. Days are slow, planes are full and crowds are big, so a late-game airport feels alive. A full hub aims for 15,000 people at once.

## The parts of the airport

| Part | How it should feel | Main ideas |
| --- | --- | --- |
| Terminal | Watching crowds find the flaws in your building | Needs, moods, sight lines, comfort. The airport runs every shop itself |
| Security | A trade between safety, speed and cost | Strictness, equipment, sealed zones. Run under an invented agency |
| Baggage | A tidy automation puzzle | Grows in steps: by hand, one belt, screening, tag sorting, early-bag storage |
| Airfield | Movement and timing | Runway and taxiway layout matters. Controllers direct planes automatically |
| Vehicles | A shared fleet | Fuel trucks, carts, tugs, buses, fire trucks, snowplows. Dispatch is automatic |
| Emergencies | Safety net and limit on growth | Fire cover, response times, routes that must stay clear |
| Airlines | Your main customers | Invented airlines offer routes. On-time flights build trust |
| Staff | Simple | Assigned to a station or a zone. No shifts |

People stuck in a security line miss their flight. The plane holds its doors for up to 10 game minutes if they are close, then goes.

Attacks and other threats are planned as serious events, seen from above and without gore, with a setting to turn them off. Attackers will have no real-world cause, and nobody's looks or background will ever hint at guilt.

Floors will have no fixed limit. Departures and arrivals are areas like any other, so they can be stacked once floors are unlocked. The challenge is making each easy to reach.

Private terminals are the first place where players design a building. They pay for its size, divide it with free walls, say what each closed-off part is for, choose floors and furnish it. Bigger rooms hold more guests and a packed one is less comfortable, but size alone never keeps adding comfort: a private room has one step, from enough space to spacious. Each comfort level is a short list of what guests expect, and any shape that has it counts. A terminal is meant to grow part by part over the whole campaign and not to be replaced at each stage, so extending it never closes it.

Decoration gives only a small comfort edge. Deep decoration tools come late in development.

## Modes

- **Campaign:** one airport grows through six stages: recreational airfield, executive, regional, national, international, hub. Only the first has been rebuilt so far.
- **Sandbox:** the same simulation with switches for money, unlocks, weather and threats.
- **Possible later:** city challenges, directing planes by hand, linking several airports.

The setting is several imaginary American cities, each with its own climate.

## First prototype

One small regional airport: one runway, a fixed taxiway, four stands and a terminal you draw.

| Question | Passes if |
| --- | --- |
| Is it fun? | The player wants to replay the same day to beat their last result |
| Do problems explain themselves? | The player can name the cause of a late plane within a few clicks |
| Does layout matter? | A thoughtful terminal clearly beats an open box with the same equipment |
| Does the time scale feel right? | Walking and turnarounds look natural at normal speed |
| Does it run well? | 10,000 people with full lighting hold 60 frames a second on a good gaming PC. Passed in the crowd test, see [measured performance](architecture.md#measured-performance) |

## Recreational airfield

The first campaign stage: people who fly for fun, by themselves or with friends. Every number is a guess until people have played it, and all of them are in `sim/Field/FieldTuning.cs` or the data files.

| Part | How it works now |
| --- | --- |
| Start | A 360 metre dirt strip, four grass tie-downs, a shed, a fuel pump, two based pilots, one builder truck and $6,000 |
| Requests | Locals ask to fly and come back, visitors ask to land and leave, sometimes for several days or nights. Approve, decline, or suggest another time. Requests come one after the other, with a small rush in the morning. Declining in time is free. Not answering costs goodwill. A request further ahead leaves more time to answer, up to four hours. About half the pilots mind one thing more than the rest: when they land, when they leave, or how long they stay. The card says so in gold, and moving the other times is easier |
| Placing things | Previews use the real model and snap to the nearest place that touches a taxiway or road, turning by themselves unless the player turned them. Dragging places a whole row. Green fits, yellow fits but can't be used yet, red doesn't fit, blue is ordered. Roads and taxiways follow the path the mouse takes. Dragging back takes that part away, wobbles are smoothed out, and Shift keeps the line straight. Drawing a taxiway says how much sooner it frees the runway |
| How building feels | Clean and quiet until touched. A dragged area stretches like something real: its edges spring to each tile, lean toward the mouse and show their lengths, and rooms raise their walls. Letting go sends a ring of light through it, and a refusal shakes it. Panels slide and fade in under a quarter of a second, and nothing makes the player wait. White marks what is chosen, green fits, yellow is unfinished, red is refused and blue is ordered |
| Scheduling | Fitting flights together is the puzzle of the early game. Requests and bookings are bars on a timeline. Drag any of them, one half of a trip or both, then ask the pilot. The further from what they wanted, the likelier a no. A no never costs a flight that was booked |
| Quiet spells | In daylight, somebody asks for something after 75 minutes without a request, if it can be met |
| Runway | One plane at a time. Without a taxiway a plane rolls back along the runway and blocks it. A taxiway further along frees it sooner |
| Money | Landing fees, fuel and nights of visitor parking pay at once. Rent, wages and upkeep settle at midnight. There is no takeoff fee |
| Leases | A small hangar costs $1,150 and brings in $130 to $200 a day. Tie-downs bring in $50 to $80, a quarter more for bigger planes. A visitor pays $70 a night. Leases run ten days, renewed by itself if the pilot is happy. A waiting list forms as goodwill grows. Every leased spot is one fewer for visitors |
| Sharing tie-downs | Two visitors can use one tie-down after each other. With 20 minutes between them there is time to spare. Closer is allowed, with a warning: if the first plane is late, the next one circles until the spot is empty, and after 5 minutes that costs goodwill, more with every minute. It never lands to wait on a taxiway, so the two can't block each other. Visits that overlap can't be booked. A visitor who hasn't landed yet can be dragged to another spot in the schedule. A spot that is still being built can be booked too, at the same risk |
| Weather | Strong wind keeps small planes on the ground, fog holds up landings until the runway has a landing beam, and rain means more time between landings. The schedule shows today's and tomorrow's. Flights wait and are never lost, and moving them in time costs nothing. Thunderstorms are off, and meant as a sandbox option |
| Goodwill | One number for the whole airfield. Flights without long waits raise it. Waits, broken promises and ignored requests lower it |
| Building | Paid when ordered, half back when removed. Moving is free but takes time. Trucks drive to the job, two builders each, with a limit per job. For work in the shed the truck parks outside and the crew walks in |
| Runway work | Draw a dirt or a paved runway, lengthen one, or pave a dirt one. Lengthening, paving and runway lights only happen while the runway is closed: at night, or by day if the player closes it. The game lists every booked flight a closure would hit, before it closes |
| Front desk | Built in the shed. The person there approves requests that clash with nothing the moment they come in, for locals, visitors or both. Only the ones that need a decision show up |
| Finishing the stage | Goodwill 65, 130 landings and takeoffs, four leased hangars, someone at the desk and 450 paved metres |

## Small airport

The first two campaign stages of the version before the recreational airfield, built after the prototype. Every number here is a guess until people have played it.

| Part | How it works now |
| --- | --- |
| Private airfield | Two stands, a short runway and an office. Local pilots and small charters are the only customers. No security or check-in |
| Becoming regional | Trust from the pilots, 20 flights handled, a long runway, fire trucks that reach the runway in time, a secure terminal and an inspection fee |
| Offers | Each names a plane, city, time, fee, length and on-time target. The player may ask for one change: more money, another time or a longer contract. Asking for money can end the talks |
| Contracts | Fly every day at the same time and renew themselves if enough flights left on time |
| Time | The clock always runs, with a pause and 1×, 3×, 10× and 20×. A fifth speed, 100×, is offered only while nobody is there, and drops back when something happens. When somebody needs an answer, or a jet can't leave, the clock drops to 1× by itself and goes back afterwards. That can be turned off. No hours are skipped |
| Building | Everything can be planned while paused, shown in blue, and gets built once the clock runs |
| Trust | Each airline has its own. Late planes, lost bags and passengers left behind cost it. Reputation is the average, and the biggest airline waits for a good one |
| Money | Fees per passenger, landing, fuel, parking and food, paid as each flight leaves, against staff, upkeep, delays and loan interest. Buildings sell for their full price |
| Grants | Paid goals. The reward comes as soon as the goal is met, and selling what a grant paid for means paying it back |
| Airport title | The player picks what follows the name from a list and can change it at any time. Municipal and Field are there from the start. Executive unlocks when the first private jet lands, Regional when the airport opens to airlines, and International once customs exists, which it does not yet. A title is only a name and changes nothing else |
| Going broke | After three days in debt the city steps in once, for a share of later income. The second time, the airport closes |
| Emergencies | At most one a day, only once airlines fly: an engine fire on the runway or a fuel spill at a stand. The runway or stand stays shut until trucks deal with it |

## Planes and names

Planes use real shapes, sizes, seat counts and turnaround times, because those differences make gates and runways interesting. Makers, model names and paint are invented. The United States and the FAA stay real, without the FAA's seal or any suggestion that it endorses the game.

## Modding

Plane types already live in a data file. Other definitions should move to data files where that is easy, so that players can change them later. Modding must not slow down the main game.

## Left out on purpose

Flying planes or driving vehicles by hand. Real airlines, airports and liveries. Outside shop owners. Crew schedules. Ticket pricing. Stock deliveries, spare parts and aircraft repair. Customs forms and other paperwork. Multiplayer, consoles, phones and browsers.
