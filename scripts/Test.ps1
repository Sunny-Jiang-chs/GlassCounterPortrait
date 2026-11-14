param(
    [string]$GameDir,
    [string]$DotnetPath,
    [ValidateSet('All', 'Profile', 'Runtime', 'Identity', 'ConfigReadout', 'Alpha', 'Placement', 'View', 'Geometry', 'Floor', 'GlassCounter')]
    [string[]]$Suite = @('All'),
    [string]$NativeAlphaFolder
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$projectRoot = Split-Path -Parent $PSScriptRoot
$settingsPath = Join-Path $projectRoot 'local.settings.json'
if (Test-Path -LiteralPath $settingsPath) {
    $settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
    if (-not $GameDir -and $settings.PSObject.Properties['GameDir']) { $GameDir = $settings.GameDir }
    if (-not $DotnetPath -and $settings.PSObject.Properties['DotnetPath']) { $DotnetPath = $settings.DotnetPath }
}
if (-not $DotnetPath) { $DotnetPath = (Get-Command dotnet -ErrorAction Stop).Source }
$DotnetPath = (Resolve-Path -LiteralPath $DotnetPath).Path
$suites = @('Profile', 'Runtime', 'Identity', 'ConfigReadout', 'Alpha', 'Placement', 'View', 'Geometry', 'Floor', 'GlassCounter')
if ($Suite -notcontains 'All') { $suites = @($Suite | Select-Object -Unique) }
if ($suites -contains 'Profile' -or $suites -contains 'Runtime') {
    if (-not $GameDir) { throw 'Profile and Runtime tests require GameDir or local.settings.json to reference the installed Newtonsoft.Json library.' }
    $GameDir = (Resolve-Path -LiteralPath $GameDir).Path
    if (-not (Test-Path -LiteralPath (Join-Path $GameDir 'Probably Stolen_Data/Managed/Newtonsoft.Json.dll'))) {
        throw 'The installed game Newtonsoft.Json.dll was not found. No game libraries are bundled with these tests.'
    }
}
if ($NativeAlphaFolder) { $NativeAlphaFolder = (Resolve-Path -LiteralPath $NativeAlphaFolder).Path }
$outputRoot = Join-Path $projectRoot 'tmp/tests'
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
$records = @()
foreach ($name in $suites) {
    $project = Join-Path $projectRoot "tests/${name}Tests.csproj"
    $properties = @()
    if ($GameDir) { $properties += "-p:GameDir=$GameDir" }
    # The local NuGet configuration has no package feeds. These projects use only
    # the installed .NET 10 SDK and, for two suites, a local game JSON library.
    $restoreOutput = & $DotnetPath restore $project --configfile (Join-Path $projectRoot 'tests/NuGet.Config') --verbosity quiet @properties 2>&1
    $restoreExit = $LASTEXITCODE
    $restoreOutput | Set-Content -LiteralPath (Join-Path $outputRoot "$name-restore.log") -Encoding utf8
    if ($restoreExit -ne 0) {
        $restoreOutput | Write-Output
        throw "$name test restore failed with exit code $restoreExit. Install the .NET 10 SDK; this runner never downloads packages."
    }
    $arguments = @('run', '--project', $project, '--configuration', 'Release', '--no-restore', '--verbosity', 'quiet') + $properties
    if ($name -eq 'Geometry' -and $NativeAlphaFolder) { $arguments += @('--', $NativeAlphaFolder) }
    $testOutput = & $DotnetPath @arguments 2>&1
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $outputRoot "$name.log") -Encoding utf8
    $testOutput | Write-Output
    if ($testExit -ne 0) { throw "$name tests failed with exit code $testExit. See tmp/tests/$name.log." }
    $resultLines = @($testOutput | ForEach-Object { $_.ToString() })
    $passLine = @($resultLines | Where-Object { $_ -match '^PASS:' })
    # Floor's existing harness emits a structured report instead of a PASS line.
    if ($passLine.Count -eq 0) { $passLine = $resultLines }
    $records += [ordered]@{ Suite = $name; ExitCode = $testExit; Result = $passLine }
}
[ordered]@{
    CompletedAtUtc = [DateTime]::UtcNow.ToString('o')
    Kind = 'CPU tests with controlled Unity/game boundaries; no game or GPU rendering'
    NativeAlphaSamples = [bool]$NativeAlphaFolder
    Suites = $records
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $outputRoot 'results.json') -Encoding utf8
