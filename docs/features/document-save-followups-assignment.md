# B13 — действия после подтверждённого сохранения

Задание05.10.2026 до реализации. Прочитаны SaveToArchiveComponent
dialog_DialogEvent/Send/SendFromChild/SendMessageAfterSave_DialogEvent,
AddDBDocDialog template/settings/result flags и MainFormDialog
docComponent_DocumentSaved/docControl_DocChanged (navigation/EForm branches).
Базовый [save assignment](document-save-assignment.md); исходные links/fax
уже являются отдельной [required finalization](document-save-finalization-assignment.md).

## Captured options и source contract

- AddToWork/OpenSaved/SendMessage/CanChooseMessage — original validated choices.
  RememberTemplate=false очищает session template; true сохраняет только
  type/date/persons. Original settings пишет2/3 save-choice columns отдельно.
- Normal OK/Retry continuation: AddToWork при выборе; NeedOpenDoc открывает новое
  окно; SendMessage подавляется при CreateSlaveEForm. Message forced **только
  когда !AddToWork**, а не всякий раз при disabled checkbox. Подтверждённый Cancel
  forced message добавляет документ в Work через original use case.
- Source Yes continuation подавляет work/message/navigation/ordinary EForm,
  оставляя source CreateSlaveEForm event. Active AddDBDoc currentResult сейчас
  всегда OK, но handler contract Yes сохраняется явно, без выдуманной ветки UI.
  Required links в таком captured continuation отсутствуют, как source Send skip.
- После события обновляется work/catalog context; GoToDoc только для normal
  continuation и выбранного OpenSaved. Ordinary и slave form handoffs — разные
  existing B11 use cases, открытие редактора не считается form persistence.

## Реализация

1. Immutable Domain options и Application request capture. Не читать поздние
   checkbox/global values; default absent plan не запускает неожиданные действия.
2. Follow-up API получает **полный verified completion**, включая backend,
   exact operation/IDs/required mask. Native follow-up никогда не принимает
   SimulatorArchive receipt; никакой native Work/settings write по simulated IDs.
   Simulator имеет свой отдельный adapter. Recovery не запускает follow-ups.
3. Application orchestrates typed ports существующих Work/message/navigation/
   electronic-form use cases, без WPF/DataAccess/SQL/filesystem. Порты отдельно
   recheck current actor/rights/capabilities, сохраняют original DB access patterns.
   Не писать новые поля/служебные timestamps, не заводить новую общую transaction.
4. One active+16waiting, finite2min including queue, owned awaited tasks/propagated
   cancellation. No fire-and-forget/retry. Open/navigation ports заканчиваются
   подтверждением owned handoff/command queue, не бессрочным ожиданием закрытия окна.
   Message port подтверждает отправку или **явный user cancel**, а не Show success.
5. Template update (memory only) → original preferences update → Work → new window →
   message → refresh/navigation → ordinary/slave EForm. DIV-125 делает interactions
   последовательными; не переносит бизнес-правила или транзакции в Presentation.
   One failed optional action не отменяет complete save; следующие независимые
   actions разрешены, пока не наступила caller cancellation/deadline.
6. Confirmed forced message cancel → original AddToWork один раз. Unavailable/
   failed/unknown send не считается Cancel и не запускает такую компенсацию.
   Settings failure не повторяет file save. Missing editor URL — explicit issue,
   без fake form callback/DB row. Optional issues bounded/closed; no private data.
7. Common typed ILogger logs operation/step/outcome/timing/safe error type only.
   Coordinator публикует native completed result независимо от optional issues.
   Ports/wiring/runtime acceptance pending; этот logic-срез не создаёт save capability.

## Приёмка после всей B13 logic/visual

### Concrete continuation slice05.10.2026, before code

AddDBDocDialog.checkAddToWork_CheckedChanged1123–1136 clears OpenSaved and
forces SendMessage when Work is unchecked. Checking Work again enables the
controls but does not restore the stored old values. Implement that transition
in Domain and typed Core checkbox methods; a platform view only forwards intent.
The acquisition's messageRequired remains authoritative even when Work is checked.
Do not reload preferences or write SQL from a checkbox event.

Bridge AddToWork to the existing DocumentWorkService with captured actual actor
and root WorkFolderKey(actor,null), including current read/authorization. Source
WorkDocDALC.AddDocToEmployee392 calls the original AddDocToWorkFolder345–385
three-column view insert/check, not a stored procedure. No new Work writer,
audit assignment, outer save transaction or simulator-to-native fallback is added.
Other actions use a portable desktop handoff port supplied by composition.

The native adapter binds the authenticated actor, freshly reads the original
DocumentNodeContext before desktop handoffs and rejects absent/changed actor or
target. It consumes only the complete native follow-up workflow, not the stand
runtime. A message handoff owns the existing MessageSendViewModel/window and
returns Accepted only for its confirmed completed result. Explicit user close
before any send can return Cancelled; deadline/owner close/failed/uncertain send
returns Failed or propagates cancellation. Always close/drain the owned message
and mailing-list child before completion, including unexpected interaction states.
Navigation/form/new-window composition remains separately captured; displaying a
form never means persistence. Existing services own current rights/provider effects.

Flag matrix OK/Retry/Yes, template remember/clear, original conditional preference
fields, forced message cancel vs lost response, slave-message suppression,
current authority/late navigation/context changes, optional failure after required
completion, cancellation/deadline/queue/shutdown, provenance and operation/target
mask rejection, no automatic replay on reload/recovery, typed redacted logging.
Finite supervised GUI: owned message/form/new window states и process exit,
including unexpected popup/menu. Stand simulator и native SQL effects — разные
evidence. New B13 tests пока не писать, только build/format/existing regressions.

Logic-срез05.10.2026 implemented: focused format/verify PASS; full Release
build0warnings/errors4.13s;42 existing architecture/logging/compliance/startup
regressions PASS/0SKIP1s. Concrete ports/desktop wiring and functional/GUI B13
acceptance остаются pending; эти проверки не создают native file capability.
