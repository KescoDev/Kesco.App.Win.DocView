# A-DEV-01-C1 — originating recovery retention

Branch `codex/agent-a-development`; correction of ADEV-R1 from the
[coordinator review](agent-a-main-development-review-2026-10-06.md), under its
[explicit task](../tasks/agent-a-subset-recovery-retention-corrections.md).
This is executor evidence, not independent acceptance or completion of B13.

## Cause and correction

Unknown/partial subset P remained in desktop subsetResult, but an ordinary/fax
save Q replaced LastSaveResult. Root recovery could reach only Q, while P could
not yet open its remainder. The previous fake threw for local/fax save, so it
never reproduced this interleaving. Durable bytes alone did not provide a UI path.

Pre-fix regression commit `165d80bf1175b209ede987a167653aea76401f22` returns
distinct real P/Q observations for both fake local/fax entry points. All four
Unknown/partial × local/fax cases fail: after Q, readonly recovery receives Q
instead of P. The first failed TRX/normal native exit1 is preserved privately;
no later successes replace it. Baseline reviewed commit was `d44888e`.

Implementation `8fbab2e71b6d2d7a9375dea7e3f3e0edce7b5fec` adds one sequential
admission contract in the existing root. A new write is refused inside portable
execution while the originating result is unresolved or the subset companion
still awaits explicit disposition. The button remains invocable to display a
concise refusal; enforcement does not rely on WPF disabling. Platform local/fax/
subset entry points enforce the same hold before creating a window. Completed
first P alone does not release its companion hold. Recovery, reopen, draft review
and close retain their existing entry points. No journal enumeration/store,
second save engine, guessed IDs or automatic content replay is added.

The originating observation is also captured before ordinary/fax/subset window
cleanup, including late results during cancellation. Exact monotonic recovery is
retained before failed close can prevent its return; the pinned second result
stays with the remainder owner. Null/cancel/failed cleanup/reopen cannot replace
or resolve P. Confirmed complete/no-effect terminal P plus explicit resolved
remainder releases admission. A cancelled later Q review retains the previous
completed handle and explains cancellation rather than claiming a new save.

