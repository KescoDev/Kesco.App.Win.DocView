# Owned fixture whole-tree runner — API v1

Independent Windows x64 developer supervisor, with no product/package dependencies.
Only the root coordinator runs it after source review and desktop coordination.
The runner itself is a hidden `WinExe`; the expressly requested fixture is created
with `SW_SHOWNORMAL`. Actual visibility/HWND and native pipeline success require
separate fixture/desktop evidence. Building or parsing the wrapper launches no GUI.

Build from the local SDK/cache:

```powershell
dotnet restore tools/validation/visual-parity/OwnedFixtureRunner/OwnedFixtureRunner.csproj -p:Configuration=Release -p:DocViewTiffBackend=Native --source C:/Users/devadmin/.nuget/packages --locked-mode
dotnet build tools/validation/visual-parity/OwnedFixtureRunner/OwnedFixtureRunner.csproj -c Release -p:DocViewTiffBackend=Native --no-restore
```

The root creates a new QA request file before launch:

```json
{
  "SchemaVersion": 1,
  "FixtureExecutable": "C:\\Dev\\DocView\\tools\\validation\\visual-parity\\FixtureHost\\bin\\tiff\\Native\\Release\\net10.0-windows\\FixtureHost.exe",
  "FixtureSha256": "<mandatory exact 64-hex SHA256 of this owned helper image>",
  "Arguments": [
    "C:\\Dev\\StandRecovery-2026-10-25\\<new-case>\\fixture",
    "0",
    "ArchiveInitial"
  ],
  "OutputDirectory": "C:\\Dev\\StandRecovery-2026-10-25\\<new-case>\\supervisor",
  "DeadlineSeconds": 150
}
```

The example's fixture arguments are illustrative. The root supplies the actual
fixture's structured argument array, including its own fresh fixture output path.
The supervisor output directory must not exist. Request/evidence paths must be
absolute under `C:\Dev\StandRecovery-*\`; reparse ancestors are rejected.

Only two executable categories are accepted:

* `FixtureHost.exe` in the sibling `visual-parity/FixtureHost/bin/` build tree.
* `Legacy*Fixture.exe`, optionally with a version suffix such as `-v8`, under the
  root's own `C:\Dev\StandRecovery-*\` QA tree. The precise accepted name regex is
  `^Legacy[A-Za-z0-9]*Fixture(?:[-v0-9]*)?\.exe$`.

The exact helper SHA256 is mandatory and verified before creation. The image file
is kept read-open without write/delete sharing throughout the owned run. The
supervisor in default Fixture mode does not read/hash product executables. Protected
locations remain forbidden in all modes. Helper dependencies/native worker bundle pins remain the root fixture's
responsibility and must be independently retained.

Use the PowerShell 7 wrapper to return early while the fixture operates:

```powershell
$run = & tools/validation/visual-parity/OwnedFixtureRunner/Run-OwnedFixture.ps1 -RequestFile C:/Dev/StandRecovery-2026-10-25/<new-case>/request.json
# $run.OwnerFile provides exact created PID/start identity; later inspect $run.ResultFile.
# Wait for the fixture's own ready/actual HWND evidence before UI interaction.
```

The wrapper starts the hidden supervisor through `ProcessStartInfo.ArgumentList`
with `UseShellExecute=false`. It waits at most ten seconds for the atomic owner
receipt and returns the runner PID/start time, fixture PID and receipt paths. It
does not wait for the GUI/native operation, kill any process, or change settings.
If no receipt arrives within ten seconds, it reports the exact runner identity
and leaves startup/cleanup to that runner. Never kill the runner blindly during
the suspended-create-to-job-assignment interval; inspect exact startup state.

The runner performs these ownership steps:

1. Create a private unnamed Job Object and set only `KILL_ON_JOB_CLOSE`.
2. Call `CreateProcessW` with an explicit allowed application path and
   `CREATE_SUSPENDED`, `bInheritHandles=false`, inherited unchanged environment and
   the helper's directory as working directory. No shell, terminal, command
   processor, Run dialog, breakaway flag or environment mutation is involved.
3. Assign the suspended exact process handle to the job and confirm membership
   **before** `ResumeThread`. Assignment/startup failure terminates only the exact
   newly created never-resumed process, or its assigned job, before disposing handles.
4. Resume exactly once and atomically write `owner.json`, independent of fixture
   ready. This covers startup, native worker creation and export/reopen before
   any application ready receipt exists. Children inherit non-breakaway job
   containment, including children of the fixture's native workers.
5. Observe exact-root exit and job accounting/PIDs until the 30–180 second
   configured deadline (150 seconds default), measured from runner entry. After
   natural root exit allow at most five seconds for descendants to drain, still
   bounded by the original deadline.
6. On timeout, remaining children or supervisor failure, call `TerminateJobObject`
   only on the owned job. Observe cleanup for up to two seconds and then close the
   last job handle, which kills any still-contained processes. Forced cleanup is
   always incomplete evidence, even if the root exited with code zero.

Safe handles close process/thread/job handles; unmanaged PID buffers are freed in
`finally`. No GDI handles are used. The x64 native layouts include pointer-sized
working set/affinity/memory fields, the 144-byte extended job limits structure,
and pointer-sized job PID list entries. There are no global process kills or
foreign process enumeration. Termination uses the handles created by this runner.

`owner.json` records exact root PID/start time, executable/SHA256, arguments,
job-before-resume and confirmed membership, kill-on-close/no-inheritance/no-breakaway,
initial active job PIDs, requested deadline and explicit visibility caveat. It is
ownership metadata, **not** the fixture `ready.json`, UIA input-driver ownership
adapter, or a claim that native worker initialization succeeded.

`result.json` records root exit code/natural-exit observation, timeout/forced
cleanup/reason, final job accounting and active child PIDs, sampled observed job
PIDs and lifecycle observations. Fast child processes may exit between samples;
job total-process accounting records their existence without inventing their PIDs.
PID inventory failure is flagged and prevents a complete lifecycle result.

An unforced root code-zero exit with an empty naturally drained job uses
`OWNED_TREE_EXITED_REQUIRES_REVIEW`; everything else uses `INCOMPLETE_OR_FAILED`.
Behavioral acceptance remains OPEN in both cases. GUI actions, actual exported
bytes, native receipts and reopen behavior still require the coordinator's review.

Source/build-only handoff: no fixture, GUI, Settings or native worker was launched
by the author. The existing InteractionDriver source/binary pins were left frozen.

The additive, explicit `TargetKind: NativeMain` ordinary-app extension is described
in [NATIVE-MAIN.md](NATIVE-MAIN.md). It requires new medium review and root preflight.
Default Fixture requests, image allowlists and job lifecycle behavior are unchanged.
