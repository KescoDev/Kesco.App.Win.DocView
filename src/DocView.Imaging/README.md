# DocView.Imaging

SourcePreparationDecoder.InspectStored is a read-only, worker-only PDF/TIFF reopen
API for B13 canonical content. It owns/disposes read/hash/native handles, checks
expected bytes/format/digest and all native page metadata with bounded batches,
and makes no copy/raster/write. The private adapter must validate file ownership
first; content facts grant no document rights or business-finalization receipt.
Existing source-copy behavior stays separate. New B13 API runtime acceptance is pending.

Local JPEG/PNG/BMP source preparation retains original encoded bytes and SHA256,
with metadata-only Skia inspection through `IRasterPageDecoder`. `RasterDensityReader`
reads bounded JFIF/EXIF/pHYs/BMP density metadata; unknown DPI remains null. Raw
orientation/density are retained separately from normalized editing geometry.
The same injected backend serves selected-page preview. Separately, `PdfJpegSource`
admits full 8-bit unprofiled/sRGB Gray/RGB JPEG into the native PDF writer, including
mixed PDF/JPEG page sets. It embeds original compressed bytes, checks actual DPI,
rejects cropped/profiled/unsupported inputs and verifies encoded SHA256 after
closed-output reopen. `PdfRasterSource` adds admitted BMP24/opaque PNG8, including
mixed native PDF/JPEG pages: physical integral crop, shared Gray/BW, actual XY DPI,
one source-row-filled native BGR bitmap and exact decoded RGB evidence after reopen.
Generated pages are bounded to 12M pixels each/24M included pixels per request.
Explicit cropped/mono JPEG uses the same row backend; full Color/Preserve JPEG
keeps its exact compressed stream. Both routes can select the same guarded source
in one request, with per-page decoded or encoded evidence. Isotropic
ordinal-free notes use the shared raster point projection;
Keep notes retain full source point coordinates through physical crop: only ROI
image samples are embedded, then page boxes clip display without deleting notes
(DIV-084). Explicit Burn uses the existing bounded native AP flatten/rendition
sentinel before crop/mirror/rotation; reopen allows only the base image plus one
flatten Form and retains exact base pixel/DCT checks. Mirror with retained Keep
notes and unsupported profiles preserve the draft. No preview becomes
a master. The first admitted TIFF→PDF row capability is described below; broader conversions remain gated;
new native acceptance has not yet run. DIV-104 records legacy's DpiY-only scale.
Details/acceptance: [raster import](../../docs/features/document-raster-import-assignment.md).

PdfTiffSource adds selected/mixed classic-TIFF rows with original orientation=1,
known independent physical density and admitted opaque exact-RGB8 or explicit
mono samples. A source guard/index survives output inspection; each page owns
only its bounded TiffNativeSamples strip/tile decoder/cache. The same ROI embedder
and closed RGB proof serve TIFF/raster input. No intermediate TIFF/PDF file,
viewport-master or source mutation. Absent/exact empty Wang payload or explicitly
removed whole original mark set allows new PDF notes; retained unsupported Wang,
unsupported metadata/profile/orientation fails before output publication rather
than silently dropping data. New notes use the existing Keep/Burn authoring and
physical crop contract. This is a first bounded capability, with broader cases
still in B12 Remaining; [assignment](../../docs/features/document-tiff-pdf-assignment.md), DIV-109.
New native/independent-reader/GUI acceptance is pending.

The canonical original Wang Frame/Marker/Text/Note profile now converts into
editable native PDF notes as well: original author/index/style/Unicode/bounds and
positive creation time are preserved; source-target edits/removals/new marks
merge before physical transformation. Dates use standard UTC CreationDate and
closed verification. A request-wide additional-note/string budget complements
the existing appearance limit, including repeated source pages. Reopen verifies
the resolved full converted layer set, rather than TIFF ordinals/input-only
edit counts. Unknown flags/dates/rotation/data/fonts/encoding remain explicit
unsupported. Optional native creation metadata also lets new Wang notes retain
an explicitly supplied date; existing Wang timestamps cannot be overwritten by
style/move edits. See the TIFF/PDF assignment and DIV-110. This builds and passes
existing regressions; new date/layer/native-reader/GUI acceptance remains pending.

