# A64: captured external overlays in Native output

This is an output capability extension for the common Email/Disk workspace. The separate TIFF right/bottom viewing incident remains OPEN under [its diagnostic report](../agent-a-tiff-edge-64-2026-10-22/report.md); this work does not change that conclusion or mask viewer pixels.

## Contract and ownership

- `NativeOutputPage.ExternalOverlays` is optional/null by default. Existing callers and already finished editor artifacts retain the old output path and never receive a second raw DB layer.
- `NativeExternalPageOverlays` carries the verified original `StampPageSpace`, ordered `EncodedStampLayer` values using the existing placement/internal-mark contract, and independent `IsAnnulled`. It carries no DB identity or release authority.
- The common workspace captures DB state/geometry once, retains its immutable snapshot, and supplies a map by stable editing `Page.Id`. The provider projects only included pages and synchronously defensively copies admitted artwork. Page reorder does not change layer ownership.
- `EditingStampOutput.Remove` suppresses stamp images only. Annulment remains independent, matching legacy `drawTitles`. Native Wang/PDF annotation Keep/Burn/Remove retains its existing policy and capability gates.
- Each encoded artwork is at most 8 MiB; aggregate encoded output artwork is at most 64 MiB and 65536 layers, at most 4096 on one page. Sources and copied bytes remain owned through preparation/worker drain. No DB query is introduced during navigation or physical preparation.
- Additive provider overloads preserve both ordinary output and marked output. Archive identity, permission/signature freshness and audit sequencing remain with the existing A64 workspace/release owner.

## Physical path

The parent transmits small ordered `Overlay`/`Stamp` headers plus raw binary artwork after annotation metadata, before Finish/EOF. Header/count/remaining-byte bounds are checked before allocating or reading each payload. Image bytes are excluded from page JSON; empty new fields are omitted so old empty framing remains unchanged. A worker lacking overlay ordering support refuses the extra frames rather than silently producing a layer-free result.

The worker reuses `StampBitmapDecoder`, `StampGeometry.BitmapToPage` and the shared Skia stamp drawing implementation. Saved page rotation and arbitrary stamp angle remain distinct. Only small per-request layout metadata is cached; TIFF tiles cull nonintersecting artwork before decoding it. Annulment uses a source-grid red Arial diagonal title, repeated as in the existing display/legacy title contract, with height 2.5% of the original page diagonal.

For PDF, one transparent overlay page is imported as a Form XObject onto the private native page **before** normal crop/rotation. `PdfSourceGeometry.PlaceAppearance` preserves intrinsic Rotate and nonzero effective CropBox mapping. The source PDF's text/vector content and retained annotation AP are not rasterized. Generated raster-base verification keeps its original pixel hash check and allows exactly the known additional external Form rather than accepting arbitrary extra base images.

For TIFF, the existing bounded tile path converts the admitted base samples to its existing RGB8 Burn representation and composes external appearances after any explicitly burned Wang notes. Retained Wang tags remain separate when requested. Source high precision/profile/alpha combinations that the existing Burn contract cannot represent are refused before output creation, with typed TIFF sample capability refusal. Explicit supported monochrome conversion retains its existing contract. No source row/column is cropped or painted to hide an edge.

## Focused proof

Initial product pin: **`7497e37a`**, PDF pixel-ownership follow-up: **`3af6073c`**. Initial actual Native Release worker/stdin-stdout proof: **9/9 PASS, 0 failed, 12 seconds**, including real generated TIFF/PDF inspection. After the ownership follow-up, the affected focused set plus its new compaction test passed **6/6, 0 failed, 11 seconds**. [Bounded evidence](native-overlays-evidence.json) records both scopes and the actual worker/imaging/native-binary identities, without source payloads. The native worker and all referenced dependencies compiled successfully; existing package/nullability/XML-comment warnings remain.

Command:

```powershell
dotnet test tools/validation/native-overlays-64/FocusedTests/FocusedTests.csproj -c Release -p:DocViewTiffBackend=Native --logger 'trx;LogFileName=native-overlays-64-final.trx' --results-directory C:\docView_migration\artifacts\native-overlays-64
```

The first run passed 6/9. Three test harness failures were corrected: `.995` on a 400-pixel fixture addressed its penultimate column rather than the authored last column, and the standalone JSON check needed the same initialized empty annotation/removal arrays that the existing transport supplies. These fixes changed assertions/fixture normalization only; no product correction was inferred from them. The complete narrow set then passed 9/9.

The narrow `NativeExternalOutputTests` set exercises:

1. Actual Native TIFF/PDF bytes from an 83×61 source with real black last row/column, four authored stamp colors, stored90 + user90, reordered pages, immediate mutation of the caller's artwork buffer, and finished-input preparation without a second overlay.
2. Annulment retained independently of Stamp.Remove, in both file formats.
3. A native vector PDF with intrinsic Rotate90, nonzero CropBox, user crop/rotation, original text/path and retained normal note AP, stamp position and actual release mark.
4. Actual fixed internal-mark artwork compared with the existing isolated compositor.
5. 16/64-bit TIFF Preserve refusal before a target file exists, plus oversized/ambiguous binary protocol rejection.

The isolated project is `tools/validation/native-overlays-64/FocusedTests/FocusedTests.csproj`; builds/tests explicitly use `-c Release -p:DocViewTiffBackend=Native`. It uses synthetic local/private artifacts only: no production SQL writes, SMTP, prints, scans or distribution publication.

Output files are inspected while their owned leases are alive and removed through the existing provider/test cleanup after drain. The proof includes exact passthrough hash equality when preparing finished input with no captured raw overlays, independent LibTiff reading of stamped TIFF corners/true edges, and independent PdfPig reading of original PDF text/vector paths, a retained note's normal AP, stamp image presence and archive metadata. PDF glyph/path preservation is checked on a page whose existing Rotate90 and nonzero CropBox precede a further user crop/rotation.

Review identified a lifetime assumption in sharing the immediate raster stamp drawer with a PDF canvas: `SKImage.FromPixels` borrows the short-lived pinned managed buffer, while a retained PDF canvas may serialize later. The follow-up explicitly selects `SKImage.FromPixelCopy` only for PDF. The canvas/document retains native-owned pixels through Close; normal raster preview/TIFF still uses the existing immediate borrowed path. Copied raster pixels are capped at 64 MiB per PDF canvas, with the existing 16 MiB single appearance and 64 MiB cumulative encoded PDF-appearance budget also enforced. The new test forces a blocking compacting GC after the first image is drawn and while the second is decoded, before EndPage/Close, then reads both actual PDF stamp positions. This is an ownership correction, not a claimed reproduced TIFF viewing-line fix.

## Limits

This proves the technical Native output port on captured synthetic overlays. Common form DB capture, fresh archive/signature/release checks and actual Email/Disk GUI routing are owned and reported by the main A64 implementation; this report does not substitute a fake signature for production authority. No GUI or production service acceptance is claimed here.

Existing source/fidelity limits remain: unknown physical stamp density and unconfirmed nontrivial TIFF stamp orientation are refused, rather than guessed as 96 DPI. PDF forms/encryption/cryptographic-signature modification limits and retained-note mirror constraints remain unchanged. Existing TIFF Burn admission rejects unrepresentable source precision/profile/alpha; the new tests specifically confirm 16/64-bit Preserve refusal before output creation. Source content at real right/bottom edges is retained; the separate viewing-line investigation remains OPEN.
