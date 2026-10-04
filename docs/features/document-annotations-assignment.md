# B12.02 — аннотации, штампы, исходные блоки и политика записи

Детализация [B12 editor assignment](document-editing-assignment.md) и раздела 17
[migration-agent-plan](../migration-agent-plan.md). Эта область выполняется вместе
с B12.01: полная logic → source visual → tests/finite GUI → debug. Анализ ниже
относится к baseline cda8bc4; наблюдения source не являются runtime parity.

Общий текст TIF/PDF: [детальное bidi/tab задание](annotation-text-layout-assignment.md).
Pointer выбор/move/resize: [portable interaction задание](document-annotation-interaction-assignment.md).

Embedded-image acceptance: `EditingNativeWorkerTests.EmbeddedImages.cs` independently
assembles the audited serializer's records; it does not use the production Wang
writer for its expected data. RGB24 bottom-up DIB byte-preserving Keep, eight
crop/mirror/quarter-turn combinations (bounds/rotation only), WIC-read Burn RGB
pixels/bottom-left transparency, malformed/compressed/oversized rejection and
refusal of unsupported TIFF→PDF Keep passed. This does not establish other DIB
profiles, GDI interpolation/font parity or production archive saving.

## Обязательное управление заметками PDF и TIF

Требование пользователя от 03.10.2026: в новом проекте управление заметками PDF
должно работать так же, как для TIF. Это обязательная функциональность B12.02,
а не будущая необязательная возможность. Исторические записи «PDF AP readonly /
new AP unsupported» ниже описывают только текущую незавершённую реализацию.

- Общий MVVM workflow: создать заметку, изменить текст/оформление, переместить,
  изменить размер, удалить, настроить отображение, отменить/повторить действие.
  Сохраняются общие permission checks, signed/protected edit restrictions,
  source ownership, dirty state, авторство и bounded delta history.
- Форматные адаптеры сохраняют заметки в собственном формате PDF/TIF. Нельзя
  молча растрировать PDF целиком, потерять исходный текст/ресурсы/чужие аннотации
  или использовать исчезающий display-only overlay вместо сохранённой заметки.
  Физическая запись в архив использует B13 save protocol; успешный preview не save.
- Для PDF реализовать native annotation metadata и appearance, Unicode/font/
  цвет/геометрию, корректные координаты при page rotation/crop, общий viewer filter
  и выбранную output policy. Не переносить legacy product restriction «заметки
  только для TIFF» в новый UI. Неизвестные сторонние PDF annotations сохранять;
  неподдержанный конкретный объект не должен запрещать создание новой поддержанной
  заметки во всём документе при наличии прав.
- Приёмка после всей logic/visual: одинаковые сценарии для PDF и TIF — создать →
  изменить → переместить/resize → undo/redo → сохранить → закрыть → открыть заново;
  удаление/undo, фильтры, Unicode, page transforms, отказ прав/подпись, отмена/
  ошибка сохранения без потери черновика. Проверить результат independent reader
  и finite GUI с supervisor. До этих проверок PDF note parity не объявлять.

Конкретный native API/font/resource контракт: [задание PDF authoring](pdf-note-authoring-assignment.md).
Общий Domain/Application контракт
заметок уже существует. Состояние сейчас: чтение/просмотр исходных PDF layers
подключены, редактирование/new AP и полная приёмка ещё не завершены.

## Проверенные источники

