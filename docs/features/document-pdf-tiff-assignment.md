# B12 — PDF source grid → TIFF, bounded conversion contract

Дополнение [editing assignment](document-editing-assignment.md); logic phase,
задание записано до implementation. Legacy reference:
`Kesco.Lib.Win.DocumentImageEditor/Tools/ReadWriteDrawExtensions.cs`,
`WritePageModelToTiffDirectory` 2181–2201 → `GetRGBByteRasterFromPageModel` →
`WriteRGBRasterAsTiffDirectory`, `GetImageModelTiffBytes` 2203–2228;
`Models/ImageModel.TryReadPdf` 1587–1623, `Models/PageModel` PDF constructors.
Legacy uses whole-document MemoryStream, preview Bitmap/GDI and partial annotation
rendering. Preserve selected order, actual legacy 200/reduced-DPI source grid,
explicit crop/colour/transforms and output policy, not those implementation debts.
Decision: [DIV-112](../legacy-divergences.md#div-112--pdf--tiff-явная-растеризация-и-сохранение-поддерживаемых-заметок).

1. Explicit TIFF output from PDF loses searchable/vector base by format choice;
   expose portable format-choice notice before UI wiring. Do not automatically
   switch PDF output, colour, Keep/Burn/Remove or mutate source/draft/history.
   Existing Application permission/revision and registered partial cleanup apply.
2. Share metadata-only legacy PDF grid and source ROI calculation with explicit
   PDF monochrome. Full extent uses SizeF/int, 200 DPI reduced above 24 inches;
   outward floor/ceil ROI, integer DPI preserved in TIFF. Fractional crop becomes
   covering pixel edges, at most one source-grid pixel per edge. Source points
   remain unchanged. User flips/quarter turns run once in TIFF tile mapping.
3. New worker-local owned base raster borrows initialized PDF document/page,
   renders normalized source ROI without annotations/scripts via PDFium into
   opaque BGRx native bitmap. ≤12M pixels/page; TIFF cumulative work has the existing
   five-minute deadline (DIV-114), not PDF output's retained-image pixel cap.
   Native bitmap ≤48 MB. One page lives at a time and is
   destroyed in success/error/cancel finally. No preview or full-page display
   cache. Native render is protected by enclosing finite worker job/deadline.
   Share this source-grid raster with PdfMonochromePage, avoiding a second renderer.
4. Source adapter owns hash-verified read-share guard + native PDF document until
   closed TIFF verification. Verify native boxes/rotation/dimensions/count; reject
   encryption, signatures and forms. Read only ≤256×256 BGR windows from ROI into
   borrowed TIFF buffers. Mono tile conversion precedes coloured note compositor.
   TIFF/BMP/JPEG/PNG neighbors retain existing guards/admission/codecs and byte order.
5. Keep/initial Burn bridge admits only complete DocView-owned PDF note profiles:
   Frame/Marker/Text/Note, supported native direction unchanged relative to source
   page, full source bounds, source attribution/index/style/text preserved. Merge
   original ordinal removals/edits and append new notes, then clear PDF ordinals.
   Global Remove skips opaque layer decoding; removed originals need not be
   representable. Foreign/unreadable/rotated original notes remain unsupported for
   retained Keep/initial portable Burn; source/draft survive. Foreign native-AP
   Burn is a later explicit extension, never automatic fallback.
6. Project note bounds outward into full source grid, positive strokes to nearest
   pixel (midpoint away from zero, minimum one; zero remains zero), font point size
   unchanged. Keep uses strict existing Wang integer font/codepage/geometry checks;
   unrepresentable text/font never silently substituted. Burn shares portable
   compositor and need not ANSI-encode. Preserve actual PDF annotation stacking:
   retained/new index labels must be numeric and nondecreasing in original ordinal/
   appended order; reject incompatible labels rather than renumber historical ones.
   CreationDate, when present, must be canonical UTC positive int32 timestamp;
   absent uses captured first TIFF preparation timestamp for new Wang records.
7. Resolve metadata in preflight into bounded immutable converted intents. Shared
   request-wide converted-layer budget is seeded by supplied edits, reserves only
   untouched originals, counts duplicate source pages; ≤4096/page, ≤65536 edits/
   8Mi decoded characters/request. No unmanaged pixels retained during preflight.
   Native decoding/IO can still fail during write; owner cleans registered partial.
8. Integrate through TiffDocumentOutputWriter's mixed raw container and existing
   RasterTiffDocumentOutputWriter tile/tag proof. Closed reopen uses converted
   intents for exact geometry/sample layout/tag digest/tile SHA, not original PDF
   point dimensions. No intermediate file or new dependency. TiffDocumentOutputWriter
   initializes PDFium only for TIFF plans containing PDF, destroys after all guards/
   page handles; NativeOutputHost retains the existing mixed-writer dispatch.
   Existing PDF-output host lifetime remains unchanged.

After **all B12 logic → visual**, add PDF→TIFF unit/native/independent-reader/fault
tests: every crop/source/user orientation, point/grid rounding, Color/Gray/BW,
Keep/Burn/Remove, source edits/removals/new/offcrop notes, attribution/index/date,
strict font/codepage, foreign profile refusal, duplicated request budgets, mixed
TIFF byte order, source SHA, bitmap ownership/cancellation/deadline/memory and
finite GUI format choice/save/discard. Existing read regressions do not prove
conversion fidelity; B12 remains InProgress until full assigned acceptance.

Implemented logic: shared PdfBaseRaster + metadata Describe are used by PDF mono
and PDF→TIFF; PdfTiffOutputSource owns guards/document and one lazily rendered ROI.
Mixed TIFF preflight resolves canonical note intents, shares count/string budgets,
Wang Keep and portable Burn, then reopens exact generated layout/tag/tile evidence.
Provider admits PDF neighbors and captures first TIFF preparation time. Portable
OutputFormatNotice is metadata-indexed once per graph; WPF wiring remains visual
phase. Focused format/verify, Release 0 warnings/errors and 33 existing read/worker/
architecture regressions PASS (34 s). No new native/independent-reader/GUI corpus
yet; foreign/native-AP Burn remains an explicit capability gap, not completed parity.

## Следующий logic контракт: original native AP в explicit Burn (до кода)

Replace the initial portable PDF-note Burn branch with the existing complete
PDF-native author/remove/static-AP Burn contract. Keep stays canonical Wang; Remove
stays explicit. Only Burn materializes one private PDF page copy; source remains
sealed. Preflight imports one page, applies supported target/new note edits and
original ordinal removals, validates every retained static AP through the shared
PdfAnnotationBurn profile without full-source pixel rendering, then discards copy.
New appearances use separate request-wide preflight/write budgets ≤64MiB; no AP/
document-wide cache. Drawing them twice is a bounded admission cost to measure
after logic/visual, not an assumed throughput improvement.

During writing, create one such page copy again; explicit mono replaces **base
only** through shared PdfMonochromePage before native note authoring/Burn. Flatten
uses the existing geometry + bounded rendition sentinel; reload then render final
legacy-grid ROI with shared PdfBaseRaster. For this already mono/burned sample
source, converted TIFF intent has RGB Color and no further edits; TIFF must not
convert coloured layers to gray or burn twice. Pixel/layout/tag proof reopens that
actual intent. Private copy closes before tile encoding, ROI dies after one page.
Unsupported AP/actions/forms/security/signatures/fidelity sentinel mismatch are
explicit errors with registered partial cleanup. Late native render/flatten errors
can occur after output creation; never silently replace/remove unknown layers.

Preflight and writing share PdfDocumentOutputWriter.ApplyLayers; expose only the
internal worker-copy operation, keeping UI/authority independent. Tests after
full logic/visual: foreign static shapes/images/fonts, own rotated notes, edits/
removals/new notes, all policies, mono coloured overlays, AP caps/preflight vs late
errors, original SHA, mixed-source ownership and final native-reader/finite GUI.

## Сквозной geometry receipt: Application → Domain → worker (до кода)

`EditingOutputGeometry.For` deliberately rejects PDF→TIFF without an explicit
rasterization policy. Keep that default guard: Domain must not reference imaging
or infer rendering DPI. Move only pure legacy PDF grid/covering ROI metadata into
Imaging.Contracts.PdfRasterGeometry, shared by PdfBaseRaster and Application.
Application computes captured pixel crop width/height/integer DPI before adapter
dispatch, passes it as an explicit optional rasterized-crop geometry to Domain;
Domain validates pixel/integral/known density and applies user rotation once.
Other formats/default calls retain their existing semantics. Closed receipt checks
the predetermined pixel result, never learns dimensions from the returned output.
No PDFium/WPF/provider/IO/pixel allocation enters these contracts. Native per-page/
request caps remain in the worker; tests for opt-in/default/refusal/rotation/rounding
and application receipt rejection follow complete B12 logic/visual.

Current implementation supersedes initial portable Burn: native author/remove/AP
preflight and write-copy flatten are connected; mono occurs before AP, resulting
RGB samples bypass further TIFF colour conversion. Shared pure PdfRasterGeometry
and Application EditingOutputGeometryPolicy predetermine receipts in both owner
and provider; Domain requires explicit pixel geometry and keeps default refusal.
Release build 0 warnings/errors + focused format/verify; all 33 existing imaging/
worker/architecture regressions PASS (45 s), then after extracting the shared
Application/provider policy four existing architecture checks PASS (21 ms).
One earlier cancellation regression failed in the group, passed alone (371 ms)
and in the complete repeated group (479 ms); cause not established, no timeout/
assertion weakening. Observe during final stage acceptance. Native conversion,
AP fidelity, independent-reader, performance and GUI corpus remain untested.

## Следующий streaming контракт: whole-request TIFF work и empty Burn (до кода)

TIFF tiles are written immediately and decoded ROI is destroyed per page, unlike
PDF output's retained image resources. Remove the copied 24M cumulative PDF-pixel
limit from **TIFF** admission; retain ≤12M pixels per PDF ROI, page/source/output/
metadata/AP bounds and the existing five-minute enclosing job/queue deadline.
This permits selected multipage sources to stream without raising peak buffers or
lowering resolution. No guarantee of handling every 100 MB compressed file before
performance/fault corpus; unsupported per-page/native decode remains explicit.
PDF output's separate 24M generated-image cap is unchanged. Decision DIV-114.

For explicit PDF Burn with no retained/new layers, validate removal/target metadata
and return no native Burn copy when the result is empty. Converted internal TIFF
intent uses Remove with original colour mode; base is sampled/converted once by
the tile pipeline, Gray8/BW1 are allowed. User graph still says Burn, source remains
immutable. Actual nonempty native Burn retains the RGB/base-before-coloured-AP
route. Never drop a targeted/new layer to enable this path. Tests after full
logic/visual: empty/all-explicitly-removed notes, invalid ordinals/conflicting
targets, Gray/BW sample layout, source SHA, multipage decoded peak memory,
deadline/cancel/cleanup and independent-reader/finite GUI.

Streaming correction implemented: TIFF admission retains only per-PDF-page ROI
allocation cap; the five-minute owned job bounds cumulative work. PDF output's
separate generated-resource cap is unchanged. Empty valid Burn skips native copy/
AP/repeated mono render and selects base-only Gray8/BW1 where requested; original
graph/source stay unchanged. Focused format/verify, Release 0 warnings/errors and
33 existing imaging/worker/architecture regressions PASS (26 s). Multipage peak
memory/throughput, empty-Burn sample/fault/native-reader and GUI acceptance remain
pending the final B12 testing phase; no measured speedup is claimed yet.
