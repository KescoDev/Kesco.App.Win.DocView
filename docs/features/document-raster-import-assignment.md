# B12 — локальные JPEG/PNG/BMP без преждевременной конверсии

Дополнение [редактора](document-editing-assignment.md) и
[детального плана](../migration-agent-plan.md#17-b12--редактирование-страниц-undo-и-аннотации).
Статус: logic, до visual и новых тестов этапа. Это не завершённое сохранение B13.

## Контракт BMP/PNG → PDF (04.10.2026, до реализации)

Legacy `Kesco.Lib.Win.DocumentImageEditor/Tools/ReadWriteDrawExtensions.cs`:
`GetImageModelPdfBytes` 1559–1639 направляет common raster в
`AddRasterizedPageModelToPdf`, через `GetItstImageFromCommonPageModel` создаёт
crop-sized bitmap. Новая реализация использует исходные samples, не viewport,
и уже подключённый PDFium. Это продолжение B12 preparation, не B13 DB save.

1. Допустить canonical BMP24 и opaque PNG8 из существующих TIFF admission gates,
   отдельно и вместе с native PDF/exact JPEG. Sealed source byte/hash, raw geometry,
   density и single-frame facts повторно проверять. Физические размеры PDF только
   из известных независимых XY DPI (DIV-104); отсутствующее DPI не угадывать.
2. Integral crop физически извлекает только выбранные пиксели до PDF embedding.
   User flip/rotation затем применяет общий PDF transform, один раз. Color/Preserve
   оставляет samples; Gray/BW использует общий DIV-091 до embedding. PDF хранит
   такие результаты как RGB8 (Gray/BW — равные компоненты), без lossy encoder.
   Native PDF Gray/BW имеет [отдельное задание](document-pdf-monochrome-assignment.md)
   и shared worker logic; JPEG crop/mono описан ниже. Их native corpus ещё не принят.
3. Существующие source adapters дают normalized BGR rows. Один writer-scoped
   decode scratch ≤128 MB используется последовательно; BMP читает строки файла.
   Одна временная PDFium BGR bitmap заполняется строками ≤600 KB. SetBitmap копирует
   RGB samples в PDF image; bitmap уничтожается до следующей страницы. Нет нового
   managed full raster, preview-to-master, intermediate TIFF/PNG или кэша.
4. Для новой generated page установить ≤12 млн crop pixels, для всего request
   ≤24 млн included generated pixels (повторы учитываются), PNG input bytes ≤256 MiB.
   Exact JPEG сохраняет прежний суммарный лимит 64 MiB. Native page/image resources
   держит output document; parent 512 MiB/deadline остаётся последней границей,
   не обещанием measured peak. Source guards живы до receipt; temp page закрывается
   после import, scratch очищается при завершении writer.
5. Ordinal-free новые заметки Keep переносить общей raster→PDF point projection
   при одинаковых XY DPI; physical font size неизменен, stroke width
   масштабируется, stable numeric IndexLabel order сохраняется. Keep при crop
   описан ниже, Burn — отдельным контрактом ниже. Non-square DPI и retained mirror
   с Keep пока отклонять до публикации. Explicit
   Remove оставляет только base image. Source Wang/PDF ordinals недопустимы.
6. После закрытия результата проверить counts/points/rotation/new note metadata/AP.
   Для каждой generated page требуется ровно один image object с crop dimensions
   и SHA256 decoded RGB bytes, вычисленным из admitted source rows. Reopen buffer
   ≤36 MB, pinned только на native read; очистить в finally. Это запись sample proof,
   а не independent proof crop/flip/physical rendering; acceptance ниже обязательна.
7. Все unsupported/error/cancel сохраняют source graph, draft, undo и dirty state;
   зарегистрированный partial output убирает parent/provider. SQL/DDL/DB stamps,
   production publication, native TIFF→PDF и JPEG re-encoding здесь не добавляются.

Backend contracts: [FPDF bitmap ownership/formats](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdfview.h),
[image API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_edit.h),
[SetImage sample copy](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/core/fpdfapi/page/cpdf_image.cpp).
Source inspection informs the design; pinned PDFiumCore/native compatibility
requires actual corpus verification during the B12 test phase.

## Контракт cropped/mono JPEG → PDF (04.10.2026, до реализации)

После BMP/PNG sample embedding использовать тот же backend для JPEG только если
явный crop удаляет пиксели или явно выбран Gray/BW. Full color JPEG сохраняет
exact-DCT fast path; неподдержанный профиль не разрешает decoded fallback.
Это не новое правило mono: preview/TIFF/PDF следуют DIV-091 и source gates.

1. Full-source Color/Preserve проверяется прежним PdfJpegSource и сохраняет SHA
   encoded bytes; user flip/quarter turn не требуют JPEG re-encoding. Cropped/mono
   intent проверяется PdfRasterSource и считается в 12M/page, 24M/request pixels.
   Все включённые JPEG, включая decoded/repeated, остаются в 64 MiB encoded budget.
2. Sealed source guard/hash/color/density используется тем же Source owner.
   Native decoded adapter lazily borrows этот guard и общий writer scratch;
   normalized EXIF 1–8 → crop rows → optional shared mono → lossless native PDF RGB.
   Crop удаляет исходные невидимые pixels. Decoded adapter не создаётся для exact-only request.
3. Cache only native exact-DCT source container уже имеет writer lifetime; этот
   контейнер не display/full-page cache. Decoded rows живут только текущую page,
   ReleasePixels в finally, одно scratch очищается при teardown. Generated temp
   document закрывается после import; borrowed raster adapter не закрывает guard.
4. Isotropic ordinal-free notes Keep допускаются поверх mono base,
   цвет/physical font/stroke сохраняются отдельно от base conversion. Crop с notes
   описан ниже, Burn — отдельным контрактом ниже. Non-square notes и retained mirror
   с Keep остаются explicit unsupported. Explicit
   Remove не создаёт AP. Native PDF mono здесь не добавляется.
5. Reopen различает pixel proof generated JPEG и encoded proof exact JPEG,
   также при разных intents одного source и при их повторном включении. Ошибка,
   cancellation/worker kill не сбрасывают draft/dirty и не изменяют источник.

Приёмка B12 после всей logic/visual: mixed exact/decoded intents одного JPEG,
EXIF1–8/corner pixels/DPI/crop/mono/new notes, limits, kill/cleanup, independent
reader. Сборка и существующие регрессии не доказывают новую native fidelity.

## Контракт raster notes Keep при crop → PDF (04.10.2026, до реализации)

Продолжение общего PDF source-row backend; поведение Keep уже задано DIV-084,
редактируемое представление собственных PDF notes — DIV-102. Legacy
`CheckAndRotateTiffAnnotation/WriteTiffAnnotations` теряет отметки вне crop;
это не переносится по ранее принятому решению, новый DIV не создаётся.

1. Generated single-page PDF получает full-source physical point geometry. В него
   включается лишь crop-sized image с matrix, размещающей ROI в source point space.
   Оригинальные base pixels вне ROI не включаются. Metadata geometry не требует
   полноразмерной bitmap: decoder/scratch и pixel budgets остаются прежними.
2. Общая point projection notes работает в full-source geometry: physical font/
   stroke, index order, полный текст/стиль сохраняются. Затем общий PDF crop/rotate
   устанавливает MediaBox/CropBox, как у native PDF. Заметка частично/полностью
   вне crop сохраняется как annotation и визуально ограничивается page box;
   изменение visible area не разрешает молчаливо удалить Keep metadata/AP.
3. ConvertIntent переводит обе границы crop независимо через actual float native
   page extents, а не задаёт full crop после embedding. Closed reopen проверяет
   final dimensions/rotation/AP descriptors и crop image decoded proof. Не считать
   сохранённые invisible note contents ошибкой source pixel crop: это явный Keep.
4. Equal XY DPI/new ordinal-free notes и прежние budgets обязательны. Retained
   mirror с Keep и non-square notes остаются unsupported, Burn описан ниже. Source graph/dirty/undo не
   меняются. Native acceptance partial/outside crop notes/text/stroke/pixels и
   crop float precision следует полной B12 logic/visual, вместе с finite GUI.

## Контракт raster notes Burn → PDF (04.10.2026, до реализации)

Применить уже реализованный native AP flatten/sentinel DIV-097 после ordinal-free
PDF authoring DIV-102, до общего crop/mirror/rotate. Не рисовать весь source PDF
заново ради Burn и не перекодировать full-color JPEG. DB stamps не включаются.

1. BMP/PNG и cropped/mono JPEG используют прежний generated image backend;
   exact full-color JPEG сохраняет DCT. Notes при известных equal XY DPI допускают
   Keep/Burn; retained mirror запрещён только для Keep. При Burn сначала создать
   full-source-space vector AP, затем native flatten. Общий mirror работает уже
   со страницей без annotations, включая впечатанные notes.
2. Прежний PdfAnnotationBurn ограничивает AP bytes/objects/flags/resources,
   проверяет 1024×1024 normal-display rendition до/после, reload и ноль annotations.
   Этот sentinel не отменяет независимую full-resolution приёмку и не расширяет
   source profile/colour/physical-font capabilities.
3. Reopen image verification отличает Keep/Remove (ровно один top-level image)
   от Burn (один image и максимум один top-level Form, создаваемый flatten).
   Другие objects или второй base image отклоняются. Base image сохраняет pixel
   dimensions и точный decoded RGB SHA либо исходный JPEG DCT SHA. Annotation
   count обязан быть нулём. Form pixels/AP проверяет sentinel, не base image hash.
4. Crop остаётся physical ROI для source image; отдельные note contents при явном
   Burn становятся native page content. Viewer filter не удаляет слои. Partial
   output/private containers принадлежат parent; unsupported AP, deadline/cancel
   или несовпадение sentinel оставляют draft/undo/dirty/источник.

Приёмка после complete B12 logic/visual: Keep/Burn/Remove разных типов/цветов/текста,
mono base + colored notes, exact JPEG SHA, cropped/hidden notes, all D4, Form shape,
zero annotations, independent reader/pixels и finite GUI.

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
Начальный exact-stream контракт отклоняет crop/mono: целый JPEG не должен сохранять
невидимые за crop пиксели вместо их удаления. Для этих intents теперь подключён
отдельный source-sample контракт выше; профили не обходятся через decoded fallback.
До подключения заметок к JPEG output установлен контракт: только новый ordinal-free
draft, Keep при известных одинаковых X/Y DPI. Bounds из normalized source pixels
переводятся в фактические native page points; line width — по физическому масштабу,
font PointSize не меняется. В AP не переносить JPEG EXIF transform повторно.
Отказ при non-square DPI исключает молчаливое изменение пропорций текста/линии,
пока не реализован anisotropic appearance. Mirror с retained JPEG notes Keep
пока unsupported, исходник/draft сохраняются. Burn использует контракт выше и
native appearance sentinel; после flatten mirror допустим. Remove по явному выбору не генерирует
AP. OriginalPassthrough допустим только для реального PDF.
Порядок новых AP совпадает с stable numeric IndexLabel order растрового preview;
оригинальные PDF страницы сохраняют свой собственный порядок исходных annotations.
После закрытия файла PDFium reopen проверяет page geometry/annotation count и
для JPEG — один base image object (при Burn дополнительно допускается flatten Form),
raw dimensions и SHA256 encoded data против исходника. Это сильнее простого reopen, но не заменяет independent visual/ICC
acceptance. Application и Infrastructure сверяют output geometry в points,
не сравнивают число source pixels с числом PDF points. Admission проходит все
progressive scans, включая metadata между ними; не только заголовок до первого SOS.

API: [PDFium image editing](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_edit.h).
Предварительно неизвестные DPI не заменять default; готового server save здесь нет.

## Приёмка после всей logic/visual B12

### Контракт opaque PNG8 → TIF/mono до реализации (04.10.2026)

Следующий native source использует существующий Skia backend и общий TIFF/mono
row pipeline, а не PNG stamp's smaller/alpha-specific policy. Не вводить второй
pixel codec и не превращать белый display thumbnail в master.

- Source ≤64 MiB, included PNG bytes≤256 MiB с учётом повторов; максимум32M
  decoded pixels и **один** общий native scratch≤128 MB для JPEG/PNG.
- Strict native admission: magic/true codec/facts, full source hash для output,
  каждый chunk CRC потоково одним≤128 KiB buffer, checked length/order/duplicates,
  contiguous IDAT, IEND/exact EOF, ≤4096 chunks и≤1 MiB non-IDAT metadata.
- Только static 8-bit Gray/RGB (color types0/2), opaque без tRNS; interlace0/1
  декодируется native library. Indexed/alpha/16-bit/APNG/EXIF/ICC/HDR/significant
  bits и unknown chunks пока explicit unsupported. Не обрезать их молча.
- sRGB и только canonical gAMA=45455/cHRM принимаются так же, как существующий
  stamp admission. pHYs остаётся actual known/unknown XY density, не обязательным
  guessed DPI. Допустимые text/time chunks инертны, их содержимое не логируется;
  original source bytes остаются неизменными. Конверсия не сохраняет произвольную
  textual PNG metadata в TIF (legacy common-image conversion также переписывает bitmap).
  Подтверждён source: `WriteRGBRasterAsTiffDirectory`, 1850–1890, пишет размер,
  DPI, явные notes/description и samples; `PageModel(BitmapFrame)`, 304–315,
  захватывает только pixel/DPI/origin facts, без PNG textual metadata.
  Unequal unitless pHYs aspect пока отклоняется: current native facts не могут
  представить этот ratio без догадки о physical DPI.
- Обобщить DecodedRasterNativeSource в DecodedRasterNativeSource с explicit format;
  shared decoder borrowing, normalized rows, mono conversion и Keep/Burn/reopen
  не меняют своих contracts. BMP остаётся прямым file/window reader. PNG native
  codec получает null destination color space, opaque BGRA8, no resampling.
- Pure/mixed TIF/BMP/JPEG/PNG output; PNG → PDF не включать как побочный эффект.
  Preview mono заимствует existing PageDecoder guard, повторяет тот же color gate,
  scratch и исходные данные очищаются по прежним ownership правилам.

Приёмка после полной logic/visual: static RGB/Gray/noninterlaced/Adam7, exact CRC
и source pixels, unknown/paired DPI, rejected formats/color/alpha/animation/chunks,
crop/mono/notes/pure/mixed native reopen, limits/cleanup/cancel/job memory/time.
Primary format reference:
[PNG3 recommendation](https://www.w3.org/TR/2025/REC-png-3-20250624/).

Opaque PNG8 native/mono wiring implemented, with a managed streaming CRC/parser
before codec construction and shared JPEG/PNG scratch. Source admission and pure/
mixed TIFF guards are connected; Keep/Burn/source facts/reopen contracts retained.
Focused format/verify, Release build (0 warnings/errors), 33 existing imaging/
process/architecture regressions PASS (25 s). New container/native/pixel/memory/
GUI acceptance remains pending after complete B12 logic/visual.

### Контракт JPEG Gray/BW до реализации (04.10.2026)

Общий NativePixelColorConversion/DIV-091 применяется к native decoded RGB
**до** viewport interpolation. Не уменьшать JPEG в codec для этого режима:
иначе BW threshold зависит от размера preview и отличается от сохранённого TIF.
Оригинальный цветной preview сохраняет прежний downsample path.

1. Обобщить RasterMonochromePreview в RasterMonochromePreview с internal borrowed
   row-source contract. Источник возвращает BGR rows в EXIF-normalized coordinates,
   но Encoded facts остаются raw, чтобы annotation compositor правильно менял
   XY density для EXIF5–8. User crop/flips/rotation применяются общим preview один раз.
2. BMP сохраняет two-row/no full source path. JPEG preview source заимствует
   PageDecoder's existing guarded FileStream, не пересчитывает full hash на viewport,
   повторяет codec/density/color admission и владеет одним lazy ≤128 MB scratch
   только на время этого render. Guard не закрывать при Dispose borrowed reader;
   scratch очистить, source borrow снять. Нет prefetch/cache/нового изображения UI.
3. Shared row reader используется JPEG tile output также; crop-row limit≤600 KiB.
   Native Gray8/BW1, Keep отделён от base color; Burn сохраняет цвета notes в RGB8.
   Unknown DPI остаётся unknown, physical text/font gate не ослабляется.
4. JPEG native conversion и mono preview используют одни codec/device sample
   и color gates; no ICC/Adobe/MPO stripping. PDF Gray/BW не включать автоматически:
   его complete content/appearance contract отдельный. PNG пока не объявлять
   поддержанным mono/import output по существованию этого row adapter.

После всей logic/visual: точные luma/threshold edges и выборка до interpolation,
EXIF1–8/crop/flips/quarter turns, preview vs decoded native samples, colored layers,
max32M pixels/16MiB encoded, cancellation/deadline/memory and source guard lifetime.

JPEG Gray/BW logic wired through the same normalized row source for preview and
native TIF; no codec downsample precedes threshold. Borrowed guard stays open,
preview-owned scratch clears on Dispose, writer reuses one scratch between pages.
New notes retain their independent colors/physical-density mapping. Focused
format/verify, Release build (0 warnings/errors), 33 existing imaging/process/
architecture regressions PASS (25 s). New native/fidelity/performance/GUI corpus
remains pending after complete B12 logic/visual.

### Контракт JPEG → TIF до реализации (04.10.2026)

Legacy `WritePageModelToTiffDirectory/GetImageModelTiffBytes` декодирует common
raster и переписывает bitmap в TIFF. Новая техническая замена использует тот же
portable Skia decoder, отдельный worker и общий tile writer; display thumbnail
никогда не является source master. Отдельного изменения бизнес-правил здесь нет;
DIV-094/101 продолжают фиксировать backend/orientation отличия.

1. Обобщить pure-BMP tile writer в RasterTiffDocumentOutputWriter и использовать
   общий внутренний raster-source contract также в mixed classic TIFF writer.
   Канонический BMP сохраняет прямые row/window reads без полного page bitmap.
2. JPEG guard проверяет полный SHA256/size, true codec/single frame, captured raw
   width/height/EXIF orientation и actual density до output creation. Общий
   NativeJpegColorAdmission извлекается из действующего PDF helper без изменения
   его parser/gates: 8-bit baseline/progressive Gray/RGB, no ICC/Adobe/MPO,
   unknown/calibrated color не удаляется молча. JPEG source ≤16 MiB, included
   compressed bytes ≤64 MiB с учётом повторов. Эти лимиты не сужают TIFF/BMP.
3. Новый worker-only INativeRasterPixelDecoder принимает borrowed sealed stream,
   проверяет encoding/facts/opaque capability и заполняет borrowed BGRA8
   scratch без resampling, profile conversion, premultiplication или EXIF transform.
   Skia streams/codecs завершаются до возврата; parent job/deadline ограничивает
   native calls, включая возможный bounded encoded snapshot stream fork.
4. Единственный writer-owned scratch создаётся лениво на первой tile JPEG
   (≤32 млн pixels/128 MB) и переиспользуется для следующих страниц. Source
   освобождает borrow в finally после страницы; writer очищает scratch при teardown.
   Нет одновременных buffers всех источников, bitmap cache, tempfile или второго
   полного source raster. Guard живёт до closed output verification.
5. ReadWindow нормализует EXIF 1–8 ровно один раз; общий crop/flips/rotation writer
   читает ≤256×256 BGR window, пишет RGB8 с lossless Deflate. Gray source levels
   сохраняются в равных RGB channels; исходный JPEG stream не меняется. Native
   TIFF DPI уже normalized, смена осей после user rotation остаётся общей.
   Оба unknown DPI допустимы для base TIFF; отдельная text capability не угадывает
   density. Неполная XY density pair пока explicit unsupported.
6. Первый slice JPEG реализовал Preserve/Color; Gray/BW затем подключены по
   отдельному общему native/preview contract выше. Keep/Burn новых ordinal-free notes
   идут через тот же Wang/Skia preflight и tile compositor; actual profile/font/
   timestamp/geometry требования сохраняются. Исходных Wang/PDF ordinals у JPEG нет.
   После source Confirm отдельно спроецировать helper intent на уже normalized
   orientation=1 raster grid, чтобы EXIF не применялся к новым notes повторно;
   original native source facts и их byte/hash verification не менять.
7. Pure BMP/JPEG и mixed TIFF/BMP/JPEG идут напрямую в один выбранный TIF output.
   Independent closed reopen проверяет native geometry/layout, tile digests и
   note tags; receipt остаётся private preparation, не server save B13.

Приёмка после всей logic/visual: baseline/progressive Gray/RGB, EXIF1–8, crop/
flip/rotate and density, mixed order/repeated sources, source hash, decoded sample
evidence, Keep/Burn/reopen, exact profile rejection, incomplete decode/cleanup,
cancellation/job kill and max-source memory/time. WIC/independent decoder pixel
comparison needed; сборка не доказывает JPEG→TIFF fidelity.

Logic wiring implemented: shared tile writer/source/decoder contract, one lazy
scratch, common color admission extracted unchanged, normalized layer helper
intent and native pure/mixed writer. Focused format/verify, Release build without
warnings/errors, 33 existing imaging/process/architecture regressions PASS (25 s).
No new JPEG/native/GUI corpus is claimed before complete B12 logic/visual.

### Контракт mixed classic TIFF/BMP до реализации (04.10.2026)

Разрешить вставленные canonical BMP24 вместе с classic TIFF в один выбранный TIF
output. Использовать existing RawOutput: выбранные исходные TIFF chunks/tags
сохраняются/преобразуются прежним путём, BMP samples записываются через тот же
tile generation core, что pure-BMP writer, непосредственно в зарегистрированный
итоговый файл. Нет промежуточных файлов, whole-page raster или повторного открытия
нового файла как исходника. Admission всех выбранных source hash/facts/слоёв
предшествует созданию output. Owned BMP/TIFF guards остаются открыты до receipt.

Порядок/page numbers — текущий graph. Byte order определяется первым включённым
TIFF; прочие TIFF должны иметь тот же порядок (прежнее ограничение raw writer).
BMP RGB8/Gray8/BW1 samples/Deflate endian-neutral. Собственные directory values/DPI
записывать в выбранном порядке; density — exact binary32, представимый RATIONAL,
без скрытого default/rounding вне существующей TIFF границы. Wang envelope имеет
свой codec и не меняет byte order из-за контейнера.

Для BMP Keep/Burn/Remove и layout — прежний контракт. Closed reopen дополнительно
сверяет BMP tile count/layout, digest decoded samples и tag presence/length/hash;
существующие TIFF остаются под их native metadata/geometry/tag проверкой. TIFF
passthrough разрешён лишь whole unchanged real TIFF, никогда mixed или BMP.
Неподдержанный BMP profile, source format/hash, heterogeneous TIFF endian или native
annotation capability сохраняет draft и даёт отказ до publication. PDF/TIF merge,
JPEG/PNG→TIF и broader format conversion остаются отдельными возможностями.
Приёмка после всей logic/visual: оба порядка BMP/TIFF, reorder/repeats/selected subset,
all D4/crop, known/missing/asymmetric DPI, Keep/Burn/Remove, TIFF tags/raw chunks,
II/MM output, mixed-endian rejection, output limits/kill/cleanup, independent reader.

### Контракт canonical BMP Gray/BW до реализации (04.10.2026)

Расширить только проверенный BMP24 путь, сохраняя пределы geometry/profile/bytes.
Использовать DIV-091: integer luma floor((30R+59G+11B)/100), BW white при >=128.
Native output без Burn: Gray8 или packed BW1, MINISBLACK/UINT/CONTIG, MSB-first
bits и zero padding, lossless Deflate. Keep Wang остаётся независимым цветным слоем.
Для явного Burn сначала преобразовать базовые samples в Gray/BW, затем нарисовать
слои; итог RGB8 сохраняет выбранные цвета заметок (тот же порядок, что TIFF Burn).
Не преобразовывать цвета заметок вместе с основой и не подменять sample layout
одними dimensions receipt. Closed reopen проверяет actual bits/channels/photo
и digest decoded tiles в фактически записанном представлении.

Preview только canonical BMP mono: тот же bounded header/window reader под borrowed
guard, максимум две полные BGR строки source crop (≤1.2 MB), precomputed viewport X
taps и bounded BGRA frame. Читать source rows в порядке y, преобразовывать sample
до bilinear interpolation, затем применять crop flips/user quarter-turns и общий
annotation compositor. Никакого full-source bitmap или персэмплового file seek.
Другие BMP profiles пока explicit unsupported; JPEG/opaque PNG8 mono подключены по отдельным контрактам выше. В source reader
явно различать owned output guard и borrowed preview guard; dispose borrowed
wrapper не закрывает handle владельца PageDecoder. Crop/rotation/DPI сохраняют
прежний контракт, дополнительные backend/UI dependencies не нужны.
Приёмка после полной logic/visual: RGB threshold vectors, bit order/tile-edge
padding, top-/bottom-up, D4/crop, retained colour marks, Burn policy, unknown DPI,
output caps/cancellation, preview↔output/independent-reader proof.

### Следующий контракт: заметки BMP → TIF (04.10.2026)

Для canonical BMP новые Frame/Marker/Text/Note не имеют исходных ordinal. Keep
создаёт Wang tag32932 через общий `WangNativeOutput` из пустого envelope: captured
codepage/first-save time обязательны для представимых новых записей, replacement
fallback для текста запрещён. Crop/flip/rotation применяет общий Wang transform;
сохраняются его ограничения на orientation/асимметричный DPI и поворот текста.
Регистрация custom tag — только на конкретном LibTiff writer, без global extender.
В памяти держать tag лишь текущей страницы; для closed reopen хранить length/SHA256,
проверять raw payload через `WangTiffTagReader`, а не успешность одного SetField.

Явный Burn использует общий compositor TIFF с пустым исходным набором Wang,
включает все новые слои вне зависимости от фильтра окна. Предварительно проверить
capabilities/font на ограниченной поверхности до создания output. Затем составлять
только текущий tile RGB↔opaque BGRA, в исходных координатах с offset данного tile;
не рисовать cropped padding и не создавать full-page bitmap. Реальное source DPI
не заменять default. Burn/Remove не оставляют tag32932, Keep не меняет базовые samples.
После записи проверяются и pixel digest, и присутствие/отсутствие/bytes tag.
Неизвестные ordinal, частичная metadata, неподдержанный текст/geometry сохраняют
draft и приводят к отказу; автоматического Keep→Burn нет. Этот путь не является
архивной записью B13. Приёмка после logic/visual: политика каждого типа, Unicode/
непредставимый codepage, all D4, crossing tile/crop, неизвестный DPI, cleanup,
independent reader и сравнение Keep/Burn с preview.

### Контракт BMP → TIF до реализации (04.10.2026)

Первый native путь — canonical BMP BITMAPINFOHEADER40, BI_RGB 24-bit, offset54,
без palette/ICC/alpha/extra tail, один frame. Разрешены top-down/bottom-up storage,
исходные размеры <=32 Mp, crop/flips/quarter-turns, Preserve/Color. Неподдержанные
header/precision/colour/annotation capabilities отклонять до создания output.
Чисто BMP включённые страницы могут образовать многостраничный TIFF; mixed TIF/BMP
остаётся отдельным расширением. Keep/Burn новых заметок здесь пока требует writer;
явный Remove может исключить заметки, но автоматического Keep→Burn нет.

Использовать уже существующий NativeOutputPlan/owned registered output target,
отдельный worker-only writer без промежуточных неучтённых файлов. Для каждого
выходного tile256 найти обратное source window, прочитать только contiguous
отрезки его строк, поменять BGR→RGB и разместить samples через общий integer
crop/flip/rotation map. Максимум два RGB tile buffers по192 KiB, без полного
страничного bitmap, UI кода или preview master. Lossless Deflate, RGB8 contig,
orientation1; набор всех tile offsets определяется TIFF library. Managed stream
adapter ограничивает bytes/seek/cancellation и не владеет caller FileStream.
Каждый исходник защищён read guard с повторной size/SHA256/native-facts проверкой.
После закрытия output: reopen, точные geometry/layout/DPI/tile count и SHA256
decoded tiles против подготовленных samples. Затем file SHA256/receipt; ошибка
оставляет cleanup у provider и не меняет source graph/dirty/save checkpoint.

Точность DPI: legacy `ReadWriteDrawExtensions.SetResolutionInInchTiffTags`
(1686–1690) принимает **float**; LibTiff `TiffDirectory.td_xresolution/yresolution`
также float. При BMP conversion писать фактическое single-precision значение.
Receipt comparison допускает только exact исходный DPI **или** exact
`(double)(float)expected`, исключительно для TIFF; не произвольный epsilon,
не guessed density, не null→96. Исходный graph и bytes сохраняют исходную плотность.
Обе неизвестные оси остаются absent. Только одна неизвестная ось пока отклоняется:
LibTiff использует общий FieldBit.Resolution для X/Y и через SetField записал бы
вторую ось как 0; подменять её значением первой или default нельзя. Для такого
случая требуется расширение native tag writer, а не ослабление проверки receipt.
TIFF→TIFF raw/native writer продолжает проверять собственные native facts точно;
pixels/dimensions не масштабируются ради этой границы представления. Provider и
Application используют единый контракт сравнения, PDF остаётся с прежней point
tolerance и DPI72. Это воспроизведение native precision legacy, не новая бизнес-логика.

Источники: [LibTiff directory fields](https://github.com/BitMiracle/libtiff.net/blob/master/LibTiff/Internal/TiffDirectory.cs),
[managed TiffStream ownership](https://github.com/BitMiracle/libtiff.net/blob/master/LibTiff/TiffStream.cs).
Приёмка: non-square/missing/rounding-boundary DPI, bottom-up, tile edges, all D4,
source hash, corrupted/truncated header/rows, output budget/cancellation, decoded
pixel proof; новые tests/GUI следуют завершению всей B12 logic/visual.

Текущее исполнение: source-format contracts, header/density inspection, immutable
lease import, Skia preview с orientation/crop/flip/rotation и strict IPC projection
подключены. JPEG/PNG/BMP дают пустой native Wang/PDF layer set после повторной
проверки файла; EXIF/XMP/ICC не удаляются. PDF/JPEG native composition с exact-stream
reopen и общей output geometry подключена. Новый draft preview Frame/Marker/Text/Note
для локальных raster подключён через общий compositor; выбранные новые заметки JPEG
переносятся в PDF по описанному isotropic DPI/Keep контракту и проверяются при reopen.
PDF writer не запускает flatten на странице без annotations. Canonical BMP24 → TIF
подключён через `RasterTiffDocumentOutputWriter`: source guards/hash, две tile-sized
RGB/BGR области, общая integer geometry, ограниченный managed stream, decoded-tile
digest при closed reopen и единая проверка container precision в Application/provider.
Keep/Burn новых BMP-заметок подключены через общие Wang writer/transform/tile
compositor; reopen сверяет raw tag digest для Keep и отсутствие tag для Burn/Remove.
Codepage явно передаётся provider из startup `DocumentAnnotations.SourceCodePage`
или `DOCVIEW_ANNOTATION_SOURCE_CODE_PAGE`; отсутствие настройки оставляет профиль
unknown, угадывания по локали ОС нет. Config/IPC acceptance ещё не выполнена.
Canonical BMP mono preview/output подключены: общий integer luma/threshold до
viewport interpolation, Gray8/BW1 либо RGB8 после явного Burn цветных слоёв,
actual layout/digest reopen.
Mixed classic TIFF/BMP output подключён через direct raw writer/common BMP tile core;
byte order выбирает первая TIFF page, existing TIFF metadata сохраняется прежним
путём, inserted BMP page имеет отдельные decoded tile/tag доказательства reopen.
Это native preparation; independent-reader/новые tests/GUI ещё не приняты.
Canonical BMP/opaque PNG8 → PDF теперь подключены: physical integral crop,
shared Gray/BW, native BGR row embedding и decoded RGB proof после закрытия файла.
Isotropic новые notes Keep используют общую raster point projection, включая crop:
full source point space/AP сохраняется, только ROI image pixels входят в PDF,
последующий crop задаёт page boxes без удаления hidden notes (DIV-084).
Raster notes Burn подключён к существующему native AP flatten/normal-display
sentinel (DIV-097) до crop/mirror/rotate; base pixel/DCT evidence сохраняется.
Reopen допускает один image и максимум один flatten Form, проверяет zero annotations;
native/independent-reader Burn acceptance ещё не выполнялась.
Native PDF/JPEG/BMP/PNG composition сохраняет guards и одноразовое владение
generated native page; XY DPI явно независимы (DIV-104). Per-page/request pixels
ограничены указанным контрактом. Source scratch общий с TIFF, full-page cache
не включается. Explicit JPEG crop/mono также подключён к общему sample backend,
full color сохраняет exact encoded path; shared scratch и guard допускают разные
intents одного source без display cache. Другие BMP profiles, broader PNG, TIFF↔PDF и GIF
остаются explicit unsupported. Новый native/independent-reader/GUI корпус ещё
не проверен; B12 остаётся InProgress.

После подключения BMP/PNG → PDF (04.10.2026): focused format/verify, Release
0 warnings/errors, 33 существующих imaging/process/architecture теста PASS (25 s).
Это существующие регрессии, не приёмка нового image API/decoded proof/native
geometry/notes. Новые tests/GUI выполняются после полной logic/visual B12.

После подключения JPEG crop/mono → PDF (04.10.2026): focused format/verify,
Release 0 warnings/errors, 33 существующих imaging/process/architecture теста
PASS (26 s). Новые mixed-intent/EXIF/native sample/notes/performance и GUI acceptance
ещё не выполнены и следуют полной logic/visual B12.

После подключения raster notes Keep при crop → PDF (04.10.2026): focused
format/verify, Release 0 warnings/errors, 33 существующих imaging/process/
architecture теста PASS (25 s). Partial/outside notes, crop matrix/float precision
и independent-reader/GUI acceptance ещё не выполнены; Tests в реестре не закрыты.

После подключения raster notes Burn → PDF (04.10.2026): focused format/verify,
Release 0 warnings/errors, 33 существующих imaging/process/architecture теста
PASS (25 s). Новые AP/flatten-object-shape, pixel/DCT и independent-reader/GUI
приёмка не выполнены; conservative native sentinel не является stage parity.

После подключения mixed classic TIFF/BMP (04.10.2026): focused format/verify,
Release 0 warnings/errors, 33 существующих imaging/process/architecture теста
PASS (25 s), plan consistency 42/21. Это не новые mixed native/II-MM/DPI/tag/sample
vectors или GUI; они следуют полной logic/visual B12.

После подключения canonical BMP Gray/BW (04.10.2026): focused format/verify,
Release 0 warnings/errors, 33 существующих imaging/process/architecture теста
PASS (25 s), plan consistency 42/21. Новые bit-order/threshold/native-preview
vectors и GUI ещё не выполнены, следуют полной logic/visual B12.

После подключения BMP notes Keep/Burn (04.10.2026): focused format/verify, Release
build без warnings/errors, 33 существующих регрессии PASS (25 s), plan consistency
42/21. Это не новая проверка Wang round-trip/пикселей Burn/GUI; она следует полной
logic/visual B12. AGENTS.md и схема БД не менялись.

После подключения canonical BMP24 → TIF (04.10.2026): Release build без warnings/errors,
focused format/verify, 33 существующих ImagingTests/ProcessRendererTests/ArchitectureTests
PASS (21 s), plan consistency 42/21. Native BMP corpus и проверка независимым reader
ещё не выполнены; decoded-tile digest в writer проверяет запись подготовленных samples,
но сам по себе не доказывает корректность исходного crop/flip/rotation mapping.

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
