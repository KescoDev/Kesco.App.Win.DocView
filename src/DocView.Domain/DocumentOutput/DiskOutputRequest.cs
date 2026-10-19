namespace DocView.Domain;

/// <summary>Opaque destination registration held by the platform owner; never a directory or permission grant.</summary>
public readonly record struct DiskOutputDestination(Guid RegistrationId);

/// <summary>Source-backed archive Download intent; single-editor overwrite dialogs are a different scenario.</summary>
public enum DiskOutputCollisionIntent
{
    /// <summary>Use the logical name, or the first available base_copy_N.extension, starting at one.</summary>
    CopyName,
    /// <summary>Explicitly replace the file at the requested destination name using an atomic local commit.</summary>
    Replace,
    /// <summary>Keep an existing destination file and continue with later items.</summary>
    Skip,
    /// <summary>Stop this batch on the first occupied destination without changing that target.</summary>
    Cancel
}

/// <summary>Immutable disk submission using the existing validated plan and a registered destination.</summary>
/// <remarks>One operation ID identifies one attempt, including partial outcomes. The caller must not blindly
/// resubmit an unknown attempt. No audit, rendering, path lookup or release authorization occurs here.</remarks>
public sealed class DiskOutputRequest
{
    /// <summary>Rejects other transports and missing identities before any adapter is called.</summary>
    /// <param name="operationId">Caller-owned attempt identity; not a DB identity or filename.</param>
    /// <param name="plan">Existing B14.01 Download plan, preserving the exact captured attachment order.</param>
    /// <param name="destination">Live registration whose path and lifetime belong to the platform owner.</param>
    /// <param name="collisionIntent">Explicit destination policy; CopyName remains the default. Replace requires trusted source-folder exclusion.</param>
    public DiskOutputRequest(Guid operationId, OutputPlan plan, DiskOutputDestination destination,
        DiskOutputCollisionIntent collisionIntent = DiskOutputCollisionIntent.CopyName)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (operationId == Guid.Empty || destination.RegistrationId == Guid.Empty ||
            plan.Transport != OutputTransport.Download || plan.Items.IsDefaultOrEmpty ||
            !Enum.IsDefined(collisionIntent))
            throw new ArgumentException("Invalid disk output request.");
        OperationId = operationId;
        Plan = plan;
        Destination = destination;
        CollisionIntent = collisionIntent;
    }

    /// <summary>Identity of this attempt, shared with preparation and publication receipts.</summary>
    public Guid OperationId { get; }
    /// <summary>Exact immutable metadata to which completed artifacts must be bound.</summary>
    public OutputPlan Plan { get; }
    /// <summary>Opaque destination; Domain performs no OS path validation or filesystem observation.</summary>
    public DiskOutputDestination Destination { get; }
    /// <summary>Publisher-owned collision resolution, including live directory races.</summary>
    public DiskOutputCollisionIntent CollisionIntent { get; }
}

/// <summary>Pure last-observation review; preserves B14.01 source identity and independent Download rights.</summary>
public static class DiskOutputReleaseReview
{
    /// <summary>Checks one exact current row without substituting newer editor metadata into the plan.</summary>
    /// <remarks>Called by Application's release guard immediately before the publisher's final effect.
    /// This observation is not a lock against subsequent external source/rights changes.</remarks>
    public static DiskOutputIssue Check(OutputPlanItem item, OutputItemFacts? current)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (current is null || current.ItemId != item.ReviewedFacts.ItemId)
            return DiskOutputIssue.FactsUnavailable;
        var captured = item.ReviewedFacts;
        if (!current.Available || current.Source != captured.Source ||
            current.ContentVersion != captured.ContentVersion || current.EditingRevision != captured.EditingRevision)
            return DiskOutputIssue.SourceChanged;
        if (!current.Rights.Download)
            return DiskOutputIssue.RightsDenied;
        return current.SupportedTransports.Download ? DiskOutputIssue.None : DiskOutputIssue.UnsupportedCapability;
    }
}
