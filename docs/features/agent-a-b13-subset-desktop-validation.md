# A-DEV-01 — subset desktop validation

The original run below remains historical evidence. Coordinator review found
ADEV-R1 and requested correction, not acceptance. See the
[A-DEV-01-C1 retention handoff](../audits/agent-a-subset-recovery-retention-handoff.md)
for interleaved P/Q, ordinary/fax lifecycle, expanded GUI matrix and exact final
source/counts. Successful earlier 14-case runs did not exercise the defective path.

Correction executor evidence at `fc220bdbdcbfc083301ad6953dd1cabcd94959cc`:
Release zero warnings/errors; targeted **67/67**; complete serial local/UNC GUI
**16/16** (previous 14 plus interleaved P→Q on both stands); full unfiltered
SQL/save suite **2108/2108**, no failures/skips, normal exit0. Discovery reconciles
2082 definitions + 26 unchanged deferred cases. All GUI owners/worker exits and
source preservation checked; desktop/fixture released. See correction handoff
for first failures, exact implementation/report identity, commands and open gates.

Scope: supported standalone simulator archive, existing local/marked UNC stand,
actual isolated image worker. This is not whole B13, native SQL or production
acceptance. Assignment: [subset desktop](agent-a-b13-subset-desktop-assignment.md).
Task baseline `b2932ba0212052392787758ba763191a73214175`; accepted source
`0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64`.
Final implementation/tool checkpoint:
`f8024d7c4d2103b0f27f919dfbc5ec46816a23dd` (ordinary merge of coordinator
instructions; application fix `6a8ac4d`, prior feature commits `ae13cae`,
`0884a9e`, picker readiness `fada3bc`). Later documentation commits do not change
the tested application. No B changes were merged or frozen files edited.

## Implemented behavior

Actual complete source receipt → existing shared multi-page editor → captured
proper subset → existing save review/worker/preparation/coordinator → exact
first receipt → independently retained remainder. Save uses fresh original
review and source-owner dirty/Cancel/Discard closure before existing conditional
replacement. Discard affects only private remainder. Copy opens an independent
sealed lease, awaits real initial page rendering, then accepts ownership; the
original editor may close while another copy page renders lazily.

First unknown exposes readonly recovery and existing explicit missing-group
completion before remainder decisions. Second unknown pins its original second
ID; readonly recovery and cancelled/fresh completion approval never repeat
image submit. First result remains unchanged. Cleanup follows independent
canonical completion confirmation, not the approval dialog's return alone.

The new stand shutdown handoff verifies an exact completed preparation,
journal/target/backend/artifact and physically sealed independent stage before
releasing volatile selected-output leases. It preserves uncertain journal,
stage and companion files. Missing/altered/unsealed proof retains ownership;
native preparations are untouched. Early refusal keeps the live recovery
dependencies usable, with explicit retry. Late dependency teardown does not
advertise a usable runtime. This corrects a confirmed desktop recovery dead end;
it changes neither DB contracts nor native save authorization.

## Build and automated checks

Focused `dotnet format` and `--verify-no-changes` passed for changed C# files.
Post-commit Release solution build: zero warnings/errors, 9.95 seconds.
PowerShell scripts parse as UTF8 BOM on PS5.1. `git diff --check` passes.
Schema/column checks, import/reseed and baseline replacement were not invoked.

Targeted final run `subset-targeted-final-1.trx`: **27 passed / 0 failed / 0
skipped**, 81 seconds. Twenty-four portable cases cover captured revision/order,
annotations/exclusions/transforms, range/multiple empty/all/invalid selection,
double-submit joining, cancellation/late first receipt, unknown readonly recovery,
aborted proof, root-close join, failed copy handoff/disposal and cleanup retry;
negative durable handoff cases include absent/mismatched journal, unsealed stage
and native context. Three opt-in native-worker cases verify actual selected and
complementary PDF pages, source-owner exclusion, independently pinned first/second
restart recovery, cancelled/fresh required-group completion and publication counts.

Commands (all from the new checkout):

```powershell
dotnet build 'Архив документов.sln' -c Release --no-restore
$env:DOCVIEW_TEST_SAVE_STAND='1'
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore `
  --filter 'FullyQualifiedName~DocumentSaveSubsetDesktopTests|FullyQualifiedName~SubsetDesktopUnknownFirst|FullyQualifiedName~SubsetDesktopUnknownSecond|FullyQualifiedName~SubsetDesktopActualWorker'
