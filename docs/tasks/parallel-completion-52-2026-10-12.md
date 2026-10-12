# Revision52 — завершение стыков после review A50/B50/B51
Дата поручения: 12.10.2026 17:41 МСК. Новые задания опубликованы **в прежних ветках**.

| Исполнитель | Ветка | Задание | Проверенный HEAD до назначения |
|---|---|---|---|
| А | codex/agent-a-forms-ui-2026-10-12 | [A52](agent-a-desktop-completion-52-2026-10-12.md) | ad36c7f927f12d9bff086b6785b710f6f9c3b397 |
| Б | codex/agent-b-found-tiff-2026-10-12 | [B52](agent-b-thumbnail-completion-52-2026-10-12.md) | 65bd17202baab049b58a4ec9799bb747519ffe77 |

[Review координатора](../audits/parallel-completion-52-2026-10-12/coordinator-review.md). Статус: MERGE_BLOCKED_PENDING_COMPLETION. Ни один пакет не объявлен полностью принятым. Новые задания дополняют незакрытые B50/B51/A50, не запускают весь исторический backlog.

## Общий порядок
1. Получить документы своей origin-ветки и продолжить на сохранённом собственном product. Не создавать новые ветки и не начинать от integration. Сохранить local/untracked/experiments; не reset/clean/force/rebase.
2. Реализовать и проверить полный назначенный маршрут, затем обычные commit/push только своей ветки. Координатор делает итоговый merge после review. Публикация задания не запускает внешние процессы.
3. Общий исходный файл имеет одного владельца. Неприменённый integration request не закрывает назначенную функцию. Известные B51 стыки теперь явно переданы Б; для них больше не требуется ожидать новое разрешение.
4. Если найден действительно новый стык, публиковать точный path/hunk/контракт в собственном handoff и продолжать независимую работу. Не импортировать moving чужую ветку. Узкое исключение для двух frozen cursor files ниже — единственное разрешённое перенесение product между ветками на этом этапе.

## Исключительное владение

**А** сохраняет A50 browser/forms/MainWindow/signature UI/external folders/zoom/foreground/composition. Дополнительно явным образом: Wpf/Startup/DesktopExceptionObserver.cs, Wpf/Search/OwnedSearchActivation.cs, Wpf/Content/ImageResizeGesture.cs и CancelablePreviewGridSplitter.cs, Wpf Program.cs/Program.Startup.cs и ElectronicForms/ElectronicFormDisplay.cs; новые narrow lifecycle/diagnostic helpers и свои tests/probes. Это не право менять thumbnail lane/panel или B-owned wait implementation. Общий docs/legacy-divergences.md в этом цикле редактирует только А; запись решения B51 включить по опубликованному handoff Б.

**Б** сохраняет B50/B51 TIFF/diagnostics/Found/cursor и все ранее переданные thumbnail files. Передаются также:
- src/DocView.Application/Content/DocumentSessionRegistry.cs;
- src/DocView.Application/DocumentEditingSession/DocumentEditingSession.cs;
- src/DocView.Application/DocumentEditingSession/DocumentEditingContracts.cs;
- src/DocView.Application/DocumentEditingSession/EditingRenditionCache.cs;
- src/DocView.Infrastructure/DocumentSave/StandDocumentPageRenderer.cs;
- src/DocView.Simulation/Content/SimulatedDocumentContent.cs;
- src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.Annotations.cs — только thumbnail invalidation/filter seam;
- src/DocView.Presentation.Core/DocumentEditorViewModel/EditorViewportLoadCoordinator.cs;
- tests/DocView.Tests/Editing/DocumentEditingSessionTests.cs, tests/DocView.Tests/Editing/DocumentEditorViewModelTests.ThumbnailRetention.cs, tests/DocView.Tests/DocumentSessionBudgetTests.cs; существующие thumbnail/cache tests и новые narrow regressions — Б.
Точное расположение тестов определить по tree; разрешение функциональное для этих тестов, не на все tests. Все остальные файлы редактора А не передаются автоматически. Б может редактировать перечисленные стыки напрямую, а не оставлять их новым запросом.
Ранее переданные Б ViewportThumbnailViewModel, PreviewViewModel.Session, DocumentContentCatalog/DocumentRenditionCache, ThumbnailLane/ThumbnailTilePanel/ThumbnailVisuals, DocumentEditorViewModel.Thumbnails/EditingPageThumbnail/EditorThumbnailLane остаются только Б.

## Разблокировка A52 common cursor без merge веток
Координатор разрешает А перенести **без редактирования** ровно два файла из reviewed immutable commit **65bd17202baab049b58a4ec9799bb747519ffe77**:
- src/DocView.Application/Diagnostics/DatabaseActivity.cs — blob f93ae7714212e5ada9267af0b0b703f15439eb8f;
- src/DocView.Presentation.Wpf/Startup/DatabaseWaitCursor.cs — blob 7dff6750ebd27346bd8d1d5117466d24b65b570e.
Оба используются как общий prerequisite и должны быть внесены отдельным обычным commit А с происхождением и проверенными blob identities. До переноса проверить отсутствие собственных изменений именно в этих файлах; имеющиеся сохранить, не затирать. Остальной B commit/source не переносить.
**Автор/владелец реализации остаётся Б.** На revision52 эти два файла frozen на указанном API; Б не меняет их попутно с thumbnail work. При доказанном дефекте Б готовит минимальный согласованный patch/commit и handoff А; не создавать две самостоятельные реализации. А меняет только собственное wiring и tests. Это разрешённое точечное заимствование зависимости, не разрешение merge чужой ветки или rewrite history.

## Проверки и постоянные ограничения
Целевые GUI/browser/worker/SQL-read проверки назначенных маршрутов на стенде разрешены, с конечными deadlines/supervisor и own-process cleanup. Не захватывать общий stand lock/чужой foreground и не завершать чужие процессы. Никаких Full/profiler/soak. Невозможный interactive input desktop явно ENVIRONMENT_BLOCKED, а не PASS; продолжать независимые source/unit работы.
Факсы paused. Старый close122 остаётся deferred. Новый dispatcher-paused incident из docview_004 — отдельная задача А52, его расследование не возобновляет старый hang campaign.
Protected DocumentEditingHostService.cs blob abf9a00dd0f61be53ee2f8530d805368d6b83e76 **не читать/не менять**. Legacy read-only. SQL2008R2/legacy server-visible behavior/schemaOFF, независимые DS registry-first, Managed/default full-page cacheOFF, SingleInstance SID+session+product, console GUI+observer, raw console/local-file policy и DB-WAIT-CURSOR-01 сохранены. Нет production writes/ACL/registry/deployment.
SignalR запускается самой формой после load и не участвует в ожидании. Миниатюры — без DB stamps и отдельных TIFF/Wang/PDF/draft annotations; baked pixels остаются. Full-view/print/export/save сохраняют слои. Оригинальные TIFF недоступны; не ждать их и не требовать, не переносить raw logs/files/dumps в Git.
AGENTS/START/state/общий план — координатор. Новые отчёты каждого агента в своих audit directories52; после ordinary push остановиться для review.
