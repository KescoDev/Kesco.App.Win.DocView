using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Original per-dialog settings load and optional post-save choice update, separate from document mutation.</summary>
/// <remarks>Provider preserves original settings effects/scoped columns and exposes no new schema. Missing settings
/// return null/false, never guessed defaults. A failed choice write must not revoke a confirmed document save.</remarks>
public interface IDocumentSavePreferencesStore
{
    /// <summary>Loads current preferences for the captured unique actor; preserves original GetSettings effects.</summary>
    Task<DocumentSavePreferences?> LoadAsync(int actorId, CancellationToken token);
    /// <summary>Writes only original save-choice fields; false means no unique updated settings receipt.</summary>
    Task<bool> SaveAsync(int actorId, DocumentSaveOptionChoices choices, CancellationToken token);
}

/// <summary>Bounded asynchronous settings use case for B13 save dialogs and optional completion follow-ups.</summary>
/// <remarks>One active call plus16 waiting, finite30s including queue, no Dispatcher/retry/background task.
/// The calling dialog/follow-up owns its task and captured choices. Timeout/cancel after a write may require
/// settings reload; never infer document rollback or repeat its file RPC. Logs contain only reviewed fixed metadata.</remarks>
public sealed class DocumentSavePreferencesService(IDocumentSavePreferencesStore store, ILogger<DocumentSavePreferencesService> logger)
{
    // Bounds current preference reads/writes and preserves their order inside this application session.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Loads preferences lazily when a save dialog opens; not part of ordinary catalog reload.</summary>
    public Task<DocumentSavePreferences?> LoadAsync(int actorId, CancellationToken token)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); return RunAsync(false, ct => store.LoadAsync(actorId, ct), token); }

    /// <summary>Persists captured options after confirmed required completion; callers retain the independent save receipt.</summary>
    public Task<bool> SaveAsync(int actorId, DocumentSaveOptionChoices choices, CancellationToken token)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); ArgumentNullException.ThrowIfNull(choices); choices.Validate(); return RunAsync(true, ct => store.SaveAsync(actorId, choices, ct), token); }

    /// <summary>Serializes finite, caller-owned settings calls and logs closed outcomes without preference values.</summary>
    private async Task<T> RunAsync<T>(bool write, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false; Guid operationId = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            T value = await action(linked.Token).ConfigureAwait(false);
            // A confirmed write receipt survives cancellation arriving after its provider response.
            if (!write) linked.Token.ThrowIfCancellationRequested();
            outcome = value is false || value is null ? "Unavailable" : "Completed"; return value;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { DocumentSaveDiagnosticEvents.PreferencesFailure(logger, operationId, error.GetType().Name); } catch { }
            DocumentSaveDiagnosticEvents.UnexpectedDependency(logger, operationId, "Preferences", error);
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { DocumentSaveDiagnosticEvents.PreferencesEnded(logger, operationId, write, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
