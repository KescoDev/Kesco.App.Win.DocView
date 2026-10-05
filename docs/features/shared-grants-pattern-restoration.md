# B05.04 — original individual grant commands

Задание05.10.2026 до code changes. Источники: ShareWorkFolder.FillList/
UserDialog_DialogEvent/buttonRemove_Click/checkFullAccess_Click целиком;
FolderDALC.GetClients/AddShare/SetRights/RemoveShare и constants; source
tПапкиДокументовОбщийДоступ_InsUpd. Baseline cda8bc4, legacy/schema не менять.

## Обязательная реализация исправления DIV-061

- Separate INonTransactionalDatabaseExecutor для grant path, explicitly supplied
  в existing SqlSharedFolderStore constructor; membership adapter не менять этим
  срезом. Remove XML/set-based grant batch/outer transaction/lock ranges. Preflight
  actual owner/non-root/current recipient/revision остаётся read-only; он не даёт
  atomic CAS через standalone server commands. DELETE owner guard сохраняется.
- Whole captured input check before first command; затем input order, one original
  operation per recipient, current individual revision/owner check перед каждым
  command. Add: ПапкиДокументовОбщийДоступ(FolderID,ClientID,Rights) и original
  SCOPE_IDENTITY; SetRights: только Права WHERE original share ID; RemoveShare:
  original share ID. Byte Rights, positive Int IDs, no client audit assignment.
  Original trigger owns audit and errors; no new procedure/column/transaction.
- **Same value SetRights всё равно вызывает original UPDATE**: source trigger
  обновляет audit даже при unchanged rights. Старое DIV-061 no-op/audit правило
  superseded server-pattern requirement. Add already-existing recipients UI
  по-прежнему skips before dispatch, без downgrade; stale full-set preflight
  отвергает запрос до writes. Individual race after preflight не выдавать за CAS.
- Normal response → independent10s actual owner receipt, no late-cancel loss.
  Created ID read only original positive integral SCOPE_IDENTITY; receipt binds
  actual ID+folder+recipient/access. Delete observes absence. Final bounded owner
  snapshot revalidates all intents before full completion. No lost-response retry.
- Partial/error/cancel after dispatch: safe exception with possible-effects flag
  and confirmed prefix count, no names/SQL/employee payload. Later revoked/stale
  authority stops remaining writes and preserves prefix. MVVM keeps detached UI
  inputs, marks uncertain, reports confirmed count, disallows write until explicit
  successful reload. Never reports whole-set rollback. No false success/history.
- In-memory stand follows sequential prefix semantics and same-value audit update;
  existing BeforeCommit remains pre-first admission fault. Add deterministic
  before/after individual grant hooks; optional later fault/cancel retains earlier
  effects. These hooks are stand-only, no production backend fault flags.

## Проверка после исправления

Native source-based command/parameter assertions via port with **no WriteAsync**,
real SQL rollback-only faults before/after second original command, response/read
loss, cancel/revoked owner, same-value server audit, direct original IDs and no
outer transaction. Existing shared browse/membership/history/property regressions;
portable partial UI quarantine. Existing finite supervised shared-folder simulator
GUI with actual exit. Native SQL/fault tests не выдавать за native GUI/prod proof;
SQL2008R2 runtime remains B20 gate. Required documentation/CSV/DIV updates и local
commit; после commit продолжить remaining source fixes/B13, без остановки.

## Результат проверок05.10.2026

47 focused tests PASS/0SKIP8s: native original parameter/command boundaries,
real same-rights trigger audit, partial first/second response and receipt faults,
cancellation, actual owner revocation, original SCOPE_IDENTITY/order, existing
membership/content/portable quarantine/architecture regressions. SQL fixture
rollback only, triggers не выключались. Single-folder owner transfer hits an
original notification-trigger scalar assumption; revocation fixture transfers
two newly created synthetic folders together and independently checks owner2.
Это только fixture construction, production SQL не подменялся. Release build
0warnings/errors3.92s; source focused format verification выполнен до test change,
final verification/finite GUI result записываются после завершения сценария.

GUI runner correction before code: original semantic Expand on an inactive main
window did not expose the WPF popup. Activate only the owned main window through
the bounded focus driver before menu expansion; do not bypass a disabled command
or raise the existing deadlines. Two finite runs failed at the menu: first the
popup was not exposed; with explicit focus Windows refused foreground activation
("Target did not acquire the foreground; no input sent"). Supervisor observed
actual worker exit1 and cleaned only owned processes. TEMP results
docview-shared-folders-ui-227d688042f24abb8ae05eb95cce4391 and
docview-shared-folders-ui-4d6de01942c647f1895517576c6a069b are not committed.
Current GUI acceptance remains **unverified**, not a PASS or visual-parity claim;
rerun when the interactive test session permits owned-window activation. No
unrelated windows/security settings were changed. Independent migration continues.
