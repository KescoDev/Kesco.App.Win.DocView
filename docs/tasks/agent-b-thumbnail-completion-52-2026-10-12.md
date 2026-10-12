> **B52-RETRY, P1 — новый пользовательский лог 12.10.2026:** устранить цикл ошибки TIFF → изменение высоты статуса → viewport 4↔5 → повторная загрузка. 49 одинаковых PageCountMismatch за5s. [Разбор, границы и критерии приёмки](../audits/thumbnail-focus-loop-2026-10-12/triage.md). Выполнять в этой же ветке вместе с B52, до необязательных повторных прогонов; результат отдельно включить в report.md/report.json. Остальные пункты B52 и SQL120 сохраняются.

> **Дополнение пользователя 12.10.2026 18:01 МСК — B52-SQL120:** реализовать [общий timeout SQL-команд120s](database-command-timeout-120-2026-10-12.md), включая DataAccess defaults, Dapper/ADO.NET entry points и внешние cancellation budgets. Narrow ownership расширен контрактом; frozen cursor API не меняется. Добавить результат в этот отчёт B52.

# B52 — закончить base-only миниатюры во всём приложении
Ветка **codex/agent-b-found-tiff-2026-10-12**. Продолжить HEAD **65bd17202baab049b58a4ec9799bb747519ffe77**; новая ветка не нужна.
Обязателен [общий план revision52](parallel-completion-52-2026-10-12.md). Все известные B51 стыки ниже **теперь назначены вам**. Старые INTEGRATION_PENDING из-за списка файлов не являются причиной остановки.

## B52-01 — production viewer и adapters
1. DocumentSessionRegistry.BoundedRenderer реализует и передаёт IThumbnailImagePageRenderer до реального inner renderer, сохраняя capacity/lifetime/cancel/finally release. Сейчас его отсутствие делает обычный viewer неспособным загрузить миниатюры.
2. StandDocumentPageRenderer и SimulatedContentRenderer поддерживают явную base-only семантику; demo acknowledgement допустим только для заведомо synthetic base pixels. Никакого ложного Purpose поверх реально наложенных слоёв.
3. Проверить весь путь реального composition до ProcessPageRenderer/worker. Unsupported inner renderer явно отказывает, но штатный production path должен быть поддержан. Не подменять production session прямым mock renderer ради PASS.
4. Сохранить раздельные cache identities/acknowledgement: thumbnail не может получить layered full-page frame от старого worker или другого adapter.

## B52-02 — editor session, cache, filtering и scheduler
1. В DocumentEditingSession.RenderAsync при Thumbnail вызывать IEditingThumbnailArtifactRenderer.RenderThumbnailAsync; проверять фактический frame.Purpose **до помещения в cache и публикации**. Full-page ветка остаётся полной. Сохранить graph/page/artifact/source authority validation.
2. EditingRenditionCache thumbnail identity зависит от базовой страницы/источника/физических преобразований/размера, а не только от общей revision или нового экземпляра annotation-view. Изменение только annotations/filter не перегенерирует базовые миниатюры; crop/rotation/flip/color/source replacement/restore должны инвалидировать корректно.
3. DocumentEditorViewModel.Annotations.cs: изменение только visibility/filter слоёв не очищает base thumbnails. Не отключать обновление full-view или редактора аннотаций.
4. EditorViewportLoadCoordinator и Core thumbnail work: сохранять готовые кадры и still-needed in-flight страницы при пересечении viewport. Отменять только удалённые/устаревшие requests; не оставлять внутренний thumbnailSlot.Cancel(), generation/filter guard или outer coordinator, которые фактически отменяют всё при каждой смене viewport. Реализовать полный end-to-end маршрут, не только внешний DTO.
5. Сохранить stable rows/BitmapSource для оставшихся видимыми страниц, selection/reorder/excluded rows, virtualization/recycling, bounded memory/concurrency/prefetch, close/cancel drain и запрет публикации late results другого документа.

