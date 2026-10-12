# Agent Б: INC48 diagnostic handoff

Branch: `codex/agent-b-image-fidelity-2026-10-12`; input task `fa5cb966027c3a87548b69997501ac7a1f5ab23b`.

## Exact additional-file handoff, before edit

`src/DocView.Infrastructure/EditingWorkerTransport/EditingWorkerTransport.StampComposition.cs` is outside INC48's explicit read/render whitelist. It has not been edited.

The success constructor currently passes `SourceEvidence: frame.SourceEvidence`, directly contradicting its preceding comment and the overlay-service contract. `ProcessEditingArtifactProvider.Stamps.cs` forwards the result unchanged. `DocumentStampOverlayService.Composition.cs` rejects non-null evidence. Real page decoding normally supplies evidence, so tests using an evidence-free base frame miss this path.

Proposed exact correction: pass `SourceEvidence: null`. Add a regression through the real compositor with a base frame containing a valid `PageSourceEvidence`, valid placement/DPI, actual encoded artwork and nonempty layers. Require unchanged base pixels, composed pixels and coordinates, null output evidence, finite own-worker cleanup. This is a source-confirmed contract contradiction, **not attribution to the absent original incident files**. The new service reason is `StampResult/BaseFileEvidenceRetainedAfterComposition`.

Second required transport handoff: add optional typed technical failure details to `StampCompositionReply`, produce stage/layer/format/DPI failure in `StampCompositionHost`, validate and preserve it in this same transport file. Worker-render diagnostics already cover both TIFF backends, but a generic stamp-native reply cannot be reconstructed by the application after IPC. Do not claim that native stamp-artwork failures are already fully diagnosed.

An additive inner-exception constructor for the sealed `DocumentContentException` is a separate shared Application contract change, outside the current whitelist. Until coordinated, the original exception and its inner chain are retained in private `Exception.Data`, with safe chain/type/HRESULT/method events recorded before wrapping.

## Remaining evidence gates

- Original incident log/build/image bytes unavailable; user explicitly chose subsequent detailed logs instead of supplying images. Readonly DS_doc access succeeded, but the five incident image IDs were absent in the available view. No SQL or archive changes performed.
- Actual deployed SHA/worker identity was not established by the old user log. New refusals record backend, current on-disk worker SHA256, PID, opaque archive-copy identity and request correlation. Current disk hash is not a loaded-image attestation.
- Fidelity47 baseline matrix, independent WPF displayed-pixel comparison, full roundtrip/output-fault matrix and updated standalone toolkit are **pending**. INC48 focused regressions are not acceptance of these items; prior revision45 evidence remains bounded historical evidence.
