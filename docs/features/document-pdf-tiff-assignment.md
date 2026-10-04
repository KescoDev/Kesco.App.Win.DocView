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
   opaque BGRx native bitmap. ≤12M pixels/page, ≤24M selected PDF pixels/request,
   including duplicates; native bitmap ≤48 MB. One page lives at a time and is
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
