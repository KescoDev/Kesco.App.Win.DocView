# B08 — восстановление исходных saved-query write boundaries

Задание05.10.2026 перед исправлением DIV-028. Прочитаны полный QueryDALC.Save,
SearchOptionsDialog.SaveXML736–755, FoundNode.Rename_DialogEvent321–363,
DeleteQuery/DALC.Delete/Rename/SetField, original query view/table; в snapshot
нет own query trigger. Это source-object inspection, не full-schema/build check.

## Исходный серверный паттерн

- SaveXML: original name lookup/explicit Yes → **отдельный DELETE конфликта** →
  QueryDALC.Save. Update writes Запрос,КодСотрудника,XML; insert those three fields,
  original returned identity is @@IDENTITY. Original UPDATE has no client outer
  transaction spanning conflict deletion/save. No client audit/default assignment.
- FoundNode.Rename: DALC.Rename/SetField updates **только Запрос**, затем при
  успехе отдельно удаляется old-name conflict. XML/КодСотрудника при rename не
  пишутся. Это другой write contract и другой порядок, не Save с прежним XML.
- Delete is one original view-row deletion, never found-set/document deletion.
  Original vwЗапросы filters current employee; actual unique SID operator is
  checked before modern operation. No employee row locking/client transaction.

## Новая реализация в этих границах

1. Отдельный captured RenameOnly флаг: source обязателен, XML остаётся original;
   explicit conflict continuation сохраняет kind. No save-as rename.
2. Read-only preflight checks unique actor, source/conflict full snapshots,
   ambiguity и original varchar/text representability. No UPDLOCK/HOLDLOCK or
   outer transaction. Individual conditional UPDATE/DELETE compare only their
   own captured source snapshot to avoid blind overwrites; это same single-row
   write target/columns, не общая atomic replace/CAS multi-step promise.
3. ExecuteNonAtomicAsync runs each original mutation separately. Save writes three
   original fields, rename one; insert identity observation uses original
   @@IDENTITY, not OUTPUT/SCOPE_IDENTITY. Read-only receipt SELECT may follow each
   command; no extra persistent write. No new fields/procedure/schema or retry.
4. Save conflict delete precedes source write; rename source write precedes
   conflict delete. Validate fresh relevant snapshots before each write. If a
   later step fails/changes/cancels, preserve confirmed earlier steps and quarantine
   UI until explicit read reconciliation. No automatic compensation/replay.
   A thrown/unknown mutation is not proof of rollback. Source save failure after
   conflict deletion must clearly report that previous query may already be gone;
   rename failure after source write must retain the new source identity/name.
5. Known no-effect denial before any mutation may return ordinary domain outcome.
   After any confirmed effect, incompatible subsequent outcome becomes safe
   partial/unknown exception carrying only closed step flags/actual source ID.
   Cancellation preserves those facts in an OperationCanceledException subtype.
6. Existing simulator memory atomicity remains its implementation detail; it is
   not native SQL effect/failure evidence. Native regressions use rollback fixture
   plus a faulting DataAccess boundary between actual original commands.

## Проверка completed-B08 fix

Native read/save/rename/delete/overwrite original field sets and phase order;
lost response/failure after conflict deletion or confirmed rename; no native
WriteAsync transaction API; revoked/changed source and conflict, unchanged XML
on rename, encoding/ambiguous names, current operator. Update existing SQL/unit
tests and add deterministic regressions for confirmed defects. Existing supervised
saved-query tree simulator GUI must finish including process exit/menu shutdown;
it validates visual/state flow, not original SQL fault boundaries. SQL effects
remain fixture-only rollback; SQL2008R2 runtime/production parity not claimed.

## Проверено05.10.2026

Full Release build0warnings/errors7.97s; focused format/verify PASS;65 focused
existing/fix regressions PASS/0SKIP46s. Native view/commands verified inside
external rollback-only synthetic fixture. Boundary wrapper exposes no transaction
API and injects faults before/after actual independent commands. GUI existing
saved-tree simulator PASS including owner-close/actual exit0, unexpected dialogs0.
[Подробности](search-validation.md). Production parity и SQL2008R2 runtime open.
