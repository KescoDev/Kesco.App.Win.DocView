# Завершено — PASS_MERGE_ONLY принят

MERGE-ONLY-07:0 найденных/оставшихся merge defects,80 tests passed; [приёмка](../audits/merge-only-2026-10-10/coordinator-acceptance.md). Product bd56399b5ae19471bdf5305dbc56835c324471af без corrections. Право А писать product в integration завершено. Перейти в codex/agent-a-desktop-integration-2026-10-10, выполнять A-DESKTOP-INTEGRATION-08. Нижеследующее задание историческое, повторно не выполнять.

---

# MERGE-ONLY-07 — А: проверка объединения, только ошибки merge

**ACTIVE. Работать в codex/docview-rewrite. Б WAIT_MERGE_ONLY_07.**
Указание пользователя 10.10.2026 00:10 МСК: выполнить merge, затем проверку А; новые функциональные пакеты — после успешной приёмки.

## Точный источник

- Проверяемый объединённый commit: **bd56399b5ae19471bdf5305dbc56835c324471af**.
- Tree: **1330ba39e53aeb03f045665851c1f13ae5ec00ed**.
- Родители: integration **410b6e241a2a73076e0e2eb3d80287f08039d137**, А **dbc8facd488751cb6fe89e33a83f72b9de535f17**, Б **504e35363f75c12ce795ec46d19db3c4b3dba624**.
- А проверял свой product fb320672637bb44211845433a948ff0989b4e42f; Б — 1ebf65f184f31bc1d8ebb5042e13c8bd3b9ff127. Их отчёты сохранены, но не являются проверкой merge.
- [Source review](../audits/merge-2026-10-10/coordinator-review.md). 204 изменённых файла, пофайловых пересечений нет. Отсутствие текстовых конфликтов не доказывает runtime-совместимость.

Позднейшие commits координатора с заданиями меняют только документы. До первого прогона проверить product diff к указанному SHA; любой новый product commit учитывать отдельно. Для исправлений фиксировать новый exact product SHA/tree.

## Разрешение и границы

Пользователь разрешил А обычные commits/push в **codex/docview-rewrite только для MERGE-ONLY-07**: причинно доказанные merge corrections, необходимые адресные проверки и собственный отчёт. После финального handoff право заканчивается. Не писать product в прежние ветки А/Б, main, tags, legacy/submodules. Б не продолжает прежний пакет и не выполняет параллельную интеграцию.

Сохранить local/untracked/experiments и пользовательский protected DocumentEditingHostService.cs; отдельный worktree при необходимости, без reset/clean/force/rebase. Начать со свежих AGENTS/state, не возобновлять исторические ACTIVE назначения.

**Не доделывать существовавший до merge функционал.** Вне задания:
- новые menu/CanExecute/factory bindings native copy/delete/merge/recovery/imageless print из handoff Б;
- MessageOnEndSign/signature consumer, native fax-recipient editor/DS_person consumer;
- conditional in-place/printed-previous/remainder overwrite BGA-005/007, пересмотр ADR0007;
- HTML renderer, real Report2005/device/domain, новая RC публикация, полный B20/UI/performance audit.
Это отдельный integration/contract backlog. Уже отсутствовавшие до merge bindings не объявлять регрессией; новые команды здесь не включать. CS4014 deferred notice из А и platform warnings фиксировать как прежние, не исправлять ради чистого отчёта.

## Последовательность проверки

1. **Один managed WPF build точного общего source**, необходимые затронутые proof projects; штатные finite wrappers, schema/column checks OFF, DocViewSkipPublishedWorkers=true где это требуется текущим workflow. Никакого publish/full suite. Записать новые/прежние warnings отдельно, source/tree и hashes реально загруженных binaries.
2. **Адресные существующие тесты совместимости**:
   - A RuntimeDatabaseRoles/SqlProducerDiagnostic и B NativeArchiveMutation/NativeImageDeletion/NativeCompletion: DS роли, исключения и original Unknown/receipt семантика, один SQL session, подавление дублей без потери бизнес-результата;
   - A preferences/non-Work loading и B CommittedFormRoute: актуальное чтение reused child, loaded/initial/cancellation/dirty/context barriers, committed Save не повторяется при optional failure;
   - изменённые signature/constructor/call-site seams Program -> NativeDocumentSaveDesktop, message/mailing follow-ups с подтверждёнными preference captures;
   - NativePrintProtocol/worker и обработка startup switches до создания UI, без активации неподключённой общей eform печати.
   Выбрать именованные тесты фактически затронутых пересечений. Не прогонять повторно все 299+181 cases или старые PDF/UNC/DPI матрицы. Если обнаружен конкретный непокрытый дефект, добавить один воспроизводящий regression.
