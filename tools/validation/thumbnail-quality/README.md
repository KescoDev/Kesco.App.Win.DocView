# RGB TIFF thumbnail quality/performance

Build `ThumbnailQuality.csproj` with Release and the selected `DocViewTiffBackend`.
Run `ThumbnailQuality.exe <source> <private-output-directory> [--legacy]` to measure
five repetitions of selected pages at 110/220 bounds and one sequential 100-page
sweep. PNGs remain private local artifacts; do not commit images of user documents.

`--legacy` reproduces the TIFF path in `ReadWriteDrawExtensions.ReadPageForAction`
and `PageModel.BitmapThumbnail`: cached source bytes, WPF TIFF frame, BMP encoding,
then `new System.Drawing.Bitmap(image, fittedSize)`. It does not start the legacy UI.

`ThumbnailQuality.exe --compare <before.png> <after.png> <legacy.png> <metrics.json>`
computes RGB RMSE at identical dimensions. PDF can be measured with the ordinary
command; the supplied PDF contains more pages than the shortened TIFF, so the sweep
is capped at the first 100 pages for both formats.

For alternating warm worker measurements:

```powershell
py tools/validation/thumbnail-quality/paired.py --before <old-worker.exe> --after <new-worker.exe> --input <100-page.tif> --output <private-measurements.json>
```

Two owned hidden workers run three 100-page passes, alternating order per page and
pass. The benchmark retains only timings, not pixels or text; each worker has a
120-second lifetime deadline and is closed/reaped in `finally`. No SQL, mail or UI
application runs. Use a quiet stand when measuring, and keep source-size/pixel-policy
parameters identical between versions.
