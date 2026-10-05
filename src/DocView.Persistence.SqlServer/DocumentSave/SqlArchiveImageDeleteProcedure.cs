using System.Collections.Immutable;
using System.Data;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Original image-delete wire descriptor, without execution, permission or durable proof claims.</summary>
/// <remarks>DocImageDALC.Delete550 at legacy cda8bc4 calls this unqualified procedure with one Int input.
/// Source owns deleted-table insertion, physical-row removal, transaction, main and audit. No new client
/// column write, return/output parameter, outer transaction, file deletion or compensation is introduced.</remarks>
internal static class SqlArchiveImageDeleteProcedure
{
    /// <summary>Keeps original SQL schema resolution; caller cannot supply a procedure name.</summary>
    internal const string Name = "sp_Delete_ИзображениеДокумента";
    /// <summary>Builds exactly the active legacy wrapper input; it neither calls SQL nor deletes anything.</summary>
    internal static ImmutableArray<DatabaseProcedureParameter> Build(int imageId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        return [new("@КодИзображенияДокумента", SqlDbType.Int, imageId)];
    }
}
