namespace DocView.Domain;

/// <summary>A stamp offered by the current image-specific permission rule, including temporarily unavailable choices.</summary>
/// <remarks>Caption and RequiredSignatures are private UI text, never operational diagnostics. CanPlace is
/// a captured server capability, not permission to commit later. ImageBytes is metadata only: a missing or
/// oversized appearance must be handled explicitly when selected; this record owns no decoded image.</remarks>
public sealed record DocumentStampDefinition(int Id, string Caption, bool CanPlace, string RequiredSignatures, long? ImageBytes);
