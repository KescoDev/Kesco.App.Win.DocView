<#
.SYNOPSIS
Per-invocation process ownership and completion proof; no shared admission.
.DESCRIPTION
No GUI/SQL operations. CIM reads are local and bounded to five seconds. Process identities
are inspected for exact owned ancestry; unrelated runs never block admission.
An unavailable inventory/identity is a denial, including after normal/new acquisition.
Unknown descendants block reuse but are never eligible for cleanup.
#>
function Get-CompletedDialogStandSnapshot {
    $ErrorActionPreference = 'Stop'
    $denialCategory = 'CIM_READ_FAILED'; $denialProcessId = 0
    $sessionId = [Diagnostics.Process]::GetCurrentProcess().SessionId
    try {
        $native = @(Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, SessionId, CreationDate, Name -OperationTimeoutSec 5 -ErrorAction Stop)
        if ($native.Count -eq 0) { $denialCategory = 'EMPTY_INVENTORY'; throw 'Empty native inventory' }
        $rows = foreach ($item in $native) {
            # Another RDP desktop is excluded before runner classification or CommandLine access.
            if ($null -ne $item.SessionId -and [int]$item.SessionId -ne $sessionId) { continue }
            if ($null -eq $item.ProcessId -or $null -eq $item.ParentProcessId -or [string]::IsNullOrWhiteSpace($item.Name)) { $denialCategory = 'MISSING_REQUIRED_ID_OR_NAME'; throw 'Incomplete native inventory' }
            $kind = 'Other'
            if ($item.Name -like 'DocView*' -or $item.Name -like '*WindowDriver*') { $kind = 'StandProcess' }
            # Other runs never participate in admission. Identity/ancestry, not command text, owns cleanup.
            [pscustomobject]@{
                Id = [int]$item.ProcessId; ParentId = [int]$item.ParentProcessId; SessionId = [int]$item.SessionId
                CreatedUtcTicks = if ($item.CreationDate) { $item.CreationDate.ToUniversalTime().Ticks } else { 0L }
                Kind = $kind; Name = [string]$item.Name
            }
        }
        [pscustomobject]@{ Readable = $true; ObservedUtc = [DateTime]::UtcNow.ToString('o'); Rows = @($rows); FixtureCheck = 'private invocation; owned process identities only; no SQL query' }
    } catch {
        # Fixed categories/PID aid diagnosis of transient inventory denials without
        # exposing command lines or weakening fail-closed admission.
        $denial = [InvalidOperationException]::new('STAND_INVENTORY_UNREADABLE')
        $denial.Data['Category'] = $denialCategory; $denial.Data['ProcessId'] = $denialProcessId
        throw $denial
    }
}

function Get-CompletedDialogOwnIdentity([int]$ProcessId, [string]$Role) {
    # CIM creation time is used consistently: it must not be compared with the
    # higher precision .NET StartTime value from an unrelated identity format.
    try { $row = @(Get-CimInstance Win32_Process -Filter ('ProcessId=' + $ProcessId) -Property ProcessId, ParentProcessId, SessionId, CreationDate -OperationTimeoutSec 5 -ErrorAction Stop) } catch { throw 'OWN_IDENTITY_UNREADABLE' }
    if ($row.Count -ne 1 -or $null -eq $row[0].CreationDate -or $null -eq $row[0].SessionId) { throw 'OWN_IDENTITY_UNREADABLE' }
    [pscustomobject]@{ Id = [int]$row[0].ProcessId; ParentId = [int]$row[0].ParentProcessId; SessionId = [int]$row[0].SessionId; CreatedUtcTicks = $row[0].CreationDate.ToUniversalTime().Ticks; Role = $Role }
}

