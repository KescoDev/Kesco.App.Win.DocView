# A64 / TIFF edge investigation — 22.10.2026

## Status

**The reported user defect remains OPEN. No corrective change to document pixels, decoder geometry, TIFF output, or WPF layout is claimed.** The unavailable original is not a prerequisite for this investigation. The 531×719 screenshot and its x=484/y=682 lines are screenshot measurements, not source TIFF dimensions.

The bounded synthetic checks below did not reproduce an extra right/bottom black line. Available corpus candidates include deliberately missing/corrupt raster blocks; a decoder disagreement on those candidates cannot establish this incident's cause. There is no before-failing/after-passing regression for the user's defect, because its first damaging stage has not yet been reproduced.

This delivery adds independent useful-pixel edge checks and explicitly enabled pipeline diagnostics so that a local reproduction can identify the first differing stage without transferring a document. A64 Email/Disk implementation continues independently with its owner.

## Checks and observations

- Initial code baseline: `5abd7423`, following coordinator source inspection at `32f1a7a5479775cd04593e3c0ac693959f5fe969`.
- Read-only first-directory metadata inventory: 42 TIFF files in the two supplied additional-corpus folders. Dimensions include odd 1653×2338 / 1654×2339 and partial 16/39-row strip layouts. These files are not assumed to be the user's problem source. No private images or source filenames are committed.
- Synthetic fixtures: 43×31 useful pixels, 16×16 tiles or five-row strips, deliberate black padding outside useful geometry. Eight small cases cover 1-bit MINISWHITE/MINISBLACK, Gray8, RGB8, strips/tiles and Group4/PackBits/Deflate. White margins and internal marks are paired with a reverse case containing genuine black content in the last row/column.
- Each case compares all useful channels and alpha against authored source samples at exact, fractional reduction and enlargement sizes, with 0/90/180/270 view rotation. Gray reduction uses an independent floating rectangle-overlap oracle; other paths use an independently expressed clamped pixel-center interpolation oracle. Comparing the backends alone is not the oracle.
- Before diagnostics changes: **Native Release 23/23 PASS; Managed Release 23/23 PASS**, including eight new edge cases. This is evidence against the tested padding/resampling hypotheses, not acceptance of the unknown incident.
- Initial opt-in diagnostic test: Native Release **1/1 PASS**. A 200000×200000 conceptual frame invokes its provided pixel reader exactly 512 times. Source-block observation is then restricted to already decoded blocks, with explicit partial counts. Final implementation verification is recorded below after the shared build slot.
- Full Native Release WPF dependency compilation with the diagnostic hooks passed (reported by the A64 form executor); Worker own-project and final focused checks are separate gates.
- Initial corpus edge comparison found maximum channel difference 255 only on cases explicitly reporting `HasMissingRasterBlocks=true`; both source/display sampled edges had zero dark counts. The existing preview recovery contract is not an independent source-fidelity oracle. A later unique-structure selection also reached a YCbCr/Deflate case for which the independent Managed RGBA oracle threw `NullReferenceException`; that case is recorded as OracleUnavailable, not as a decoder fix or a successful parity check.
- Debug Native build hit the existing `zlibstatic.lib` versus `zlibstaticd.lib` linkage mismatch. Release Native built and ran. Build-profile cleanup is outside this diagnosis and was not folded into it.

## Diagnostic contract

Set `DOCVIEW_TIFF_EDGE_DIAGNOSTICS=1` **before starting the owned application and its workers**, with Debug logging for the existing preview/worker categories. Remove the variable when capture is complete. It does not enable the separate full-frame hash diagnostic `DOCVIEW_DETAIL_PUBLICATION_DIAGNOSTICS`.

For a target workstation, first exit DocView normally through its explicit Exit command so an existing SingleInstance process cannot retain the old environment. In a new PowerShell console, use the installed Native executable and a local diagnostic directory:

```powershell
$tiffEdgeExecutable = 'C:\Path\To\DocView.exe'
$env:DOCVIEW_TIFF_EDGE_DIAGNOSTICS = '1'
$env:DOCVIEW_LOG_LEVEL = 'Debug'
$env:DOCVIEW_LOG_DISABLE_ANONYMIZATION = 'false'
$env:DOCVIEW_LOG_DIRECTORY = 'C:\LocalDiagnostics\DocView-TiffEdge'
& $tiffEdgeExecutable
```

