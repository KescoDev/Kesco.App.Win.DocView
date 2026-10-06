namespace DocView.Application;

/// <summary>Safe provider/owner failure classification for release observations and audit admission.</summary>
/// <remarks>No input, SQL, driver message or permission capability is carried by this classification.</remarks>
public enum DocumentReleaseIssue
{
    /// <summary>The primitive completed successfully.</summary>
    None,
    /// <summary>Captured input is malformed or exceeds an existing field bound.</summary>
    InvalidInput,
    /// <summary>A scalar response has the wrong cardinality, type or value.</summary>
    ProtocolFailure,
    /// <summary>The finite observation or dependency deadline expired.</summary>
    TimedOut,
    /// <summary>The required dependency is unavailable.</summary>
    Unavailable,
    /// <summary>The authenticated principal cannot perform the dependency operation.</summary>
    AccessDenied,
    /// <summary>A dependency failed without a more specific safe classification.</summary>
    ExecutionFailure,
    /// <summary>Cancellation was observed; the audit status separately describes effect certainty.</summary>
    Cancelled
}

/// <summary>One uncached independent send-rights mask returned by the original archive/unsaved function.</summary>
/// <remarks>Used by future release composition. An observation does not authorize a later output or another source.</remarks>
public sealed class DocumentReleaseRightsObservation
{
    private DocumentReleaseRightsObservation(int mask) => RawMask = mask;
    /// <summary>Original validated Email=1, Download=2, Print=4 mask, including the denied mask zero.</summary>
    public int RawMask { get; }
    /// <summary>Only the Email bit permits email; Download or Print does not substitute.</summary>
    public bool CanEmail => (RawMask & 1) != 0;
    /// <summary>Only the independent Download bit permits download.</summary>
    public bool CanDownload => (RawMask & 2) != 0;
    /// <summary>Only the Print bit permits printing.</summary>
    public bool CanPrint => (RawMask & 4) != 0;
    /// <summary>Creates a provider observation without accepting unknown bits or a fabricated default permission.</summary>
    public static DocumentReleaseRightsObservation FromMask(int mask) => mask is >= 0 and <= 7
        ? new(mask) : throw new ArgumentOutOfRangeException(nameof(mask), "Invalid send-rights mask.");
    /// <summary>Suppresses incidental serialization of source-related observations.</summary>
    public override string ToString() => nameof(DocumentReleaseRightsObservation);
}

/// <summary>Original captured reason and separately validated SQL projection used by an archive audit.</summary>
/// <remarks>Created by the trusted reason projector. Values are private user content and must never enter logging.
/// This object establishes validated shape, not SQL execution proof or permission.</remarks>
public sealed class DocumentReleaseProjectedReason
{
    private DocumentReleaseProjectedReason(string rawValue, string auditValue)
    { RawValue = rawValue; AuditValue = auditValue; }
    /// <summary>Unmodified captured input, retained separately from the trimmed SQL parameter.</summary>
    public string RawValue { get; }
    /// <summary>Actual SQL projection; its whitespace is not silently rewritten after the read.</summary>
    public string AuditValue { get; }
    /// <summary>Creates a validated projection without trimming or truncating either stored value.</summary>
    public static DocumentReleaseProjectedReason FromProjection(string rawValue, string auditValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue) || rawValue.Trim().Length < 2 ||
            string.IsNullOrWhiteSpace(auditValue) || auditValue.Length > DocumentReleaseAuditRequest.MaximumReasonLength)
            throw new ArgumentException("Invalid release reason projection.");
        return new(rawValue, auditValue);
    }
    /// <summary>Prevents raw/projected reason from entering incidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentReleaseProjectedReason);
}

/// <summary>Mutually exclusive primitive observation/projection or safely classified failure.</summary>
/// <remarks>Failed reads carry no fallback row. Caller cancellation is normally propagated by the observation owner.</remarks>
public sealed class DocumentReleaseReadResult<T> where T : class
{
    private DocumentReleaseReadResult(T? value, DocumentReleaseIssue issue) { Value = value; Issue = issue; }
    /// <summary>Actual completed value only; failures never expose partial observations.</summary>
    public T? Value { get; }
    /// <summary>Safe classification; None accompanies a non-null completed value only.</summary>
    public DocumentReleaseIssue Issue { get; }
    /// <summary>Whether the primitive supplied a completed value, without implying release authorization.</summary>
    public bool Succeeded => Value is not null;
    /// <summary>Creates a completed provider value; null cannot constitute successful observation.</summary>
    public static DocumentReleaseReadResult<T> Completed(T value)
    { ArgumentNullException.ThrowIfNull(value); return new(value, DocumentReleaseIssue.None); }
    /// <summary>Creates a failure without a value or sensitive diagnostic payload.</summary>
    public static DocumentReleaseReadResult<T> Failed(DocumentReleaseIssue issue)
    {
        if (!Enum.IsDefined(issue) || issue == DocumentReleaseIssue.None)
            throw new ArgumentException("Invalid release failure classification.", nameof(issue));
        return new(null, issue);
    }
    /// <summary>Suppresses potentially sensitive value serialization.</summary>
    public override string ToString() => nameof(DocumentReleaseReadResult<T>);
}

