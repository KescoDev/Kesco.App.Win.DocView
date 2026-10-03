# B12.02 — аннотации, штампы, исходные блоки и политика записи

Детализация [B12 editor assignment](document-editing-assignment.md) и раздела 17
[migration-agent-plan](../migration-agent-plan.md). Эта область выполняется вместе
с B12.01: полная logic → source visual → tests/finite GUI → debug. Анализ ниже
относится к baseline cda8bc4; наблюдения source не являются runtime parity.

## Проверенные источники

| Источник | Контракт / риск |
| --- | --- |
| `TiffAnnotationItem`, `DocumentImageTiffAnnotationsModel` | Header 196612, SizeInt 1 по умолчанию; mark kinds 1/2 image, 3/4 lines, 5/6 rectangles, 7–10 text/note, 12 form, 13 OCR. Bounds FULLSIZE top-left; BGRA colors, visible/highlight/transparency, line width, font, Unix time, group/index, reserved fields |
| `TiffAnnotationsExtensions.GetAnnotationTiffBytes`, 34–198 | Little-endian prefix + records 2/5/6. Type 5 имеет 164-byte attributes; type 2/6 named descriptor содержит 8-byte name + data byte length и optional reserved. Serializer меняет `SzAnoText += NUL`, пишет per-mark OiIndex из document OiIndex, не сохраняет unknown blocks |
| `FetchTheNextAnnotationItemFieldFromTheCurrentTiffAnnotationBytes`, 232–378 | Рекурсивно копирует оставшийся suffix, unknown names пропускает; OiHypLnk бросает исключение. Catch удаляет текущую отметку и прекращает разбор. Незаметная потеря заметки не является корректным современным recovery |
| `TiffBitConverter`, `CreateAnnotationItemFromTiffBytes` | Static SizeInt=1 нигде не меняется по прочитанному document SizeInt. Поэтому 16-bit variant source read ненадёжен. Unix time<=0 не продвигает offset, reserved constant mismatch удаляет mark; современный parser не угадывает variant |
| `LOGFONTA/W`, `OIAN_TEXTPRIVDATA` | Source attributes используют 60-byte LOGFONTA. LOGFONTW wrapper хранит 16 UTF-16 chars, не обычный 92-byte LOGFONTW ABI. Text header: orientation, reserved, creation scale, byte length. Encoding.Default/Marshal ANSI зависят от старой Windows codepage; .NET default UTF-8 нельзя подставлять |
| `AN_POINTS`, `AN_NEW_ROTATE_STRUCT`, `AN_IMAGE_STRUCT`, `AN_NAME_STRUCT`, `HYPERLINK_NB` | Point counts + relative coordinates, orientation 1–8, scale/density/reserved, DIB bytes, filename и unimplemented hyperlink. Filename/link blocks — данные, а не разрешение открыть файл/URL |
| `IImageEditorControl.TiffAnnotationView`, `PageModel.ExtraObjectsSaveType` | HideAll/current group/selected groups/all — view choices; Keep/Burn/Lose — output choices. Их значения сохраняются как отдельные intents |
| `ReadWriteDrawExtensions.CheckAndRotateTiffAnnotation/WriteTiffAnnotations`, 1770–1847 | Source отбрасывает mark вне crop и mark, скрытый viewer filter, даже при Keep. Transform chosen bounds/rotation перед serializer изменяет source model. DIV-084 разделяет view и persistence |
| `CopyAllTagsExceptTiffAnnotations`, 1933–1958 | Условие цикла `t != 32932` прекращает scan всех tags после 32932, а не только пропускает один tag. Raster fallback меняет исходные representations. Writer должен иметь явный tag/fidelity contract |
| `PdfAnnotationsExtensions`, `PdfAnnotationModel` | `/Rect`, AP/N BBox/Matrix, Unicode `/T`/Contents, FreeText/Stamp и JPEG appearance. Не переносить incomplete hand-render как полный PDF parser; native PDF appearance и resources должны сохраняться |
| `ReadWriteDrawExtensions.GetImageModelPdfBytes/AddPdfSimplePageToPdf`, 1517–1639 | Source simple PDF copies page/resources, crop/Rotate; иные PDF rasterizes. Modern metadata graph не даёт права silently rasterize текст/формы/annotations |
| `StampModel/RawStamp`, `DocControlImageEditor.RegiserStampInDB/RegisterAndPutSettingStampOnImageAsync`, 731–857 | DB stamp/DSP coordinates записываются на rotated/cropped image, PageNumberSorted+1, zoom=100, rotation=0; dirty source сначала ForceSaving. Реальный DB stamp нельзя подтвердить до B13 save receipt |

