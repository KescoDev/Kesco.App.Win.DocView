# B50 + B51 — scoped source/worker handoff, integration pending

12.10.2026. Branch `codex/agent-b-found-tiff-2026-10-12`. Coordinator tasks: `3951d596` (B50), `3ef242b3` (B51).

**PARTIAL / NOT_READY_FOR_PRODUCT_ACCEPTANCE.** Independent assigned source changes and finite checks are published. B51 production routing and editor scheduling still require exact owner integration; three existing editor thumbnail tests fail. This report does not declare the whole task, production, original TIFF cases or merged runtime PASS. No moving A ref imported; no main/integration/submodule changes.

Product source: **54e51e8e00897fc2c8911786708f6bcf9ef020f9**, tree **0c674fb1b05dbb3506f0972f675dec1724a41807**. Main package `65385ff5`; bounded source-selection/stamp logs and overlay-port regression `54e51e8e`. Workers below were rebuilt at `65385ff5`; worker/imaging source is unchanged in `54e51e8e`. GUI/client checks used the working source subsequently committed in those two commits. Earlier full-corpus binaries were built from the same product edits before the source commit; their distinct hashes are retained in local receipts, not conflated with the final worker hashes.

## Block status

| Block | Result | Remaining acceptance |
|---|---|---|
| B50-WAIT | SOURCE_FIXED, scoped actual GUI PASS | A startup common-logger attachment and actual page-loading scope wiring; real-domain compound transition |
| B50-FOUND | Shared grid hard clipping fixed; clean/existing-profile GUI PASS at 96 DPI | Native 150%/other DPI and original user-specific discrepancy not reproduced |
| B50-TIFF | Stamp base-evidence defect fixed; deterministic actual compositor + displayed layers PASS, both backends | All ten original ImageId cases REAL_NOT_VERIFIED; no original files |
| B50-TIFF-DIAG | DIAGNOSTICS_READY for numeric TIFF/Wang/open/metadata and bounded stamp facts; final common JSONL verified | New user log needed to resolve original data/encoding/access cases; production cursor log attachment pending |
| B51 | Base-only worker protocol/decoder + viewer incremental pump implemented and tested | INTEGRATION_PENDING: session wrappers/render dispatch/cache/filter/scheduler; three editor tests fail |
| Additional corpus | READ_ONLY_SCOPED_PASS: both backends inspect 73 files, render 479 pages each; expected refusals recorded | Unsupported formats are not implemented; unknown Wang encoding remains explicit refusal |

## B50 wait cursor: cause, fix and actual GUI

Old independent cursor adapters could capture another adapter's Wait as their previous cursor. Disposing the first adapter prematurely released a live DB wait; disposing the last could restore Wait after ActiveCount reached zero. The isolated baseline actual-window probe reproduced both failures with count zero and no harness Cursor writes. This proves a mechanism, **not** that the unavailable user incident necessarily had two adapters; production startup currently creates one.

One dispatcher-local coordinator now owns DB and separate page-loading scopes. Detailed transitions have scope GUID, version and active count; entry still awaits dispatcher acknowledgement before dispatch. Repeated adapters do not capture each other's Wait. Final adapter disposal preserves pending DB/page ownership until actual drain. Release uses Background rather than potentially starved ContextIdle; late callbacks consult actual active ownership. Failing logging cannot prevent acknowledgement or release. No manual count reset, timer, DoEvents or synchronous UI wait was added. Idle SignalR is excluded.

Before: `artifacts/AgentB-B50/cursor-before-3/cursor-duplicate-owner.json`: PrematureRelease=true, StuckAfterCompletion=true, count=0, cursor=Wait.
After: `cursor-final/cursor-duplicate-owner.json`: both false, count=0, cursor=Null; harness cursor writes=0. `cursor-final/cursor-scope-matrix.json`: 11 nested/parallel/both completion orders/page+DB/last-adapter-close assertions PASS. Its common JSONL contains event2390 and scalar owner/scope/count/previous/actual values.

