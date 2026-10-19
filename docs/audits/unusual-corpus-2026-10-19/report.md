# Unusual TIFF/PDF read compatibility — 19.10.2026

Branch `codex/docview-rewrite`; product/tests/probe pin **637d3d9fbab7cf458a82efbfcb63c9d4f654b050**.
User supplied read-only local corpora `additional_corpus/test_pdf_stamps` and `additional_corpus/tiff_problem`.
No business documents, images, annotation text, names or raw corpus manifests are committed here.

## Result

**Native: 47/47 files prepared; all 95 pages pass full-page, base-thumbnail and layer-inspection requests
(285 successful checks).** All original hashes are unchanged. 33 TIFF page frames explicitly indicate
missing/short raster data; white substitutions are display recovery, not recovered original content.
`tiff_problem` includes 41 TIFF files and one PDF; the other corpus contains five PDFs.

| Corpus | Files | Native pages | Full page / thumbnail / layers |
|---|---:|---:|---|
| test_pdf_stamps | 5 | 7 | 7 / 7 / 7 PASS |
| tiff_problem | 42 | 88 | 88 / 88 / 88 PASS |

Aggregate evidence: [corpus-summary.json](corpus-summary.json), [test-summary.json](test-summary.json).
Detailed private evidence remains local in `C:\docView_migration\artifacts\corpus-oct19-release-native`
and `corpus-oct19-release-managed`; the baseline is `corpus-oct19-before-all`.

## Causes and changes

- PDF preview previously rejected every AcroForm, including static signature/widget appearances.
  A request-owned PDFium form environment now draws existing widget appearances after ordinary page
  rendering. It has no JavaScript platform, interaction, document actions or save route. Environment,
  callbacks and page are drained in order. Base thumbnails and Hidden mode omit these separate layers.
  XFA remains explicitly unsupported; displaying an appearance does not verify a digital signature.
- Zero TIFF density is admitted as **unknown DPI**, without inventing physical dimensions; original
  rational tags remain untouched. Stamp coordinates are unavailable when physical DPI is unknown.
- Single-channel JPEG pages incorrectly labelled RGB are normalized only in the read-only decoder.
- Some strips are full JPEG streams incorrectly labelled Deflate. Their bounded original streams
  use the existing Skia native raster adapter; width/height and complete decode are checked. This
  does not introduce another TIFF library or alter native output capabilities.
- Some YCbCr Deflate pages omit subsampling. Only a unique TIFF6 `(H,V)` layout matching the
  checksum-verified lengths of first/last stored strips is accepted. Valid factors are powers of two
  from 1 to 4 with vertical <= horizontal. Ambiguity is not resolved by choosing a plausible image.
- At the user's explicit choice, absent TIFF blocks become white and surviving blocks remain.
  Checksum-valid short RGB Deflate strips retain only whole decoded rows. Horizontal prediction is
  reversed before display. Missing/truncated zlib trailers and bad checksums do not transfer valid pixels.
- Native RGBA strip/tile calls now use stop-on-error. This exposed errors that ordinary RGBA calls
  could hide. No arbitrary failed nonempty block is converted into a successful blank block.
- `HasMissingRasterBlocks` survives both worker transports, cache/frame derivation and stamp
  composition. Viewer/editor show the same persistent warning; editor status wraps rather than
  truncating it. Output writers retain strict sample decoding and do not receive preview recovery.

The source is always read-only. No in-place repair, archive write, schema change, SQL or SMTP occurs.
No DPI setting, cache default, SQL0/SQL120 lifecycle or protected host source was changed.

## Verification

- **49 targeted tests PASS Native; 49 PASS Managed**, zero failed/skipped. Two native-only short-RGB
  recovery assertions are conditional on Native; this is not a Managed partial-RGB parity claim.
- Synthetic pixel oracles check exact surviving/white pixels, entirely absent rasters, actual viewer
  and editor worker warning transport, incorrect single-channel/JPEG labels, omitted YCbCr sampling,
  short RGB rows/checksums, source immutability, and refusal to use white substitutions as physical
  native output. PDF widgets/signature-field appearances, thumbnail/Hidden separation, crop/rotation
  and source immutability are checked with generated documents.
- Existing display parity, gray coverage, worker identity/failure, lifetime and interval regressions
  pass. Lifetime measurement is isolated from concurrent decoder-process tests. Interval retention
  asserts both existing limits (32 events and 4096 bytes), plus exact dropped-event accounting.
- Native Release WPF build PASS. Package publication rebuilds the committed tree with the existing
  Native / shared x64 Runtime / self-contained x86 LegacyBrowserHost profile.
- No Full/soak, production SQL, real mail/printing/scanning or GUI/domain acceptance was run.
  UI warning routing is compiled; the real worker transport and warning payload are exercised.

Reproduction commands are in [the probe README](../../../tools/validation/unusual-corpus/README.md).
Test filter: `UnusualDocumentReadTests|TiffBackendDisplayParityTests|TiffCoverageTests|PdfPipeline57Tests|TiffBackendIntervalTests|TiffBackendLifetimeTests|TiffBackendWorkerTests`
(each term uses `FullyQualifiedName~`, Release, selected `DocViewTiffBackend`).

## Remaining limits

Managed still refuses five TIFF files at codec admission (palette/header compatibility). Its corpus
result is 42/47 files prepared, 90 readable pages including PDFs; it is **not** the published backend.
No automatic fallback from a selected backend is introduced. Recovery is for reading; arbitrary
physical edits/output of damaged or incorrectly labelled source data can remain unsupported.
Unknown metadata layouts, irrecoverable compressed data and XFA are not declared supported.

Protected root/tracked `DocumentEditingHostService.cs`, old local validation files and stash entries
were preserved. No shared GUI guard was acquired; finite owned CLI workers exit after their requests.

References: [PDFium form appearance API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_formfill.h),
[libtiff TIFF/JPEG technical note](https://libtiff.gitlab.io/libtiff/specification/technote2.html).
[GIMP TIFF reader](https://github.com/GNOME/gimp/blob/master/plug-ins/file-tiff/file-tiff-load.c)
was reviewed for the user's recovery-convention question; exact GIMP/IrfanView corpus parity is not claimed.