| Источник | Контракт / риск |
| --- | --- |
| `TiffAnnotationItem`, `DocumentImageTiffAnnotationsModel` | Header 196612, SizeInt 1 по умолчанию; mark kinds 1/2 image, 3/4 lines, 5/6 rectangles, 7–10 text/note, 12 form, 13 OCR. Bounds FULLSIZE top-left; BGRA colors, visible/highlight/transparency, line width, font, Unix time, group/index, reserved fields |
| `TiffAnnotationsExtensions.GetAnnotationTiffBytes`, 34–198 | Little-endian prefix + records 2/5/6. Type 5 имеет 164-byte attributes; type 2/6 named descriptor содержит 8-byte name + data byte length и optional reserved. Serializer меняет `SzAnoText += NUL`, пишет собственный `attr.OiIndex` каждой отметки и отдельный `ditasm.OiIndex` документа, не сохраняет unknown blocks |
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
| `DocumentImageEditorControl`, 2994–3392; `UndoTiffAnnotationEdit` | Create marker/frame/text/note; OK style edit assigns nonempty current-user group, Cancel restores original values. Group is a display/author label, not a permission. Frame/note line width is absent from legacy undo fields (DIV-085). Move/resize retains group; delete is an explicit action |
| `PageModel.TiffAnnotations`, 123–130; `ReadWriteDrawExtensions.GetParsedIndex`, 734 | Stable layer ordering by parsed signed index, invalid index last; reverse order for hit testing. Known mark editing does not reorder unrelated original records |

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
   Concrete codec assignment before implementation (source serializer/read paths
   rechecked 03.10.2026): attribute offsets 0 kind/u32; 4..19 RECT four signed
   coordinates; 20/24 BGRA colours; 28/32 BOOL highlighting/transparency;
   36 line width, 40/44 reserved; 48..107 60-byte LOGFONTA;
   108 reserved, 112 signed Unix seconds (always advance even <=0),
   116 BOOL visible, 120 reserved, 124..163 ten signed reserved values.
   LOGFONTA has five signed ints, eight byte flags, 32-byte face name.
   OiAnText has four 32-bit fields then declared text bytes; source Struct SizeConst
   is 64000. OiAnoDat points have max/count then eight-byte relative points;
   rotate has eight 32-bit fields then reserved int tail. DIB/link/filename are
   inert owned-record references, never an instruction to open a file/URL.
   Use explicit caller-supplied Windows codepage, strict encode/decode, never
   process-default encoding or automatic codepage inference. Label budget 4096
   encoded bytes, text 64000 including NUL, points 65536 per mark; oversized
   typed payload stays original/opaque with issue, not truncated successful data.
   Codec reports per-mark issues and complete-framing separately from render
   capability. Duplicate known named fields remain original; targeted rewrite
   refuses ambiguity. Rewrite patches only selected known mark records, keeps
   original descriptor/reserved/unknown records and order, and uses correct
   per-mark Group/Index. Unchanged/unsupported envelopes allow exact passthrough;
   nontrivial patches of malformed or unsupported affected marks fail before
   allocating/publishing output. New text is encoded once, length counts bytes,
   one terminal NUL is generated without changing any source string/model. No
   authorization or viewer-filter-based removal is implemented by this codec.
   Structural writer slice before implementation: an explicit set of original
   mark ordinals removes only their own attribute/named records after complete
   framing; unknown untouched records and document records remain byte-identical
   in order. No edit/removal collision or unknown ordinal is accepted. Appending
   new marker/frame/text/note records is separate from patches: verified 164-byte
   attributes, per-mark group/index, byte-counted text with explicit OiAnoDat
   orientation/density for text/note, exact explicit
   codepage. Reject unsupported new kinds, missing text/font or geometry, ambiguous
   reserved values and total record/16 MiB budgets before output publication.
   Empty source uses only the supported 8-byte prefix; no invented author/document
   labels or unrelated image/link blocks. New marks use caller-supplied first-save
   Unix seconds, fixed once per output preparation; existing timestamps stay exact.
   This corrects the source's constant 1235563376 for every new mark (DIV-087),
   while retaining signed 32-bit format limits and the documented first-save meaning.
   Assemble one final bounded output from borrowed untouched records and changed/
   appended records, avoiding a full intermediate rewritten tag. The file writer,
   current authorization and Keep/Burn/Remove policy remain separate responsibilities.
3. **Domain overlay intents:** stable page/overlay IDs, geometry/source units,
   author/group label, selected/visible отдельно от keep/burn/remove. Group string
   не является authorization token. Edit/add/remove — whole-action metadata delta;
   native DIB/source resources остаются в owned artifact, не bitmap history.
   Concrete owner contract before implementation: selected-page hydration installs
   immutable source annotation metadata once, without dirty/history mutation.
   It advances the graph invalidation revision; earlier page undo never replaces
   hydrated annotations with an old unloaded snapshot. Keep annotations in a
   separate per-page store, and extend the same whole-action page history with
   individual annotation before/after deltas. No second independent undo stack.
   Original ordinal/opaque source identity and group/index labels survive edits;
   sources that cannot be interpreted remain explicitly opaque, not an empty page.
   Portable dialog defaults, detached confirmation and source-grid style mapping:
   [annotation dialogs assignment](document-annotation-dialogs-assignment.md).
   New UI-created kinds are marker, frame, text and note. Known source image/line/
   other marks remain retained; their editing capability is separate from general
   current write permission. New/moved/resized bounds must fit original native
   page space; unchanged off-page source bounds remain representable for Keep.
   Text/font/color/line width edits, creation/removal and output policy use one
   complete action, including line width on undo/redo (DIV-085). Soft removal is
   explicit and reversible; selecting/hiding a layer never marks the graph dirty.
   Output policy belongs to page state: annotations default Keep, DB stamps default
   Burn (legacy UI offers Burn/Remove for stamps). A writer must independently
   validate support; a policy intent is not proof of successful output.
   Limits (DIV-086): 4096 typed marks per page, 65536 per owner including history,
   64000 UTF-16 characters per edited text and 4096 per group/index label; total
   current metadata strings <=8 Mi characters, retained history strings <=16 Mi
   characters. History stores changed mark references only, never tag/DIB buffers.
   Oldest actions may be evicted by string/entry budgets without resetting dirty.
   Oversized source inspection stays in its immutable artifact and reports explicit
   unsupported hydration; it must not be accepted as empty or silently truncated.
   Reserve current string/identity capacity over all reachable current/undo/redo
   values, taking the maximum string charge per stable mark, so later replay cannot
   exceed a new page hydration budget. Snapshots expose only current logical pages;
   undone imported-page metadata stays private until redo or history retirement.
