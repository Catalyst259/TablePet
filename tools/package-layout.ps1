# Shared release allowlist; callers supply the repository root as $workspaceRoot.
$runtimeNames = @(
    'Assets/strawberry-cat/fallback.png',
    'Assets/strawberry-cat/manifest.json',
    'Assets/strawberry-cat/tray.ico',
    'Assets/strawberry-cat/skeletal/pack.json',
    'Assets/strawberry-cat/skeletal/firefly/firefly.json',
    'Assets/strawberry-cat/skeletal/firefly/textures.bin.z',
    'Assets/strawberry-cat/skeletal/legacy/legacy.bin',
    'Assets/strawberry-cat/skeletal/legacy/legacy.json',
    'Assets/strawberry-cat/skeletal/work/work.bin',
    'Assets/strawberry-cat/skeletal/work/work.json'
)
$catalog = Get-Content -LiteralPath (Join-Path $workspaceRoot 'src/TablePet.Core/Companionship/companion-content.zh-CN.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$memoryIds = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($memory in $catalog.memories) {
    if ($memory.id -cnotmatch '^[a-z0-9_]+$' -or !$memoryIds.Add([string]$memory.id)) { throw 'Invalid or duplicate memory illustration ID.' }
    $runtimeNames += "Assets/strawberry-cat/memories/$($memory.id).png"
}
if (!$memoryIds.Count) { throw 'Memory illustration catalog is empty.' }
$packageDocumentNames = @('INSTALLATION.md', 'SETTINGS.md')
$expectedPayloadNames = @('TablePet.exe', 'README.md') + $runtimeNames
$expectedPayloadNames += @($packageDocumentNames | ForEach-Object { 'docs/' + $_ })
