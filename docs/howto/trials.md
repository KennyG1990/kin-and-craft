# Writing a trial

A trial starts a server with the mod in a world of its own and reports what the villagers really did. The trials lie in `tests/live`. These rules come from trials that proved nothing, or that found a fault late.

## What it has to show

- **Two people for one thing.** Put two villagers into each trade, and two who want the same tool. The message for the one who comes too late belongs to the feature (#179, #536).
- **Parts in different chests.** Spread the goods for one piece of work, and let time jump while somebody carries them (#537).
- **A stranger's chest.** A new rule about chests gets a chest of a visitor beside the camp, and nobody touches it (#511).
- **Heat and time.** For work that has to be done before something cools or burns out, work out how much time is left, also for a day of 24 minutes, and write it down (#179).
- **Every off switch.** No newcomers, the limit of people reached, no monsters (#679).
- **Nobody idle.** Somebody without work for more than an hour of the game is looked into, also when the trial is about something else (#679).
- It fails when what it should show did not happen.

## Before it runs

- Run it once with the old code, right after it was written. It has to fail there.
- After new code came in, search the trials for what that code took out (#488).
- Build check programs again before their result counts (#679).
- Nobody changes the working copy while a trial waits or runs.

## Long ones

`s.host("fast 4")` lets the server count time four times as fast. A step of the server still is a thirtieth of a second for everybody in
the world, so they walk and work as always. Pauses that the mod counts by the clock of the computer get longer by it. A trial that
measures the pace of the server sets `fast 1` before. `grow.py` and `year.py` go on from a saved
world, a piece at a time. `year.py pace` shows that people do the same at both speeds.

## When it fails

- Read what the people did, then the code. After a second failure at the same place, work out from the code what has to come out before it runs again (#481).
- Each fault gets a card of its own at once.
- When the result is on the card, the files of the trial go. `VILLAGE_KEEP=1` keeps them for a closer look.