PageDecoder.Probe checks one read-only physical copy without decoding its page;
handle metadata is optional cache evidence, not a content checksum. Unknown stamps
disable reuse. B12 native-region rendering now crops in source coordinates, samples
bounded TIFF strips/tiles and uses PDFium device clipping without a whole-page
bitmap, then applies display flips/rotation. Original files remain unchanged;
this is preview rendering, not text-preserving file writing. New B12 crop/edit
coverage and GUI remain pending after all stage logic/visual.

B10 adds bounded file header/declared size/page-count validation under a read lease.
FileMetadataMismatchException becomes a safe worker IntegrityViolation; callers
must not mask it by trying another copy. This is not a full checksum/DB schema
check. B10 stand acceptance is recorded in docs/features/document-content-progress.md;
additional B12 edit/write coverage remains pending after its complete logic/visual.

Read-only PDFiumCore/LibTiff.NET decoding, referenced by Imaging.Worker and the
development corpus tool/tests, never by WPF or business implementations. One
PageDecoder owns lazy PDFium initialization on the first PDF; TIFF-only sessions
do not initialize that runtime. Callers must serialize its entire lifetime.
Every render closes files, pages and bitmaps before returning an owned BGRA frame.
PDF renders directly into a pinned output buffer. TIFF caches bounded strips/tiles,
copies/converts native-size pixels directly or resamples a display rendition with
precomputed bilinear taps, then applies TIFF orientation and view rotation. Original
files are never rewritten. Wang TIFF annotations and PDF forms are refused until
their content can be represented faithfully. Cancellation means terminating the
worker; synchronous native decoding is intentionally confined to that process.
See docs/features/document-preview.md for limits, parity and measurements.
ImagingTests covers channels, orientations, tile edges, strips, page bounds and
malformed data; ProcessRendererTests exercises the real child process.

B12 SourcePreparationDecoder copies through one 128 KiB buffer, hashes the private
snapshot and inspects TIFF directories/PDF pages in bounded metadata batches.
It owns all native/file handles and publishes Ready only after full inspection.
TIFF walking is sequential rather than repeated directory seeks; original raw
orientation/resolution and PDF boxes/rotation stay available to the future writer.
Missing density remains unknown. This slice preserves the whole source bytes and
does not claim annotation rewrite/PDF-save fidelity or completed editor coverage.

WangAnnotationEnvelope adds the B12.02 bounded framing foundation for selected-page
OI tags: one owned input buffer, immutable record offsets, explicit incomplete/
unsupported issues and exact original-byte passthrough. Unknown/malformed blocks
are never deleted and a parsed prefix is never described as the complete content.
WangAnnotationValueReader/ValueWriter add strict explicit-codepage fields and targeted
existing-record rewriting without mutable source strings or dropping untouched bytes.
DIB/link/filename records remain inert source resources. WangTiffTagReader reads one
checked classic-TIFF IFD tag, enforcing its byte budget before allocation, without
global tag extenders. AnnotationInspectionDecoder projects one page into bounded
versioned metadata through a one-shot worker: complete decoding precedes publication.
Unknown framing/encoding/orientation and native PDF appearance/forms stay explicitly
opaque. PDF inspection now reads bounded strict Unicode `/T`/`Contents` and source
rectangles, retaining ordinal identity while native AP/fonts/resources stay in the
sealed artifact. Direct MediaBox/CropBox presence is separate from effective native
inherited bounds; top-left point normalization retains fractions and original rotation.
Wang writer additionally supports explicit original-ordinal removals and supported
new marker/frame/text/note records, assembled in one final tag without an intermediate
whole-tag rewrite. New-record time is supplied by output preparation (DIV-087),
never a codec clock or mutation of existing timestamps.
These codecs alone do not establish full annotation rendition/file output or a
completed editor; new B12 tests/GUI follow the whole logic/visual cycle.

WangNativeOutput now bridges captured authoring edits to these records in the owned
TIFF output writer. Targeted originals are reprojected; only changed fields are
patched and reserved/time/raw font flags remain original. New marker/frame/text/
note fields follow audited constructors with provider-captured first-save seconds.
Explicit ordinal removal retains every unrelated opaque record. One selected tag
is prepared at a time; a transferred private envelope buffer avoids a second full
input copy. Explicit group/index patches may insert absent known label records
after that mark's original records, with the same byte/record budget. Geometry
changes/Burn remain separate capabilities,
fractional native fields or unrepresentable codepage text fail explicitly. Raw
compressed raster remains unchanged for metadata-only edits. Written tag count/bytes
and SHA are checked through the reopened reader's direct IFD offset, without rescanning
all preceding pages. This builds; new native/codec/failure/GUI acceptance is pending.

