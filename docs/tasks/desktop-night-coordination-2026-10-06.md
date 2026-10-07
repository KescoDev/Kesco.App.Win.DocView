# Пакет на самостоятельную работу — 06.10.2026 23:55 МСК

Прямое поручение пользователя: дать обоим агентам работу примерно на8 часов. Длительность ориентировочная; не добирать её тестами или искусственными изменениями. Текущее назначение имеет приоритет над ожиданием после review и revision4.

- А: [A-DEV-05](agent-a-desktop-completion-8h.md). Завершить остаток04, затем без отдельной паузы выполнить workspace composition/display contracts. Это расширение разрешённого рабочего объёма, не автоматическая приёмка04.
- Б: [B-UI-04](agent-b-completed-dialogs-8h.md).31 готовый View плюс ограниченный локальный helper; оставшиеся menus/popups/catalog/search/folder visuals.
- [Revision5 whitelist](ui-parity-initial-whitelist.json) — единственный exact список резерва Б;13 принятых View blobs переданы А по [manifest](desktop-night-transfer-2026-10-06.json).5 неподтверждённых forms выведены из B editable scope. Pending/blocked forms нельзя объявлять готовыми по одному наличию пути.
- А не меняет31 View или публичные модели/поведение, от которых зависит visual batch Б. Б не меняет shell/content/messages/signatures/metadata/save/editor/FoundSearch/Lookup/QueryReview/SharedMembership.
- LegacyParityVisuals и CommandIcons immutable обоим. Прежняя полная freeze остальных workspace support снята только для А в A-DEV-05.
- Текущий product integration не выполняется; меняются coordination docs, в A узко переносится принятая source-основа Б. Screenshot evidence не переносится.

## Один интерактивный стенд

Не управлять одновременно общим desktop и не запускать конкурирующие mutation fixtures. Сначала использовать существующий согласованный exclusive lease стенда, если он есть. Если общего механизма нет, оба агента используют один Windows named mutex `Global\DocView.AgentAB.StandLease` в своём wrapper: атомарный захват и удержание всего GUI/SQL-fixture интервала, release в finally только после actual exit своих процессов. Имя общее для Windows sessions на этом стенде. Если права не позволяют открыть тот же mutex или legacy runner не участвует в lease — GUI/fixture не запускать параллельно, продолжать код и зафиксировать blocker; не ослаблять ACL. Разные машины с общей SQL fixture также требуют существующего общего lease/последовательного запуска.
Не менять общий supervisor; private wrappers в своих tools scopes. Не ждать lease с занятым UI, не получать его через kill чужого процесса, не снимать чужой lock по одному timeout. При занятости продолжать независимую разработку; по освобождении выполнить короткий подготовленный набор. Упавший владелец/abandoned mutex сначала требует проверки отсутствия оставшихся его процессов/fixture операции. Cleanup только собственных запусков. Никаких глобальных OS/driver/DPI настроек.
В handoff: actual exits, возврат lease, remaining own processes, без секретов и raw logs.

## Проверки и отчётность

Внутри пакета не ждать координатора после каждого подпункта. Логика/визуал прежде полного финального gate; focused tests по реальным рискам в процессе. Один обоснованный полный gate у А, у Б scoped validation. Ранее успешные receipts сохраняются с tested SHA, docs-only не требуют нового runtime.
Реальная длительность зависит от локальной готовности/блокировок. Если объём больше ориентира — опубликовать сохранённый checkpoint, законченные сценарии и конкретный остаток; не заявлять completion. Если доступный объём закончился раньше — не создавать искусственную работу.
Обычный push своей ветки и remote verification. Итоговые handoff: A docs/audits/agent-a-desktop-completion-handoff.md; B docs/ui-parity/dialogs-final/handoff.md. Далее review координатора.

## Уточнение review 07.10.2026 — проверка стенда при любом захвате

