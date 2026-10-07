using System.Runtime.ExceptionServices;

namespace DocView.Presentation.Core;

/// <summary>Observes one owned window's actual-close/drain outcome and restores its caller even on failure.</summary>
/// <remarks>All ports run on the presentation context. The completion port includes actual Closed and drain.
/// Normal user close and owner close join one observation; no second resource disposal or write is started.
/// Release receives the sticky reconciliation requirement before a read-only refresh, and update runs on every outcome.</remarks>
public sealed class OwnedWindowLifetime(Func<Task> completion, Func<Task> close,
    Func<bool> requiresRefresh, Action<bool> release, Func<Task> refresh, Action update)
{
    private Task? observation, closeTask;
    private Exception? closeFailure;

    /// <summary>One retained outcome, including release, reconciliation and caller-state restoration.</summary>
    public Task Completion => observation ??= ObserveAsync();

    /// <summary>Sticky refresh intent survives a failing cleanup or reconciliation read.</summary>
    public bool RequiresRefresh { get; private set; }

    /// <summary>Requests the owned close once and returns the same observation used for normal user close.</summary>
    public Task CloseAsync()
    {
        var observed = Completion;
        closeTask ??= CloseCoreAsync();
        return observed;
    }

    private async Task CloseCoreAsync()
    {
        try { await close(); }
        catch (Exception error) { closeFailure = error; }
    }

    private async Task ObserveAsync()
    {
        var failures = new List<Exception>();
        void Record(Exception error)
        {
            // Both completion and close may expose the same shutdown fault; observe it as one outcome.
            if (!failures.Any(previous => ReferenceEquals(previous, error))) failures.Add(error);
        }
        try { await completion(); } catch (Exception error) { Record(error); }
        await (closeTask ??= CloseCoreAsync());
        if (closeFailure is { } failure) Record(failure);
        try { RequiresRefresh |= requiresRefresh(); } catch (Exception error) { Record(error); }
        try { release(RequiresRefresh); } catch (Exception error) { Record(error); }
        try { if (RequiresRefresh) await refresh(); }
        catch (Exception error) { Record(error); }
        finally { try { update(); } catch (Exception error) { Record(error); } }
        if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1) throw new AggregateException(failures);
    }
}
