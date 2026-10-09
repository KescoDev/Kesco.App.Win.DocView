using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>One immediate, non-reparse child directory; never an arbitrary absolute navigation target.</summary>
public sealed record IncomingDirectory(string Name);
/// <summary>Bounded directory page with a source-bound name cursor.</summary>
public sealed record IncomingDirectoryPage(ImmutableArray<IncomingDirectory> Items, string? Continuation);
