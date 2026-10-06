# Agent A — проверка remediation и обязательные исправления

Дата: 06.10.2026, Europe/Moscow. Ветка: `audit/codex-agent-a-remediation`.

Проверенный опубликованный HEAD: `24ade1113d4c2a0f9646c2cc7d23c63aa29d9beb`.
Implementation/regression commit: `6c142106c11237eaccf68d4965f4476a0a00fa20`.
База задания: `f0a80e943cff77c9149843b372ec2681784165d5`.
Текущее проверенное задание: [agent-a-remediation](../codex-prompts/agent-a-remediation.md).
Отчёт исполнителя: [handoff](agent-a-remediation-handoff.md).

## Решение

Исправления пяти ранее найденных строк подтверждаются на уровне проверенного
source diff и сопоставления с точным DALC baseline. Отчёт не подменяет simulator
или SQL2022 результатом production/SQL2008R2 parity. Границы Б сохранены.

Полный текущий regression пока **не принят**: десять SQL cases не прошли и
исключены из последнего зелёного запуска. Наличие честно описанного blocker
допускалось исходным Definition of Done; это не скрытый FAIL и не доказательство
нового production defect. Но по последнему указанию пользователя перед новым
развитием требуется закрыть замечания и проверить результат повторно.

Следующая задача — только исправление проверяемости текущего результата:
[Agent A — SQL-fixture corrections](../tasks/agent-a-regression-fixture-corrections.md).
Новый B13 функциональный срез, B14 и интеграция Б этим review не назначаются.

## Что проверено независимо

- GitHub commit/tree/compare на закреплённом HEAD: 45 changed files относительно
  базы задания; все implementation/test patches просмотрены.
- Merge `6c142106… -> 24ade111…` меняет только AGENTS, handoff и coordinator
  instructions/state. Код после указанного regression checkpoint не изменился.
- Фактические legacy gitlinks на `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`:
  DALC `e04c55a34e04b207020138eadbacd9336fee0159`, Document
  `cde65781b44a50b6abeef150baec2e23688e6cbd`.
  В DALC независимо прочитаны SettingsDALC, WorkDocDALC, PersonDALC и DocTypeDALC.
- Python-проверка содержимого CSV и точного Git tree: 133/133 SectionSha256
  совпадают по документированному LF/Trim/UTF-8 алгоритму.
- 42 progress rows: 23 StandVerified, 7 Implemented, 2 InProgress,
  9 Planned, 1 Analysis. Все ссылки Implementation/Tests/Evidence/ParityEvidence
  существуют; verified dependencies не противоречат статусам; ParityVerified — 0.
- CurrentDisposition заполнен для 41 строки: 31 Preserved / 5 Violation fixed /
  5 Blocked. Это независимая проверка согласованности реестра, а не новое
  подтверждение всех 31 production paths.
- Ни один из 45 файлов не находится в семи reserved roots Б.

Здесь нет dotnet и Windows/SQL-стенда исполнителя. Release build, 1744 tests,
actual worker и supervised GUI **не запускались координатором**. Их результаты
ниже — self-reported из опубликованного handoff; временные TRX и screenshots
не доступны через GitHub. Python consistency check не выдаётся за запуск
`Test-DocViewMigrationPlan.ps1` или за функциональные тесты.

## Исправления кода и границы

| Группа | Независимо прочитанный результат | Ограничение |
| --- | --- | --- |
| DIV-034/035 | SettingsDALC.SetSettings пишет writable vwНастройки без client transaction, IDs VarChar. Новые Writes/Pins используют тот же view, INonTransactionalDatabaseExecutor, ANSI Value; нет UPDLOCK/HOLDLOCK, retry или новых audit columns. Ошибка/отмена после admission передаётся как uncertain outcome | Targeted preference fields/advisory conditions не доказывают весь legacy settings workflow или runtime parity |
| DIV-060 | WorkDocDALC выполняет отдельные view commands. ChangeOriginalMembershipsAsync использует vwДокументыВРаботе, input order, observed prefix, отдельный receipt deadline; база не используется для обхода view при mutation | Foreign removal остаётся unavailable, когда исходный view не видит owner row; это явно описано, а не разрешено FullAccess |
| DIV-071 | Возвращён unordered TOP(1) territory scalar с обеими <>188/=188 ветками и no-row/zero смыслом | Boundary test проверяет форму SQL; полный production truth table не доказан |
| DIV-079 | DocTypeDALC.GetSlaveType TOP1/Int DocID соответствует новому scalar; URL14 читается отдельно, all-candidate browsing удалён | Внешний URL/native editor остаются gate |
| B13 lifecycle | Guid.Empty разрешён только private namespace restore/shutdown paths; per-save IDs по-прежнему обязательны. Decoder после capacity admission повторно проверяет cancellation и освобождает capacity через finally | Windows runtime здесь не повторён |
| B13 tests | Новые tests проверяют duplicate dispatch, lost response/recovery и ownership. Actual-worker cases явно opt-in и SimulatorArchive; native checkpoint не разрешается stand receipt | SavePart/recovery/printed/fax desktop acceptance неполна; B13.01/B13.02 честно InProgress |
| Logging regression | Independent file наблюдается при blocked console с deadline; active file открывается с FileShare.ReadWrite/Delete, cleanup остаётся в finally | Результат исправления под suite load пока только из handoff |

