# B12.02 — создание и изменение заметок PDF

Дополнение [обязательного требования редактора](document-annotations-assignment.md).
Порядок: logic → visual → tests/finite GUI → debug. Реализация по частям не означает
завершения B12.02 или доступности production save B13.

## Исходные контракты и решение до реализации

Legacy `Models/PdfAnnotations/PdfAnnotationsExtensions.ExtractPdfAnnotations`
читает `/T`, `/Contents`, `/Rect`, `/AP/N`, BBox/Matrix и некоторые ресурсы;
`DrawPdfAnnotations` отдельно рисует FreeText и JPEG Stamp через GDI+.
Это неполный reader/render, не контракт записи новых Unicode appearance.
Современный PDFium сохраняет исходные AP; текущий `PdfAnnotationPreview`
отклоняет Edits, metadata reader не объявляет исходные AP редактируемыми.

Новые бумажные заметки записывать как PDF Stamp annotation с native vector AP
и версионированными DocView metadata (DIV-102). Stamp здесь — PDF subtype,
не подпись/штамп из БД; нельзя смешивать права или сценарии этих сущностей.
Текст/автор хранятся также в стандартных `/Contents` и `/T`. Не подменять
сторонний FreeText/Stamp собственной моделью по одному совпадению subtype.

PDFium `FPDFAnnot_AppendObject` поддерживает Stamp/Ink, а публичный SetAP
не предоставляет полноценное управление font resources произвольного FreeText.
Использовать имеющийся Skia PDF backend для одного небольшого документа-appearance,
затем PDFium `FPDF_NewXObjectFromPage` / `FPDF_NewFormObjectFromXObject` для импорта
в AP. Не создавать полный page bitmap или добавлять новый PDF dependency.

## Реализация и границы

1. **Appearance port** в Imaging.Contracts, реализация в Imaging.Rasterization:
   один Note/Text/Frame/Marker в локальных PDF points, прозрачный фон за пределами
   фигуры. Общие wrapping/shaping/clip с TIFF через существующий Skia compositor.
   Родитель владеет возвращённым PDF byte array; native canvas/document/stream/font
   живут только в синхронном вызове внутри ограниченного worker. Без файлов, UI,
   прав, логирования текста и долгоживущего font cache.
2. **Бюджеты:** 16 MiB на appearance, 64 MiB суммарно на запрос, не более 4096
   marks; decoded metadata/text ограничены общим IPC budget, shaping — 16 Mi
   обработанных символов на appearance плюс deadline всего запроса. Проверка размера
   native stream до managed copy; process memory/deadline ограничивает нативную
   фазу до Close. Не выполнять неограниченный native callback в managed Stream.
3. **Шрифты:** точное семейство и bold/italic, без тихой подстановки. Перед PDF
   embedding проверять OpenType OS/2 fsType: поддерживаются installable/editable
   embedding с разрешённым subset outlines. Неизвестный/ограниченный профиль
   отклонять явно; без превращения текста в пиксели. Для old OS/2 учитывать
   версию и исторические значения flags по спецификации. Это capability gate,
   не утверждение о праве распространять исходный файл шрифта отдельно.
4. **Native codec:** `/DocViewNote` — ограниченные version/style/index metadata;
   строгие Unicode и JSON, дубликаты/unknown version/несогласованная geometry
   остаются opaque. Оригинальная аннотация с чужим AP не переписывается. Marker
   metadata не является ни доказательством происхождения, ни разрешением записи.
   Edit допускается только после полной проверки поддерживаемой формы.
5. **Geometry:** appearance local bottom-left → native page через обратное
   преобразование `PdfSourceGeometry`; `/Rect` задаётся отдельно. Original page
   rotation/crop и editor transform применяются каждый один раз. Контракт повторного
   редактирования после page rotation, установленный до расширения реализации:
   version-1 profile хранит native rotation при первоначальном создании. SourceOrdinal
   связывает edit с этим immutable profile, поэтому поворот текста не выводится из
   текущего viewport и не теряется при move/resize/style edit. Разность текущего
   native rotation и записанного даёт относительный поворот appearance. При нечётном
   повороте локальные размеры меняются местами; векторная affine placement применяет
   этот поворот до отображения в user space. Новый mark ориентирован по текущей
   странице; старый сохраняет исходное направление. Worker возвращает внутренние
   expected layer descriptors (ordinal/edit/orientation), чтобы closed reopen
   сравнивал сохранённое направление с захваченным исходным, не с самим результатом.
   Никаких новых UI/Domain-dependent native handles и переориентации строк по догадке.