4. **Application policy/current permission:** use exact origin/image/current
   signature facts, explicit destructive removal intent и current rights. Default
   Keep сохраняет hidden/unknown/чужие layers. Crop/transform/conversion unsupported
   при неизвестной geometry до записи; нельзя автоматически Lose/Burn ради успеха.
   Burn применяется к явно выбранной output policy, не текущему viewer filter.
   Add explicit lazy inspection port and current-author port. Author label comes
   from the authenticated database session, not the substituted work-folder owner
   or a UI/browser string. Source Employee.ShortName/GetEmployee(false) uses Russian
   `ФИО`; SQL provider reads this for `SID=SUSER_SID()` (no new schema/function).
   Create/style edits assign a nonempty current label; move/resize leaves the old
   group unchanged. If the authenticated actor's label is empty, a new TIFF mark
   retains the source constructor's `[Без имени]` default; a style edit keeps the
   existing label, including an opaque absent label. Labels never grant edit rights. All layer/dialog actions bind
   to a captured graph revision; a stale dialog returns StateChanged without
   overwriting a concurrent edit. Inspection/author reads run through the same
   bounded owner queue and recheck the image baseline after dependency IO. Newly
   loaded metadata is not dirty. Native resources never cross Application ports.
5. **Worker renderer/writer:** lazy selected-page annotation parse и bounded frames;
   native PDF appearance вместо GDI imitation. Transform geometry ровно один раз,
   original boxes/orientation retained. Source tag passthrough без scan 65536 tags;
   known raw-compressed page copy и transformed-page encoding имеют разные пути.
   Native inspection transport before implementation: one-shot
   `--annotations-once-stdio`, one borrowed private artifact read registration,
   the same whole-provider native admission budget as preview (1 active + 8 waits),
   30 s deadline/owned process exit. Request includes sealed-source bytes/page
   count/format and its previously inspected native page geometry. Optional explicit
   TIFF codepage profile; null means unknown, never guessing Encoding.Default/UTF-8.
   Desktop configuration contract (04.10.2026): one startup-only
   `DocumentAnnotations.SourceCodePage` nullable integer in bounded appsettings.json,
   with explicit `DOCVIEW_ANNOTATION_SOURCE_CODE_PAGE` override. Default remains null;
   no codepage inferred from OS, archive text or UI language. Validate availability
   through the same .NET codepages provider (UTF-8 only if explicitly configured).
   Invalid/duplicate settings clear the profile and emit fixed safe diagnostic codes;
   valid environment override may replace the JSON profile. Capture once and pass
   the same value to archive viewer and editor inspection/preview/output. No reload
   timer, per-window preference, secret/config dump or cache re-use between profiles.
   This is an operator declaration of the archive encoding, not automatic detection
   or support for mixed-encoding archives. Unknown profile keeps text opaque and
   unsupported authoring explicit. Config/IPC tests follow complete B12 logic/visual.
   Implementation: `DocumentAnnotationRuntimeOptions` → Program →
   `ProcessPageRenderer` and `DocumentEditingRuntime`/`ProcessEditingArtifactProvider`.
   JSON example `{ "DocumentAnnotations": { "SourceCodePage": 1251 } }` applies
   **only when the operator has verified Windows-1251 for that archive**; it is
   documentation, not an installed default. Omitted/null JSON retains unknown.
   Changing the profile requires restart, so existing process/session caches never
   reinterpret bytes under a different codepage within one lifetime.
   Wiring verification 04.10.2026: focused format/verify, Release 0 warnings/errors,
   56 existing imaging/process/architecture/startup/compliance tests PASS (26 s),
   plan consistency 42 scenarios/21 areas. This does not establish new config/IPC,
   native text round-trip or GUI acceptance; B12 remains in its logic phase.
   Selected classic-TIFF IFD scan bounds-checks tag 32932 count/offset (16 MiB) before
   reading its payload; no global tag extender or unrelated resource file opening.
   Complete source decoding/projection precedes Start/Mark/Ready publication.
   Framing: version 1, ordered one-mark messages <=512 KiB, <=4096 marks,
   <=8 Mi decoded metadata characters, Ready plus actual zero process exit required.
   Metadata/DIB bytes never enter operational logs. Incomplete framing returns an
   explicit opaque-page marker; unknown source layers retain ordinal identities.
   TIFF orientation !=1 stays non-editable/opaque until source annotation-coordinate
   normalization is established. PDF native count inspection retains opaque source
   layer identities/forms without invented styles or empty-success claims; complete
   Unicode/AP/geometry interpretation and rendering remain the next logic slice.
   This inspection capability alone does not enable a lossy renderer/writer fallback.
   Next PDF metadata slice, before implementation: retain each original `/Annots`
   ordinal and map supported subtype names without claiming edit capability.
   Read `/T` and `/Contents` through PDFium's UTF-16LE string API: probe required
   byte count before allocation, require an even bounded length including terminal
   NUL, validate the second read and strict Unicode; no ANSI conversion or content
   logging. Missing strings stay absent; wrong types/malformed Unicode are opaque,
   never a truncated successful value. Enforce the remaining per-page character
   budget while reading, not only after allocating all marks. Preserve original
   AP/Matrix/resources in the sealed artifact; do not parse `/DA` as a Windows font
   or substitute a guessed style. Existing marks stay readonly until complete
   native appearance editing is available. Normalize `/Rect` from PDF bottom-left
   coordinates through the captured effective native MediaBox∩CropBox (including
   inherited boxes) and captured native rotation exactly once;
   retain fractional points and off-page rectangles. Verify current native page
   dimensions/rotation/boxes against the prepared facts. Unsupported coordinate
   semantics return opaque bounds; never infer a scaling factor. Empty/native
   unreadable annotation handles keep their ordinal identity. All handles close
   per mark/page/document and no JavaScript/form actions execute. References:
   [PDFium annotation API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_annot.h),
   [PDFium page normalization](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/core/fpdfapi/page/cpdf_page.cpp).
   Native TIFF annotation-output hookup assignment (before code): framed native
   input v3 adds a captured explicit SourceCodePage, caller-captured first-save
   Unix seconds only for new marks, and a declared bounded edit count. Send one
   supported retained/new mark per Annotation frame (<=512 KiB), after all ordered
   page batches (<=128 KiB); no whole-page mark array in a frame. Require ordered
   page positions, <=4096 edits/page, <=65536 total and <=8 Mi decoded characters
   before retaining more metadata; Finish/EOF precedes any file creation. Reject
   edits with Remove policy, stale original ordinals, unsupported kinds or duplicate
   source targets. Original removal ordinals remain a separate explicit list.
   Provider maps authoring metadata only when page annotations IsModified, never
   sends viewer filters, opaque original buffers or filenames in labels/logs.
   Worker reprojects each targeted original Wang mark and compares metadata; patch
   only changed fields, retaining raw reserved/time/font flags and all unrelated
   source records. Known missing-label insertion follows the bounded next slice
   below; no unrelated field/resource is synthesized. New marker/frame/text/note uses
   verified canonical fields; legacy constructors have rotate=1/scale=1000/density=96,
   text orientation/reserved/creation-scale=0. Retain those source constructor values
   (do not invent absent page DPI). First-save time follows DIV-087, not source's
   constant. New fonts require explicit encoding and exact representable 32-byte
   field; original unchanged face bytes stay original.
   Native Wang Keep edits initially require untouched native geometry/orientation=1;
   render/Burn/physical layer-coordinate transforms remain subsequent slices.
   New/edited values must be exactly integer-representable in Wang fields, not
   silently rounded (DIV-092). Source known compressed raster is copied, only tag
   32932 replaced; new tags use BYTE matching ImageModel.Create_OIAN_MARK_ATTRIBUTES,
   existing BYTE/UNDEFINED type remains original. Absent original tag uses empty
   canonical prefix. Adapter transfers its private input buffer to the envelope
   without a second whole-tag copy; public defensive-copy parsing stays unchanged. Admission
   prepares at most one selected-page rewritten tag (<=16 MiB) at a time, never
   retains all tags in the input graph. Reopen must compare each edited tag's
   fingerprint/count against what was actually written, besides geometry/sample
   checks. Unknown unmodified blocks remain byte-identical. No B13 save/reset dirty.
   Explicit codepage defaults unknown; no inference from Russian labels or system
   ACP. New stage codec/framing/hash/failure/policy coverage follows all logic/visual.
   Source audit correction 03.10.2026: gitlinks and working-tree HEAD agree with
   baseline cda8bc4 / DocumentImageEditor 8e6c4548. Serializer line 183 uses each
   attr.OiIndex, not the document value; the earlier table claim was incorrect.
   The adapter already preserves per-mark values, so no implementation change or
   claimed legacy divergence follows from that corrected documentation fact.
   The v3 provider/host/patch bridge, BYTE tag replacement and direct-IFD/hash
   reopen now build; complete write/native/fault/GUI acceptance remains deferred.
   Next known-label insertion slice before code: existing supported marks can lack
   OiGroup/OiIndex records. An explicit patch may insert only those known labels as
   canonical type-6 records after that mark's last existing mark-scoped record;
   original records/order/document metadata stay untouched. Duplicate labels still
   refuse ambiguity. Charge inserted record count/bytes against the same original
   minus removed plus appended limits before final allocation; at most one final
   tag, cancellation observed at record boundaries. Labels absent from a patch are
   not created or defaulted. Native style/current-author changes then no longer fail
   merely because the original author label was missing. DIB/unknown/text field
   insertion is not implied by this known-label contract.
   New-layer ordering assignment before code (DIV-093): portable Domain helper
   implements source signed invariant index parsing with invalid→Int32.MaxValue,
   stable ascending drawing order and reverse hit-test order. Add assigns a missing
   IndexLabel once, above all current (including soft-removed) source/new labels;
   invalid/max labels cap at MaxValue and rely on stable append order. Preserve
   explicit supplied/source labels; no renumbering and no clock/UI dependency.
   Store the assigned mark in the same metadata delta so undo/redo/publication/
   native writer agree. Visible ViewModel projection applies that source order;
   renderer/output must also use it. Character reservations include the assigned
   label before mutation; original source/helper values remain immutable.
   These label insertion and Domain add/order slices now build. New whole-stage
   limits/insertion/order/undo/native-reopen tests and finite GUI remain pending.
   Annotation renderer slice before implementation: follow
   [ADR 0009](../adr/0009-annotation-rasterizer.md). A replaceable plain-BGRA
   rasterizer contract is composed only in the isolated imaging worker, using
   portable SkiaSharp/HarfBuzz rather than Windows GDI+ (user requirement, DIV-094). Borrow
   and pin one <=4-million-pixel display frame; draw source-space mark primitives
   through a clipped affine ROI map, never allocate a full page/mark bitmap.
   Implement original marker/frame/text/note and validated embedded DIB, keeping
   source stable index order, mark rotation/flip 1..8, text orientation and source
   page DPI. Text requires explicit known encoding, actual font/style availability
   and valid physical DPI; unknown capability fails rather than guesses. Secondary
   text color remains opaque as in source. No selected adornment in native pixels.
   Initial managed DIB decoder accepts bounded self-contained BI_RGB variants,
   rejects pointers/compressed/unknown profiles before allocation, and applies the
   source MakeTransparent bottom-left color key. At most one <=4-million-pixel
   embedded image is alive during sequential drawing. Filenames/links never open.
   Complete envelope validation precedes any draw; issues never become empty-success.
   Native page transforms happen once through explicit viewport geometry. Versioned
   private editor transport must later carry detached edits/removed ordinals and
   viewer filter separately; old hosts cannot silently ignore them. Preserve ordinary
   read-only preview/cache behavior until its explicit render capability is composed.
   Source and dirty output continue to use immutable native artifacts; this rasterizer
   alone does not enable Burn output or native PDF appearance editing. All native
   handles/pins are scoped to the synchronous worker request with parent deadlines.
   New pixel/font/DIB/rotation/fault/performance tests and finite GUI follow complete
   B12 logic/visual; builds and existing regressions remain separate evidence.
   Initial portable backend now compiles and is composed in the worker. Original
   Orientation=1 Wang layers use the final crop/flip/rotation viewport; source
   codepage is explicit in private render requests. Marker/frame/text/note and
   bounded 40-byte BITMAPINFOHEADER BI_RGB 1/4/8/16/24/32-bit DIB are implemented;
   compressed/V4/V5/profile DIB and physical orientation normalization remain
   explicit unsupported. BI_RGB reserved alpha is ignored, bottom-left color key
   matches the source helper. Skia paragraph layout uses grapheme-safe bounded
   exponential/binary width search, whitespace wrapping and source line breaks.
   Mixed-direction paragraphs and tab/bidi controls now use the shared
   [bidi/tab contract](annotation-text-layout-assignment.md) and DIV-103; missing
   glyphs still fail explicitly. Native conformance/font acceptance remains pending.
   A shared 16 Mi-character shaping-work budget bounds repeated prefix measurements.
   Dirty-layer/filter transport, full text capability and Burn remain next logic
   slices. Release build passes; native pixel/fidelity/GUI proof is still pending.
   Existing ImagingTests/ProcessRendererTests/ArchitectureTests: 33 PASS, 0 FAIL,
   0 SKIP (25 s); focused format verification passes. These regressions do not
   exercise new annotation pixels, shaping, DIB fidelity or other operating systems.
   Dirty preview/filter transport assignment before code: distinct private mode
   `--render-annotations-v1-stdio` accepts ordered Begin/Group/Remove/Edit/Finish
   messages, version 1, and requires EOF before source/native access. Begin carries
   the bounded PageRequest, explicit view mode/current group and exact counts;
   one group/removal/edit per message, <=512 KiB for edits and <=32 KiB otherwise.
   Max 4096 of each, aggregate <=8 Mi decoded characters; reject duplicate source
   edits/removals, collisions, malformed union payloads and undeclared/trailing data.
   Only supported changed/current authoring metadata crosses IPC; original opaque
   blocks remain in the sealed source. TIFF producer merges edits by original ordinal,
   explicit removals and appended new marks, preserving source rotation/DIB/reserved
   resources; unchanged source labels/order stay original. Apply view mode/group to
   current labels, then lazy visible ROI drawing. Hidden mode explicitly requests
   base pixels and grants no removal/output authority. Unknown visible capability
   fails instead of showing an old source frame. PDF initially accepts only unchanged
   all/hidden native AP; targeted/filter/appearance edits remain unsupported.
   Application render request captures a window-local immutable view snapshot; Core
   invalidates/cancels pixels on filter change and rejects a late old-filter result
   independently of shared graph revision. Provider owns one read registration and
   the existing 1-active/8-wait native budget, 30 s/512 MiB job; actual EOF/exit zero
   precedes publication. Common safe operation/timing logs never include view labels,
   edits/text/fonts/paths. No new draft cache key is invented before this contract.
   This transport, TIFF overlay merge/filter, PDF All/Hidden flags, Application
   immutable view capture and Core filter generation now build. All source/new
   overlay strings also obey the selected-page 8 Mi-character limit. No new
   native/framing/race/GUI tests have yet been written or claimed; they follow
   completion of the full stage logic and visual as required.
   Native PDF preview slice before code (DIV-095): apply common view-group rules
   to strict bounded original `/T` labels, independently of detached inspection's
   tolerant opaque metadata. Missing key is null, malformed/wrong type/Unicode
   refuses filtering; no fabricated empty match. Validate count <=4096 and each
   original removal ordinal before changing the temporary in-memory page. Remove
   hidden or explicitly removed entries descending and verify remaining count;
   retain native AP/resources for PDFium rendering exactly once. No source save,
   actions/scripts, font substitution or permission inference. Supported DocView
   authoring now precedes this filter; see the PDF authoring assignment above.
   All/Hidden needs no author-text decode, and hidden mode does not alter output.
   Strict group decoding charges <=8 Mi aggregate characters and closes each
   borrowed annotation handle before removal. Existing inspected strings keep
   tolerant opaque semantics; this stricter reader is only for actual filtering.
   Native PDF group filtering/original removals and strict bounded author reads
   now compile. Supported new/changed DocView AP is connected. Native appearance/source
   preservation/framing/filter tests and GUI remain in the stage acceptance phase.
   Physical Wang Keep assignment before code (DIV-084): native Orientation=1
   pages with known frame/marker/text/note/embedded-image semantics may preserve
   layers through crop/flips/quarter-turns. Merge authoring patches first, then
   transform each retained/new layer exactly once in the same bounded tag assembly.
   Keep off-page/crossing bounds as signed coordinates; page clipping handles
   visibility, never drop marks because crop/filter hides them. Map all rectangle
   corners, require exact signed integer representation, compose existing mark
   RotateFlipType+1 with page flips/rotation, retaining rotation density/reserved
   fields and source font/text bytes. Shape-only frame/marker needs no rotation
   record; a DIB attached to one may only translate until its local rotation can
   be represented. Text/image rotation requires an existing known OiAnoDat record
   unless the result stays identity; no invented resource block. New text/note
   already has the explicit source constructor rotation record. Odd page turns
   with nonempty point-font text require known equal positive X/Y DPI initially;
   asymmetric/unknown DPI remains unsupported rather than changing font size.
   Unknown mark/named-block semantics, original native orientation normalization,
   unsupported point/line/form/OCR transforms or coordinate overflow fail in
   preflight before output creation. Untouched unrelated records/time/labels
   stay exact. Only after this independent layer validation may the sample encoder
   preserve a Wang tag during physical geometry output; rewritten tag hash/count
   remains part of reopen verification. No implicit Burn/Remove. Stage coverage:
   all D4 combinations, nonzero crop, crossing/off-page/new/removed/hidden layers,
   absent rotation, asymmetric DPI, unknown records, unchanged raster samples,
   tag reopen and output cleanup, after full B12 logic/visual.
   This physical Wang transform/preflight/tag-hash path now builds. Native D4,
   crop/clip/DPI/text/image/source-preservation and finite GUI acceptance are pending.
   TIFF Burn slice before code (DIV-096): use the same portable rasterizer and
   effective ordered original/edited/new layers, independent of viewer filtering.
   Source reference: ReadWriteDrawExtensions 1205–1214, 1860–1900, 2180–2205:
   explicit Burn draws overlays into an RGB raster after base colour conversion.
   Admit original Orientation=1, unsigned gray 1/2/4/8 or RGB8 and exact RGB8
   palettes, without alpha/ICC/transfer colour management. Explicit Gray/BW may
   use its already authorized source precision reduction; Preserve must reject
   16-bit or inexact palette conversion. Unsupported is not silent quantization.
   Decode source blocks under existing 64 MiB LRU; compose 256x256 opaque BGRA
   tiles through crop/flips/rotation once, then lossless RGB8 Deflate output.
   One selected Wang envelope, one transient DIB, one BGRA and one RGB tile;
   no page-sized allocation. Preflight all retained visible primitives/font/DIB
   capability before private file creation; repeated tile drawing remains under
   cancellation and the parent's finite native-worker deadline. Remove tag 32932
   only from successful explicit Burn output and verify its absence on reopen,
   together with RGB8 layout, dimensions/DPI/page count/hash. Any failure leaves
   source/draft intact and owned partial output subject to existing cleanup.
   Original opaque unsupported visible marks must refuse Burn rather than vanish.
   Alpha/ICC/16-bit colour preservation, PDF Burn and DB stamp layers remain
   separate unfinished capabilities. Whole-stage tests cover tile seams, packed
   gray/palettes, all transforms, mark order/filter independence, color-before-
   overlays, exact sample admission, source preservation and failed-output cleanup.
   This initial TIFF Burn admission/compositor/tiled encoder/worker composition now
   builds. Pixel/seam/native-reopen/fault/GUI acceptance remains pending; the build
   does not establish fidelity or completion of B12.
   Native PDF Burn assignment before code (DIV-097): flatten admitted original
   static normal AP on the isolated one-page copy after explicit ordinal removals,
   before crop/flips/rotation. Keep base text/vector resources; never choose a
   whole-page raster fallback. Initial admission: supported static subtypes,
   positive finite Rect, nonempty bounded normal AP and parsed objects; refuse
   hidden/invisible/no-view/no-zoom/no-rotate/toggle flags, optional content,
   annotation-level alpha/blend overrides, linked/action/stateful semantics and
   malformed/missing AP. Changed/new supported DocView AP uses the same admission;
   protected/form containers remain unsupported. Charge AP probe bytes and object counts cumulatively per page;
   native decompression/parsing remains under the parent's 512 MiB/5 min job.
   PDFium flatten may skip unsupported AP while deleting Annots, so its success
   code alone is insufficient. Capture bounded normal-display pixels before
   flatten; close/reload the changed page, require zero annotations and unchanged
   effective box/rotation, then compare exact rendition hashes at the same <=1024
   viewport. This conservative runtime sentinel can reject visually changed output;
   it is not proof at all resolutions. Restore captured direct MediaBox/CropBox
   before reloading; absent MediaBox/invalid direct boxes refuse admission, absent
   CropBox may become explicit effective box as part of this rewrite. No source
   file changes, scripts, logging of AP/text or save authority. Native errors or
   visual mismatch abort private preparation before serialization; no retry/fallback.
   Subsequent full-stage tests must cover text extraction, resources/alpha/AP,
   all rotations/crops/mirrors, malformed/hidden/stateful layers, close/reopen,
   source hashes, worker faults, pixel corpus and finite GUI. Current PDFium API
   and upstream source were inspected; exact bundled-version parity remains to
   be established by native tests, not assumed from upstream main.
   This initial native static-AP admission/flatten/reload/rendition sentinel now
   compiles and feeds the existing closed-output page/annotation-count checks.
   Actual native pixel/text/resource/fault/GUI evidence remains pending.
