param(
    [string]$GameDir,
    [string]$DotnetPath,
    [ValidateSet('OutsideOnly', 'Both')][string]$Variant = 'OutsideOnly',
    [switch]$SkipScan
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Variant -eq 'Both') {
    throw 'Both / 内外透明版已停止维护，不再构建。请使用默认命令或 -Variant OutsideOnly。'
}
$settingsPath = Join-Path $PSScriptRoot 'local.settings.json'
if (Test-Path -LiteralPath $settingsPath) {
    $settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
    if (-not $GameDir) { $GameDir = $settings.GameDir }
    if (-not $DotnetPath) { $DotnetPath = $settings.DotnetPath }
}
if (-not $GameDir -or -not $DotnetPath) { throw 'Provide GameDir and DotnetPath, or fill local.settings.json.' }
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$DotnetPath = (Resolve-Path -LiteralPath $DotnetPath).Path
$managed = Join-Path $GameDir 'Probably Stolen_Data/Managed'
if (-not (Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))) { throw 'Game assembly is missing.' }
$sdkRoot = Join-Path (Split-Path -Parent $DotnetPath) 'sdk'
$sdk = Get-ChildItem -LiteralPath $sdkRoot -Directory | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Roslyn/bincore/csc.dll') } | Sort-Object { [version]($_.Name.Split('-')[0]) } -Descending | Select-Object -First 1
if (-not $sdk) { throw 'An installed .NET SDK with Roslyn is required.' }
$compiler = Join-Path $sdk.FullName 'Roslyn/bincore/csc.dll'
$build = Join-Path $PSScriptRoot 'tmp/build/OutsideOnly'
$runtime = Join-Path $PSScriptRoot 'tmp/runtime/OutsideOnly/glass_counter_portrait'
New-Item -ItemType Directory -Force -Path $build, $runtime | Out-Null
$dll = Join-Path $build 'GlassCounterPortrait.dll'
$arguments = @($compiler, '/nologo', '/noconfig', '/nostdlib+', '/target:library', '/langversion:latest', '/nullable:disable', '/optimize+', '/deterministic+', "/out:$dll")
# Compile against the installed game's exact managed libraries. Roslyn emits only used references.
$references = @(Get-ChildItem -LiteralPath $managed -Filter '*.dll' -File | Sort-Object Name)
foreach ($reference in $references) { $arguments += "/reference:$($reference.FullName)" }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Recurse -Filter '*.cs' -File | Sort-Object FullName)
if ($sources.Count -eq 0) { throw 'No implementation sources exist yet.' }
$catalog = Join-Path $PSScriptRoot 'src/Infrastructure/PortraitCatalog.tsv'
$arguments += "/resource:$catalog,GlassCounterPortrait.PortraitCatalog.tsv"
$arguments += @($sources | ForEach-Object FullName)
& $DotnetPath @arguments
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
Copy-Item -LiteralPath $dll -Destination (Join-Path $runtime 'GlassCounterPortrait.dll') -Force
$manifest = Join-Path $PSScriptRoot 'manifest.xml'
if (Test-Path -LiteralPath $manifest) {
    [xml]$candidateManifest = Get-Content -LiteralPath $manifest -Raw
    $displayName = $candidateManifest.DocumentElement.SelectSingleNode('Name')
    if (-not $displayName) { throw 'Source manifest is missing Name.' }
    # OutsideOnly is the sole maintained variant; keep the confirmed display name.
    $candidateManifest.Save((Join-Path $runtime 'manifest.xml'))
}
$playerReadme = Join-Path $PSScriptRoot 'PLAYER_README.md'
if (Test-Path -LiteralPath $playerReadme) { Copy-Item -LiteralPath $playerReadme -Destination (Join-Path $runtime 'README.md') -Force }
foreach ($folder in @('Textures', 'Localization', 'Sounds', 'Books')) {
    $sourceFolder = Join-Path $PSScriptRoot $folder
    if (Test-Path -LiteralPath $sourceFolder) {
        $destinationFolder = Join-Path $runtime $folder
        New-Item -ItemType Directory -Force -Path $destinationFolder | Out-Null
        Get-ChildItem -LiteralPath $sourceFolder -Force | Copy-Item -Destination $destinationFolder -Recurse -Force
    }
}
$record = [ordered]@{
    BuiltAtUtc = [DateTime]::UtcNow.ToString('o')
    Stage = 'development-candidate'
    Variant = $Variant
    Compiler = $compiler
    GameAssemblySHA256 = (Get-FileHash -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll') -Algorithm SHA256).Hash
    DLLSHA256 = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    SourceCount = $sources.Count
    RuntimeFolder = $runtime
    GameFilesModified = $false
    Installed = $false
}
$record | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $build 'build-record.json') -Encoding utf8
if (-not $SkipScan) { & (Join-Path $PSScriptRoot 'scripts/Scan.ps1') -RuntimeFolder $runtime -GameDir $GameDir -RecordPath (Join-Path $build 'scan-record.json') }
Write-Output "Built development candidate: $dll"