6. **Preview/output:** один native authoring adapter; исходные ordinal identities
   стабильны до removals; существующий layer заменяется на том же месте, новые
   добавляются в порядке intents. Viewer filter применяется после authoring,
   независимо от Keep/Burn/Remove. Ошибка отбрасывает весь private result, исходник
   неизменен. Output receipt требует closed reopen, metadata/AP/resource проверки;
   B13 запись в архив остаётся отдельным transaction/CAS workflow.
7. **Application/UI:** существующие current permission, author, draft queue,
   stale-revision protection и общая undo history. Единственные дополнительные
   ограничения — фактические format capabilities с понятной ошибкой пользователю.

## Приёмка после logic/visual

Общий renderer текста следует [bidi/tab заданию](annotation-text-layout-assignment.md)
и DIV-103, с тем же font embedding gate и сохранением исходной Unicode строки.

Создать/редактировать/переместить/resize/delete/undo/redo для PDF и TIF; Unicode
и оформление; native rotations 0/90/180/270, crop/nonzero origin; соседние чужие
аннотации и исходный searchable text; Keep/Burn/Remove и hidden view; reopening
независимым reader; неизвестные metadata, font restrictions, budgets/cancellation;
finite GUI со сменой документа/закрытием окна и неожиданным состоянием формы.

## Первичные источники API (проверены 03.10.2026)

- [PDFium annotation implementation](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/fpdfsdk/fpdf_annot.cpp).
- [PDFium page/XObject ownership](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_ppo.h).
- [SkiaSharp PDF document](https://github.com/mono/SkiaSharp/blob/main/binding/SkiaSharp/SKDocument.cs)
  и [font tables](https://github.com/mono/SkiaSharp/blob/main/binding/SkiaSharp/SKTypeface.cs).
- [OpenType OS/2 fsType](https://learn.microsoft.com/en-us/typography/opentype/spec/os2#fstype).

Сборка сверяет API с установленными PDFiumCore 155.0.8044 / SkiaSharp 4.153.1;
upstream main используется для понимания, не заменяет проверку закреплённых binaries.

## Реализация 04.10.2026 — ещё не полная приёмка

`IPdfAnnotationAppearance` / `SkiaPdfAnnotationAppearance` создают локальный PDF
через общий TIFF text layout, с явным font-embedding gate. `PdfAnnotationAuthoring`
подключён к worker preview и native output: новые notes/text/frame/marker,
изменение собственного version-1 metadata profile, исходные ordinals, отсутствие
перегенерации полностью неизменённого собственного mark. `PdfEditableAnnotation`
читает bounded strict JSON/Unicode и проверяет фактические Rect/subtype/flags/Form.
Неизвестный profile остаётся non-editable. Output после закрытия/открытия проверяет
порядок, style/index/Contents/T/Rect и наличие Form AP; это не pixel/font acceptance.
Remove не генерирует AP; Burn проходит прежний native flatten/rendition sentinel.
Содержимое не попадает в логи; существующий Application operation logger и
safe worker error codes продолжают охватывать вызов.

Дополнительно реализован контракт направления текста: source profile orientation
сохраняется при move/resize/style edit, включая страницы после page rotation.
Для нечётной разности поворотов меняются местами только локальные размеры AP,
затем affine placement восстанавливает направление. Expected descriptors берутся
из исходных facts/intents до removals и проверяются при closed reopen. Неизменённая
собственная заметка вне обрезанной области не регенерируется и не мешает добавлению
другой заметки. Проверка всех native combinations ещё впереди.

Общий bidi/tab layout добавлен по отдельному заданию: полный paragraph resolve,
explicit direction/script runs, grapheme-safe fitting, line reorder и tab stops.
Приёмка Unicode/font/native AP и производительности пока не выполнена.
Осталось: font capabilities acceptance; WPF editor wiring и save B13;
весь новый native/service/GUI corpus после logic/visual. Существующие исходные
сторонние FreeText/Stamp не объявлены полностью редактируемыми. Новый backend
ещё не проверен независимым reader и не является доказанной production parity.

Промежуточная проверка этой реализации: Release solution build без warnings/errors,
focused format/verify, 33 существующих ImagingTests/ProcessRendererTests/
ArchitectureTests PASS; plan consistency 42 scenarios / 21 areas. Новых B12 tests
и GUI пока нет по установленной последовательности этапа; эти результаты не
проверяют новый note authoring/font/AP roundtrip. После расширения направления
текста повторно прошли Release build (0 warnings/errors), focused format/verify,
33 существующих регрессии (25 s) и plan consistency. Новый corpus остаётся pending.
