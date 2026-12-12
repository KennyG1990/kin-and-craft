# Dot-source in the shell that will start the editor. No installed files or user settings.
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Output, [switch]$Semantic)
$simRevision = '690c0f839395d10fa931b6c910a687deef6ba46f'
$simPath = (Resolve-Path -LiteralPath $Source -ErrorAction Stop).Path
$simDest = [IO.Path]::GetFullPath($Output, $PWD.Path)
if ((git -C $simPath rev-parse HEAD) -ne $simRevision -or
    (git -C $simPath status --porcelain) -or $LASTEXITCODE) { throw 'Expected the reviewed, clean Society Sim revision.' }
if (Test-Path -LiteralPath $simDest) { throw 'Choose a fresh output directory.' }
dotnet publish "$simPath/src/SocietySim.Cli/SocietySim.Cli.csproj" -c Release --no-self-contained --artifacts-path "$simDest/build" -o "$simDest/engine" -p:NuGetAudit=false -v quiet
if ($LASTEXITCODE -or !(Test-Path -LiteralPath "$simDest/engine/SocietySim.Cli.exe")) { throw 'Society Sim build failed.' }
if ((git -C $simPath rev-parse HEAD) -ne $simRevision -or (git -C $simPath status --porcelain) -or $LASTEXITCODE) {
    throw 'Society Sim changed during the build.'
}
$env:VILLAGE_SOCIETY_HOME = $simDest
$env:VILLAGE_SEMANTIC = if ($Semantic) { '1' } else { '0' }
