# Dot-source in the shell that will start the editor. No installed files or user settings.
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Output, [switch]$Semantic)
$simRevision = '4a5b203a6ed0fb2df834df108bc12545b7f7d8fc'
$simPath = (Resolve-Path -LiteralPath $Source -ErrorAction Stop).Path
$simDest = [IO.Path]::GetFullPath($Output, $PWD.Path)
if ((git -C $simPath rev-parse HEAD) -ne $simRevision -or
    (git -C $simPath status --porcelain) -or $LASTEXITCODE) { throw 'Expected the reviewed, clean Society Sim revision.' }
if (Test-Path -LiteralPath $simDest) { throw 'Choose a fresh output directory.' }
dotnet publish "$simPath/src/SocietySim.Cli/SocietySim.Cli.csproj" -c Release --no-self-contained --artifacts-path "$simDest/build" -o "$simDest/engine" -p:NuGetAudit=false -v quiet
if ($LASTEXITCODE -or !(Test-Path -LiteralPath "$simDest/engine/SocietySim.Cli.exe")) { throw 'Society Sim build failed.' }
$catalog = & "$simDest/engine/SocietySim.Cli.exe" modules | ConvertFrom-Json
$behavior = @($catalog.modules | Where-Object Id -eq 'behavior')
if ($LASTEXITCODE -or $behavior.Count -ne 1 -or $behavior[0].operationEffectsVersion -ne 1 -or
    $behavior[0].operationCancellationVersion -ne 1 -or
    $behavior[0].stationaryCustodyVersion -ne 1 -or $behavior[0].agreementVersion -ne 1) {
    throw 'Required Society Sim work and agreement capabilities are missing.'
}
if ((git -C $simPath rev-parse HEAD) -ne $simRevision -or (git -C $simPath status --porcelain) -or $LASTEXITCODE) {
    throw 'Society Sim changed during the build.'
}
$env:VILLAGE_SOCIETY_HOME = $simDest
$env:VILLAGE_SEMANTIC = if ($Semantic) { '1' } else { '0' }
