# Dot-source in the shell that will start the editor. No installed files or user settings.
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Output, [switch]$Semantic)
$simRevision = '0c0fb2c660af14e258fd9d79ee0a873573612b72'
$simPath = (Resolve-Path -LiteralPath $Source -ErrorAction Stop).Path
$simDest = [IO.Path]::GetFullPath($Output, $PWD.Path)
if ((git -C $simPath rev-parse HEAD) -ne $simRevision -or
    (git -C $simPath status --porcelain) -or $LASTEXITCODE) { throw 'Expected the reviewed, clean Society Sim revision.' }
if (Test-Path -LiteralPath $simDest) { throw 'Choose a fresh output directory.' }
dotnet publish "$simPath/src/SocietySim.Cli/SocietySim.Cli.csproj" -c Release --no-self-contained --artifacts-path "$simDest/build" -o "$simDest/engine" -p:NuGetAudit=false "-p:PathMap=$simPath=society-sim%2C$simDest=society-sim" -v quiet
if ($LASTEXITCODE -or !(Test-Path -LiteralPath "$simDest/engine/SocietySim.Cli.exe")) { throw 'Society Sim build failed.' }
$catalog = & "$simDest/engine/SocietySim.Cli.exe" modules | ConvertFrom-Json
$behavior = @($catalog.modules | Where-Object Id -eq 'behavior')
if ($LASTEXITCODE -or $behavior.Count -ne 1 -or $behavior[0].operationEffectsVersion -ne 1 -or
    $behavior[0].operationCancellationVersion -ne 1 -or
    $behavior[0].stationaryCustodyVersion -ne 1 -or $behavior[0].agreementVersion -ne 1 -or
    $behavior[0].commitmentVersion -ne 1 -or $behavior[0].directionVersion -ne 1 -or
    $behavior[0].journeyStopVersion -ne 1 -or $behavior[0].retirementVersion -ne 2 -or
    $behavior[0].externalHelpVersion -ne 1 -or $behavior[0].externalOfferVersion -ne 1 -or
    $behavior[0].helpVersion -ne 1 -or $behavior[0].autonomyVersion -ne 2) {
    throw 'Required Society Sim work, travel, retirement, agreement, direction or help capabilities are missing.'
}
if ((git -C $simPath rev-parse HEAD) -ne $simRevision -or (git -C $simPath status --porcelain) -or $LASTEXITCODE) {
    throw 'Society Sim changed during the build.'
}
$env:VILLAGE_SOCIETY_HOME = $simDest
$env:VILLAGE_SEMANTIC = if ($Semantic) { '1' } else { '0' }
