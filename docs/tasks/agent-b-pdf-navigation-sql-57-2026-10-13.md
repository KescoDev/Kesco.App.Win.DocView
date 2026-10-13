# Дополнение B57-05…07 — electronic forms

В текущей ветке выполнить [исправления форм и legacy GET URL](agent-b-electronic-forms-57-2026-10-13.md). Actual input/scripts, loaded lifetime/исчезновение и URL parity — отдельные результаты. SignalR причина пока гипотеза. Browser/ElectronicForms/native files переданы вам, A-owned cursor projection/MainWindow/surfaces только handoff. До расширения общего SQL аудита закрыть доступные функциональные defects. Все B57-01…04 ниже продолжаются.

---

# Дополнение B57-04 — обязательный functional fix

В текущей ветке также выполнить [обновление изображения после снятия подписи со штампом](agent-b-stamp-removal-refresh-57-2026-10-13.md), перед расширением общего SQL аудита. Core signature producer + preview/overlay invalidation ваши; UI handoff А. Не инвалидировать base-only thumbnails из-за stamp-only изменения. Включить в общий report Б57.

---

# Уточнение57/2 — А меняет shell/курсоры/варианты

[Дополнение А57-06…09](agent-a-shell-cursor-variants-57-2026-10-13.md): А owns panel cursor/lifecycle/tray/variant UI. Глобальный wait курсор заменяется ожиданием конкретной панели, выбор другого документа должен работать до завершения загрузки. Б продолжает B57 keyboard/PDF/SQL, не правит DatabaseWaitCursor/UI/native projection/DatabaseActivity; при необходимости owner producer hook — exact handoff А. Deadline/SQL120 frozen. B57 source cancellation/latest-intent и A panel ownership должны быть совместимы; не возвращать blanket busy lock на главное окно. Прежнее слово frozen для cursor ниже заменено этим узким разрешением А; остальные ограничения действуют.

---

# Б57 — PDF-миниатюры, точная навигация и остаточная SQL оптимизация
Ветка **codex/agent-b-pdf-navigation-sql-57-2026-10-13**, статус ACTIVE. Product база9b1643a2680d313c4e9d768225d5fd3e19abceb1 включает ваши postmerge исправления; не переносить их повторно из старых refs.
[План57/ownership](parallel-scanner-pdf-sql-57-2026-10-13.md), [review R57-01/02/07](../audits/postmerge-review-57-2026-10-13/coordinator-review.md). Старый WAIT отменён; integration больше не менять. Приоритет: навигация → PDF cache/производительность → оставшиеся SQL обращения. Предыдущий [B56](agent-b-sql-optimization-56-2026-10-12.md) включён только как база требований SQL, актуальные назначение/границы здесь выше.

## B57-01 — клавиатура не откатывает выбор миниатюры
Пользователь: периодически перескакивает назад или на постороннюю миниатюру при стрелках.
Source candidate: ThumbnailLane.SelectionChanged вызывает GoToPageAsync; LoadAsync сохраняет старый Frame и публикует busy/status, committed PageIndex меняет позже. ThumbnailLane.Update→SynchronizeCurrentPage без pending-intent guard возвращает SelectedItem к старому PageIndex/ScrollIntoView; GoToPageAsync при IsBusy молча игнорирует следующий ввод. Не объявлять единственной runtime причиной до воспроизведения, но этот конфликт обязательно устранить.
- Отделить намерение выбора/фокус миниатюры от последнего готового кадра. Новое явное действие не откатывается из-за busy/status/thumbnail completion/старого render. Programmatic reconciliation не создаёт новый пользовательский запрос.
- Быстрые arrows/repeat должны вести по предсказуемому текущему выбранному индексу, сохранять конечную цель; допустимо coalesce промежуточные render, нельзя терять последний intent или строить безграничную очередь.
- Latest generation/source/page wins; late completion не меняет selection/focus/scroll назад. Во время сохранённого предыдущего кадра нельзя выдать его за готовый кадр новой страницы или применить edit/action к неверной странице.
- Проверить viewer и editor отдельно: обычные arrows/Home/End/PageUp/PageDown там где поддерживаются, keyboard repeat, Shift/Ctrl multiple selection редактора, click→keyboard→toolbar/number, active source switch/close. Не перехватывать стрелки из полей ввода номера/zoom/текста.
- Не чинить путём блокировки всего UI, игнорирования клавиатуры или постоянного полного сброса/перерисовки miniatures. Preserve busy guard для опасных операций. ScrollIntoView только по актуальному намерению, не каждому property notification.

