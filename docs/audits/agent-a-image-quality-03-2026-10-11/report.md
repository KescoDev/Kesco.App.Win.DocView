# Final scoped handoff — revision43, 11.10.2026

**SCOPED_HANDOFF_WITH_GATES.** Final product `9b7e14a5768efcaa57d393d8d9bfe3477ef27c29`, tree `13821a8df6d1859e6e9dade59f1bf531c4b91122`. [Final packages, hashes, exact evidence, scope and remaining gates](../../handoffs/image-quality-03/final-handoff.md). Both backend focused matrices184/184, no skips; final actual WPF mega TIFF26 checks and mega PDF21 checks per backend; protected logger receipt verified; independent B area oracle162/162 per immutable package, zero errors/mismatches at predeclared tolerance. This is not whole-GUI/domain/PDF-independent acceptance.

Implemented source-detail main/editor, streaming gray area quality, existing single worker-session reuse, observed detail close/dirty retry, current projection completion and stable refusal/ASCII contracts. Fresh authority/currentness retained, default cache OFF/schema checks OFF, fax paused. All final own processes exited normally, unique Local guards released; no foreign cleanup/protected-file edits. User authorized agent-branch docs merge; integration untouched. B9aaf2c59 old correction-package failures remain explicit gates. Exact source/memory/OS-fault limits are listed in the final handoff.

---

## Historical resumed/paused checkpoints (preserved)

# A-IMAGE-QUALITY-FOLLOWUP — текущая работа и исторический checkpoint

**Возобновлено по указанию пользователя.** Текущий статус — ACTIVE_IMPLEMENTATION_CHECKPOINT, не PAUSED. Новый product checkpoint `2b9b523c07fe80e6702c5ac2d7aeff58872ae797` включает detail штатного preview и исправления найденных регрессий. Актуальные результаты и остатки: [main preview checkpoint](../../handoffs/image-quality-03/main-preview-checkpoint.md). Ниже сохранён исторический отчёт об остановке; его список «что осталось» не является текущим состоянием реализации.

Revision43: product lifecycle 30214356, receipts/independent TIFF reference/heavy cancellation 1ea983d1. Detail ожидается до освобождения view; dirty-close refusal/retry исправлен и проверен Managed/Native 34/34. Actual mode-specific contract опубликован промежуточным docs-only handoff 5ee77289. Последний Native mega TIFF GUI — 26 проверок, включая crop/flip/filter, независимые pixels, фактическую backend identity, queued/active cancellation и recovery. Пакеты quality ещё готовятся; scoped внешний PDF oracle/whole-GUI repeats остаются Б, физический input и доменная visibility не закрыты. Интеграционную ветку А не меняет; merge документального c3517b05 в своей ветке разрешён пользователем.

11.10.2026, остановка по прямому указанию пользователя. **PAUSED_BY_USER / PARTIAL_IMPLEMENTATION**, ожидание корректировок. Не объявлять задачу завершённой, final acceptance или готовность к merge.

Ветка: `codex/agent-a-native-libtiff-2026-10-10`. Product checkpoint: `d71ff00c117a81ad6712e41a6dfba8a0a36c8b87`, tree `7225c92b7db28b8245c3fdc9b9cf3f2619be8b60`. Ни новой публикации, ни merge после остановки не выполнялось. Protected host и чужие untracked files сохранены.

## Что сделано

- Revision41 передана отдельным immutable handoff: product `8ddc8aa09a3b87a355f65acb995b1d7df30431ee`, report `54ea74b7`, clarification `e42d5cf3`. Frozen Managed/Native correction packages сохранены; ограничения фактического resize/профилирования не сняты. [Отчёт correction-02](../agent-a-image-corrections-02-2026-10-11/report.md), [уточнение annotation producer](../../handoffs/image-corrections-02/annotation-producer-clarification.md).
- Редактор: работающий overview + отдельный source ROI при недостаточном разрешении overview. TIFF ограничен native pixels; PDF использует source points. Геометрия переиспользует существующее отображение crop/D4/DPI/scroll; детали размещены под существующими overlay в координатах всей страницы. Панорамирование сохраняет overview. Запрос ROI не меняет graph/history/crop экспортируемого документа.
- Актуальность detail проверяется по page/graph revision/annotation filter/region/output/текущему intent и authority перед публикацией. Одна coalescing очередь: active overview → detail → thumbnails; старый detail отменяется. Рендер не выполняется из getter/layout. Ошибка detail видима, overview сохраняется, бесконечного автоматического retry нет.
- TIFF 1-bit/Gray8: потоковое area coverage по фактическим sample tags для MINISWHITE/MINISBLACK, fractional/anisotropic reduction, strip/tile. Нет full-source BGRA. Raw blocks не декодируются повторно из-за random sampling. Существующие ограничения неподдерживаемых вариантов сохранены. [Контракт и бюджеты](../../handoffs/image-quality-03/quality-contract.md), DIV-167.
- Unmodified `All` editor rendering переиспользует существующий сериализованный `ProcessPageRenderer --stdio` для sealed private lease requests. Filtered/modified annotations остаются one-shot. Preparation/export не переведены в session. Каждый source/native document закрывается после запроса. При close provider завершает render worker до освобождения lease. Сохраняются 20s deadline/512MiB job; crash/restart/неподтверждённый cleanup отслеживаются.
- Actual annotation-render producer теперь собирает и передаёт worker stages; реальная регрессия проверяет All и Hidden. Не переносить эти данные на прежние frozen packages.
- Собственный bounded corpus runner сравнивает one-shot/persistent через одинаковый worker, подтверждает hashes/source immutability/EOF exit. Корпус не создавался: 119 — **200** страниц; scan-1000/mega-1000 — **1000**; mega-8 TIFF — 8×12000×16000; также существующие 1000-page/mega PDF.