PdfNativeSerializer writes a borrowed native document into an empty caller-owned
private stream through a rooted PDFium callback, with 128 KiB borrowed-memory
writes, an explicit output budget and observed cancellation. Managed failures
are retained and rethrown after native return, never across the ABI. The caller
owns source/output handles, partial cleanup and independent reopen. Unsafe buffer
borrowing is confined to this isolated Imaging adapter; no native pointer enters
Domain/Application/Core. Document orchestration, stamp/AP fidelity and save receipts
remain pending; this primitive is not a production save implementation.

PdfNativePageEditing works only on an isolated one-page copy: native crop/rotation
preserve text/AP; annotation-free mirrors use one content matrix/clip, with separate
original normalization and editor rotation. Shared pattern resources cannot affect
neighboring source/output pages. Annotated mirror is explicitly unsupported.
PdfDocumentOutputWriter verifies sealed PDF source hashes/read guards, imports selected
pages through those isolated copies, validates explicit native layer removals and
streams an exclusive private output. It closes/reopens that output to check page/
dimension/layer counts and its fingerprint; an unchanged whole-source passthrough
must be byte-identical. Crypto/container rewriting is gated (DIV-088), with no silent
flattening, source overwrite or DB IDs. Framed IPC, provider/Application ownership
and current-authority publication are connected; stamp/full AP/mixed-raster fidelity
and new stage tests/GUI remain pending. Physical preparation does not expose
production saving or reset dirty.

The isolated worker frames native PDF/TIFF preparation through bounded versioned
stdio batches and returns reopened geometry. Provider owns sealed sources, jobs
and registered partial output; Application rechecks authority/revision and owns
accepted private leases. IPC construction is not stage fidelity validation.

TiffDocumentOutputWriter/ClassicTiffOutputSource add worker-owned raw preparation
for selected unchanged raster pages: sealed hashes, one indexed directory chain,
known self-contained tag values and streaming selected compressed chunks through
128 KiB. No excluded page data/full RGB raster is copied into a rewritten container.
Keep retains the source Wang tag, explicit Remove omits it; source compression,
palette/predictor/DPI/ICC stay exact while offsets/page tags are rewritten. Changed
AP, linked unknown tags, old JPEG offset graphs and mixed byte order remain
unsupported; physical geometry/colour use the encoder below. A whole unchanged
source preserves all bytes. Output closes/reopens with native page/DPI/orientation,
sample-layout checks and hash. This builds,
but actual pixel/tag/codec/performance acceptance and complete B12 tests/GUI remain
pending. NativeOutputPlan/Protocol are shared private DTOs, not save authority.

TiffPhysicalPageEncoder/TiffNativeSamples add sample-preserving unsigned contig
crop/flips/quarter-turns: direct IFD access, source orientation inversion and bounded
decoded native blocks (32 MiB each, 64 MiB/128-entry LRU), one 256x256 tile at a time.
Palette/gray packed bits and 8/16-bit RGB(A) remain in their native representation;
16-bit samples restore output endian, packed samples use MSB. Output uses lossless
Deflate without intermediate page/document buffers, normalized geometry and correct
DPI axis interchange. This operation cache is not the configurable full-page UI
reopening cache and is always released at page completion. Unsupported Wang geometry,
mixed/raster conversion and unsupported
sample representations remain explicit capability gates. Structural checks/build
do not establish pixel/alpha/ICC/codec/performance parity; whole B12 testing remains.

NativePixelColorConversion/TiffNativeSamples share DIV-091 deterministic luma and
threshold for TIFF output and editor preview, applied before display resampling.
Explicit Gray produces unsigned 8-bit MINISBLACK, BW one-bit MINISBLACK; original
16-bit conversion uses the high byte, packed gray scales its full range, palette
follows the documented historical eight-bit-map rule. Preserve/Color retain original
samples. Alpha, ICC/transfer/colourimetry conversion and PDF Gray/BW remain explicitly
unsupported. Base conversion never filters/greys a retained separate annotation.
Wang Keep under orientation normalization needs its own geometry adapter. Native
input v2 and a distinct colour-preview worker mode prevent older workers silently
ignoring this intent. New vectors/native pixel/tag/fault/GUI coverage follows all
B12 logic and visual; existing read regressions alone do not validate these writers.

