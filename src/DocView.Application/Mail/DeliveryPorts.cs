using DocView.Domain;

namespace DocView.Application;

/// <summary>Private journal boundary, distinct from legacy mail/print business audit. Contains no draft/body/path.</summary>
/// <remarks>Atomic create and expected-state transitions must be durable before returning. The owner supplies
/// finite cancellable I/O. A dispatched record permanently forbids another send under the same identity.
/// Implementations must not add writes to legacy DB fields; local journal and business audit are separate.</remarks>
public interface IDeliveryAttemptStore
{
    /// <summary>Reads a known identity; missing is different from an unavailable journal.</summary>
    ValueTask<DeliveryAttempt?> ReadAsync(Guid id, CancellationToken token);
    /// <summary>Atomically reserves an identity; false means another owner already reserved it.</summary>
    ValueTask<bool> CreateAsync(DeliveryAttempt attempt, CancellationToken token);
    /// <summary>Durably transitions only the exact expected record; false is a conflict, never permission to send.</summary>
    ValueTask<bool> ReplaceAsync(DeliveryAttempt expected, DeliveryAttempt updated, CancellationToken token);
}

/// <summary>Journal record bound to a SHA256 immutable request fingerprint; remote receipt remains private.</summary>
public sealed record DeliveryAttempt(Guid IntentId, string Fingerprint, bool Dispatched, DeliveryReceipt? Receipt)
{
    /// <summary>Original producer verified terminal no-effect evidence; old journals default to false.
    /// CleanupFailed still requires querying the original owner; this flag never permits another dispatch.</summary>
    public bool VerifiedNotStarted { get; init; }
    /// <summary>Producer's private backend/actor scope; absent historical evidence cannot authorize terminal recovery.</summary>
    public string? TerminalAuthority { get; init; }
    /// <summary>Excludes private request fingerprints and external IDs from incidental diagnostics.</summary>
    public override string ToString() => nameof(DeliveryAttempt);
}

/// <summary>Trusted producer's original journal proof of terminal absence of business effects for the exact capture.</summary>
/// <remarks>Created only after authoritative correlation and terminal abort. A missing record, rejected query,
/// timeout, lost response or access refusal is not evidence. Contains no plaintext capture data.</remarks>
public sealed record DeliveryTerminalEvidence(Guid IntentId, string Fingerprint, string Authority)
{
    /// <inheritdoc />
    public override string ToString() => nameof(DeliveryTerminalEvidence);
}

/// <summary>Reconciliation observation separating an ordinary receipt from opt-in authoritative terminal proof.</summary>
public sealed record DeliveryReconciliation(DeliveryReceipt Receipt, DeliveryTerminalEvidence? TerminalEvidence = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(DeliveryReconciliation);
}

/// <summary>Completed consumer preparation, retaining its producer's exact source holds until release.</summary>
/// <remarks>Release is idempotent and retries failed independent close steps. Never delete an original source,
/// acknowledged output or published target. Native I/O and cleanup must honor finite tokens/deadlines.</remarks>
public interface IPreparedDelivery
{
    /// <summary>Partial acquisition refusal transferred solely so the coordinator retains and releases every handle.</summary>
    DeliveryIssue PreparationIssue => DeliveryIssue.None;
    /// <summary>Releases only transferred handles/holds after the awaited transport operation has ended.</summary>
    ValueTask ReleaseAsync(CancellationToken token);
}

/// <summary>Safe preparation/authorization refusal before transport dispatch.</summary>
public sealed class DeliveryRefusalException(DeliveryIssue issue) : Exception("Delivery preparation refused.")
{
    /// <summary>Typed reason; never a provider or document string.</summary>
    public DeliveryIssue Issue { get; } = issue == DeliveryIssue.None || !Enum.IsDefined(issue) ? DeliveryIssue.PreparationFailed : issue;
}
