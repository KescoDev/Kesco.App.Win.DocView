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

## Следующий logic контракт: известные Wang заметки → PDF (до реализации)

Ограничение DIV-109 снимать только для проверенного canonical профиля.
Решение [DIV-110](../legacy-divergences.md#div-110--известные-wang-заметки-сохраняются-отдельными-pdf-слоями).
Source `AnnotationInspectionDecoder.Project`, Wang value reader/native patcher,
WangAnnotationRasterSource и PDF authoring/metadata повторно прочитаны.

1. Перед source decode проверить complete envelope и explicit removals. Global
   Remove и уже удалённые opaque ordinals остаются отдельными допустимыми
   intents. Retained source Frame/Marker/Text/Note требует full value decoding
   с declared source codepage, no mark/unknown document issues. Group/Index/Text/
   font/styles не угадывать. Other/Image/Line/unknown сохраняют explicit refusal.
2. Canonical admission: positive native bounds внутри full source; visible=1,
   highlighting/transparent=0; font width/escapement/orientation=0 и boolean
   flags0/1; text orientation/reserved/creation-scale=0, no text tail, points,
   embedded/filename/hyperlink/unknown data; rotation absent или new canonical
   1/1000/96×96/96×96/zero reserved. Reserved authoring values должны быть
   known neutral profile, а не маскироваться в PDF style. Unknown variant fails
   до файла. Это не permission: Application повторно проверяет текущие права.
3. Merge original projected marks, supplied source-target edits, removals и
   new ordinal-free notes **в original source space**, до crop/flips/turns.
   Target must exist, supported kind/index unchanged, no duplicate/removed target.
   Native target edits do not round-trip через ANSI writer: source decoding
   uses codepage, новое PDF text остаётся Unicode. Do not assign current author
   to untouched marks; supplied author for explicit edit already comes from
   Application. Stable signed IndexLabel order, old labels retained.
4. Each retained mark becomes a new editable DocView PDF annotation through
   the shared physical ConvertEdits/vector authoring. Source creation seconds
   preserve as standard UTC `/CreationDate`; invalid/unknown original timestamp
   unsupported until an explicit unknown-time mapping. Optional private
   NativeAnnotationEdit creation field carries only this immutable metadata,
   no raw Wang bytes cross IPC/logs. Authoring leaves an existing PDF date intact
   when field is absent; closed reopen verifies a supplied date.
5. Isotropic density required for retained/new notes, Keep mirror remains
   unsupported; Burn authoring/flatten runs after mono base and before native
   crop/user transforms. Keep preserves hidden/offcrop layers (DIV-084), all
   notes must fit full source for this new conversion. Full source remains sealed.
6. Writer owns one request-wide converted-note count/string budget seeded by
   input edits; reserve only additional retained originals, including repeated
   included source pages. ≤4096 notes/page, shared maximum edits/8Mi characters
   per request plus existing appearance budget. Reopen checks the **resolved**
   converted intent/counts, not old TIFF ordinals or only input edit count.
   One selected payload/decoded metadata is retained at a time; no tag-wide
   rewrite, raw binary metadata leak, timers or document history copies.

После всей B12 logic/visual: unchanged/edited/new/deleted notes, original author/
index/date, strict flags/unknown recovery, Unicode/encoding difference, mono
coloured notes, Keep/Burn/Remove/offcrop, repeated source budgets, source SHA,
native/independent-reader fidelity and finite GUI. Новые tests пока не писать.

Canonical layer bridge реализован в `PdfTiffSource.Layers`: original/edited/new
merge, preserved source author/index/positive creation time, strict neutral
profile checks, source-declared decoding и Unicode target edits. Resolved PDF
intent/reopen и whole-request additional-layer/string budget подключены.
NativeAnnotationEdit optional creation instant использует standard UTC PDF date;
Wang new record берёт supplied instant или existing first-save timestamp,
existing timestamps не переписываются. Release 0 warnings/errors, focused format/
verify и 33 существующих imaging/worker/architecture tests PASS. New source flags/
date/encoding/mixed/budget/native-reader/GUI corpus не проведён; B12 InProgress.

## Следующий logic контракт: original TIFF orientations 1–8 (до реализации)

`TiffPhysicalPageEncoder.ToRawPixel` и source-normalized TIFF preview используют
inverse original orientation после normalized crop; `NativeTiffPage` хранит
raw extents/resolution/unit отдельно. Вынести pixel-centre inverse TIFF map в
`NativePixelGeometry`, использовать TIFF physical encoder и PDF row bridge.
Все восемь orientation codes сохраняются, XY DPI уже обменены в prepared
geometry; user flips/turns не включать в source row map второй раз. Notes
retained из original TIFF orientation!=1 пока unsupported по annotation
normalization contract, empty/removed source и new normalized notes допускаются.

PDF row output при rotated/transposed strips/tiles может перечитывать большие
compressed blocks. Перед decode проверить working band для одной normalized
строки ROI: nontranspose tiles — touched source tile columns; transpose —
touched source block rows; strip last-row size учитывать. Требуемые decoded
blocks должны полностью помещаться в existing cache ≤128 blocks/64MiB при
block≤32MiB. Проверка только checked arithmetic по admitted metadata, не
preview buffer/cache и не full document bitmap. Превышение — explicit
unsupported (DIV-111), чтобы следующий output row не вызывал повторный decode
всей working band; другой tile-oriented embedding — отдельная оптимизация.
Source crop edges/notes/physical size/history не меняются. После полной logic/
visual: every orientation/native corner pixels/DPI/crop/turns/mono/new notes,
working-band boundaries/compressed read budget, independent-reader/fault/GUI.

Реализована shared inverse map всех eight original orientations в native TIFF
encoder и PDF source rows; crop/user D4 остаются separate. PDF preflight проверяет
resident working-band limits без decoding/allocation. Original orientation!=1
с retained source Wang пока явно unsupported; removed/empty/new notes работают
по normalized-space контракту. Focused format/verify, Release 0 warnings/errors,
33 existing imaging/worker/architecture regressions PASS (21 s). Это не native
orientation/performance corpus или новая B12 acceptance; они остаются в финальной
testing/GUI фазе после complete logic/visual.
