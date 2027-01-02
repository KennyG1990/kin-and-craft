# Put out a release candidate

A candidate is a version that somebody can install on a server and play. It goes out as a pre-release on GitHub.

1. The version in `Villagers/modinfo.json` goes up, and everything is committed.
2. All tests that need no game pass, and so do the small checks `tests/*_check.py`: `python -B tests/offline.py <build> <engine> <older engine>` runs every one, and its last line says PASS. It reads the groups out of the test program, so a new one is never left out. One of them, `village_check.py`, makes sure that people act by themselves in every village (#892).
3. Every trial that the change touches passes with this exact code: on a server, and in the game of a player when it changes what a player sees.
4. A fresh camp with a guard lives in the game of a player from one morning to the next, with this exact code. Some faults only show there: a server never draws anything (#687). A village that a player founded lives on a server for as long (`tests/live/ownvillage.py`), because it is played as often as a camp is watched.
5. Open a pull request to `main`. While a test or a finding is open it is a draft and says which one. Somebody other than the author reads it, the findings are mended, and it contains the current `main`. Only when it is cleared at that commit is it merged.
6. Build the file with `scripts/package.py` from `main`, and put it out with notes that say what is new, what is corrected, what is still open, what it needs and whether older worlds are safe. No draft release stays behind.
7. When a fault turns up that ends the game or damages a world, the candidate gets a warning at the top of its notes, and a corrected one comes before anything else.