## B52-03 — проверки, которые закрывают реальные отказы
1. Исправить исходные три failing tests:
   - ThumbnailViewportLoadsOnlyRequestedIncludedPages;
   - SelectionHydrationAndSinglePageEditRetainOtherThumbnailPixels;
   - ExplicitThumbnailRefreshDoesNotReusePreviousPixels.
   Не удалять/skip/ослаблять assertions ради зелёного результата. Старые mock adapters можно явно научить новому truthful purpose-контракту, но это дополнение к product routing, не замена исправления.
2. Прогнать прежнюю focused matrix39 и необходимые новые session/wrapper/cache/scheduler проверки. В отчёте назвать actual totals; «39» не фиксированный предел и не повод не включать новые проверки. Все относящиеся к назначенному маршруту тесты должны проходить.
3. Actual **обычный viewer через DocumentSessionRegistry** и actual **DocumentEditorSurface**, не standalone Image fixture: открыть supported TIFF/PDF; thumbnail без DB stamps, Wang/PDF/draft annotations, main page со слоями; baked control mark виден в обоих.
4. Resize окна и thumbnail panel, scroll туда/обратно, перекрывающиеся pending viewport, смена страницы/документа, отмена, включение/исключение/поворот/обрезка, только annotation edits/filter, explicit refresh, close. Неизменный видимый набор: ноль новых SQL/decode/composition/bitmap replacements. Добавились страницы: загружаются только новые/действительно устаревшие.
5. В реальном thumbnail route показать ноль Signature.Read/Stamp.Page/Stamp.OverlayAppearance и annotation/stamp composition. Различать параллельный main-view, который законно выполняет эти операции. Controlled port counters и фактический SQL JSONL — разные доказательства; по возможности read-only stand SQL, без mutations.
6. Worker IPC Managed/Native и consistent client/worker purpose ack. Проверить неподдерживаемый/старый ack negative case, source immutability, authority revoke и отменённые late pixels. Полноразмерный cacheOFF по умолчанию не включать.
7. Полный corpus73 повторять только если новый product затронул codec semantics; предыдущие479pages каждого backend сохраняются как scoped evidence. Без необоснованного Full/benchmark/soak.

## B52-04 — сохранить B50 исправления и диагностическую готовность
- Не потерять SourceEvidence fix, bounded TIFF/Wang scalar JSONL и Found presentation. Исходные10 ImageId остаются REAL_NOT_VERIFIED до новых логов; оригинальные TIFF не требовать.
- Кодировка Wang0 не превращается автоматически в UTF8/1251/current culture; default/source policy не менять попутно. Поддержка full-view аннотаций не считается исправленной успешной base-only миниатюрой.
- Новый WPF dispatcher-paused crash исследует А. Передать найденный причинный thumbnail interaction через собственный handoff; не править DesktopExceptionObserver/ImageResizeGesture/Program/browser/focus файлы А.
- Два DatabaseActivity/DatabaseWaitCursor файла frozen по плану: А переносит именно эти проверенные версии для composition. Не переделывать API параллельно. Только доказанный defect → exact coordinated patch, без moving dependency.
- Общий DIV ledger редактирует А по вашему B51 proposal; не конфликтовать в этом файле. Решение пользователя и B51 остаются основанием поведения.

## Сдача
Новый отчёт **docs/audits/agent-b-thumbnail-completion-52-2026-10-12/report.md и report.json**: B52-01/02/03/04, source/tree/worker identity, схемы фактически подключённых viewer/editor путей, все тесты/GUI counts, bitmap/SQL/decode counters, limits/cleanup, exact remaining blockers. Отдельно SOURCE/WORKER/ACTUAL_VIEWER/ACTUAL_EDITOR/REAL_DOCUMENT статусы.
Новые integration requests — **docs/handoffs/agent-b-thumbnail-completion-52/integration-request.md**. Известные стыки из B51 исправить в продукте, не переписать ещё раз как предложения. После ordinary commit/push в ту же B-ветку остановиться для review; merge/integration/main запрещены.