tools/validation/subset-desktop/Invoke-SubsetDesktopMatrix.ps1 -ArtifactDirectory $freshPrivateMatrix
tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory $privateEvidence -RunName subset-full-final-1
```

Final full unfiltered `subset-full-final-1`: **2095/2095 PASS**, 0 failed,
0 skipped/not-executed; actual dotnet exit 0, normal supervisor exit, **585.43 s**.
Both documented SQL/save opt-ins were enabled; no filter or fixture preparation.
Supervisor SourceSha matches `f8024d7c4d2103b0f27f919dfbc5ec46816a23dd`.
With both SQL/save opt-ins, discovery is **2069 definitions**, matching **2069
distinct TRX test IDs** (baseline 2042 + 27 new cases). Existing deferred
MemberData accounts for 26 additional executed cases; its class executes 57.
Actual baseline 2068 + 27 = **2095**, matching final TRX counters/results.
All 27 new subset cases also passed in that unfiltered run.
Discovery without SQL opt-in is not the full-suite comparison (2030).

## GUI scope and evidence

Finite independent supervisor: 600-second scenario, 65-second step; scoped
existing UIA driver has eight-second action deadlines. Each case has its own
fresh marked GUID scope, actual source/worker and private artifacts. All input
is restricted to our PID/HWND in Nick session 10. Foreign windows/processes
are not activated or terminated. SQL fixtures are not changed by GUI runs.

Required matrix: local Save, Discard, Copy, UnknownFirst, UnknownSecond,
CloseChooser, CloseSave, CloseConfirm, CloseSubmit; existing UNC Save, Discard,
Copy, UnknownFirst, UnknownSecond. CloseSubmit requires an active actual owned
worker before root close. Success requires actual root exit 0, observed worker
exit, unchanged source hash and real catalog page/publication counts. Forced
cleanup is failure. Invalid/all-page inputs cannot be accepted.

**Final `gui-final-5/matrix.json`: 14/14 PASS**, each child has successful
`result.json`, native application exit 0 and final actual-root/worker-exit state.
All nine local and five UNC cases completed sequentially. This complete batch
is separate from the earlier partial/failed batches; receipts are not combined
to manufacture a successful batch. The final UNC copy, first-unknown,
second-unknown and second-complete screenshots were actually inspected in
addition to the chooser/decision/review/approval checkpoints.

Private evidence root:
`%TEMP%/docview-subset-desktop-5ac6633817a84621b87d7b049721b3a1`.
`final-source-binaries-2.json` records source SHA and hashes of application,
both worker apphosts, worker DLL, test assembly and scenario scripts. The earlier
fingerprint attempt used an incorrect `Worker` path in the WPF output; that
attempt is retained and superseded by the complete correct `ImagingWorker`
manifest. No binaries or raw private screenshots/logs/TRX/dumps enter Git.

Actual inspected checkpoints: chooser `03-chooser.png`, decision `06-remainder.png`,
fresh original review `07-replacement-review.png`, missing-second-group approval
`09-second-completion-approval.png`; prior Copy checkpoints show a genuine PDF
page after original closure. Source comparison is SOURCE_REFERENCE_ONLY, not
matched runtime or pixel/DPI acceptance. New forms are [candidates](../ui-handoff/agent-a-ready-forms.md),
not an expansion of B's current visual reservation.

## Preserved failures and limitations

Early portable test fixture omitted mandatory NewDocument person selection;
fixture was corrected, production validation retained. Initial native unknown
second exposed missing completion wiring; fixed by reusing the existing explicit
completion engine. An assertion mistook dormant durable ownership for a live
temporary lease; it now checks exact retained operation IDs. Unknown-first GUI
used `подтвержден` instead of the actual `подтверждён` status; corrected assertion
then exposed the real shutdown ownership defect described above. Native picker
readiness failures are retained; the bounded script awaits enabled filename/Open
controls instead of issuing premature input.

`subset-native-shutdown-1.trx` retains one failed catalog read on second reopen;
both recent private catalogs passed independent strict validation afterwards,
focused repeat and final 27-case run passed. This does not establish the original
failure's cause. Earlier native/GUI and `gui-final-3`/`gui-final-4` preserve actual
ten-second catalog-worker timeouts at startup. Direct identical-worker read
completed in 200 ms; instrumented startup runs are diagnostics, excluded from
acceptance. No deadline, memory bound, production predicate or shared supervisor
was relaxed. A successful repeat does not erase this intermittent limitation.

Unsupported gates remain closed: native Save-to-original/full RPC, master
merge/delete, arbitrary local overwrite, trusted recovery after a new process
without originating handle, B04/B06/B11 native follow-ups, SQL2008R2 runtime,
large-save performance, production external integrations and B14/browser
activation. Existing DIV-128/129/130/132 are unchanged. B13 stays InProgress.
