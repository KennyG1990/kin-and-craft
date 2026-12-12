# Native resident appearance

[Village #162](https://github.com/KennyG1990/vs-live/issues/162) ·
[Appearance #238](https://github.com/KennyG1990/vs-live/issues/238) ·
[Compiler #239](https://github.com/KennyG1990/vs-live/issues/239)

The village sample uses the installed Survival mod's `EntityDressedHumanoid`.
Nell uses the female villager shape and accessory pool. Orin uses the male pool.
The server draws a set of face, hair, clothing and accessory options for each entity.
The game stores the selections in `outfitslots` and `outfitcodes` and synchronizes
them to clients. A native outfit version change can cause a new draw. Individual
pieces can repeat. A mask can obscure a face.

The resident's identity, memory, occupation and work order stay on the same entity.
Two residents spawned from Nell's definition have independent identities and
appearances but share her name and biography. The appearance system supplies
neither a new biography nor a name. The sample uses only asset references.

## Local check

With the game lock and a fresh disposable folder under `run/paired`, run
`scripts/harness/paired/world.py <folder> start`, then
`scripts/harness/paired/outfits.py <folder> start`. The test adds a reader mod
to compare the server and client. Save and reopen the same test world. Run
`outfits.py <folder> compare`, then `outfits.py <folder> crowd`. The latter adds
two more botanists, saves, reopens and records a front view and the selected
parts for all four residents. Run crowd last because the mill and dialogue
checks expect one resident of each name.

For the separate semantic rewind check, launch both processes with the same
fresh `VILLAGE_SOCIETY_HOME` under `run/timeline237` containing only the pinned
engine folder, and set `VILLAGE_SEMANTIC=1`. With Player2 authorization, use
`timeline.py <folder>` between start and compare. It keeps both stopped game
databases and exercises a rewind while retaining the later simulation database.
