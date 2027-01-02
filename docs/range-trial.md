# Trial: booking inside time ranges

Status: version 2. Measured with automatic players, tested and reviewed by others than its author, and changed after that. Nobody has judged yet whether it is fun. It is a separate trial, and the normal game still uses fixed times.

**Try it:** New airport > Scenarios > "Trial: time ranges". "The same field, today's scheduling" is the same airfield, pilots and money with fixed times, to compare. Or `godot --path game -- --play ranges`. Numbers are in `sim/Field/RangeTuning.cs`, the rules in `sim/Field/Ranges.cs`, the board in `game/scripts/FieldBoard.cs`.

## The question

In the normal game a pilot asks for an exact time. If it doesn't fit, you suggest another and hope for a yes. Once the tie-downs are full, most of the late day is spent declining. Would it be better if a pilot named a **range** ("land between 9:00 and 11:30, stay 2 hours"), and booked visits could still slide inside theirs? Then a full field would be a puzzle instead of a list of refusals.

## The rules

| Part | How it works |
| --- | --- |
| Range | Any landing time inside it is a yes. How long the visitor stays never changes |
| Sliding | Drop a visit where there is no room, and the others slide aside inside their own ranges. You see where they go before you let go. If it can't be done, it says who is in the way |
| Best time | About 60% of visitors have one, marked with a star. Landing within 10 minutes of it pays half the landing fee on top |
| Outside the range | A new request can go up to an hour outside it, for half the landing fee. That time is then final, apart from taking the booking back while tomorrow is being planned |
| Fixed | Half an hour before landing, a visit can only change its tie-down |
| Staying the night | About 15% do. They come late in the day and leave in the morning, so they use hours that few others want. Marked with a moon |
| Planning tomorrow | Half the visitors ask the day before, in the afternoon, and wait until 20:00. Whoever doesn't fit goes elsewhere. That costs no goodwill and no clicks |
| Running late | About one visitor in five calls 40 minutes before landing to say they are 20 to 60 minutes late. If that breaks the plan, an alert says who is in whose way |
| Drop-ins | Some visitors are in the air nearby already. They pay a double landing fee and want an answer soon |
| Locals | The front desk books them when it can. The board only shows visitors |
| Three tie-downs | You can't build more in this trial, and the stage doesn't end |

An airline won't work like this. The idea is that single visits in ranges belong to the small airfield, and that airlines later bring routines that repeat every day. For that reason repeating visits are left out of this trial.

## What was measured

Automatic players, 16 starts of 3 days each, with three tie-downs for visitors. Averages for one day. Income is landing fees, fuel and overnight parking, with locals included. `SimRunner -- ranges 16 3` prints the whole table.

| How it plays | Visitors who ask | Taken | Income |
| --- | --- | --- | --- |
| Fixed times, as in the normal game | 13.5 | 8.4 | $2,651 |
| Ranges, never moving a booked visit | 18.8 | 11.0 | $3,086 |
| Ranges, sliding others aside, in the order they ask | 18.8 | 13.8 | $3,664 |
| Ranges, sliding, shortest stays first | 19.1 | 14.1 | $3,740 |
| Ranges, sliding, most money for its time first | 19.0 | 13.9 | $3,832 |

- **Sliding is worth it.** It takes about a quarter more visitors than never moving anyone.
- **Who goes first hardly matters.** Working down the list from top to bottom earns within about 7% of the best rule found. A player that tried thousands of plans each evening did no better than the simple rules. So it's pleasant tidying more than a hard puzzle. Fewer tie-downs, longer stays and narrower ranges were tried, and none of them made it much deeper.
- **More tie-downs solve it.** With six, nearly everyone fits. In a real game a tie-down costs $300, so the puzzle would last only until a player builds a few.
- **It isn't fiddly by count:** about 14 drags a day, 9 of them in one sitting in the evening, and three or four visits slide aside.
- **The day is quieter than with fixed times.** About 9 things a day need an answer, against 15. The longest wait on a typical day is about 4 hours of game time, which is 6 to 7 minutes at 3×.
- **The late day isn't solved.** After 14:30 about 1.6 visitors a day still ask for today, and only four in ten get in, because the board is full by then. They cost no goodwill.
- **Broken plans are rare and cheap.** Somebody late breaks the plan a little less than once a day, and a bit over half of those can be put right.

## Known limits

- It earns 15 to 45% more than fixed times, mostly because more visitors ask. Prices would have to be set again if it became the normal game.
- Only the first stage has it. Private jets and the executive stage aren't adapted.
- The sky is always clear in the trial, in both versions.
- Airports from this trial can't be opened in builds without it.
- All numbers are guesses, and no person has played it yet.

## Questions for whoever plays it

1. Was filling the board fun, and still on the third evening?
2. Did you think about who gets in, or just put everyone in the first gap?
3. Did sliding others aside feel clever or fiddly?
4. Was the day itself too quiet after the plan was made?
5. Did a late visitor make the day more interesting, or was it only a chore?
