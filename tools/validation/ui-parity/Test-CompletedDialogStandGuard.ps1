<#
.SYNOPSIS
Focused B04-R1 regression without DocView UI, SQL, shared lease or existing matrices.
.DESCRIPTION
Uses real private named mutexes, deterministic race/unreadable inventory providers,
and launcher-owned hidden PowerShell children for native exact identity/orphan checks.
Never kills foreign processes. Native process slices are not whole-stand acceptance.
First failure and every outcome are retained; no retries turn a failed case into PASS.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\CompletedDialogStandGuard.ps1"
if (Test-Path -LiteralPath $ArtifactDirectory) { throw 'Use a new regression artifact directory' }
$null = New-Item -ItemType Directory -Path $ArtifactDirectory
$results = [Collections.Generic.List[object]]::new()
$ownedChildren = [Collections.Generic.List[object]]::new()
$script:caseRuns = 0
function Snapshot([object[]]$Rows = @()) { [pscustomobject]@{ Readable = $true; ObservedUtc = [DateTime]::UtcNow.ToString('o'); Rows = $Rows; FixtureCheck = 'deterministic focused fixture; no GUI/SQL' } }
function Row([int]$Id, [int]$Parent = 0, [long]$Ticks = 100, [string]$Kind = 'Other') { [pscustomobject]@{ Id = $Id; ParentId = $Parent; SessionId = 11; CreatedUtcTicks = $Ticks; Kind = $Kind } }
function Context([string]$Kind = 'Normal') { [pscustomobject]@{ Held = $false; AcquireKind = $Kind; Preflight = $null; CaseStarted = $false; CaseSucceeded = $false } }
function Denied([scriptblock]$Action, [string]$Code) {
    try { & $Action } catch { if ($_.Exception.Message -eq $Code) { return }; throw }
    throw ('Expected denial missing: ' + $Code)
}
function Check([bool]$Value, [string]$Code) { if (-not $Value) { throw $Code } }
function Case([string]$Name, [scriptblock]$Action) {
    $script:caseRuns = 0
    try { & $Action; $results.Add([pscustomobject]@{ Case = $Name; Passed = $true }) }
    catch {
        $failure = [pscustomobject]@{ Case = $Name; Passed = $false; FailureType = $_.Exception.GetType().Name; ObservedUtc = [DateTime]::UtcNow.ToString('o') }
        $results.Add($failure)
        if (-not (Test-Path -LiteralPath (Join-Path $ArtifactDirectory 'first-failure.json'))) { Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'first-failure.json') $failure }
    }
}
function PrivateMutex([string]$Name) { [Threading.Mutex]::new($false, ('Local\DocView.B04R1.Test.' + $Name + '.' + [guid]::NewGuid().ToString('N'))) }
function Child([string]$Script, [string]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'), ('-NoProfile -ExecutionPolicy Bypass -File "' + $Script + '" ' + $Arguments))
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $process = [Diagnostics.Process]::Start($start); $null = $process.Handle
    $ownedChildren.Add($process); return $process
}
function WaitFile([string]$Path) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $Path)) { if ($watch.Elapsed.TotalSeconds -gt 10) { throw 'OWN_TEST_CHILD_START_TIMEOUT' }; Start-Sleep -Milliseconds 30 }
}
function NativeRows([int[]]$Ids) {
    $rows = @(foreach ($id in $Ids) {
        $native = @(Get-CimInstance Win32_Process -Filter ('ProcessId=' + $id) -Property ProcessId, ParentProcessId, SessionId, CreationDate -OperationTimeoutSec 5 -ErrorAction Stop)
        foreach ($item in $native) { [pscustomobject]@{ Id = [int]$item.ProcessId; ParentId = [int]$item.ParentProcessId; SessionId = [int]$item.SessionId; CreatedUtcTicks = $item.CreationDate.ToUniversalTime().Ticks; Kind = 'Other' } }
    })
    return ,@($rows)
}