6. **Stamp/DSP port:** выполнять [детальное задание штампов](document-stamps-assignment.md).
   Сохранить actual DB row IDs/kind/geometry/owner, exact selected-image
   capability и separate rotation; reuse B11 current-signature reviews. Force save
   остаётся honest B13 dependency: unavailable receipt не выдаёт успешную подпись.
7. **Portable MVVM + source visual**, затем **stage tests/finite GUI**: Unicode,
   unknown blocks, malformed lengths, 16-bit opaque variant, negative/zero time,
   repeated serialization без изменения модели/NUL growth, hidden group Keep,
   crossing crop, ordered overlays, own cleanup/cancel, actual post-save reopen.
   Portable command hookup before implementation: captured page/revision/mark
   intents for dialogs, observed commands for inspection/create/style/move/remove
   and selected-page output policies. Mark selection/filter state is window-local,
   never a graph mutation. Group sets are normalized to ordinal comparison once;
   selection of an invisible/removed/stale-page mark cannot enable editing.
   No native decoder/author DB lookup occurs in a ViewModel. Render port receives
   the current page's detached annotation state plus modified marker: until full
   renderer support, changed layers must return explicit unsupported, never a
   successful old-source frame that omits edits. Hydration itself is unmodified;
   graph undo/redo retains exact original metadata and the renderer invalidation
   revision. Full layer pixels/output/GUI acceptance remains subsequent work.
   Reuse the immutable page array and Core page/order indexes when only annotation
   metadata/output format changes. Hydration/mark edits still advance invalidation
   revision; they must not rebuild 100000 page rows/indexes for an unchanged page
   graph. Actual page geometry/order changes invalidate the array/index normally.
   Annotation snapshots use a shared immutable map updated only for affected pages;
   a mark action must not rebuild every loaded page's metadata/map. Retain private
   undone-import state only for redo; clearing that branch releases its metadata.
   View metadata publication uses the owner's current immutable availability/revision
   gate, like frames: delayed projection must not expose old annotation text after
   revocation/close or overwrite a newer owner state. Private draft data stays owned
   for reconciliation/discard, but is not automatically authorized display content.

