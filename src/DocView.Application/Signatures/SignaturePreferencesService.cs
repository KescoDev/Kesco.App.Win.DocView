using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Source-backed MessageOnEndSign option; separate from document transactions, receipts and undo history.</summary>
public interface ISignaturePreferencesStore
{
    /// <summary>Reads the current operator's setting from the configured store.</summary>
    Task<bool> ReadMessageOnEndSignAsync(CancellationToken token);
    /// <summary>Persists an explicit final/annul chooser selection before producing a signature intent.</summary>
    Task WriteMessageOnEndSignAsync(bool value, CancellationToken token);
}

/// <summary>Observed B11 signer-chooser preference I/O, preserving the source independent setting-before-sign sequence.</summary>
/// <remarks>Called by portable choice state. Five-second dependency deadline and structured timing, no UI context.
/// Strict production reads retain confirmed source semantics; optional local-profile reads can use their legacy default.
/// Write failures stop the choice before any signature.
/// Cancellation of a later SQL signature never promises to roll back this already changed user preference.</remarks>
public sealed class SignaturePreferencesService(ISignaturePreferencesStore store, ILogger<SignaturePreferencesService> logger,
    bool requireConfirmedRead = false)
{
    /// <summary>Reads the chooser default, using false only for unavailable/malformed local configuration.</summary>
    public async Task<bool> ReadAsync(CancellationToken token)
    {
        try { return await Run("Signature.Preference.Read", store.ReadMessageOnEndSignAsync, token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) when (!requireConfirmedRead) { logger.LogWarning("Signature preference default retained: {ExceptionType}", error.GetType().Name); return false; }
    }
    /// <summary>Persists one explicit choice; no automatic retry or document/history side effect.</summary>
    public Task WriteAsync(bool value, CancellationToken token) => Run("Signature.Preference.Write", async ct =>
    { await store.WriteMessageOnEndSignAsync(value, ct).ConfigureAwait(false); return true; }, token);
    private async Task<T> Run<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(5));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object?> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = store.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        try { var result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested(); outcome = "Completed"; return result; }
        catch (OperationCanceledException) { outcome = token.IsCancellationRequested ? "Cancelled" : "TimedOut"; throw; }
        finally { logger.LogInformation("Signature preference operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
