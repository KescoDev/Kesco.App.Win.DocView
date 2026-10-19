using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Closed classification of an already completed facts read; no provider exception or raw message is carried.</summary>
public enum OutputFactsReadStatus
{
    /// <summary>The owner completed the current observation; Domain still checks exact composition and freshness.</summary>
    Completed,
    /// <summary>The owner could not establish current facts; old snapshots must not authorize planning.</summary>
    Unavailable,
    /// <summary>The owner's finite I/O deadline expired; no retry or successful empty observation is implied.</summary>
    TimedOut
}

/// <summary>Immutable completed I/O outcome supplied by a future source owner, without a new reader/provider abstraction.</summary>
/// <remarks>Actual reads, their finite deadline, concurrency and artifact lifetime belong to the integrator.
/// User cancellation must propagate as cancellation, not be translated into Unavailable or TimedOut.
/// A failed read cannot carry partial current rows. This value has no output/audit/settings side effect.</remarks>
public sealed class OutputFactsReadResult
{
    private OutputFactsReadResult(OutputFactsReadStatus status, ImmutableArray<OutputItemFacts> facts)
    { Status = status; Facts = facts; }

    /// <summary>Distinguishes completed observations from dependency failure and finite deadline expiry.</summary>
    public OutputFactsReadStatus Status { get; }
    /// <summary>Exact current rows on completion; empty failed rows never constitute authorization.</summary>
    public ImmutableArray<OutputItemFacts> Facts { get; }

    /// <summary>Captures completed observations; malformed/default/empty composition is still reviewed by Domain.</summary>
    public static OutputFactsReadResult Completed(ImmutableArray<OutputItemFacts> facts) => new(OutputFactsReadStatus.Completed, facts);
    /// <summary>Represents a failed facts read without provider messages or fallback rights.</summary>
    public static OutputFactsReadResult Unavailable() => new(OutputFactsReadStatus.Unavailable, []);
    /// <summary>Represents a finite facts-read deadline without inventing automatic retries.</summary>
    public static OutputFactsReadResult TimedOut() => new(OutputFactsReadStatus.TimedOut, []);
}

/// <summary>Minimal synchronous Application review of an immutable capture and completed fresh observations.</summary>
/// <remarks>The future B14 owner invokes this after genuine facts I/O, and rechecks again before release.
/// Calls can overlap: all state is local/immutable and no resource, queue or external effect is owned here.
/// No Task.Run or asynchronous reader is fabricated for this bounded CPU-only projection. No input content
/// or refusal details are logged. Duplicate transport submission must be serialized by the release owner.</remarks>
public static class OutputPlanReview
{
    /// <summary>Preserves typed Domain input/rights/freshness refusals; unread current facts require review.</summary>
    /// <param name="selection">Exact immutable UI capture; never replaced with a newly read editor snapshot.</param>
    /// <param name="factsRead">Completed source-owner I/O outcome; failures cannot reuse captured authorization.</param>
    /// <param name="cancellationToken">Caller cancellation, checked before computation and before returning its result.</param>
    /// <returns>A detached plan/refusal; even Valid is not permission for an external effect.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested; no plan/output effect is published by this method.</exception>
    public static OutputPlanResult Review(OutputSelection selection, OutputFactsReadResult factsRead,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (factsRead is null)
            return OutputPlanResult.Refuse(OutputPlanStatus.InvalidSelection, OutputPlanIssue.InvalidShape);
        var result = OutputPlanBuilder.Build(selection,
            factsRead.Status == OutputFactsReadStatus.Completed ? factsRead.Facts : default);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
}
