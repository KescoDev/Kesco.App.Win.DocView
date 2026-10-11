# A-POSTMERGE-46 — проверить объединённую базу, закрытие окна, затем консоль

Прямое поручение пользователя 11.10.2026 22:47 МСК разрешает merge при частичной сдаче Б и поручает А критические исправления прежде консоли.
Рабочая ветка: **codex/agent-a-postmerge-console-2026-10-11**. Exact merge SHA закрепляется координатором в activation ниже. Старые ветки А/Б не являются рабочими для этого этапа.
[Review и ограничения доказательств](../audits/merge-revision46-2026-10-11/coordinator-review.md).

## 1. Проверка exact merge

Сначала зафиксировать HEAD/tree/status/submodule pins, не трогая локальные/untracked эксперименты; перейти в назначенный checkout без reset/clean/force/rebase. Integration/main для агента read-only, обычный push только своей новой ветки.
Собрать Managed и Native .NET10 WPF по штатным командам с schema/column checks OFF. Проверить affected tests, реальный --console=GUI+observer, повторный запуск/SingleInstance focus, независимое закрытие observer, Escape/resize и оба output context menus. Новый folder picker и console save dialog входят в latest source8aaadc7f: cancel/accepted path/binding/guard и controlled local output проверить на объединённой сборке.
Проверить source-selected export119 и large TIFF путь, TIFF/PDF editor/preview, source hashes и owned cleanup. Старую frozen pair5639573d не заменять и её PASS не переносить на новый бинарник без явного evidence.
Отдельный merge-validation.md должен предшествовать console feature commits и сохранять ошибки baseline. Не объявлять Full matrix закрытой этой короткой проверкой.

## 2. Приоритет — B45-CLOSE-122

Это потенциально критичный lifecycle defect, требующий локализации; наличие product bug не установлено. Нужен причинный вывод, затем узкое исправление соответствующего слоя.
Материалы:
- docs/handoffs/gui-profiling-01/revision45-final.md.
- docs/audits/agent-b-gui-profiling-revision45-2026-10-11/FullManaged-6d09/ и FullManaged-third evidence внутри отчёта/runs.
- docs/audits/agent-b-gui-profiling-revision45-2026-10-11/CloseLifecycle-Managed122/.
Измеренный runner6d093347, product5639573d; порядок119,124,123,121,125,37314,37315,37316,37317,122,120; сбой в третьем Full.
Один close во время Last-page load оставил окно enabled/page2; последующее IPC open нашло прежнее окно. 30 коротких циклов прошли и не объяснили исходный failure.

1. Проследить WindowPattern.Close→delivery→DocumentWindow.Closing→cancel/drain→Closed→registry removal→следующее activation/reopen. Сравнить исходный frozen package и merge при необходимости.
2. Добавить минимальную typed telemetry (correlation, exact HWND/PID/start/session, close request/Closing entered/cancel reason/phase end/Closed/registry removal; monotonic timing) по обе стороны границы, без sensitive values в protected files. Это расширение наблюдаемости, не изменение поведения ради теста.
3. Сверить факт входа Closing: в исходнике после allowClose guard сразу IsEnabled=false. Enabled state receipt не доказывает зависшую DisposeAsync; проверить delivery/setup/stale HWND, command guards/close cancellation/порядок activate. Main WM_NULL не является достаточным proof отзывчивости child window.
4. При подтверждённом product defect исправить lifecycle/cancellation/ownership без синхронных ожиданий UI, потери draft, повторного скрытого Close и force-kill. При подтверждённом runner defect исправить только ограниченный close/input/identity route и дать negative control, не менять product бессмысленно.
5. Actual regression: один close при загрузке, фактический Closed/удаление registry entry, новый open даёт новый ожидаемый lifecycle/page state; busy/rapid close/reopen/late results/owned workers и cleanup. Сохранить original failure. Deadline finite, только свои PID/start/session; не увеличивать timeout, не retry-until-green и не засчитывать cleanup как закрытие.
6. Не проводить бесконечные полные серии. Сначала source+focused instrumentation; при отсутствии короткого repro выполнить конечный план с исходным порядком/нагрузкой, приложить результаты. Невоспроизведённый случай остаётся OPEN, а не FIXED. Если причина остаётся неизвестной — короткий handoff координатору с конкретным недостающим evidence; консоль пока не объявлять главным выполненным этапом.
7. Остальные runtime failures объединения с риском сохранности данных/закрытия также исправить первыми, отдельными коммитами.

А получает исключительное право на минимальные необходимые изменения product lifecycle и внешнего merged CloseLifecycle/runner diagnostic path, related tests/scripts. Б на паузе. Не переименовывать/перегенерировать старые evidence. Protected DocumentEditingHostService.cs не редактировать; если необходим, передать точный proposal координатору.

## 3. Консоль после проверки/критических исправлений

Когда merge проверен и критичная причина устранена (либо доказана ошибка измерения/runner, а product корректен), без нового согласования выполнить [A-POSTMERGE-CONSOLE-FILTERS-01](agent-a-postmerge-console-filters-2026-10-11.md).
Статус этого feature теперь AFTER_CRITICAL_REVIEW в назначенной новой ветке, а не ожидание будущего merge. Сначала всё из секций1–2, затем отдельные console commits. Все ранее утверждённые требования сохраняются:
- Важность Все уровни / Ошибки и предупреждения / Только ошибки; источник и детализация отдельно.
- Быстрые наборы, SQL duration строго>N мс, connection identity, SQL-text/procedure/function-in-batch, AND между условиями, видимое состояние/сброс/сохранение/keyboard/Esc.
- Console raw без маскирования; полный защищённый file stream не зависит от фильтров. --console сопровождает GUI, SingleInstance прежний.
- Включить новый report-save dialog в реальную интеграцию фильтров/export без смены file/export policy.
Ownership console roots/SQL diagnostic producers/tests/docs теперь у А. Legacy ownership Б не действует для этого этапа.

## 4. Что сохраняется остатком

Full Managed не3/3, Native Full не запускался; это не условие бесконечного ожидания merge, уже разрешённого пользователем, но и не PASS.
Б остановлен, не запускать за него полную профилирующую кампанию/обновление всего ZIP автоматически. Дополнительные independent Wang/fonts/layers/atomic-output и incomplete tool bundle задокументировать в outstanding list; broad performance changes не включать в критичный fix без причины.
Signature.Read5794/5812/5790 — observed count, не доказанный дефект; не удалять обязательные reads/не вводить cache ради ускорения.
Факсы paused, native archive overwriteADR0007 не включать, SQL server-visible patterns/schemaOFF/cacheOFF/defaultManaged и неизменные ограничения сохраняются.

## 5. Сдача

docs/audits/agent-a-postmerge-revision46-2026-10-11/:
- merge-validation.md: exact baseline/tree, обе сборки, changed-file→checks, реальный runtime или честный BLOCKED.
- close122.md + report.json: reproduced/not reproduced, cause, owner, fix/regressions, original/new pins, unresolved risks.
- console handoff по ранее утверждённому task в его reports root, отдельные feature commits.
Публиковать обычным push своей новой ветки; итоговый review/merge делает координатор. Публикация задания не запускает внешнего агента.
