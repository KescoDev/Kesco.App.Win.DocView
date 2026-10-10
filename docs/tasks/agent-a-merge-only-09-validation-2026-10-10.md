# ОТМЕНЕНО — 10.10.2026 14:12 МСК, revision37

MERGE-ONLY-09 НЕ ВЫПОЛНЯТЬ. Разрешение А на integration push отозвано. Оба агента продолжают свои ветки по [новому плану](non-fax-completion-r2-plan-2026-10-10.md), [А](agent-a-non-fax-completion-r2-2026-10-10.md) и [Б](agent-b-ui-completion-r2-2026-10-10.md). Уже начатый own invocation безопасно завершить/отменить и drain, diagnostics сохранить. Никакого нового merge. Факсы только как доказанный non-fax blocker по новому плану.

---

## Историческое отменённое задание

# MERGE-ONLY-09 — агент А: проверить объединение логики и UI

**ACTIVE, revision36.** Рабочая ветка **codex/docview-rewrite**. Б **WAIT_MERGE_ONLY_09**; прежние функциональные задачи09 завершены handoff, не продолжать их в этой проверке.

Product merge **460b4ac12fec98a6f0fc8cff0b7ee1e1ec4c323d**, exact tree **3e392fcabbaba434f08eb3dc5f3e79bfb41d4f02**.
Parents: integration 2da3bcfaf523a4a2d0164d3039e7df5c953b3161; А b20e888313a3c09be861cbb5cc4f93e30cd053fb; Б f24dbdb71aebec4563441ee7f72b962b7a86a8da.
425 changed files,53 product paths,0overlap;3078 leaf entries сверены координатором с точным объединением. Дополнительный assignment commit меняет только docs. [Source review](../audits/merge-09-2026-10-10/coordinator-review.md).

## Цель и допустимые изменения

Проверить, что два принятых scoped пакета собираются и совместно работают на **одной новой общей сборке**. Найти/исправить только причинно доказанные merge regressions и необходимые дефекты validation harness. Это не поручение закончить non-fax backlog и не полная production/B20 приёмка.

Временно разрешены ordinary commits/push в integration только для causal merge corrections, необходимых узких проверок и собственного отчёта. Прежнее исключительное владение35 не мешает конкретной доказанной merge correction в любом затронутом non-fax файле; это не передача всего UI/backend backlog. Право заканчивается с handoff. Б в это время product не меняет.

**Факсы полностью paused**: не wiring, не UI, не localizations, не targeted fax tests/proofs. No main/legacy/submodules/tags/protected DocumentEditingHostService.cs edits; local/untracked/experiments сохранить. No reset/clean/force/rebase. Не применять автоматически patches из docs/handoffs ни одного агента.

## 1. Exact source и сборка

Сохранить текущие изменения перед безопасным переходом на origin/codex/docview-rewrite, отдельный worktree при необходимости. Проверить product merge и assignment HEAD, отсутствие незаявленных src/tests changes. Считать source/tree и actual executable/loaded DLL hashes (WPF/Core/Application и затронутый journal worker).

Одна affected Release WPF build и необходимые affected probes/worker. Использовать существующие finite owned wrappers; cache/schema/column checks OFF, no publish/reinstall. Existing5 analyzer warnings в tests отдельно от новых ошибок. References/probe copies должны брать эту общую сборку; старые A/B binaries не являются merged proof. Фактически загруженные assembly hashes занести в receipts, не только hash пути перед запуском. Разные informational-version builds не объявлять byte-identical.

## 2. Адресные regression проверки

Определить компактный фильтр по changed dependencies; не запускать FullTests/benchmark и не повторять старые100tests без объяснения необходимости. За один targeted run покрыть реальные границы:
- Native new Save и Copy: immutable owner/draft/key/revision/selected stable IDs до actor/access await; stale peer revision/selection/cancel/unchanged whole/subset; sole consumer refusal после capture. Существующий tools/validation/non-fax-logic-09 SaveProof содержит10Save/7Copy cases, повторять без расширения матрицы.
- Mail/print/download общий CaptureArchiveOutputAsync: свежая authority не заменяет первоначальный intent; no preparation/write на stale/cancel/denied; captured destination identity.
- Fragment exact capture и ранний RetainPageRemainder refusal до actor/access/discovery. Это проверка сохранённого gate, не включение SavePart.
- Aborted journal: known reason сохраняется после restart/terminal cleanup, historical no-field читается; новые неверные reason/phase/transition отклоняются; actual worker использует новую Application. No replay, no guessed success, downgrade old-reader compatibility не заявлять.
- Profile reset/Help reader/selection geometry — existing focused tests только в объёме, нужном для общей Core/WPF сборки; никакого нового UI wiring.

Tests count — unique tests, без суммирования GUI assertions и повторных прогонов. Первые failures сохранить отдельно от итогового результата.

## 3. Совместные production views и внешний вид

