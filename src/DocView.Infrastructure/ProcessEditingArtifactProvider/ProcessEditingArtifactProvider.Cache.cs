using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Проверка физической защиты рабочей копии для повторного использования кэша черновика; полномочия БД остаются в Application.</summary>
public sealed partial class ProcessEditingArtifactProvider
{
    /// <inheritdoc />
    /// <remarks>Windows read-share guard prevents write/delete while the private lease is alive. The guard
    /// was acquired after preparation hash/native checks and remains continuously owned, not reopened by
    /// filename. Reader admission protects against concurrent close; no disk/native decoding, timer or
    /// synchronous UI IO occurs here. Other platforms return unknown until their seal strategy is validated.
    /// Caller owns the lease and finite cancellation deadline; shutdown drains this reader like a renderer.</remarks>
    public async Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) return false;
        ArtifactLease artifact;
        lock (resourcesSync)
        {
            if (Volatile.Read(ref closing) != 0 || source is not ArtifactLease candidate ||
                !leases.TryGetValue(source.Id, out artifact!) || !ReferenceEquals(candidate, artifact) || !targets.ContainsKey(source.Id)) return false;
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, artifact.ReaderLifetime);
        bool reading = false;
        try
        {
            await artifact.EnterReaderAsync(linked.Token).ConfigureAwait(false); reading = true;
            linked.Token.ThrowIfCancellationRequested();
            return Volatile.Read(ref closing) == 0 && artifact.HasReadGuard;
        }
        catch (ObjectDisposedException) { return false; }
        finally { if (reading) artifact.ExitReader(); }
    }
}
