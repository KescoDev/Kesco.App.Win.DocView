# A-IMAGE-QUALITY-FOLLOWUP — revision43

Продолжить codex/agent-a-native-libtiff-2026-10-10 после b56bb161, сохранив локальную работу. Это корректировка после запрошенной остановки и coordinator review; предыдущие A-IMAGE-DETAIL-QUALITY-03 требования не отменены. [Review/порядок43](image-review-followup-2026-10-11.md).

## Порядок выполнения

### 1. Закончить ownership detail и session — до новых оптимизаций

В DocumentEditorViewModel.Detail.cs появился LatestOperation detailSlot, но CloseAsync в DocumentEditorViewModel.cs dispose/await делает лишь для projectionSlot/renderSlot/thumbnailSlot. Подключить detailSlot к штатному отменяемому и наблюдаемому закрытию, включая отказ закрытия dirty view и повторную попытку; освобождение detail buffer и view subscriptions проверить. Не считать cancellation lifetime эквивалентом ожидания completion.
Проверить owner coordinator→view→session при закрытии активного detail, чтобы await не создавал цикл и native/resources не освобождались до фактического конца. CurrentRenderedDetail должен быть недоступен после close/revocation независимо от задержки публикации.
Регрессии: close с blocked in-flight detail, delayed/cancellation-ignoring completion, смена документа/страницы/filter в очереди Dispatcher, dirty-close refusal, close retry. Инвариант — после успешного Dispose нет поздней публикации, outstanding owned tasks/worker/read lease.
ProcessPageRenderer reuse сейчас сохранён корректно по scope: один процесс, source закрывается каждый request. Не вводить второй pool/open-document cache. Обязательны active-request crash и cancel, queued cancellation без убийства чужого активного request, next-request recovery и termination-unconfirmed поведение. Between-request crash, который уже пройден, не заменяет active case.
Проверить failure reason preservation: cleanup error не должен потерять исходный render outcome; оба фиксируются. Cooperative отмена CPU coverage сейчас не показана (VisitGrayBlocks вызывается с CancellationToken.None); явно описать фактическую process-termination cancellation и проверить её конечность на тяжёлом реальном запросе, без обещаний row-level cancellation.

### 2. Завершить main preview source-detail

Это подтверждённый незавершённый функционал, основной приоритет после lifecycle. Переиспользовать existing ROI/geometry/owner primitives редактора там, где семантика совпадает; не переписать preview целиком.
Детали обычного просмотра TIFF и PDF из источника, overview во время ожидания, правильные PDF points и source pixel/DPI mappings; stamp grid не заменяет source geometry. Scroll/zoom/crop/rotation/flip/annotations и актуальность owner/request на UI publication.
Current page/viewport выше thumbnails, bounded memory/request queue, no fullpage-cache включение. Сохранить прежние rights/revision checks.
Actual WPF proof хотя бы TIFF/PDF для обоих режимов просмотра на final source, а не только decoder output.

### 3. Передать Б точный контракт сейчас, не в самом конце

quality-contract.md пока содержит «will use»/«eventual report», хотя код уже реализован. Обновить фактический versioned contract:
- Editor display modes PixelPercent/Fit*/PhysicalSize: единицы и порядок crop/D4/DPI/scroll, source→placement, width/height/output dimensions.
- Rendering identity document/page/source revision/draft/filter/viewport generation, actual requested/published region, actual backend/quality policy.
- Как внешний toolkit получает actual displayed publication/pixels/hash и связывает с request. B worker-only reference не доказывает показанный WPF frame.
- Current counters pending/canceled/stale, memory ownership/budgets и completeness; отсутствующее назвать UNKNOWN.
Б analytical geometry reference использует физический DPI→96 DIP. Это не универсальное правило для всех EditorDisplayMode: нельзя менять PixelPercent семантику ради совпадения oracle. Согласовать mode-specific expectations; B исправляет свой reference/labels.
Минимальный opt-in receipt через существующий diagnostics путь, без нового logger/debug bypass auth и без огромного image payload в общих логах. Actual raster evidence только в owned private artifacts.
Публиковать промежуточный docs-only handoff в своей ветке обычным push, пока реализация продолжается.

### 4. Final correctness и неизменяемые пакеты

Сохранить рабочий CoverageGrayV1, не менять алгоритм по старому bilinear baseline Б. Прогнать новый независимый corpus/oracle Б после frozen handoff toolkit, уточнив applicability/rounding до наблюдения результата.
Закрыть latest-source Native + Managed: TIFF gray/mono/color/planar/unsupported, TIFF/PDF source detail, crop/flip/annotation alignment, stale switching/active close/crash, PDF text/vector/Wang/export failure гарантии. Focused matrix по затронутым paths, не весь suite.
А product tests — свои; tests/toolkit Б не редактировать. Независимый PDF oracle делает Б; А предоставляет условия geometry/output/render policy, выполняет собственные известные pattern/content проверки и не блокирует package handoff ожиданием внешней окончательной приёмки.
Aggregate memory: учесть overview+detail arrays, frozen WPF copies, pending frame/native blocks/accumulators/worker job/cache. Сумма отдельных лимитов не измеренный peak — показать оба отдельно.
Повторные whole-GUI comparative series выполняет Б; А достаточно targeted correctness/runtime и собственных честно scoped observations. Не повторять длинные прогоны ради одного непроверенного external gesture.
После implementation/focused checks выпустить Managed/Native одного clean source/tree с new hashes/capabilities/protocol/quality-policy и актуальной annotation producer diagnostics; старые correction packages не заменять. Report открытые physical/domain/PDF-independent gates, не маркировать всё PASSED.

### 5. Стенд и отчёт

Не чинить ID search продукта по прежнему runner defect. Print default unconfigured — typed refusal; положительный chooser с существующим queue и без submission уже имеет evidence, повторить лишь при затронутом коде.
Heavy IDs могут быть невидимы текущему principal: read-only reproducer, identity/connection-source classification без credentials в Git, no grants/schema/views/rows. Приложить existing-file WPF evidence отдельным классом, не выдавать за SQL acceptance.
Для physical resize дать Б узкий expected lifecycle (begin/held/release/cancel/generation), product-focused репродуктор только если дефект доказан. Не вести вторую бесконечную ветку input workaround.
Обновить свои report.md/json и final-handoff: implemented/checkpoint/final product identities, точные tests/commands/worker hashes, fixed/unverified/external gate. Исторический paused checkpoint сохранить, current status ACTIVE→SCOPED_HANDOFF_WITH_GATES либо COMPLETE только по факту.
Факсы paused, protected host read-only, merge запрещён.
