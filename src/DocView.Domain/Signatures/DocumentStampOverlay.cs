namespace DocView.Domain;

/// <summary>Existing image stamp's persisted identity/geometry and optional encoded definition length, without pixels.</summary>
/// <remarks>Used by page overlay review, independent of permission to add new stamps. Signature geometry is
/// retained exactly for revision comparison; interpreting native page coordinates belongs to the display adapter.
/// Internal marks use client artwork, so null ImageBytes is normal for kind 101. No mutation authority is implied.</remarks>
public sealed record DocumentStampOverlay(DocumentPropertySignature Signature, long? ImageBytes);