В изменённых production paths не найдено нового доказанного нарушения
проверенных пяти исправляемых границ. Это не blanket approval остальных
неизменённых B00–B13 подсистем.

## Замечания, которые должен закрыть А

### A-R1 — WorkBatch/WorkHistory зависят от глобально пустой activity table

`tests/DocView.Tests/WorkBatchSqlStandTests.cs:80–86`:
Fixture.Create требует COUNT(*)=0 в dbo.ПоследняяАктивностьСотрудника до подготовки
своих marked документов. Все три WorkBatch и все три WorkHistory cases используют
этот fixture. Одна существующая synthetic activity row делает шесть cases
невыполнимыми, хотя per-run данные ещё не созданы.

Сбой на нынешнем стенде сообщён исполнителем. Условие отказа независимо
подтверждено исходником; SQL reproduction координатором не выполнялся.

Нужно fixture/test isolation с сохранением исходных строк/полей. Удалять activity
rows, отключать triggers или ослаблять existing stand/authorization guards
ради PASS нельзя. Commit/concurrency tests не заменять одной внешней rollback
transaction: это меняет предмет проверок.

### A-R2 — SeedMessage также требует пустую activity table

`SubstitutionSqlStandTests.cs:133–139`: SeedMessageAsync отказывается работать,
если activity table непуста. Это используется в
ActiveSubstitutionReadsAndWritesCapturedEmployeeButNeverAdministersTheirFolders и
MessageSqlStandTests.RevokedSubstitutionCannotReadCapturedDocumentMessages.

Нужно сохранить actual substitution/message procedures и откат fixture-owned
изменений, проверяя исходное состояние вместо глобального отсутствия unrelated
synthetic activity.

### A-R3 — OptionsRead сравнивает с нулём вместо исходного снимка

`MessageReadSqlStandTests.cs:55–60`: test называется DoesNotCreateSettingsOrActivity,
но требует фиксированные 5000 и обе пустые таблицы. Product GetOptionsAsync
читает vwНастройки и возвращает существующее значение либо 5000 по default.
Само наличие настроек/активности до чтения не доказывает side effect.

Нужны отдельная проверка default в достоверно подготовленном rollback scope и
проверка populated baseline: exact before/after equality и фактическое expected
option. Простая замена Assert.Equal(0, …) на Count >= 0 не является исправлением.

### A-R4 — MessageSend fixture предполагает отсутствие settings row

`MessageSendSqlStandTests.cs:40–49`: default GoToNext ожидается true, затем
безусловный INSERT dbo.Настройки под текущим principal. Existing current-SID row
делает такой setup недействительным; конфликт существующей строки сообщён в handoff.

Нужно работать с original existing preferences/defaults в test-owned rollback
scope, сохранив exact baseline. И default branch, и явное значение 0 должны
остаться проверенными; production settings adapter менять ради этого теста нельзя.

## Точный список десяти незакрытых cases

- WorkBatchSqlStandTests.MixedCopyMoveDuplicateConcurrencyAndForeignBatchAreAtomic
- WorkBatchSqlStandTests.FailureCancellationAndTimeoutAfterWriteRollbackWholeBatch
- WorkBatchSqlStandTests.EndWorkKeepThenReadUsesExistingProceduresAndPreservesUnrelatedRecipients
- WorkHistorySqlStandTests.EndWorkUndoAllPlacementsRedoWholeActionPreservesMessageRead
- WorkHistorySqlStandTests.MixedReplayAndPostWriteFailurePreserveExistingMembershipAndStack
- WorkHistorySqlStandTests.WholeRemovalRestoresAllDocumentsAndPostWriteFailureRollsBackEveryPair
- SubstitutionSqlStandTests.ActiveSubstitutionReadsAndWritesCapturedEmployeeButNeverAdministersTheirFolders
- MessageSqlStandTests.RevokedSubstitutionCannotReadCapturedDocumentMessages
- MessageReadSqlStandTests.OptionsReadUsesLegacyDefaultAndDoesNotCreateSettingsOrActivity
- MessageSendSqlStandTests.AnyMissingRecipientRejectsWholeMessageBeforeInsertAndHiddenDocumentCannotSend

Названия здесь — без namespace `DocView.Tests.`; в filter/TRX использовать полные
имена из runner, а не угадывать их. Это cases для исправления, не approved exclusions.

## Известные результаты и gates

Исполнитель сообщил: первый unrestricted run 1743 PASS / 11 FAIL / 0 SKIP;
после logging/decoder исправлений run с ровно десятью exclusions —
1744 PASS / 0 FAIL / 0 SKIP. Последний результат подтверждает только эту selection,
а не full-suite PASS.

Native DIV-063/080/121/122/123, production SQL2008R2, внешние selectors и
некомпозированные B13 desktop routes сохраняют свои conditions-to-close.
Эта correction task не должна пытаться закрыть их выдуманным контрактом.

Повторная приёмка: affected SQL cases выполняются на populated guarded stand,
полный DocView.Tests идёт без исключения этих cases, а before/after snapshots
подтверждают отсутствие оставленных изменений. После исправлений координатор
повторно проверяет diff/handoff; только затем выбирает следующий этап.
