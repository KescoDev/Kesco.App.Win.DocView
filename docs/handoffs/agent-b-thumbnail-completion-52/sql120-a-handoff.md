# B52-SQL120 — точный handoff внешних бюджетов А

Основание: `docs/tasks/database-command-timeout-120-2026-10-12.md`, coordinator base `a864e6d5`. Это предложение изменений чужих файлов; ниже не заявляется их применение или runtime PASS.

Б реализовал `DatabaseAwareDeadline.CommandTimeoutSeconds=120`, реальные ADO/Dapper command boundaries и фазовые execution timers. `DatabaseAwareDeadline` — additive disposable scope: автоматический non-SQL таймер приостанавливается executor на весь SQL admission/open/execute/cleanup, после чего возобновляется с остатком. Отдельные caller/lifetime tokens никогда не приостанавливаются. CommandTimeout по-прежнему применяется драйвером, connection timeout отдельно. AsyncLocal переносится через обычные awaits/Task.Run; принятый queued editor request явно активирует захваченный scope в своём consumer.

В B-owned Catalog/viewport/editor session/stand renderer/artifact preparation короткие таймеры заменены этим scope. Frozen cursor API не менялся. SQL-тексты/параметры/connection strings/DDL/права не менялись.

## Exact changes for A

`sql120-a-direct-budgets.patch` содержит60 физических файлов с точными однострочными hunks относительно этой B-базы: Application DB-backed services и Core save consumers. Проверка без применения: `git apply --check --unidiff-zero docs/handoffs/agent-b-thumbnail-completion-52/sql120-a-direct-budgets.patch` — PASS. Б НЕ применял patch в исходники этих файлов и НЕ собирал гипотетическое объединённое дерево. Перед переносом А сверяет свои локальные изменения и применяет только нужные hunks с собственной проверкой.

Критичные editor gates: `DocumentEditingAccessService.ReadCoreAsync` (автоматический10s timer), `DocumentEditingSessionFactory.OpenAsync` (подготовка/SQL внутри2min), `DocumentPropertyService.Run` (30s). Замена `new CancellationTokenSource(duration)` на `new DocView.Application.DatabaseAwareDeadline(duration)` сохраняет `Token`/`IsCancellationRequested`/`Dispose` и прежний non-SQL бюджет. Все отдельные linked user/owner tokens оставить.

`sql-budget-inventory.csv` — полный source inventory объявлений CTS/CancelAfter/CommandTimeout без чтения protected host. Это консервативные кандидаты, а не список автоматически разрешённых правок. `A_HANDOFF_REQUIRED`/`REVIEW_REQUIRED` не являются PASS. Связанные CTS без собственного таймера — cancellation linkage, не старый SQL execution deadline. Многие `REVIEW_REQUIRED` относятся к queue/cleanup/device/file budgets и требуют классификации, а не массовой замены.

Для linked deadline с CancelAfter в A-owned DB route применять фазовый вариант:

```csharp
using var databaseBudget = new DatabaseAwareDeadline(existingDuration);
using var deadline = CancellationTokenSource.CreateLinkedTokenSource(caller, ownerLifetime, databaseBudget.Token);
// прежний deadline.CancelAfter(existingDuration) убрать; cancel от caller/close оставить.
```

Для private helper, возвращающего `CancellationTokenSource`, необходимо сохранить владение новым budget scope до завершения операции и dispose обоих объектов; механическая замена return type не предлагается. Проверить Core Preferences/SearchEmployeeInput, Notifications reconciliation, Fax workspace/marker, ElectronicForms navigation/metadata и mixed output/save consumers по CSV. Browser/codec/worker/IPC/LDAP/EWS/SMB deadlines не менять лишь потому, что их число20/30 совпало с SQL.

## Evidence / scope

Реальный DS_doc только чтение: один `WAITFOR35; SELECT1` прошёл с фактически применённым120 и внешним non-SQL30; ранняя отмена отдельного5s read подтверждена примерно через0.5s. Ни write/transaction acceptance на реальном сервере, ни выполнение всех чужих маршрутов этим не заявляются. SQL command shape/ADO/Dapper defaults, bounded readers/scalar/nonquery/transaction и cleanup рассмотрены отдельно; целевые регрессии в B52 report.

Остаток: применение/проверка A-owned automatic budgets — **INTEGRATION_PENDING_A_SQL_BUDGETS**. Central120 сам по себе не превращает оставшийся plain CTS10/20/30 в фазовый таймер. До переноса нельзя заявлять project-wide end-to-end120 для всех операций. Полный новый source pin — в B52 integration-request/report; moving refs не переносить.