Actual MainWindow probes: `found-after-clean/found-proof.json` (10 checks) and `found-after-existing/found-proof.json` (11 checks). Work→slow Found→SavedQuery→Work, empty/error/cancel/narrow window all completed with actual wait during the controlled provider and default cursor after drain. Provider is synthetic and owns real DatabaseActivity scopes; **actual SQL was not run**. SQL reader/transaction disposal behavior was not replaced.

Exact A-owned startup/page wiring is in [integration-request](../../handoffs/agent-b-found-tiff-50/integration-request.md). Constructor compatibility is preserved. Without the logger stitch production event2390 remains unavailable; without page scope stitching browser waits are not covered.

## Found visual comparison

Legacy source reviewed read-only in `C:/docView_migration/docView_old/Kesco.App.Win.DocView/Grids/DocGrid.cs` (LoadFoundDocs/LoadQueryDocs) and `Styles/FormattedStyles/DBDocsStyles/{DBDocsStyle,FoundStyle,WorkFolderStyle}.cs`: Found/Work share the underlying grid/style family while keeping their capabilities and source-specific column preferences. No legacy edits.

The actual rewritten routes already share one DataGrid, Microsoft Sans Serif 11, read-state/bold styling and row/column virtualization. Found identity remains `Found.Document.Id`; Work capabilities are not forged. Before screenshots showed long text cut abruptly. One B-owned common column helper now applies character ellipsis, centered vertical alignment and complete-text tooltip to Work/Found/SavedQuery text columns. It does not overwrite source widths, visibility, ordering or fonts. Existing-profile probe confirms Found Title width120 and hidden TypeName survive; saved-query remains the same grid. Narrow screenshots were visually inspected. Native DPI150 was **NOT_RUN**, no guessed scale or OS setting change.

## TIFF/Wang/stamp findings

Stamp composition previously forwarded nonempty base-file SourceEvidence onto pixels containing DB overlays, violating its own documented contract. Output evidence is now null; page count, StampView and SourceGeometry remain intact, base pixels remain unchanged. Regression uses actual worker composition with nonempty valid input evidence, white-keyed BMP and deterministic colored interior. Both backends pass. No integrity assertion or overlay is removed.

Diagnostics capture actual read-handle header and selected IFD, classic/BigTIFF, byte order, magic, file size, offsets/counts, allowlisted technical tags/types/counts/value offsets and at most four scalar values per suitable tag. Annotation bytes, document text, strip/tile payloads and image buffers are never emitted. At most256 IFD entries inspected,16 technical tags retained; omissions/truncation are explicit. Serialized TIFF diagnostics share a4096-byte budget with direct-library facts; lost intervals/tags are counted.

Wang refusals now retain actual parser offset/remaining, kind, descriptor/data length, parsed count and exact bounds rule. Header/version/integer width are separate from violated length. Encoding diagnostics identify the actual failed FontFace/OiGroup/OiIndex/OiAnText field where established, encoded length and ExplicitArchiveProfile/Unknown provenance. CodePage0 remains unknown, **not** UTF-8/current-culture fallback. Legacy serialization uses Encoding.Default for these fields; that is historical Windows ANSI, not proof of every archive file's encoding. Two additional-corpus FONT72 files reproduce unknown-profile refusal; explicit1251 succeeds on both backends without changing source bytes or choosing1251 silently in product.

Failures are forwarded automatically at Information/Warning through the existing common logger as bounded primitives, not `[DocView.Imaging.Contracts.TiffRequestDiagnostics]`. Debug adds timings. Binary events distinguish apphost and worker DLL SHA256; apphost equality alone cannot establish backend identity. Open diagnostics preserve primary HResult, numeric OS code and File/Directory/Missing/Unknown when metadata is accessible. No rights or ACL changed.

