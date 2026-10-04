# B12.02 — DB-штампы и ДСП: отдельный контракт от физического редактирования

Текущая приёмка: [B12 acceptance ledger](document-editor-acceptance.md).
Rollback SQL regression exposed and fixed a missing restore-mode SQL parameter:
historical positive Zoom/requested angle now reaches INSERT, while initial
placement stays 100/0 and server triggers retain ownership of the actual angle.
SQL schema and trigger definitions are unchanged. Historical implementation notes
below describe intermediate checkpoints; the ledger records current evidence.

Статус: реализованы metadata chooser/read, BMP/PNG decode и bounded lazy composition,
переносимые chooser/pointer state и clean-source commit reservation. Подключение к
WPF, dirty-save, history/output integration и приёмка незавершены. Это часть
[B12](document-editing-assignment.md), а не завершение B13 сохранения.

## WPF-подключение: уточнённое задание до реализации

Source `Dialogs/SelectStampDialog.resx`: client460×289, список слева341×258,
правые Select/Cancel93×23, рисунки120×120; disabled definitions серые и показывают
требуемые подписи. Сохранять список слева/команды справа; metadata-only recycling
rows и один выбранный preview заменяют eager ImageList (DIV-118). Administrative
edit/delete/from-file — отдельные catalog-maintenance команды, не выдавать этот
placement adapter за их реализацию.

Placement отображается поверх фактически открытой страницы main/separate content
surface. One finite action captures exact origin/image/page/frame, owns an extra
content-registry lease, the existing portable workflow and its dialogs. Header
Stamp/DSP controls use the same history, catalog/overlay/commit services as runtime.
No new DB/native work in event handlers. All definitions initially metadata-only;
selected-only preview is bounded/frozen and released on replacement/close.

Owned chooser model/window has two-minute deadline; Cancel/Esc/window-close returns
no draft only after joining metadata/preview tasks. In-place pointer uses captured
fresh frame and portable BitmapToPage→PageToFrame→current WPF layout exactly once.
No render/DB request on mouse motion. Left click transfers a proposal; Escape/right
click, owner/source/page/zoom/layout change cancel the transient layer. Parent
workflow performs final reservation/review/write; no optimistic insert or receipt.
Overall command five-minute deadline, including content lease/reads/interactions.
Confirmed receipt/history precedes notifications, and is retained despite late
navigation/cancellation. Dirty source still requires actual B13 save. Native output
of DB stamps stays B14/B17; no NoStamps fake fallback. New full B12 tests/GUI follow
all remaining logic/visual, not this intermediate compilation.

Промежуточный adapter реализован `DocumentStampEntryViewModel`,
`DocumentStampChoiceWindow/Interaction`, `StampPlacementVisual`,
`DocumentContentSurface.Stamps` и runtime composition. Entry owns an extra exact
content lease and cancels the entire pending action on source/frame changes,
including admission before chooser creation. Receipt survives late cancellation;
escape is handled for the owning DocView window even after focus leaves the layer.
Initial compilation exposed a missing Domain using in the interaction adapter;
после исправления focused format/verify, whole Release0 warnings/errors (7.51s),
existing4 ArchitectureTests PASS (20ms),26 original PNG hashes verified.
Новые selected-only/native/SQL/receipt/race/pointer/finite GUI cases ещё не выполнены.

## Проверенные источники

- `MainFormDialog.UpdateCommand_SetStamp/SetDSP`, `On_SetStamp/On_SetDSP`:
  один отображаемый объект и реальный DocumentID; повторный ДСП отключён.
  `IsDisplayedSingle` проверяет выбор/отображение, не число изображений документа.
  Не вводить запрет штампа на документ с несколькими вариантами изображения.
- `SelectStampDialog` и `StampDALC.GetStampsList(imageID,false)`:
  список из `fn_ПраваНаУстановкуШтампов`, включая запрещённые сейчас варианты
  с `ТребуютсяПодписи`; общий справочник `Штампы` не является capability.
- Экспорт `DbSchemas/01-Документы.schema.sql`, `fn_ПраваНаУстановкуШтампов`:
  actor через SID; аннулированное изображение не получает обычные штампы;
  права зависят от лица, типа/предков типа, текущего сотрудника/замещений и
  уже существующих подписей. Подпись ДСП не удовлетворяет обычному stamp approval.
  Provider вызывает существующую функцию; не заменять её приблизительным клиентским
  ACL и не менять схему. Функция сама материализует image-колонку на сервере —
  metadata-only projection ограничивает передачу, но не отменяет эту server cost.
- `DocViewImageEditor.TryGetStampBytes/SetStampsOnImageModel`,
  `StampDALC.GetStampImage`, `DocSignatureDALC.GetStampsWithImages`:
  существующие stamp rows/bitmap берутся из `fn_ШтампыНаИзображении`, которая
  проверяет `vwИзображенияДокументов`. ДСП использует отдельный клиентский рисунок;
  это не отсутствующий обычный stamp bitmap и не StampID=0 в SQL.
