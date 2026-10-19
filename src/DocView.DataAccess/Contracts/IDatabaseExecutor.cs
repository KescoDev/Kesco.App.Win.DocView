using System.Data;

namespace DocView.DataAccess;

/// <summary>Единственная граница выполнения БД, доступная поставщикам хранения; соединение и объект чтения не раскрывает.</summary>
public interface IDatabaseExecutor
{
    /// <summary>Выполняет параметризованный ограниченный запрос и возвращает принадлежащие вызывающей стороне строки после освобождения ресурсов БД.</summary>
    /// <remarks>
    /// The provider owns SQL and mapping types, and must bound collection queries in SQL.
    /// operationName is a stable diagnostic name, never SQL or user content. Calls may overlap;
    /// the executor owns a separate pooled connection per operation. No implicit retries or writes.
    /// </remarks>
    Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text);
}