function Get-CompletedDialogStandProof($Snapshot, [object[]]$Known = @(), [int[]]$AllowedIds = @()) {
    if ($null -eq $Snapshot -or $Snapshot.Readable -ne $true -or $null -eq $Snapshot.Rows) { throw 'STAND_INVENTORY_UNREADABLE' }
    $rows = @($Snapshot.Rows)
    if (@($rows.Id | Select-Object -Unique).Count -ne $rows.Count) { throw 'STAND_INVENTORY_UNREADABLE' }
    foreach ($row in $rows) {
        foreach ($field in @('Id', 'ParentId', 'SessionId', 'CreatedUtcTicks', 'Kind')) {
            if ($null -eq $row.PSObject.Properties[$field]) { throw 'STAND_INVENTORY_UNREADABLE' }
        }
    }
    foreach ($identity in $Known) {
        if ($identity.Id -le 0 -or $identity.CreatedUtcTicks -le 0 -or $null -eq $identity.SessionId) { throw 'OWN_IDENTITY_UNREADABLE' }
    }
    $connected = @{}
    foreach ($identity in $Known) {
        $match = @($rows | Where-Object { $_.Id -eq $identity.Id -and $_.CreatedUtcTicks -eq $identity.CreatedUtcTicks -and $_.SessionId -eq $identity.SessionId })
        if ($match.Count) { $connected[[int]$identity.Id] = $match[0] }
    }
    do {
        $added = $false
        foreach ($row in $rows) {
            if (-not $connected.ContainsKey([int]$row.Id) -and $connected.ContainsKey([int]$row.ParentId)) {
                if ($row.CreatedUtcTicks -le 0) { throw 'OWNERSHIP_UNREADABLE' }
                # Parent PID was reused: an older process cannot belong to this invocation.
                if ($row.CreatedUtcTicks -lt $connected[[int]$row.ParentId].CreatedUtcTicks) { continue }
                $connected[[int]$row.Id] = $row; $added = $true
            }
        }
    } while ($added)
    $relevant = @(foreach ($row in $rows) {
        if ($row.Id -in $AllowedIds) { continue }
        $possiblyKnown = @($Known | Where-Object { $_.Id -eq $row.Id -or $_.Id -eq $row.ParentId }).Count -gt 0
        if ($possiblyKnown -and ($row.CreatedUtcTicks -le 0 -or $null -eq $row.SessionId)) { throw 'OWNERSHIP_UNREADABLE' }
        $potential = @($Known | Where-Object { $_.Id -eq $row.ParentId -and $row.CreatedUtcTicks -ge $_.CreatedUtcTicks }).Count -gt 0
        if ($connected.ContainsKey([int]$row.Id) -or $potential) {
            if ($row.CreatedUtcTicks -le 0) { throw 'OWNERSHIP_UNREADABLE' }
            [pscustomobject]@{ Id = $row.Id; ParentId = $row.ParentId; SessionId = $row.SessionId; CreatedUtcTicks = $row.CreatedUtcTicks; Kind = if ($connected.ContainsKey([int]$row.Id)) { 'OWNED_SURVIVOR' } elseif ($potential) { 'POTENTIAL_DESCENDANT' } else { 'CONFLICTING_RUNNER' } }
        }
    })
    [pscustomobject]@{ Readable = $true; ObservedUtc = $Snapshot.ObservedUtc; Reusable = @($relevant).Count -eq 0; RelevantInventory = @($relevant); KnownIdentityCount = $Known.Count; FixtureCheck = $Snapshot.FixtureCheck }
}

function Enter-CompletedDialogStandLease($Mutex, $Context, [scriptblock]$InventoryReader = { Get-CompletedDialogStandSnapshot }) {
    # Keep the read after WaitOne in this shared entry point for all three paths.
    try { $Context.Held = $Mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $Context.Held = $true; $Context.AcquireKind = 'Abandoned' }
    if (-not $Context.Held) { throw 'STAND_LEASE_BUSY' }
    $snapshot = & $InventoryReader
    $Context.Preflight = Get-CompletedDialogStandProof $snapshot @() @($PID)
    # The launcher's existing console host exits with this launcher, after its finally.
    # Capture its full identity before the scenario; later children are never exempt.
    $consoleHosts = @($snapshot.Rows | Where-Object { $_.ParentId -eq $PID -and $_.Name -eq 'conhost.exe' -and $_.CreatedUtcTicks -gt 0 })
    $Context.Preflight | Add-Member -NotePropertyName ConsoleHosts -NotePropertyValue $consoleHosts -Force
    if (-not $Context.Preflight.Reusable) { throw 'POST_ACQUIRE_STAND_BUSY' }
}

