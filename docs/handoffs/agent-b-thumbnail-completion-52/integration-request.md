# B52 — exact integration request

Перенести после review **92ceb0e311b147275598c29fa488d653f7b4f869**, tree **1b282ed3c48a62e92f31a9160afc1cac2b2c031b**, из `codex/agent-b-found-tiff-2026-10-12`. Report commit отдельно, product после этого SHA не менялся. [Отчёт](../../audits/agent-b-thumbnail-completion-52-2026-10-12/report.md), adjacent JSON — evidence точного source.

B51 adapter/editor/cache/coordinator gaps теперь реализованы непосредственно в назначенных B52 файлах. Не переносить старые proposals вместо новых implementations. Viewer/editor explicit thumbnail ports, проверка worker ack, annotation-independent cache и overlapping viewport lifetime подключены end-to-end. `CancelPending` сохраняет terminal failure source identity; explicit refresh и source change дают новые attempts. 148 focused tests/backend, actual viewer/editor TIFF/PDF и настоящий IPC обеих конфигураций прошли.

Additive shared contracts: IThumbnailImagePageRenderer / IEditingThumbnailArtifactRenderer, ThumbnailRenderException, RenderEditingPage.ForceRefresh; DatabaseAwareDeadline (default SQL120 / phase-aware outer budget) и borrowed DocumentContentCatalog.ThumbnailDiagnostics common sink. Annotation edits обновляют full view, не base thumbnails. Не переопределять source authority/cancel/full cache semantics при merge.

**Обязательный remaining handoff А:** [sql120-a-handoff.md](sql120-a-handoff.md), exact60-file `sql120-a-direct-budgets.patch`, conservative `sql-budget-inventory.csv`. Б не применял изменения в A-owned files. Проверка patch без применения: `git apply --check --unidiff-zero ...` PASS. А сверяет свой exact source и переносит phase-aware budgets, включая AccessService/SessionFactory/PropertyService и linked-helper variants; сохраняет caller/lifetime/cleanup и non-SQL deadlines. Whole-project SQL120 до этого **INTEGRATION_PENDING_A_SQL_BUDGETS**, не PASS. Б central boundaries/B-owned budgets + actual read-only35s SQL проверены.

Frozen DatabaseActivity / DatabaseWaitCursor файлы65bd1720 не менялись. Shared Program/MainWindow/dispatcher/focus/browser А не редактировались. Thumbnail resize/error feedback исправлен на B-owned route; исходный dispatcher-paused crash остаётся отдельной задачей А. DIV/common registry не редактировались.

REAL_NOT_VERIFIED сохраняется для10 исходных TIFF incidents и причины реального expected5/actual4. Контролируемый replay не исправляет настоящую metadata. Actual surfaces используют controlled metadata/authorization/stamp port; нули composition counters не считать доказательством реального SQL workload. Прежний corpus73 evidence не выдавать за повторный прогон нового SHA.

Оба finite final WPF probes завершены, owned cleanup verified, STAND_RELEASED. Protected user source и untracked experiments сохранены. Б остановится для coordinator review после обычного push этой ветки; integration/main/refs А не изменяются.