А-owned logic теперь вызывает B-styled views. На безопасных synthetic/recording ports проверить actual compiled entry/views, включая:
- native archive chooser→Save/rendition/recovery/completion: сохранились commands/CanExecute/default-No/Close/owned drain, читаемы кнопки и status на обычном и minimum size;
- ScannerAdd actual handler→ScannerWindow и captured target при смене shell selection, parent close/cancel/release. Физическое сканирование не выполнять;
- Help actual owned StartupNewsWindow: независимый caption/lifetime и unavailable reader без внешнего URL. Help/F1 menu пока НЕ подключены;
- styled Print/Mail/Incoming — по одному репрезентативному существующему сценарию, только если требуется для changed helper/bindings; no physical submission/send;
- RU/EN/ET changed action captions, default/disabled/focus и соответствие видимых подписей выбранному языку без изменения пользовательского/SQL текста. Использовать literal expectations для конкретных новых ключей; существующий translator API не менять.

Использовать existing B probe/105-file source contract audit если нужен check сохранения handlers/bindings. Contract audit baseline 2da3bcfaf523a4a2d0164d3039e7df5c953b3161; не называть source token comparison поведенческой приёмкой. Actual screenshots лично посмотреть, raw PNG оставить вне Git. Не повторять426screenshots/весь147path inventory. Native96 с фактическим GetDpiForWindow достаточно для этого merge scope; недоступные125/150/200 не симулировать как native PASS.

Если нужна проверка main/child selection/settings после shared helper — взять исправленные A runner ActualReadiness/ActualNonFaxWindows, exact source follow-up0757ef1863c58f40c009307789a3933f1e434f61 уже включён в merge. Owned UIA focus и window-ancestor lookup обязательны; старый harness foreground/duplicate-ID failure не превращать в product regression. Не повторять общий GUI sweep.

## 4. Отличать merge regression от известного backlog

До запуска прочитать оба reports, A gui-follow-up и B agent-a-findings.md. Уже известны и **не исправляются этим заданием**:
- LOGIC09-P1-REMAINDER: нет native retained-remainder owner/review/restart/cleanup. ADR0007 ordinary/previous/source-remainder overwrite disabled.
- LOGIC09-P2-STAMP: административный crop-to-stamp maintenance; LOGIC09-P2-SCAN-IMAGELESS: native target без изображения.
- LOGIC09-P2-UI-HANDOFF:7неприменённых A patches (Help/F1/ScannerAdd/ResetColumns/ZoomSelection/fragment constructors/composition). Они остались в docs, реальных UI routes этим merge не добавлено.
- H01 print chooser visual proposal и H04 shared demo root lifecycle seam — будущая функциональная/визуальная работа.
- H02:9existing Combo Escape failures; H03:WebSelectionWindow synchronous Closing reentrancy. Координатор сверил, что соответствующие handlers/cleanup не менялись visual patch. Эти failures существуют до merge; их не скрывать словом PASS. Не гонять заведомо fatal web case без конкретной необходимости сравнения.
- B native DPI/ENET foreground/accessibility/body/status localization gaps; UI runtime legacy comparison NOT_RUN; existing unstyled recovery action в DocumentArchiveReviewWindow остаётся visual follow-up.
- HTML renderer/source decision, real domain/operator/SQL2008R2/Report/EWS/UDC/printer/scanner/publication, original native intermittent fixtures — прежние отдельные gates. Факсы отложены целиком.

Новый отказ сначала классифицировать: merge-caused / pre-existing product / harness / environment. При необходимости выполнить **минимальный** тот же сценарий на pinned parent и merge, фиксируя источник и hashes. Нельзя назвать известный H02/H03 «environment» или объявить весь продукт без дефектов. Если есть новый blocking product defect, происхождение которого не удалось установить, статус BLOCKED и exact finding; не автоматический PASS.

Не применять handoff proposals, не «заодно» исправлять старые P1/P2. Если обнаружена настоящая regression — минимальная correction, affected verification на конечном SHA, затем продолжить проверки. Не добавлять sleeps/бесконечные retries/timeout inflation.

## 5. Стенд и итог

Каждая invocation конечна: уникальный Local mutex, private TEMP, собственные PID/starttime/session/descendants, supervisor/job, drained pipes, actual whole-tree exit, finally mutex release. Общих locks/очередей стенда нет, чужие процессы/файлы не трогать. Не менять общий desktop/DPI/sessions. No real SQL mutations, external send/device effects. DS_buh не пробовать; registry-first independent DS, original SQL2008R2 patterns, common diagnostics/date/run logs<=3дня/SQL30s сохраняются.

Отчёт:
- docs/audits/merge-only-09-2026-10-10/agent-a-report.md;
- docs/audits/merge-only-09-2026-10-10/agent-a-report.json.

Поля: product/assignment/tested source+tree, corrections list (пустой если не нужны), commands/filters/unique results, actual loaded binary hashes, first failures/classification, final runtime gates, own cleanup counters, remaining_merge_defects и отдельный pre_existing_backlog. Raw logs/TRX/PNG/fixture contents вне Git; безопасный manifest/receipt hashes.

**PASS_MERGE_ONLY** лишь при успешной affected сборке/нужных combined checks и0remaining merge regressions. Это может сосуществовать с перечисленными незакрытыми pre-existing gaps, но не с непроверенным новым blocking failure. После отчёта обычный push integration и остановка для coordinator review. Новые ветки/функциональные задачи самостоятельно не начинать.
