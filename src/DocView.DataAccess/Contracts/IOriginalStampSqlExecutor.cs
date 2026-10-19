using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Original catalog command with a privately owned bounded Image parameter, never diagnostic content.</summary>
public sealed record OriginalStampSqlCommand(string Sql, ImmutableArray<DatabaseProcedureParameter> Parameters,
    ImmutableArray<byte> Stamp = default)
{
    public override string ToString() => nameof(OriginalStampSqlCommand);
}
public interface IOriginalStampSqlExecutor
{
    Task<object?> ExecuteStampScalarAsync(OriginalStampSqlCommand command, CancellationToken token);
    Task<int> ExecuteStampNonQueryAsync(OriginalStampSqlCommand command, CancellationToken token);
    Task ExecuteStampTransactionAsync(ImmutableArray<OriginalStampSqlCommand> commands, CancellationToken token);
}
