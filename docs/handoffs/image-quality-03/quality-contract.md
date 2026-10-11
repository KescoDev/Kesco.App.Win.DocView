# Actual quality/viewport contract v1

Frozen correction source8ddc8aa0 precedes this package. Quality policy CoverageGrayV1 applies only to actual unsigned1-bit/Gray8 single-channel MINISWHITE/MINISBLACK when downsampling in both axes. Fractional boundaries use exact integer area overlaps; other representations/color intents stay on existing paths. Budgets: output BGRA<=16MiB, output accumulator<=32MiB, horizontal map<=2.4MiB, native sample cache<=64MiB/128 blocks, one block<=32MiB. Existing source limits remain; no fullsourceBGRA or default cache increase. Existing ReadDecodeCombined/TransformResampleWithDecode stage naming remains inclusive; an additive AreaCoverage stage observes quality work, including block IO.

Implemented in product 2b9b523c and its lifecycle follow-up. Detail uses existing Region crop/D4 and native coordinate geometry. Publication identity includes page/revision, annotation-view generation, source crop/rotation/flip, visible source rectangle and output device-pixel dimensions. Overview remains visible until a matching detail is published. B should compare independent source regions, not overview upscaling. This is an implemented contract; independent acceptance remains open.

## Coordinates and modes

| Mode/surface | Actual logical extent and units |
|---|---|
| Editor PixelPercent | TIFF cropped source pixels times scale are WPF DIP. PDF uses the existing StampGeometry.PdfPageSpace reference grid times scale, not PDF points directly. No universal source-DPI-to-96-DIP conversion. |
| Editor FitWidth / FitHeight / FitPage | Reference grid above scaled to viewport DIP width, height, or the smaller fitting ratio. Odd quarter-turns exchange axes. |
| Editor PhysicalSize | Transformed native dimensions / source DPI × physical screen pixels per inch / WPF device pixels per DIP, per axis. Missing physical/source density is an explicit unavailable mode. |
| Main preview | Existing overview display extent/zoom is the logical DIP extent; detail maps that extent to actual worker SourceGeometry. This does not redefine main zoom as the editor's physical mode. |

`EditorDetailGeometry.For` intersects visible scroll offsets and viewport dimensions in DIP with the full-page logical extent. It maps through inverse crop/D4 to native source units: TIFF pixels or PDF points. TIFF ROI rounds outward to integer boundaries and intersects the crop; PDF retains fractions. Placement maps that ROI back through D4 into full-page DIP. Pointer and annotation geometry remains full-page geometry.

Output is placement DIP × device pixels per DIP, capped by protocol dimension/pixel limits. TIFF additionally caps output to available source samples; PDF requests device-resolution rasterization. Overview density ≤1.01 in both axes needs no detail. Maximum detail is 4 megapixels, 16 MiB BGRA. Requested and published ROI/output must match; a differently sampled result cannot be presented as the current detail.

## Publication and external proof

Main identity: overview reference, navigation intent/context, image metadata revision, page, effective rotation, current lease, ROI/output, known source-file evidence. Editor identity: draft owner/page/graph revision, annotation-view revision, ROI/output and current available subscription. Crop/D4 belongs to that graph revision. The selected backend is fixed by the build; quality policy is CoverageGrayV1 only for its admitted gray inputs. No fallback from Native to Managed.

Actual frozen WPF bitmap is published separately from the overview. The owned GuiProof reads the displayed detail bitmap/placement and correlates them with current model ROI and source geometry; its private proof artifacts include worker executable hash and backend. Editor TIFF native-size proof compares displayed pixels to independently decoded strips. Main downsample gray reference is being verified separately. PDF independent pixel oracle belongs to B. This document is a comparison contract, not evidence that every oracle has passed.

Opt-in publication receipt in the existing product diagnostics path is still **UNKNOWN / not implemented**. External tooling must not infer a receipt, per-intent counter, or actual displayed hash from decode-stage completion. Pending/cancelled/stale aggregate counters and measured combined peak memory are also **UNKNOWN** in the current handoff. Private image artifacts stay outside shared logs; no new logger or authentication bypass is authorized by this contract.

## Ownership and completion

One current detail buffer and one active operation per view; main intent queue capacity one. Superseded work is cancelled and late results are gated. Main consumer is joined on close. Editor follow-up invalidates/drains detail before releasing the view and disposes its slot only after successful release; dirty-close refusal keeps the slot usable for retry. This close ordering requires focused regression evidence before final acceptance. Worker coverage currently uses CancellationToken.None internally: active request cancellation is process termination, not cooperative strip-row cancellation.

The current main-preview implementation adds optional `PageReply.SourceGeometry` / `PageFrame.SourceGeometry`: actual oriented TIFF pixels or PDF points, page index and effective stored+view quarter-turns. This is producer metadata, not authority/cache evidence. Existing framing/header/pixel caps remain. The parent validates geometry and request correlation; stamp composition preserves it. Missing geometry disables this optional detail path rather than guessing PDF points from the legacy stamp grid.

Main-preview details use the existing fresh catalog read before and after rendering, archive copy resolution and overlay compositor. ROI explicitly bypasses full-page cache, even ON; only one current detail frame is retained, not a tile/full-page cache. The intent coalesces to capacity one, cancels pending thumbnails/prefetch without clearing their cache, and releases lower-priority work after publication/refusal. Detail requires matching overview reference, context, metadata revision, page, rotation, ROI/output, lease and known source-file evidence. Clear/selection/close invalidates it. PDF/TIFF mapping reuses `EditorDetailGeometry`, and WPF pointer overlays stay in full-page geometry.

Additional display memory above the existing overview is at most 16MiB detail BGRA + 16MiB frozen WPF copy. While replacing it, the single active worker may additionally own bounded output/scratch/coverage buffers within its existing 512MiB job. Coverage uses at most 32MiB accumulators +2.4MiB column map +one32MiB source block, with existing sample-cache caps. These are allocation limits, not measured aggregate working-set observations. The remaining memory measurements and independent main-preview pixel comparisons remain required.
