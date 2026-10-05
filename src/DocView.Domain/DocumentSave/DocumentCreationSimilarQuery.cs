using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Creation-only original similarity input; no persisted document/read origin is fabricated.</summary>
/// <remarks>Original RPC exclusion parameter0 belongs to the provider and is not an existing document identity.
/// Raw draft remains separate; Number is the reviewed normalized candidate, not an SQL pattern or display label.</remarks>
public sealed record DocumentCreationSimilarQuery(int ActorId, int TypeId, string Number, DateOnly? Date,
    ImmutableArray<int> PersonIds, SimilarDocumentMode Mode)
{
    /// <summary>Validates finite captured input before the original provider boundary; does not grant save permission.</summary>
    public void Validate()
    {
        if (ActorId <= 0 || TypeId <= 0 || Number is null || Number.Length > 50 || Date is { Year: < 1753 } ||
            PersonIds.IsDefaultOrEmpty || PersonIds.Length > 1024 || PersonIds.Any(p => p <= 0) ||
            PersonIds.Distinct().Count() != PersonIds.Length || !Enum.IsDefined(Mode))
            throw new ArgumentException("Invalid creation similarity query.");
    }
}
