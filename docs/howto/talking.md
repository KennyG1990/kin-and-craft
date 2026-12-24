# Talking to villagers

Right click a villager. Click on a reply, or press its number. What you can say depends on who it is.

Somebody who is talking with you does not walk away to begin their own work. They wait until you say goodbye.

## Found a village

Put down a bed. Leave room to stand beside its head. Then talk to a villager and choose "I am founding a village here."
The village begins as soon as you both agree. Its middle is where you stood when you asked, on solid ground that nobody
else has claimed. Its name comes from the world, so the same world always gives the same one.

A village cannot be moved, so ask in the place where you want it. The middles of two villages are at least 128 blocks
apart. Somebody whom you meet that far from every village can begin the next one with you.

## Hire somebody

| You say | They get |
| --- | --- |
| "Would you live here and work as a baker?" | A home and work, for good |
| "Would you live here? You would not have to work." | Only a home |

They think it over and answer. If they agree, they say which bed they would take. It lights up. Then you decide:

- **"Agreed. Welcome!"** They move in.
- **"I would rather give you another bed."** They name the next one.
- **"I have changed my mind."** Nothing happens. The same if you say nothing for two minutes.

A bed right beside you comes first, so stand beside the one you mean. After that they name the closest one in a closed
room, and then the ones in the open. A villager cannot know which bed is your own, so tell the village with
[Nobody may use it](rooms.md) which room is yours.

Somebody very tired agrees too, and rests before they begin. If somebody says no, ask them again later.

## Ask for work

"Could you bake some bread?" is one order. The villager begins, tells you what they get first or who they wait for, or
says what is missing. If they are still busy or too tired, they do it afterwards. They also
[choose work themselves](own-work.md).

A builder can be asked for a [house](houses.md). You choose the plan and show them the place.

## Send somebody away

Choose "I would like you to leave the village", and confirm it. Their bed and their workplace are free again.

## Good to know

- Only the owner of the village sees these replies.
- For one shift or one day, use "Talk about an agreement" below the conversation. The [commands](village-agreement.md)
  still work, too.
- Whether they accept is decided by the simulation. The mod finds the bed and carries out what you agreed.

## Trying it in the game

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/talk.py run/local-01/engine
```
