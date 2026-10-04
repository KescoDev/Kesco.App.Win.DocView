# B12 — исходные TIFF samples → PDF, первая bounded capability

Дополнение [editing assignment](document-editing-assignment.md); logic phase.
Legacy `ReadWriteDrawExtensions.GetImageModelPdfBytes` 1559–1640 для simple TIFF
создаёт промежуточные TIFF/PDF MemoryStream, пишет page directory и вызывает
`FillPdfMemoryStreamFromTiffStream` 1298–1330 → T2P.write_pdf. Другой branch
рисует BitmapForView. Source reference: page order/crop/transforms, actual TIFF
pixel representation/physical density, chosen annotation policy; не preview
resolution и не whole-document in-memory assembly. Решение [DIV-109](../legacy-divergences.md#div-109--tiff--pdf-исходные-samples-и-явная-граница-conversion-capability).

1. Native writer допускает выбранные classic TIFF страницы, в том числе в одном
   PDF с native PDF/BMP/JPEG/PNG. Cached source владеет одним hash-verified guard/
   bounded IFD index; decoder и ≤64MB/128-block cache живут только одну страницу,
   не входят в полноразмерный display cache. Full-page cache OFF не менять.
2. Первое admission — orientation=1, captured raw dimensions/XY resolution/unit
   и normalized density совпадают; PDF size использует независимые XY DPI.
   Unknown/unitless DPI не угадывать; orientation2–8 и alpha/ICC/transfer curves
   пока explicit unsupported. Только pixel/container/density/palette/Wang tags
   с известным self-contained contract; прочие TIFF metadata не выбрасывать
   silently ради нового формата.
3. Shared TiffNativeSamples.ValidateBurn допускает opaque gray/palette/RGB;
   Preserve/Color требуют exact RGB8 representation (16-bit не усекать, palette
   values либо historical8, либо exact replicated8). Explicit Gray/BW владеет
   существующей DIV-091 precision reduction. Read only source crop BGR rows;
   один общий PdfRasterSource ROI embedding/proof, native physical flip/turn
   позднее. ≤12M pixels/page, ≤24M/request вместе со всеми generated pages.
   No intermediate files, full TIFF/PDF buffers or preview-master.
4. Generalize the bounded PDF embedding row callback independently of single-
   frame raster metadata; old BMP/PNG/JPEG keep their own guards/admission/
   ReleasePixels. TIFF borrow confirms selected IFD/native facts before rows.
   Decoder strips/tiles ≤32MB, source cache≤64MB, PDF ROI bitmap≤36MB; only row
   plus decoded source blocks. Source guard survives output closed reopen.
5. Новые PDF notes на TIFF без retained source layers идут через существующий
   isotropic ConvertEdits/vector authoring Keep/Burn; источник их после output
   reopen остаётся рабочей копией. Unknown Wang payload не считать пустым:
   initial Keep/Burn admits absent/exact empty envelope или complete framing,
   когда **все** original mark ordinals явно удалены. Global Remove отдельно
   разрешает не переносить original payload. Любой retained original layer,
   document-only record, source-ordinal edit либо ambiguous/malformed envelope
   — явный unsupported, исходник/черновик остаются. Не автоматически Remove/Burn.
6. Validate three mutually exclusive native facts (PDF/TIFF/local raster),
   TIFF never enters PDF byte passthrough. Converted page index=0 after selecting
   original index; source/page order unaffected. Closed reopen checks physical
   dimensions/user rotation, exact RGB digest and authored notes. This does not
   establish complete original Wang→PDF note conversion, arbitrary metadata/
   orientations/profiles or PDF→TIFF; эти части сохраняются в Remaining B12.

После complete B12 logic/visual: multipage/noncontiguous/mixed/order/duplicate
budgets, packed gray/MINISWHITE/palette/RGB/compressions/strips/tiles, unequal DPI/
cm units, native ROI corners/flip/turn/mono, empty/removed/retained/malformed Wang,
new note Keep/Burn, independent reader/source SHA/cancel/memory and finite GUI
format choice/unsupported recovery. Tests/GUI сейчас не писать. Приёмка pending.

First logic capability подключена: `PdfTiffSource`, shared source-row callback,
geometry/policy/caps, mixed writer routing и closed sample/physical/note evidence.
Focused format/verify, Release build 0 warnings/errors и 33 существующих imaging/
worker/architecture tests PASS. Они не покрывают новый TIFF→PDF corpus; broader
original Wang/orientation/profile/metadata и WPF/test-phase остаются в Remaining.
