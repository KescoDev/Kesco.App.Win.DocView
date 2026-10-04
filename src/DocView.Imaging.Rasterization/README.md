# DocView.Imaging.Rasterization

`SkiaPreviewRenderer` optionally accelerates display resampling and exact bounded
orientation/flip/rotation. It owns one lazy, thread-affine, actually probed Skia
GPU context with a 32 MiB resource cache. `WindowsWglContext` is an isolated
Windows adapter using an invisible private window; no WPF/WinForms/GDI+ image
processing is introduced. Unsupported platforms/devices use CPU. Target/readback
failure disables GPU and a complete CPU redraw replaces partial output. Native
output and PDFium/LibTiff decoding do not become GPU operations.
See [GPU assignment](../../docs/features/skia-gpu-rendering-assignment.md).

`SkiaRasterPageDecoder` is the worker-only local JPEG/PNG/BMP inspector/preview
backend. Seekable file-backed codecs retain no source-byte clone. Source admission
is 32 million pixels; JPEG may use native downsampling while PNG/BMP can require
one full admitted raster. Declared orientation, crop, flips and quarter turns are
composed into the final ≤4-million-pixel white-backed sRGB frame. Original bytes,
depth/profile/alpha are not converted into an output master. Unknown native
capabilities, animation and unsupported color/output paths fail explicitly.
See [local raster assignment](../../docs/features/document-raster-import-assignment.md).

Its separate `INativeRasterPixelDecoder` port inspects/decodes a borrowed sealed
JPEG/PNG stream into the native TIFF writer's bounded shared BGRA8 scratch. Raw size
and orientation are rechecked; no downsampling, premultiplication, alpha/profile
flattening or color-space conversion. Codec/stream wrappers/pins end before return;
caller owns source/buffer and discards partial data on error. Container/profile
gates belong to Imaging, not this codec. New native conversion acceptance is pending.

Portable SkiaSharp/HarfBuzz implementation of the worker-only
`IAnnotationRasterizer` contract. Draw ordered source primitives into a borrowed
bounded BGRA display frame, without full-page/mark intermediate bitmaps.

Only `DocView.Imaging.Worker` composes this adapter. It depends on
Imaging.Contracts and pinned permissively licensed rendering packages; never
Domain, Application, persistence or UI. Surfaces/paints/fonts/shapers/blobs/pins
are request-scoped; caller owns every buffer. Point fonts require captured
physical DPI and an available actual family/style. Unknown capability fails;
no guessed font/codepage, URL or filesystem resource resolution.

See [ADR 0009](../../docs/adr/0009-annotation-rasterizer.md), DIV-094 and
[B12 annotation assignment](../../docs/features/document-annotations-assignment.md).
New native pixel/font/rotation/fault/performance coverage follows all B12
logic/visual. Windows builds do not prove Linux/macOS execution or fidelity.

`AnnotationBidiParagraph` resolves each bounded source paragraph once using an
internal managed bidi core and pinned embedded Unicode17 properties. Line fitting
keeps paragraph context; explicit direction/script HarfBuzz runs, grapheme-safe
wrapping and eight-space tab advances share the same TIF/PDF layout. Original
text remains immutable. Bidi arrays belong to one operation; only the immutable
property table survives requests. See [assignment](../../docs/features/annotation-text-layout-assignment.md)
and [vendor provenance](Annotations/Bidi/Vendor/README.md). Unicode conformance,
font corpus and throughput acceptance are pending, rather than implied by build.

`SkiaPdfAnnotationAppearance` implements `IPdfAnnotationAppearance` for new
DocView PDF notes. It reuses the TIFF clipping/shaping layout on a vector PDF
canvas, with exact font selection and version-aware OS/2 editable-subset admission.
One native memory stream lives through document Close; only <=16 MiB then copies
to the caller-owned byte array. No source PDF/page bitmap, file or managed stream
callback is involved. The parent process memory/deadline bounds native allocation.
PDFium attachment, native geometry, metadata and the 64 MiB request budget belong
to Imaging, not this backend. See the [assignment](../../docs/features/pdf-note-authoring-assignment.md).

## PNG stamp pixel adapter

`SkiaPngRasterDecoder` implements worker-only `IPngRasterDecoder`. The main imaging
assembly admits the PNG container, dimensions, density and color metadata first.
The adapter borrows/pins encoded memory until SKCodec and SKData have been disposed,
allocates one bounded BGRA array, and rejects partial or animated native output.
It performs no density inference, database access, orientation or color-key policy.
Native calls run only in the parent's bounded worker job, whose deadline/cancellation
kills and drains a stalled decoder. Pixel fidelity acceptance remains part of B12.

`SkiaStampRasterizer` composes sequential immutable stamp layers into a private
opaque frame using independent bitmap-to-page and page-to-frame affine maps.
No rotated bitmap or page-sized intermediate is created; straight-alpha sources
are pinned only through each draw. Producer owns layer ordering, lazy decoding,
and authority. Caller discards partial destination pixels on error/cancellation.
Composition transport is owned by the worker/infrastructure; complete viewer/save
wiring and fidelity acceptance remain pending B12.