3. **Конечный actual WPF smoke общей версии**, разрешённые controlled ports/fixtures:
   - actual DocView.exe startup, legacy splash first paint/ready, early cancel/fatal startup и owned exit;
   - один real SqlClient controlled failure -> compiled общий session/logger/presenter с установленным owner; наличие UI/лога и отсутствие внешнего дублирования, сохранение исключения/outcome у потребителя; startup failure отдельно, без выдачи synthetic owner за native domain;
   - actual main + child: preferences/load order, existing/reused electronic-form route с fresh facts, parent close/cancellation, late helper exit; только controlled browser route, без выдуманного HTML/server acceptance;
   - один затронутый native mutation/recovery window и при необходимости существующий B print worker proof на combined binaries: control admission, Unknown не повторяет dispatch, close/drain. Меню не подключать ради smoke; использовать существующий isolated proof с явным указанием такого входа.
   Каждый обязательный seam должен иметь check->source->result; недоступный обязательный seam означает INCONCLUSIVE, а не PASS.
4. При failure классифицировать **MERGE_REGRESSION / PRE_EXISTING / TEST_HARNESS / ENVIRONMENT / UNDETERMINED**. Для merge regression указать конкретное несовместимое сочетание А+Б или утрату поведения относительно подходящего pinned parent. При необходимости один parent repro в отдельном worktree; не пересобирать оба пакета без причины.
5. Исправлять только MERGE_REGRESSION. Сохранить обе исходные семантики; не снимать capability guards, не подменять native simulator, не менять SQL/server-visible patterns, не увеличивать таймауты/добавлять sleep для зелёного теста. Focused format/verify, повтор только затронутого regression. При отсутствии дефектов product commit не нужен.
6. Финальный обычный push отчёта/corrections в integration и остановка. Координатор после review назначит следующий этап; самому не создавать новые ветки и не начинать future integration.

## Среда и сохранённые требования

.NET10/WPF C#/MVVM, full-page cache OFF, DB schema/column checks OFF. Реальные DS_user/DS_doc/DS_person/DS_buh независимы, HKCU SOFTWARE/Kesco first, same-key environment только при отсутствии. DS_buh подтверждённо недоступен — не повторять обращения. Default читаемые логи, защита passwords/tokens, максимум3дня/date/run и SQL UI+log 30s сохраняются. Никаких DDL/grants/master reinstall/нового внешнего доступа. Domain/ordinary operator/SQL2008R2/browser/report/device/новый RC USER_DEFERRED.

Нет общей stand/RDP блокировки. Unique invocation mutex, конечный независимый supervisor, собственные PID/starttime/session/descendants/fixtures, сохранение первых failures и фактический exit/drain. Не завершать чужие процессы и не чистить чужие файлы. Частные logs/screenshots/receipts не выкладывать автоматически; публиковать безопасные сводки/hash/scope.

## Результат

Создать:
- docs/audits/merge-only-2026-10-10/agent-a-report.md
- docs/audits/merge-only-2026-10-10/agent-a-report.json

JSON: task_id=MERGE-ONLY-07, status, complete, tested_source_sha/tree, final_product_sha/tree, merge_parents, product_changes_since_baseline, checks (case/source/binary/result/scope), merge_defects (id/parent_evidence/cause/fix/check), remaining_merge_defects, pre_existing_findings, first_failures, owned_cleanup, external_gates.

Статусы:
- **PASS_MERGE_ONLY**: обязательные affected build/tests/actual WPF выполнены, 0 оставшихся merge defects.
- **FAILED_MERGE**: осталась причинно подтверждённая ошибка merge.
- **INCONCLUSIVE**: обязательная проверка заблокирована/причина failure не установлена.

Не объявлять общий продукт, B19/B20/native/domain полностью принятым. Предыдущие gaps сохранить отдельно. После PASS и coordinator review — новые независимые ветки: А общая интеграция finished ports, Б source/server contract перезаписи. Сейчас эти future задачи **не активны**.
