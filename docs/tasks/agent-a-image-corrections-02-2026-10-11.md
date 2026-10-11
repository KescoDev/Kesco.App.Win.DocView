# A-IMAGE-CORRECTIONS-02 — product, диагностика и resize

Ветка: codex/agent-a-native-libtiff-2026-10-10. Продолжить текущую реализацию после 2fa7c52956b250e7e506c8f674a48172e234ccf4. Прочитать AGENTS.md и [общий порядок revision41](image-profiling-corrections-2026-10-11.md). Новое задание имеет приоритет над прежним ограничением «только native codec + telemetry» в перечисленных ниже путях. Факсы paused. Merge не выполнять.

## Материалы

Собственный report/handoff native-libtiff-01 и отчёт Б по immutable 7f8173bd3c55ba29ef6cacf31ac7bd7b6340b266:
- docs/audits/agent-b-gui-profiling-01-2026-10-10/report.md и report.json;
- docs/performance/gui-profiling-01/{steps,averages,weakness-register,operation-coverage}.csv;
- docs/handoffs/gui-profiling-01/editor-library-share-contract.md;
- docs/handoffs/gui-profiling-01/resize-commit-task-proposal.md.
Читать из чужого ref, не переносить moving branch. Полные source logs/evidence — по путям handoff Б на стенде; не коммитить raw data.

## Владение

Разрешены причинно необходимые изменения в своих imaging/native/build roots предыдущей задачи; src/DocView.Infrastructure/DocumentOutput/, относящихся к print Application/Domain contracts, Infrastructure/Editing/Content и Presentation.Core editing/content/search; WPF DocumentEditorSurface/Window, DocumentContentSurface, ThumbnailTilePanel, MainWindow/WorkspacePanelSplitter, source search windows/workflow и связанной view-specific resize инфраструктуре. Пути уточнить по реальному дереву.
Неограниченное редактирование src этим не разрешено: каждый изменённый файл связать с пунктом/reproducer. Product tests для этих исправлений принадлежат А. Shared build props/targets остаются А. Protected DocumentEditingHostService.cs не изменять; не обходить запрет переносом/переименованием его кода.
Б owns весь tools/validation/gui-profiling-01/ и собственные profiler tests/reports. Свои новые материалы: docs/audits/agent-a-image-corrections-02-2026-10-11/ и docs/handoffs/image-corrections-02/.

## 1. Отказ подготовки печати — установить причину и исправить подтверждённый дефект

В baseline все 10 подходящих документов × 3 дали DeliveryRefusalException. Физическая печать не выполнялась.
Воспроизвести штатное открытие chooser из редактора. Протащить конкретный typed issue/code с operation/request correlation через существующий error/logging путь; не оставлять только имя exception или generic «Не удалось завершить действие».
Разделить: legitimate refusal по фактическим правам/состоянию, недоступная конфигурация стенда, дефект capture/admission/selection/lifetime. Отказ не превращать в успех и не обходить проверки.
Если это product bug — исправить минимально, подтвердить подготовку chooser и отмену на TIFF/PDF, корректный отрицательный случай и сохранность исходников. Если это stand prerequisite — точно назвать его, доказать и показать доступный положительный сценарий без выдуманных credentials/permissions. Реальная внешняя недоступность остаётся именованным gate, не ложным PASS.
Тест на исправленную причину и отмену/lifetime при необходимости, без физической печати.

## 2. Search/splitter — совместная диагностика без подгонки продукта под runner

ID-search timeout × 3; splitter TIMEOUT/PASS/TIMEOUT. Это пока не доказанные UI hangs.
Сверить automation route с actual SourceSearchWorkflow/SourceSearchWindow и automatic child editor, readiness, модальными/owned окнами, состоянием focus и geometry bounds. Приложить последовательность событий для Б.
А исправляет только подтверждённый product дефект; runner меняет Б. Не добавлять sleep/новые побочные эффекты в приложение для прохождения неверного теста. Не менять normal input semantics ради SendMessage runner.
Для splitter проверить исходную геометрию, clamps/min-max, восстановление и persisted preferences; возможную ошибку Б (нет finally) не выдавать за product bug.

## 3. Плавное растяжение — отложить дорогую работу до завершения жеста

Взять предложение Б как исходную гипотезу и проверить реальные владельцы layout/loading. Preview уже имеет ShowsPreview=true; повторное добавление не считать результатом. Приоритет: Editor thumbnail lane, затем main splitters и тяжёлый resize формы.

