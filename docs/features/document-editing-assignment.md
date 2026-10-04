# B12.01/.02 — рабочая копия, страницы, история и дополнительные объекты

Обязательное дополнение [полного плана](../migration-agent-plan.md#17-b12--редактирование-страниц-undo-и-аннотации).
Перед ним выполнены B11 StandVerified и B13.01/a
[save phase design](../adr/0007-document-save-protocol.md). Реальная server save
реализация остаётся B13; file preparation/reopen редактора выполняется на своей
рабочей копии, не на сохранённом файле архива.
Состояние 03.10.2026: source page/undo/coordinate paths прочитаны; Domain graph/
geometry, Application access recheck и owned operation session добавлены и собираются.
`DocumentEditingSession` принимает только typed requests, выполняет Domain batch
в одном consumer и удерживает leases graph/history; factory повторно проверяет
baseline после source preparation. Concrete `ProcessEditingArtifactProvider`
и private preparation/cleanup hosts добавлены и собираются: copy/hash, native
metadata batches, original geometry facts и owned lease budgets. WPF composition
пока не подключён. `DocumentEditingOwnerRegistry` добавлен: один
owner на image ID, exact-origin sharing и conditional close в mutation queue.
Native writing, аннотации, UI/tests пока
не приняты; эти файлы сами по себе не являются готовым редактором.
Следующий portable slice добавлен: `DocumentEditingHostService` сериализует
view lifetime/reviews, `DocumentEditorViewModel` содержит typed commands и window-local
selection, общий versioned stream state не зависит от WPF. Metadata indexing
ограничено одним cancellable slot на view и выполняется вне UI. Concrete bounded
native renderer добавлен: owner queue, exact graph revision, source crop/flip/rotation,
single isolated worker, read lease и post-decode authority recheck. Он собирается;
Core active-frame hookup добавлен: одна cancellable slot на View, current owner
publication gate против stale frames, reuse metadata indexes для того же graph.
Эта часть собирается; native writer и WPF composition pending; signing dirty draft честно
отказывает до B13, успешный discard не объявляется save.

## Проверенная логика B12.01

Дополнение пользователя: [GPU-слой Skia с CPU fallback](skia-gpu-rendering-assignment.md)
входит в B12 до его приёмки и перехода к B13.

Актуальная карта contracts/scope перед WPF:
[logic inventory 04.10.2026](document-editing-logic-inventory.md).
Подключение WPF и конечных owned окон:
[visual assignment](document-editor-wpf-assignment.md).
Исторические foundation-status paragraphs ниже не заменяют эту карту/реестр;
их build-only validation не означает приёмку B12.

Локальные JPEG/PNG/BMP: [задание импорта](document-raster-import-assignment.md)
с decoder paths, source/output boundary и отдельной конверсией при сохранении.
Событийная lazy загрузка active page/visible rows:
[viewport coordinator assignment](document-editor-viewport-assignment.md).
Навигация по текущему included order:
[navigation assignment](document-editor-navigation-assignment.md).
Масштаб/physical density/viewport coordinate mapping:
[display assignment](document-editor-display-assignment.md).
Пакет параметров одной рабочей копии:
[output options assignment](document-editor-output-options-assignment.md).
Явное Gray/BW исходной PDF-страницы: [native monochrome задание](document-pdf-monochrome-assignment.md)
с legacy grid, layer ownership и предупреждением о растеризации.
TIFF → PDF из native rows: [задание conversion](document-tiff-pdf-assignment.md)
с явными границами original Wang/metadata/profile capabilities.
PDF → TIFF из legacy native grid: [задание conversion](document-pdf-tiff-assignment.md)
с отдельными поддерживаемыми заметками и общей bounded raster/tile ownership.

Следующий portable logic hookup до visual: добавить наблюдаемый
PrepareOutputCommand в общий DocumentEditorViewModel, захватывающий текущий graph
revision и вызывающий существующий PrepareEditingOutput через ту же owned queue.
Доступность использует cached included-page index; без native/IO/DB в ViewModel.
Сохранять только borrowed opaque EditingPreparedOutput, не lease/path; Application
остаётся владельцем cleanup. Getter проверяет projected state и subscription.Current
revision/availability/close до delayed projection. Новый prepare очищает прежнее
display evidence; edit/late result/freeze/close не объявляются успешным prepare.
Показывать safe отдельный статус «файл подготовлен, в архиве ещё не сохранён»;
никакого dirty reset, B13 save или дополнительного permission из descriptor.
Таск зарегистрирован в общих AsyncUiCommand lifetime/cancel/drain; после всей
logic/visual проверить multi-view late preparation, graph invalidation, errors/
cancel/timeout/empty selection и finite GUI prepare→discard/close.

Portable preparation hookup реализован: PrepareOutputCommand входит в общий
command lifecycle; borrowed evidence проверяет projected/current publication и
очищается перед prepare или при revision/freeze/close. Отдельный safe статус
не объявляет B13 save и не очищает dirty. Focused format/verify, Release 0 warnings/
errors и 4 existing ArchitectureTests PASS (19 ms). WPF wiring и новые multi-view/
prepared-race/native/GUI cases остаются в final stage acceptance.

Baseline cda8bc4, `Kesco.Lib.Win.DocumentImageEditor`, CP1251:

| Источник | Поведение и modern контракт |
| --- | --- |
| `ImageModel.PagesAll/PagesChosen/GetSortedPages`, `DeletePage/RestorePage`, строки 1258–1399 | Delete исключает из выбранных для вывода, не уничтожает исходную страницу; restore возвращает её. Можно временно удалить все страницы; сохранение с нулём запрещает SQL/save validation. Current order отличается от initial source index |
| `PageModel.SwapWithNextPageModel`, `UndoPageShift` | Перестановка двух текущих positions, стабильные initial page identities; undo/redo того же действия |
| `ImageModel.AddExtraImageModelManually`, строки 957–1033; `UndoExtraModelAdd` | Вставка выбранных source pages перед выбранной страницей либо в конец; порядок остальных сохраняется. Imported source имеет отдельного resource owner |
| `PageModel.RotateR/RotateL/FlipX/FlipY/GetRotateFlipType`, строки 368–383/426–443 | Clockwise quarter turns modulo 4 и отдельные flips исходных осей; physical edit не равен B10 view rotation. Комбинация эквивалентна original-axis flips до rotation |
| `PageModel.GetInnerSelectionRectangle`, строки 606–674; `SetCropRectangle/TrySetCropRectangleDirectly`, 769–792 | Crop хранится в исходных координатах, selection обратным преобразованием переводится из viewport. Bounds bug исправляется DIV-082; никаких повторных transforms при save |
| `PageModel` constructors, 264–314 | TIFF имеет original pixel extent + независимые DPI X/Y; PDF имеет size в points, legacy переводит его в raster pixels при configured PDF resolution. Modern PDF editing хранит native points, не теряет text/resources из-за preview resolution |
| `DocumentImageEditorControl.Undo/Redo/RegisterUndoObject`, 2323–2435 | Whole operation history; new operation очищает redo; register/read/render не должны владеть bitmap copies или WPF controls |
| `DocumentImageEditorControl.DeleteSelectedPages`, 2532–2581 | Пакетное исключение страниц — один undo; выбирается доступная соседняя страница, возможен empty current view |
| `ReadWriteDrawExtensions.CureTiffTagProblems/WriteNotMergedTiffPageModelToTiffDirectory/WritePageModelToTiffDirectory/GetImageModelTiffBytes`, 2081–2230 | Полный writer branch прочитан: source materializes full-page RGBA + RGB + scanline buffers и весь output MemoryStream; tag error меняет Keep на Burn. Без изменений/mark возвращает исходные bytes, ноль выбранных страниц возвращает null. Modern writer обязан сохранить explicit Keep/unsupported policy DIV-084, row/tile ownership и нулевой-output validation, не переносить silent fallback/whole-file buffers |
| `ImageModel.HasBeenModified`, 127; `SaveFile`, 836–866 | Dirty также включает output format/color. View selection/zoom сами по себе не save mutation. No synchronous SaveFile/GC-finalizer waits в новой UI |
| `DocControlImageEditor.OptionalImageModelAction/SaveChangesOfImageModelIfItIsDBDocument`, 93–181 | Source UI запрещает physical edit при любой image signature (включая 101); signed rotation имеет отдельный DB page-rotation путь. Cached identity должна совпадать перед save |

Source `sp_ИзображенияДокументов_InsUpd` дополнительно запрещает изменение image
при более поздней form signature. Protected flag сам по себе не заменяет текущие
permissions: проверять origin/write capability и server signature facts. Нельзя
снимать подпись/защиту ради редактирования. Kind 101 исключён из одного server
predicate, но source client image-edit lock всё равно запрещает его destructive edit.

## Архитектура и порядок всей логики

1. **Domain page model:** stable page ID + opaque source-artifact ID + initial
   zero-based page index, coordinate space/extent/DPI, original crop, quarter turns,
   original-axis flips, retained/deleted flag и current order. Никаких paths,
   streams, WPF/System.Drawing/native images. Separate active-page/selection state;
   его изменение не помечает файл dirty.
2. **Domain operations/history:** rotate/flip/crop/uncrop/delete/restore/reorder/
   insert, один delta action на пользовательскую операцию; new action clears redo.
   Bounded metadata-only history (DIV-081), не full bitmap/snapshot каждого файла.
   Delete-all остаётся обратимым состоянием, output validation отдельно запрещает
   нулевой page count. Dirty checkpoint не зависит от сохранённых bitmap objects.
3. **Geometry:** TIFF pixels + independent DPI; PDF points (72/inch). WPF DIP,
   viewport scale/scroll — ответственность Presentation. Crop/overlays переводятся
   в source space ровно один раз через inverse transform; right/bottom bounds
   обязательны. После нечётного rotation physical axes/DPI меняются местами.
   Native writer должен подтвердить этот metadata/fidelity контракт, не только
   отрисовать похожий preview.
4. **Application editing owner:** captured origin/document/image/full source
   revision + cancellable staging lease. Recheck permission/signature facts до
   accepted destructive action/save. Shared session registry не передаёт запись
   двум независимым владельцам того же underlying draft. One owned operation queue,
   no timers/fire-and-forget; close/save/mutation drain и errors наблюдаются.
   Начальный queue budget — 8 ожидающих операций плюс одна выполняемая. Полная
   очередь отклоняет новое действие явно, не порождает неограниченные producer
   tasks. Domain mutation выполняется одним owned consumer вне UI; cancellation
   до apply не меняет graph, после apply возвращается фактический Applied даже
   если cancellation наступила во время освобождения больше не нужного lease.
   Максимум 16 source artifacts (initial + imports), включая удержанные redo;
   это resource bound DIV-081. Read snapshots не дают permission; revoked/conflict
   permanently freezes этот baseline, оставляя discard/просмотр состояния.
   Source provider передаёт lease только при успешной bounded inspection. Editor
   factory повторно проверяет baseline после подготовки и освобождает собственный
   artifact при любой ошибке. Close отменяет зависимости, наблюдает consumer,
   завершает каждый принятый request и затем освобождает все свои leases; каждый
   lease adapter обязан иметь конечный cleanup deadline. Никакого fake Save port
   или reset-dirty после temp generation.
   `DocumentEditingOwnerRegistry` — один Application-lifetime owner на DB image ID
   (максимум 8). Exact origin и вся image revision должны совпадать для совместного
   заимствования; другое окно не объединяет полномочия и не создаёт второй draft.
   Published owner удерживается до явного close от portable editor host, а не
   случайного Dispose одного WPF View. Если все ожидавшие opening отменили его до
   публикации, registry отменяет preparation и наблюдает teardown. Opening/retiring
   Tasks имеют владельца; registry gate никогда не удерживается на dependency IO.
   Close получает captured graph revision + explicit discard choice, сравнивает
   их в той же operation queue и не теряет изменения, принятые во время review.
   Default registry shutdown не удаляет dirty drafts; UI host должен сначала
   выполнить save/discard/cancel. Shared host/View lifetime и render subscriptions
   ещё требуют Core composition, не считаются готовыми только по registry class.
5. **Infrastructure/source resources:** immutable file snapshot/working lease,
   trusted root/opaque artifact IDs; initial source никогда не изменяется edit
   command. Imported sources удерживаются пока нужны graph/undo/redo/preparation;
   history eviction/discard/confirmed save releases только свои ресурсы. Подписанный
   current image разрешает лишь view/специальный server virtual-rotation capability,
   не raster rewrite. Invalidated origin скрывает pixels, dirty draft сохраняет
   отдельный owner до разрешения save/discard/cancel.
6. **Imaging worker:** extend selected PDFiumCore/LibTiff pipeline отдельными
   inspection/render/preparation commands; metadata pages/frames читаются лениво,
   preview thumbnail work ограничен viewport. File output — streaming/page-wise,
   bounded strips/buffers, cancellation kills only owned worker, incomplete own
   output cleaned. PDF content transforms сохраняют text/resources; не выдавать
   bitmap-only conversion за эквивалентный PDF editor.
   Первый concrete preparation slice — private `--prepare-stdio`: worker копирует
   source read-only с одним 128 KiB buffer, считает SHA-256 и читает только page
   headers, передавая metadata batches по 128 страниц и финальный Ready receipt.
   Original TIFF orientation/raw resolution/unit и PDF rotation/MediaBox/CropBox
   остаются техническими facts adapter, чтобы future writer не применял
   normalization дважды. Отсутствующая raster density — unknown, а не выдуманные
   96/300 DPI; Domain geometry допускает отсутствующую density и меняет оси вместе
   с присутствующими значениями. Page crop всегда в native top-left space.
   `FPDF_GetPageWidthF/HeightF` уже учитывают native page rotation, поэтому private
   inspector отдельно сохраняет original boxes/rotation. Contract проверен по
   installed PDFiumCore XML и [официальному PDFium API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdfview.h),
   [boxes API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_transformpage.h).
   Correction before the native writer slice: GetMediaBox/GetCropBox inspect the
   selected page dictionary, not inherited boxes (verified PDFium implementation).
   Retain their presence/absence separately and capture the effective intersection
   through FPDF_GetPageBoundingBox. Its inherited/default native semantics are
   authoritative for normalized extents; do not reject an otherwise valid page
   solely because MediaBox is inherited, or synthesize a direct MediaBox. Worker
   transport requires a valid effective box plus finite positive native dimensions.
   Annotation normalization uses that effective box and exact captured rotation;
   reinspection must confirm both effective geometry and direct-box presence.
   Direct box values may be reversed/empty while the native page has valid effective
   dimensions (PDFium normalizes/falls back internally). Retain those raw finite
   dictionary values without normalizing/rejecting them; require positive extents
   only for the effective box. This preserves unchanged entries and avoids treating
   a valid native page as corrupt solely because a direct box uses that form.
   [Effective bounds API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdfview.h),
   [native direct-box implementation](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/fpdfsdk/fpdf_transformpage.cpp).
   Первичный adapter поддерживает TIFF/PDF sources; client raster imports остаются
   явно pending до WIC/native adapter, без fake successful conversion.
   Worker caps: source до 1 GiB, graph до 100000 pages (TIFF текущий directory API
   до 32767), metadata reply до 128 KiB. Один active preparation + 8 ожидающих;
   provider удерживает максимум 64 file identities (включая failed partial cleanup),
   session — 16 artifacts. Retained private files до 4 GiB + один ограниченный
   partial preparation. Закрытие провайдера дожидается initial cleanup task перед
   одним повтором удаления и не удаляет user originals или directory trees.
   Private source copy
   сохраняет все bytes/tags, но metadata inspection не доказывает возможности
   annotation rewrite/PDF text-preserving save; эти acceptance gates остаются.
   Следующий render slice: bounded `RenderEditingPage` проходит ту же owner queue,
   проверяет exact graph revision/page identity и permission до/после decode.
   `IEditingArtifactRenderer` принимает только borrowed lease + native page intent;
   adapter сам разрешает GUID в private path. Renderer admission 1 active + 8
   waiting для всего provider, lease cleanup сначала cancel/drain своих readers.
   Extend `PageRequest` optional native crop/flips: TIFF source strips/tiles
   выбираются только в raw ROI с учётом исходной orientation, PDFium рисует native
   crop в bounded bitmap с viewport offset, затем physical flips/quarter turns.
   Этот display raster не является file output/conversion. TIFF unknown annotations
   и interactive PDF forms пока дают explicit unsupported до B12.02 renderer,
   не success с потерянными overlays. PDF device-coordinate rounding относится
   только к preview pixels, исходный crop в points не меняется. Selected native
   API offset/size/annotation contract проверен по
   [PDFium fpdfview.h](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdfview.h).
   One-shot `--render-once-stdio` требует bounded frame и actual zero exit;
   cancellation kills only owned worker. Shared state notifications не удерживают
   pixels. Core загружает only active/visible page и отклоняет frame другой graph
   revision, закрытого owner либо отозванного baseline. Native writing, color
   conversion fidelity и full annotation editing остаются отдельными acceptance
   gates, не выводятся из похожего preview.
7. **B12.02 перед implementation:** прочитать полные `TiffAnnotationItem`,
   `DocumentImageTiffAnnotationsModel`, `TiffAnnotationsExtensions`, OIAN/AN/LOGFONT,
   `StampModel`, `PdfAnnotationsExtensions`, relevant ReadWriteDrawExtensions и
   DB stamp/DSP geometry paths. Составить versioned block/encoding/ownership map,
   known/unknown block passthrough и keep/burn/remove policy. Author visibility
   не означает разрешение физического удаления. No silent unsupported conversion.
   Source block/encoding/policy assignment:
   [Document annotations assignment](document-annotations-assignment.md).
8. **Dirty guard/save seam:** B10 `IContentTransitionGuard` + B11
   `ISignatureDocumentPreparation` передаются настоящему edit owner. Save/discard/
   cancel для смены документа/варианта/закрытия, external update conflict сохраняет
   draft. До B13 receipt подтверждённого save ни temp generation, ни browser
   navigation не считаются сохранением; save capability explicitly unavailable.
9. **Core MVVM:** portable editor state/commands/history/validation/busy/progress,
   selection/page list and invalidation version. WPF только section layout,
   bindings/input coordinate translation/window/frame lifetime. No provider/codec
   calls в событиях мыши. Independent preview и physical edit transforms различны.
   Следующий implementation slice: `DocumentEditingNotifications` выдаёт максимум
   16 view subscriptions, по одному latest snapshot + monotonic version в каждой;
   graph mutations не теряются, coalescing применяется только к view state. Version
   одинаков для command receipt и notification, чтобы delayed observer не заменял
   более свежий результат. Закрытие завершает все subscriptions, без UI callbacks
   из Application. `DocumentEditingHostService` в Core сериализует attach/leave/
   signature preparation/shutdown через одну owned очередь (16 waiting slots).
   View leases заимствуют общий owner; последний leave проходит conditional close
   с captured revision и save/discard/cancel. Уход одного из нескольких Views
   оставляет черновик остальным. Dispose без пользовательского discard отказывает
   dirty/unknown state. Save choice до настоящего B13 receipt возвращает отказ,
   не очищает dirty. Signature preparation не подписывает dirty image и не
   подменяет ForceSave удалением черновика. `DocumentEditorViewModel` владеет
   selection/active-page, typed portable commands, version checks и observed
   subscription pump; Page metadata не требует eager row/bitmap creation. Host
   и ViewModel вызываются на serialized presentation context; их owned consumers
   возвращаются в этот context, не требуют WPF Dispatcher/CommandManager. Concrete
   renderer и WPF composition остаются отдельными следующими logic/visual slices.
   Active-frame hookup specification before implementation: `LoadActivePageAsync`
   принимает только captured stable page + graph revision + bounded requested
   dimensions, проходит одну owned latest-operation slot и общую Application
   очередь. View ожидает каждый task; никаких auto fire-and-forget reloads из
   PropertyChanged. Selection/mutation/availability freeze/close очищают pixels.
   Subscription предоставляет только immutable published state под коротким lock:
   callback сверяет current owner graph/availability даже до завершения delayed
   ViewModel projection. Поздний render не восстанавливает pixels другой page,
   старой graph revision или закрытого owner. Non-mutating publications повторно
   используют metadata index того же immutable graph, без O(pages) rebuild на
   каждый click. Return frame ограничен shared worker budget; это не B12 cache
   acceptance, save receipt или готовый annotation/color preview.
   Реализован portable active-frame slice и current publication gate; Release
   build/format проверены; existing compiled architecture regression — 4 PASS. Он выполняется
   отдельно от ещё отложенных новых B12 tests. Следующая required logic область —
   B12.02 typed overlay decoding/policy/history и native output/import fidelity;
   не переходить к визуалу или объявлять полный редактор по одному rendered frame.
   Следующий foundation increment добавлен: strict typed Wang reader/targeted
   writer, Domain lazy annotation store/common history, revision/current-author
   Application operations и selected-page metadata worker/transport/provider.
   Native inspection не заменяет полной overlay отрисовки/output fidelity; её
   explicit opaque boundaries и оставшиеся задачи перечислены в annotations assignment.
   Next native PDF output primitive before implementation: retain the approved
   PDFiumCore adapter, serialize a borrowed native document through FPDF_FILEWRITE
   into a caller-owned exclusive private stream, not a document MemoryStream.
   Root the callback for the complete synchronous native save; never allow a
   managed exception to cross its ABI. Observe cancellation between at most
   128 KiB borrowed native-memory writes and an explicit output-byte limit before
   writing; propagate the captured failure after native return. This work runs
   only inside the externally supervised native worker, never on WPF. No clock,
   provider access, diagnostic content or archive/source overwrite belongs to
   the primitive. Caller owns cleanup/closed-stream independent reopen and any
   later prepared-artifact receipt; native save alone is not server persistence.
   Page-level orchestration still has to preserve text/resources/AP and validate
   formats/color/stamps. In particular FPDFPage_TransformAnnots transforms Rect
   only (AP has a native TODO), so never treat it as complete appearance rotation/
   mirror support. Keep source annotation resources or explicitly refuse unsupported
   transforms; no silent flattening/rasterization. Stage tests after logic/visual
   must cover callback fault/cancel/size limits, actual output reopen and unchanged
   sources. References:
   [PDFium save API](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_save.h),
   [annotation transform implementation](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/fpdfsdk/fpdf_editpage.cpp).
   Native page-edit primitive before implementation: work only on a caller-owned
   isolated single-page copy, never shared source/native documents. Verify its
   dimensions/effective bounds/rotation against the prepared source. Crop maps
   back to original native user space and changes output MediaBox/CropBox to the
   cropped physical page (source AddPdfSimplePageToPdf changes MediaBox); quarter-turn changes
   the page rotation, preserving native content/AP/resources without rasterization.
   For mirror with zero retained annotation layers only, normalize original native
   rotation/crop to a canonical bottom-left box with one affine content transform
   and output-space clip, then apply the requested page rotation. Temporary
   single-page ownership prevents the PDFium pattern-matrix update from affecting
   another page sharing those resources. Annotated mirror remains explicitly
   unsupported until complete AP handling; never call Rect-only TransformAnnots as
   a replacement. Unchanged crop/rotation leave source entry semantics untouched.
   Accept native single-precision coordinate limits, retaining fractional point
   semantics in Domain; independently check resulting native dimensions after apply.
   The primitive owns its loaded page/FS_MATRIX/FS_RECTF only, borrows the temporary
   document, and provides no file or persistence receipt. Its enclosing writer
   remains responsible for source hash, rights, stamp/output policy and reopen.
   PDF-only document preparation slice before implementation: immutable private
   source descriptors (<=16, exact SHA-256/bytes/page count) and included output
   pages (<=100000), no Domain/native/UI handles in the worker plan. Reserve the
   exclusive private output in the enclosing provider before dispatch. Hold source
   read guards, verify hashes with one 128 KiB buffer, then import each requested
   PDF page into its isolated one-page copy. Explicit ordinal removal validates
   identities before descending native deletion; output Remove clears all layers,
   Keep preserves untouched ones. Modified/new appearance and Burn remain explicit
   unsupported until their complete adapter is available, except explicit Remove
   can exclude all modified/new/source layers. Interactive forms and signed/encrypted
   source rewrites are unsupported, never automatically stripped (DIV-088).
   A byte-identical single-source unchanged passthrough may preserve those objects;
   it grants no current permission and is not a server save. Empty output is invalid.
   Apply native page edits, import into final PDF, close all native output handles,
   flush/close the exclusive output stream, independently reopen/hash and check
   count, ordered dimensions and retained-layer counts before a prepared receipt.
   Output <=1 GiB by default, configurable bounded maximum <=4 GiB; no full-file
   byte array, no source/archive overwrite, no generated database IDs. A failed
   private output remains registered for the provider's finite cleanup process;
   the native primitive must not delete an arbitrary pathname or conceal a partial
   failure. The later IPC/provider/Application hookup still owns deadlines, source
   leases, current authority, stamp policies and acceptance; structural reopen
   alone is not proof of all text/AP/resource fidelity. New stage tests follow all
   logic/visual and cover every gate/cancel/failure and actual output/source hashes.
   Serializer/page-edit/PDF document-preparation primitives added and build:
   caller-owned private stream, rooted callback, contained ABI faults, cancellation/
   size budgets, no full-file buffer, included-page copy and structural output reopen.
   IPC/provider/current-authority/stamp/AP/color/mixed-format integration and B13
   publication remain pending; build alone is not native-save fidelity.
   Next output IPC slice before implementation: `--prepare-output-stdio` one-shot
   version-1 Begin/ordered Source/ordered page batches/Finish/EOF request. Each
   framed JSON <=128 KiB; <=16 sources, <=100000 included pages, <=128 pages/batch.
   Total explicit removed-ordinal metadata <=65536 per plan, matching the owner
   layer-identity bound; validate cumulative charge before retaining each batch.
   Sender reduces a batch when explicit removal lists make it larger, never sends
   whole-graph JSON. Initial IPC output budget <=1 GiB matches the sealed artifact
   reader; the native primitive's higher explicit budget is not exposed implicitly.
   Host validates positions/counts and EOF before any output creation, then emits
   ordered native metadata batches and Ready only after complete closed-stream
   reopen. Parent accepts Ready/EOF plus actual zero exit, with one owned 512 MiB
   job and a five-minute preparation deadline. Failed/partial output remains
   registered with its enclosing provider for separate finite cleanup. Shared
   transport supports a bounded asynchronous input producer and contains no UI/
   Domain/document JSON logging. Native metadata includes exact effective/direct
   PDF facts; no permission or DB receipt crosses this private protocol. Output
   provider/Application/stamp hookup and stage fault/GUI coverage remain subsequent.
   Output host/transport now build, including cumulative removal admission before
   retaining/serializing batches, source/page position checks, closed input/output,
   actual zero exit and reopened native metadata. Provider/owner integration below
   remains pending; no save command or full-stage acceptance is claimed.
   Next provider/Application output slice before implementation: add the separate
   neutral `IEditingArtifactOutputPreparer` port for native page/layer preparation.
   It borrows the exact immutable source leases and snapshot; no public pathname,
   native handle, SQL or UI callback. The concrete provider shares its one-active/
   eight-wait preparation admission, owns an off-UI task and five-minute deadline,
   borrows used source readers in deterministic artifact-ID order, links all reader
   lifetimes and retains them through actual process exit. Register a new exclusive
   GUID output target before dispatch; cap output to min(1 GiB, remaining retained
   4 GiB budget). Convert only included pages in snapshot order, reject unimplemented
   colour/mixed-format/new AP/Burn explicitly; original PDF removal ordinals remain
   explicit and unknown untouched layers stay retained. A prepared lease transfers
   only after response format/count, expected dimensions, private read guard and
   provider byte accounting agree. Every failed partial remains registered until
   finite confirmed cleanup; shutdown cancels/drains output before releasing sources.
   `PrepareEditingOutput(expectedRevision)` runs in the existing editing consumer
   with a five-minute request deadline including queue wait. It never clears dirty
   or writes DB/archive. Current B12 access forbids any image signature, including
   DB stamp/DSP; independently reject unknown/default/relevant stamp facts before
   using this native-only port. Future B14 stamped export needs its own complete
   adapter rather than treating absent native stamps as a DB assertion. Recheck
   current image/document permission/revision after output IO. On cancellation,
   conflict or a bad receipt retain the draft and release the unaccepted output.
   Retain at most one accepted prepared lease plus eight failed-cleanup identities;
   descriptor carries only opaque ID, exact graph revision, format, bytes and count.
   Same-revision reuse still rechecks current authority. Every graph revision change
   or frozen baseline invalidates preparation; output cleanup cannot change a real
   applied mutation into cancellation. Close drains all outputs and source leases.
   Descriptor remains private preparation evidence, never a B13 committed receipt;
   B13 staging ownership/recovery must be added by that later assignment. Existing
   snapshots broadcast metadata only, never prepared file ownership or pixels.
   New cancellation/order/authority/native fault tests and GUI remain deferred to
   completion of all B12 logic and visual, as required by the current stage cycle.
   Provider/Application slice now builds: new neutral native-output port,
   registered/byte-limited exclusive PDF target, ordered source readers,
   prepared-lease receipt checks and current-baseline recheck in the editing queue.
   Opaque preparation evidence does not reset dirty. Graph changes/freeze/close
   invalidate it; cleanup failures retain bounded ownership. TIFF/AP/stamps,
   private draft cache/lazy visual integration and whole-stage tests/GUI remain
   pending. A compile/format check does not prove native output fidelity.
   Next TIFF raw-copy slice before implementation (DIV-089): generalize only the
   private framed output DTO/host to PDF/TIF, retaining per-format writers and the
   same bounded admission/deadline/receipt. Native-only source/page facts remain
   separate from Domain and database stamps. For unchanged TIFF raster, copy selected
   compressed strip/tile ranges through one 128 KiB buffer without native decode,
   whole-source output embedding or a full page/document buffer. Classic TIFF only;
   all used sources must share byte order. Index each source IFD chain once with
   range/cycle/count validation; inspect known self-contained tag records only,
   reject pointer/unknown graphs and old JPEG rather than carrying stale offsets.
   Copy known metadata payloads exactly and patch only chunk offsets and required
   PageNumber/SubfileType; Keep retains the entire Wang value, explicit Remove omits
   it. Full unchanged source passthrough remains exact. Initial raw-copy limits:
   32767 output/source pages, 4096 entries/IFD, 1 million chunks/page, 16 MiB/value,
   32 MiB metadata/page, output <=1 GiB. Reject changed crop/rotation/flips/colour,
   edited AP/individual Wang removal and Burn until their complete adapters exist.
   Stream only included chunks, align output records, link new sorted IFDs and
   close/flush output before independent LibTiff reopen, exact page/DPI/orientation
   comparison and SHA-256 receipt. Hold all source guards until completion and
   never delete arbitrary paths. Registered failed partials stay with the provider.
   This slice does not claim full TIFF editing; pixel/tag/endian/chunk/order/fault
   performance validation remains in the final B12 testing phase. References:
   [TIFF 6.0 format](https://download.osgeo.org/libtiff/doc/TIFF6.pdf),
   [LibTiff raw API and byte-order contract](https://bitmiracle.github.io/libtiff.net/help/api/BitMiracle.LibTiff.Classic.Tiff.html).
   Initial TIFF raw-copy writer, bounded directory source reader and shared PDF/TIF
   private output protocol are added and build. Known unchanged selected TIFF pages
   can be prepared without decoding/recompressing their raster; explicit Remove
   excludes the Wang tag and unchanged whole-source output is byte-identical.
   Per-format geometry/metadata receipts use the same current-authority owner seam.
   Runtime pixel/tag/endian/performance coverage, physical crop/rotation/colour,
   individual/edited AP, raster/mixed conversion, stamps and WPF/GUI remain pending.
   Next physical TIFF slice before implementation (DIV-090): reuse raw copying for
   unchanged pages; changed crop/flip/quarter-turn with Preserve uses source native
   unsigned contig samples, never RGBA8 conversion. Normalize source orientation,
   invert editor rotation/flips/crop once per output pixel, preserve 1/2/4/8/16-bit
   gray/palette or 8/16-bit RGB(A). Decoder strips/tiles <=32 MiB, per-page LRU
   <=64 MiB/128 blocks, output <=128 million pixels. Encode one 256×256 tile at a
   time through ZLibStream directly into the bounded private output; no compressed
   tile/document MemoryStream or whole page raster. Source decoded 16-bit values
   use host byte order, so restore output-file sample byte order explicitly. Source
   bit order is queried; output packed samples use MSB order. Zero pad outside the
   physical output dimensions without copying excluded crop pixels. Reset tile
   offsets/counts, compression=Adobe Deflate, predictor=1, fillorder=1, orientation=1;
   preserve original depth/photometric/palette/alpha/ICC. Interchange raw resolution
   tags for source/editor transpose without inventing absent DPI. Keep Wang with
   changed geometry remains unsupported until its coordinate/appearance adapter;
   only explicit Remove can exclude it. Reject unsupported sample/photometric/
   linked metadata before output creation, retaining sources/draft. Independent
   reopen checks expected physical dimensions/DPI, tag representation and normalized
   orientation. Actual pixel/alpha/endian/compression/limit/cancel/performance tests
   follow all B12 logic/visual; a working preview or successful compile is insufficient.
   Preparation resource correction before implementation: failed partial files must
   not accumulate outside retained-byte accounting. Before any new source/output
   preparation, the single provider preparation consumer retries its registered
   non-lease partial target with the existing finite cleanup worker. If cleanup is
   not confirmed, deny creating another target and preserve the registered identity;
   cancellation observes cleanup completion before returning. This enforces the
   agreed 4 GiB retained plus at most one bounded partial contract, rather than
   merely limiting unaccounted partials to 64 filenames. No recursive deletion or
   user-source cleanup. Stage regression must cover failed cleanup followed by
   repeated prepare calls, eventual retry success, cancellation and shutdown.
   Physical TIFF sample/geometry/tile encoder and bounded source LRU now build,
   including source orientation, packed/16-bit endian handling, preserved alpha/
   palette/ICC, lossless Deflate tiles and expected normalized DPI/geometry reopen.
   Preparation admission now confirms old partial cleanup before creating a new
   target, enforcing the one-partial resource contract. These changes still await
   native pixel/depth/metadata/fault/performance acceptance after all B12 logic/
   visual; annotation/color/mixed/raster/stamp integration and GUI remain pending.
   Until the requested colour/layer renderer is implemented, reject that draft
   preview explicitly; never present the original coloured frame as a successful
   grayscale/black-white edit. Stage regression must cover this capability gate
   and its later replacement by complete native colour rendering.
   Increment checks 03.10.2026: Release build 0 warnings/errors; focused format/
   verify and migration-plan consistency PASS. Existing ImagingTests,
   ProcessRendererTests and ArchitectureTests: 33 PASS/0 FAIL/0 SKIP, 25 s.
   These protect already implemented preview/layer boundaries; they do not test
   the new TIFF/PDF output, sample encoder or cleanup admission. New B12 native/
   Domain/queue/GUI acceptance still follows the complete assigned logic/visual.
   Next colour slice before implementation (DIV-091): add explicit native colour
   intent to the private output-page DTO, bump output input framing to version 2
   so an older worker cannot silently ignore it; reopened metadata replies retain
   their shared version 1. Keep geometry and colour-edit decisions distinct. Color
   retains source colours/sample representation; Gray/BW share deterministic luma
   and threshold with lazy preview before resampling. TIFF conversion reads native
   unsigned gray/palette/RGB samples, explicit 16-to-8 display channel mapping,
   uses one bounded tile and lossless Deflate as above. Gray is 8-bit MINISBLACK,
   BW 1-bit MINISBLACK, no alpha/ICC loss: initially reject those conversion sources
   and explicit source transfer/colourimetry tags (290/291/301/318/319/342). Preview
   borrows the selected TIFF codec through the same unsigned sample reader/cache;
   apply conversion before interpolation, no opaque RGBA conversion discrepancy.
   Palette follows LibTiff's historical all-eight-bit map rule, otherwise high-byte
   values; see [primary API](https://bitmiracle.github.io/libtiff.net/help/api/BitMiracle.LibTiff.Classic.Tiff.html).
   The colour-preview transport uses a distinct `--render-color-v2-stdio` mode so
   an older paired worker cannot silently ignore conversion; native output also
   rejects v1 input. Read-only B10 cache APIs still request original colours.
   Rewrite only representation-dependent bits/samples/photometric/sample-format/
   palette/sample-range tags. Preserve DPI and self-contained metadata. Keep Wang
   is independent of base colour and allowed only if its native geometry is untouched
   (initially source Orientation=1; normalizing another orientation needs the Wang adapter);
   edited AP/Burn remain unsupported. PDF Gray/BW remain explicit unsupported until
   complete native content/image/text/layer colour handling; no automatic raster
   fallback. Native renderer/output must not accept invalid/ignored colour values.
   Native roundtrip representation checks must agree with the requested mode, not
   only its page dimensions. New whole-stage colour/policy/bit/precision/threshold/
   alpha/ICC/fault regressions and GUI remain deferred to the final testing phase.
   Colour slice now builds with focused formatting/verify and 33 existing read/
   architecture regressions PASS. This does not validate native output fidelity.
   Annotation-output input subsequently becomes v3 per the mandatory
   [Wang output hookup assignment](document-annotations-assignment.md), retaining
   v1 metadata replies and the dedicated colour-preview mode.
   Draft rendition cache assignment before code: one factory/composition-owned
   cache across editing sessions, separate full-page (same startup enable option,
   currently disabled by user decision; capacity 128 MiB/8 frames when enabled) and
   visible-thumbnail (16 MiB/64 frames) buckets.
   RenderEditingPage explicitly carries Page/Thumbnail purpose; do not infer it
   from dimensions. Keys include opaque owner/page identity, graph revision,
   requested dimensions and immutable view snapshot identity. Weak identities
   avoid retaining old author groups/text through cache keys; semantically equal
   new snapshots may miss safely. Hydration/annotation/page/history changes advance
   graph revision and release that owner's older entries. No cross-owner reuse,
   IO, prefetch, timers or implicit permission in the cache. Frames are immutable
   borrowed data; UI converts/copies into its own framework image as before.
   A hit requires an optional adapter's current sealed-source validation plus the
   usual Application current authority checks before and after rendering. Absent
   or unknown validation means decode, never cache success. Initial Windows adapter
   admits only its exact active lease with the uninterrupted read-share file guard
   established after hash/native preparation; its reader gate prevents guard close
   during validation. Other platforms require an implemented physical validation
   strategy and initially decline cache reuse. Failed/stale/cancelled results do
   not populate. Revocation/conflict/accepted close/drained shutdown release owner
   entries even when private-file cleanup later fails. Full-page disable never
   reads/populates that bucket; thumbnail behavior remains separate. Typed common
   logs include only fixed hit/miss/disabled/unsupported outcomes, purpose, dimensions
   and bounded counts/bytes. Whole-stage tests: repeat opening, configuration,
   metadata/view invalidation, authority/seal races, budgets, close and late results;
   viewport thumbnail scheduling/visual integration remain later stage tasks.
   Implemented foundation: EditingRenditionCache, optional adapter seal validation,
   session invalidation and safe typed diagnostics. Default-off applies to both
   read-only and draft options. Factory composition must pass the effective startup
   option; editor UI wiring and the new B12 acceptance remain pending.
   Viewport task before code (DIV-098): portable editor exposes at most 32 visible
   stable page IDs, in caller order, with metadata-only labels and excluded state.
   One observed latest-operation slot sequentially requests 240x320 Thumbnail
   renditions from the shared owner queue; no eager all-page work or prefetch.
   Caller awaits each task on its serialized presentation context. One 30-second
   generation deadline bounds cumulative queue/decode time; cancelled incomplete
   rows get an explicit state rather than staying labelled loading. Offscreen rows
   lose display references; cache retention remains factory-bounded. Capture graph
   and annotation view generations, reject late results against both local state
   and the owner's latest publication. Revision/freeze/filter/close clear rows and
   cancel work; page selection alone does not invalidate unchanged thumbnails.
   Per-page failures remain safe visible errors; authority/revision/close abort the
   generation. Dispose cancels/drains the slot. No codecs/paths/DB/WPF or extra cache
   live in this ViewModel. GUI composition and whole-stage regressions follow later.
   UI wiring must request on viewport/graph/filter changes, not on every generic
   property notification produced while loading, to avoid a self-triggered loop.
   Implemented portable thumbnail rows/slot, source publication checks, invalidation
   and teardown. Focused format/verify, Release build (0 warnings/errors), four
   existing ArchitectureTests and plan consistency check pass. These do not replace
   the new B12 test/GUI acceptance after complete logic/visual.
10. **Visual после всей logic:** recognizable legacy editor toolbar, thumbnails
    сбоку, большая страница, page/scale/order/selection, undo/redo, context crop,
    output/color/extra-object policies, Save/Cancel. C# only, existing pack PNG
    catalog, virtualized lazy pages; source command grouping и keyboard/mouse flow.
11. **Затем tests + full finite GUI → debug → local commit:** B12.01/.02 проверять
    как законченные assigned scenarios. Ни build-only, ни новая model без worker/
    UI не объявляются migrated editor. B13 actual DB save/reopen — следующий этап.

Промежуточная проверка 03.10.2026: Release build + focused format/verify,
28 существующих ImagingTests/ProcessRendererTests PASS (28 s) после новых worker
modes. Это regression B10, не coverage/приёмка нового preparation, envelope,
owner registry или B12 GUI. Их tests следуют завершению всей logic/visual.
В registry testing включить cancelled opening с другим waiter, close vs late
publication, removed/disposed owner не возвращается как Available, reopen после
retirement, одинаковый image ID в другой authority, dirty/stale close и retry
application shutdown без implicit discard.
Для host/Core coverage после всей logic: последний/непоследний view, simultaneous
close/open, общий undo из разных windows, Cancel последнего shutdown review до
первого discard, unsupported Save choice, dirty signing refusal, snapshot/receipt
version race, excluded-page restore selection, ближайшая included страница после
удаления, no eager page visuals и observed pump/task cleanup.

## Crop selection revision seam (04.10.2026, до реализации)

Перед визуальным pointer adapter устранить отсутствующий revision contract crop:
`CropEditingPage` реализует IEditingRevisionRequest; общая single-writer очередь
отклоняет stale capture до mutation. Portable `EditorCropIntent` содержит page/
revision/source bounds. Core CropCommand принимает только этот captured intent,
проверяет active page/current revision и валидные native bounds, не создаёт запрос
для другой active page при delayed menu/dialog invocation (DIV-105).

Core capture требует текущий authorized rendered page и валидные source bounds;
не включает viewport DPI/scroll, скрытое округление или clipping. Raster integral
crop и fractional PDF crop остаются Domain контрактами; будущий portable selection
adapter должен явно определить pixel snapping после полного legacy path анализа.
Этот source path прочитан; snap/gesture/ownership и будущий UI seam определены
в [portable selection assignment](document-editor-selection-assignment.md), DIV-106.
Queue state check остаётся окончательным, GUI CanExecute не предоставляет authority.
Тесты queued race/cancel/history и GUI следуют complete logic/visual B12.

Crop revision seam реализован в Application request и portable captured command;
Release 0 warnings/errors, focused format/verify и четыре существующих
ArchitectureTests PASS. Это не новый queued-race/GUI тест; B12 InProgress.

## Приёмка

- Identity/order/whole-action undo/redo, reset redo, bounded history dirty
  checkpoint, insert/delete/restore всех и последней страницы, stable source IDs.
- 0/90/180/270 + flips, unequal DPI, nonzero crop origin, inverse selection,
  right/bottom/outside/empty crop, transform applied once; pixel/points units.
- Current signature/form-sign/protection/access revocation не даёт destructive
  write; readonly view rotation остаётся доступной и не изменяет исходник.
- Cancel/close/external invalidation сохраняют ownership/draft, не публикуют
  старый frame/thumbnail, worker/streams/imports освобождаются предсказуемо.
- Annotation byte blocks/Unicode/font/embedded images, unknown passthrough,
  stamp geometry and author visibility/policy; unsupported conversion before output.
- Private prepared output independently reopens with expected pages/order/tags/
  pixels/PDF text/resources, исходный hash не изменился. Large compressed 100 MB
  performance измеряется после complete logic, lazy viewport проверяется отдельно.
- GUI: operations → undo → redo → discard, crop/selected pages, annotated file,
  signed readonly, cancel worker, close with dirty; unhandled dropdown/window
  завершается supervisor failure, не бесконечным responsive окном.
- Production master/native save capability и exact conditional replacement CAS
  остаются B13 integration gates; их отсутствие не маскируется fixture success.
