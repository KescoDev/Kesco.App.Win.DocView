# Agent A: assignment перед исправлением contracts

Вход: [Step01 disposition](../audits/dataaccess-current-disposition.md), commit
5d1719e. Изменения ограничены пятью установленными строками; новые серверные
процедуры, DDL, audit writes, outer transactions и retry запрещены.

## Группа 034/035 — настройки и закрепления

SettingsDALC.SetSettings использует UPDATE vwНастройки без client transaction,
@IDs VarChar, остальные поля — существующие preference columns. Initial
sp_Настройки уже восстановлен, его не менять. Перевести последующие preference
и pin updates на INonTransactionalDatabaseExecutor и original writable view.
Captured checks оставить read-only/advisory, без UPDLOCK/HOLDLOCK и обещаний
атомарного preflight. Pin encoding использовать ANSI для исходного @IDs.
После possible dispatch cancellation/missing response — CatalogAccessException
CommitOutcomeUnknown, не повторять write. Focused fake должен запрещать WriteAsync
и проверять view target/no locking/no extra columns. Existing rollback-only SQL
tests проверяют реальный view, не production runtime.

## Группа 060 — общие memberships

WorkDocDALC.AddDocToWorkFolder/RemoveDocFromWorkFolder пишет vwДокументыВРаботе,
autocommit каждого original вызова. Base-table bypass недопустим, даже если
реальный view не позволяет recipient менять owner membership. Сохранить distinct
shared-authority guard, но вернуть view target и отдельные команды в input order.
Observed receipt не является server CAS: после dispatch ошибка/refusal означает
partial/unknown и quarantine без retry. SharedFolderException уже переносит
MayHaveCommitted/ConfirmedCount. Нулевой before-dispatch guard означает null;
после первого dispatch guard loss не может выглядеть whole-action denial.
Сохранить только проверенные transitions; не обещать transaction counts.

## Группа 071 — country scalar

PersonDALC.CheckPersonsCountry: validated person IDs, TOP1 territory from
Справочники.dbo.vwЛица(NOLOCK), no order; checkin <>188, opposite =188; no row→0.
Восстановить этот исходный scalar внутри read preflight. Client warning rule
использует фактический scalar, не новый server EXISTS foreign predicate.
Не чинить nondeterminism серверной заменой. Новое прямое требование сохранить
server pattern имеет приоритет над старым агентским DIV-071.

## Группа 079 — child contract

DocTypeDALC.GetSlaveType: sole @DocID Int, TOP1 service ID from original three
views, no ORDER BY. Вернуть scalar selection и client page над максимум одной
строкой. URL14 читается отдельно, captions формировать по actual ID без нового
contract metadata join. Recheck выбирает тот же исходный scalar и сравнивает ID;
неизменные URI docid/contractid исправления сохраняются. Множественный browser
выбор выключается естественно (HasMore=false); внешний URL остаётся unavailable.

## Проверка и обновление evidence

Сначала узкие wire/fault тесты, затем existing feature tests и Release/format.
После проверок CurrentDisposition/Evidence в CSV добавляются отдельно от
historical Status. PreservedStatic не означает GUI/production/SQL2008R2 PASS.
Новые B13 тесты остаются после supported slice; remediation regression tests
написать сейчас, как требует Step02. Agent B roots не меняются.
