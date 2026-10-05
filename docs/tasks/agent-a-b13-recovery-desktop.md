# Agent A — B13-RD: concrete recovery и explicit completion desktop

Дата: 06.10.2026. Ветка: audit/codex-agent-a-remediation.
Объём: самостоятельный законченный slice ориентировочно 6–8 часов; DoD определяет
окончание, искусственно заполнять время не нужно.
Предыдущий A-R01 принят [review](../audits/agent-a-regression-fixture-review-2026-10-06.md)
на completion 541242b658f11c0572b05d6b1ed0009d84226a27; проверенные 1756 PASS — reported VM evidence, не
объявление native parity. Старые SQL-fixture failures не повторять как новую работу.

## Результат

Подключить существующие exact-ID recovery/stand completion use cases и
DocumentSaveCompletionViewModel к реальным modeless WPF окнам и development
stand root. Пользователь сможет проверить частичное/неподтверждённое сохранение,
увидеть реальные подтверждённые/оставшиеся действия, явно подтвердить завершение
допустимых missing groups и снова проверить результат. Сохранённый файл,
document/image IDs и завершённые groups никогда не публикуются повторно.

Read-only recovery и explicit effects — отдельные кнопки/действия. Opening,
refresh, restart, close и recovery не должны автоматически запускать completion.
Native API не расширяется: native continuation остаётся CapabilityUnavailable.
Production SQL/native master/файловая интеграция не входят в этот slice.
Stand result не checkpoint native editor/acquisition и не вызывает native optional
Work/message/link/form/navigation ports.

## 0. Контекст и точные зависимости

1. Получи updates только собственной origin branch обычным fast-forward/merge;
   прочитай AGENTS, branch workflow, START-HERE, current coordination state,
   git status и последние commits. Чужую локальную работу не удалять.
2. Запиши starting SHA и assignment SHA из coordination-state/истории task.
   Не менять coordinator-owned files и не начинать следующий этап после handoff.
3. Прочитай принятый review A-R01, текущий remediation handoff (remaining B13),
   B13 в migration-agent-plan, testing/GUI/stand rules.
4. Обязательные контракты:
   - docs/features/document-save-desktop-assignment.md;
   - docs/features/document-save-completion-continuation-assignment.md;
   - docs/features/document-save-finalization-assignment.md;
   - docs/features/document-save-runtime-assignment.md;
   - docs/features/document-save-progress.md;
   - ADR 0007 и DIV-132, актуальные source/layout/MVVM/logging правила.
5. До кода опиши concrete route/state/ownership в новом
   docs/features/agent-a-b13-recovery-desktop-assignment.md.

Используй существующие DocumentSaveCoordinator.Recovery,
ReadCompletionAsync/ContinueCompletionAsync, DocumentSaveCompletionViewModel,
IDocumentSaveCompletionInteraction, OwnedWindowRequest, AsyncUiCommand,
StandDocumentSaveRuntime и существующие finite fault seams.
Не создавать второй coordinator, journal, save request builder или retry engine.

Legacy source: baseline cda8bc4eb27e7c72189ed40781b1d10cbebf1537, Document gitlink
cde65781b44a50b6abeef150baec2e23688e6cbd:
Dialogs/AddDBDocDialog.cs:818–852, Components/SaveToArchiveComponent.cs:141–208,
Components/SaveFaxComponent.cs. Проверь точные gitlinks локального legacy checkout
перед сравнением. Новая durable completion UX соответствует existing DIV-132,
а не legacy native retry. Новые расхождения записать в единственный DIV до кода.

## 1. Whitelist и запрещённые области

Разрешённый узкий whitelist:

- src/DocView.Presentation.Core/DocumentSave/ — существующий completion/stand
  state и минимальные portable presentation contracts для этого route;
- src/DocView.Presentation.Wpf/DocumentSave/ — recovery/confirmation windows,
  StandDesktop/root composition и их lifetime partials;
- src/DocView.Presentation.Wpf/Program.cs — только explicit existing demo-save
  entry/точная stand-only recovery composition при необходимости;
- tests/DocView.Tests/DocumentSaveRecoveryDesktopTests.cs — новый portable suite;
- tests/DocView.Tests/DocumentSaveStandRuntimeTests.cs — только дополнительные
  actual-worker assertions/fixtures этого route, существующие cases сохранить;
- tools/Test-DocViewSaveRecovery.ps1 — finite supervised GUI сценарий;
- tools/DocView.UiAutomation/ — только узкие B13 recovery UIA commands, если
  existing automation commands недостаточны; никаких общих refactors;
