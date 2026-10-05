# DocView.DataAccess

IBoundedProcedureQueryExecutor retains the exact original read-only RPC/scalar
wire contract when server paging would require replacing a procedure. Sequential
async consumption bounds materialization to at most4096 rows and rejects overflow
or late faults without partial results. It permits no mutation/file workflows,
outer/ambient transaction, retry or escaping connection/reader. B13 functional
acceptance remains pending; [source assignment](../../docs/features/document-creation-similar-assignment.md).

Техническая сборка исполнения БД. Единственная точка SqlConnection, ADO.NET,
Dapper, command timeout, отмены и обработки ошибок SqlClient. Используется
Persistence.SqlServer через IDatabaseExecutor; не зависит от Domain,
Application или WPF. SQL бизнес-операций остаётся в persistence-провайдере.

SqlDatabaseExecutor на вызов владеет pooled connection и буферизованным
ограниченным результатом; вызывающий код не получает соединения/reader.
SqlStandConfiguration читает environment и по умолчанию выбирает Windows login.
Raw SQL, параметры, пароль и connection string не журналируются.
ITransactionalDatabaseExecutor.WriteAsync выполняет один пакет в отдельной
ReadCommitted-транзакции, материализует результат до commit, откатывает незавершённую
транзакцию при освобождении. Запись не повторяется автоматически; потеря ответа
во время commit требует перечитать состояние. PostgreSQL-провайдера пока нет.

Schema/column checks не запускаются при сборке, restore или publish по текущему
указанию пользователя. Служебный проект SchemaGuard не входит в runtime dependencies.

Решение и оценка Clayzor: [ADR](../../docs/adr/0002-data-access.md).
Проверки: PersistenceTests, opt-in SqlStandTests и FolderSqlStandTests в DocView.Tests.

INonTransactionalDatabaseExecutor is the explicit autocommit boundary for message
dispatch after its separate queue commit and original settings/rule/saved-query commands.
Ambient transactions are rejected before constructing a connection, matching the
original independent operation ownership. It preserves confirmed results after late
cancellation and conservatively marks failed execution as possibly committed.
It is not a general replacement for WriteAsync transactions or QueryAsync reads.
MessageSendSqlStandTests verifies prepare rollback and partial autocommit effects.
See [ADR](../../docs/adr/message-dispatch-boundary.md).

INonQueryDatabaseExecutor adds original ADO.NET stored-procedure execution for B13:
one ExecuteNonQueryAsync, exact SqlDbType/directions/omissions, no outer/ambient
transaction, no SQL wrapper or retry. A finite deadline covers open and execution.
Output/InputOutput/ReturnValue values remain observable before command disposal on
failure/cancellation, without coercion or a claim that unchanged IDs are new receipts.
Exceptions expose only safe failure metadata and private observations to Persistence;
these values must never be logged. SQL/native save is not enabled by this technical API.
[Source-based assignment](../../docs/features/document-save-dataaccess-assignment.md).

IOriginalCatalogQueryExecutor is restricted to sp_TreeSubNodes/sp_DocsList and
shares bounded asynchronous reader ownership with read-only RPCs. Their original
server fallback settings writes remain possible; overflow/cancellation/execution
failure never promises rollback or automatic retry. Source early RETURN without a
result is empty, not a failed mapping. This API must not execute image/save/grant
mutations. [Assignment](../../docs/features/catalog-read-pattern-restoration.md).