This does not change `appsettings.json`. The repository's normal Microsoft/System category overrides do not suppress these DocView receipts. If a workstation has a more specific DocView logging-category override, that category must also permit Debug during this local capture. Keep the separate full-frame-hash flag off. Reproduce by reading the affected page, changing fit/percent scale, resizing and opening Ctrl+W; sending, saving or modifying the document is not part of this capture. After normal Exit, close the diagnostic console to discard these process-local overrides.

In the existing structured log, use `WorkerOperationId` to join TIFF context/stages to their `IpcRead`, and the identical `SourceGeneration` plus zero-based `PageIndex` and rotation to join main/standalone overview/detail geometry. Parent `OperationId`/`RequestId` scopes remain available. `Guid.Empty` for source generation means a path-only or composition receipt; correlate it through the parent scope, never assume it proves the same source. Compare right/bottom `Dark` **with their Observed/selected denominators**, `Complete`, alpha extrema, resampling and rotation. Changed geometry with unchanged sampled bitmap edges narrows the next check to device-pixel composition; equality of sparse samples does not prove every edge pixel is equal. Share only these bounded technical receipts, not the document, screenshots of its contents, or unrelated log payloads.

The existing `TiffRequestDiagnostics` reply carries optional context and bounded edge-stage aggregates. Existing operation id, snapshot source generation, page index, rotation, ROI, technical TIFF passport and actual resampling mode connect the stages. No source path, text, raster, base64, or individual pixel array is emitted. The existing 4 KiB TIFF-diagnostics budget remains enforced; new optional stages are omitted first and `Truncated` reports partial capture, preserving the existing identity/passport budget.

Pipeline receipts:

1. `DecodedSourceRgba`: selected raw-coordinate edge positions observed in naturally decoded useful blocks. Coverage reads their admitted source samples; the RGBA block path observes its decoded RGBA block. This name does not assert an independent packed-sample oracle or ICC fidelity. Padding is excluded.
2. `AreaCoverageBase` / `SampledBase`, with the actual `GrayAreaCoverage`, `RgbAreaCoverage`, `Exact` or `Bilinear` decision.
3. `TransformedBase` after orientation/view rotation/flips.
4. `SeparateAnnotations` after the normal Wang layer composition, without changing product layer policy.
5. `IpcWrite` and `IpcRead` around the existing validated frame transport.
6. `AfterDbStampComposition` after the independent stamp composer returns its bounded pixel payload.
7. `OverviewFrame` / `OverviewBitmap` and `DetailFrame` / `DetailBitmap` at actual WPF publication, plus source generation, page, rotation, display dimensions, pixel format, DPI and detail source/placement rectangles. The sampled BitmapSource is the published source, including a display-only annulment projection when present.

Each stage reads at most 128 evenly spaced positions per side (512 positions including corner duplication). Alpha extrema and counts of samples whose three channels are ≤32 are observations, **not a judgment that black content is erroneous**. Source observations have per-side `Observed` counts and `Complete`; unobserved edges are not reported as white. No observed source samples means alpha extrema `-1`. Naturally undecoded edge positions remain incomplete; no extra source reads or block decompression are performed to complete them. Interior blocks do not trigger perimeter work. With the flag absent, no edge scan, extra decode or extra file open occurs.

WPF pixel receipts are emitted only when the existing published frame reference changes. Geometry/DPI/placement receipts are deduplicated by metadata and also follow zoom/resize of the existing frame. The deduplication state retains no frame/pixel references. These receipts compare frame bytes with the frozen BitmapSource; they do not rasterize the whole window or prove the final compositor's device-pixel coverage. Monochrome Exact/Bilinear sampling does not currently feed source observations: its `DecodedSourceRgba` reports zero observed counts, `Complete=false` and alpha `-1`, rather than fabricating a source measurement.

## Remaining evidence and next local reproduction

The first damaging stage remains **unknown**. Hypotheses still include original content/annotation, a source-specific decoder path, or fractional WPF overview/detail sampling/placement. None is promoted to a confirmed cause.

