# ADR 0009 — portable annotation rasterizer

Status: implementation decision for B12.02; native fidelity/performance and other OS acceptance pending.

Legacy `ReadWriteDrawExtensions.DrawTiffAnnotations` (DocumentImageEditor baseline
8e6c4548, lines 737–842) renders Wang frame/marker/text/note, then embedded DIB,
using GDI+ font wrapping, page DPI, mark-local rotation and stable index order.
Its full-size per-mark bitmap allocation must not accompany the behavior.

The user clarified on 03.10.2026 that the application is planned to be
cross-platform. Use SkiaSharp + SkiaSharp.HarfBuzz 4.153.1 with a replaceable
`IAnnotationRasterizer` contract and the separate `DocView.Imaging.Rasterization`
assembly. Only the isolated imaging worker composes it; no WinForms, WPF, Domain,
Application or ViewModel dependency. Borrow/pin the bounded BGRA display buffer
and clip each source mark through an affine viewport map, without a full
page/mark-sized intermediate bitmap.

Skia and HarfBuzz permit portability; GDI+/DirectWrite would tie reusable
drawing to Windows. Font shaping/wrapping/rasterization may differ from legacy
(DIV-094); capture actual family/style, physical DPI, mark geometry/orientation
and Unicode without silent substitution. Missing capability fails explicitly.
Skia support does not establish a portable application: WPF, job control,
other OS adapters and native codec packaging require separate future work.
Benchmark the same text/image/rotation corpus and inspect fidelity in the B12
testing phase after all logic/visual. No speed/parity claim precedes measurements.

Existing PDF annotations retain native PDFium appearances. New DocView notes use
the same Skia text layout to produce a vector PDF Form appearance, imported by
PDFium without rasterizing the source page; see DIV-102 and the
[PDF authoring assignment](../features/pdf-note-authoring-assignment.md).
Managed DIB geometry/format/byte validation precedes pixel allocation; initially
only bounded self-contained uncompressed variants pass. Filenames/links are
inert. Viewer filtering is separate from output Keep/Burn/Remove and authority.
This preview backend does not enable Burn/save without fidelity integration.
All surfaces, paints, fonts, text blobs/shapers and pins are request-scoped.

Primary references checked 03.10.2026:
[SkiaSharp](https://www.nuget.org/packages/SkiaSharp/4.153.1),
[text shaping](https://www.nuget.org/packages/SkiaSharp.HarfBuzz/4.153.1),
[Linux assets](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux/4.153.1),
[SkiaSharp source/licensing](https://github.com/mono/SkiaSharp).
Pin compatible native assets and ship their actual third-party notices.
Linux/macOS execution and servicing validation remain explicit release gates.

04.10.2026: shared text layout adds only the internal managed bidi core from
RichTextKit (pinned Apache-2.0 source) and embedded Unicode17 direction/bracket
properties. Full RichTextKit would duplicate the existing font/Skia pipeline;
ICU would introduce another native deployment boundary. Explicit HarfBuzz
direction/script remains the glyph backend; one paragraph owns mutable bidi
buffers, and the existing shared work/native deadline budgets remain in force.
See [assignment](../features/annotation-text-layout-assignment.md), DIV-103 and
[provenance](../../src/DocView.Imaging.Rasterization/Annotations/Bidi/Vendor/README.md).
Build/regression success does not establish Unicode conformance or GDI parity.
