# ADR 0007 — сохранение документа, файла и восстановление

25.10.2026: пользователь утвердил **вариант B — legacy-compatible non-atomic replacement**
для обычного image, существующей печатной формы и SavePart remainder; назначение
координатора `89c1e430`, [А65 R65-03](../tasks/agent-a-document-save-65-2026-10-25.md).
Прежний запрет native replacement отменён. Клиент реализует явную capability
`LegacyNonAtomicReplacementAvailable`; `AtomicReplacementAvailable=false` для Native.
Это решение разрешает реализацию и целевые native tests, но **не подтверждает
native save→SQL/master/COM→file→reopen** автоматически. На product `52e74f99` настоящие ordinary/printed/remainder replacements проверены на собственных помеченных fixture выделенного стенда: ordinary GUI + fresh readonly, printed reconciliation/finalization без повторного RPC + fresh readonly, remainder continuation одного уже завершённого first save + отдельный fresh readonly. См. [текущий отчёт A65](../audits/agent-a-document-save-65-2026-10-25/r65-native-completion-progress.md). Live-original-owner remainder UI acceptance, исходный PDF incident и corpus boundary проверки остаются отдельными gates; полной приёмки A65 это не означает.

12.10.2026 исходный контракт повторно сопоставлен в
[decision47](../features/archive-replacement-47/decision.md): установленная процедура
не предоставляет conditional revision guarantee для файла/metadata. Этот факт
сохраняется после решения пользователя; first save/copy/retention не заменяют replacement.

Статус: действует с уточнением пользователя 25.10.2026; исходное решение Codex по
согласованному плану и делегированию DIV от 03.10.2026 сохранено как происхождение.
Связанное изменение пользовательской обработки ошибок — DIV-080.
Полное задание: [Document save assignment](../features/document-save-assignment.md).

## Проверенный контекст legacy

`SaveToArchiveComponent.Save/dialog_DialogEvent` →
`AddDBDocDialog.buttonOK_Click` → `DocImageDALC.DocImageInsert` →
`dbo.sp_ИзображенияДокументов_InsUpd`. Исходники: baseline cda8bc4, CP1251;
SQL snapshot `01-Документы.schema.sql`, procedure начинается на строке 12055.

1. Диалог создаёт клиентский `~GUID.PDF/TIF`; обычные изображения переводятся в
   TIFF. `CorrectImageBeforeSavingDialog` и `ImageModel.SaveFile` определяют
   сохранённые страницы, цвет/annotations. Формат в БД только TIF/PDF.
2. Клиент копирует файл в выбранный локальный архив `Temp/~GUID.ext`, передаёт
   процедуре basename, archive ID, реквизиты, page count и input/output IDs.
3. Процедура проверяет формат/страницы, локальность архива, доступ, подписи,
   тип/печатную форму. Создаёт document/image/archive membership в своей
   transaction; для существующего image удаляет virtual page rotations.
4. **До `master.dbo.sp_CreateDocImage` выполняется COMMIT.** Внешняя процедура
   получает server/local path/basename/image ID/format и возвращает size/date.
   После неё metadata size/date/main image, replication queue и UDP изменяются
   последующими statements. Source master/native implementation не входит в
   экспорт трёх БД: фактический файл/rollback contract остаётся production gate.
5. При явно обнаруженной file failure source удаляет созданные этой процедурой
   image/doc rows. Это не доказывает компенсацию при оборванной связи или crash.
6. `SetDocPersons` вызывается клиентом **после** procedure success отдельной
   операцией. Work, связи, сообщения, navigation и new/child EForm follow-ups
   выполняются ещё позже. Их ошибка не доказывает отсутствие сохранённого файла.
7. `SaveAfterAdd` удаляет старый image после успешного update нового. Native/
   server timeout и transient SQL failure не дают безопасного основания повторить
   исходную команду или удалить старую рабочую копию.

## Варианты

- Оборачивать всё в `DataAccess.WriteAsync`: это не делает external file atomic.
  Кроме того, внешний transaction изменяет момент source COMMIT и видимость
  rows для master/native code; этот вариант не применяем без отдельной серверной
  спецификации и production validation.
- Переписать server procedure/добавить operation ID в схему: могло бы обеспечить
  server idempotency, но схема неизменна; такой контракт сейчас не разрешён.
- Сохранить server phase boundaries, а на клиенте иметь immutable request,
  durable local operation journal, actual receipts и явный reconciliation:
  выбранный вариант, без обещания распределённой transaction.

## Решение и владение