On a local occurrence, correlate one source generation/page and compare the receipts in order. A changed edge aggregate after a transform requires accounting for the expected edge rotation. If decoded source already contains the line, compare useful compressed-source samples and normal legacy decoding before changing the viewer. If frame/IPC/BitmapSource remain clean, inspect actual overview/detail geometry and the final device pixels at 100% and fractional fit scales, 100%/150% DPI, before/after detail publication, in main and Ctrl+W. Those hosts share `DocumentContentSurface`; this is a source fact, not an actual GUI acceptance result.

Actual GUI checks for the user incident and a failing-before/passing-after cause regression are **not claimed**. Synthetic GUI evidence and final implementation checks, when completed, are listed in the evidence receipt. Do not close TIFF on a successful build or on fixture equality alone.

## Preserved boundaries

No source/output edge cropping, white repainting, content classification/removal, TIFF writer or Email/Disk masking change. RAM snapshots/lifetimes/budgets, Native primary backend, cacheOFF, base-only thumbnails, post-admission SQL0 navigation and central SQL120 are unchanged. No production SQL writes, real SMTP, prints/scans, publication, Full or soak. Protected host was not read, modified or hashed; user local work/stashes are preserved.

## Pins and final receipts

Product/diagnostic pin: **`4c7c4e4a`** (`Add bounded TIFF edge stage diagnostics and source pixel checks`). No pixel-corrective fix pin exists for the unreproduced user defect.

[Metadata evidence](metadata-evidence.json) includes only bounded technical receipts from authored fixtures and selected corpus cases:

- Native Release Worker own-project build: PASS, 0 errors / 36 pre-existing package/nullability warnings.
- Final isolated Native run: 25/25 PASS, including the optional corpus test's no-op without its opt-in folder. There are 24 meaningful synthetic/diagnostic cases; corpus evidence comes from the separately enabled run below.
- Final isolated Managed run with the optional corpus excluded: 24/24 PASS.
- Explicit opt-in diagnostic test: Native 1/1 and Managed 1/1 PASS. Actual compact diagnostic JSON: 3850 / 3758 bytes, all five expected stages, `Truncated=false`, naturally observed source edges complete for the authored coverage fixture, alpha 255 and zero dark edge samples. The 512-reader-call cap, interior-block avoidance and incomplete source observation behavior are asserted.
- Bounded distinct-structure corpus run: six cases recorded, two compared with explicit recovered-block status and four OracleUnavailable (independent Managed RGBA reader). Recovered cases are not counted as source-fidelity parity. None reproduced the screenshot's extra black line.
- Final shared Native Release WPF compilation passed at the user-requested A64 stop checkpoint, including the metadata-only zoom/DPI geometry dedupe. Receipt: `C:\docView_migration\artifacts\a64-current\stop-checkpoint\native-wpf-build.log`. All three `TiffDiagnosticForwardingTests`, including protected perimeter aggregates, passed in the 71/71 focused run (`stop-checkpoint\stop-native-focused.trx`); the earlier independent 37/37 receipt is recorded in the A64 focused-validation report. These receipts close the compilation/log-forwarding gates only; they do not reproduce the original viewing defect or prove final device-pixel coverage.
- Actual user-incident GUI, original-versus-legacy comparison and before/after failing regression remain NOT_RUN / OPEN. No private source or screenshot is committed.

Re-run the isolated, small synthetic set without touching other A64 build dependencies:

```powershell
dotnet test tools/validation/tiff-edge-64/FocusedTests/FocusedTests.csproj -c Release -p:DocViewTiffBackend=Native --filter 'FullyQualifiedName!~CorpusProbe'
dotnet test tools/validation/tiff-edge-64/FocusedTests/FocusedTests.csproj -c Release -p:DocViewTiffBackend=Managed --filter 'FullyQualifiedName!~CorpusProbe'
```

Set `DOCVIEW_TIFF_EDGE_DIAGNOSTICS=1` only for the filtered `EdgeMeasurementsAreExplicitlyEnabledAndBoundedWithoutChangingPixels` test when checking opt-in receipts; ordinary timing/decode-count tests intentionally run with it absent. `DOCVIEW_EDGE_DIAGNOSTIC_RECEIPT` optionally writes the synthetic-only metadata JSON. The separate optional `CorpusProbe` takes `DOCVIEW_EDGE_CORPUS` and `DOCVIEW_EDGE_CORPUS_RECEIPT`, reads at most six distinct selected first-page structures under its bounded page/file limits, and never treats missing-block recovery or an unavailable oracle as a passed fidelity comparison.

