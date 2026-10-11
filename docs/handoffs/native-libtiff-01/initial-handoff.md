# Native libtiff: initial handoff

This is an implementation handoff, not Native acceptance or a finished comparison package.

The initial unchanged Managed WPF build passed at source `ab2a1eeb` (coordinator documentation over product `538610d1e42a8366bf166190b6a40bef83f10aec`): zero errors, 152 warnings, 57.16 seconds. The first adapter-backed Managed run passed all 22 `ImagingTests`, no skips; the finite supervisor drained 13 owned processes without forced cleanup. Evidence is held in the private invocation recorded by `%TEMP%/DocView-A-NativeTiff-run.txt`; immutable aggregates accompany the final report. The unchanged build is not an unchanged worker/GUI baseline, which remains a separate gate.

Selection: `DocViewTiffBackend=Managed|Native`, default Managed; invalid values fail. Build outputs now reside under each project's `bin/tiff/<backend>` and `obj/tiff/<backend>`, followed by configuration/framework/RID. Worker deployment names remain `ImagingWorker`, `BrowserHost`, `LegacyBrowserHost`. Fixtures explicitly retain BitMiracle as an independent oracle; it is not a Native production dependency.

`manifest-schema.json` pins the package handoff shape before publication. Native capability assertions and symmetric typed measurements are still under implementation. Do not compare variants until manifests and actual runtime identities are published from one immutable product commit. No current performance claim is made.

## Codec inventory

| Operation | Existing production consumer | Selected codec path | Verification gate |
|---|---|---|---|
| Directory/tags/DPI/orientation | SourcePreparationDecoder, StampPageViewFactory, ArchiveReleaseMetadataWriter | TiffCodec.Tiff session | Metadata + source preservation |
| Strip/tile display | TiffPageDecoder | ReadRGBAStrip/ReadRGBATile | Orientation 1–8, partial tiles/strips, palette/alpha |
| Physical unsigned samples | TiffNativeSamples, TiffSampleLayout | ReadEncodedStrip/ReadEncodedTile | Bilevel, 2/4/8/16-bit, endianness and metadata |
| Raster writer / reopen | RasterTiffDocumentOutputWriter + Annotations | ClientOpen + typed tags + WriteEncodedTile | Independent BitMiracle reopen, bounds, Wang |
| Transformed source and mixed raster encode | TiffPhysicalPageEncoder, RasterTiffDocumentOutputWriter.Mixed | Selected EncodeDeflateTile | Sample precision, rotate/crop, selected order |
| Raw lossless copy / classic container | TiffDocumentOutputWriter + Raster | Common bounded raw-copy/container; selected codec reopen | Byte-exact passthrough, unknown required tags |
| TIFF/PDF bridges / annotations | Existing writers, preparation and rendering | Shared policy/composition with selected TIFF codec | PDF/JPEG/PNG/BMP affected regressions |

Native ABI v1 exposes only DocView's existing operations and fixed Wang field registration. Variadic calls stay in C. Each handle has a 64 MiB single-allocation / 128 MiB cumulative libtiff allocation limit; external buffers have separate limits. C libtiff 4.7.2, zlib 1.3.1 and libjpeg-turbo 3.1.1 source archives are hash pinned. The initial JPEG build disables SIMD because NASM is not part of the installed prerequisite set; report this explicitly in later codec options. No BigTIFF or color-management expansion is claimed.
