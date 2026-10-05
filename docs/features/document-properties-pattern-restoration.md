# B11/B13 — исходные записи реквизитов и лиц

Задание05.10.2026 **до правок кода**, по финальному требованию пользователя
о server-visible access patterns. Источники прочитаны полностью для изменяемых
веток: PropertiesDBDocDialog.SaveDoc876–942/SavePerson944–966;
DocumentDALC.SetDocProperties1602–1692/SetDocPersons1694–1728 и constructor/constants;
SQL vwЛицаДокументов, tДокументы_InsUpd, tЛицаДокументов_Del/_InsUpd.
Baseline cda8bc4, без изменений legacy/schema/build guards.

## Доказанные нарушения и исправление

1. Native B11 port имеет только INonTransactionalDatabaseExecutor: отдельный
   metadata UPDATE **vwДокументы** (шесть исходных полей) → отдельный persons
   command **vwЛицаДокументов**. Убрать client serializable transaction/locks,
   combined set-based INSERT; исходные ordered IF NOT EXISTS(NOLOCK) inserts,
   только КодДокумента/КодЛица. Derived/signed roles и audit/default/trigger fields
   не присваивать клиентом. B13 finalization переиспользует тот же original persons
   builder: прежний physical-table write ошибочен независимо от отсутствия DDL.
2. Metadata command сохраняет source @DocID/@TypeID/@Name/@Number/@Date/
   @Protected/@Descr mapping, byte protection (TinyInt через ADO.NET/Dapper),
   optional DateTime parameter, SQL NULL when absent. Driver inferred string
   sizes, no server field extension. Metadata update не нужен для unchanged values.
3. Full current source/authority and facts checks read-only, не обещают atomic CAS
   с последующей original write. Original view/trigger остаётся final authority.
   Перед вторым command перечитать exact verified intermediate snapshot; revoke /
   concurrent change/cancel не даёт permission на оставшуюся mutation.
4. Each normally acknowledged command → independent10s authorized receipt,
   late caller cancellation не стирает наблюдённые эффекты. Target values сравнить
   с original server normalization (number SQL space trim;2140/2144 space removal),
   date preserves captured intraday when unchanged. Persons receipt проверяет
   selected present, removable absent, derived/signed preserved, same metadata/
   signatures. Catalog/query receipt разрешён только через independently authorized
   pinned card; Work/Shared остаются exact membership/grant, без fallback.
5. Exception carries safe confirmed Metadata/Persons mask, no property content,
   SQL/raw errors or fake rollback. First dispatched error may be partial;
   second failure retains verified first mask. No automatic replay/history receipt.
   MVVM shows partial status, quarantines write and history until explicit reload.
   Whole-action history остаётся одной client записью после полного verified outcome,
   replay использует original separate writes (DIV-076).
6. Empty editable selection: original SetDocPersons removes all visible position0
   without signature guard. Для existing signed roles zero selection не запускает
   unsafe branch: ReviewRequired до первой mutation. Это client refusal to admit,
   не новая server command/column/trigger. Nonempty original branch сохраняет
   original signature-date guard. Empty selection без signed roles разрешена только
   если validated derived roles удовлетворяют существующим правилам документа.

## Приёмка исправления

После реализации: focused format/verify/full Release, existing property/rules/
history/link/architecture regressions; rollback-only SQL faults after metadata
commit, persons completion/lost response/read failure/cancel/concurrent revoke,
closed partial mask and no native transaction API. Rename old atomicity test
to truthful separate-step behavior. Supervised existing native properties GUI
with actual exit and owned fixture cleanup. Это B11 defect fix, не преждевременная
новая B13 functional test phase и не production/SQL2008R2 parity.