Selected archive is logged with ArchiveId/ImageId/expected bytes/pages and LocalThenArchiveId reason. Selection remains local-first then ArchiveId; only MissingFile admits another copy. Access/integrity failures do not silently substitute another copy. The three observed byte mismatches do not prove stale SQL or the wrong file. Read-only recovery proposal: refresh authorized metadata/copy listing and compare selected-copy identity against the same protected file; if mismatch persists, keep the explicit integrity refusal and investigate replication/catalog consistency. No auto-correction of SQL or bypass of expected size.

Stamp logs add bounded base/native dimensions/DPI, page/layer count, input/output evidence/geometry/StampView presence, first32 layer placements/rotations/internal flag/encoded lengths, captured/omitted counts and refusal stage/binary identity. No encoded stamp payload is logged. Signature identities, where available, remain in the upstream service's existing scope; encoded-layer protocol does not invent missing IDs.

## Original incident matrix

| ImageId | Status | Established fact / remaining |
|---|---|---|
|11300|DIAGNOSTICS_READY, REAL_NOT_VERIFIED|Unknown Wang text profile; field/length/profile now recorded; no universal encoding fix claimed|
|11522|DIAGNOSTICS_READY, REAL_NOT_VERIFIED|Same classification; explicit1251 corpus fixture does not prove this file's encoding|
|11424|DIAGNOSTICS_READY, STRUCTURAL_FIXTURE_PASS, REAL_NOT_VERIFIED|Exact length/bounds invariant now survives worker→JSONL; strict malformed refusal retained|
|11381|DATA_OR_ACCESS_ISSUE, DIAGNOSTICS_READY, REAL_NOT_VERIFIED|AccessDenied; OS code/object classification added, real ordinary-user path/rights unavailable|
|4744|DATA_OR_ACCESS_ISSUE, DIAGNOSTICS_READY, REAL_NOT_VERIFIED|Same access classification; no admin/ACL workaround|
|11260|DATA_OR_ACCESS_ISSUE, DIAGNOSTICS_READY, REAL_NOT_VERIFIED|Expected44442 / actual45550; selected-copy context preserved, check not disabled|
|7907|DATA_OR_ACCESS_ISSUE, DIAGNOSTICS_READY, REAL_NOT_VERIFIED|Expected38650 / actual37244; no confirmed legacy contract conflict|
|7999|DATA_OR_ACCESS_ISSUE, DIAGNOSTICS_READY, REAL_NOT_VERIFIED|Expected298220 / actual300834; same protected read-only investigation|
|11389|SOURCE_FIXED, STRUCTURAL_FIXTURE_PASS, REAL_NOT_VERIFIED|Known StampResult/BaseFileEvidenceRetainedAfterComposition cause fixed|
|10103|SOURCE_FIXED, STRUCTURAL_FIXTURE_PASS, REAL_NOT_VERIFIED|Same compositor cause and actual worker regression|

## B51: implemented contract and remaining integration

PageRequest Purpose, reply acknowledgement and PageFrame Purpose distinguish normal Page from Thumbnail. Thumbnail skips Wang/draft loading before TIFF rasterization and omits PDF annotation appearance; normal full-view/output remains layered. Baked TIFF pixels and ordinary PDF content survive both modes. Transport rejects purpose mismatch, including older workers returning default Page. Typed rendition keys prevent layered frames entering thumbnail cache. No new UI switch; Managed/default full-page-cache OFF preserved.

Actual one-shot worker IPC proofs (`worker-final-{Managed,Native}/worker-proof.json`) pass compiled-backend identity, malformed Wang full refusal/base thumbnail success, visible Wang full/base pixel separation, visible PDF annotation full/base separation, baked control pixels, sharing violation, source immutability and purpose acknowledgement. Thumbnail TIFF stage receipts contain no annotation composition. Display proofs (`display-final-{Managed,Native}/display-proof.json`) publish actual frozen WPF bitmap containing Wang+equivalent green stamp and compare base-only thumbnail, retain baked control, resize/zoom/visual rotation without replacing bitmap. **Standalone WPF fixture, not an integrated DocumentEditorSurface**; this does not close the editor routing gate. GUI source unchanged; local screenshots/logs stay outside Git.

