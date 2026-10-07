# B04-R1 — executor guard correction for review

Assignment: coordinator `52915a389cfe70b8425d0f2014b323e51b709156`, ownership revision6.
Status: implementation and focused checks complete; awaiting coordinator review.
This follows the accepted 96-DPI SOURCE_REFERENCE_ONLY visual review. It does not
close BUI04-A-CLOSE-01, production parity, or the full B-UI-04 acceptance gate.

## Exact source and result

- Guard/wrapper implementation: `4698d2e876d59cb3ce9cf1f174fc6bd7ef36d55a`.
- Regression final native PID slice: `e520dc15dec6d84a5643ada131931f32ea9d470c`.
- Final tested tool/test source, including wrapper help correction:
  `466d6120f6074235daf8d3fc5c2b1565dd058359` (clean tracked checkout).
- Report SHA: first commit introducing this file, resolvable with
  `git log --format=%H --diff-filter=A -- docs/ui-parity/dialogs-final/r1/handoff.md`.
  The delivery receipt in `publication.json` records the exact report SHA after push.
- [Focused result](focused-result.json): 14 PASS, 0 FAIL; finished
  `2026-10-07T03:59:36.3710620Z`. Four native test children actually exited;
  remaining own children0 and final CIM slice for their retained PID handles empty.
  SHA256 for the guard, wrapper and tests is retained in that receipt.

Run from the B checkout:

```powershell
& tools/validation/ui-parity/Test-CompletedDialogStandGuard.ps1 -ArtifactDirectory (Join-Path $env:TEMP ('docview-b04-r1-' + [guid]::NewGuid().ToString('N')))
```

PowerShell parsing and `git diff --check` verify the scoped scripts. No C# code
changed, so no new dotnet format/build/full2141/68-test run was performed. The
previous build, format, portable tests and visual receipts remain historical.
No GUI, SQL, fixture mutation, or shared stand lease was used by this regression.

## Corrected guard

`Enter-CompletedDialogStandLease` performs a fresh local process/fixture-runner
inventory after every successful normal/new/abandoned acquisition of
`Global\DocView.AgentAB.StandLease`, before invoking the unchanged shared supervisor.
Unavailable inventory or ownership denies the case. A busy lease/stand is an
immediate denial; no foreign process cleanup, ACL change or occupied-UI waiting.
Native CIM calls have five-second operation timeouts. Command lines are inspected
only in memory, never returned in the sanitized inventory or logged.

The worker journals CIM identities (PID, creation time, session) for itself, the
lease owner, probe and observed descendants using atomic JSON replacement. Driver
calls have a fresh occupancy proof before and after. The normal probe exit and
owned cleanup require successful finite WaitForExit and actual HasExited. Final
worker/root proofs examine remaining exact identities and potential orphan children.
A possible orphan blocks reuse and is never cleanup ownership. PID reuse alone
cannot prove an owned process remains alive. Unknown ownership fails closed.

One wrapped finite host invocation is the case boundary. Its internal UI phases
are not independent worker launches; driver children must drain before the next
action. Before release-success, the root writes a fresh relevant inventory and
requires both case success and reusable stand. Mutex return is recorded separately
and does not turn a failed case, unreadable inventory or live child into success.
The first typed case failure survives a later release failure.

The immutable shared supervisor/driver are unchanged. The guard's fixture proof
uses the exclusive shared lease plus observable canonical DocView fixture runners;
it issues no SQL query and does not certify arbitrary unleased work on another
machine or an unrecognized external runner. Such work still needs coordination.

## Focused evidence and first denial

The regression uses controlled inventories for the post-acquire race, new acquire,
unreadable read/ledger and clean release paths. The real production wrapper is
parsed to verify its acquire entry precedes supervisor launch; this is wiring proof,
not a new production GUI run. Actual hidden PowerShell processes and private named
mutexes exercise abandoned acquisition, an exact live owned process, discovery of
a child, and a child remaining alive after its parent exits. The final native check
covers only these owned test PIDs; it does not prove the shared stand is reusable.
All14 case names and outcomes are retained in [focused-result.json](focused-result.json).

The first native inventory smoke denied launch with `STAND_INVENTORY_UNREADABLE`:
253 rows, one generic PowerShell runner with unreadable command line (PID8232).
[First-denial receipt](first-native-denial.json) explicitly records that the original
time was not retained and that the source was an in-progress working tree; it does
not invent a committed-source run. No raw command line, GUI or SQL was recorded.
The later [read-only inventory check](native-inventory-check.json) is separately
attributed to the tested source. It also certifies no acquired lease or GUI launch.
Neither denial was bypassed by excluding that process, changing rights or killing
foreign processes. The regression itself has no failed case; its deliberately denied
cases assert the denial, with a separate first-test-failure artifact if an assertion
fails. Initial successful 12/14-case private receipts are not substituted for the
final committed-source result.

## Frozen scope and delivery

Product `651c11c597447a40b71d83008df420515fe89bf0`, all31 Views and picker lifecycle
are unchanged. Evidence `2192fce73b03a1d5ab7afdb2814574dcc4be38af`, all236 exact PNG
exclusions and139 inventory IDs remain unchanged. No new images. Coordinator
ownership/state/task files, shared supervisor/driver, C# probe, DB and runtime
configuration are unchanged. SearchDocumentPicker remains frozen pending exact
accepted-blob transfer; BUI04-A-CLOSE-01 remains the A functional request.

Ordinary push is restricted to `codex/agent-b-legacy-ui`; no force or other refs.
The delivery receipt records report/source SHA and remote verification separately.
After publication, wait for coordinator review and poll only that branch every15
minutes. Screenshot bundles remain excluded from integration/main.
