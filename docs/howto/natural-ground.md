# Trying a village on natural ground

Most trials play on flat ground. This one plays in a world that the game made, with hills, trees and stones:

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/country.py run/local-01/engine
```

The world and the place are the same every time. Seven beds and seven workplaces stand on the nearest natural
ground where they fit. Nothing is levelled. Only plants make room, and the potter gets a pit. Seven villagers with
six trades each choose a workplace and work until everyone has delivered. The wood cutter fells a tree that grew there.

- `look` at the end shows the land and the places, and nobody comes.
- `here` settles where the game puts the player. That is somewhere else each time, so it may not have what a village
  needs. Then the trial says what is missing.

A place has to make sense: a wood cutter needs a tree of at most 32 logs within 40 blocks, and a pit needs level
ground all around it. Without that, the villager would say that they have no workplace, and rightly so.

What a village needs from the ground is described in [workplaces.md](workplaces.md).
