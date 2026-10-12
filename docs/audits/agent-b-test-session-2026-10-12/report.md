# INC48 — Agent Б diagnostic checkpoint, 2026-10-12

**Dual-backend read/render diagnostics verified; original incidents and the complete assignment remain open.**

Product/source checkpoint: `ca4c03ab`, branch `codex/agent-b-image-fidelity-2026-10-12`. Coordinator follow-up `601acad2` has been read and fast-forwarded: INC48-6…9 belong to А; Б continues annotations/stamps/integrity. Baseline fidelity47 is still `d39c8cd35c4390089772b71376e85e2453d15c8a`, and was not replaced by this modified-source proof.

## Implemented

- Optional bounded `PageReply.Failure`, shared by **Managed and Native**, with compiled backend label even if loading its DLL fails. Existing error codes and acceptance limits are retained.
- TIFF/Wang refusal facts identify envelope, record/mark, encoding/codepage, font/rotation/DIB feature, orientation, selected-tag feature/budget and raster/open stage where available. Unknown formats remain explicit refusals; annotations are neither removed nor silently ignored.
- Integrity failures distinguish byte length, magic format and page count, with expected/actual values. Parent events include image/page, request CommandId, opaque archive-copy identity, worker PID and current disk executable SHA256. Outer document scopes are retained. Disk hash is diagnostic inventory, not a loaded-image attestation.
- Source open distinguishes missing/access/sharing/lock failures; numeric HRESULT is retained. Sharing violation regression produced `SharingViolation` and `0x80070020` on both backends.
- Stamp validation has distinct page/row/signature/artwork/base-frame/result reasons. Signature checks are preserved. Rows are validated before sorting so an invalid row can produce a typed reason instead of an incidental null dereference. Stamp failures retain the primary exception and its inner chain privately in `Exception.Data`; safe type/HRESULT/method-chain events precede the sanitized user-facing wrapper. This is not a new `InnerException` constructor on the sealed shared exception.
- Technical CSV extractor: `tools/validation/image-fidelity-47/Export-Incident48Diagnostics.ps1`. Uses the existing JSONL pipeline, no new logger or product configuration. Exports selected facts, not raw exception messages, arbitrary fields, source paths or credentials.

## Verification

Actual Managed worker: **12 checks PASS**. Actual Native worker: **12 checks PASS**. No failed checks in final runs. Both worker builds and the parent/application harness build passed; existing nullable warnings remain (no claim of warning-free build).

Per backend: independent hand-written TIFF renders the expected 256 all-white BGRA bytes; byte/format/page mismatches refuse; unknown Wang header yields `WangEnvelope/EnvelopeRejected/UnsupportedHeader`, actual 999 and codepage1251; missing file refuses; an exclusive file lease produces a real Windows sharing violation. Other checks reject an invalid diagnostic backend, retain a primary exception, exercise service failure/inner-chain logging, verify actual parent event2110/2111 correlation and facts, and verify original fixture SHA256 unchanged. Each worker is owned, finite, awaited and disposed; the parent persistent worker is disposed in finally. Fixture directories are cleaned in finally.

Evidence outside Git: `C:\docView_migration\artifacts\AgentB-Incident48\diagnostics-dual-backend`.

- managed.txt SHA256 `8C455FC26C6BBA3C4799BDEE03E3011DCAF614D54B03A307EB40D84E8FA20455`
- native.txt SHA256 `4209C5B9FE952130167ABE0438982A0C9D8CEAEAA764AB4BF659603F699694F0`
- Extractor smoke: two input lines, one malformed, one selected event. Reason retained; an unselected secret-bearing message was not exported.

Reproduce from checkout (Windows/.NET10 SDK; build each backend first):

```powershell
dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj -c Release -m:1 -p:DocViewTiffBackend=Managed
dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj -c Release -m:1 -p:DocViewTiffBackend=Native
dotnet run --project tests/DocView.Incident48.Imaging.Tests -c Release -- Managed "$PWD/src/DocView.Imaging.Worker/bin/tiff/Managed/Release/net10.0/win-x64/DocView.Imaging.Worker.exe"
dotnet run --project tests/DocView.Incident48.Imaging.Tests -c Release --no-build -- Native "$PWD/src/DocView.Imaging.Worker/bin/tiff/Native/Release/net10.0/win-x64/DocView.Imaging.Worker.exe"
```

## Exact remaining work

Original cases11183/11300/11303/11389/11671: **NOT REPRODUCED**. The user cannot supply images and explicitly chose subsequent detailed logs. Available DS_doc readonly connection succeeded, but the incident IDs were absent from the available view. No SQL/rights/schema or archive bytes changed. Exact deployed build is unknown. Real-case outcomes must be decided from new logs, not this synthetic evidence.

Source review found a concrete stamp evidence contradiction: `EditingWorkerTransport.StampComposition.cs` returns non-null base evidence, and the service rejects it. New reason: `StampResult/BaseFileEvidenceRetainedAfterComposition`. The additional transport file is outside the explicit whitelist and remains unmodified. Exact correction and real-compositor regression requirement are handed off in `docs/handoffs/image-fidelity-47/findings.md`. Native stamp-artwork IPC still carries a generic refusal: that handoff also requests typed per-layer/stage details and their transport propagation. **Stamp diagnostics are not yet complete for those native refusals.**

Full fidelity47 baseline matrix, actual WPF displayed-pixel/reference proof, full roundtrip/output-fault matrix and rebuilt standalone toolkit remain pending after the priority incident work. No Full campaign, close122, fax or А UI/forms/save work resumed. Historical limited quality proofs are not today's broad PASS.

Protected DocumentEditingHostService.cs hash remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76`; user experiments are preserved. No shared guard or foreign-process cleanup used.