## Focused continuation — 25.10.2026

Final new test/helper pin: `408b395e6f538c07850de0a3a20f912d76025c86`; TIFF product remains unchanged from the baseline below.

**TIFF remains OPEN.** No product decoder/native/WPF change is justified by the available reproduction. Source/helper baseline is `2631bcb7abca6d8a948891eb4a8847c9ede91bca`; the new tests and unchanged product source/binary SHA-256 pins are recorded in [the compact evidence](geometry-evidence-2026-10-25.json). This is a further exclusion of specific hypotheses, not a failing-before/passing-after incident regression.

The earlier padding fixtures used TOPLEFT orientation and full-frame regions. The added `TiffCoverageTests.GeometryEdges.cs` closes a bounded gap with small, authored 43×31 RGB and RGBA TIFFs:

- Eight orientation theory cases exercise source Orientation 1–8, five-row strips and 16×16 tiles, full-frame and an inset ROI extending to the oriented right/bottom boundary, all four flip combinations, 0/90/180/270 view rotations, and limits 43/17/71. This renders 1,536 tiny frames per backend. All useful B/G/R pixels are compared against an independently assembled oriented source image and clamped pixel-center interpolation (tolerance one level for rounding). Opaque alpha, tightly packed length, independently computed output dimensions and original oriented `SourceGeometry` are checked. Genuine authored black last-row/last-column content remains present.
- Four alpha theory cases cover associated/unassociated alpha and strips/tiles. The right source edge is transparent black; the bottom edge is genuine opaque black; padding outside useful geometry is opaque black. All 48 frames per backend are checked against independently calculated alpha-on-white samples and interpolation, including reduction, enlargement and four rotations. The transparent right edge stays white where its samples contribute, while the actual opaque bottom remains black at exact scale. No repainting/cropping is applied.
- **Native Release: 12/12 PASS, 0 failed/skipped, 4 seconds. Managed Release compatibility: 12/12 PASS, 0 failed/skipped, 3 seconds.** These are twelve new theory cases, not a rerun/claim of the entire historical suite. No corpus scan, WPF build or GUI run was performed by this continuation. Pixel acceleration is not injected into these direct `PageDecoder` tests; annotation/stamp composition, IPC and final WPF/device geometry remain outside their scope.

Exact command template is in the evidence. The first Native attempt failed before tests because the Windows PowerShell child could not discover `Get-FileHash` under inherited PowerShell 7 module paths. It succeeded after setting **process-local** `PSModulePath` to `C:\Windows\System32\WindowsPowerShell\v1.0\Modules;C:\Program Files\WindowsPowerShell\Modules`. No build/source workaround was added. Existing package vulnerability and nullability warnings remain. Local raw receipts: `C:\Temp\docview-tiff-edge-20261025\geometry-native.trx`, `geometry-managed.trx`, `native.log`, `managed.log`; their relevant case outcomes, durations and TRX hashes are retained in the repository evidence rather than relying on these local paths alone.

The audited source paths continue to exclude padding explicitly: `Blocks.Pixel` reverses only the actual final strip height (full tile height for tiles), `VisitBlocks` reports useful final-block width/height with the original stride, and the native shim validates useful strip/full tile buffer capacity before libtiff reads. The authored checks did not find extra rows/columns or zero-alpha/black padding leaking through these tested paths. This does not exclude a source-specific compression/photometric/recovery path or source content itself.

The **minimum missing evidence** is still a same-generation/page local occurrence with TIFF passport (actual ImageWidth/ImageLength, orientation, sample/photometric/compression/fill-order, tile/strip geometry), ordered edge-stage receipts through published BitmapSource, plus overview/detail placement/scale and physical DPI. The existing opt-in capture above collects this without transferring the document. Observe whether the line is already in decoded useful samples, first appears in a transformed frame, or exists only in final device pixels. Main/Ctrl+W, fit/fractional zoom and overview→detail are the targeted next observations; neither synthetic pixel equality nor a sparse clean diagnostic sample closes final compositor coverage. Original-versus-legacy visual comparison and a confirmed before/after regression remain NOT_RUN. The user does not need to provide or publish a document to continue local diagnosis.
