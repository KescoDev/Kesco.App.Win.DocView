# B13.01 — контракт сохранения перед B12 и полное задание реализации

Обязательное дополнение [общего задания](../migration-agent-plan.md#18-b13--протокол-сохранения-импорт-merge-и-delete).
Baseline legacy cda8bc4; прочитанные CP1251 источники и source phase contract
зафиксированы в [ADR 0007](../adr/0007-document-save-protocol.md).
Состояние 03.10.2026: B11 StandVerified; B13.01/a спроектирован, реализация
порта/сохранения и acceptance pending. B12 может опираться на этот контракт,
но не объявляет сохранение рабочим до реализации adapter и receipt verification.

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
7. Required DB-only metadata/persons/links finalization под одной conditional
   transaction, original views/triggers; отдельный status в receipt. Повтор только
   явно выбранного незавершённого шага с current recheck, не самого file write.
   EForm save только по validated fixed-ID server callback/re-read, никогда по URL.
8. Follow-ups: existing work/message/link/editor use cases и finite owned UI;
   failed optional action не повторяет save. Post-save draft/view updates только
   по canonical receipt. Main-image change и old-image deletion получают свои
   rechecked server restrictions, не произвольный raw DELETE.
9. Recovery: startup event/user action → bounded queue → exact probe; no new
   timer. Неизвестные new IDs требуют явного reconciliation, не fuzzy lookup.
   Compensation только own verified object, никогда production data по сходству.
10. Полная логика всех routes → source-shaped AddDBDoc/save/Similar/progress/
    recovery visual → stage unit/integration/simulator + supervised GUI → debug.

## Приёмка после логики и visual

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
