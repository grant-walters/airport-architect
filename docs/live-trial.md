# Trial: directing planes live

Status: version 2. Audited by someone other than its author, changed after that, built and measured with automatic players. Nobody has judged yet whether it is fun. It is a separate trial, not part of the normal game.

**Try it:** New airport > Scenarios > "Trial: direct planes live". "The same field, with a timetable" is the same airfield, pilots and money run the usual way, to compare. Or `godot --path game -- --play live`. Numbers are in `sim/Field/LiveTuning.cs`, the rules in `sim/Field/Live.cs`.

## The question

In the first stage players book flights into fixed times on a timetable. Small airfields don't work like that: pilots turn up, call on the radio and get sorted out on the spot. Would it be more fun to direct landings, takeoffs and taxiing live, until a control tower takes over and timetables come in with the airlines?

The conflict to solve: keep the real-looking pace of planes, people and cars and the length of the day, and still have days busy enough to be worth directing, without the money getting out of hand.

## What the research says

**Real airfields**
- Training flights are a large part of small-airfield traffic. "Local" flying, mostly practice, is about half of all movements across 13 general aviation airports around Kansas City, 50 to 57% at St. Cloud, and 67% at Bend, most of it flight training. At a few it is only a quarter to a third.
- A touch-and-go counts as a landing and a takeoff, keeps the runway for a moment only, and pays little: many American airfields charge nothing, those that do mostly between $7 and $25, or a quarter to half of the normal fee.
- Traffic comes in waves. One airport has 26% of its day between 10 and 12, and the busiest hour is usually 9 to 13% of the day.
- Planes fly a fixed rectangle beside the runway (the circuit). Controllers make room with few tools: who goes first, "extend downwind" (fly on before turning in), "go around", and holding a plane short of the runway.
- Controllers make more mistakes with too little traffic than with a healthy load. Boredom is as real a risk as overload.

**Games**
- Flight Control and Mini Airways are loved for a simple action with rising pressure. The main complaint about both is a slow start with too few planes ("one departure and one arrival at a time"), and both needed a fast-forward button.
- Dave the Diver, Dome Keeper and Pikmin alternate a tense phase against the clock with a calm one. The change of pace is what keeps both fresh. A Pikmin day is about 15 minutes.
- Serving games such as Overcooked are fun because there is always slightly more to do than hands to do it, and because waiting for one thing leaves time for another.

## The answer we want to test

**Separate traffic from income, and bunch it.** The clock stays at 5 real seconds a game minute at 1×. Paying flights stay at today's number and today's prices. Student pilots fill the gaps, pay $10 a landing, and come in two waves, morning and late afternoon. At 3× a wave brings something to decide about every twelve seconds. Midday and night are quiet, run themselves and are for building.

| | Today | Trial |
| --- | --- | --- |
| Paying landings and takeoffs a day | about 32 | about 27 |
| Student touch-and-goes | 0 | about 45 |
| Runway events in a busy hour | 4 to 5 | about 10 |
| Waves | mild | 8:00 to 11:00 and 14:30 to 17:30 |

## The loop

**One plane.** A plane calls. You look at the circuit and the taxiway and decide who goes next. You click it, and see within seconds whether the gap was big enough.

**One wave.** Traffic builds up, peaks and clears. Each wave shows you what your layout can't cope with: the exit that is too far down, the taxiway where a waiting plane blocks a landed one.

**One day.** Wave, build at midday, wave, see the day's results, build overnight.

### What the player does

Two actions, the same everywhere: **clear** (left click) and **wait** (right click), on the plane itself, on the picture of the circuit, or on its card.

| Plane | Clear | Wait |
| --- | --- | --- |
| Flying the circuit | Turn in and land | Fly on, then one more lap |
| At the runway | Take off | Hold |
| Ready at its parking place, when setting off would block a landed plane | Taxi now | Stay there |

- **Only real choices ask.** A pilot with the runway to himself goes by himself. Two that want it at once both ask, and one order settles the pair: the other fits in behind.
- **You are taken at your word.** A plane cleared too close behind another has to go around. So clearing everybody at once is a bad plan.
- **A lap is dearer than a hold.** Sending a plane in the air round again costs it a whole lap, holding one on the ground costs minutes.
- **The ground matters.** A plane standing at the runway can block the way off for one that lands. A second taxiway off the runway, clear of the line, cures it.
- **Patience differs.** Students hardly mind. Some visitors are low on fuel. A first solo needs the runway longer.