## Assignment и последовательность

1. **Binary envelope:** самостоятельный format adapter в Imaging, не Domain/UI.
   Iterative bounded parser, 16 MiB per selected-page tag и максимум 4096 records.
   One owned source byte buffer, blocks содержат offsets/lengths, не suffix copies.
   32-bit variant header 196612/SizeInt=1 соответствует прочитанному serializer.
   Неизвестный header/variant/kind, malformed/truncated lengths и orphan mark block
   сохраняют *весь original payload* и явный issue. Не считать parsed prefix полным
   документом. Не угадывать структуру неизвестного record. Unmodified passthrough
   должен быть byte-identical даже при malformed/unknown payload.
2. **Typed logical decoding:** только после проверки всех block bounds; 164-byte
   attributes, text/point/rotation/font/DIB читаются без Marshal/BinaryFormatter.
   Держать original raw reserved/unknown blocks и их исходный порядок. Text decoder
   имеет explicit source codepage profile, не Encoding.Default. Unknown encoding
   не угадывается; edits с unrepresentable Unicode отклоняются до output с ясной
   ошибкой, исходные bytes остаются. PDF Unicode и TIFF legacy encoding различны.
3. **Domain overlay intents:** stable page/overlay IDs, geometry/source units,
   author/group label, selected/visible отдельно от keep/burn/remove. Group string
   не является authorization token. Edit/add/remove — whole-action metadata delta;
   native DIB/source resources остаются в owned artifact, не bitmap history.
4. **Application policy/current permission:** use exact origin/image/current
   signature facts, explicit destructive removal intent и current rights. Default
   Keep сохраняет hidden/unknown/чужие layers. Crop/transform/conversion unsupported
   при неизвестной geometry до записи; нельзя автоматически Lose/Burn ради успеха.
   Burn применяется к явно выбранной output policy, не текущему viewer filter.
5. **Worker renderer/writer:** lazy selected-page annotation parse и bounded frames;
   native PDF appearance вместо GDI imitation. Transform geometry ровно один раз,
   original boxes/orientation retained. Source tag passthrough без scan 65536 tags;
   known raw-compressed page copy и transformed-page encoding имеют разные пути.
6. **Stamp/DSP port:** сохранить actual DB row IDs/kind/geometry/owner, unique image
   capability и separate rotation; reuse B11 current-signature reviews. Force save
   остаётся honest B13 dependency: unavailable receipt не выдаёт успешную подпись.
7. **Portable MVVM + source visual**, затем **stage tests/finite GUI**: Unicode,
   unknown blocks, malformed lengths, 16-bit opaque variant, negative/zero time,
   repeated serialization без изменения модели/NUL growth, hidden group Keep,
   crossing crop, ordered overlays, own cleanup/cancel, actual post-save reopen.

Статус: source map и assignment зафиксированы; `WangAnnotationEnvelope` реализует
bounded binary-envelope foundation и whole original passthrough. Record payload
lookup использует identity membership O(1), не repeated scan всех marks. Этот
format adapter пока не подключён к native tag loading/render/preparation.
Typed overlay editing/native writer/UI/coverage ещё не завершены. DIV-083/084 —
делегированные решения Codex, не отдельное подтверждение пользователя.
