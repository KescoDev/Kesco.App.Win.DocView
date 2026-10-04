# B12 — пакет настроек вывода одной рабочей копии

Контракт до реализации, дополнение [редактора](document-editing-assignment.md).
Прочитаны `DocumentImageEditorControl.ApplyChangedSaveParameters` 3546–3570,
`States/ApplyChangesState`, `Dialogs/ApplyChangesDialog`,
`ImageModel.ApplyChanges` 1477–1554 и `ReadWriteDrawExtensions.IsBWColorVia*`.

Legacy применяет checked colour/annotations/stamp values ко всем PagesChosen
текущего ImageModel. На уровне документов формат также меняется. Отдельный
OnApplyChanges subscriber найден только в SendDocumentsFromArchiveDialog:
обходит HaveToSend images и запускает BatchProcessing. Эта multi-document output/
mail branch относится к B14/B15; B12 не может подменить её другими открытыми
editing windows или обещать общую транзакцию независимых файлов.

В B12 добавить nullable checked values `EditingOutputOptions` (colour, annotation
policy, stamp policy, document format), typed captured page IDs/revision и одну
Application queue request. Null означает «не менять»; explicit Preserve — реальный
reset colour intent. Page fields применяются к явно выбранным included IDs либо
ко всем included текущей рабочей копии; format — ко всему document graph.
Invalid enum/default/duplicate/unknown/excluded IDs или stale revision отклоняются
до mutation. Составить весь delta и зарегистрировать одно действие вместе с
format: один revision, одно undo/redo, без отдельных промежуточных settings.
Cancel локального диалога не применяет ничего. No checked values — disabled Apply.

Application повторно проверяет source/permissions/signatures; Options не выдаёт
save/file/DB-stamp-removal receipt. Native writer по-прежнему подтверждает конкретные
capabilities/geometry/fidelity. Core snapshot immutable, не переснимается при OK
или после другого окна; стандартные command lifetime/logging/queue/cancellation.

[DIV-116](../legacy-divergences.md#div-116--явный-пакет-настроек-вывода-как-одно-действие)
фиксирует complete-action undo и отказ от silent skip colour for grey sources.
Legacy IsBWColorOrigin включает любые grayscale formats и gray palettes, а не
только bilevel; explicit checked mode в новом editor действует на каждый target.
Выбор Color/Gray может увеличить representation/размер файла; исходник сохраняется,
ничего не перекодируется до preparation. Это не обещание полезной оптимизации
или потери fidelity ради меньшего размера.

Приёмка после B12 logic/visual: optional fields/format-only/no-op, atomic invalid
last target, stale review/permissions, batch whole undo/redo, excluded/all-pages/
import order, explicit grey/BW colour semantics, cancel, native conversion refusal,
finite GUI Apply→undo/redo. B14/B15 обязаны реализовать реальные export/mail batch
targets/partial receipts отдельно, не считать этот local draft command отправкой.

Промежуточно 04.10.2026: nullable options, единый page/format delta, revision-bound
Application request и Core captured Apply command реализованы. Current owner
publication выключает stale action до delayed projection; OK меняет только
Options исходного capture. Format-only не требует page targets, page options
требуют included IDs; no-op не создаёт history. Focused format/verify, Release
0 warnings/errors и 4 existing ArchitectureTests PASS (22 ms). Новые atomic/
undo/permissions/native/grey/GUI cases не проведены, следуют всей B12 logic/visual.
