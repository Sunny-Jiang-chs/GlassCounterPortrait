param(
    [Parameter(Mandatory)][string]$RuntimeFolder,
    [string]$GameDir,
    [string]$RecordPath
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$projectRoot = Split-Path -Parent $PSScriptRoot
if (-not $GameDir) { $GameDir = (Get-Content -LiteralPath (Join-Path $projectRoot 'local.settings.json') -Raw | ConvertFrom-Json).GameDir }
$managed = Join-Path $GameDir 'Probably Stolen_Data/Managed'
$RuntimeFolder = (Resolve-Path -LiteralPath $RuntimeFolder).Path
$manifestPath = Join-Path $RuntimeFolder 'manifest.xml'
if (-not (Test-Path -LiteralPath $manifestPath)) { throw 'A candidate manifest.xml is required for scanning.' }
[xml]$xml = Get-Content -LiteralPath $manifestPath -Raw
$root = $xml.DocumentElement
if (-not $root.SelectSingleNode('Assemblies') -or -not $root.SelectSingleNode('Capabilities')) { throw 'Assemblies and Capabilities must both exist.' }
$listed = @($root.SelectNodes('Assemblies/Assembly') | ForEach-Object { $_.InnerText })
if ($listed.Count -ne 1 -or $listed[0] -cne 'GlassCounterPortrait.dll') { throw 'This project must list only GlassCounterPortrait.dll.' }
$declared = @($root.SelectNodes('Capabilities/Capability') | ForEach-Object { $_.InnerText })
$files = @(Get-ChildItem -LiteralPath $RuntimeFolder -Recurse -File -Force)
$dlls = @($files | Where-Object Extension -eq '.dll')
if ($dlls.Count -ne 1 -or $dlls[0].Name -cne 'GlassCounterPortrait.dll' -or $dlls[0].DirectoryName -ne $RuntimeFolder) { throw 'Unexpected or unlisted DLL in the candidate folder.' }
foreach ($name in @('UnityEngine.CoreModule.dll', 'DseCecil.dll', 'Assembly-CSharp.dll')) {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $managed $name))
}
$gameAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $managed 'Assembly-CSharp.dll'))
$scannerType = $gameAssembly.GetType('ModScanner', $true)
$scan = $scannerType.GetMethod('Scan')
if ($scan.GetParameters().Count -ne 4) { throw 'Official scanner signature changed; review the script for this game version.' }
$allowed = [string[]]@(Get-ChildItem -LiteralPath $managed -Filter '*.dll' -File | ForEach-Object BaseName)
# This executes the installed game's scanner outside Unity. Both DLLs and the whole folder are scanned.
$result = $scan.Invoke($null, [object[]]@([string[]]@($dlls.FullName), $allowed, $RuntimeFolder, $false))
$missing = @($result.Capabilities | Where-Object { $_ -notin $declared })
$retiring = @($result.DeprecatedCapabilities)
$declaredRetiring = @($declared | Where-Object { $_ -in @('reflection-external', 'native', 'dynamic-code', 'threads') })
$manifest = [Activator]::CreateInstance($gameAssembly.GetType('ModManifest', $true))
foreach ($field in @('ID', 'Name', 'Author', 'ModVersion', 'Description')) {
    $node = $root.SelectSingleNode($field)
    if ($node) { $manifest.$field = $node.InnerText }
}
foreach ($field in @('GameVersions', 'Prerequisites', 'Assemblies', 'Capabilities')) {
    $node = $root.SelectSingleNode($field)
    if ($node) { foreach ($child in $node.ChildNodes) { if ($child.NodeType -eq [System.Xml.XmlNodeType]::Element) { $manifest.$field.Add($child.InnerText) } } }
}
$fingerprint = $gameAssembly.GetType('ModFingerprint', $true).GetMethod('Compute').Invoke($null, [object[]]@($RuntimeFolder, $manifest, $false))
$passed = -not $result.Refused -and $missing.Count -eq 0 -and $retiring.Count -eq 0 -and $declaredRetiring.Count -eq 0
$record = [ordered]@{
    ScannedAtUtc = [DateTime]::UtcNow.ToString('o')
    Scope = 'installed official scanner; full candidate folder; no game launch or trust changes'
    ScannerVersion = $scannerType.GetField('VERSION').GetRawConstantValue()
    GameAssemblySHA256 = (Get-FileHash -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll') -Algorithm SHA256).Hash
    RuntimeFolder = $RuntimeFolder
    ManifestSHA256 = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash
    DLLSHA256 = (Get-FileHash -LiteralPath $dlls[0].FullName -Algorithm SHA256).Hash
    Fingerprint = $fingerprint.Combined
    FolderHash = $fingerprint.FolderHash
    Declared = $declared
    Detected = @($result.Capabilities)
    Undeclared = $missing
    Deprecated = $retiring
    DeclaredDeprecated = $declaredRetiring
    Refused = $result.Refused
    Error = $result.Error
    MethodsScanned = $result.MethodsScanned
    Findings = @($result.Findings | ForEach-Object ToString)
    HardFlags = @($result.HardFlags | ForEach-Object ToString)
    Pending = @($result.Pending | ForEach-Object ToString)
    Passed = $passed
}
if (-not $RecordPath) { $RecordPath = Join-Path $projectRoot 'tmp/build/scan-record.json' }
$output = $RecordPath
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $output) | Out-Null
$record | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $output -Encoding utf8
$record | ConvertTo-Json -Depth 8
if (-not $passed) { throw "Candidate failed scanner, declared-capability, or deprecated-capability checks. See $output." }
