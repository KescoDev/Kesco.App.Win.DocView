# ADR 0007 — сохранение документа, файла и восстановление

12.10.2026: исходный контракт replacement повторно сопоставлен в
[decision47](../features/archive-replacement-47/decision.md). Установленная исходная
процедура не предоставляет conditional revision guarantee для файла/metadata.
До отдельного изменения этого решения native replacement остаётся отказом;
поддержанные first save/copy/retention не считаются выполнением replacement.

Статус: B13.01/a, решение Codex по согласованному плану и делегированию DIV,
03.10.2026. Контракт перед B12; production save adapter пока не реализован.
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
| Server procedure | SQL adapter выполняет `ExecuteNonAtomicAsync` ровно один раз, без outer transaction/retry; finite connection/command deadlines | После dispatch cancellation/timeout/disconnect означает возможные effects. Нельзя удалить staging или вернуть NotStarted без доказательства |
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

Conditional replacement — отдельная capability: исходная procedure не принимает
expected revision и выполняет file phase после metadata COMMIT. Один client
recheck перед EXEC не доказывает atomic CAS до замены файла. Production adapter
должен показать, как baseline защищён весь этот промежуток, включая concurrent
legacy writers; session/application lock, которому legacy не подчиняется, такой
гарантией не является. До подтверждения этого контракта in-place replace сообщает
Unsupported до dispatch. Новая версия возможна только как отдельный явно выбранный
режим, без скрытого изменения пользовательского replace request. Simulator
должен проверять тот же контракт; его CAS не доказывает production CAS.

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
