# A-IE-01 isolated validation

Use a clean `codex/agent-a-legacy-ie` checkout. Artifacts go to a fresh private TEMP
directory. No SQL/archive/production/registry changes or fixture preparation.

First build the standalone proof and console supervisor; after runtime acceptance,
build the desktop/LegacyHost and WPF HostProof. All commands must exit0 before
launch. Build output is ignored; never run a stale proof after a failed build.

```powershell
dotnet build tools/validation/legacy-ie/RuntimeProof/DocView.LegacyIe.RuntimeProof.csproj -c Release --disable-build-servers
dotnet build tools/validation/legacy-ie/RuntimeSupervisor/DocView.LegacyIe.RuntimeSupervisor.csproj -c Release --disable-build-servers
$runtimeEvidence=Join-Path $env:TEMP ('docview-ie-runtime-'+[guid]::NewGuid().ToString('N'))
./tools/validation/legacy-ie/Invoke-LegacyIeRuntimeProof.ps1 -ArtifactDirectory $runtimeEvidence

dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release --disable-build-servers
dotnet build tools/validation/legacy-ie/HostProof/DocView.LegacyIe.HostProof.csproj -c Release --disable-build-servers
$hostEvidence=Join-Path $env:TEMP ('docview-ie-host-'+[guid]::NewGuid().ToString('N'))
./tools/validation/legacy-ie/Invoke-LegacyIeRuntimeProof.ps1 -ProofKind Host -ArtifactDirectory $hostEvidence
```

Pinned guard `438ee53` (canonical Git blob `974e976e9e10a3ee3d4c63f3354284cfb416d845`)
filters foreign SessionId before runner/CommandLine checks. LF/CRLF checkouts share
the same source pin; receipts additionally retain the actual raw-file SHA256.
Current-session unreadable runner remains a denial. All GUI-only wrappers use
Local\DocView.AgentAB.StandLease. The merged B guards also scope the related
SQL/archive wrappers by session. Session isolation does not isolate shared data:
mutations of the same SQL/archive fixtures must still run serially. Don't run
relevant test runners concurrently in this desktop session.
Never weaken the guard, delete a first failure or kill unowned processes.

The wrapper verifies the guard hash, acquires the session lease then reads fresh
inventory; it tracks native identities and proves no owned survivor before release.
The independent console supervisor owns the existing browser job and 60s deadline;
the outer wrapper has 90s deadline. Stdout is bounded 16KiB; safe receipts contain
types/codes/counts/hashes, no raw pages/URLs/cookies/credentials. Native child Close
must exit normally; cleanup after failure remains FAILED, even if the lease is reusable.

Runtime PASS means three main completions/fixed JS/normal exit. It **does not**
make ResourceBoundaryValidated true. Negative iframe completion has its own bounded
timeout/result. Fixture records real HTTP GETs separately from TCP preconnects and
client disconnects. Chromium regression checks two loads, zero forbidden HTTP GETs,
normal exit; a TCP preconnect was observed and is explicitly retained in evidence.
Host proof checks actual parent/style/DPI/resize/minimize/restore, focus IPC,
denials/correlation, malformed input and Close/EOF; native keyboard and higher DPI
are not covered. See [handoff](../../../docs/features/legacy-ie-adapter/agent-a-handoff.md).