- `DocControlImageEditor.RegiserStampInDB/RegisterAndPutSettingStampOnImageAsync`:
  unsigned dirty image сначала ForceSaving; только затем actual insert. Page —
  `PageNumberSorted+1`, X/Y относительно cropped+rotated изображения, Zoom=100,
  запрошенный Rotate=0. Отмена/ошибка save не разрешают регистрацию штампа.
- `PageModel.GetStampRectangleOnOriginal/SetStamp`, `ImageModel.SetRawStamps`:
  физический размер рисунка определяется pixel dimensions/DPI, затем DPI страницы;
  восстановление положения учитывает отдельный сохранённый page rotation. Для PDF
  legacy `ImageModel.PdfResolutionForView=200`, но `TryReadPdf` уменьшает целый DPI
  при длинной стороне >24 дюймов: `(int)(200 * min(1,1728/maxPointExtent))`.
  PageSizes сначала имеют SizeF precision; pixel dimensions затем усечены до int.
  Это не WPF DIP и не PDF points; постоянные 200 DPI для большого PDF неверны.
  Сохранить проверяемое преобразование единиц; не подставлять масштаб viewport.
- `DocSignatureDALC.AddStamp/AddStampDSP/AddSign` и серверный insert trigger:
  виды 100/101, actual actor/time/identity принадлежат БД. Сервер выбирает угол
  обычного штампа с учётом `СлучайныйПоворот`, а не возвращает клиентский Rotate.
  ДСП уникален по ImageID; его удаление допускается только actual actor.
  Commit receipt должен использовать фактическую строку, не предварительную картинку.
- `DocSignatureDALC.UpdateStampDSP`/batch coordinate update и update trigger:
  перемещение — отдельная DB-операция, не переписывание исходного TIFF/PDF.
  Для обычного штампа более поздняя чужая подпись вида <100 запрещает изменение;
  исходный trigger исключает ДСП из этой проверки. Однако C# callsites обоих
  координатных адаптеров в этом checkout не найдены; не добавлять новую команду.
- Проверка product composition: `DocControl` и `NewImageAddDialog` исключают
  `CanSetStamps` и `ShowSaveStamps`; `SendDocumentsFromArchiveDialog` исключает
  `CanSetStamps`; `SelectImageDialog`/`DocPrintDialog` используют явные flags без
  него (`Primitive=0`). Generic `DocumentImageEditorControl.RemoveStamp`, drag и
  `UndoStampEdit` меняют только PageModel; доступные product settings их отключают.
  Удаление DB-штампа — `SignDocumentPanel.DeleteSignItem` → `DocSignatureData.Delete`,
  затем обновление подписей/штампов. Наличие generic bitmap undo не означает DB move.
- `ReadWriteDrawExtensions`: preview/selected output draw при save policy != Lose,
  physical bitmap output — при Burn. `SendDocumentsFromArchiveDialog` оставляет
  выбор output policy; его конечный export/mail route принадлежит B14/B17, общий
  fidelity контракт должен использовать те же DB layers, не удалять DB rows.

## Порядок реализации

1. **Выбор определения:** отдельные Domain metadata и Application read use case,
   без пикселей всего справочника. Принимать exact captured B11 signing review
   реального ImageID; до/после чтения сверять scope/authority/content/signature
   revision. SQL-provider повторно проверяет exact origin и существующее изображение.
   Максимум 4096 определений; переполнение/дубликаты/невалидные IDs отклонять.
   Сохранить disabled rows и исходный текст требуемых подписей только для UI.
   Nullable bitmap length не превращать в разрешение на сохранение/подпись.
   Реализованы `DocumentStampDefinition`, `DocumentStampCatalogService` и
   `SqlDocumentStampCatalogReader`. Definition ACL остаётся advisory snapshot на
   момент SQL-чтения, не частью opaque B11 revision и не будущим write permission:
   commit trigger обязан проверить его заново. Read use case пока не подключён к UI.
   Focused format/verify и Release build проходят без warnings/errors. SQL stand,
   новые service tests и GUI следуют завершению полной логики/визуала B12.