[Review A-DEV-05](../audits/agent-a-desktop-review-2026-10-07.md), A05-R1: после **каждого** захвата общего lease (normal/new/abandoned) до нового GUI/fixture проверить, что нет оставшихся/конфликтующих процессов и операций; невозможно подтвердить — отказ без запуска, продолжать независимую работу. Abandoned flag не является устойчивой историей аварии. После каждого case подтвердить actual exits своих процессов до следующего case и объявления release-success. Не игнорировать отрицательные WaitForExit и не подменять выход успешным возвратом supervisor. Не управлять чужими процессами; общий supervisor и ACL неизменны. Каждый агент правит только свой wrapper/tools scope. Уточнение применяется перед следующим запуском; работа Б по31 формам продолжается, новый этап ему не назначен.

А завершил публикацию пакета; [единый follow-up](agent-a-desktop-review-followup.md) требует исправления wrapper и доставки существующего evidence, без повторного full suite. Текущий пакет не принят целиком, новые формы Б не переданы. Ownership revision5 и production gates неизменны.


## Follow-up review 07.10.2026 — A05-V1

Candidate А `ae87bf881f8a32af6e83122bd80bb6aea144917d` проверен: A05-R1 закрыт
по source review, A05-E1 закрыт как доступная доставка (просмотрены12/12 PNG,
совпали image/JSON/source hashes). Windows/SQL/GUI координатором не запускались.
Открыт один узкий blocker: child evidence показывает combo2 и footer3 в одном
кадре после Page2 assertion. [Correction A05-V1](agent-a-desktop-visual-consistency-followup.md)
требует causal diagnosis и synchronized revision proof без full-suite/старых
матриц и без случайного retry-to-PASS. До review этого ответа новый функциональный
этап А не назначен.

Б продолжает B-UI-04 revision5; remote содержит только coordinator sync, новый
product/handoff не опубликован. Ownership не меняется. Вся
`docs/audits/agent-a-desktop-evidence/**` review-only и не входит в
integration/main, как и screenshot bundles Б.


## Итоговый review текущих публикаций, 07.10.2026

А head `c0f174b58d58478f39f3949fb409777784b650d4`: A05-V1 закрыт. Повторный
просмотр исходного PNG подтвердил combo2, footer «Страница 2 из 3» и painted
page2; прежний footer3 был ошибкой чтения координатора. Новый GUI не стартовал
из-за fail-closed unreadable process inventory и не объявлен PASS. A-DEV-05 принят
в source/synthetic-evidence scope без production/runtime-independent acceptance;
нового этапа А нет.

Б head `07b5f5db5b6c06873154e3b5ab02655c080a9dd9`: проверены 9 visual source
изменений exact31 и все 31 before/after пары (64 PNG, hashes совпали).
96-DPI SOURCE_REFERENCE_ONLY visual scope принят. Открыты B04-R1 в B wrapper и
baseline BUI04-A-CLOSE-01. Б выполняет только
[guard correction](agent-b-completed-dialogs-review-followup.md). Picker frozen
pending exact accepted-blob transfer к А; automation production source не
переносит. Ownership revision6. Все236 evidence PNG исключаются из
integration/main.


## Review B04-R1, 07.10.2026

B head `d04926889c10ef784ec16b5156b8d311d1d755ea` проверен: post-acquire
preflight применяется к normal/new/abandoned acquire; финальный release-success
зависит от точного owned ledger, нового inventory и actual exit. Исполнитель
сообщил 14/14 focused PASS на `466d6120f6074235daf8d3fc5c2b1565dd058359`.
Coordinator Windows/GUI/SQL не запускал; shared lease в regression не использован,
текущий stand не сертифицирован, старые visual receipts не переаттестованы.

B04-R1 закрыт по source review. B-UI-04 со стороны Б завершён в принятом 96-DPI
SOURCE_REFERENCE_ONLY scope; нового задания Б нет. Picker lifecycle
BUI04-A-CLOSE-01 остаётся frozen pending exact accepted-blob transfer к А.
Automation production source не переносит. Ownership revision7; оба агента ждут.


