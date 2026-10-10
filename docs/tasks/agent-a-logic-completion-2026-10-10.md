# A-LOGIC-COMPLETION-09 — весь оставшийся нефаксовый функционал

**ASSIGNED, revision35.** Ветка **codex/agent-a-logic-completion-2026-10-10**, общая принятая база **ecb5ffbf9990fbf7b1323de16eba82822ac825bb**. Прочитать [общий план](non-fax-logic-ui-plan-2026-10-10.md) и [exact ownership](non-fax-logic-ui-ownership-2026-10-10.json). Merge08 завершён, не повторять. Вся прежняя native/backend область Б теперь твоя; Б занимается только UI. Факсы полностью отложены, включая C08-I1.

## Результат

Завершить всю оставшуюся **доступную по существующим контрактам нефаксовую логику** DocView: реальные команды/consumers, сохранение и восстановление, редактирование/вывод/электронные формы, запуск/IPC/окна, настройки, поиск/папки/сообщения/подписи. Не ограничиваться новым аудитом или переписыванием статусов. Уже выполненное не реализовывать заново. Действительно требующие решения/внешнего оборудования пункты отделить от доступных и закончить доступные независимо.

Первый проход рассчитан примерно на8часов полезной работы + резерв; работать непрерывно по приоритету, без паузы после каждого пункта. Не придумывать работу, чтобы заполнить часы.

## А0. Единственная актуальная карта остатка

В начале быстро сверить текущий код с:
- docs/migration-progress.csv, docs/migration-command-map.csv, docs/migration-context-map.csv;
- docs/audits/b01-b18-gap-audit-2026-10-09/{findings.json,remediation-backlog.md};
- docs/audits/b01-b18-remediation-2026-10-09/closure.json — **исторический stop snapshot, не текущая истина**;
- docs/features/native-save-forms-completion/{acceptance-matrix,integration-handoff}.md;
- docs/features/runtime-settings-completion/{consumer-map,acceptance-matrix,integration-handoff}.md;
- последние agent-a-desktop-integration, agent-b-native-contracts-fax и R1 reports, merge08 acceptance. В отчёте Б читать нефаксовые части; его прежний fax backlog не возобновлять.

Создать docs/features/non-fax-logic-09/closure-ledger.csv: ID/legacy source+symbol/current consumer+symbol/status/remaining implementation/owner/evidence/next exact dependency. Покрыть ВСЕ non-fax незакрытые строки B01–B19 и применимые DIV/command/context gaps, не только список ниже. Статусы различать: IMPLEMENTED_SCOPED, IMPLEMENTATION_OPEN, NOT_REPRODUCED, DECISION_REQUIRED, EXTERNAL_ACCEPTANCE_PENDING, USER_DEFERRED_FAX. Старое OPEN не переносить автоматически; новый FIXED — только с source и проверкой.

Уже имеются: native copy/delete/merge/mandatory completion, captured post-save form route, Report2005 imageless print, settings/DS/logs/startup consumers и desktop wiring. C08-R1 exact copy capture и C08-I2 captions закрыты. Сначала найти реальный остаток после них, не делать повторные адаптеры.

## А1. Закончить бизнес-цепочки native save/редактор/recovery — приоритет P1

Проверить реальные desktop→Core→Application→native границы для новых/печатных сохранений без previous overwrite, exact new-rendition copy, image/document/eform delete, merge, selected-page output и mandatory missing-group continuation. Доделать обнаруженный неподключённый или неполный нефаксовый путь, а не только standalone factory.

Сохранить captured origin/document/image/actor/revision/stable page IDs до await, fresh permissions/required facts, ровно один intended dispatch, cancellation/close/late result guards. Wrong actor/operation/identity, stale draft, known refusal, partial/Unknown и открытый fence не дают автоматического повторения. Существующие Aborted results сохраняют известную причину; finer recovery result types добавлять только если подтверждён конкретный пробел, с backward-compatible reader. Exact GUID recovery не берёт текущее выделение и не сканирует чужие journal files.

Проверить состояние source/dirty draft/selected remainder после первого commit, факт подтверждённых prefixes при completion, restart/parent close и отсутствие повторных optional действий. BGA-005/006/008/016 уже имеют scoped implementation: завершать лишь оставшийся кодовый gap. Не обходить ADR0007 для BGA-005/007: ordinary/previous printed/source remainder overwrite **не включать**, не переписывать принятый контракт. В ledger отдельно показать готовую new-rendition copy и отложенный replace.

## А2. Электронные формы, печать, mail/download/acquisition