- docs/features/agent-a-b13-recovery-desktop-assignment.md;
- docs/features/agent-a-b13-recovery-desktop-validation.md;
- docs/features/document-save-progress.md и document-save-desktop-assignment.md —
  фактический route/status/контракт;
- docs/migration-progress.csv — только evidence/remaining B13, не весь stage;
- docs/legacy-divergences.md — только новое действительно необходимое решение;
- docs/audits/agent-a-b13-recovery-desktop-handoff.md.

Application/Domain save contracts, Infrastructure/DocumentSave, Imaging, worker,
DataAccess/Persistence, native main root и чужие tests — read-only.
Если concrete UI выявит существующий дефект в B13 coordinator/runtime вне
whitelist, опиши exact reproduction/source/required file как blocker; не
расширяй область и не замени поведение UI обходом. Нельзя скрывать дефект new DTO.

Абсолютно read-only семь roots Б: Domain/DocumentOutput,
Application/DocumentOutput, Infrastructure/DocumentOutput, tests/DocumentOutput,
docs/features/document-output-planning, document-output-disk,
document-output-filesystem. Б исправляет B14.03 B-R1/B-R2, не принят к интеграции.
Никакого merge/rebase/cherry-pick Б, filesystem output wiring или B14 development.
AGENTS/START-HERE/tasks/coordination-state принадлежат координатору.
Не менять projects/packages, schema/column hooks, fixture seed или DB contracts.

## 2. Спроектировать state/entry/ownership до implementation

В assignment закрепи:

- trusted exact OperationId поступает из actual save result/существующего
  journal-aware composition; не из current selection, positive guessed IDs,
  нового picker или reconstructed save request;
- required/completed/backend/mode/identities и capability от current result;
- partial/Unknown/missing journal/content, cancelled recovery, stale approval,
  revoked current facts и complete terminal state;
- закрытие окна/root во время read/review/confirmation/effects; что cancels/joins,
  какие dependencies borrowed/owned, когда сохраняется durable evidence;
- single-flight per original operation, bounded children/history captures;
  никакого generic directory scan/journal browser или второго private store;
- restart entry использует только exact trusted operation handle исходной
  composition/test capture. Если existing public seam не позволяет передать его,
  конкретный named gate; не искать «похожую» операцию и не включать native fallback;
- safe presentation без technical path/exception/lease/SQL данных.
  GUID нужен внутренней корреляции, не как длинный обязательный текст для пользователя.

## 3. Portable state и root commands

1. Сохраняй фактический partial/Unknown result в stand root и предлагай
   «Проверить сохранение…». Не подменяй его просто «Окно закрыто».
2. Подключи уже существующие completion VM commands к exact operation; reuse
   original coordinator. Не переносить file/SQL/provider business logic в Core.
3. Показывай confirmed content и required/completed groups из фактического result,
   а не inferred successful count/positive IDs. Recover-only для capability без
   continuation; недоступную continuation объяснить коротко и не dispatch.
4. Все commands сериализованы, имеют конечные tokens/deadlines; повтор click
   не создаёт второй owner/attempt. После Submitted/Unknown требуется новое
   explicit current review; recovery не восстанавливает старое approval.
5. Event subscriptions, commands, windows и runtime закрываются наблюдаемо.
   Refused/failed shutdown оставляет usable state и explicit retry закрытия.

## 4. Concrete WPF recovery и confirmation

Создай DocumentSaveRecoveryWindow и DocumentSaveCompletionConfirmationWindow
(или clear equivalents в том же root) с C# visual tree, bindings/MVVM и UIA IDs.

Recovery показывает краткий статус сохранения, actual identities при наличии,
подтверждённые и remaining действия, «Проверить», «Завершить оставшиеся…»,
«Закрыть». Unknown/partial не означает «не сохранено».
Confirmation отображает exact fresh review и required confirmations; отдельная
явная approval. Esc/Cancel/title close/caller cancel никогда не approve.

Reuse OwnedWindowRequest/modeless ownership. Нет MessageBox, DoEvents,
sync-over-async, timers polling commands или detached child windows.
При cancellation await actual child Closed и команды до освобождения dependencies.
Virtualized bounded списки, понятные caption/accessibility labels, без сырых
paths/requisites/logging private review payload. Это клиентская UX under DIV-132;
не выдумывать legacy pixel layout для нового окна.

## 5. Stand composition и повторное открытие

1. Wiring только explicit development stand; expose exact operation из actual
   save result и открывать recovery после root action, не новый SaveLocal.
2. Используй existing stand fault options в отдельной test/demo composition для
   partial persons/links/fax/lost response; production startup их не получает.