## Review A-DEV-06 — 07.10.2026

[Review](../audits/agent-a-search-workflow-review-2026-10-07.md) candidate `4b3341d1f833817c54f750d2b3ea510b44bc2981`, source/tested `58ff295fa9f03894bbc690ddfb5528dd29439559`: BUI04-A-CLOSE-01 закрыт по source review, A-DEV-06 целиком CHANGES_REQUESTED / GUI_BLOCKED.
А выполняет единый [correction A06-R1/R2](agent-a-search-workflow-review-followup.md): owner-state cleanup при ошибке закрытия и наблюдение DocumentWork shutdown outcome при обычном user-close. После narrow fix только affected regression/scoped build, не повторять полный gate. Reported1965 PASS/205 skipped/14 new included; Windows/SQL/GUI координатором не запускались. GUI остановлен до запуска, новых PNG нет; неизменный preflight blocker не перезапускать и не обходить.
Ownership revision8/exact30 сохраняются. Б продолжает B-UI-05; новых remote результатов нет, локальная работа неизвестна. Нового отдельного этапа/READY_FOR_VISUAL/production integration нет. Source/evidence не переносились.


## Evidence checkpoint A-DEV-06, 07.10.2026

[Checkpoint review](../audits/agent-a-search-evidence-checkpoint-review-2026-10-07.md) head `1acd232d2c5ded91a351d108cb96aa3bf11ac7e4`: executor reported connected synthetic search GUI PASS (3 checks, app exit0, own exit proven, lease returned) on unchanged product/source `58ff295`. PNG/raw receipts remain private TEMP; coordinator did not rerun or visually verify them, so no visual/production acceptance.
Host/focus diagnostics are recorded as evidence only: explicit focus made a private synthetic route pass, but no product fix/root cause for historical F06 is established. F06 and real catalog-worker read remain open.
A06-R1/R2 remain active because diff after assignment contains no product/test correction. A must implement the existing single correction batch and focused regressions; do not repeat portable1965 or connected search GUI. Ownership revision8/exact30 remain unchanged. B continues B-UI-05; no new B product remote result. No source/evidence transfer or product integration.


## Приоритетное поручение 07.10.2026 11:06 МСК — завершение и merge

Действует [порядок завершения, merge и новых веток](merge-and-branch-rotation-2026-10-07.md). А заканчивает A-DEV-06/A06-R1/R2 без нового большого этапа. Б заканчивает B-UI-05, после review без ошибок ждёт А; новые формы не выдавать. После приёмки обоих координатор выполняет проверенное объединение в codex/docview-rewrite без screenshot evidence, создаёт две новые ветки от общего merge SHA, публикует команды перехода и независимые задания по текущей схеме А=функционал/UI, Б=визуал готовых форм. Старые ветки и local work сохранять. До merge ownership revision8/exact30 не меняется. Это прямое разрешение координатору на условную integration, заменяющее прежние docs-only ограничения; production/deploy/main gates не открываются.


## Уточнение пользователя 07.10.2026 11:17 МСК — обязательная проверка после merge

После публикации merge в codex/docview-rewrite координатор выдаёт А MERGE-VAL-02: проверка точного integration SHA, Windows-сборка и прогон тестов объединённого результата. Б ждёт. **Новые рабочие ветки и задания не создавать до успешного завершения проверки А и review отчёта.** FAILED/BLOCKED/пропущенные обязательные проверки не разрешают переход. При ошибках — исправление и проверка обновлённой integration-базы. Предварительные проверки до merge этот этап не заменяют. Подробности в [порядке merge](merge-and-branch-rotation-2026-10-07.md). Текущие A06-R1/R2 и B-UI-05 продолжаются без изменения scope.
