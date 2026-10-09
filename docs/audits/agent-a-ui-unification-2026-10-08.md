# A-UI-UNIFY-01 — scoped handoff

Status: **COMPLETE_SCOPED / review requested**, not global UI or production acceptance. Product/capture source commit `141c24b774295c6723ae4c5230dd9d228c911531`, tree `08146694165182b1ec3b9566f43f741813e0e6ba`, baseline `533e5b7303dddcbe65c7aeb7bc13c9c7f45361d6`. Own branch `codex/agent-a-b15-b18-completion-2026-10-08`. Subsequent commits contain the report and a PowerShell 5 evidence-export serialization fix only; product and executed capture code are unchanged. B's prior integration pin `f7dd2b0` remains a distinct package; integrate this UI package only after review.

All 57 permitted existing paths reviewed: 18 changed, 39 retained with source-backed decisions. Inventory has 106 entries: 19 changed Window types, 40 unchanged permitted class entries, 33 B-reserved surfaces, 14 embedded/host/OS entries. Counts differ because MailingListWindow.cs contains two windows and MessagePane contains MessageColumns. Retained paths are SOURCE review, not a newly tested runtime claim. Sources, legacy/submodule pins and decisions: [inventory](../ui-parity/unification-2026-10-08/inventory.csv), [provenance](../ui-parity/unification-2026-10-08/provenance.json), [visual rules](../ui-parity/unification-2026-10-08/visual-spec.md). No paired legacy runtime was available; Designer/resx and previously accepted assessments are the reference.

## Changes and observed result

The 19 Window types now explicitly use existing Microsoft Sans Serif 11 DIP/system dialog colors. Shared visual additions are confined to VisualConsistency/FeatureVisuals.cs; existing Controls, handlers, public constructors, data bindings and functional layers are unchanged.

| Surface | Before → after, native inspection |
| --- | --- |
| MailHistory | At minimum 620×440 outer size the conversation list disappeared → proportional conversation/attachment/body regions preserve the list. |
| Print | Footer limited to narrow preview column → full-width wrapping footer, independently scrollable settings. Scale/orientation display uses Russian legacy resx captions; typed selection unchanged. |
| Scanner | Scan/cancel/close mixed into tall fields → footer remains outside scrollable settings. Native discovery found no scanners; no scan performed. |
| Incoming/Fax | Narrow headings clipped → bounded column widths/wrapping with horizontal scrolling; fax settings scroll independently. |
| Signature employee choice | Long substitute caption clipped → full multiline caption; existing cancel default and action delegates preserved. |
| Lookup, audit, columns, work/batch, shared membership, mailing list/editor, message send, signature removal/stamp, query review, compose | Common typography/background applied without reorganizing established semantics. Normal-size before/after native images inspected. |

Exact changed product paths and working-file SHA256: [product-hashes.json](../ui-parity/unification-2026-10-08/product-hashes.json). The source commit also adds isolated validation tooling; `git diff --name-only 533e5b7 141c24b` is the complete source/tools path list. The original untracked root DocumentEditingHostService.cs remains untouched, SHA256 `3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA`.

## Evidence and checks

- Release probe (including affected product) and supervisor builds: PASS, zero warnings/errors. Focused whitespace format and verify: PASS on changed product/new C# tool files; `git diff --check` PASS.
- 76 affected existing tests: PASS, 0 failed, 0 skipped. No full suite, benchmarks, SQL, schema verification or real mail/print/fax submission. Filter and command below.
- Roslyn source contract comparison: PASS for all 57 permitted paths. It compares lambda/event syntax, constructor parameters, SetBinding calls, default/cancel and command assignments. This supports manual diff review; it does not prove arbitrary runtime semantics.
- Three after invocations: features 7 windows, scanner 1, dialogs 13 = 21 window instances / 19 distinct changed types. Actual closure, normal exit code 0, no forced cleanup, owned Local mutex returned for all three. Three matching baseline invocations also exited normally. No inter-agent lease, foreign process inventory or foreign CommandLine dependency; common Guard untouched.
- 53 capture states per side, 106 total. **58 native images personally inspected**, including normal views of every changed type and representative minimum sizes; other generated captures are explicitly not accepted by mere existence. [visual-evidence.json](../ui-parity/unification-2026-10-08/visual-evidence.json) contains individual hashes, inspected flags, geometry, runtime assertions, ownership and release receipts. Raw PNG/TRX remain local, outside Git.
- Actual native DPI 96, work area 2560×1392 DIP, synthetic fixtures. Empty lists, 105 lookup rows with selection, disabled commands, busy work assignment, long Russian captions and financial-signature warning covered. Minimum-size representatives: lookup, mailing-list editor, message send, query review, history, print, incoming, fax and scanner. Query warning retains the explicit unrestricted-search consequence.
- Existing feature GUI assertions cover accepted-response-loss/reconciliation/no-resend/cancel/drain, lazy mail history, rendered print preview/fake acceptance/holds, incoming fake import/original retained, fax late-file/unknown/reconciliation and outgoing capabilities/no duplicate send. The added dialogs fixture does not invoke mutations. These are synthetic contracts, not production service acceptance.

