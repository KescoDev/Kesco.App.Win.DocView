[CmdletBinding()]
param([string]$Repository = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($Repository)
$output = Join-Path $root 'docs/ui-parity/unification-2026-10-08'
$null = New-Item -ItemType Directory -Path $output -Force
$whitelist = Get-Content (Join-Path $root 'docs/tasks/ui-unification-a-whitelist-2026-10-08.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$previous = Import-Csv (Join-Path $root 'docs/ui-parity/window-inventory.csv') -Encoding UTF8
$source = (git -C $root rev-parse HEAD).Trim()
$legacy = [IO.Path]::GetFullPath((Join-Path $root '../docView_old'))
$legacySha = (git -C $legacy rev-parse HEAD).Trim()
$rows = [Collections.Generic.List[object]]::new()
$messages = [Collections.Generic.List[object]]::new()
$files = @(rg --files (Join-Path $root 'src/DocView.Presentation.Wpf') -g '*.cs')
foreach ($file in $files) {
    $full = [IO.Path]::GetFullPath($file)
    if (-not $full.StartsWith($root.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Inventory path outside workspace' }
    $path = $full.Substring($root.TrimEnd('\').Length + 1).Replace('\', '/')
    $body = [IO.File]::ReadAllText($file)
    $references = @($previous | Where-Object { ($_.NewViewPaths -split ';') -contains $path })
    $permitted = $whitelist.existing_files -contains $path
    foreach ($type in [regex]::Matches($body, '\bclass\s+(?<name>\w+)\s*:\s*(?<base>Window|OwnedFeatureWindow|UserControl|DockPanel|StackPanel|Grid|ContentControl|FrameworkElement|Control|Border|Expander)\b')) {
        $rows.Add([pscustomobject][ordered]@{
            View = $type.Groups['name'].Value; Path = $path; BaseType = $type.Groups['base'].Value
            LegacyClasses = (($references.LegacyClasses | Sort-Object -Unique) -join ';')
            LegacyReference = (($references.LegacySourceDesignerResx | Sort-Object -Unique) -join ';')
            LegacyRuntimeLayout = (($references.LegacyRuntimeLayout | Sort-Object -Unique) -join ';')
            PreviousEvidence = (($references.Evidence | Sort-Object -Unique) -join ';')
            Assigned = $permitted; Source = $source; LegacySource = $legacySha
            Status = $(if ($permitted) { 'PENDING_SOURCE_AND_VISUAL_REVIEW' } else { 'B_RESERVED_READ_ONLY' })
            Difference = ''; Decision = ''; RuntimeEvidence = ''; LegacyRuntimePair = 'NOT_RUN'
        })
    }
    foreach ($kind in @('ContextMenu','Menu','OpenFileDialog','SaveFileDialog','PrintDialog')) {
        if ($body -notmatch ('\bnew\s+(?:[\w]+\.)*' + $kind + '\b') -or @($previous | Where-Object { $_.Id -like 'embedded.*' -and $_.NewViewPaths -eq $path -and $_.NewForm -eq $kind }).Count) { continue }
        $rows.Add([pscustomobject][ordered]@{
            View = ('embedded.' + $path.Replace('/','_').Replace('.','_') + '.' + $kind); Path = $path; BaseType = $kind
            LegacyClasses = 'Owner call path'; LegacyReference = 'Owner source and legacy-reference-map.md'
            LegacyRuntimeLayout = 'Owner/OS-controlled'; PreviousEvidence = ''
            Assigned = $permitted; Source = $source; LegacySource = $legacySha
            Status = 'OWNER_SOURCE_REVIEW'; Difference = 'Embedded/system surface'
            Decision = 'Preserve host/OS contract'; RuntimeEvidence = ''; LegacyRuntimePair = 'NOT_RUN'
        })
    }
    # Static UI literals only, never values from controls, mail bodies, documents, DB or exception text.
    foreach ($match in [regex]::Matches($body, '(?m)\b(?<kind>Title|Content|Header|Text|ToolTip)\s*=\s*"(?<text>(?:[^"\\]|\\.)*)"')) {
        if ($match.Groups['text'].Value -notmatch '[\u0400-\u04ff]') { continue }
        $line = ($body.Substring(0, $match.Index) -split "`n").Count
        $messages.Add([pscustomobject][ordered]@{
            Path = $path; Line = $line; Kind = $match.Groups['kind'].Value; Literal = $match.Groups['text'].Value
            Assigned = $permitted; Classification = 'STATIC_UI_CAPTION_REVIEW'
            Severity = 'NOT_INFERRED_FROM_TEXT'; DefaultCancel = 'EXISTING_SEMANTICS_PRESERVED'
            Decision = 'PENDING_SOURCE_REVIEW'; UserMessageOrMailBody = $false
        })
    }
}
$missing = @($whitelist.existing_files | Where-Object { $_ -notin $rows.Path })
foreach ($item in $previous | Where-Object { $_.Id -like 'embedded.*' }) {
    $path = $item.NewViewPaths
    if (-not (Test-Path -LiteralPath (Join-Path $root $path))) { continue }
    $rows.Add([pscustomobject][ordered]@{
        View = $item.Id; Path = $path; BaseType = $item.NewForm
        LegacyClasses = $item.LegacyClasses; LegacyReference = $item.LegacySourceDesignerResx
        LegacyRuntimeLayout = $item.LegacyRuntimeLayout; PreviousEvidence = $item.Evidence
        Assigned = ($whitelist.existing_files -contains $path); Source = $source; LegacySource = $legacySha
        Status = 'OWNER_SOURCE_REVIEW'; Difference = 'Embedded/system surface; owner controls visibility and lifetime'
        Decision = 'Preserve host/OS contract'; RuntimeEvidence = ''; LegacyRuntimePair = 'NOT_RUN'
    })
}
if ($missing.Count) { throw ('Whitelisted views absent from inventory: ' + ($missing -join ', ')) }
$rows | Sort-Object Path, View | Export-Csv (Join-Path $output 'inventory.csv') -NoTypeInformation -Encoding UTF8
$messages | Sort-Object Path, Line | Export-Csv (Join-Path $output 'messages.csv') -NoTypeInformation -Encoding UTF8
$provenance = [ordered]@{
    Task = 'A-UI-UNIFY-01'; Source = $source; LegacySource = $legacySha
    LegacySubmodules = @(git -C $legacy submodule status)
    Language = 'ru-RU test fixtures; runtime measurement pending'
    Dpi = 'MEASURE_AT_RUNTIME'; Theme = 'Windows system colors; no global resources'
    WindowSettings = 'Per-window synthetic defaults; no persisted production profile'
    RuntimePair = 'NOT_RUN'; InventoryRows = $rows.Count; WhitelistPaths = $whitelist.existing_files.Count
    SourceOnly = $true
}
[IO.File]::WriteAllText((Join-Path $output 'provenance.json'), ($provenance | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
[pscustomobject]@{ Views = $rows.Count; Assigned = @($rows | Where-Object Assigned).Count; StaticCaptions = $messages.Count }
