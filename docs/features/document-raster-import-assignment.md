# B12 — локальные JPEG/PNG/BMP без преждевременной конверсии

Дополнение [редактора](document-editing-assignment.md) и
[детального плана](../migration-agent-plan.md#17-b12--редактирование-страниц-undo-и-аннотации).
Статус: logic, до visual и новых тестов этапа. Это не завершённое сохранение B13.

## Проверенные исходные пути

Baseline `cda8bc4`, DocumentImageEditor `8e6c454`:
`ImageModel.TryReadFile/TryReadTiffJpgPngGifBmp` пробуют WPF JPEG/GIF/PNG/BMP/TIFF
decoders, создают PageModel для каждого frame, сохраняют ImageFileFormatOrigin
отдельно от ImageFileFormatChosen. Исходные bytes остаются у ImageModel.
`ReadWriteDrawExtensions.FindDecoderForTiffAndPlainImageAndSetFormat/GetDecoderForTiffAndPlainImage`
выбирают decoder. `PageModel(BitmapFrame)` берёт PixelWidth/PixelHeight/DpiX/DpiY;
в этих путях явной обработки EXIF orientation нет. Поведение WIC на реальном
корпусе ещё не сравнено. Не переносить whole-file arrays, пробное BMP
перекодирование каждого frame, WPF dependency и неявный default DPI.

## Задание и порядок

1. Разделить private source format и предпочитаемый TIF/PDF output. Raster facts:
   raw width/height, orientation, независимые DPI. Normalized geometry учитывает
   orientation ровно один раз (DIV-101). Отсутствие DPI — null.
   Source/cleanup protocol допускает JPG/PNG/BMP, DB catalog — только TIF/PDF.
   Проверять согласованность magic/extension/bytes/format.
2. Worker делает immutable byte-for-byte copy/hash; metadata без pixel decode.
   Использовать уже подключённый Skia с seekable file stream, проверить реальный
   codec, размер и одиночный frame. Density читать из JFIF, EXIF IFD0, PNG pHYs/eXIf,
   BMP ppm ограниченным parser. EXIF density имеет приоритет над JFIF/pHYs;
   неполные пары не смешивать. Metadata inspection не обещает output fidelity.
3. Lazy preview только выбранной страницы в отдельном процессе. Исходный лимит
   32 млн пикселей, frame ≤4 млн; JPEG использует поддержанный native downsample.
   PNG/BMP могут требовать полного source raster — это ограниченная capability,
   не streaming-обещание. Job 512 MiB/deadline остаются последней границей.
   TIFF/PDF limits не сужаются. Transparency preview на белом, display sRGB
   не означает конверсию исходника. Crop/flip/rotation — normalized coordinates,
   без второго full-size raster.
4. Artifact provider держит original-format lease для import/undo; preview
   использует SourceFormat, не PreferredOutput. JPEG/PNG/BMP не содержат native
   Wang/PDF layers, но пустой список не означает удаление EXIF/XMP/ICC.
   Новые annotations и raster→TIF/PDF output имеют отдельную capability; до неё
   явный unsupported, без чтения JPEG как TIFF или выдачи preview за master.
   Конкретный контракт для нового draft preview до реализации: локальный raster
   не имеет original Wang/PDF ordinals; любой SourceOrdinal/removal отклонять,
   новые Frame/Marker/Text/Note рисовать через общий IAnnotationRasterizer.
   Координаты уже normalized по EXIF; повторно применять orientation к заметке
   нельзя. Общая AnnotationPageGeometry даёт crop/flips/rotation/viewport map.
   Density читать из guarded source и менять оси при EXIF 5–8. Unknown DPI
   остаётся null: shape preview работает, text/font capability без DPI не
   выдумывается. Stable signed IndexLabel order и group filter совпадают с Wang;
   hidden/offscreen не запускает text/image drawing. Проверить все bounds/ordinals
   до публикации результата; base frame и overlay живут только внутри worker.
   Такой preview не разрешает пропуск заметок при native output: неподключённый
   raster→TIF/PDF authoring по-прежнему обязан сохранить draft и сообщить отказ.
5. Следующая logic область: native conversion (depth/ICC/alpha/DPI), mixed source
   output, только выбранная TIF/PDF policy. GIF/multiframe требует отдельного
   frame/disposal audit; первый кадр не считать полным импортом. Архивная запись
   остаётся B13 с реальным save receipt.

## Logic slice: JPEG → PDF без повторного сжатия

`ReadWriteDrawExtensions.GetItstImageFromCommonPageModel` рисует в новый crop-sized
Bitmap и передаёт его iText как BMP. Новая техническая реализация для полного JPEG
встраивает исходный DCT stream через PDFium LoadJpegFileInline. Это замена механизма,
не разрешение изменения цвета/разрешения. До записи повторно проверить byte/hash,
single-frame facts/DPI, SOF0/SOF2 8-bit Gray/RGB; ICC, Adobe APP14, MPF,
явный EXIF non-sRGB/calibrated color пока explicit unsupported. Отсутствие color
declaration означает обычный device color, не доказанный профиль sRGB.
Максимум 16 MiB/JPEG, 64 MiB JPEG
bytes по включённым страницам с учётом повторов; native lifetime в прежнем job.

Допустить JPEG вместе с native PDF pages в существующем writer. Физический размер
в points только из известных XY DPI, затем declared orientation и user flip/rotate.
Crop не полного JPEG пока отклонять: embedding целого JPEG не должен сохранять
невидимые за crop пиксели вместо их удаления. Mono остаётся отдельной capability.
До подключения заметок к JPEG output установлен контракт: только новый ordinal-free
draft, Keep при известных одинаковых X/Y DPI. Bounds из normalized source pixels
переводятся в фактические native page points; line width — по физическому масштабу,
font PointSize не меняется. В AP не переносить JPEG EXIF transform повторно.
Отказ при non-square DPI исключает молчаливое изменение пропорций текста/линии,
пока не реализован anisotropic appearance. Burn и mirror с retained JPEG notes
пока unsupported, исходник/draft сохраняются. Remove по явному выбору не генерирует
AP. OriginalPassthrough допустим только для реального PDF.
Порядок новых AP совпадает с stable numeric IndexLabel order растрового preview;
оригинальные PDF страницы сохраняют свой собственный порядок исходных annotations.
После закрытия файла PDFium reopen проверяет page geometry/annotation count и
для JPEG — ровно page image object, raw dimensions и SHA256 его encoded data против
исходника. Это сильнее простого reopen, но не заменяет independent visual/ICC
acceptance. Application и Infrastructure сверяют output geometry в points,
не сравнивают число source pixels с числом PDF points. Admission проходит все
progressive scans, включая metadata между ними; не только заголовок до первого SOS.

API: [PDFium image editing](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_edit.h).
Предварительно неизвестные DPI не заменять default; готового server save здесь нет.

## Приёмка после всей logic/visual B12

Текущее исполнение: source-format contracts, header/density inspection, immutable
lease import, Skia preview с orientation/crop/flip/rotation и strict IPC projection
подключены. JPEG/PNG/BMP дают пустой native Wang/PDF layer set после повторной
проверки файла; EXIF/XMP/ICC не удаляются. PDF/JPEG native composition с exact-stream
reopen и общей output geometry подключена. Новый draft preview Frame/Marker/Text/Note
для локальных raster подключён через общий compositor; выбранные новые заметки JPEG
переносятся в PDF по описанному isotropic DPI/Keep контракту и проверяются при reopen.
PDF writer не запускает flatten на странице без annotations. Mono conversion,
прочие raster→TIF/PDF и GIF остаются explicit unsupported. Сборка прошла, новый корпус/
native output/GUI ещё не проверены; B12 остаётся InProgress.

После подключения raster note preview/JPEG note output (04.10.2026): Release build
без warnings/errors, focused format/verify, 33 существующих ImagingTests/
ProcessRendererTests/ArchitectureTests PASS (25 s), plan consistency 42/21.
Это существующие регрессии, не новый native note-conversion corpus и не GUI acceptance.

Проверено 03.10.2026 после подключения: focused format/verify, Release build
без warnings/errors, 33 существующих ImagingTests/ProcessRendererTests/ArchitectureTests
PASS; реестр 42 scenarios/21 areas согласован. Эти регрессии не покрывают новый
JPEG output, EXIF color gate и raster corpus; новые тесты по правилу этапа отложены
до завершения всей logic/visual.

JPEG baseline/progressive/EXIF 1–8/JFIF vs EXIF; PNG palette/alpha/pHYs/16-bit/
profile/APNG; BMP top-down/bottom-up/palette/bitfields/ppm. Bad offsets/lengths,
truncation, enormous dimensions, unsupported frames, cancellation/worker kill,
private cleanup. Exact original SHA256, XY DPI, crop/flip/rotation corners,
bounded memory, output refusal без потери graph/undo. Later conversion проверить
independent reader. GUI: вставить файл, lazy preview, undo/redo, cancel/close,
finite supervisor. Сборка/старые регрессии не заменяют новые acceptance tests.

Backend reference: [SKCodec](https://learn.microsoft.com/en-us/dotnet/api/skiasharp.skcodec)
(EncodedOrigin, GetScaledDimensions, GetPixels); overloads сверять с установленной
версией. Новая dependency не вводится.
