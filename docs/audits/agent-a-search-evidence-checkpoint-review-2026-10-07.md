# Checkpoint review A-DEV-06 evidence — 07.10.2026

Branch head: `1acd232d2c5ded91a351d108cb96aa3bf11ac7e4` (merge of executor evidence `fa78101907f1c127890cfb5c61756751839486ca` with coordinator correction assignment `edd4c06dde984cbed0c5df99c7fd160ac54e0198`).
Product/source/test SHA remains `58ff295fa9f03894bbc690ddfb5528dd29439559`.
Previous review: [A-DEV-06 review](agent-a-search-workflow-review-2026-10-07.md).

## Outcome

**EVIDENCE CHECKPOINT RECORDED / A06-R1/R2 STILL OPEN.**

The executor evidence branch diverged from the earlier handoff before the coordinator correction was published, then merged the correction documents after completing diagnostics. Comparing `edd4c06..` to `1acd232d2c5ded91a351d108cb96aa3bf11ac7e4` shows only report/feature/progress and A-owned validation-tool changes. There is no product-code or test-code change, so the requested A06-R1/R2 fixes have not been implemented and no correction-specific tests exist yet.

The active assignment remains [A06-R1/R2](../tasks/agent-a-search-workflow-review-followup.md). This checkpoint does not open another functional stage and does not transfer READY_FOR_VISUAL files to B.

## New connected GUI evidence

The executor reports one connected synthetic search run on unchanged product `58ff295..`:

- 3 named checks passed: latest selection/open/refresh/Edit, cancel/reopen, owner shutdown with nested picker;
- application PID 18388 exited normally with code 0;
- own identity was absent after exit, fresh inventories were empty, and `StandReleaseSuccess=true`;
- no decoder child was observed; SQL, real native worker, production and legacy runtime were not exercised;
- one synthetic 616×588 after PNG was retained in TEMP, not committed.

The source of the finite wrapper and lease/exit checks was reviewed. Receipt/report provenance is internally consistent. Runtime execution remains **executor-reported**, not independently rerun by the coordinator. The PNG and raw receipts are private TEMP artifacts, so their hashes and visual content could not be independently verified; this is not visual-parity acceptance and no before/after comparison is accepted.

The earlier preflight refusals remain preserved rather than overwritten by the pass. Successful connected search means the broad “GUI blocked before launch” statement is obsolete for that run; it does not prove all shared-stand access is stable.

## Host/focus diagnosis

The A-only diagnostic records a captured synthetic reopen failure: after returning from SharedAccess/Lookup, the selected tree item changed from owner folder to the previous shared folder when the main window was reactivated. Explicitly focusing the owner TreeViewItem before semantic selection made the controlled route pass.

This is useful causal evidence for the private automation route, not a product fix and not an established root cause for all historical F06. Product source, MainWindow reserved views, shared UIA helper, lease guard and ACL were unchanged. Therefore:

- F06 remains **OPEN / focus-dependent synthetic reproduction / product cause unestablished**;
- catalog-worker startup read remains **OPEN / real catalog worker not exercised**;
- do not change the B-reserved MainWindow files without a separate exact transfer supported by a proven product defect.

The host report also distinguishes session/access facts without exposing command lines or controlling foreign processes. No ACL/UAC/session/OS configuration was changed.

## Scope and reservations

All 30 B-UI-05 reserved Views and immutable LegacyParityVisuals/CommandIcons remain unchanged. No Application/Persistence/DataAccess/SQL/project/shared-supervisor code changed. Evidence screenshots remain outside integration/main.

B head `863f63b5481ae91abe3b1309b45890196c1229a2` contains only the coordinator synchronization since assignment; B-UI-05 remains in progress and absence of remote product commits is not evidence of absent local work.

## Next action

A must now implement only A06-R1/R2 and the specified focused regressions. Do not repeat the successful 1965-test portable gate or the connected search GUI. Additional GUI is required only if the correction changes an observable owner-close path that cannot be covered deterministically by the focused adapter tests; state the reason before running it.

Coordinator did not run Windows, SQL or GUI. No production integration or acceptance is performed.
