namespace DocView.Domain;

/// <summary>Штамп по текущему правилу разрешений данного изображения, включая временно недоступные варианты.</summary>
/// <remarks>Caption and RequiredSignatures are private UI text, never operational diagnostics. CanPlace is
/// a captured server capability, not permission to commit later. ImageBytes is metadata only: a missing or
/// oversized appearance must be handled explicitly when selected; this record owns no decoded image.</remarks>
public sealed record DocumentStampDefinition(int Id, string Caption, bool CanPlace, string RequiredSignatures, long? ImageBytes);
