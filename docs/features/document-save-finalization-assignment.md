# B13 — исходные лица, связи и привязка факса

Задание05.10.2026 **до реализации**. Дополнение
[save assignment](document-save-assignment.md). Полностью перечитаны
DocumentDALC.SetDocPersons1694–1733, DocLinksDALC.CheckDocLinkExists436–447 /
AddDocLink522–534, SaveToArchiveComponent.dialog_DialogEvent/Send/SendFromChild,
FaxDALC.CheckFax388–401/FaxHasDocImage265–276, SaveFaxComponent.OnDocumentSaved.
Из исходного снимка прочитаны sp_MakeDocsLink/sp_CheckDocsLink целиком,
tЛицаДокументов_Del/InsUpd, vwФаксы и tФаксы_ИзображенияДокументов_Ins.
Это чтение конкретных source objects, не запуск проверки схемы.

## Исходные серверные операции

- После подтверждённых doc/image IDs SetDocPersons выполняет один autocommit
  batch: DELETE **vwЛицаДокументов** для этого документа, Положение=0, отсутствующих
  в выбранных лицах и не защищённых подписью с Дата=Изменено. Затем **по порядку**
  отдельные IF NOT EXISTS(any position, NOLOCK) → INSERT(КодДокумента,КодЛица).
  Не писать Положение/Изменил/Изменено: defaults/triggers владеют ими, правами
  бухгалтерии и репликацией. Даже внутри batch нет общей client transaction;
  ошибка позднего INSERT не доказывает rollback предыдущих statements.
- SaveToArchiveComponent сначала обрабатывает родителей, потом детей. Original
  CheckDocLinkExists смотрит любую direct relation в vwСвязиДокументов(NOLOCK),
  **включая field relation**. Если она есть, новый general link не создаётся.
  Иначе один unqualified sp_MakeDocsLink: @ParentDocID Int,@ChildDocID Int,
  @FildID Int DBNull; Size/audit optional parameters omitted. Процедура сама
  вызывает sp_CheckDocsLink и владеет graph/cardinality/rights/audit/autodate,
  включая свою transaction. Никакой собственной замены graph/RPC/outer transaction.
- SaveFaxComponent.OnDocumentSaved идёт после links: CheckFax выполняет один
  INSERT Факсы_ИзображенияДокументов(КодФакса,КодИзображенияДокумента). Только
  эти два поля; исходный trigger владеет UDP12/registration effects. Incoming
  Direction=1, outgoing=2; исходный authorised vwФаксы остаётся источником доступа.
  Duplicate fax preflight не является атомарной single-image-per-fax гарантией:
  исходный composite PK допускает несколько разных изображений.

## Реализация в существующем B13 протоколе

Source-pattern correction05.10.2026, before code: full AddDBDocDialog insert
branch818–852 calls SetDocPersons only when personCount>0. Its separate
SaveImgFile branch1077–1113 uses the reduced DocImageFileUpdate and returns
without SetDocPersons. The current native finalizer incorrectly reused its
person batch for every mode. Restore the distinction: reduced ReplaceImage
confirms unchanged captured values/position-zero persons by read only; no person
DML. Full insert with an empty selection likewise performs no person write,
preserving existing roles. Unknown CopyImage native route is unavailable before
any finalization effects. Native remainder's full-insert type0 route is distinct
from reduced replacement and remains separately capability-gated; do not infer
its RPC matrix from the standalone simulator. Required completion may record
verified existing metadata without writing it. No new fields/SQL transaction.

Уточнение05.10.2026: constructor/constants DocumentDALC подтверждают view target,
а не physical table. Shared DocumentPersonSql теперь используется B11 и B13 по
[source-based restoration](document-properties-pattern-restoration.md).
View filter current directory codes сохраняется; new column writes отсутствуют.

1. Application finalizer вызывает provider ports в этом порядке, без WPF,
   filesystem или DataAccess. Один active+16waiting, конечный2min deadline
   включая очередь, caller-owned task. Coordinator является владельцем one-shot
   операции; recovery не вызывает finalizer автоматически.
2. Только NativeArchive и подтверждённые exact IDs/content. Для нового документа
   используется authorised pinned DocumentNodeContext(actual ID), не fictitious
   Work/Found membership. Для существующего — captured destination origin.
   Current metadata/person/signature snapshots сравниваются с полным предыдущим
   каноническим snapshot; shared read-only не становится writable. Read-only
   recheck перед каждым original mutation не выдаётся за server CAS.
3. Provider возвращает next canonical snapshot после verified step. Persons
   подтверждены, если selected IDs присутствуют (любая original position), а
   остальные position0 rows защищены original signature rule. Derived rows не
   удаляются. Реквизиты не записываются повторно: их уже обработал file RPC.
4. Links поддерживают только original general-link save route с FieldId=null;
   другой route отклоняется до mutation, пока нет отдельного source assignment.
   Parents→children, captured order внутри группы. Перед каждой связью перечитать
   target по его captured origin/full baseline и текущий saved root; после RPC
   проверить actual authorised direct relation и current root. Server autodate
   включается в следующий canonical baseline, не переписывается клиентом.
5. Fax проверяет current authorised direction и exact saved image/document;
   другой существующий image association требует review/conflict. Exact already
   present pair подтверждает этот requested step без повторного INSERT. Иначе
   original two-column INSERT, затем exact pair read. Не добавлять новую процедуру
   или client transaction/lock для искусственной атомарности.
6. Успешный original mutation с ещё не проверенным receipt не даёт completion bit.
   После нормального ответа post-read имеет отдельный finite10s deadline: поздняя
   отмена caller не уничтожает уже наблюдённое подтверждение. Uncertain failure
   не повторяется и не компенсируется автоматически.
   Original NOLOCK применяется только для исходного preflight: отдельное чтение
   подтверждения работает без этой подсказки. Dirty observation не является
   completion receipt. Это дополнительная read-only проверка, не новый write.
7. Закрытая partial finalization exception хранит только confirmed mask и safe
   issue. Coordinator монотонно сохраняет mask независимым10s journal deadline,
   даже при caller cancellation; draft/staging остаются до полного completion.
   Если journal write не подтверждён, UI result сохраняет observed mask, но
   сообщает JournalUnavailable/unknown, без fake durable revision/cleanup.
8. Только typed ILogger outcome/timing/step/error type; нет raw exceptions,
   draft/persons/paths/SQL в diagnostic fields. Native adapter не подключать к
   desktop до original master/file capability и полного B13 acceptance.

## Приёмка после всей B13 logic и visual

Original write columns/order/typed RPC/omissions/no outer transaction; derived
and signature-protected persons, original last-person trigger, ordered insertion;
general/field existing relation skip, original reverse/cycle errors and server
autodate/rights receipts; incoming/outgoing fax scope/direction/exact association,
concurrent original PK outcome; revoked/changed full revisions, fault/lost response
между statements/steps, late cancellation, partial mask/journal write failure,
bounded queue/deadline and safe logging. SQL fixtures только synthetic rollback,
no DDL/stub master/file EXEC. Source SQL2008R2 syntax не доказывает runtime parity.
Simulator finalization и native boundary tests — разные evidence. Затем finite
supervised GUI completion/reconciliation/owner shutdown; сейчас новые B13 tests
не пишутся, разрешены compile/format/existing regressions.

Logic-срез реализован05.10.2026; focused format/verify, Release build
0warnings/errors5.53s и42 existing architecture/logging regressions PASS/0SKIP1s.
New stage functional/SQL/fault/GUI acceptance ещё pending; native не composed.