WangAnnotationRasterSource/WangDibDecoder add lazy original-layer projection and
bounded managed BI_RGB embedded-image decoding. The selected tag is read with a
16 MiB limit before projection; unknown records/encoding/capability fail explicitly.
PageDecoder accepts the portable IAnnotationRasterizer, composed as SkiaSharp/
HarfBuzz only in the worker. Original orientation=1 layers draw through one final
crop/flip/rotation viewport map after base color conversion. SourceCodePage is
explicit, never inferred. A separate bounded annotation preview protocol now merges
current TIFF edits/new/removals and view-group choices. Core filter revision cancels
and rejects late older-filter pixels independently of shared graph changes. Native
PDF group filters and original removals now act on the ephemeral native page;
actual `/T` values are read strictly for filtering, and retained AP is drawn once
by PDFium. No source save occurs. Supported new/changed DocView AP is connected
through the vector backend below; full bidi remains pending. See ADR 0009/DIV-094/DIV-095 and the annotation assignment for current
format/text limits and pending native/GUI/performance acceptance.

WangPhysicalTransform composes verified original-orientation=1 crop/flips/quarter
turns into existing authoring patches and new marks before one final tag assembly.
It retains crossing/off-page signed rectangles (DIV-084), exact D4 mark rotation,
reserved/density/font/text bytes and unchanged unknown resources only where their
geometry is understood. Unknown kinds/coordinate blocks, absent required rotation,
frame-attached DIB rotation and odd turns of text with unknown/asymmetric DPI fail
before output creation. The sample encoder admits Keep only after writer preflight;
closed output still verifies the rewritten tag fingerprint. Native pixel/roundtrip/
fault/GUI proof remains pending; a build is not full physical-layer fidelity.

TiffBurnAnnotations composes all retained source/edited/new layers independently
of viewer filters into 256x256 tiles using the worker's portable rasterizer.
AnnotationPageGeometry shares the preview/output affine convention. Exact RGB8,
packed gray and exact palettes are admitted; explicit Gray/BW converts the base
before colored layers. Preserve refuses 16-bit precision loss, alpha or ICC/transfer
management (DIV-096). One selected tag, one transient DIB and bounded BGRA/RGB
tiles complement the existing decoded-block LRU. Capability preflight precedes
file creation; successful output is lossless Deflate RGB8 without Wang tag 32932,
verified after close/reopen along with geometry/layout/hash. The provider retains
ownership of failed partials. Native tile-seam/pixel/fidelity/performance and GUI
acceptance remain pending; broader PDF Burn, DB stamp layers and color support
are not enabled by this slice.

PdfAnnotationBurn adds explicit native Burn for admitted static AP
(DIV-097), after ordinal removals and before editor transforms on an isolated
single-page document. It checks known subtype/placement flags, bounded nonempty
normal AP/parsed objects and absence of unsupported dynamic/opacity overrides.
PDFium flatten success alone is insufficient: reload, zero annotations, preserved
effective geometry and exact <=1024-viewport rendition hash must agree before
serialization. The sentinel owns one <=4 MiB frame per call; AP decompression is
still bounded by the outer native job, not by the managed size probe. Base page
text/vectors are not replaced by a raster. Native fidelity at other resolutions,
resource/text preservation, throughput and faults still require whole-stage tests.

`PdfAnnotationAuthoring` now applies supported vector note edits before preview
filtering/output policy. It imports each backend-owned local appearance through a
PDFium Form XObject, closes all temporary handles/pins, and preserves unrelated
source annotations. Original edit ordinals stay fixed until explicit descending
removals; new layers append in intent order. `PdfEditableAnnotation` recognizes
only bounded versioned DocView metadata with matching native geometry and Form AP;
unknown profiles remain read-only. Unchanged supported marks retain their AP/fonts.
Closed-output verification checks actual metadata/text/order/Rect and native Form
presence and captured original direction. Reauthoring after saved page rotation
uses the original profile orientation and swapped local dimensions where needed;
moving/resizing never implicitly turns text upright. This is not independent-reader fidelity.
See [PDF authoring assignment](../../docs/features/pdf-note-authoring-assignment.md)
and DIV-102; WPF editing, native acceptance and actual B13 archive save remain separate.