Viewer viewport uses one sequential pump: same-source ready PageThumbnail/frame references retained, still-needed pending page not cancelled, only added/missing pages loaded, at most2 prefetch pages, clear/revocation/source changes retire old authority. WPF binding retains ready bitmap when row/frame are the same. Tests prove unchanged viewport incurs zero further authorization/decode, retained pending page continues, superseded late pixels are rejected. Catalog overlay-port regression: zero calls for thumbnail, one for neighboring full-view. These are controlled counter tests, not measured real-domain signature SQL counts.

Editor transferred files now retain unchanged base-page rows/frames and ignore overlay-only pixel identity; explicit acknowledgement prevents accepting an old layered frame. However old shared session dispatch still produces Page; visibility-filter and outer coordinator still invalidate/cancel whole requests. **Do not merge this as complete B51** without the exact stitches below. Failure is explicit rather than accepting a layered cache frame.

Owner requests published before implementation in [B51 handoff](../../handoffs/agent-b-found-tiff-50/b51-contract-request.md):

1. Application DocumentEditingSession Render dispatch to IEditingThumbnailArtifactRenderer and acknowledgement gate.
2. Application EditingRenditionCache: physical base identity, excluding overlay-only state for thumbnail bucket.
3. Application DocumentSessionRegistry.BoundedRenderer: forward IThumbnailImagePageRenderer under existing capacity/lifetime.
4. StandDocumentPageRenderer and explicit demo SimulatedContentRenderer: forward/acknowledge the additive thumbnail port.
5. Editor Annotations visibility-filter change: retain base thumbnails.
6. EditorViewportLoadCoordinator: retain overlapping pending thumbnail pages, cancel only discarded/base-stale operations. Its whole-request cancellation currently defeats in-flight editor retention.
7. B50 startup logger and A page-loading scope integration above.

These files are outside B51's exact transferred list; no parallel edits made, protected host neither read nor modified. Coordinator must either assign narrow ownership or have the existing owner apply exact wiring, then run targeted editor/session GUI/SQL counter acceptance. DIV proposal B51-THUMBNAIL-BASE-ONLY was published before implementation; common registry remains coordinator-owned.

Final targeted command: `dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -p:DocViewTiffBackend=Managed -p:DocViewSkipPublishedWorkers=true --filter "FullyQualifiedName~DatabaseActivityTests|FullyQualifiedName~TiffDiagnosticForwardingTests|FullyQualifiedName~DocumentViewerContentTests|FullyQualifiedName~Thumbnail"`.

**39 cases:36 PASS,3 FAIL,0 skip** (`b51-final-targeted-4.txt`). Failures: ThumbnailViewportLoadsOnlyRequestedIncludedPages; SelectionHydrationAndSinglePageEditRetainOtherThumbnailPixels; ExplicitThumbnailRefreshDoesNotReusePreviousPixels. First has null frame because the old session does not acknowledge Thumbnail; retention/refetch consequently cannot pass. Full-page cache thumbnail regression now uses an explicitly base-capable mock and passes. No failing production gate was deleted or marked skip. No Full/soak campaign.

## Additional corpus and automation

Read-only root `C:/docView_migration/additional_corpus/Files`:73 files,97,119,394 bytes. Both backends:479 successfully rendered pages;58 Loaded (15TIFF,17PDF,11PNG,7JPG,8BMP),2TIFF Refused for unknown text profile,13 Unsupported (GIF8,DBS2,DB1,XLSX1,TXT1). All source hashes unchanged. Every supported file's pages were prepared/annotation-inspected/rendered through the actual product artifact provider and worker; no SQL import or fixture-table mutation. Timings are single-run diagnostics, not a performance benchmark or backend superiority claim.

