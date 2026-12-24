# Look for somebody with a hiring board

People come to a village by themselves, by what it [lacks](first-evening.md#who-comes-and-how-many). With a hiring board you
say whom you want instead: a smith who is a man and a night owl, or anybody who is quick. Nothing is typed. The handbook of
the game has the short version: *Villages: The hiring board*.

## Put it up

Make one from six planks and two sticks, or from six pieces of firewood and two sticks: two rows of three, and a stick under
each side. It is two blocks high and looks at you. Put it up in your village, where people can walk to it.

Right click it to read it. Everybody can, also on claimed land. The founder and the [helpers](server.md#who-can-do-what) can change the notices.

## Write a notice

| Pick | From |
| --- | --- |
| Trade | Builder, wood cutter, cook, potter, smith, baker, glassmaker, or any |
| Man or woman | Either one, or it does not matter |
| What they are like | The [traits](villagers.md) that people have, how much they know of their trade, how they learn and what they believe in. Up to four |
| What they are not | The same list, up to four |
| How many | One to five |

Below that you read how long it should take. A trade alone takes a few hours, a night owl more than half a day, and nobody
takes more than two days. When it says "There is nobody like that", you have asked for something that nobody is, such as an
early riser who is a night owl. *Put it up* puts it on the board. A village can have six notices at once.

## Hire whoever comes

Somebody who fits walks to the board, and the chat says so. Talk to them: "I read the notice on your board. You look for this:
smith, night owl. Here I am." [Hire them](first-evening.md#3-hire-them) as you would anybody else. The notice counts one
less, and is gone when nobody is missing any more.

If you do not hire them they go on after three days, and somebody else reads the notice. No more than two wait at the same
time because of notices. Others who look for a home still come by themselves.

## Good to know

- `/villagepact newcomer off` keeps everybody else away. Whoever the board looks for still comes.
- Without a board that stands, nobody reads the notices. They are kept, and are on the next board that you put up.
- A village can have several boards. All of them show the same notices.
- An admin can enter `/villagepact newcomer call`, and the next one that the board looks for is on the way.
- They come by day, while a player is within 128 blocks of the middle, and as long as the server allows more villagers.
- The traits come from `villagertraits.json`. A trait that you add there is on the board as well. When you take
  one off, the notices that asked for it come down.
- Guards and soldiers are not on the list, because [there is no such work yet](https://github.com/KennyG1990/vs-villagers/issues/207).

## Check it

```powershell
python -B tests/live/board.py <folder with SocietySim.Cli.dll>
python -B tests/live/notices.py <folder with SocietySim.Cli.exe>
```

The first one starts a server and has somebody come for a notice. The second one uses the window with the mouse, in the
[editor](../../README.md#development-setup).