`RasterAnnotationPreview` draws only new ordinal-free local JPEG/PNG/BMP layers
through the same portable rasterizer. Normalized EXIF coordinates are not rotated
again; guarded-file XY density drives point fonts, and missing DPI is not invented.
Native source ordinals/removals are invalid for these sources. Stable numeric index
ordering and author-group view filters match the Wang path. The preview never
grants master conversion. Admitted isotropic-DPI JPEG notes can be projected to
PDF point bounds/stroke widths with unchanged physical font size and vector AP;
the base JPEG still passes exact encoded-stream verification after output reopen.
Non-square note conversion, note Burn/mirror, PNG/broader BMP output and full native
acceptance remain explicit pending capabilities rather than silently dropped layers.

`RasterTiffDocumentOutputWriter` adds the canonical BMP24 → TIFF path without using a
preview master. It validates each sealed source's hash/header/native facts, reads
only the inverse source window per 256x256 tile, swaps BGR to RGB and losslessly
encodes the exact cropped/flipped/rotated samples. `NativePixelGeometry` is shared
with the existing TIFF physical writer. No full-page bitmap or unregistered
temporary artifact is allocated. Its managed TiffStream adapter bounds writes,
seeks and cancellation while the caller owns durable flush/disposal. Closed-output
decoding must match each page's prepared tile digest, geometry and native density.
Supported density uses the legacy binary32 TIFF boundary; unknown DPI stays null.
An incomplete one-axis density pair remains unsupported because the library's
paired resolution field would otherwise materialize an invalid zero for the absent axis.
Pure BMP inputs can produce ordered multipage output. New notes use the common Wang
serializer/geometry for Keep, with the captured encoding/time, or the existing tile
compositor for explicit Burn. Registration of tag32932 is local to each writer;
closed reopen checks the raw payload digest or absence alongside the pixel digest.
Burn adds only one BGRA tile; filters in the viewer do not remove saved notes.
Inserted canonical BMP pages can now share a classic TIFF output with native TIFF
pages. RawOutput keeps existing TIFF chunks/metadata and directly writes BMP Deflate
tiles using this same generation core. First included TIFF chooses container endian;
heterogeneous TIFF endian stays unsupported. BMP native binary32 DPI is written as
an exact RATIONAL. Each inserted page has independent decoded tile/tag evidence;
no intermediate files or BMP passthrough are used. Broader BMP color/alpha/precision
and other raster conversion routes remain gated pending their adapters.
Canonical BMP Gray/BW now share DIV-091 integer conversion with native output and
preview before resampling. Unburned output is Gray8 or MSB-first BW1 MINISBLACK;
explicit Burn converts the base first, then retains coloured notes in RGB8. Reopen
checks the selected sample layout as well as decoded digests. Mono preview borrows
the same canonical source reader and retains only two crop rows plus viewport
buffers, without a full source bitmap or per-pixel seek. JPEG mono now uses the same
row/luma/resampling core over its bounded native-size decode. Opaque PNG8 now uses
the same native/mono path after streaming chunk/CRC/profile admission; broader
alpha/precision/animation/profile PNG capabilities remain explicitly unsupported.
This foundation has not yet passed the new native/independent-reader/GUI corpus.

RasterTiffDocumentOutputWriter also admits bounded Gray/RGB JPEG through
INativeRasterPixelDecoder. Shared NativeJpegColorAdmission preserves the exact
existing PDF color/profile gates. Canonical BMP keeps direct window reads; JPEG
uses one output-scoped lazy decode scratch, with source EXIF normalization once
and layer-only normalized helper facts after source verification. Pure/mixed
TIFF/BMP/JPEG/opaque PNG8 tiles and tags receive closed-output evidence. PNG container
checks precede codec construction, share one 128 MB scratch with JPEG, and retain
unknown physical DPI; unequal unitless aspect is refused rather than discarded.
This is preparation,
not DB publication, native corpus proof or completed B12 parity.