Application владеет одной accepted save operation и её наблюдаемой Task.
Domain хранит только identities, enums, opaque revisions и результаты.
Infrastructure владеет working/staged files и private journal. SQL provider
использует существующую отдельную DataAccess boundary; native/DB objects никогда
не выходят в Application/WPF. Preview/edit session сохраняет исходник и draft
до подтверждённого результата; GUI не пишет в файл архива напрямую.

| Фаза | Владелец и подтверждение | Ошибка/отмена и восстановление |
| --- | --- | --- |
| Review | Application + current SQL facts: actual context, full image/property/signature revision, формат/лица/confirmations | Изменённый ввод требует нового review; denied/conflict не отправляет запись |
| Client preparation | Изолированный imaging worker пишет новый принадлежащий операции файл; independent inspection: format/pages/bytes, hash | Отмена до dispatch оставляет исходник и dirty session; удаляется только собственный incomplete output |
| Archive staging | Infrastructure: exclusive-create `Temp/~operationGUID.PDF/TIF`, bounded streaming copy, fully closed verified output | Только собственный partial file можно удалить до dispatch; архив/root выбирается по trusted ID |
| Dispatch journal | Infrastructure атомарно сохраняет запись о намерении отправить; нет SQL без доступного journal | Journal содержит operation/token/IDs/revision hash/phase, без document bodies/passwords/URL; journal failure запрещает dispatch |
| Server procedure | SQL adapter выполняет исходный nonquery RPC через `ExecuteProcedureAsync` ровно один раз, без outer transaction/retry; finite connection/command deadlines | После dispatch cancellation/timeout/disconnect означает возможные effects. Нельзя удалить staging или вернуть NotStarted без доказательства |
| Receipt + inspection | Actual returned IDs + authorized exact metadata; source format/pages/bytes/archive membership и physical output независимо проверяются | ID сам по себе не доказывает успешный file save. Явные частичные факты сохраняются, результат остаётся OutcomeUnknown до подтверждения |
| Required finalization | Исходные отдельные операции реквизитов/лиц/связей/fax, их SQL parameters/results и transaction/effect boundaries; exact receipts; source triggers/rights сохраняются | Уточнение пользователя 05.10.2026 запрещает объединять операции в новую transaction решением агента. Подтверждённые partial steps остаются в receipt/journal; content не повторяется, recovery не становится implicit undo |
| Optional follow-ups | Work/message/navigation/editor handoffs через существующие use cases, после подтверждённого save | Ошибка наблюдается отдельно; не повторяет content write, не подделывает новый ID и не отправляет сообщение автоматически |
| Cleanup | Владелец удаляет только собственные files по token/exclusive lease после terminal confirmed outcome | Unknown сохраняет resources и journal; чужие/current archive files не компенсируются по сходству имени/размера |

Основные исходы: `NotStarted`, `Prepared`, `Committed`, `Rejected`,
`OutcomeUnknown`. `Committed` означает подтверждённый content receipt; обязательные
DB finalization steps дополнительно имеют свой статус. Полное пользовательское
сохранение успешно только когда content confirmed и required finalization complete.
Optional follow-up failure не отменяет content receipt.

`Rejected` после dispatch допустим только при доказанном отсутствии эффектов,
например typed validation до mutation/точная проверка server outcome. Одна
SQL exception/negative bool или отсутствие response таким доказательством не
является. Для частичного metadata-without-file состояния сохраняется unknown/
repair-needed; created row ID не превращает его в валидный сохранённый документ.

## Probe и восстановление без изменения схемы

Atomic replacement и разрешённый legacy non-atomic overwrite — разные capability.
Исходная procedure не принимает expected revision и выполняет file phase после
metadata COMMIT. Повторные client checks не доказывают CAS: concurrent legacy writer
может изменить данные после последнего чтения, во время RPC либо после подтверждения.
Client/session lock, которому legacy не подчиняется, этой гарантии не даёт.
Пользователь принял это ограничение для варианта B; native replacement допускается
через исходный протокол со свежими проверками, одним dispatch и явным partial/unknown.
Новая версия остаётся отдельным намерением. Simulator CAS не доказывает native CAS.

### Три разрешённые ветви replacement

