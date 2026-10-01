# DocView.DataAccess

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

При сборке этого проекта Directory.Build.targets запускает быстрый schema self-test.
Служебный проект SchemaGuard не входит в зависимости приложения во время исполнения.

Решение и оценка Clayzor: [ADR](../../docs/adr/0002-data-access.md).
Проверки: PersistenceTests, opt-in SqlStandTests и FolderSqlStandTests в DocView.Tests.

INonTransactionalDatabaseExecutor is the explicit autocommit boundary for message
dispatch after its separate queue commit. It preserves confirmed results after late
cancellation and conservatively marks failed execution as possibly committed.
It is not a general replacement for WriteAsync transactions or QueryAsync reads.
MessageSendSqlStandTests verifies prepare rollback and partial autocommit effects.
See [ADR](../../docs/adr/message-dispatch-boundary.md).