## B57-02 — PDF warm thumbnails и скорость
Пользователь подтверждает быстрый TIFF и отсутствие повторной видимой загрузки ранее просмотренных TIFF. PDF медленнее и визуально будто заново грузится. Это user observation, а не уже доказанный decode/cache defect.
- Снять одинаковый pipeline viewer/editor для реальных доступных PDF/TIF: source prepare/rotations, cache lookup/key/generation, decode worker/document open, image bytes, WPF binding/BitmapSource, publish. Сначала доказать, какой этап повторяется.
- Проверить одинаковый physical-page/source identity при возврате; PDF page size/crop/rotation, draft geometry, annotation/global revision, frame SourceGeometry и смена масштаба основного просмотра не должны неоправданно инвалидировать базовые миниатюры.
- Проверить Preview ThumbnailLane.FrameConverter/BindRows и editor PageItem: viewer creates BitmapSource при новом binding даже при том же PageFrame; offscreen row сбрасывается, на возврате может быть transient null. Разделить визуальную пустую вспышку, новую bitmap и actual decode. Если cached frame готов, показывать его сразу без loader/blank и лишнего allocation, bounded ownership/pixel budget сохранить.
- Не обещать вечное хранение всех1000страниц: существующий16MiB/entry LRU может законно вытеснить. Warm acceptance внутри бюджета:0 SQL/0 decode; beyond-budget eviction обозначить отдельно с причиной/bytes, без скрытого увеличения памяти до бесконечности. Scope memory учитывает Core frames + WPF copies + worker.
- Persistent editor thumbnail worker уже исправлен78898433 и измерен на TIFF; проверить PDF reuse/document-open/random page costs и lifetime/disposal, устранить подтверждённые лишние opens/work. Не переключать default backend/full-page cache и не убирать проверки physical source integrity.
- Проверить interplay ROI/IsDetailPending с thumbnail demand: долгий PDF detail не должен постоянно отменять/голодать thumbnail очередь. Сохранить finite cancellation и последние layout/error-loop fixes A56.
- Миниатюры base-only, stamps/наложенные annotations не читать. Недостающие rotations batch; access/version/copies только image load. Никакого нового per-thumbnail SQL.
- Actual PDF качество/rotation/crop/размер и cancellation/close проверить, не ускорять незаметным пропуском страниц/слоёв полноразмерного просмотра.

## B57-03 — оставшиеся обращения к БД
Продолжить уже сделанное, не повторять A56/78898433 как новую оптимизацию.
Карта user action→service→actual executor executions для открытия/смены документа/страницы, signatures/stamps, search/found, save follow-ups/notifications. Учитывать DB role, текст/параметры, контекст/права, ParentId/OperationId, cancellations и source generation.
Отделить accidental duplicate pure read от необходимых fresh/receipt reads и SP с эффектами. Исправлять доказанные повторы/overlapping reads/лишние reload в owned service/provider; MainWindow/ArchiveWorkspace/scanner/list profiles у А — findings/минимальный handoff, не параллельные edits.
Не делать общий кеш/dedup всех SQL в executor. Operation-local reuse/coalescing только заведомо read-only одинакового scope; consumer cancellation independent, stale response не публикуется. Final checks после render и writes/receipts/uncertain/partial outcomes сохранить. Никаких SQL-текстов/процедур/transaction boundaries/DDL/index изменений без отдельного основания в действующих legacy contracts.
Фактические counts на общем executor, а не количество Application reader вызовов; existing logs предпочесть новому profiler. Central120/frozen cursor/deadline прежние. Document121/122 new timing взять при доступности read-only источников, недоступность не заменять выдуманным PASS и не блокировать остальные задачи.

## Проверки
Сначала meaningful regression на delayed/out-of-order page completion и быстрый ввод: expected final selection/page/scroll, no unsolicited rollback, drained tasks, правильная отмена old source. Actual WPF routed keyboard sequence; если реальный desktop ввод доступен — дополнить, не выдавать routed synthetic за hardware.
PDF/TIF viewer/editor на тех же доступных документах по5повторов до/после: cold visible group, scroll away/back within cache budget, beyond-budget control, resize unchanged group, быстрые keyboard переходы. Mean/max, time-to-first/visible-group-ready, actual SQL/decode/open/cache/bitmap counts, memory/evictions/error/cancel. Cold клиентский cache не равен OS/SQL cold. Не нужен полный mega/corpus/soak.
Подтвердить отсутствие регрессии быстрого TIFF, fit scrollbar feedback, B54 retry starvation, frames/layers полноразмерного просмотра, central120/общий wait cleanup. Managed/Native focused relevant checks, отдельные outputs; PDF codec/backend identity указать точно, не приписывать PDF эффект libtiff.
Сырые пользовательские документы/логи в Git не помещать. Недоступные originals/domain остаются отдельно от source/fixture proof.

## Границы/сдача
Б владеет thumbnail lanes, navigation state, cache/workers/content/services/SQL из плана. А владеет WPF Content/DocumentContentSurface*.cs, DocumentEditorSurface*.cs, Commands.cs/Rotation57.cs (left-turn UI), MainWindow и list/scanner. Если нужен стык в A file — minimal patch в docs/handoffs/agent-b-57/, не редактировать его параллельно. Публичные command/state сигнатуры менять согласованно.
Отчёт **docs/audits/agent-b-pdf-navigation-sql-57-2026-10-13/report.md, report.json, query-inventory.csv** с exact base/head/tree/runtime и B57-01…03/R57 status, пятью samples/mean/max, open findings и handoffs. Product код только своей ветки, обычный push, затем stop for review. Protected host не читать/менять; факсы/close122 paused; остальное по плану57.