try {
    Case 'foreign-session-unreadable-runner-is-excluded-before-classification' {
        $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
        function Get-CimInstance { param($ClassName, $Property, $OperationTimeoutSec, $ErrorAction)
            [pscustomobject]@{ ProcessId=16001; ParentProcessId=0; SessionId=($session+1); Name='powershell.exe'; CommandLine=$null; CreationDate=[DateTime]::UtcNow }
        }
        $snapshot = Get-CompletedDialogStandSnapshot
        Check ($snapshot.Readable -and @($snapshot.Rows).Count -eq 0) 'FOREIGN_UNREADABLE_RUNNER_NOT_EXCLUDED'
        Check ((Get-CompletedDialogStandProof $snapshot).Reusable) 'FOREIGN_RUNNER_BLOCKED_CURRENT_STAND'
    }
    Case 'unrelated-current-session-unreadable-runner-ignored' {
        $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
        function Get-CimInstance { param($ClassName, $Property, $OperationTimeoutSec, $ErrorAction)
            [pscustomobject]@{ ProcessId=16002; ParentProcessId=0; SessionId=$session; Name='powershell.exe'; CommandLine=$null; CreationDate=[DateTime]::UtcNow }
        }
        $denied = $false
        try { $null = Get-CompletedDialogStandSnapshot }
        catch { $denied = $_.Exception.Message -eq 'STAND_INVENTORY_UNREADABLE' -and $_.Exception.Data['Category'] -eq 'RUNNER_COMMAND_LINE_UNREADABLE' }
        Check (-not $denied) 'FOREIGN_COMMAND_LINE_BLOCKED_RUN'
    }
    Case 'unrelated-runtime-never-conflicts' {
        $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
        function Get-CimInstance { param($ClassName, $Property, $OperationTimeoutSec, $ErrorAction)
            [pscustomobject]@{ ProcessId=16003; ParentProcessId=0; SessionId=($session+1); Name='DocView.Presentation.Wpf.exe'; CommandLine=''; CreationDate=[DateTime]::UtcNow }
            [pscustomobject]@{ ProcessId=16004; ParentProcessId=0; SessionId=$session; Name='DocView.Presentation.Wpf.exe'; CommandLine=''; CreationDate=[DateTime]::UtcNow }
        }
        $snapshot = Get-CompletedDialogStandSnapshot
        Check (@($snapshot.Rows).Count -eq 1 -and $snapshot.Rows[0].Id -eq 16004) 'SESSION_RUNTIME_FILTER_FAILED'
        Check ((Get-CompletedDialogStandProof $snapshot).Reusable) 'UNRELATED_RUNTIME_BLOCKED_RUN'
    }
    Case 'related-native-wrappers-use-session-local-mutex' {
        foreach ($name in @('Test-CompletedDialogs.ps1','Test-CompletedDialogs-Adaptation.ps1','../post-merge/Test-NativeTextReachability.ps1')) {
            $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))
            Check ($text.Contains('Local\DocView.Run.') -and -not $text.Contains('Global\DocView.AgentAB.StandLease')) 'NATIVE_WRAPPER_USES_CROSS_SESSION_MUTEX'
            # Classifier behavior is exercised by Test-GuardSessionScope.ps1 against B's
            # session-scoped classifier; do not require A's superseded double-snapshot wiring.
        }
    }
    Case 'atomic-ledger-three-generations-retained' {
        $ledger = Join-Path $ArtifactDirectory 'replacement-ledger.json'
        foreach ($generation in 1..3) {
            Save-CompletedDialogGuardJson $ledger ([pscustomobject]@{Version=1;Generation=$generation})
            $actual = Get-Content -Raw -Encoding UTF8 -LiteralPath $ledger | ConvertFrom-Json
            Check ($actual.Generation -eq $generation) 'ATOMIC_LEDGER_GENERATION_LOST'
        }
        Check (@(Get-ChildItem -LiteralPath $ArtifactDirectory -Filter 'replacement-ledger.json.*.tmp').Count -eq 0) 'ATOMIC_LEDGER_TEMP_REMAINS'
    }
    Case 'unrelated-runner-does-not-block-normal-acquire' {
        $mutex = PrivateMutex 'normal'; $context = Context; $script:reads = 0
        try {
            # The earlier inventory was clean. The provider now exposes a late runner.
            $null = Snapshot
            Enter-CompletedDialogStandLease $mutex $context { $script:reads++; Snapshot @((Row 15001 0 200 'StandProcess')) }; $script:caseRuns++
            Check ($context.Held -and $context.AcquireKind -eq 'Normal' -and $script:reads -eq 1 -and $script:caseRuns -eq 1) 'UNRELATED_PROCESS_BLOCKED_RUN'
        } finally { if ($context.Held) { $mutex.ReleaseMutex() }; $mutex.Dispose() }
    }
    Case 'new-private-acquire-ignores-unrelated-runner' {
        $mutex = PrivateMutex 'new'; $context = Context 'New'
        try { Enter-CompletedDialogStandLease $mutex $context { Snapshot @((Row 15002 0 200 'FixtureRunner')) }; $script:caseRuns++; Check ($context.Held -and $script:caseRuns -eq 1) 'UNRELATED_PROCESS_BLOCKED_RUN' }
        finally { if ($context.Held) { $mutex.ReleaseMutex() }; $mutex.Dispose() }
    }
    Case 'unreadable-post-acquire-fails-closed' {
        $mutex = PrivateMutex 'unreadable'; $context = Context
        try { Denied { Enter-CompletedDialogStandLease $mutex $context { throw 'STAND_INVENTORY_UNREADABLE' }; $script:caseRuns++ } 'STAND_INVENTORY_UNREADABLE'; Check ($context.Held -and $script:caseRuns -eq 0) 'UNREADABLE_INVENTORY_LAUNCHED_CASE' }
        finally { if ($context.Held) { $mutex.ReleaseMutex() }; $mutex.Dispose() }
    }
    Case 'abandoned-private-acquire-ignores-unrelated-runner' {
        $name = 'Local\DocView.B04R1.Abandoned.' + [guid]::NewGuid().ToString('N')
        $mutex = [Threading.Mutex]::new($false, $name); $context = Context
        $scriptPath = Join-Path $ArtifactDirectory 'abandon.ps1'; $ready = Join-Path $ArtifactDirectory 'abandon-ready'
        [IO.File]::WriteAllText($scriptPath, 'param($Name,$Ready); $m=[Threading.Mutex]::new($false,$Name); $null=$m.WaitOne(); [IO.File]::WriteAllText($Ready,"held"); [Environment]::Exit(0)')
        $child = Child $scriptPath ('"' + $name + '" "' + $ready + '"')
        try {
            WaitFile $ready; Check ($child.WaitForExit(5000)) 'ABANDON_OWNER_EXIT_NOT_CONFIRMED'
            Enter-CompletedDialogStandLease $mutex $context { Snapshot @((Row 15003 0 200 'StandProcess')) }; $script:caseRuns++
            Check ($context.Held -and $context.AcquireKind -eq 'Abandoned' -and $script:caseRuns -eq 1) 'UNRELATED_PROCESS_BLOCKED_RUN'
        } finally { if ($context.Held) { $mutex.ReleaseMutex() }; $mutex.Dispose() }
    }
    Case 'live-native-exact-owned-identity-denies-release' {
        $scriptPath = Join-Path $ArtifactDirectory 'wait-child.ps1'; $ready = Join-Path $ArtifactDirectory 'child-ready'; $release = Join-Path $ArtifactDirectory 'child-release'
        [IO.File]::WriteAllText($scriptPath, 'param($Ready,$Release); [IO.File]::WriteAllText($Ready,"ready"); $w=[Diagnostics.Stopwatch]::StartNew(); while(-not [IO.File]::Exists($Release) -and $w.Elapsed.TotalSeconds -lt 30){Start-Sleep -Milliseconds 50}')
        $child = Child $scriptPath ('"' + $ready + '" "' + $release + '"')
        try {
            WaitFile $ready; $identity = Get-CompletedDialogOwnIdentity $child.Id 'probe'
            $proof = Get-CompletedDialogStandProof (Snapshot (NativeRows @($child.Id))) @($identity)
            Check (-not $proof.Reusable -and $proof.RelevantInventory[0].Kind -eq 'OWNED_SURVIVOR') 'LIVE_OWN_IDENTITY_ACCEPTED'
        } finally { [IO.File]::WriteAllText($release, 'stop'); Check ($child.WaitForExit(5000)) 'OWN_CHILD_EXIT_NOT_CONFIRMED' }
    }
    Case 'native-descendant-survives-parent-and-denies-release' {
        $rootScript = Join-Path $ArtifactDirectory 'parent.ps1'; $childScript = Join-Path $ArtifactDirectory 'descendant.ps1'
        $parentReady = Join-Path $ArtifactDirectory 'parent-ready'; $childReady = Join-Path $ArtifactDirectory 'descendant-ready'; $parentRelease = Join-Path $ArtifactDirectory 'parent-release'; $childRelease = Join-Path $ArtifactDirectory 'descendant-release'
        [IO.File]::WriteAllText($childScript, 'param($Ready,$Release); [IO.File]::WriteAllText($Ready,[string]$PID); $w=[Diagnostics.Stopwatch]::StartNew(); while(-not [IO.File]::Exists($Release) -and $w.Elapsed.TotalSeconds -lt 30){Start-Sleep -Milliseconds 50}')
        [IO.File]::WriteAllText($rootScript, 'param($Child,$ParentReady,$ChildReady,$ParentRelease,$ChildRelease); $i=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME "powershell.exe"),(''-NoProfile -File "''+$Child+''" "''+$ChildReady+''" "''+$ChildRelease+''"'')); $i.UseShellExecute=$false;$i.CreateNoWindow=$true;$p=[Diagnostics.Process]::Start($i);[IO.File]::WriteAllText($ParentReady,[string]$p.Id);$w=[Diagnostics.Stopwatch]::StartNew();while(-not [IO.File]::Exists($ParentRelease) -and $w.Elapsed.TotalSeconds -lt 30){Start-Sleep -Milliseconds 50}')
        $parent = Child $rootScript ('"' + $childScript + '" "' + $parentReady + '" "' + $childReady + '" "' + $parentRelease + '" "' + $childRelease + '"')
        $descendant = $null
        try {
            WaitFile $parentReady; WaitFile $childReady
            $descendant = [Diagnostics.Process]::GetProcessById([int][IO.File]::ReadAllText($childReady)); $null = $descendant.Handle; $ownedChildren.Add($descendant)
            $parentIdentity = Get-CompletedDialogOwnIdentity $parent.Id 'scenario-worker'; $childIdentity = Get-CompletedDialogOwnIdentity $descendant.Id 'observed-descendant'
            $proof = Get-CompletedDialogStandProof (Snapshot (NativeRows @($parent.Id,$descendant.Id))) @($parentIdentity) @($parent.Id)
            Check (-not $proof.Reusable -and $proof.RelevantInventory[0].Id -eq $descendant.Id) 'LIVE_DESCENDANT_NOT_DISCOVERED'
            [IO.File]::WriteAllText($parentRelease,'stop'); Check ($parent.WaitForExit(5000)) 'OWN_PARENT_EXIT_NOT_CONFIRMED'
            $orphan = Get-CompletedDialogStandProof (Snapshot (NativeRows @($descendant.Id))) @($parentIdentity,$childIdentity)
            Check (-not $orphan.Reusable -and $orphan.RelevantInventory[0].Kind -eq 'OWNED_SURVIVOR') 'ORPHAN_KNOWN_IDENTITY_ACCEPTED'
        } finally { [IO.File]::WriteAllText($parentRelease,'stop'); [IO.File]::WriteAllText($childRelease,'stop'); if ($descendant) { Check ($descendant.WaitForExit(5000)) 'OWN_DESCENDANT_EXIT_NOT_CONFIRMED' }; Check ($parent.WaitForExit(5000)) 'OWN_PARENT_EXIT_NOT_CONFIRMED' }
    }
    Case 'untracked-potential-orphan-blocks-but-is-not-cleanup-owned' {
        $identity = [pscustomobject]@{ Id=15010; CreatedUtcTicks=100L; SessionId=11; Role='probe' }
        $proof = Get-CompletedDialogStandProof (Snapshot @((Row 15011 15010 200))) @($identity)
        Check (-not $proof.Reusable -and $proof.RelevantInventory[0].Kind -eq 'POTENTIAL_DESCENDANT') 'UNKNOWN_ORPHAN_ACCEPTED'
    }
    Case 'older-child-of-reused-parent-pid-is-unrelated' {
        $identity = [pscustomobject]@{Id=15030;ParentId=0;SessionId=[Diagnostics.Process]::GetCurrentProcess().SessionId;CreatedUtcTicks=300L}
        $proof = Get-CompletedDialogStandProof (Snapshot @((Row 15030 0 300),(Row 15031 15030 200 'StandProcess'))) @($identity) @(15030)
        Check $proof.Reusable 'OLDER_FOREIGN_CHILD_BLOCKED_RUN'
    }
    Case 'reused-pid-does-not-match-owned-identity' {
        $identity = [pscustomobject]@{ Id=15020; CreatedUtcTicks=100L; SessionId=11; Role='probe' }
        $proof = Get-CompletedDialogStandProof (Snapshot @((Row 15020 0 300))) @($identity)
        Check ($proof.Reusable) 'PID_ONLY_OWNERSHIP_MATCH'
    }
    Case 'potential-descendant-unreadable-identity-denied' {
        $identity = [pscustomobject]@{ Id=15022; CreatedUtcTicks=100L; SessionId=11; Role='probe' }
        Denied { Get-CompletedDialogStandProof (Snapshot @((Row 15023 15022 0))) @($identity) } 'OWNERSHIP_UNREADABLE'
    }
    Case 'production-wrapper-uses-post-acquire-entry-before-supervisor' {
        $tokens=$null; $errors=$null
        $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Test-CompletedDialogs.ps1'),[ref]$tokens,[ref]$errors)
        Check ($errors.Count -eq 0) 'WRAPPER_SYNTAX_INVALID'
        $calls=@($ast.FindAll({param($node) $node -is [Management.Automation.Language.CommandAst]},$true))
        $enter=@($calls|Where-Object {$_.GetCommandName() -eq 'Enter-CompletedDialogStandLease'})
        $supervisor=@($calls|Where-Object {$_.Extent.Text -match '^& .*Invoke-DocViewUiScenario\.ps1'})
        Check ($enter.Count -eq 1 -and $supervisor.Count -eq 1 -and $enter[0].Extent.StartOffset -lt $supervisor[0].Extent.StartOffset) 'PRODUCTION_POST_ACQUIRE_ENTRY_NOT_CONNECTED'
    }
    Case 'release-unreadable-ledger-denied' {
        $context = Context; $context.CaseStarted=$true; $context.CaseSucceeded=$true
        Denied { Get-CompletedDialogReleaseProof (Join-Path $ArtifactDirectory 'missing-ledger.json') $context { Snapshot } } 'OWN_LEDGER_MISSING'
    }
    Case 'release-unreadable-inventory-denied' {
        $context = Context
        Denied { Get-CompletedDialogReleaseProof '' $context { [pscustomobject]@{Readable=$false;Rows=@()} } } 'STAND_INVENTORY_UNREADABLE'
    }
    Case 'clean-release-proof-after-case-exits' {
        $mutex=PrivateMutex 'clean'; $context=Context 'New'; $ledger=Join-Path $ArtifactDirectory 'clean-ledger.json'
        try {
            Enter-CompletedDialogStandLease $mutex $context { Snapshot }; $context.CaseStarted=$true; $context.CaseSucceeded=$true
            Save-CompletedDialogGuardJson $ledger ([pscustomobject]@{Version=1;Known=@([pscustomobject]@{Id=15030;CreatedUtcTicks=100L;SessionId=11;Role='probe'})})
            $proof=Get-CompletedDialogReleaseProof $ledger $context { Snapshot }
            Check ($proof.Success -and $proof.Reusable -and $proof.RelevantInventory.Count -eq 0 -and $proof.KnownIdentityCount -eq 1) 'CLEAN_RELEASE_PROOF_FAILED'
            Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'clean-release-proof.json') $proof
        }finally{if($context.Held){$mutex.ReleaseMutex()};$mutex.Dispose()}
    }
    Case 'preexisting-console-host-is-launcher-lifetime-only' {
        $context=Context; $context.CaseStarted=$true; $context.CaseSucceeded=$true
        $owner=Row $PID 0 100; $hostRow=Row 15170 $PID 101
        $hostRow | Add-Member -NotePropertyName Name -NotePropertyValue 'conhost.exe'
        $context.Preflight=[pscustomobject]@{ConsoleHosts=@($hostRow)}
        $ledger=Join-Path $ArtifactDirectory 'console-host-ledger.json'
        Save-CompletedDialogGuardJson $ledger ([pscustomobject]@{Version=1;Known=@($owner,$hostRow)})
        $proof=Get-CompletedDialogReleaseProof $ledger $context { Snapshot @($owner,$hostRow) }
        Check ($proof.Success -and $proof.Reusable) 'EXACT_PREEXISTING_CONSOLE_HOST_BLOCKED_RELEASE'
        $child=Row 15171 15170 102 'StandProcess'
        $proof=Get-CompletedDialogReleaseProof $ledger $context { Snapshot @($owner,$hostRow,$child) }
        Check (-not $proof.Reusable -and $proof.RelevantInventory.Count -eq 1 -and $proof.RelevantInventory[0].Id -eq 15171) 'CONSOLE_HOST_CHILD_WAS_EXEMPTED'
        $changed=Row 15170 $PID 103; $changed | Add-Member -NotePropertyName Name -NotePropertyValue 'conhost.exe'
        $proof=Get-CompletedDialogReleaseProof $ledger $context { Snapshot @($owner,$changed) }
        Check (-not $proof.Reusable) 'REUSED_CONSOLE_HOST_ID_WAS_EXEMPTED'
        $renamed=Row 15170 $PID 101 'StandProcess'; $renamed | Add-Member -NotePropertyName Name -NotePropertyValue 'DocView.exe'
        $proof=Get-CompletedDialogReleaseProof $ledger $context { Snapshot @($owner,$renamed) }
        Check (-not $proof.Reusable) 'NON_CONSOLE_PROCESS_WAS_EXEMPTED'
    }
    Case 'returned-mutex-does-not-certify-failed-case-success' {
        $context=Context; $context.CaseStarted=$true
        $proof=Get-CompletedDialogReleaseProof (Join-Path $ArtifactDirectory 'clean-ledger.json') $context { Snapshot }
        Check ($proof.Reusable -and -not $proof.Success) 'FAILED_CASE_RELEASE_CLAIMED_SUCCESS'
    }
}finally{
    foreach($child in $ownedChildren){
        if(-not $child.HasExited){$child.Kill(); if(-not $child.WaitForExit(5000)){throw 'OWN_REGRESSION_CHILD_SURVIVED'}}
    }
    $remaining=@($ownedChildren|Where-Object {-not $_.HasExited}).Count
    $finalNativeRows=NativeRows @($ownedChildren|ForEach-Object {$_.Id})
    $result=[pscustomobject]@{Task='B04-R1';Passed=@($results|Where-Object Passed).Count;Failed=@($results|Where-Object {-not $_.Passed}).Count;Cases=$results;RemainingOwnNativeChildren=$remaining;NativeChildren=$ownedChildren.Count;NativeFinalProcessSlice=@($finalNativeRows);Gui=$false;Sql=$false;SharedLeaseUsed=$false;SourceSha=(& git rev-parse HEAD);GuardSha256=(Get-FileHash -LiteralPath "$PSScriptRoot\CompletedDialogStandGuard.ps1").Hash;WrapperSha256=(Get-FileHash -LiteralPath "$PSScriptRoot\Test-CompletedDialogs.ps1").Hash;TestSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;FinishedUtc=[DateTime]::UtcNow.ToString('o')}
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'result.json') $result
    foreach($child in $ownedChildren){$child.Dispose()}
}
$result|ConvertTo-Json -Depth 7
if($result.Failed -or $result.RemainingOwnNativeChildren -or $result.NativeFinalProcessSlice.Count){exit 1}
