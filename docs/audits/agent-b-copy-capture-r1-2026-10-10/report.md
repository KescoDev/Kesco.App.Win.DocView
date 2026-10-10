# B-COPY-08-R1 / C08-R1 — FIXED_SCOPED, ready for coordinator review

The original Copy source is now captured synchronously before actor/access awaits. A shared edit or local page selection change during those reads produces **Conflict before capture consumption, preparation or archive discovery/write**. It cannot silently become a newer copy. Existing sole-consumer checks still refuse graph changes after capture. This corrective package is complete in B scope; merge/production acceptance is not claimed.

* Branch: `codex/agent-b-native-contracts-fax-2026-10-10`.
* Assignment/review base: `a66e62b0966f0b8377a36c2481ddf097546746fd`.
* Prior B product/report: `fcff87e529323bc4e3c7b342a165053275b32054` / `ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376`; prior report08 retained unchanged.
* **Verified corrective product: `70b7c35d2eb237829d17fcc51e03cbb46c8a638b`; tree `28eb6985bb0fc8d2c92ed0ad73cc5520f1fb36c5`.** Subsequent corrective report commit is documentation only.

## Fix and unchanged integration contract

`ShowCopyAsync(Window, DocumentReadContext, int, DocumentEditorViewModel, CancellationToken, bool selectedOnly=false)` is unchanged. Immediately after synchronous entry/admission checks it calls `CaptureArchiveCopy`: exact view reference, registered draft GUID, source owner key/origin/image, graph revision, owned immutable stable page-ID selection and original all/selected choice. No reference to the mutable SelectedPages set is retained.

`ShowOwnedAsync` requires that snapshot for Copy; there is no old-copy fallback. The fresh source read uses the original captured key. After actor/access reads and cancellation check, `CaptureArchiveSave(baseline, snapshot)` synchronously verifies exact view/draft/key/revision/private publication/selection, then performs the existing metadata capture. There is no await or dispatcher pumping between validation and capture. Fresh authority and the final shared-owner queue/preparation revision check remain required. Copy continues to create a distinct image in the captured destination, with no Replace, source checkpoint or retained page remainder.

Only two product files changed: NativeDocumentSaveDesktop.cs and its portable ArchiveSave capture bridge. Program/MainWindow/FeatureEntryPoints/localization and protected host are unchanged; no moving A source imported. A needs no new argument or runtime dependency to consume this fix after the coordinator merges the exact pin.

## Causal reproduction and provider seams

[first-causal/copy-capture.json](first-causal/copy-capture.json) records the old capture behavior with an internal controlled read/consumer seam installed: original revision **0**, already-running action in a second view of the **same real registry/draft**, publication reaches the first view at revision **1**, then the held fresh access read is released. Actual production ShowCopyAsync → ShowOwnedAsync accepts revision **1**, calls real DocumentSavePreparation and records one controlled archive write. Real SQL writes remain zero. Initial WPF hash is `BD57109B25C8C82E8C904B0224697BDBCE860B00A2EB4F0E356DE2D932C96ACF`. This is a pre-fix working build with the seam, not a claim that it is byte-identical to the coordinator base.

The harness invokes the actual internal desktop through reflection; it does **not** replace ShowCopyAsync or its capture method with a fake delegate. Existing synthetic EditingFixture providers and public host API supply two actual editor subscriptions, the Application owner/queue, graph mutation and observable publication. TaskCompletionSource barriers hold the fresh access read or actor read. The shared mutation starts before Copy entry; it is completed and its publication observed before releasing the Copy read. No timing delay, arbitrary Dispatcher flush or pixel buffering acts as a guard.

`NativeCopyCaptureProviders` is an optional **internal constructor seam**, absent in production. It supplies controlled fresh actor reads, the real DocumentEditingAccessService over read-only fixture properties/content, and the downstream capture consumer. The latter executes the real DocumentSavePreparation/registered sole consumer over synthetic artifact ports, validates the captured CopyImage destination/selection and records a write counter. It replaces the downstream archive chooser/staging/SQL pipeline in this proof; those windows and physical RPCs are not tested by this harness. Production defaults still use original ReadActorAsync/SQL access/archive services; there is no config switch, simulator fallback or new startup API.

