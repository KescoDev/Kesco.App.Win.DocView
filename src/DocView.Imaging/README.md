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
Unknown framing/encoding/orientation and native PDF layers/forms stay explicitly
opaque. This is lazy source inspection, not full annotation rendering/native file
output or a completed editor; new B12 tests/GUI follow the whole logic/visual cycle.
