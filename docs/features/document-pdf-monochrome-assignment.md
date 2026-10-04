# B12 — явное Gray/BW для исходной PDF-страницы

Обязательное дополнение [редактора](document-editing-assignment.md), logic phase.
Решение до реализации: [DIV-107](../legacy-divergences.md#div-107--явная-растеризация-pdf-graybw-с-сохранением-слоёв).

## Проверенный legacy путь

`Kesco.Lib.Win.DocumentImageEditor/Models/ImageModel.cs:TryReadPdf` 1595–1613
задаёт `PdfResolutionForView=200`; для longest SizeF extent >1728 points
уменьшает DPI, затем приводит его к int. `PageModel` отдельно усекает pixel
dimensions. `ReadWriteDrawExtensions.GetImageModelPdfBytes` 1559–1639 для
несimple Gray/BW идёт через bitmap; `GetItstImageFromPdfPageModel` 1411+
использует `BitmapForView`, после чего формирует image PDF. Vector/text base
при этой операции перестаёт быть исходным PDF content. GDI, Bitmap clone и
whole-file MemoryStream не переносить. Общий `StampGeometry.PdfPageSpace`
уже воспроизводит SizeF/int grid; не брать размеры preview viewport.

## Задание реализации

1. Явный выбор Grayscale/BlackWhite для PDF заменяет base content только в
   owned private worker document. Preserve/Color не включают этот путь, включая
   неподдерживаемый input. ViewModel предоставляет понятное предупреждение:
   после Gray/BW текст/векторы станут изображением; исходник и undo остаются.
   Это не новое неявное consent окно и не разрешение подписанного редактирования.
2. Один PDF-specific helper используется output и preview **до** authoring/
   visibility/Burn. Native page/captured dimensions/boxes/rotation проверяются.
   Annotation ordinals/metadata/AP и geometry остаются прежними. Только base
   render, без FPDF_ANNOT; notes/stamps сохраняют свои цвета согласно DIV-091.
3. Grid — legacy full page integer pixel extents. ROI берёт floor left/top и
   ceil right/bottom в этом grid, зажимает transient sample window full grid.
   Exact fractional PDF crop остаётся прежним; embedded image помещается по
   actual sample-window point edges, затем native crop его обрезает. Flips/
   user turns выполняются позднее ровно один раз. Preview применяет тот же
   grid/conversion до viewport resampling, без зависимости от размера окна.
4. PDFium RenderPageBitmapWithMatrix уже нормализует effective box/rotation;
   передать только normalized points → ROI pixels scale/offset, без двойного
   user-space transform. Image placement использует обратный SourceGeometry
   и сохраняет исходные native boxes/rotation. Нативный ABI pinned binding
   проверять отдельно; upstream main не доказывает corpus fidelity.
5. Native BGRx ROI allocation ≤12M pixels/48MB; integer DIV-091 conversion
   inplace, одна RGB hash row, без второго managed full-page buffer. Lossless
   embedded RGB samples и RGB SHA проверяются после закрытия/reopen. Максимум
   24M generated pixels на output request вместе с raster-source pages;
   count duplicate included pages тоже. Original object count ≤16384.
   Rejected budget оставляет graph/source/dirty/history доступными.
6. Borrowed page/document принадлежит caller; helper владеет bitmap/temporary
   image до вставки/row/hash/matrix/clip. RemoveObject передаёт владение caller,
   каждый removed object Destroy. Частично изменённый private page при любой
   ошибке выбрасывает caller; исходный guarded source не меняется. Отмена
   между native вызовами/строками, parent worker deadline/kill для зависшего
   native render. Никакого UI, GDI, DB, timers, display cache или нового фонового
   task в helper; действующий full-page cache OFF остаётся.
7. OriginalPassthrough исключает mono даже без crop/turn/layer изменений.
   Reopen native-PDF mono проверяет bitmap proof и ожидаемую native rotation;
   mirror использует canonical output rotation. Existing source crypto/forms/
   signatures/profile/save permissions не ослаблять. TIFF↔PDF и прочие image
   capabilities этим заданием не объявлять выполненными.

Основание native coordinate/ownership решения: официальный
[CPDF_Page display matrix](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/core/fpdfapi/page/cpdf_page.cpp),
[SDK render implementation](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/fpdfsdk/fpdf_view.cpp)
и [edit API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_edit.h).

## Приёмка после всей logic/visual B12

Новые tests/GUI писать в test phase: coloured text/vector/image, blank page,
nonzero/inherited boxes и все native rotations, fractional crop/ROI edges,
flips/turns/undo/redo, Keep/Burn/Remove и author visibility, note metadata/AP
reopen, exact expected RGB SHA, independent reader physical geometry,
source SHA immutable, duplicate/request budgets, cancellation/deadline and
finite GUI warning/colour switch/discard. Existing build/regressions не являются
этим corpus.

Подключена logic foundation: `PdfMonochromePage` используется native output и
preview до authoring/filter; allocation budgets, mono passthrough exclusion,
original geometry checks, closed RGB proof и portable `ColorConversionNotice`
реализованы. Release build 0 warnings/errors и focused format/verify проходят.
Notice ещё требуется разместить в WPF visual phase; новый native/independent
reader/GUI corpus не выполнен. B12 остаётся InProgress.