3. Во время restart/reopen повторно восстанови существующий runtime на том же
   marked private scope, сохраняя journal/catalog/artifacts. Никаких автоматических
   clean/reset/new-source регистрации или «последнего файла» из directory scan.
4. Recover сначала наблюдает; explicit continuation разрешена только existing
   SimulatorArchive capability и fresh revision. Document/image IDs/канонический
   файл остаются прежними. Нельзя делать новый save dispatch на recovery route.
5. Не реализовывать native completion, post-save optional integrations,
   remainder/existing replacement/delete UI, B14/Email/Print.

## 6. Проверки после всей логики и visual

Новые meaningful tests писать после implementation логики/visual, согласно AGENTS.
Existing build/regressions разрешены в процессе.

Portable suite:

- Unknown/partial/exact wrong operation/backend; missing journal;
- Recover does not Continue/Save/optional follow-ups;
- confirmation cancel/close, stale/raced review, fresh attempt и duplicate submit;
- closed/busy states, late actual complete observation, failure/close/retry;
- borrowed dependencies, finite cancellation/drain и subscriptions;
- native capability false: no effect, recovery available where valid.

Actual-worker/runtime на guarded existing stand с DOCVIEW_TEST_SAVE_STAND=1:

- потеря ответа после file/catalog publication → read-only recovery → partial
  groups → new explicit approved completion → full actual result;
- reopen runtime на том же scope/operation → сначала readonly; no resubmit;
- unchanged source hash, same output document/image identities, one canonical
  content publication, confirmed groups never repeated, required prefix preserved;
- stale approval/revoked current facts/cancel at available existing seam;
- second capture не превращается в новый content save; no native optional calls.
Existing runtime tests/probes переиспользуй; не объявляй injected fault real outage.

Supervised GUI на actual local stand:

- partial result → root recovery entry → refresh → confirmation cancel;
- повтор fresh review → approve → confirmed result;
- Unknown/restart exact operation reopen → только read until explicit approval;
- close root/recovery во время active read/prompt; actual clean exit либо честный
  refusal preserving state. Unexpected popup/foreground failure = FAIL/BLOCKED.
- finite supervisor owns PID/start time; каждый wait deadline; cleanup только
  собственных процессов; screenshots/TRX/logs вне Git; forced kill не PASS.

Повтор UNC только если touched composition действительно затрагивает этот
existing supported route; не расширять SMB setup/permissions. Named environment
blockers оставить явно, не симулировать GUI evidence.

Focused format + verify для changed C#, Release build solution без schema checks,
профильные recovery/runtime tests и existing save/ownership/dispatch/architecture/
MVVM regression. Затем один полный unfiltered DocView.Tests с SQL/save opt-ins
и supervisor, если текущий guarded stand доступен; count/exit/FAIL/SKIP честно.
Если не доступен — acceptance BLOCKED, исключениями зелёный run не подменять.
Test-DocViewMigrationPlan.ps1, git diff --check и семь roots Б = 0.

## 7. Handoff / Definition of done

Ожидается docs/audits/agent-a-b13-recovery-desktop-handoff.md:

- task/assignment SHA, starting/code-validation SHAs и commits;
- route/state/ownership API и список exact changed files;
- source links/exact gitlinks, DIV-132 scope, каждого нового DIV решение;
- case → named test/GUI semantic step → actual result; independently executed
  local tests vs reported/blocked external gates;
- commands, opt-ins, discovered/executed/pass/fail/skip, native exit code,
  supervisor outcome; exact actual-worker/hash/publication/identity assertions;
- what readonly recovery did, what explicit completion did, no resubmitted bytes,
  no native calls/checkpoint/follow-up replay;
- bounded lifetime и actual clean shutdown; screenshots/TRX только local paths;
- 0 файлов Б/coordinator/schema/pattern изменений и remaining gates.

DoD: concrete окна доступны через existing stand root; read-only recovery/explicit
approval действительно разделены; actual worker и supervised GUI доказывают exact
identities/one content publication и finite ownership; full relevant regression
успешен либо named acceptance blocker. B13 целиком остаётся InProgress.
При недоступной проверке не объявлять slice accepted; дальнейшее развитие не брать.

Сохрани отдельные понятные commits (logic/composition, visuals, tests/validation,
handoff), обычный push только собственной ветки, проверь remote SHA. Не force,
не изменяй main/tags/submodules, не публикуй raw logs/PII/fixtures.
Final self-containing commit SHA сообщи после git rev-parse, не вписывай выдуманный
hash внутрь отчёта. После final handoff ждать coordinator review/следующее задание.
