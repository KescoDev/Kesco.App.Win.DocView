namespace DocView.Application;

/// <summary>Uncached exact send-rights observation, independent of employee rights lists and editing access.</summary>
/// <remarks>Future release composition calls through DocumentReleaseAdmission for a finite read deadline.
/// Implementations own async dependency work; null explicitly means the original unsaved function route.
/// A positive ID is required for archive reads. No source availability, cache or release capability is returned.</remarks>
public interface IDocumentReleaseRightsReader
{
    /// <summary>Reads one current independent mask; caller cancellation propagates, failed reads carry no fallback.</summary>
    Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? documentId, CancellationToken token);
}

/// <summary>Existing provider normalization of a captured download reason, separate from validation and audit dispatch.</summary>
/// <remarks>Used by DocumentReleaseAdmission before the single archive audit. Implementations preserve raw input
/// separately, own cancellable async reads and never substitute raw text for a failed SQL projection.</remarks>
public interface IDocumentReleaseReasonProjector
{
    /// <summary>Projects trimmed valid input through the existing SQL functions; no audit side effect occurs.</summary>
    Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string rawReason, CancellationToken token);
}

/// <summary>Single original-pattern archive download audit, without local output, mark, transaction or compensation.</summary>
/// <remarks>Called only after reason projection. Implementations validate before dispatch, observe started work,
/// distinguish known pre-dispatch refusal from possible effect, preserve confirmed identity after late cancellation
/// and never retry/read back/delete. Native connections/results belong to the existing DataAccess executor.</remarks>
public interface IArchiveDownloadAuditWriter
{
    /// <summary>Returns audit admission only; Unknown forbids automatic replay and grants no output authority.</summary>
    Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token);
}