The initial [first](first/copy-capture.json) also reproduced the wrong capture, but a harness shutdown error masked its final exception: a dirty synthetic owner was disposed before explicit shutdown review. The harness now calls its controlled discard interaction via PrepareShutdownAsync only after checking draft retention. [first-causal](first-causal/copy-capture.json) retains the product regression exception with normal process exit/owned cleanup. Both first receipts are preserved, with product and harness causes distinguished.

## Final checks

[Final production-path proof](final-product/copy-capture.json): **7 distinct scenarios, all correct**, actual owned parent HWND and real shared editor/consumer; no real SQL/device outputs.

| Scenario | Observed result | Captures / preparation calls / recorded archive writes |
| --- | --- | --- |
| Already-running shared edit during access read | Conflict; original revision 0 stays the expected version, newer revision 1 is not captured; edited draft retained | 0 / 0 / 0 |
| Already-running shared edit during actor read | Same refusal after fresh reads | 0 / 0 / 0 |
| Selection changes without graph revision change | Conflict, no mutable-subset recapture | 0 / 0 / 0 |
| Unchanged all-pages Copy | Original revision 1, two-page artifact, captured destination 41, distinct CopyImage | 1 / 1 / 1 controlled |
| Unchanged selected-subset Copy | Original stable first-page ID, one-page artifact, captured destination 41, no remainder | 1 / 1 / 1 controlled |
| Cancellation of held fresh read | Cancellation propagated, draft retained | 0 / 0 / 0 |
| Shared graph changes after capture | Existing sole consumer rejects captured revision 1 against current revision 2; no output/write | 1 / 1 rejected / 0 |

[Targeted TRX](tests/copy-capture-r1.xml): **5 passed, 0 failed, 0 skipped**. Two new portable owner/immutable-selection cases; existing CaptureArchiveSubset revision/stable-ID regression; original new-rendition SQL matrix for same and different destination. SQL matrix checks original InsUpd dispatch with destination document ID and NULL image ID, plus stale/revoked refusal before a second dispatch. Recording driver only; no real SQL calls. No full suite, previous fax/overwrite package or renderer matrix repeated.

Affected Proof build completed with **0 errors**. The source-changing build had six existing warnings (A-owned CS4014 plus two CA1416/three xUnit2031 test warnings); the final incremental build had zero warnings/errors. [Binary hashes](binary-hashes.json) pin the actual WPF/Core/Application/proof/test outputs. Final loaded WPF SHA256 **91525F2233A0D4B67C04E6C02DE489F1EE7539C38878974129EC8F82D8DC9AD4** matches the receipt; portable and actual GUI Core hashes agree. Intermediate `final` receipt is superseded by `final-product` after adding the portable tests and rebuilding the proof.

[Final supervisor](final-product/supervisor.json) records Success=true, SharedLock=false, MutexReturned=true, OwnExitProven=true; both owned PID/birth/session identities exited. Zero remaining own windows. Synthetic outputs are released and the synthetic drafts explicitly discarded only during owned teardown after retention assertions. **STAND_RELEASED** applies only to the owned invocation, with no common stand lock or foreign cleanup.

## Handoff and preserved scope

All five task requirements are met: before-await snapshot, exact post-read refusal, unchanged ShowCopy signature/no weakened fallback, deterministic real capture regression with positive all/subset/cancel controls, retained after-capture sole-consumer refusal. The optional constructor seam defaults to null; A's existing constructor and Copy call remain compatible. The coordinator can review the exact pin and perform the planned merge; this report does not start functional NativeFax main wiring or other new product work.

Protected DocumentEditingHostService.cs source was not read or edited for the fix; its public API is exercised by the fixtures. Original local/untracked experiments are preserved. Prior reports08 are retained. No main/integration/legacy/submodules/tags/common registry changes, force/reset/clean/rebase, SQL DDL/options/grants, cache/schema probes, actual archive mutations, devices, domain or publication. Independent DS resolution/common diagnostics are unchanged. ADR0007 and C08-I1/C08-I2/USER_DEFERRED gates remain with their assigned owners. Stop after this handoff for coordinator review as instructed.
