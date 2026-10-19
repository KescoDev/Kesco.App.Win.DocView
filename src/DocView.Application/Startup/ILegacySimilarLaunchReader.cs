using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Original CheckSimilar launch read, independent of document saving or a fabricated editor authority.</summary>
public interface ILegacySimilarLaunchReader
{
    /// <summary>Original bounded RPC and visible rows only; reply never grants save/merge rights.</summary>
    Task<ImmutableArray<SimilarDocument>> ReadAsync(CheckSimilarLaunch request,SimilarDocumentMode mode,bool russian,CancellationToken token);
}
