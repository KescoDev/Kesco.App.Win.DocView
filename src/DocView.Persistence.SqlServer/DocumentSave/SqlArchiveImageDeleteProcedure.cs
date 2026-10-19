using System.Collections.Immutable;
using System.Data;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходное описание передачи удаления изображения без выполнения, разрешения и утверждения об устойчивом подтверждении.</summary>
/// <remarks>DocImageDALC.Delete550 at legacy cda8bc4 calls this unqualified procedure with one Int input.
/// Source owns deleted-table insertion, physical-row removal, transaction, main and audit. No new client
/// column write, return/output parameter, outer transaction, file deletion or compensation is introduced.</remarks>
internal static class SqlArchiveImageDeleteProcedure
{
    /// <summary>Сохраняет исходное определение схемы SQL; вызывающая сторона не задаёт имя процедуры.</summary>
    internal const string Name = "sp_Delete_ИзображениеДокумента";
    /// <summary>Строит точный ввод действующей прежней оболочки; не вызывает SQL и ничего не удаляет.</summary>
    internal static ImmutableArray<DatabaseProcedureParameter> Build(int imageId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        return [new("@КодИзображенияДокумента", SqlDbType.Int, imageId)];
    }
}
