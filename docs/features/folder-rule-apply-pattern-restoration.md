# B05 — original manual rule execution (DIV-057/059)

Source-based задание05.10.2026. Прочитаны активный
FolderRuleDALC.ApplyFolderRule и полный неизменный
sp_ПрименитьПравилоПапкиДокументов. Собственный matcher+INSERT/DELETE под
новой transaction менял server workflow и явный состав INSERT: original
процедура вставляет DocumentId/FolderId, employee определяется исходным сервером.

1. Native provider сохраняет original StoredProcedure call, Int rule ID,
   optional Int source folder **отсутствует для root**, Bit include-subfolders.
   Не добавлять employee/wait/новые inputs или client transaction/retry.
2. Authorized rule/revision/source preflight остаётся read-only и не обещает
   atomic CAS до RPC. Advisory preview использует неизменные source predicates/
   scope из original procedure, без её mutation statements. SQL body хранится
   в provider как source contract, не исполняется через новую rollback transaction.
   Cycle loops/table-variable constraints и ошибочный negative relation source
   сохраняются в native preview: исправление только клиента не исправляет server.
3. Root/subtree original scope охватывает authorized view, а не новый employee
   параметр. Preview сообщает broad server scope до Apply. Receipt не должен
   выдумывать exact employee-only transitions или причинность before/after reads.
4. У процедуры нет returned match/transition set. Normal RPC completion — отдельный
   AppliedWithoutTransitionReceipt, не фиктивный нулевой WorkBatchReceipt.
   Refresh workspace, не записывать guessed undo history. Error/cancel after dispatch
   остаются uncertainty с сохранённым editor и без повторного EXEC.
5. Domain/simulator corrected negative matcher и exact atomic transitions остаются
   явно simulator contracts. Их tests не доказывают native SQL semantics. Восстановленный
   native путь не пишет own employee/audit fields и не меняет procedure/schema.

После логики/visual исправления проверить existing SQL rollback fixtures с original
RPC: scope, source omission, matches и preservation rule/Work, protected permission
cases, negative source defect; unit/presentation acknowledged-without-history,
uncertain outcome, preflight stale. Test fixture rollback — внешняя изоляция,
не новая production strategy. Production corpus и SQL2008R2 runtime unverified.

Проверка05.10.2026:41 focused folder-rule/copy tests PASS,0 SKIP,9s.
Original procedure реально выполнена в synthetic rollback fixture: literal matching,
root deletion во всех visible workspaces, non-root/subtree copy, duplicate/no-match,
revoked preflight, original negative defect. Presentation acknowledgement завершает
apply и запрашивает workspace refresh без history. Native GUI/production parity не
заявляются; existing simulator scenario проверяется отдельно от SQL semantics.

Existing supervised simulator GUI выполнен до конца:44.4s, unexpected dialogs0,
actual owned-process exit. CRUD/preview/apply/whole-action simulator undo и child
closure прошли. Native SQL scope/acknowledgement проверен SQL/unit, не этим GUI;
NativeInputVerified=False, numeric legacy visual percentage не измерялся.
