# A-IMAGE-CORRECTIONS-02 scoped handoff

Product source `8ddc8aa09a3b87a355f65acb995b1d7df30431ee`, tree `4d8e3d180ad6918e867795586703248431570fb4`. Status: **SCOPED_HANDOFF_WITH_OPEN_GUI_GATES**, not full runtime/performance acceptance. Final package identities are in report.json. Candidate packages built from 40083496 are superseded for telemetry, preserved unchanged.

## Outcomes

- FIXED: preview-only workspace splitter, editor preview/Escape cancellation, view-owned frame sizing lifecycle, bounded post-layout demand coalescing, frozen thumbnail column reflow while held. A final unchanged viewport does not cancel/restart a render. Tests cover unchanged demand and page/revision/cancellation recovery. Runtime physical mouse/frame/DPI acceptance remains open.
- FIXED: editing worker headers now forward existing TIFF diagnostics to the parent logger. Actual selected API boundaries are opt-in, bounded to 32 retained intervals with explicit loss; union occupancy includes all completed selected calls, including omitted intervals. Nested calls count once. This includes callback IO and marshalling, is not exclusive codec CPU or whole GUI-action coverage.
- LEGITIMATE_REFUSAL: document 119 with no configured selected printer produced Unavailable / PrinterSelection / Unconfigured under command OperationId 435a5106-ea1a-4dcc-b1bc-e6a765018b54. No worker RequestId existed at this refusal. Typed evidence identifies this current failure; it does not retroactively classify all original B failures.
- Positive real GUI: existing Microsoft Print to PDF queue supplied only to the owned child. Chooser opened and cancelled on actual SQL-backed TIFF119 and PDF125. Physical submission was disabled and never invoked; both primary processes exited naturally. Single preparation observations: 3221.0821 ms TIFF, 2293.6219 ms PDF; default refusal 1795.6756 ms. No statistical performance conclusion.
- HARNESS_ISSUE: B pinned correction source 0e0083e11bab0e07ecf9e88f8e07a841878d2e18 confirms ID search uses Menu.Document / Menu.FindDocument, not absent toolbar Archive.FindDocument. Corrected keyboard splitter pilot passes. No search behavior workaround was added.
- HARNESS route/window-state mismatch observed during authorized B pilot: owned document and search windows were separate top-level windows; DocView.MainWindow was not returned by desktop UIA enumeration while real worker responses continued. Pilot did not reach editor/print. This does not prove a product hang. B must repair its owned-window readiness lookup and run the full repeat matrix.
- EXTERNAL_GATE: physical mouse helper failed OWNED_PHYSICAL_INPUT_UNAVAILABLE before first injected mouse-down in both owned attempts. Hold/release/Escape/lost-capture/frame/DPI runtime behavior is not declared PASS.
- EXTERNAL_GATE: heavy registered document rows exist but are absent from current principal's vwДокументы projection; startup legitimately rejects LaunchDocumentUnavailable. SQL rights/schema/data were not changed. Independent existing-file WPF+real-worker scenarios explicitly use simulated authorization and do not prove SQL/domain acceptance.

## Heavy-file evidence and test scope

119 has 200 pages; scan-1000 has 1000 pages. High-resolution mega-8 TIFF has eight 12000x16000 pages (192 Mp each), and mega-8 PDF is a separate high-resolution case. No new mega corpus or DB rows were created.

Managed and Native each passed 99 selected tests, zero failures/skips. They cover actual codec operations, interval containment/union, safe file forwarding/correlation, PDF/TIFF temp output and editor viewport recovery. Earlier print-specific focused tests passed; those unit gates do not replace real domain/printer acceptance.

Both backends passed eight actual-WPF/real-worker checks on each of TIFF1000, mega TIFF, PDF1000 and mega PDF: current frame, scrolling beyond eight to the final page, width grid, rapid scrolling, editor frame, selecting a page without rebuilding other thumbnails, rotate/undo/zoom retaining other-page thumbnails, source hash preservation and owned close. These 64 checks used the recorded worker hashes and simulated metadata/authorization. They preceded the final aggregate-only telemetry change, not the final package worker hashes.

Final package corpus smoke is recorded separately: nine source requests per backend including last page, overview and source ROI, unchanged streaming source hashes, actual compiled identity, frame parity and selected API union. One-shot wall time includes worker startup/IPC/response hashing; decode is inclusive. Individual TIFF intervals remain truncated where more than32 calls occurred. PDF requests do not establish PDFium coverage merely because TIFF identity probe calls appear in diagnostics. Whole-action library share remains UNKNOWN until B proves action/request mapping, common clock and collector completeness.

## Source-to-finding map

Resize: WPF MainWindow/Layout/WorkspacePanelSplitter, Content/ImageResizeGesture/DocumentContentSurface/ThumbnailLane/ThumbnailTilePanel, DocumentEditorSurface/Window, Core EditorViewportLoadCoordinator. Tests: DocumentEditorViewModelTests.ViewportRecovery.cs. Own PhysicalResizeProof.cs observes actual input without changing B toolkit.

Print diagnosis: Program printer resolution, EditorOutputFactsOwner cleanup/refusal, DocumentEditorSurface existing command error path; owned Test-EditorPrintChooser.ps1 independently verifies chooser/cancel without submission.

Tracing: Imaging.Contracts/Diagnostics/TiffBackendDiagnostics, Imaging/TiffCodec/Tiff.Managed/Tiff.Native/TiffDiagnostics, Infrastructure/Content/TiffDiagnosticLogging and EditingWorkerTransport, existing SafeDiagnosticFields. Tests TiffBackendIntervalTests and TiffDiagnosticForwardingTests. Protocol/ABI remain unchanged; opt-in default OFF. B runner sources are neither edited nor committed here.

## Boundaries and remaining gates

Cache OFF, schema checks OFF, default Managed, no silent native fallback, no SQL pattern/grant/schema modifications, archive overwrite OFF, fax paused, no physical print/mail/scanner/domain mutations. Protected DocumentEditingHostService.cs was not read or modified. Each invocation owns finite supervised descendants and explicitly releases its unique Local mutex; no shared lease or foreign cleanup.

Still open: physical resize matrix, full B corrected repeated performance profile, whole-action coverage/clock validation, current principal's heavy SQL document access and real domain acceptance. Compound 10–12.4-second thumbnail actions and PDF1000 editor-open 9.52 seconds remain baseline findings until the corrected profile proves before/after results; fresh authority reads were not removed. Package hashes and final corpus observations are provided as immutable evidence, not Native-winner or full performance acceptance claims.