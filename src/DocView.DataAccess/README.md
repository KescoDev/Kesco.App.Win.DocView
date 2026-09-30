# DocView.DataAccess

Техническая сборка исполнения БД. Единственная точка SqlConnection, ADO.NET,
Dapper, command timeout, отмены и обработки ошибок SqlClient. Используется
Persistence.SqlServer через IDatabaseExecutor; не зависит от Domain,
Application или WPF. SQL бизнес-операций остаётся в persistence-провайдере.

SqlDatabaseExecutor на вызов владеет pooled connection и буферизованным
ограниченным результатом; вызывающий код не получает соединения/reader.
SqlStandConfiguration читает environment и по умолчанию выбирает Windows login.
Raw SQL, параметры, пароль и connection string не журналируются. API записи,
транзакций и PostgreSQL ещё нет.

Решение и оценка Clayzor: [ADR](../../docs/adr/0002-data-access.md).
Проверки: PersistenceTests и opt-in SqlStandTests в DocView.Tests.
