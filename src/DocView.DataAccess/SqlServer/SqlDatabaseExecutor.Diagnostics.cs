using System.Data;
using DocView.Application;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor
{
    // Borrow the application's one admission owner. Publication must never replace
    // a confirmed response, uncertainty/observations or the original failed operation.
    private bool PublishFailure(Exception error, string operation, CommandType commandType, bool connected, bool timeout = false)
    {
        try
        {
            if (diagnostics is null)
            {
                logger.LogError(error, "SQL operation failed during {Operation}; phase {Phase}", operation, connected ? "Execution" : "Connection");
                return false;
            }
            var sql = error as SqlException;
            diagnostics.Publish(new(databaseKey,
                timeout || sql?.Number == -2 ? SqlDiagnosticKind.Timeout : connected ? SqlDiagnosticKind.Execution : SqlDiagnosticKind.Connection,
                operation, commandType.ToString(), sql?.Number ?? 0, sql?.State ?? 0, sql?.Class ?? 0,
                error.GetType().Name, error.HResult, error.Message));
            return true;
        }
        catch { return false; /* A failed diagnostic sink never changes SQL semantics. */ }
    }
}
