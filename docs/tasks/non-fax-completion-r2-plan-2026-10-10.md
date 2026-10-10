# Завершить свои пакеты до нового merge — revision37

**ACTIVE, указание пользователя 10.10.2026 14:12 МСК.** MERGE-ONLY-09 **ОТМЕНЁН**. Б больше не WAIT. Каждый агент продолжает **свою прежнюю ветку**, не начинает от integration.

| Агент | Ветка / текущая база до этого docs commit | Новая задача |
| --- | --- | --- |
| А | codex/agent-a-logic-completion-2026-10-10 / d1650e07f226a91bc30b5133794e8387b7d4039b | [A-NONFAX-COMPLETE-R2](agent-a-non-fax-completion-r2-2026-10-10.md) |
| Б | codex/agent-b-legacy-ui-polish-2026-10-10 / 8183e15d48b0466db40efa33c5904b942c61b576 | [B-UI-COMPLETE-R2](agent-b-ui-completion-r2-2026-10-10.md) |

Product pins на входе: А61934475dd3836a35d1731d73b42c8527730825b, Б0dd9fa36b71df3cb628194d97d25322b6ac6f60c. Их ветки после выдачи merge-only получили лишь docs, чужой product туда не импортирован.

Merge460b4ac12fec98a6f0fc8cff0b7ee1e1ec4c323d уже был опубликован до нового указания. Он сохраняется в истории как **преждевременный, не принятый и не разрешённый как база продолжения**. Integration заморожен для product: никаких новых merges/validation/product pushes. История не переписывается и force rollback не выполняется. Main не изменялся. Новое слияние — только после выполнения этих заданий и следующего review/указания пользователя.

Если А уже начал MERGE-ONLY-09: не продолжать scope. Дать текущему собственному supervisor конечный штатный drain/cancel; сохранить diagnostics/local work, не завершать чужие процессы. Не cherry-pick весь integration в свою ветку. Возможную настоящую находку перенести отдельным минимальным исправлением по новому ownership, с указанием происхождения.

## Не оставлять завершённую реализацию в неприменённых proposals

[Ownership37](non-fax-completion-r2-ownership-2026-10-10.json) заменяет35/36. Исходные blobs всех шести передаваемых файлов одинаковы в обеих ветках; импорт другого product не требуется.

**От Б к А:** MainWindow.Layout.cs; DocumentEditorSurface.cs; DocumentEditorSurface.Menus.cs; DocumentEditorWindow.cs; DocumentSaveStandWindow.cs (полные пути в manifest). А теперь сам применяет/адаптирует свои7patches, исправляет editor-main Escape и unique non-fax demo-root seam. MainWindow.cs уже был уА, несмотря на ошибочную фразу «B-owned» в старом handoff.

**От А к Б:** ElectronicForms/NativeElectronicFormPrintDesktop.cs целиком. Б выполняет H01 style и H02 popup-aware Escape в nested FormPrintWindow на существующих renderer contracts; А этот файл не меняет. Б также сам исправляет H03 в своём WebSelectionWindow.cs. H02 остальные Save/rendition/annotations/groups dialogs остаются уБ.

У Б143existing product paths (147−5+1); остальные non-fax logic files и необходимые новые functional views уА. В одном physical file только один владелец, без исключений «я меняю только строчку». Existing commands/public constructor signatures/lifetime contracts для другой стороны сохранять; additive params допустимы. Никаких moving sibling ref merges или широких imports. Готовые code gaps повторно не переводить в OWNER_HANDOFF, когда владение уже передано.

## Факсы

Пользователь: **«факса пока не трогаем, если они не мешают дальнейшей работе»**.
Оба продолжают non-fax scope. C08-I1/recipient wiring/send/status/cancel/CRUD/read-unread/fax UI/localization/targeted proofs не возобновлять. Existing fax behavior/code сохранять.

Только если конкретная зависимость от факсов реально ломает non-fax build/startup/путь/безопасный own test, **А** вправе сделать минимальную изоляцию/guard/dependency correction. Обязательны reproducer→причина→почему меньшей правки недостаточно→нефаксовый regression. Это не полномочие доделывать факсы. Б сообщает точный blocker в handoff и продолжает UI. H04: отделить non-fax demo construction от fax composition, не развивать сами факсы. Пассивное применение общего style/helper не причина целенаправленного fax polish.

## Сохраняемые ограничения

.NET10/WPF C# без XAML, portable Core/MVVM, original server-visible SQL2008R2 patterns, cache/schema/column checks OFF. Independent DS registry-first, env same exact key лишь при отсутствии; DS_buh не пробовать. Common diagnostic/log date/run/retention<=3дня/SQL30s и secrets protection сохраняются.

ADR0007 in-place ordinary/previous/source-remainder overwrite остаётся disabled; **retained remainder ownership** и native selection workflow можно и нужно завершить отдельно от запрещённой замены. Не подменять replace новой копией, не повторять Unknown/open fence. HTML renderer требует source/отдельного решения; real domain/operator/SQL2008R2/Report/EWS/UDC/printer/scanner/publication прежние USER_DEFERRED. Отсутствие устройств не повод оставлять доступный код незавершённым или переносить его в общий external gate.

Protected DocumentEditingHostService.cs, local/untracked/experiments сохранить; main/legacy/submodules/tags read-only. Ordinary commits/push только своей ветки. Без force/reset/clean/rebase. Общие state/tasks/CSV/DIV/ADR меняет координатор; новые evidence/closure proposals в own docs roots.

Каждый run конечный и own: private TEMP, уникальный Local mutex, свои PID/starttime/session/descendants, supervisor/job, actual exit/pipes drain/finally release. No shared stand locks/foreign cleanup. Не менять общий desktop/DPI/сеансы. Raw PNG/TRX/logs/fixtures вне Git, безопасные manifests/hashes доступны для review.

## Критерий завершения

Завершить доступный остаток, а не ещё один аудит или только patch proposals. Сначала исправить crashes/потерю intent/неподключённые commands, затем остальную логику/UI. Прежние «примерно8часов» не лимит, разрешающий оставить доступный пункт. Не ждать другого после каждого блока; независимую работу выполнить всю, без filler tests.

Affected tests/real owned views и честные границы runtime доказательства. Каждый старый finding→implemented fix+exact SHA+focused test/actual scenario либо конкретная неподконтрольная зависимость. Неприменённый patch/compiled handler без actual UI path не закрывает integration item. Newly discovered relevant defects исправить в своей области и добавить к ledger; чужую область передать точным воспроизведением.

Финальные reports R2 не переписывают исторические09 evidence. Оба после собственного handoff останавливаются. Никакого автоматического merge, merge-only run или полного production PASS. Новые задания опубликованы для внешних агентов; процессы автоматически не запускались.
