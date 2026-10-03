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
5. Следующая logic область: native conversion (depth/ICC/alpha/DPI), mixed source
   output, только выбранная TIF/PDF policy. GIF/multiframe требует отдельного
   frame/disposal audit; первый кадр не считать полным импортом. Архивная запись
   остаётся B13 с реальным save receipt.

## Приёмка после всей logic/visual B12

Текущее исполнение: source-format contracts, header/density inspection, immutable
lease import, Skia preview с orientation/crop/flip/rotation и strict IPC projection
подключены. JPEG/PNG/BMP дают пустой native Wang/PDF layer set после повторной
проверки файла; EXIF/XMP/ICC не удаляются. Новые annotations, mono conversion,
raster→TIF/PDF и GIF остаются explicit unsupported. Сборка прошла, новый корпус/
native output/GUI ещё не проверены; B12 остаётся InProgress.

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