### What happens if you do nothing

Nobody crashes or gets stuck. A plane in the air flies another lap and then lands itself. One on the ground takes the next gap. That costs time. The first lap is free, and after that waiting costs goodwill.

### Choosing how busy it gets

A **Students** setting, 0 to 3 at once. More means more money and a harder job. Students don't count toward the stage's goal, and give at most 2 goodwill a day.

### What is left of planning

Overnight guests still ask ahead, because they need a place. A strip under the circuit shows how much traffic is expected in each half hour, without names or exact times, so you know when to build.

### Fast forward

Any speed can be used at any time. The clock drops to 3× from a moment before two planes meet until five calm game minutes later, and then goes back. When everybody is down for the day it stops, shows the results, and offers to skip to the morning. Orders can be given while paused.

## How we will judge it, decided before measuring

Automatic players run whole days: one that judges gaps, one that says "go" to everybody at once, one that never answers.

1. In a wave, a decision every 6 to 15 seconds at 3×. No gap over 45 seconds.
2. Outside waves, at least 80% of the time can run at 20×.
3. A day takes 12 to 25 real minutes without building.
4. Skill counts: the one that judges gaps keeps planes waiting at least 30% less than either of the others.
5. A better layout counts: a second exit cuts waiting clearly.
6. Income a day within 15% of today's game.
7. Nobody stuck, nobody touching, in 30 simulated days.

8. Added by the audit: judging gaps must also beat plain "first come, first served" by 15%, or the decisions aren't real.

## What the audit changed

The audit found the idea worth a trial, but not as first written. Main changes: a fourth automatic player that simply goes in order; only choices between two planes count and ask; students stopped counting toward goals; the first lap became free; a clear first choice at 7:00; the clock slows ahead of time rather than at the last second; taxiing is automatic unless it gets in the way; and a timetable version of the same field to compare with. It also corrected this document: the usual game has about 30 paying flights a day, not 40.

## Results

16 starts, 3 days each, three students at once. `dotnet run --project tools/SimRunner -c Release -- live 16 3`. Waiting is weighted by how much each plane minds.

| A day | Judges gaps | In order | Clears everybody | Never answers | Timetable |
| --- | --- | --- | --- | --- | --- |
| Paying flights | 27 | 27 | 24 | 25 | 32 |
| Decisions | 43 | 48 | | 0 | 18 |
| Typical gap between decisions in a wave, at 3× | 12 s | 12 s | | | 55 s |
| 19 of 20 gaps are under | 47 s | 54 s | | | 213 s |
| Go-arounds | 2 | 2 | 53 | 4 | |
| Waiting, weighted | 406 | 594 | 557 | 898 | |
| Goodwill | +4.4 | +1.6 | -1.8 | -8.0 | +6.9 |
| Landing fees and fuel | $3,072 | $3,084 | $2,578 | $2,633 | $2,887 |
| Real minutes | 12 | 12 | 4 | 13 | 5 |

Against the list above:

1. **Nearly met.** A decision about every 12 seconds, but one gap in twenty is longer than 47.
2. **Met.** 83% of the time outside waves can run at 20×.
3. **Barely met**, at 12 minutes. A person who builds or thinks takes longer.
4. **Nearly met.** 55% less waiting than never answering, 27% less than clearing everybody, where 30% was the goal.
5. **Met.** With only one way off the runway, waiting is about 70% worse and there are ten times as many go-arounds.
6. **Met.** 6% more than the same field with a timetable.
7. **Met** in the runs made.
8. **Met.** 32% less waiting than going in order.

**What this says plainly:** today's number of flights alone is too few to direct. With one student there are about 15 decisions a day, with none only a handful. The students make the game. With three there is enough to do, and doing it well makes a difference. Whether that difference *feels* like choosing is something only a person can say.

## Questions for a person who played a day

- In the second wave, were you choosing between planes, or just clicking them in order?
- Did you want to play the next day?
- Did you fast forward because nothing needed you, or because you were bored?
- Did you miss fitting flights into the timetable?

## Known risks
- Clicking "go" on every plane could become routine.
- It competes with building for attention.
- A day gets shorter in real time, so money per real hour rises even if money per day doesn't.
- The part players like today, fitting flights into a timetable, is gone from this stage.