| Ветвь | Сохранённый исходный протокол | Клиентская защита и подтверждение |
| --- | --- | --- |
| Обычное image | `SqlArchiveImageProcedure.Build`: reduced FileUpdate, положительные исходные document/image INOUT, Main=0; без реквизитов/type/storage/printed defaults | Exact source image/property revision, fresh права и подписи; observed main pointer из admission фиксируется в durable journal, сравнивается при повторном admission и последнем repository check перед RPC, затем в content receipt |
| Существующая печатная форма | Full insert с положительным document ID, новым image INOUT и printed-form ID; сервер удаляет прежний matching set до file phase | Явный `PrintedReplacementInventory`: весь matching set с полной image metadata и исходным MainImageId. Fresh bracketed reads сверяют весь set и подписи всех удаляемых images. Journal хранит только prior image IDs; readback требует их отсутствия и единственного нового matching image |
| SavePart remainder | `BuildRemainder`: исходные положительные document/image INOUT, type=0, пустые реквизиты, local DateTime **с временем**, protected=0, захваченный исходный Main; storage/printed omitted | Отдельные review/operation ID/dispatch, exact first completion, fresh source/signature/main checks. До второго submit durable DPAPI capture закрепляет second identity/artifact/baseline. Unknown второго не разрешает release companion и не отменяет успех первого |

Подпись любого вида, включая 101, запрещает физическое изменение своего image;
document signature запрещает изменение image, если `SignedAt > image.ModifiedAt`.
Подпись другого image сама по себе не запрещает unaffected image; изменившаяся
полная property revision всё равно требует нового review. Эти проверки не заменяют
серверных проверок и не закрывают concurrent-writer window.

`NativeDocumentSaveBoundary` сохраняет независимый physical digest inspection между
двумя exact metadata reads. INOUT IDs даже при ошибке RPC — наблюдение для reconciliation,
а не доказательство записи. Native destructive dispatch получает exact durable
`DispatchIntent`; последний уже обнаруженный main conflict запрещает RPC.

Для remainder genuine pre-admission rejection публикует conditional private
no-dispatch allocation fence под second operation ID; отсутствие journal само по
себе не считается отсутствием effects. Native persistence независимо проверяет
первый и второй terminal fences до release. Historical v1 captures читаются с
проверкой hash исходного decrypted payload, без требования пересериализовать старую схему.

После durable `ContentConfirmed` отдельный idempotent RAM observer инвалидирует
affected views/thumbnails даже при incomplete finalization; он не меняет dirty state.
После durable `Completed`, **до release preparation ownership**, отдельный editor
completion hook может принять только minted preparation ticket, exact artifact,
native full-image replacement, свежий canonical access и точную saved revision.
Поздние dirty edits не очищаются. Hook независимо сверяет trusted journal;
ошибка обоих hooks — отдельный follow-up issue, не отмена content и не новый dispatch.
Explicit readonly recovery безопасно повторяет hooks; отсутствующий/consumed editor
ticket — no-op. Фактическая UI-интеграция и native acceptance требуют отдельных receipts.

- Request/journal operation ID обеспечивает **локальную** последовательность,
  не server idempotency. Ровно одна отправка защищает текущую owned operation;
  это не гарантия exactly-once при crash/network failure.
- Для known existing image ID: новый read того же authorized identity и
  physical fingerprint; проверить full result/revision. Дата/size/actor отдельно
  недостаточны. Старый snapshot не предоставляет текущие permissions.
- Для новых объектов: использовать только достоверно полученные actual IDs.
  Когда response потерян до получения IDs, схема не имеет correlation field:
  нельзя автоматически выбрать «похожий» document/image по title/number/date.
  Нужен явный reconciliation с серверными фактами/оператором; resend disabled.
- Даже если staged file исчез, неизвестно, какой server phase завершился.
  Не удалять journal или draft по этому признаку.
- Journal recovery запускается при старте/явном действии/связанном событии через
  одну bounded queue; второго polling timer нет. Startup не повторяет writes.
- Cancellation до dispatch — отмена подготовки; после dispatch — прекращение
  ожидания с фиксацией unknown. Owner завершает свою задачу и сохраняет recovery
  ownership. Shutdown не блокирует UI бесконечно и не бросает background task.

## Последствия и границы

Добавляется явное partial/unknown состояние; оно может требовать действия
оператора. Private journal не хранит содержимое документов и не меняет схему.
Логи используют стандартный ILogger, safe IDs, phase/outcome/elapsed time, без
paths, document content, raw SQL, connection strings и exception text от сервера.

На стенде нужен **отдельный явно обозначенный simulator** server archive phase:
успех, rejection, late result, потеря response после effects, частичная metadata/
file failure, crash и отмена. Simulator не устанавливает master/native production
parity и не заменяет исходную процедуру в импортированной БД. Production save
включается лишь при доступной и проверенной external capability.

Порядок: B13.01/a design → B12 working-copy editor → B13 save adapter/
finalization/recovery → все stage tests/GUI/debug. До готового save workflow
dirty guard не считает draft сохранённым и не разрешает его незаметно потерять.
