using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Original HideForm.CheckSimilar/DocumentDALC.GetSimilarDocs wire contract, Documents role.</summary>
/// <remarks>Uses the existing read-only RPC/result mapper unchanged; no save/root mutation adapter is borrowed.</remarks>
public sealed class SqlLegacySimilarLaunchReader(IBoundedProcedureQueryExecutor documents) : ILegacySimilarLaunchReader
{
    /// <inheritdoc />
    public Task<ImmutableArray<SimilarDocument>> ReadAsync(CheckSimilarLaunch request,SimilarDocumentMode mode,bool russian,CancellationToken token)
    {
        request.Validate();
        return OriginalSimilarProcedure.ReadAsync(documents,"Launch.CheckSimilar",request.TypeId,request.Number,request.Date,
            OriginalSimilarProcedure.PersonList(request.PersonIds.IsDefault?[]:request.PersonIds),request.DocumentId,mode,russian,token);
    }
}