## Что проверено

Все перечисленные запуски выполнены под собственным finite supervisor с нормальным завершением, без forced cleanup; собственные mutex возвращены, процессы завершены. Evidence root: `C:\docView_migration\artifacts\DocView-A-NativeTiff-73693fed55e44f1486692e6977c93a67`.

| Evidence | Результат / граница доказательства |
|---|---|
| QualityManagedSession2 / QualityNativeSession2 | По 14/14, 0 skips: реальные private requests, same worker, controlled owned between-request crash, restart, одинаковые pixels, dispose/exit/exclusive source; producer stages All/Hidden |
| QualityManagedDetailFailure1 | 44/44 geometry/view-model/coverage, включая безопасный отказ detail, отсутствие retry spin и восстановление через Refresh |
| QualityManagedGuiBuildSession4 | Сборка latest WPF/GuiProof успешна |
| QualityManagedGuiTiffMegaSession4 | 12 actual WPF/real-worker checks; все pixels detail сравниваются с независимым raw strip reference, также pan/rapid-pan/turn и owned close |
| QualityManagedGuiPdfMegaSession1 | 12 actual WPF/real-worker checks, source ROI/pan/rapid-pan/turn/close; независимый PDF pixel oracle ещё отсутствует |
| QualityManagedOneShot1 / QualityManagedPersistent1 | Все 9 frames совпали, исходные hashes неизменны, 9 worker launches против 1 |
| QualityNativeOneShot1 / QualityNativePersistent1 | Все 9 frames совпали, исходные hashes неизменны, 9 worker launches против 1 |

Последние GUI используют simulated metadata/authorization (`Sql=false`), реальный файл/worker/WPF. Это не production/domain acceptance. Worker SHA256 latest Managed GUI: `47B1A3E8555BA797D9BD9F0348AA27B6BC394DABFE4EC165E7E5BED245DB5722`.

Более ранние focused проверки: Managed 165/165, Native 164/164; они предшествуют последним session/error edits и **не являются полной финальной проверкой checkpoint**. Более ранний Native mega-TIFF GUI имел независимый source reference, но также предшествует последним transport edits. Сборка/тесты не подменяют оставшуюся матрицу.

Разовые representative timings: Managed last1000-thumbnail 318→44ms, mega ROI 430→106ms; Native 268→31ms и 345→95ms. Полная таблица и ограничения в [session checkpoint](../../handoffs/image-quality-03/session-lifecycle-checkpoint.md). Это wall transport/render/hash и дополнительно process exit в one-shot, не чистый launch/decode CPU и не весь GUI. Повторов для статистического вывода недостаточно.

## Что осталось

1. Source-detail для **штатного main preview**: ещё не реализован. Подтверждённая возможность растяжения overview выше его разрешения остаётся; source geometry PDF points нельзя подменять stamp grid. ThumbnailTilePanel не переписывался.
2. Последняя полная focused TIFF/PDF/Wang/compatibility матрица на одном финальном source для обоих backend; последние detail-error изменения проверены Managed, не полным Native прогоном.
3. Actual GUI latest-source Native и дополнение обоих backend: crop/flip/annotation alignment, rapid page/document/zoom switches, close во время активного render, контролируемый crash во время **активного** запроса. Между запросами crash/restart уже проверен.
4. Независимый PDF source-region pixel oracle; TIFF oracle уже работает. Native physical DPI/physical input resize/lost capture/отмена остаются отдельными непроверенными gates.
5. Три полных representative повтора и независимые выводы Б по whole-GUI timings/clock/loss/API coverage; один corpus pass не заменяет их. Отделение launch/ready/open/IPC/copies и aggregate process-memory observations ещё неполное.
6. Финальная сверка рекомендаций/source map, полные measured aggregate budgets/совместимость/report.json; immutable final quality Managed/Native packages **не опубликованы**. Correction-02 packages не менять.
7. Реальный domain/SQL GUI для heavy IDs: текущему principal они не видны в `vwДокументы`, хотя backing rows/files имеются. Не создавались новые rows/grants и не менялись views. USER_DEFERRED внешние mail/print/fax/scanner/domain сценарии остаются; факсы paused. Full-page cache default OFF/schema checks OFF/default Managed сохранены.

Сейчас работа остановлена **пользователем**, а не ожиданием Б или shared stand lock. Новых прогонов/правок/публикаций до корректировок не начинать. Последние GUI guards явно освобождены; чужие процессы/файлы не очищались.
