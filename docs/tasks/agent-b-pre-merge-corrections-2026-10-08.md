# B-MERGE-R08 — исправления до merge

**ACTIVE, агент Б**, ветка `codex/agent-b-b13-b14`. Основание: [review](../audits/pre-merge-review-2026-10-08.md), текущее поручение пользователя «проверь, если всё нормально, выполни merge» и действующее поручение передавать найденные ошибки Б.

База: ваш опубликованный `7d1dddd2e0ba2ce3c5853a6e5c6d2c41c760acd1`; product source handoff `f20b28e58f10d48bf1b7e8eb2845d31354975fd9`. Сначала получить новые coordinator docs обычным fast-forward/merge своей ветки. Сохранить local/untracked/experiments и пользовательский DocumentEditingHostService.cs; не reset/clean/force/rebase. Принятый product А уже внутри вашей истории, повторять его merge не требуется. Аудит читать по exact A `39393e47112bf3939097eb03508e30407c0de1ab`; не импортировать движущийся A HEAD ради fixes.

Выполнить один связный correction batch до финального push, не останавливаться после каждого пункта. А ждёт. Это исправление корректности, не весь performance plan.

## 1. M08-R1 — пустой кадр после быстрой навигации

Прочитать exact A report/receipt по ссылкам review. Воспроизвести малый TIFF/PDF: первоначальная готовая A, A→B→A и 6 переходов first/last через 20 ms с возвратом на ранее запрошенную страницу. Захватить фактические frame identity, desired/processing/attempted, ошибки, cancellation, Closing/Closed.

Исправить `EditorViewportLoadCoordinator` и только необходимые VM rendering/navigation seams: успешная прошлая попытка не является доказательством, что текущий кадр существует после navigation invalidation. Различать новое намерение, завершённую публикацию и отказ. Cancel/preempted demand не должен навсегда подавлять последнее намерение; настоящий refusal не должен порождать вечный автоматический retry. Обновление должно быть event-driven, не таймер/Refresh loop и не ослабление current page/revision/access/close validation. Сохранить bounded consumer/queues.

Регрессии: completed A→cancelled B→A; несколько быстрых выборов; смена revision/размера; независимые окна; Close во время render; отказ codec без retry spin. Проверять реальные pixels/identity последнего намерения и normal close/owned drain, не только CanEdit или завершение команды. Full-page cache OFF — обязательная основная проверка; ON может быть отдельной targeted regression, default не менять.

## 2. M08-R2 — доказанный NotStarted теряется на recovery стыке

Проследить AcquisitionWorkflow → DeliveryCoordinator.ReconcileAsync → SingleFileAcquisitionSaveConsumer → original B13 RecoverAcquisitionAsync/journal. Написать additive contract note до кода в `docs/features/b13-b14/contracts-handoff.md`.

Доказанное отсутствие бизнес-эффекта у точного original capture после abort/cleanup должно оставаться NotStarted и позволять только явное новое пользовательское действие с новым intent. Не возвращать Accepted для aborted save. Не разрешать повторный Import/Send/save/audit с прежним ID. Unknown/потеря ответа/отсутствующая запись/отказ доступа/неверный actor/backend/fingerprint сами по себе НЕ доказывают NotStarted. Нельзя просто принимать любой NotStarted от любого query — отделить проверенное terminal evidence от консервативного refusal и сохранить semantics mail/print/fax.

Сохранить original B13 journal/recovery authority, persist/reopen terminal result корректно; нового save store не создавать. CleanupFailed остаётся отдельным наблюдаемым долгом исходного владельца. Проверить запись результата/ошибку CAS и restart, отсутствие повторных эффектов, явную очистку и её повторный отказ, Unknown и Accepted paths.

## 3. M08-D1 — bounded PDF preparation failure

Повторить exact synthetic mega PDF из A corpus/recipe на своей Release-сборке под прежними bounds, зафиксировать cause/worker exit/geometry и cleanup. Большой файл не коммитить. Если подтверждается избыточное удержание native resources в InspectPdf, ограничить lifetime без изменения исходного документа, source seal, количества страниц, MediaBox/CropBox/rotation и PdfNativeGeometry.Read semantics. Эксперимент А reopen-per-page — диагностическая подсказка, не готовый production patch. Не подменять полной geometry проверкой width/height и не повышать memory/job/timeout bounds.

Если причина — установленная граница поддержки, показать точный действующий контракт/корректный bounded refusal на текущей сборке, обновить diagnosis с доказательствами; не заявлять исправление без проверки. Минимальные regressions: обычный/vector/rotated/cropped PDF, malformed/cancel, весь subtree реально завершён и private cleanup наблюдаем.

## Временное владение и ограничения

Б сохраняет существующие shared/editor/Imaging/B13/B14 roots. Дополнительно и исключительно на время M08-R2 координатор передаёт Б:
- `src/DocView.Application/Mail/DeliveryCoordinator.cs`, `DeliveryPorts.cs`;
- `src/DocView.Domain/Mail/DeliveryReceipt.cs`;
- `src/DocView.Application/Acquisition/AcquisitionWorkflow.cs`;
- `src/DocView.Presentation.Core/Acquisition/AcquisitionViewModel.cs` только если terminal/cleanup UI необходимо согласовать;
- непосредственно связанные tests в Mail/Acquisition/DocumentSave и узкие proof tools.

Остальные A-owned Mail/Printing/Fax feature files read-only. Если требуется дополнительная передача — описать точные paths/причину в handoff, не обходить ownership. А не работает параллельно с этими файлами. Source preparation/viewport/связанные tests — shared ownership Б. Performance audit/measurement roots А read-only: использовать exact references, не переписывать прежние FAIL.

Guard438ee53 exact core blobs сохраняются; full-page cache default OFF. Schema/column checks OFF, server-visible DB patterns прежние. Только private synthetic corpus/authorized stand, никакого production/native transport activation или внешней отправки. GUI finite supervisor, actual own process tree exit и lease release; не завершать чужие процессы.

## Проверка и публикация

Focused format/verify, сборка затронутых проектов и WPF composition, целевые regressions трёх пунктов и непосредственно затронутых recovery/consumer seams. Не полный suite, не новый полный performance benchmark и не повтор прошлых успешных матриц. Не складывать пересекающиеся counts.

Опубликовать `docs/audits/agent-b-pre-merge-corrections-2026-10-08.md` и `.json`: exact tested source/tree/binary identities, список изменённых contracts, tests/check→source checkpoint mapping, PASS/FAIL/BLOCKED и фактические cleanup/exit, исходные failures и ограничения. Если latest commit docs-only, назвать validated code ancestor и подтвердить отсутствие последующих code changes. При blocked пункте завершить независимые fixes и честно сообщить границу; merge не объявлять разрешённым.

Обычный push только `HEAD:refs/heads/codex/agent-b-b13-b14`. После handoff ждать review. Integration/main/A refs не менять. После coordinator merge именно Б получит проверку exact объединённого SHA; этот batch её не заменяет.
