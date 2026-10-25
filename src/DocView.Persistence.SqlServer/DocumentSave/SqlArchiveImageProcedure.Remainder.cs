using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

internal static partial class SqlArchiveImageProcedure
{
    /// <summary>Builds the original SavePart old-image full insert/update descriptors, never the reduced file-update matrix.</summary>
    /// <remarks>Source DocControl.SaveNew2125 calls DocImageInsert with positive original image/document,
    /// type zero, empty requisites, DateTime.Now and original main choice. The wrapper omits storage/printed
    /// parameters for zero and never sends scanDate. Caller captures the local date without truncating time
    /// and resolves an owned stage. No permission, execution, transaction, person update, audit assignment,
    /// atomic replacement or successful receipt is provided. Native admission, durable intent and physical confirmation are separate.</remarks>
    internal static ImmutableArray<DatabaseProcedureParameter> BuildRemainder(int documentId, int imageId,
        bool isMain, DateTime capturedLocalDate, DocumentSaveStage stage, string basename)
    {
        string format = ValidateOwnedStage(stage, basename);
        if (documentId <= 0 || imageId <= 0 || capturedLocalDate.Year < 1753 || capturedLocalDate.Kind == DateTimeKind.Utc)
            throw new ArgumentException("Invalid original remainder replacement capture.");
        return [
            new("@КодАрхиваИзображений", SqlDbType.Int, stage.ArchiveId),
            new("@FileName", SqlDbType.VarChar, basename),
            new("@КодДокумента", SqlDbType.Int, documentId, ParameterDirection.InputOutput),
            new("@КодИзображенияДокумента", SqlDbType.Int, imageId, ParameterDirection.InputOutput),
            new("@КодТипаДокумента", SqlDbType.Int, 0),
            new("@НазваниеДокумента", SqlDbType.NVarChar, ""),
            new("@ДатаДокумента", SqlDbType.DateTime, capturedLocalDate),
            new("@НомерДокумента", SqlDbType.NVarChar, ""),
            new("@Описание", SqlDbType.NVarChar, ""),
            new("@Защищен", SqlDbType.TinyInt, (byte)0),
            new("@ОсновноеИзображение", SqlDbType.Bit, isMain ? 1 : 0),
            new("@ТипИзображения", SqlDbType.Char, format),
            new("@Страниц", SqlDbType.Int, stage.Artifact.Pages)
        ];
    }
}