Довести доступные нефаксовые команды: image и imageless eform print, current editor crop/subset output, selected pages, download/export, mail preparation, incoming/scanner save consumer. Реальная команда использует текущие original rights/audit/source contracts; image ID не выдумывать для электронной формы. Проверить side effects/lifetime по актуальным consumer seams, не объявлять external transport доказанным по recording port.

Report2005 producer/worker уже реализован и подключён; исправлять лишь обнаруженный остаток. UDC identity — actual document/form, сохранённый source paper/margins, owned child/preparation/release. HTML print-template renderer остаётся DECISION_REQUIRED/MISSING_SPECIFIC_SOURCE: не подменять экранным HTML/IE POC и не включать отсутствующий renderer. При отсутствии real Report/EWS/UDC/scanner/printer продолжить controlled implementation tests; физический вывод и новую публикацию не выполнять.

BGA-009/010/015/017: проверить, не остались ли реальные искусственные ограничения в доступном non-fax пути после прежних fixes (directory pagination, bounded output/unsupported PDF profiles, source-derived incoming contracts). Расширять только подтверждённый нужный формат/контракт; не читать архив целиком и не добавлять бесконечный buffering. Уже принятые scoped fixes не повторять.

## А3. Запуск, IPC, несколько окон и настройки

Проверить оставшийся BGA-001/B01.02 по source callback/replicate/requested document+page/tray/console/HideForm/SubForm. Устранить настоящую неполную dispatch/composition: authenticated same user/session/deployment, bounded admission/readiness/expiry/duplicates/shutdown, source no-op PrintDoc не превращать в неожиданную печать.

Довести per-window independent selection/page/thumbnail/preferences, notification open и owner close при pending work, optional committed form route без save replay. Work/Found/Catalog/Shared/child consumers не должны обходить требуемый selection revision/load ordering. Реальные OS keyboard/tray проверки выполнять в собственном доступном окружении; source/metadata не выдавать за OS input.

B19 settings consumers: non-fax language/message/workflow/load/links/barcode/news/printer/refresh и source preferences — Apply/Cancel/defaults/changed-fields-only, unknown reread, independent windows. Все бизнес-настройки/DS/logging/lifetime у А; тексты и layout у Б. Существующие controls/commands/API в B-owned views сохранить; новую потребность передать exact handoff, не править их конкурентно. No DS_buh probe, no invented fallback, common SQL diagnostics preserved.

## А4. Остальные команды и подтверждённые дефекты

Пройти оставшиеся non-fax business rows поиска/папок/работы/прав/свойств/связей/сообщений/подписей и corresponding contexts, сверить actual registered command→consumer с legacy. Исправить реальные неработающие/пустые handlers, незавершённые transitions или missing composition в своей области; UI skin оставить Б. Legacy intentionally inactive/no-op не превращать в новую бизнес-функцию.

BGA-018/BUI-F06 и BGA-019: текущая cold actual-worker/catalog readiness проблема требует адресного воспроизведения на exact source. Если её уже доказанно закрыли позднее — использовать pinned evidence; иначе установить причину и исправить. Не лечить sleeps/timeout inflation/retry loops, не запускать повторный зелёный benchmark. BGA-020/BUI-S04 визуальная геометрия у Б; если выяснится functional window-state причина в A file — твоя корректировка по exact handoff.

## А5. Проверка и handoff

После каждого связного исправления — affected existing tests, новый regression только для реального дефекта/важного boundary, affected build/format. Не повторять full suite/MERGE-ONLY-08/fax proof и не тестировать без изменений всё подряд. Для нового wired path — actual owned production view/entry на безопасных controlled ports, где возможно. Scope source/runtime/native/external отмечать отдельно.

Итог:
1. Реальные обычные commits в своей ветке; exact final product SHA/tree и changed paths.
2. docs/features/non-fax-logic-09/closure-ledger.csv и acceptance-matrix.md: весь остаток, что фактически реализовано, что проверено, точные оставшиеся ограничения. Не скрывать открытые code gaps за словом external.
3. docs/audits/agent-a-logic-completion-2026-10-10/report.md и report.json: source/tree/build hashes/tests first failures/cleanup/remaining. Открытый P1/P2 явно.
4. docs/handoffs/non-fax-logic-09/ — exact typed API / minimal patches для нужных B-owned views; foreign-file patch не применяется в этой ветке.
5. docs/proposals/non-fax-logic-09/registry-update.md — сверенное обновление общих CSV/DIV/state; сами canonical registries не менять.

Если всё доступное уже реализовано, подтвердить это конкретной сверкой и полезной affected проверкой; не выдумывать исправления. Не объявлять full production acceptance, не просить разрешение повторно для уже заданной обычной реализации. Затем завершить пакет отчётом, без самостоятельного merge.