- На начало actual mouse gesture сохранить исходную геометрию, anchor/selection и revision владельца.
- Во время удержания показывать лёгкий preview и последнее желаемое положение. Не ставить decode/SQL/SMB/rebuild коллекций/preferences на каждый delta; не копить очередь размеров.
- После успешного release выполнить один логический commit последней геометрии; одна актуальная batch/generation тяжёлой работы может содержать несколько нужных thumbnail requests — не требовать буквально одного decode.
- Cancel/Esc/Unloaded/закрытие и потеря capture завершают lifecycle; отмена не публикует устаревший результат. Явно определить потерю capture и восстановление.
- Resize рамки окна, keyboard, maximize/restore, DPI и UIA требуют своих корректных lifecycle/coalescing путей. Debounce, срабатывающий при зажатой мыши, не заменяет commit-on-release. Не отключать весь WPF layout и не блокировать независимые уведомления/отмену.
- Сохранить virtualization/recycling, границы размеров, страницу, выделение, scroll anchor и актуальность новых видимых thumbnails. Не применять синхронный UpdateLayout на каждом движении или неуправляемые фоновые задачи.
- Если граница уже соблюдается — документировать доказательство, не переделывать ради новой архитектуры.

Добавить ограниченные correlated resize begin/commit/cancel, generation и счётчики resize-driven expensive requests в существующую диагностику. Различать уже выполнявшуюся и новую resize-driven работу. Не логировать каждый пиксель.

## 4. Измеряемые узкие места и честная telemetry

Разобрать compound thumbnail reflow/scroll 10–12.4 s, PDF1000 editor-open 9.52 s, frequent Signature.Read/Content.ImagePage/Stamp.Page. Эти суммы включают вложенность/параллельность и не доказывают избыточность fresh rights reads.
Исправлять только доказанные дубли/устаревшую работу/последовательность независимых операций/дорогую UI публикацию, с before/after evidence. Не расширять до общего SQL переписывания, не включать cache. Если ускорение не подтверждено — честно оставить finding.

Согласовать с Б минимальную additive telemetry для whole-app границ и library share. Текущие MetadataDirectory/ReadDecodeCombined/WorkerRoundtrip inclusive timings не дают pure-library/QPC intervals.
Выдавать фактические intervals direct library calls, parent/request/action correlation, monotonic clock/frequency, actual backend, completeness/loss. Library call, внутри которого выполняются file callbacks, не выдавать за exclusive compute/decode CPU. Ограничения разложения описать.
Не имитировать корреляцию близостью UTC timestamps. Способ связывания runner action с product operation и clock validation описать в handoff; при невозможности доказательства долю оставить UNKNOWN с причиной. Не делать tracing обязательным для обычного запуска и не включать debug injection, обходящую права.
Обновить forwarding diagnostic events editing parent, если отсутствующий forwarding мешает фактическим измерениям. Сохранить bounded lifecycle/overhead, симметрию Managed/Native.

## 5. Проверка и передача

Сначала focused регрессии подтверждённых дефектов и обе сборки. Прежние 91/backend использовать как релевантную codec gate при затронутом backend/build; не наращивать бессмысленный общий suite.
На реальном GUI проверить chooser/cancel, search и resize с физическими mouse gestures (не только UIA Transform), удержанием, Esc/close/lost-capture, keyboard/DPI. Основную полную серию выполняет Б; локальные targeted проверки А её не заменяют.
Проверить default Managed, Native без silent fallback, bounded missing/wrong shim failure, SingleInstance/focus после смены package. Никакого второго primary из-за backend suffix.
Передать два final packages одного clean source/tree с hashes, manifest, actual runtime identity и updated capabilities/measurement limitations. Старые packages не перезаписывать. Build/output separation сохранить.
Проверить clean source runner compatibility по пункту 5 общего порядка: exact runner Б против build props А, без изменения/публикации чужого кода. Найденный runner defect отдаётся Б.

Отчёт report.md + report.json: product source/tree, changed files→finding, root causes, before/after raw measurements, focused tests/GUI outcomes, typed refusal evidence, resize generation counts, package paths/hashes, telemetry limitations, remaining gates. Отдельные статусы FIXED / LEGITIMATE_REFUSAL / HARNESS_ISSUE / EXTERNAL_GATE / NOT_REPRODUCED с доказательствами. NOT_REPRODUCED не считается устранённым дефектом.
Обычный commit/push своей ветки; handoff Б по immutable SHA. Не объявлять Native победителем без его сравнения. После передачи не начинать merge.
