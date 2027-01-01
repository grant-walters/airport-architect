# Trial: booking inside time ranges

Status: version 1, built and measured with automatic players. Nobody has judged yet whether it is fun. It is a separate trial, and the normal game still uses fixed times.

**Try it:** New airport > Scenarios > "Trial: time ranges". "The same field, today's scheduling" is the same airfield, pilots and money with fixed times, to compare. Or `godot --path game -- --play ranges`. Numbers are in `sim/Field/RangeTuning.cs`, the rules in `sim/Field/Ranges.cs`, the board in `game/scripts/FieldBoard.cs`.

## The question

In the normal game a pilot asks for an exact time. If it doesn't fit, you suggest another and hope for a yes. Once the tie-downs are full, most of the late day is spent declining. Would it be better if a pilot named a **range** ("land between 9:00 and 11:30, stay 2 hours"), and booked visits could still slide inside theirs? Then a full field would be a puzzle instead of a list of refusals.

## The rules

| Part | How it works |
| --- | --- |
| Range | Any landing time inside it is a yes. How long the visitor stays never changes |
| Sliding | Drop a visit where there is no room, and the others slide aside inside their own ranges. You see where they go before you let go. If it can't be done, it says who is in the way |
| Best time | About 60% of visitors have one, marked with a star. Landing within 10 minutes of it pays half the landing fee on top |
| Outside the range | A new request can go up to an hour outside it, for half the landing fee. That time is then final |
| Fixed | Half an hour before landing, a visit can only change its tie-down |
| Planning tomorrow | 70% of visitors ask the day before, in the afternoon, and wait until 20:00. Whoever doesn't fit goes elsewhere. That costs no goodwill and no clicks |
| Running late | About one visitor in five calls 40 minutes before landing to say they are 20 to 60 minutes late. If that breaks the plan, an alert says who is in whose way |
| Drop-ins | Some visitors are in the air nearby already. They pay a double landing fee and want an answer soon |
| Locals | The front desk books them, so the board is only about visitors |

An airline won't work like this. The idea is that single visits in ranges belong to the small airfield, and that airlines later bring routines that repeat every day. For that reason repeating visits are left out of this trial.

## What was measured

Automatic players, 12 starts of 3 days each, with three tie-downs for visitors. Averages for one day. Income is landing fees, fuel and overnight parking, with locals included. `SimRunner -- ranges` prints the whole table.

| How it plays | Visitors who ask | Taken | Income |
| --- | --- | --- | --- |
| Fixed times, as in the normal game | 13.5 | 8.3 | $2,623 |
| Ranges, never moving a booked visit | 20.0 | 10.9 | $3,106 |
| Ranges, sliding others aside, in the order they ask | 19.9 | 13.1 | $3,502 |
| Ranges, sliding, shortest stays first | 20.1 | 15.1 | $3,752 |
| Ranges, sliding, most money for its time first | 19.9 | 13.6 | $3,818 |

- **Sliding is worth it.** It takes about a fifth more visitors than never moving anyone.
- **The order matters more than the exact spot.** "Short stays first, best time if it's free, slide the rest" does as well as the more careful ways that were tried. That is a simple rule, so the puzzle may get old once a player finds it. People might find better plans than these players do.
- **It isn't fiddly by count:** about 14 drags a day, and about five visits slide aside. Most of it happens in one sitting in the evening.
- **The late day is different, not fuller.** After 14:30 there is less than one new request for today, where fixed times bring 3.4. The afternoon is for planning tomorrow.
- **Broken plans are rare and cheap.** About one a day, and the automatic player could nearly always repair it. Ignoring them costs about one point of goodwill a day and hardly any money.

## Known limits

- It earns 20 to 45% more than fixed times, mostly because more visitors ask. Prices would have to be set again if it became the normal game.
- The first morning is easy: with sliding, everyone may fit. Later days are fuller.
- Only the first stage has it. Private jets and the executive stage aren't adapted.
- The sky is always clear in the trial, in both versions.
- Airports from this trial can't be opened in builds without it.
- All numbers are guesses, and no person has played it yet.

## Questions for whoever plays it

1. Was filling the board fun, and still on the third evening?
2. Did you decide who gets in, or just put everyone in the first gap?
3. Did sliding others aside feel clever or fiddly?
4. Was the day itself too quiet after the plan was made?
5. Did a late visitor make the day more interesting, or was it only a chore?