Full evidence: `artifacts/AgentB-B50/additional-corpus-1c253fb4c8fa4ec19dd6ccb0b5f4d82c/{Managed,Native}/corpus.json` and `corpus.csv`. Explicit1251 retest: `additional-corpus-fa3e28456aa942ef86dac1395cf89895/{Managed,Native}`; both FONT72 load. Stamp regression also runs before each corpus probe. First script run completed Managed but hit PS5.1 null ExitCode; replaced Start-Process/Refresh with directly owned Process+async output drains. Revised full script completed both backends.

Reproduce from repository root:

```powershell
.\tools\validation\found-tiff-50\Test-AdditionalCorpus.ps1
.\tools\validation\found-tiff-50\Test-AdditionalCorpus.ps1 -SourceCodePage 1251 -OnlyFile FONT72.TIF
```

Second command is an explicit corpus experiment, not a recommended encoding for unknown production files. Script builds each selected worker/probe sequentially, uses unique evidence outside corpus, finite own-process deadline and descendant cleanup. No common stand lock, no foreign-process cleanup. Do not concurrently build the same backend/output directory: one overlapping owned build hit a file lock and was rerun sequentially; runtime images were not altered.

Final worker identity at65385ff5:

| Backend | EXE SHA256 | DLL SHA256 |
|---|---|---|
|Managed|37EC69AAC581D2B0DB686DA4D3C17DC9A4D51955616F085100F19B3405EB7D66|C0A9C30DC2BB336F0398200E65B44C5F108A8A017D2EA00D692EFE555EF6E726|
|Native|37EC69AAC581D2B0DB686DA4D3C17DC9A4D51955616F085100F19B3405EB7D66|2D77E1C71BFF4E1D2EE32AAEC329A40CFE9A5ED8FD0023BE4AF10AD6E6ABD5E1|

## Collect next user evidence without TIFF files

Use a matching application+worker package after owner integration, start DocView normally under the ordinary operator and open the affected documents as usual. Targeted failures automatically emit structural Information/Warning records; no SDK/debugger/document upload required. Existing console may set log level, or set `$env:DOCVIEW_LOG_LEVEL='Debug'` before launch to include timing. Optional `$env:DOCVIEW_LOG_DIRECTORY='C:\DocViewEvidence'` selects existing common-log output. Default is the application's `logs` directory unless configured; files are separated by date/run with existing retention. Preserve authentication-secret protection.

Collect that run's ordinary JSONL and package/build identity, affected ImageIds and operation time. No TIFF, annotation text/payload, pixel, hex/base64, cookie or dump is needed. Expected events2104/2112/2113 identity/structure/tags,2114–2117 bounds/profile/open facts,2118 binary identities and stamp composition primitive records share RequestId/Operation scopes. Event2390 requires the startup handoff first. Logging default Information is enough for targeted failure; errors remain real refusals.

## Preservation and release

Initial tracked source was clean; user untracked experiments were left untouched.460 nonignored untracked files plus initial protected-file copy/status were preserved before branch switch in `artifacts/AgentB-B50/preserved-before-switch-20261012-145259`; ignored artifacts remained in place. Protected host has no diff; it was not read during this task. No SQL/options/grants/ACL/registry/deployment mutation, no cache/default backend change. Own finite probes and corpus workers exited; no shared guard acquired. STAND_RELEASED refers only to these owned processes. A WPF dispatcher-paused incident was not reproduced or attributed to TIFF; fax/close122/full campaigns remain paused.

Review request: accept scoped B50 cause/diagnostic/corpus work independently, assign/apply the listed exact B51 ownership stitches, then run editor/session integration checks. Remaining original TIFF/data/access cases require new logs, not unavailable original files. No final task completion is claimed while these gates are open.
