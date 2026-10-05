# B13.01 — контракт сохранения перед B12 и полное задание реализации

[Замена существующей печатной формы](document-save-printed-replacement-assignment.md).

[Явное завершение частичного stand-сохранения](document-save-completion-continuation-assignment.md).

[Детальный fax acquisition/association assignment](document-save-fax-assignment.md)
задаёт source paths, исходные две column writes и отдельные file/contact capabilities.

Обязательное дополнение [общего задания](../migration-agent-plan.md#18-b13--протокол-сохранения-импорт-merge-и-delete).
Baseline legacy cda8bc4; прочитанные CP1251 источники и source phase contract
зафиксированы в [ADR 0007](../adr/0007-document-save-protocol.md).
Состояние 03.10.2026: B11 StandVerified; B13.01/a спроектирован, реализация
порта/сохранения и acceptance pending. B12 может опираться на этот контракт,
но не объявляет сохранение рабочим до реализации adapter и receipt verification.

Текущий срез после перехода от B12: [реализация и остаток B13](document-save-progress.md).

Concrete standalone composition follows [runtime assignment](document-save-runtime-assignment.md);
portable creation/existing-source state follows [desktop assignment](document-save-desktop-assignment.md).
Selected-page capture and the independent remainder follow
[subset assignment](document-save-subset-assignment.md); a fragment has no page remainder.
Merge/delete portable review and original execution gates follow
[B13.02 assignment](document-archive-mutations-assignment.md).

Следующий execution-срез выполняется по [точному nonquery RPC заданию](document-save-dataaccess-assignment.md):
ADO.NET output parameters, исходные omissions и failure observations без нового SQL contract.

Shared editing source подготавливается по [заданию queue-owned transfer](document-save-editing-preparation.md),
не через borrowed B12 PreparedOutput и не по позднему graph snapshot.

Durable artifact/staging выполняются по [заданию private storage](document-save-artifact-storage.md);
удержание temporary provider lease само по себе не является restart recovery.

Review нового объекта и явный native capability gate реализуются по
[creation review assignment](document-creation-review-assignment.md), без вымышленного
persisted DocumentId=0 и без использования изменённого DIV-074 Similar adapter.

Шаблон реквизитов и original save settings выполняются по
[source-based defaults assignment](document-save-defaults-assignment.md):
процессная память для template, original settings fields и условный message write.

Creation Similar переносится по [original RPC assignment](document-creation-similar-assignment.md)
с source scalar wire/CSV bounds и visible-only projection после original результата.

Required persons/links/fax выполняются по
[original finalization assignment](document-save-finalization-assignment.md),
с отдельными server boundaries и сохранением подтверждённых partial steps.

Captured post-save choices и optional work/message/navigation/form действия
выполняются по [follow-up assignment](document-save-followups-assignment.md),
с проверкой provenance полного completion до любого native side effect.

Standalone server-file simulator/canonical catalog реализуется по
[отдельному заданию](document-save-simulator-assignment.md); marked stand IO
и SimulatorArchive receipt не подменяют native master/SQL capability.

Финальное уточнение пользователя 05.10.2026: **паттерны доступа к БД из DocView
с точки зрения серверной СУБД не меняются**. DIV допустимы в этих границах;
клиент не пишет в дополнительные поля таблиц, в которые legacy-клиент не писал.
Сравнивать назначение read/write, procedure targets и обязательные server effects,
а не автоматически запрещать любой новый .NET API/DTO. Не присваивать самостоятельно
server-owned audit/default/trigger fields. Схема и original procedures/triggers сохраняются.
Atomic replacement capability по-прежнему требует достоверного server/native
контракта: отсутствие новых column writes не создаёт такую capability.
Симулятор также не подменяет original SQL/native operation.

[Первый аудит всех DIV](../audits/div-dataaccess-contracts.md) обнаружил
изменённые B11 properties/link/signature boundaries. Они не являются нарушением
текущего правила сами по себе; требуется проверка server-visible patterns. Этот B13 срез
сохраняет original persons/links/fax boundaries как выбранный source-based маршрут,
пока их adapter и partial outcomes не реализованы. Required-step receipt и
повторное чтение не разрешают запись новых полей или фиктивный native success.

## Проверенные источники и оставшееся чтение

Повторное чтение active save/scan/fax/subset routes, procedure и merge callers:
[анализ маршрутов B13](document-save-routes-analysis.md). Он перечисляет
неподтверждённые external contracts; существование wrapper не означает parity.

| Source | Установленный контракт/задание |
| --- | --- |
| `SaveToArchiveComponent.Save/CreateDialog/dialog_DialogEvent` | Один pending dialog на рабочий файл; save result до work/links/messages/window/EForm; сохранить сценарии явно, убрать globals/modal synchronization |
| `AddDBDocDialog.buttonOK_Click`, строки 638–856 | Color/page preparation → client temp → archive Temp → output IDs → отдельные persons; warning/error/cancel, type/country/Similar guards reuse B11 |
| `AddDBDocDialog.SaveAfterAdd`, строки 1077–1117 | Update merged/add image, удалить source image только после подтверждения нового; определить exact delete authority до B13.02 реализации |
| `DocImageDALC.GetStandardExtensionName/DocImageInsert/DocImageFileUpdate` | Только PDF/TIF, nullable new IDs, type/date/printed/main/original-storage fields; current wrappers bool не дают complete receipt |
| `DocumentEnvironment.GenerateTempFileNameOnGUID` | `~GUID.extension`, basename в procedure; modern file lease создаёт без File.Exists race |
| `sp_ИзображенияДокументов_InsUpd`, весь body в snapshot | Source metadata COMMIT → master native file → size/date/main/replication/UDP; no outer transaction fiction, constraints stay server-owned |
| `SavePartComponent`, `SaveFromImageComponent`, scan/fax save components | Прочитать полностью перед соответствующими route adapters; inputs/pages/scanned/printed/fax ownership не считать уже перенесёнными |
| `sp_Delete_ИзображениеДокумента`, merge/document delete procedures и triggers | Полное чтение перед B13.02: main/signature/form/links/financial/rights restrictions и filesystem side effects |
| `master.sp_CreateDocImage` и archive native code | Нет implementation в трёх snapshots; production gate, никакой неявной замены DDL/фиктивной save success |

## B13.01/a — контракты, которые нужны редактору

1. Domain: distinct stored format, save mode, immutable expected source revision,
   prepared artifact descriptor (opaque ownership token, count/bytes/fingerprint),
   phase/outcome/actual identities, required-vs-optional completion.
   Не хранить WPF/FileStream/connection/native handles, arbitrary file paths
   или title-based server correlation в neutral contracts.
2. Application ports: preparation/inspection; trusted archive staging lease;
   journal; source fact/recheck; server save dispatch+probe; DB-only finalization;
   owned cleanup; follow-ups. Document editing calls the same accepted workflow
   as import/new/version save; не создавать второй скрытый persistence path.
3. Строгое разделение pre-dispatch cancellation и post-dispatch unknown.
   Prepared artifact — результат file inspection, не сохранённый документ.
   Actual IDs — nullable до receipt, никогда synthetic ID 0.
4. Реализацию full save orchestration завершить после B12. Не подключать
   production menu Save к неподтверждённому adapter и не разрешать dirty guard
   отвечать «сохранено» после простого создания temp-файла.

## B13.01/b–g — последовательность всей логики

1. Прочитать оставшиеся route/save procedures выше, дополнить input/default/
   side-effect/error matrix; любое DIV записать **до** его кода.
2. Immutable accepted request: captured actor/read origin, full source revisions,
   new/existing/version/replace/printed/move mode, main flag/original storage,
   property/person/link draft, selected pages и output format. Review + approvals
   reuse B11 rules; создание документа требует хотя бы одного действительного
   человека, source country/number/Similar confirmations сохраняются.
3. Imaging worker: page-wise preparation в своём working directory; explicit
   selected-page/rotate/crop/annotation policy, bounded buffers, cancel/timeout,
   no full compressed file or all bitmaps in RAM. JPEG/PNG → TIF/PDF перед staging.
   Independent reopen проверяет format/pages/bytes/fidelity до server dispatch.
4. Infrastructure staging: root из configured archive ID; exclusive-create
   correct basename в Temp, hash/bytes verified; закрытые streams до procedure.
   Record durable dispatch intent before calling server. Journal failure не
   допускает mutation. Journal не является диагностическим логом/местом для PII.
5. SQL provider через DataAccess `INonTransactionalDatabaseExecutor`: ровно один
   original procedure вызов с SQL2008R2 parameters, no outer transaction/retry.
   Обозначить unsafe-to-retry любые failures после dispatch; current rights и
   source revisions recheck. Atomic conditional replacement требует отдельной
   capability по ADR; pre-EXEC recheck не заменяет защиту до native file phase.
   Master/native capability missing — явная unavailable
   capability, не вызов заведомо неработающего save с частичными rows.
6. Actual receipt из output IDs + exact authorized re-read + independent physical
   inspection. Content confirmation до cleanup, history reset, work/navigation.
   Неполный/несогласованный receipt — unknown; journal/working copy сохраняются.
   `DocImageDALC.DocImageInsert` читает оба output IDs и при false от CMD_Exec.
   Native failure с фактически наблюдёнными положительными IDs передаётся как
   отдельная failure, IDs сохраняются в journal; нельзя считать её успешным
   dispatch или выполнять finalization автоматически. Exact probe — только по
   отдельной recovery операции, без повторения исходного RPC.
7. Required metadata/persons/links/fax finalization сохраняет **исходные отдельные
   SQL операции, параметры/результаты и транзакционные границы**. Не объединять их
   в новую client transaction по DIV. Подтверждённые шаги записывать отдельной
   маской receipt/journal; ошибка следующего шага не откатывает прежний commit.
   Повтор только явно выбранного незавершённого шага с current recheck, не file write.
   EForm save только по validated fixed-ID server callback/re-read, никогда по URL.
8. Follow-ups: existing work/message/link/editor use cases и finite owned UI;
   failed optional action не повторяет save. Post-save draft/view updates только
   по canonical receipt. Main-image change и old-image deletion получают свои
   rechecked server restrictions, не произвольный raw DELETE.
9. Recovery: startup event/user action → bounded queue → exact probe; no new
   timer. Неизвестные new IDs требуют явного reconciliation, не fuzzy lookup.
   Compensation только own verified object, никогда production data по сходству.
   Новые подтверждённые partial required-step bits сохранять монотонно в journal,
   не только в возвращаемом UI result. Probe не может молча потерять ранее
   подтверждённые bits; это InvalidReceipt, без cleanup или нового dispatch.
   Запись наблюдений после successful probe имеет отдельный конечный deadline,
   даже если caller отменил ожидание. Mask — подтверждённый exact completion,
   не вывод из наличия любых persons/links/fax. После restart без private candidate
   нужна отдельная current finalization review, а не догадка о желаемых данных.
10. Полная логика всех routes → source-shaped AddDBDoc/save/Similar/progress/
    recovery visual → stage unit/integration/simulator + supervised GUI → debug.

## Приёмка после логики и visual

### Следующий logic-срез: explicit local-file preparation

Application adapter потребляет one-shot `EditingImportSelection` существующего
isolated provider; файл пользователя не удаляется/не переименовывается. Только
`LocalDocumentSaveSource`: shared editing draft требует отдельной queue-owned
reservation и не подменяется более поздним graph. По inspected native pages
строится metadata-only snapshot выбранных zero-based indices в захваченном порядке;
crop/output options используют существующие Domain rules, не новые codec paths.
Подготовка и independent reopen выполняются существующим native output preparer;
проверяются format/count/bytes/hash и каждая ожидаемая physical geometry.

Максимум16 retained operations, source/output leases зарегистрированы до validation,
duplicate operation ID разделяет только тот же request/task, а не повторно потребляет
picker token. Failed cleanup сохраняет ownership для наблюдаемого retry cleanup;
unknown dispatch никогда не вызывает Release. Нет checkpoint или SQL operation.
Composition не закрывает общий artifact provider при retained unresolved operations;
перенос private artifacts под durable recovery/staging lifetime должен быть выполнен
до подключения desktop/native Save. Новые functional tests — после всей B13 logic/visual.

### Техническое задание private journal — до adapter-кода, 05.10.2026

Приватный bounded metadata-only журнал сохраняет opaque tokens, actual IDs,
phase/revision/backend и file integrity facts, без реквизитов/лиц/содержимого.
В нём нельзя автоматически реконструировать финализацию после restart.
Simulator receipt явно отличается от NativeArchive и не сбрасывает реальный
SQL/archive draft. Повторный Submit существующего operation ID не выдаёт
checkpoint для нового draft; recovery — отдельное explicit действие.

Filesystem flush/rename может зависнуть на уровне ОС. Использовать существующий
job-limited document worker для **отдельной business-agnostic private journal
команды**: один bounded framed stdin request, root только private LocalAppData
DocView/SaveJournal либо уникальный TEMP fixture, owned marker, GUID filenames,
exclusive process-safe lock, scalar JSON до8KiB, conditional whole-record hash.
Parent transport имеет10s deadline + конечное завершение собственного процесса.
Нет DB/Domain dependencies в worker; phase-transition validation остаётся Application.
Это продолжает существующую изоляцию private artifact filesystem housekeeping,
не вызывает decoder/GPU и не требует нового executable/dependency.

Перед подтверждением write: exclusive-create own temp, write/flush-to-disk,
closed stream, same-directory atomic replace. Active journal ограничен256
records; terminal записи хранятся отдельно и не участвуют в startup scan.
Partial worker response/crash не доказывает отсутствие journal write; повторная
phase запись требует exact read/CAS, не запускает повторный server dispatch.
Terminal flag находится в technical envelope; после crash между replace и
relocation очередной read/pending scan завершает перенос, без knowledge of Domain.
Identity envelope и inner record проверяются раздельно; strict JSON отвергает
duplicate/unknown/missing required fields. Журнал не принимает пропущенный backend
за NativeArchive. [Required constructor fields](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonserializeroptions.respectrequiredconstructorparameters?view=net-10.0)
и [duplicate policy](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonserializeroptions.allowduplicateproperties?view=net-10.0).
Подтверждение process-crash durability и storage/power-loss guarantees — разные
проверки. [NET flush-to-disk](https://devblogs.microsoft.com/dotnet/file-io-improvements-in-dotnet-6/)
обосновывает explicit disk flush; durability VM/storage остаётся acceptance gate.

- Нет document ID 0, повторной automatic save, PII в logs/journal или schema DDL.
- До dispatch: cancel/render/staging/journal failure не меняют источник/БД.
- После dispatch: timeout/cancel/disconnect не превращаются в NotStarted;
  source task завершена и recovery ownership сохранено.
- Fault matrix: каждый phase boundary, missing/invalid IDs, lost response после
  confirmed effects, failed persons/links, retry optional message, crash/restart,
  source access revoke, same-timestamp full revision race, retained source file.
- SQL mapping/transaction tests и **отдельный** server-file simulator проверяются
  как разные контракты; native production capability остаётся именованным gate.
- Independent reopen: pages/order/format/tags/PDF text/resources/annotations,
  100 MB compressed document bounded memory; no silent rasterization/loss.
- GUI: new/version/replace/printed/partial → source dialogs → save/reopen;
  cancellation retains draft; unknown blocks resend until explicit reconciliation;
  unexpected dropdown/window и owner close имеют внешние finite deadlines.
- B13.02 merge/delete и B14+ output не объявлять закрытыми этим протоколом.