function Save-CompletedDialogGuardJson([string]$Path, $Value) {
    # Atomic replace avoids treating a partially written identity ledger as valid.
    $temporary = $Path + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    [IO.File]::WriteAllText($temporary, ($Value | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
    # Windows PowerShell coerces $null to an empty string for this overload;
    # NullString preserves the actual null backup path required by File.Replace.
    if ([IO.File]::Exists($Path)) { [IO.File]::Replace($temporary, $Path, [System.Management.Automation.Language.NullString]::Value) }
    else { [IO.File]::Move($temporary, $Path) }
}

function Update-CompletedDialogKnownProcesses([string]$Path, [object[]]$Known) {
    $snapshot = Get-CompletedDialogStandSnapshot
    $proof = Get-CompletedDialogStandProof $snapshot $Known
    $next = [Collections.Generic.List[object]]::new()
    foreach ($identity in $Known) { $next.Add($identity) }
    foreach ($row in $proof.RelevantInventory | Where-Object Kind -eq 'OWNED_SURVIVOR') {
        if (-not @($next | Where-Object { $_.Id -eq $row.Id -and $_.CreatedUtcTicks -eq $row.CreatedUtcTicks -and $_.SessionId -eq $row.SessionId }).Count) {
            $next.Add([pscustomobject]@{ Id = $row.Id; ParentId = $row.ParentId; SessionId = $row.SessionId; CreatedUtcTicks = $row.CreatedUtcTicks; Role = 'observed-descendant' })
        }
    }
    Save-CompletedDialogGuardJson $Path ([pscustomobject]@{ Version = 1; Known = @($next.ToArray()) })
    return ,$next.ToArray()
}

function Get-CompletedDialogReleaseProof([string]$LedgerPath, $Context, [scriptblock]$InventoryReader = { Get-CompletedDialogStandSnapshot }) {
    $known = @()
    if ($Context.CaseStarted) {
        if (-not (Test-Path -LiteralPath $LedgerPath)) { throw 'OWN_LEDGER_MISSING' }
        try { $ledger = Get-Content -Raw -Encoding UTF8 -LiteralPath $LedgerPath | ConvertFrom-Json } catch { throw 'OWN_LEDGER_UNREADABLE' }
        if ($ledger.Version -ne 1 -or @($ledger.Known).Count -eq 0) { throw 'OWN_LEDGER_UNREADABLE' }
        $known = @($ledger.Known)
    }
    $snapshot = & $InventoryReader
    $allowed = @($PID)
    if ($Context.Preflight -and $Context.Preflight.PSObject.Properties['ConsoleHosts']) {
        foreach ($hostIdentity in $Context.Preflight.ConsoleHosts) {
            $match = @($snapshot.Rows | Where-Object {
                $_.Id -eq $hostIdentity.Id -and $_.ParentId -eq $PID -and $_.Name -eq 'conhost.exe' -and
                $_.CreatedUtcTicks -eq $hostIdentity.CreatedUtcTicks -and $_.SessionId -eq $hostIdentity.SessionId
            })
            if ($match.Count -eq 1) { $allowed += [int]$hostIdentity.Id }
        }
    }
    $proof = Get-CompletedDialogStandProof $snapshot $known $allowed
    [pscustomobject]@{ Readable = $true; Reusable = $proof.Reusable; Success = $Context.CaseSucceeded -and $proof.Reusable; ObservedUtc = $proof.ObservedUtc; KnownIdentityCount = $proof.KnownIdentityCount; RelevantInventory = @($proof.RelevantInventory); FixtureCheck = $proof.FixtureCheck }
}
