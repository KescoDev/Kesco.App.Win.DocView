# DocView.Imaging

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
This is lazy source inspection/record writing, not full annotation rendering/native file
output or a completed editor; new B12 tests/GUI follow the whole logic/visual cycle.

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
flattening, source overwrite or DB IDs. IPC/provider/Application/stamp hookup, full
AP/color/raster fidelity and new stage tests/GUI remain pending; these native
preparation primitives alone do not expose production saving.

The isolated worker now frames this PDF preparation through bounded versioned
stdio batches and returns the reopened native page geometry. Current authority,
registered output cleanup and Application publication still belong to the next
provider/owner slice; IPC construction is not stage fidelity validation.

TiffDocumentOutputWriter/ClassicTiffOutputSource add worker-owned raw preparation
for selected unchanged raster pages: sealed hashes, one indexed directory chain,
known self-contained tag values and streaming selected compressed chunks through
128 KiB. No excluded page data/full RGB raster is copied into a rewritten container.
Keep retains the source Wang tag, explicit Remove omits it; source compression,
palette/predictor/DPI/ICC stay exact while offsets/page tags are rewritten. Changed
geometry/colour/AP, linked unknown tags, old JPEG offset graphs and mixed byte order
are explicit unsupported; a whole unchanged source preserves all bytes. Output
closes/reopens with exact native page/DPI/orientation checks and hash. This builds,
but actual pixel/tag/codec/performance acceptance and complete B12 tests/GUI remain
pending. NativeOutputPlan/Protocol are shared private DTOs, not save authority.

TiffPhysicalPageEncoder/TiffNativeSamples add sample-preserving unsigned contig
crop/flips/quarter-turns: direct IFD access, source orientation inversion and bounded
decoded native blocks (32 MiB each, 64 MiB/128-entry LRU), one 256x256 tile at a time.
Palette/gray packed bits and 8/16-bit RGB(A) remain in their native representation;
16-bit samples restore output endian, packed samples use MSB. Output uses lossless
Deflate without intermediate page/document buffers, normalized geometry and correct
DPI axis interchange. This operation cache is not the configurable full-page UI
reopening cache and is always released at page completion. Edited/Burn layers,
Keep Wang under spatial changes, colour/mixed/raster conversion and unsupported
sample representations remain explicit capability gates. Structural checks/build
do not establish pixel/alpha/ICC/codec/performance parity; whole B12 testing remains.
