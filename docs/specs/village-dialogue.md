# Village conversations grounded in Society Sim

[Village #162](https://github.com/KennyG1990/vs-live/issues/162) · [Dialogue #223](https://github.com/KennyG1990/vs-live/issues/223) · [Desktop API](https://github.com/KennyG1990/vs-live/wiki/Player2-API)

## Local development

Use a private, disposable single-player world. Build the [reviewed Society Sim revision](https://github.com/KennyG1990/society-sim/tree/83e6f12e8c97c0f393980e212c6877f3f41cab54) from a clean checkout with the .NET 10 SDK. Hold the build and game locks for the corresponding steps. In PowerShell 7, from vs-live, choose a fresh output directory.

```powershell
. ./scripts/village-sim.ps1 -Source G:/DEV_ENV/projects/society-sim -Output run/village-host -Semantic
& ./bin/VsLive.Editor.exe
```

For a later launch, point the editor at the **same** home so it sees the same databases.

```powershell
$env:VILLAGE_SOCIETY_HOME = (Resolve-Path run/village-host).Path
$env:VILLAGE_SEMANTIC = '1'
& ./bin/VsLive.Editor.exe
```

The home contains an executable. Use only a trusted local build. No account keys belong in that directory. Open the Villagers sample, place Orin and Nell and [run a mill shift](village-work.md). Enter `.villageai` and then `.villagetalk Orin Which cereal did you process at the mill?` Stand within twelve blocks. Ask Nell the same question. Compare the replies, retrieval modes and outcomes after Stop and Play.

## Data and cost

The client sends one attributed health check when the world is ready and repeats it every minute. A question can send the question and eligible fictional evidence to Player2 for one embedding batch and up to two chat completions. These may use a cloud model and incur charges. Omit `-Semantic` or use `VILLAGE_SEMANTIC=0` for local keyword retrieval. Chat still uses Player2. The pinned semantic provider requires the desktop app on 4315. On another port, chat uses the discovered port and retrieval stays local.

The server saves each completed milling receipt on the resident. At conversation time, the client replays confirmed receipts into a world-specific Society Sim database under `worlds/<save hash>/world.sim`. Keep this file and its manifest together. The engine binds the saved identity, applies witness, listener and time filters, and checks repeated receipt IDs. It saves the persona, opinion and observations before learning the temporary activity. Neither the conversation nor generated prose becomes a witnessed fact.

[Society Sim](https://github.com/KennyG1990/society-sim/blob/83e6f12e8c97c0f393980e212c6877f3f41cab54/docs/baseline-dialogue.md) ranks evidence and compiles the spoken turn. The client submits its messages to Player2. The same engine session resolves the proposed answer, supplies review messages if needed and checks the returned quotation. Only the final text is eligible for local display. Moving away or changing the evidence invalidates a pending turn. A failure never authorizes a world action.

## Limits

If two nearby residents share a name, face one in first person and use
`.villagetalk @ What did you rescue from your garden?` The game checks the
line of sight when you ask. It shows the selected resident number locally.
Looking elsewhere while waiting does not redirect the conversation.

This development adapter opens one engine process per question. It does not keep a continuous simulation running. Time currently counts the speaker's completed mill orders. Rewinding a save hides later orders. A conflicting reuse of an order ID stops dialogue. This is not an atomic pair of the two save files. The earlier [paired fixture](village-checkpoints.md) is a separate integration test. Older residents with missing history cannot supply it. The adapter declines incomplete histories and histories over 4,096 jobs. A model's assessment of relevance remains fallible.

The client uses zero temperature for both passes, following [Society Sim's desktop example](https://github.com/KennyG1990/society-sim/blob/83e6f12e8c97c0f393980e212c6877f3f41cab54/examples/modules/player2_floor.py). Player2 selects the model. The desktop client must support strict JSON schemas. The first pass returns a choice and line. The second returns a support verdict, a flag to use the original account and a quotation. The schema supplies no quotation. Society Sim checks the model's quotation against the selected account. Even at zero temperature, wording can vary. A failed support check can withhold an answer despite a matching memory.

## Checks

Run the offline transport and engine checks with `dotnet run --project scripts/harness/player2/Transport.csproj -- simulation` from a configured shell. For a live test use `scripts/harness/paired/world.py <fresh run/paired folder> start`, then `scripts/harness/paired/society.py` with the same folder and each of `finish`, `ask` and `reopen`. All dialogue checks require approved Player2 usage and semantic mode.

Additional modes use the completed shift. Run `biography` for Nell's garden memory, `departure` to leave earshot during a question and `repeat` for three rounds of the same question pair. Compare the selected fact and the refusal to claim another resident's work. Preserve any failures alongside successful runs.