/// <summary>Exact immutable single archive audit input, distinct from raw reason or file-output requests.</summary>
/// <remarks>The trusted composition supplies the captured destination directory, not a logical filename.
/// Validation performs no path I/O or permission check; employee/time remain server-owned.</remarks>
public sealed record DocumentReleaseAuditRequest(int DocumentId, int ImageId, string MachineName,
    string DestinationDirectory, DocumentReleaseProjectedReason Reason)
{
    /// <summary>Original machine field bound; SQL retains the legacy Unicode parameter/server varchar conversion.</summary>
    public const int MaximumMachineLength = 50;
    /// <summary>Original audit directory field bound; this is not a Windows filename limit.</summary>
    public const int MaximumDirectoryLength = 500;
    /// <summary>Original projected reason nvarchar field bound, measured in UTF16 code units.</summary>
    public const int MaximumReasonLength = 300;
    /// <summary>Checks dispatch prerequisites without mutating captured strings or consulting a source/transport.</summary>
    public bool IsValid => DocumentId > 0 && ImageId > 0 &&
        !string.IsNullOrWhiteSpace(MachineName) && MachineName.Length <= MaximumMachineLength &&
        !string.IsNullOrWhiteSpace(DestinationDirectory) && DestinationDirectory.Length <= MaximumDirectoryLength &&
        Reason is not null && !string.IsNullOrWhiteSpace(Reason.AuditValue) && Reason.AuditValue.Length <= MaximumReasonLength;
    /// <summary>Prevents IDs, machine, path and user reason from entering incidental logs.</summary>
    public override string ToString() => nameof(DocumentReleaseAuditRequest);
}

/// <summary>Certainty of one archive audit attempt; an admitted audit is never a file-publication receipt.</summary>
public enum DocumentReleaseAuditStatus
{
    /// <summary>The single write returned one validated positive identity.</summary>
    Admitted,
    /// <summary>Validation or a dependency failure establishes no dispatch/effect.</summary>
    Failed,
    /// <summary>The command may have committed; automatic replay or compensation is prohibited.</summary>
    Unknown
}

/// <summary>Exact positive audit admission or a failure with separately retained effect uncertainty.</summary>
/// <remarks>Used by future archive mark preparation, which must additionally prove exact marked bytes/source.
/// Unknown has no invented identity and must not be retried automatically. No cleanup API is provided.</remarks>
public sealed class DocumentReleaseAuditResult
{
    private DocumentReleaseAuditResult(DocumentReleaseAuditStatus status, int? identity, DocumentReleaseIssue issue)
    { Status = status; AdmissionId = identity; Issue = issue; }
    /// <summary>Effect certainty, independent of timeout/cancellation classification.</summary>
    public DocumentReleaseAuditStatus Status { get; }
    /// <summary>Actual positive identity only after confirmed admission.</summary>
    public int? AdmissionId { get; }
    /// <summary>Safe diagnostic, None only for a confirmed admitted write.</summary>
    public DocumentReleaseIssue Issue { get; }
    /// <summary>Creates the receipt for a checked actual positive identity returned by the trusted writer.</summary>
    public static DocumentReleaseAuditResult Admitted(int identity) => identity > 0
        ? new(DocumentReleaseAuditStatus.Admitted, identity, DocumentReleaseIssue.None)
        : throw new ArgumentOutOfRangeException(nameof(identity), "Invalid audit identity.");
    /// <summary>Records a known failure without an identity or implied output.</summary>
    public static DocumentReleaseAuditResult Failed(DocumentReleaseIssue issue) => Failure(DocumentReleaseAuditStatus.Failed, issue);
    /// <summary>Records a possible committed effect without inferring rollback or inventing its identity.</summary>
    public static DocumentReleaseAuditResult Unknown(DocumentReleaseIssue issue) => Failure(DocumentReleaseAuditStatus.Unknown, issue);
    private static DocumentReleaseAuditResult Failure(DocumentReleaseAuditStatus status, DocumentReleaseIssue issue)
    {
        if (!Enum.IsDefined(issue) || issue == DocumentReleaseIssue.None)
            throw new ArgumentException("Invalid audit failure classification.", nameof(issue));
        return new(status, null, issue);
    }
    /// <summary>Suppresses incidental audit identity serialization.</summary>
    public override string ToString() => nameof(DocumentReleaseAuditResult);
}