2. **Рисунок выбранного определения:** отдельное чтение только после выбора,
   повторная capability и revision check; максимум 8 MiB encoded bytes, без выдачи
   всей коллекции. Декодирование в ограниченном worker; исходный DPI и color-key
   transparency обычного штампа. `DocumentEnvironment.GetDSP` заранее делает белый
   фон прозрачным: ДСП тоже имеет alpha, но использует white key, а не повторный
   bottom-left key в `PageModel.SetStamp`. Неподдержанное содержимое —
   явная ошибка, без замены на текст/произвольный рисунок. Bytes не попадают в логи.
   `ReadAppearanceAsync` реализован: captured allowed choice, current signing review,
   один SQL blob с CASE/DATALENGTH guard, повторный полный review определений и
   подписей. ID/metadata/length/дубликаты/8 MiB проверяются до publication. Missing/
   oversized appearance даёт safe error, без тихого успеха или загрузки всей коллекции.
   Сервис возвращает owned immutable encoded memory; decoding описан ниже.
   Same-length изменение bitmap после чтения не обнаруживается metadata review:
   поэтому финальный commit ниже обязан сверять exact selected content отдельно.
   После реализации: focused format/verify, Release build 0 warnings/errors и
   четыре существующих ArchitectureTests PASS; SQL/native/GUI acceptance pending.
   Native decode assignment before code: dedicated versioned one-shot private stdio
   mode, <=4 KiB JSON header plus <=8 MiB raw input (no base64/temporary source path),
   input EOF before decode; output metadata and <=4M-pixel straight-alpha BGRA,
   verified output EOF/exit zero. Parent owns a 30 s cumulative deadline, shared
   one-active/eight-wait render admission and the existing 512 MiB worker job.
   Initial BMP capability: exact BITMAPFILEHEADER+40-byte BITMAPINFOHEADER, BI_RGB,
   checked palette/stride/offset/length, positive recorded X/Y pixels-per-metre.
   Reuse the managed bounded Wang DIB sample decoder, parameterizing only the
   explicit color key; default Wang behavior must remain unchanged. Convert density
   by 0.0254, not an invented screen DPI. Official legacy DSP.bmp inspected: 223x112,
   indexed 8-bit BI_RGB, pixel offset 1078, length 26166, both densities 3780/m.
   Decode owns one BGRA array; encoded input is borrowed without full-buffer clones.
   PNG/JPEG/other BMP/absent-DPI cases remain explicit pending capabilities, not
   silently rasterized by GDI or reported as complete stamp migration.
   Implemented `StampBitmapProtocol`, `StampBitmapDecoder`, one-shot
   `StampBitmapHost`, private transport and `IStampBitmapDecoder` on the existing
   artifact provider. Raw source stays in memory/private stdin, not temporary files
   or command-line arguments. Provider shutdown drains the rendering gate even for
   stamp work with no artifact reader. Fixed errors and common timing logs contain
   no pixels/encoded source/paths. Release build and focused format/verify pass;
   the actual new decoder/IPC/fault/GUI corpus remains in final B12 acceptance.
   После подключения: 33 существующих ImagingTests/ProcessRendererTests/
   ArchitectureTests PASS (25 s). Это регрессии прежнего preview/границ, не проверка
   нового stamp protocol или fidelity. Новые тесты следуют полному этапу.
   PNG assignment before implementation: validate the complete bounded container,
   per-chunk CRC, IHDR geometry/sample format, chunk ordering and exact IEND/EOF
   before handing pixels to the existing Skia backend. Initial capability is static
   <=8-bit PNG, with positive physical pHYs densities (unit metre), no EXIF/APNG,
   ICC/HDR or unknown critical/appearance metadata. Standard sRGB/gamma/chromaticity
   metadata is admitted only for the canonical sRGB values; no implicit color
   conversion or 16-bit truncation. Preserve straight alpha and then apply the
   legacy RGB color key. Missing density remains unsupported, never screen DPI.
   A small worker-only PNG pixel port keeps Skia outside the main imaging assembly.
   Pin borrowed encoded input through SKData/codec disposal; allocate one bounded
   BGRA result. Native cancellation remains the parent's process deadline/kill;
   managed validation and color-key loops observe cancellation directly.
   Use Microsoft System.IO.Hashing (MIT) for PNG CRC32, not a new handwritten
   checksum implementation; CRC detects malformed PNG, not authority/authenticity.
   Primary contracts: [PNG specification](https://www.w3.org/TR/png-3/),
   [SKData input ownership](https://learn.microsoft.com/en-us/dotnet/api/skiasharp.skdata.create),
   [System.IO.Hashing licensing](https://www.nuget.org/packages/System.IO.Hashing/10.0.0).
   Stage acceptance must include indexed/tRNS, RGBA, gray, interlace, asymmetric
   density, both color keys, malformed CRC/order, partial decode, cancellation and
   bounded process resources. New PNG implementation is not acceptance evidence.
   Implemented managed PNG admission and `SkiaPngRasterDecoder`, composed only in
   the existing one-shot stamp worker. System.IO.Hashing is pinned at 10.0.0;
   matching license/packaged notices are included with worker distribution.
   Focused format/verify, Release build (0 warnings/errors), 33 existing imaging/
   renderer/architecture regressions and migration-plan consistency pass. These
   existing regressions do not exercise the new PNG stamp contract/pixels/IPC.
3. **Существующие слои:** actual signature row ID, kind/actor/employee-for, page,
   X/Y/Zoom/Rotate и отдельный page rotation. Lazy per-page overlay, revision
   invalidation, source rights checks. Не открывать физический editing owner для
   signed source: текущий запрет переписывания любой подписанной страницы остаётся.
   Read assignment before code: use `fn_ШтампыНаИзображении` for existing rows,
   not the chooser's right-to-add function. Exact document origin/image read access
   is sufficient; do not require editable property fields. Request one one-based
   page and its `vwИзображенияДокументовСтраницы.УголПоворота`, default zero only
   when no rotation row exists. Metadata projection excludes image bytes; <=4096
   rows, real signature IDs, complete nullable DB geometry preserved until validated.
   Match every row against the exact B11 persisted signature revision before/after
   reading, including missing rows. Read one regular appearance by signature ID
   only on demand, <=8 MiB, between equal page reviews. Internal mark uses the
   separate client artwork, never an ordinary definition fallback. Capture rotation
   and appearance length in review equality; bytes remain immutable and private.
   No cache, mutation, full image editing owner or added schema objects. Deadline
   30 s, caller cancellation, common safe logs. TVF's historical NOLOCK remains a
   known read limitation, not proof of transactional consistency/commit authority.
   Source audit found `SetStampsOnImageModel` does not forward StampItem.Zoom to
   RawStamp. Retain Zoom as persisted data here; decide its display mapping only
   after completing the geometry/output audit, not by quietly discarding the value.
   Add tests after all stage logic/visual: read-only access, duplicates/missing rows,
   null geometry, wrong page/image, source/rotation/signature change, lazy bounded
   blobs, cancellation and no reuse of chooser permissions for existing overlays.
   Implemented `DocumentStampOverlayService` and `SqlDocumentStampOverlayReader`:
   metadata page/rotation and separate bounded regular appearance, with exact B11
   signature comparison. Existing layers require read access, never CanAdd/All fields.
   No WPF composition or pixel rendering is claimed. Focused format/verify, Release
   build (0 warnings/errors), four existing architecture tests and plan consistency
   pass; new SQL/service/GUI acceptance follows the complete B12 stage.
   Geometry assignment before implementation: follow `ImageModel.SetRawStamps`,
   `PageModel.GetStampRectangleOnOriginal` and `ReadWriteDrawExtensions.DrawStamps`.
   Restore source anchor from persisted rotated X/Y, derive integer rectangle size
   from the stamp's physical inches and original page X/Y DPI (swap physical axes
   for saved 90/270), then apply the original corner correction. Rotate the bitmap
   axes by the inverse saved page rotation inside that rectangle, and apply the
   server stamp angle about the legacy integer half-width/half-height center.
   Compose the current source-to-viewport transform only afterward. No temporary
   rotated bitmap, UI DIP coordinates or permanently changed page is necessary.
   Stamp Zoom remains in DB review/CAS but does not scale this legacy editor path:
   RawStamp has no Zoom and both preview/save DrawStamps use the same rectangle.
   PDF input uses the verified legacy size-dependent integer-DPI coordinate dimensions, not
   PDF points; caller must supply that explicit page space. Do not infer it from
   the current thumbnail size. Unknown DPI/invalid/overflow geometry fails.
   Implement a pure bitmap-edge affine layout plus a worker-local Skia compositor
   that borrows one opaque destination frame and sequential immutable stamp pixels.
   Clip in the destination, preserve straight alpha, limit layers/pixels, and dispose
   all pins/native objects on every exit. On failure the caller discards the partial
   destination. No new native engine, DB write, cache or UI dependency. Final acceptance
   covers 0/90/180/270, negative/server angle, odd dimensions, asymmetric DPI, PDF200,
   saved/current rotations independently, viewport crop/flip, layering and alpha.
   Implemented pure `StampGeometry.BitmapToPage` and portable `SkiaStampRasterizer`
   with borrowed buffers, scoped native ownership and source/destination alias rejection.
   Layout preserves integer legacy centers and explicitly ignores persisted Zoom for
   this verified editor path. No WPF composition or fidelity claim yet. Release
   build/format pass; new geometry/pixel coverage follows all stage logic.
   Composition transport assignment before code: distinct one-shot
   `--stamp-compose-v1-stdio`; bounded header followed by one opaque base BGRA frame,
   then exactly the declared number of per-layer headers/encoded payloads. Application
   supplies an owned cancellable asynchronous producer so only one encoded appearance
   is borrowed at a time; worker decodes/draws one layer before reading the next.
   <=4096 layers, <=8 MiB each, <=64 MiB total encoded transfer, <=4M base/source pixels,
   existing 512 MiB job and one-active/eight-wait admission. EOF is checked before
   any success output; partial frame is never published. Parent validates reply
   dimensions/length, output EOF and zero exit. Return a new frame without base-file
   cache evidence: DB overlay revision is not represented by the base file stamp.
   Input frame stays immutable/caller-owned through completion; new frame belongs
   to caller. Producer must honor cancellation and retain each yielded memory until
   enumeration advances; no DB work is performed in the worker. Existing source
   authority and final page-review comparison belong to the Application composition
   workflow, not this technical port. Streamed bytes/geometry never enter logs.
   Implemented `StampCompositionProtocol`, `StampCompositionHost`, strict private
   parent transport and `IStampPageCompositor` on the existing process artifact
   provider. Decode/composition now share one lifecycle/admission helper. No
   source clone on the parent write path; worker returns a new privately composed
   frame only after consuming exact input EOF. Release build and focused format
   pass. Application producer authority/final review, DSP artwork and WPF wiring
   remain unfinished, as does new compositor protocol/pixel/fault acceptance.
   Existing imaging/renderer/architecture regression suite: 33 PASS; focused
   format/verify and Release build: 0 warnings/errors. These do not constitute
   coverage of the newly introduced composition mode.
   Source-space assignment before code: attach optional validated `StampPageView`
   metadata to the same rendered frame/reply, not a separately reopened file probe.
   It contains legacy page pixel/DPI space and its exact current page-to-frame map.
   PDF uses the verified 200-DPI/24-inch rule with original SizeF conversion and
   integer truncation; map its integer grid back into actual PDF point extents before
   the existing crop/flip/rotation preview map. TIFF initially provides this only
   for orientation=1 with positive physical X/Y resolution; other orientation/WIC
   parity is not yet proven. Missing metadata does not disable ordinary page preview,
   but future stamp composition must reject it explicitly, never infer screen DPI.
   Validate optional metadata at each parent IPC boundary. Old replies with no
   metadata remain ordinary-preview compatible and cannot enable stamp placement.
   Implemented same-render `StampPageViewFactory` and optional page-frame/stdio
   metadata, checked by both archive and editing parent transports. It carries
   source page index and applied quarter-turns as well as the map; composition
   preserves that geometry but not file-only cache evidence. `StampGeometry.PdfPageSpace`
   now implements the audited size-dependent DPI rule. No view inference is needed.
   Release build/format pass; dedicated boundary/large-PDF/native-orientation corpus
   remains in the stage acceptance phase.
   Application composition assignment before code: the overlay service receives
   the already-authorized base frame for the captured image plus current viewer
   quarter-turns, validates its same-render page index/rotation/space, and reviews
   the entire page before/after native work. Feed the compositor an async iterator
   which reads each regular appearance through the exact-origin existing-stamp port
   and matches its real signature row/length. Avoid repeating a full page review
   for every blob (quadratic metadata work); final review rejects changed signatures,
   rotation and lengths. Same-length artwork races remain a documented read limitation.
   For kind101, read the original standalone `Resources/ДСП.bmp` as a bounded plain
   assembly asset through a separate port, without legacy ResX/System.Drawing code.
   Preserve file bytes/DPI; worker applies the verified white transparency key.
   Capture source path/submodule revision/SHA256 in documentation. No collection of
   decoded bitmaps or global cache. Empty pages need no worker, but all returned
   results omit base-only cache evidence. Do not publish stale/partial frames or
   treat successful rendering as a signature/save commit. WPF ownership/selection
   generation and actual feature wiring follow in the visual/composition phase.
   Implemented `DocumentStampOverlayService.ComposeAsync`: before/after full page
   review, same-render page/rotation validation, one-at-a-time encoded reads and
   strict compositor result shape/cache-evidence checks. `EmbeddedInternalMarkArtwork`
   reads the unchanged standalone BMP as a bounded plain assembly asset. Hash and
   source revision are in `src/DocView.Infrastructure/Assets/Stamps/README.md`.
   No legacy resource-manager/bitmap classes are referenced. Build and focused
   format/verify pass; SQL/native/GUI acceptance and WPF wiring remain pending.
4. **Placement/commit:** portable captured intent и предварительный слой без
   выдуманного DB ID. Dirty guard ведёт к реальному B13 receipt; пока его нет,
   исходный dirty draft не объявлять saved и stamp mutation не разрешать.
   После clean/current baseline использовать B11 guarded signature transaction,
   серверный stamp ACL и фактический receipt. Не давать выбрать другого actual actor.
   Выбранный рисунок должен оставаться тем, который пользователь подтвердил:
   перед записью проверять его точную версию/содержимое, а не только ID/длину.
   При изменении определения требуется обновлённое preview/решение; SQL2008R2
   ограничение HASHBYTES не позволяет считать произвольный image LOB одной функцией.
   Никакой автоматической повторной записи при неопределённом результате.
   Preparation assignment before code: create an Application-only placement draft
   containing current B11 baseline, selected regular definition (or explicit internal
   kind), immutable exact encoded appearance and decoded pixels/DPI. Ordinary choice
   uses the existing guarded catalog read, isolated decode, then a fresh definition/
   signature review. Internal choice requires actual image/write capability and no
   existing image kind101 before/after decoding the fixed artwork. Caller owns the
   finite cancellable task and replaces/discards stale draft references. No provisional
   signature ID, saved flag, SQL mutation, history record or inferred actual actor.
   Final commit must use the actual actor and the exact encoded draft bytes, recheck
   source/page rotation/definition under locks, and consume a real dirty-save receipt
   when applicable. Preparing the bitmap alone never satisfies those requirements.
   Implemented `DocumentStampPlacementService` for ordinary and internal previews:
   exact immutable source bytes, bounded isolated decode, refreshed selected
   definition/authority, no duplicate internal mark and no actual actor override.
   One owned cumulative deadline/cancellation and common safe logs. Release build/
   focused format pass; commit, dirty-save adapter, pointer/chooser UI and new
   native/service/GUI acceptance remain pending.
   Guarded write adapter assignment before code: separate `IDocumentStampPlacementStore`
   on the existing B11 SQL signature store; ordinary B11 Add must no longer provide
   an unguarded stamp insertion route. Reuse its single DataAccess transaction,
   serializable full source/signature/authority review and actual-row receipt.
   Inside that same transaction lock/read the page rotation and actual page count;
   reject a changed stored rotation or out-of-range page. For regular stamps hold
   the definition row while comparing exact varbinary content plus DATALENGTH (no
   truncated SQL2008 HASHBYTES), then re-evaluate the existing rights TVF and exact
   localized caption. DSP has no definition bytes, must still be unique per image.
   Only actual actor, Zoom100 and requested angle0 are admitted for initial placement;
   actual server-chosen rotation is read back, not overwritten. Preserve ordinary
   signed X/Y and current source triggers. No DDL, retry, image-file save or silent
   dirty confirmation. The eventual Application commit/GUI guard must require a
   clean/current source or real B13 save receipt before calling this port.
   Implemented the dedicated placement port and guarded SQL batch, retaining the
   existing actual-row receipt. Unguarded `SqlDocumentSignatureStore.AddAsync`
   denies kinds100/101; ordinary B11 signatures/removal use their existing paths.
   Whole immutable arrays are reused as binary parameters; sliced/custom memory
   has one bounded ADO-compatible copy. Build/format pass; this new SQL has not yet
   been executed on the stand. New transactional/fault tests follow all stage logic.
   Existing signature rules/service and architecture regression suite: 40 PASS.
   Static move audit also found `DocSignatureDALC.StampReplace/UpdateStampDSP`
   definitions but no C# callsites in this checkout. Do not invent a new move UI
   merely to expose those adapters; finish the actual editor undo/output route audit.
   Pointer assignment before code: share pure stamp geometry in Imaging.Contracts
   between the isolated compositor and portable placement state; it must not require
   PDFium/LibTiff/native loading in Presentation. Preserve the legacy float bitmap
   inch division before double page-DPI multiplication and integer truncation.
   Invert the same-render page-to-frame map, truncate source pointer coordinates,
   correct the top-left corner for quarter turns and clamp that corner (not the
   entire stamp) to the original page. This initial placement path admits a clean
   complete page, not an unsaved physical crop/flip. Zoom regions remain display
   transforms only. Retain the unclipped bitmap affine transform and signed DB X/Y.
   The portable state captures the prepared draft, page review and geometry; pointer
   motion performs no I/O, pixel copies, rerender or mutation. Explicit capture yields
   only an immutable proposal. Source/page/viewport changes invalidate that state.
   A temporary viewer rotation differing from stored rotation cannot authorize a
   write: its persistence/dirty-save route remains a separate unfinished gate.
   Final commit must recheck authority/clean reservation and guards independently.
   New corner, DPI, viewport, invalidation and GUI coverage follows full stage logic.
   Implemented shared `Imaging.Contracts/StampGeometry` and portable
   `DocumentStampPlacementViewModel`: source-space integer pointer mapping,
   legacy physical size/corner clamp, zero-I/O transient transform, one captured
   proposal and permanent invalidation. Temporary rotation different from the
   reviewed stored rotation cannot produce a proposal. This clean complete-page
   path does not implement dirty crop/flip saving, actual commit or WPF wiring.
   Focused format/verify and Release build pass without warnings/errors; 33 existing
   imaging/renderer/architecture regressions pass. No new pointer/GUI acceptance yet.
   Clean-source commit assignment before code: Application's public commit workflow
   uses the shared image-owner registry, not a momentary Presentation IsDirty check.
   Reserve one image ID before deciding whether an editor exists. Reject competing
   openings/close/placement while the finite owned operation runs. An existing
   owner's typed queue executes the actual stamp operation after earlier edits and
   only if its graph is clean and captured origin/property baseline still matches;
   keep the queue until the DB outcome is observed. No editing owner is opened just
   to stamp a signed image. Registry retains opening waiter ownership during review.
   Fresh page/signature review precedes the dedicated guarded provider call. Validate
   actual receipt, including server-selected angle rather than requested zero.
   Confirmed receipts survive late cancellation/cleanup. Unknown outcome freezes
   the old editor and blocks repeat placement/new editing for that image until an
   explicit fresh signing review is acknowledged; no auto retry. Dirty refusal
   retains the graph and requires real B13 save, never a boolean saved flag.
   Bound active registry reservations to eight, include queue/DB waits in 30 seconds,
   drain them during registry shutdown, and log only safe IDs/outcome/duration.
   No callbacks/UI objects enter public editing requests; the internal typed stamp
   request holds its known Application executor and captured proposal only.
   Implemented `DocumentStampCommitService` and registry/session stamp partials:
   bounded image reservations, queue-owned clean check through actual guarded write,
   explicit dirty refusal, verified server receipt and uncertainty quarantine with
   fresh-review acknowledgement. Ordinary B11 Add now denies stamp kinds at both
   Application and SQL boundaries. Queue cancellation drains accepted work: the
   30-second cancellation deadline is not a hard process-return deadline when an
   earlier finite editing request or owned artifact cleanup is still completing.
   Build/format and existing regressions are validation of integration only; new
   transactional, queue/open/close races and finite GUI tests follow stage logic.
   Release build: 0 warnings/errors; focused format/verify and plan consistency
   pass; 40 existing signature rules/service and architecture tests pass. New stamp
   SQL has not been run, and reservation race/fault acceptance remains pending.
   Viewer integration assignment before code: B10 full-page and visible-thumbnail
   paths must compose fresh DB layers after obtaining the authorized base TIFF/PDF
   rendition. Keep base pixels in the existing bounded caches, then re-read current
   signatures/rotation and compose selected-page layers for each visible request.
   Never put the composed frame into a file-revision-only cache: stamp definitions
   and signatures can change independently of image metadata. A cached base is not
   a cached stamp layer; exact-image metadata/rotation checks bracket composition.
   Thumbnail prefetch may prepare only its base rendition, not unseen DB artwork.
   Share the optional Application overlay composer through DocumentSessionRegistry;
   desktop SQL composition supplies it, existing no-overlay simulators stay explicit.
   Preserve the 30-second cumulative visible request cancellation budget, sequential
   thumbnail requests and isolated bounded native composition. Same-length artwork
   changes during a single read remain the already documented read limitation;
   no additional composed-pixel staleness is introduced across requests.
   Implemented `DocumentStampPageComposer` and optional catalog/session overlay port;
   the SQL desktop root supplies it through the shared lazy runtime. Full-page
   rendering composes after its base cache path inside the same request deadline.
   Thumbnail cache/prefetch retains source pixels only, with fresh overlays on
   visible requests. Captured stored rotation is compared even on stamp-free pages,
   preventing a base/composition rotation race. SQL/native/GUI/performance acceptance
   of this newly connected path remains pending; source-only existing tests do not
   establish DB-layer display parity.
   Release build: 0 warnings/errors; 39 existing content/cache/architecture tests
   pass. New DB-layer races/pixels/performance and finite GUI remain stage acceptance.
   History integration assignment before code (DIV-077): B11 replay must not call
   ordinary Add for kinds100/101 now that those bypasses are closed. Provide an
   explicit stamp-history restore port backed by the same clean-source registry
   reservation and guarded transaction. Re-read current authorized definition/bytes
   and page rotation, retain historical Page/X/Y/Zoom and requested angle as input;
   server triggers still own actual new angle/identity/date. No image decode needed
   merely to replay known geometry. History fingerprints/source review remain CAS
   gates; no messages/read marks/work removal. Unknown result must signal uncertain
   history and require reconciliation, not look like a rejected no-op. Composition
   must provide this port before stamp history restore is enabled in the WPF host.
   Runtime wiring assignment: compose one lazy B12 worker/artifact provider and one
   image-owner registry in the desktop root; share them between history restoration
   and future editor/stamp views. Constructors perform no source reads or native
   startup. Route history through the dedicated restorer now; do not leave a broken
   ordinary Add fallback. Main-window async shutdown drains history first, registry
   second and worker provider last. Future editable views must resolve dirty owners
   before starting shutdown; runtime disposal itself never implies discard approval.
   This is dependency/lifetime wiring, not the postponed visual-layout phase.
   Implemented the dedicated restore port and B11 history routing. The desktop
   root now supplies the shared lazy `DocumentEditingRuntime`, disposed after owned
   history work. Initial and restored stamps use the same finite reservation/CAS;
   restored geometry has an explicit provider guard mode, preserving actual server
   trigger results. No new native decode, global pixel cache or GUI layout was added.
   Release build is clean; 52 existing signature/history/architecture regressions
   pass. New stamp history SQL/GUI acceptance remains deferred.
5. **Move/remove/output:** закончить source audit; CAS по реальным строкам и
   authority, одна транзакция для выбранного действия, штатные server restrictions.
   Внешний DB overlay и выбранный Burn/Remove при экспорте — разные действия;
   viewer visibility не удаляет DB stamp. История не подменяет реальную мутацию.
6. **MVVM/visual → stage tests/GUI:** recognizable chooser/placement/ДСП,
   finite deadlines, unexpected-dialog supervisor; реальные права и trigger receipts
   на стенде, source/SQL2008R2 compatibility отдельно от simulated contracts.
   Whole-action state assignment before code: a portable owning ViewModel captures
   one actual image/page/frame and drives read review -> ordinary chooser (or DSP
   preparation) -> pointer interaction -> guarded commit. Interaction ports own and
   dismiss their UI on cancellation; no DB/native work in window callbacks. The
   captured target cannot silently retarget after a view change. No global history
   lease is held while the user chooses; acquire it immediately before commit, then
   record a confirmed receipt before notifications/any further await. Unknown outcome
   marks history uncertain; a dirty refusal requests real B13 save without resetting
   the draft. A confirmed write survives late cancellation/selection change and
   requests refresh for the original document. Parent invalidation cancels pending
   interactions and disposal drains the owned command. No auto retry or fresh visual
   draft after conflict; no actor override, placeholder ID or save confirmation.
   Confirmed initial placement enters common history under DIV-100, distinct from
   the legacy product's button-release-only completion event. Implemented portable
   `DocumentStampWorkflowViewModel` and cancellable interaction ports: exact target
   checks, chooser/DSP preparation, pointer proposal, shared-history exclusion only
   around commit, actual receipt retention and explicit dirty/unknown outcomes.
   Parent invalidation cancels prompts; late committed results still enter history
   and refresh the original document. Terminal state releases the borrowed frame.
   Actual WPF chooser/pointer interaction adapters remain in the visual phase.
   Before entering pointer mode, reload only the captured visible page through the
   complete content pipeline, then compare its page review to the chosen baseline.
   A frame captured before the chooser may contain obsolete DB layers even though
   image-file metadata is unchanged. Do not overlay fresh stamps onto that already
   composed frame or silently switch target identity; placement uses the refreshed
   frame's exact map, preserving the same origin/image/page and stored rotation.
   Release build: 0 warnings/errors; 33 existing MVVM/history/architecture tests
   pass. New end-to-end stamp, cancellation/receipt race and GUI cases remain in
   whole-stage acceptance after the remaining B12 logic and visual adapters.
   Chooser state assignment before code: portable ViewModel loads metadata only
   on explicit activation, retains disabled definitions/required-signature text,
   and decodes only the currently selected allowed definition. One owned latest
   request cancels superseded selection; source invalidation/close retire all late
   results. Accept is enabled only for the current prepared draft and returns that
   draft, never a DB write or dirty-save success. Cancel returns no selection.
   Use owned MVVM commands and awaited selection API, finite Application deadlines,
   safe logs, no timer, WPF/native objects or all-definition bitmap preload.
   Actual WPF layout is added after the remaining B12 logic; test rapid selection,
   stale authority, disabled rows, failed decode and close/unexpected-dialog states
   in the final stage test/GUI pass.
   Implemented `DocumentStampChoiceViewModel`: explicit metadata activation, selected-only
   preview, captured-generation guards, cancelled source/close reads, disabled choices,
   accept/cancel commands and transferred accepted draft retained after disposal.
   WPF layout/activation is not wired yet. Focused format and Release build pass
   without warnings/errors; new chooser race/GUI tests remain in whole-stage acceptance.

## Сквозные ограничения и приёмка

Общий ILogger/redaction, IDs/outcome/duration только; captions, требуемые подписи,
рисунки и opaque revisions не логировать. Read workflow отменяемый, deadline 30 s,
задача принадлежит вызывающему UI/Application. Store использует DataAccess, ADO.NET
и Dapper, параметризованный SQL2008R2; никаких DDL/schema-check/build hooks.

После всей логики/визуала B12 проверить: allowed/disabled choices, истёкшие права,
пересмотр во время чтения, отмену/timeout, oversized/malformed bitmap, ДСП duplicate,
server-selected angle/actual row, signed-source placement без physical rewrite,
crop/rotation/asymmetric DPI/PDF200 mapping, dirty save failure, move conflicts,
удаление/поздние подписи, отсутствие утечки данных и конечное завершение GUI.

## Проверка pointer GUI (04.10.2026)

WPF chooser и pointer подключены; текущие результаты заменяют исторические
пометки «не подключено» выше. `tools/Test-DocViewStamps.ps1` прошёл пять проверок
на синтетическом PDF: Escape без записи и без потери страницы, фактическая запись
ДСП, undo/redo с новым ID и прежней геометрией, удаление через панель подписей,
завершение приложения/worker. AutomationPeer делает transient Grid доступным UIA;
Window PreviewKeyDown сначала отменяет размещение, затем общий документный запрос
только при отсутствии размещения. DB/API/права и формат штампа не изменены.
Архивный файл неизменен; исходные триггеры работают; cleanup удаляет только новые
DSP fixture rows. Каталожные штампы, physical export и production parity отдельно.
Подробные границы: [acceptance ledger](document-editor-acceptance.md).

Follow-up: `-RegularCatalog` passed six supervised checks in ~46 seconds:
actual selected-only chooser/artwork, pointer Escape without write, original-trigger
SQL receipt with actual stamp ID/angle, undo/redo with a new signature identity,
actor-owned removal, catalog-ACL revocation after pointer capture (observed Denied,
no new signature), and real application/worker shutdown. Parent cleanup verified
zero remaining signatures, restored the synthetic ACL and unchanged source hash.
The named reusable stand catalog fixture is retained; its insertion is simulation
setup, not catalog-administration parity. Two earlier harness failures were UIA
owner nesting/text-vs-row selection, and a later one attempted to reuse an existing
screenshot filename; none is counted as a passing workflow. Artifacts:
`%TEMP%/docview-stamps-ui-f1caf946bb1f4e31933c10c8bf840150`.