Статус 03.10.2026: bounded envelope + explicit-codepage typed reader/targeted и
structural writer добавлены. Original passthrough и untouched records сохраняются;
codec добавляет marker/frame/text/note с explicit first-save timestamp и удаляет
только явно выбранные original ordinals. File output/save receipt он не выдаёт. Domain lazy per-page
metadata store, shared page/annotation delta history, output intents и Application
revision/current-author/current-access orchestration добавлены. SQL current-author
read использует исходный ФИО/SID, без DDL. Native selected-IFD tag reader,
one-shot metadata host/transport/provider подключены через Application port;
PDF возвращает bounded strict Unicode labels/text, normalized fractional rectangles
и source identities; чужие AP/fonts/forms remain opaque/readonly. Собственный PDF
version-1 profile сохраняет направление текста через native page rotation;
TIFF orientation!=1 non-editable.
Portable `DocumentEditorViewModel.Annotations` содержит captured intents/observed
commands и local selection/filter. TIFF renderer использует modified metadata;
PDF сохраняет исходные native AP и поддерживает собственные новые vector AP;
после authoring фильтрует ordinals. Сохранённые metadata/AP проверяются при reopen.
Нет eager document-wide tag/frame loading. Полный renderer/writer/coordinate
normalization, stamp policy, raster import, portable visual hookup и WPF UI ещё
не завершены. Новые B12 tests/GUI ожидают всей logic/visual согласно stage cycle;
build/format foundation не являются functional/production parity. DIV-083–087 —
делегированные решения Codex, не отдельное подтверждение пользователя.

Промежуточная validation foundation (не stage acceptance): Release build без
warnings/errors, focused format/verify, 4 существующих ArchitectureTests PASS;
plan consistency PASS (42 scenarios/21 areas). Новые binary/domain/queue/native
regression cases и finite GUI будут написаны после всей B12 logic/visual.