Contract was recorded before production edits in the
[feature assignment](../features/agent-a-b13-subset-desktop-assignment.md#a-dev-01-c1-retentionadmission-contract-before-correction)
and [DIV-137](../legacy-divergences.md#div-137--последовательное-сохранение-с-доступным-восстановлением).
DIV is the delegated agent decision, not separate user approval. Persistence,
DataAccess, SQL, server-visible reads/writes/fields/procedures and gates are unchanged.

Source paths:

- `src/DocView.Presentation.Core/DocumentSave/DocumentSaveStandViewModel.cs`:
  shared admission, exact handle retention and failed-cleanup recovery observation.
- `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveStandDesktop.cs`:
  direct entry-point gate and actual pre-cleanup save observation.
- `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveStandDesktop.Subset.cs`:
  explicit companion resolution hold.
- `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveStandDesktop.Recovery.cs`:
  pre-cleanup capture; second remains separate.
- `tests/DocView.Tests/DocumentSaveSubsetDesktopTests.cs` and the existing
  root recovery regression: interleaved local/fax and lifecycle regression coverage.
- `tools/validation/subset-desktop/`: existing 14-case matrix plus two real-worker
  InterleavedFirst cases, local/UNC, under unchanged independent supervisors.

## Source identity and evidence

Final source/tools `fc220bdbdcbfc083301ad6953dd1cabcd94959cc` include only the
distinct Q screenshot-name correction after implementation. Same application
code; post-commit Release solution build 9.53s, zero warnings/errors. Focused
format and verify pass; scripts parse under PS5.1 UTF8 BOM; diff check passes.
No B-reserved view, MainWindow, shared resource/supervisor, project/package or
provider path is changed. Preserve the preexisting untracked root experiment.

Private evidence root: `%TEMP%\docview-recovery-retention-80318c1ecc774d85ab0c92e5891bf056`;
pointer `%TEMP%\docview-recovery-retention-evidence-path.txt`. TRX, canonical
operation/identity receipts, logs, fingerprints and PNGs stay private, not in Git.
Implementation, tested source and documentation-only report commit are distinct;
the final report SHA is obtained from `git log` after the report commit.

The first new GUI run at `8fbab2e`, `gui-interleaved-local-1`, correctly refused
Q throughout P recovery and admitted Q after disposition, but failed before Q
submission because a repeated screenshot used occupied `01-seed-options.png`.
It is FAIL, not a publication/exit PASS. Exact-owner failure cleanup and artifacts
are retained. `fc220bd` supplies distinct `09-q-options.png` without weakening
no-overwrite evidence, product bounds or GUI deadlines.

Final targeted `retention-targeted-final-1`: **67/67**, zero failures/skips,
normal native exit0, 100.67s. These include 37 portable subset cases, 27 existing
recovery cases and three actual-worker subset/remainder/restart cases. The added
13 cases exercise Unknown/partial P→Q for local/fax, ordinary unknown save/fax,
null/cancel Q, cancelled recovery, late observations during cancelled writes,
failed HWND/disposal cleanup, repeated refused commands, runtime reopen,
completed first with cancelled/failed remainder, proven no-effect results,
explicit disposition and subsequent actual new observation. The existing root
cancel test now verifies that the held save does **not** call the platform again.

Complete `gui-matrix-final-1`: **16/16**, all native exit0, ten local and six UNC
cases in one serial batch. It retains the entire previous 14-case matrix and adds
InterleavedFirst local/UNC; rows from the failed preliminary run are not combined
with this matrix. New cases refuse Q before/after reopen, partial readonly P,
cancelled approval, completed first with pending/cancelled remainder. After exact
explicit P completion/discard, Q is published once. A cancelled subsequent review
still recovers Q's exact canonical identities. Private catalog receipts verify
seed + P + Q = three distinct operations, one selected-page image and two unchanged
three-page originals/ordinary outputs; no first-image replay/replacement. Both
first and next canonical identities/operation IDs are retained in private receipts.

All 16 PID/start-time receipts were independently checked after the matrix:
no same-owner root remained. Scenarios assert unchanged original source hash and
joined tracked workers without forced cleanup. Actual PNGs inspected include
local refusal before reopen, UNC refusal after cancelled completion, and completed
distinct Q recovery in the final matrix, plus the preliminary corrected local run.
No layout redesign occurred; standard legacy visual reference remains source-only.

Commands from the checkout:

```powershell
dotnet build 'Архив документов.sln' -c Release --no-restore -v:q
tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory $privateEvidence -RunName retention-targeted-final-1 -Filter 'FullyQualifiedName~DocumentSaveSubsetDesktopTests|FullyQualifiedName~DocumentSaveRecoveryDesktopTests|FullyQualifiedName~SubsetDesktopUnknownFirst|FullyQualifiedName~SubsetDesktopUnknownSecond|FullyQualifiedName~SubsetDesktopActualWorker'
tools/validation/subset-desktop/Invoke-SubsetDesktopMatrix.ps1 -ArtifactDirectory $privateMatrix
tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory $privateEvidence -RunName retention-full-final-1
```

Full unfiltered `retention-full-final-1`: **2108/2108**, zero failures/skips,
normal native exit0, **553.22s**, one final full attempt. Existing SQL/save opt-ins
are both enabled; no filter, exclusion, schema/column verification, import,
reseed, worker deadline or supervisor change. Raw TRX and supervisor receipt pin
tested SHA `fc220bd` and actual PID/start time/normal exit. Tests are not proof of
SQL2008R2 runtime or production integrations.

Post-run discovery at the same source/binaries, both opt-ins, normal native exit0
in 2.53s: **2082 definitions/distinct TRX test IDs + 26 existing deferred cases =
2108 actual results**. The same three existing DocumentReleasePersistenceTests
data groups expand to 10/7/12 cases (+9/+6/+11); none was excluded. The former
2095 baseline increased by exactly the 13 added inline/fact regression cases.
Discovery output/receipt and reconciliation JSON remain private alongside TRX.

Fingerprints in `tested-binaries-final.json` cover the app, deployed imaging worker,
test assembly/test worker and both GUI scripts at the exact tested source.
Only this report/feature/progress documentation changes afterward; no runtime,
test or tool source changes. The initial failed regression and failed preliminary
GUI are preserved, and the single final matrix/full run are independently complete.

Stand coordination: before this batch, fetched B's published handoff/task at
`af57234e6276b8f8d0b04474de9e3f555f657960`; no active GUI/SQL reservation was
declared. Session10 was available with no foreign test/scenario process. GUI,
targeted actual-worker tests and full SQL/save tests were sequential; no B source,
foreign process or input was touched. After the matrix all 16 exact root owners
were closed. Final stand receipt at **2026-10-06 15:56:33 UTC** shows zero session10
DocView, imaging-worker or testhost processes and zero foreign testhosts. Both
the desktop and test SQL/save fixture are **released**; this is not a persistent
reservation. Existing marked UNC and synthetic source fixtures were reused;
no schema/baseline/system setup or production credentials were changed.

## Remaining gates

BUI-F06 remains OPEN/not reproduced; catalog-worker startup/read flakiness remains
OPEN/unexplained. No successful repeat closes either finding. Legacy visual
reference remains SOURCE_REFERENCE_ONLY, not matched runtime visual acceptance.
B13.01/B13.02 remain InProgress. No next rendition/printed/deletion/B14/browser
stage, production/native gate or new B visual transfer is authorized here.
Coordinator START-HERE/state/review are untouched; await review after own-branch push.
