# First house in Survival

Run from the repository root with .NET 10 and Vintage Story 1.22.8. These tests compile the actual mod sources. The second group reads the game's recipes and a terrain survey stored as relative coordinates.

```powershell
dotnet run --project tests/live/first_homestead/FirstHouse.csproj
dotnet run --project tests/live/first_homestead_molds/StarterMolds.csproj -- "$env:APPDATA\Vintagestory"
```

For the Society Sim trip and recovery checks, use a test engine built with the revision in scripts/village-sim.ps1. Set $engine to the engine folder and $testRoot to a new disposable directory. Run the following in a separate PowerShell process. The runner refuses a reused directory.

```powershell
$dll = (Resolve-Path tests/live/first_homestead/bin/Debug/net10.0/FirstHouse.dll).Path
if (Test-Path -LiteralPath $testRoot) { throw 'Choose a new test directory.' }
$root = New-Item -ItemType Directory -Path $testRoot -ErrorAction Stop
$env:VILLAGE_SOCIETY_HOME = (New-Item -ItemType Directory -Path (Join-Path $root.FullName 'receipt-only') -ErrorAction Stop).FullName
Copy-Item -LiteralPath $engine -Destination (Join-Path $env:VILLAGE_SOCIETY_HOME 'engine') -Recurse -ErrorAction Stop
$env:VILLAGE_SEMANTIC = '0'
Set-Location -LiteralPath $root.FullName
dotnet $dll native
```

After packaging, check the call sites in the compiled DLL with Python, dnfile and dncil.

```powershell
python -B tests/live/first_homestead/dispatch.py $packageZip
```

For the isolated first-basket trial, set `VS_EDITOR_HOME` to a free stable VS Live Editor copy, then run
`python -B tests/live/first_homestead/reeds.py $engine $packageZip`. The disposable fixture provides a bed and 30 growing cattails. It supplies no items or chest. Check the harvest count, shared basket, server and client blocks and the same worker after reopening.

On natural terrain with 24 reachable cattails, request the first cottage without contributing materials. Check that the hired builder harvests the reeds, weaves the chest and begins collecting supplies. Interrupt a second trip before the last reed. Check the actual load on reopening and confirm a single basket. Also try a site with no reachable reeds to exercise the contribution path below.

In VS Live, start a new Survival village on real terrain. Repeat on a hillside. Hire a builder, request a home for one or two, and offer 24 cattail tops twice by sneaking and interacting. The first offer must leave the stack untouched. Accept only one debit and one empty basket for a supported plan. Observe the first gathering trip, cob mixing, construction, axe and timber delivery. Save and reopen. Check physical blocks, remaining stock and assignments on both sides. Repeat near a locked container and with a usable shared chest. No test fixture establishes that a player can complete this sequence.