Native capture uses only the owned HWND. The fixture awaits bounded paint settling after Show/resize and captures before original test actions. No global styling or private ViewModel state patching. Detached baseline worktree `C:\docView_migration\ui-unification-baseline-533e5b7` uses unchanged product at 533e5b7 plus identical additive capture tool. Baseline-only mode records the known history layout failure without treating it as accepted; ordinary mode fails on it.

Commands executed from repository root (PowerShell; outputs were successful):

```powershell
dotnet build tools/validation/ui-unification/Probe/DocView.UiUnification.Probe.csproj -c Release --no-restore -p:DocViewSkipPublishedWorkers=true -v:q
dotnet build tools/validation/ui-unification/Supervisor/DocView.UiUnification.Supervisor.csproj -c Release --no-restore -v:q
dotnet run --project tools/validation/ui-unification/Contracts/DocView.UiUnification.Contracts.csproj -c Release -- C:/docView_migration/docView 533e5b7303dddcbe65c7aeb7bc13c9c7f45361d6 C:/docView_migration/docView/docs/ui-parity/unification-2026-10-08/source-contracts.json
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-restore --filter 'FullyQualifiedName~MailingListTests|FullyQualifiedName~MessageSendViewModelTests|FullyQualifiedName~WorkspaceDisplayTests|FullyQualifiedName~SubstitutionTests|FullyQualifiedName~SharedFolderCoordinationTests|FullyQualifiedName~SignatureEmployeeChoiceTests|FullyQualifiedName~MailWorkflowTests|FullyQualifiedName~PrintWorkflowTests|FullyQualifiedName~ScannerLifetimeTests|FullyQualifiedName~IncomingPresentationLifetimeTests|FullyQualifiedName~FaxWorkflowTests' --logger 'trx;LogFileName=ui-unification-scoped.trx' --results-directory tools/validation/ui-unification/test-results -v:q
& tools/validation/ui-unification/Invoke-VisualProof.ps1 -Mode features
& tools/validation/ui-unification/Invoke-VisualProof.ps1 -Mode scanner
& tools/validation/ui-unification/Invoke-VisualProof.ps1 -Mode dialogs
```

Formatting used `dotnet format whitespace <project> --no-restore --include <exact changed paths>`, then the same with `--verify-no-changes`; projects were WPF, Probe, Supervisor, Contracts. Product logic did not change after tests/native runs; final tool formatting/build was repeated. Export-ReviewedEvidence verifies image hashes and successful release receipts before exporting. Its explicit inspection list is a record of human review, not a screenshot classifier.

Final exported JSON was read back independently: 19 after types, zero after layout failures, 58 inspected images. PowerShell 5 attaches collection metadata to a decoded array; the exporter now emits a plain array instead of a `{value, Count}` wrapper. This final report-serialization correction did not require re-running GUI/product tests.

## First failures and discarded evidence

Initial tool preparation hit PowerShell 5 encoding/Path.GetRelativePath incompatibility, CS0819 multiple `var` declarators and CS1674 on a non-disposable simulated store. Fixed before accepted runs. Early raster captures had transparent backgrounds/stretch and template repaint differences; synchronous Loaded/resize capture also raced DWM, yielding blank/stale-size native images. Replaced with awaited capture seam and bounded paint settling, reject all-black native captures. Earlier experiment images are excluded; only six settled-run directories in the manifest are accepted. Raster100/125/150/200 remain supplementary and are not native-DPI acceptance. Export initially wrapped a JSON array one level too deeply on PowerShell 5; corrected and all 106 native hashes verified. These were tooling failures, not hidden product failures. The actual baseline history minimum-size defect was fixed and its layout regression passes.

## Remaining work / blockers

1. **UI-THUMB-EMPTY OPEN:** the user's request to hide thumbnail lane AND splitter without selected image documents requires B-owned editor/shell changes. A sent the exact transition/persistence tests in [coordination issue](https://github.com/KescoDev/Kesco.App.Win.DocView/issues/3#issuecomment-6065437091); no implementation SHA/evidence received. It is not fixed by this package.
2. Native 125/150/200% DPI and paired legacy runtime remain unverified; no desktop-wide settings changed. Exhaustive keyboard traversal/accessibility-reader validation was not performed. Syntax/geometry checks do not replace those checks.
3. B-reserved/main/editor/save/output/electronic/web and OS surfaces have inventory only. Their global unification is not complete. Fax raw status/boolean/date display needs source-backed functional localization; raw values were deliberately preserved. See [integration-request](../ui-parity/unification-2026-10-08/integration-request.md).
4. Earlier B15–B18 production/service/device gates remain unchanged. UI success does not activate simulator replacement or establish production archive-save parity.

Messages are catalogued as 368 static UI literals plus 12 dynamic-message/content-boundary contracts. Real employee messages/mail/document contents were not copied into the report or edited. Dangerous defaults, Unknown/partial/denied outcomes and existing business wording were retained. All accessible whitelist work is complete within these limits; coordinator review remains required for integration.