StampBitmapDecoder initially admits exact BMP/40-byte BI_RGB with checked native
dimensions, palette/stride/offset/length and positive recorded density. It borrows
encoded memory and reuses the bounded managed Wang decoder for one BGRA allocation.
Wang's default bottom-left transparency is unchanged; DSP explicitly uses white.
PNG support validates bounded chunks/CRC, geometry, static <=8-bit samples, density,
canonical sRGB metadata and exact EOF before a worker-local IPngRasterDecoder call.
The result preserves straight alpha and applies the same ordinary/DSP color key.
ICC/HDR/EXIF/animation/16-bit and missing-density inputs remain explicit unsupported
capabilities; no source copy, guessed physical size or GDI fallback is introduced.
Native/IPC/pixel acceptance follows the complete B12 logic/visual phase.

StampGeometry (now shared in Imaging.Contracts) maps decoded bitmap edges to original page pixels using verified
legacy stored-rotation, physical DPI, integer rectangle and stamp-center semantics.
PDF uses the legacy integer DPI (200, reduced above 24 inches); viewport dimensions never stand
in for source units. It has no allocation/native/UI/DB side effects. The compositor
then applies current crop/flip/rotation through a separate page-to-frame map.

StampPageViewFactory attaches optional same-render source-space metadata to preview
frames. PDF uses original SizeF/int rounding before mapping that grid into PDF points.
TIFF currently admits orientation=1 and known physical density; unknown coordinate
capability leaves metadata absent without disabling ordinary preview. Parent IPC
validates geometry. A stamp caller must reject missing metadata rather than infer DPI.

PdfMonochromePage replaces native PDF base content only for explicit Gray/BW,
sharing the legacy SizeF/int 200/reduced-DPI grid and DIV-091 conversion before
viewport resampling. It keeps original boxes/rotation and separate annotation
ordinals/AP/metadata, with a ≤12M-pixel native BGRx ROI and one hash row. Output
shares the ≤24M generated-pixel request cap, excludes mono from exact passthrough
and verifies closed image RGB identity. This loses base text/vector searchability
by design; the portable editor exposes a colour-choice notice. No source file,
DB/save permission or full-page cache changes. Native/independent-reader/GUI
acceptance remains pending the full B12 logic/visual and test phase; see
[assignment](../../docs/features/document-pdf-monochrome-assignment.md) and DIV-107.

TIFF-to-PDF rows share the native TIFF encoder's inverse map for all eight source
orientations. Admission bounds a row's decoded block band by the existing 128-block/
64 MiB cache; it does not enlarge the cache or depend on display pixels. Retained
original Wang layers still require source orientation 1, while empty/removed source
layers and new normalized notes use the broader pixel route. See
[assignment](../../docs/features/document-tiff-pdf-assignment.md) and DIV-111;
native orientation, independent-reader and compressed-read measurements are pending.

Explicit PDF-to-TIFF uses PdfBaseRaster, shared with native PDF monochrome: one
annotation-free legacy-grid ROI, at most 12M pixels/page with cumulative work bounded
by the enclosing five-minute job. TIFF streams/disposes each ROI, so it does not
share PDF output's separate 24M retained generated-image cap.
PdfTiffOutputSource resolves complete supported note profiles into Wang
Keep; source ordinals, timestamps and numeric stacking are rechecked before
conversion. Explicit Burn instead retains admitted original native AP on one
private PDF copy, applies supported edits/removals and the shared flatten sentinel.
Mono base conversion precedes coloured AP, and final RGB samples are not converted
or burned twice. Separate bounded AP budgets cover preflight and writing without
retaining every page.
Empty valid Burn avoids copy/AP/duplicate mono work and can use base-only Gray8/
BW1; graph/source are unchanged. Mixed TIFF output uses the existing tile/tag/
layout reopen checks. Source PDF guards/documents survive verification; the bitmap
is destroyed after each page and never enters display caches. Unknown retained
Keep notes or unsupported native AP/forms/security/signatures fail without automatic
loss. PdfRasterGeometry in Contracts predetermines the same ROI for Application's
receipt; Domain accepts only explicitly supplied cropped pixel geometry. See
[assignment](../../docs/features/document-pdf-tiff-assignment.md) and DIV-112–114;
native fidelity and GUI acceptance remain pending the complete B12 logic/visual.

AnnotationGroupDecoder reads Wang mark-level OiGroup and strict PDF /T labels without
decoding pixels, note bodies or DIBs. TIFF walks IFDs once; PDF owns one document and
one page/annotation at a time. Hydrated source labels are validation-only, and the
caller uses current draft marks. Complete bounded catalogs precede publication;
source resources remain immutable. New native group acceptance is pending B12.
