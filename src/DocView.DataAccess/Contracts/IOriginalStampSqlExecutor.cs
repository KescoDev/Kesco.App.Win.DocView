using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Исходная команда каталога с закрытым ограниченным параметром Image во владении команды; не содержимое диагностики.</summary>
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
