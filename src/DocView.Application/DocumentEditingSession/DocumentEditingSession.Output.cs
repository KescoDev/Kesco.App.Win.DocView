using System.Collections.Immutable;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Queue-owned native output preparation; physical file evidence never resets the private dirty checkpoint.</summary>
public sealed partial class DocumentEditingSession
{
    // Protects the bounded count through sole-consumer ownership; no view or provider mutates this list.
    private readonly List<IEditingArtifactLease> preparedArtifacts = [];
    private const int MaximumPreparedArtifacts = 8;
    private sealed record PreparedOutput(IEditingArtifactLease Lease, EditingPreparedOutput Descriptor);
    private PreparedOutput? preparedOutput;

    /// <summary>Prepares/reuses an exact revision after current access checks, then rechecks the baseline before accepting evidence.</summary>
    /// <remarks>Only the owned consumer calls this. The preparation adapter is the separate neutral port implemented
    /// by the composed source provider; unavailable implementations fail explicitly. Current B12 image signatures
    /// (including DB stamp/DSP) prohibit native rewriting, so this seam never pretends to render external stamp rows.
    /// Up to eight output leases, including failed cleanup, bound disk/resource ownership. All candidate leases are
    /// registered before validation and retained until confirmed disposal; aliases of borrowed sources are rejected
    /// without deleting those sources. Cancellation before publication grants no descriptor and leaves dirty intact.
    /// B13 will add its own staging transfer/unknown-outcome recovery, not infer commit from this preparation.</remarks>
    private async Task<EditingPreparedOutput?> PrepareOutputAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (access.Properties.Signatures.IsDefault || access.Properties.Signatures.Any(signature => signature.ImageId == access.Image.ImageId))
            throw new DocumentContentException("Подготовка изображения с подписью или штампом недоступна. Черновик сохранён.");
        if (preparedOutput is { } current && current.Descriptor.GraphRevision == graph.Revision) return current.Descriptor;
        if (provider is not IEditingArtifactOutputPreparer outputs)
            throw new DocumentContentException("Подготовка файла редактора не подключена. Черновик сохранён.");
        await InvalidatePreparedOutputAsync().ConfigureAwait(false);
        if (preparedArtifacts.Count >= MaximumPreparedArtifacts)
            throw new DocumentContentException("Не удалось освободить предыдущие рабочие файлы. Подготовка нового файла пока недоступна.");
        var snapshot = Capture().Graph;
        var included = snapshot.Pages.Where(page => page.IsIncluded).ToImmutableArray();
        if (included.IsEmpty) throw new DocumentContentException("Для подготовки файла нужна хотя бы одна страница.");
        IEditingArtifactLease? candidate = null; bool accepted = false, registered = false;
        try
        {
            candidate = await outputs.PrepareNativeOutputAsync(snapshot, artifacts.Values.ToImmutableArray(), token).ConfigureAwait(false);
            if (candidate is null || artifacts.Values.Any(source => ReferenceEquals(source, candidate)) ||
                preparedArtifacts.Any(output => ReferenceEquals(output, candidate)))
            { candidate = null; throw new InvalidDataException("Native preparation returned no new owned artifact."); }
            preparedArtifacts.Add(candidate); registered = true;
            ValidateArtifact(candidate);
            if (candidate.Bytes > 1024L * 1024 * 1024 || candidate.PreferredOutput != snapshot.Format || candidate.NativePages.Length != included.Length ||
                artifacts.ContainsKey(candidate.Id) || preparedArtifacts.Any(output => !ReferenceEquals(output, candidate) && output.Id == candidate.Id))
                throw new InvalidDataException("Native preparation does not match the captured output.");
            for (int index = 0; index < included.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var expected = included[index].Transform.OutputGeometry(included[index].Geometry, included[index].Crop);
                var actual = candidate.NativePages[index];
                if (actual.Space != expected.Space || actual.DpiX != expected.DpiX || actual.DpiY != expected.DpiY ||
                    Math.Abs(actual.Width - expected.Width) > Math.Max(0.001, expected.Width * 0.000001) ||
                    Math.Abs(actual.Height - expected.Height) > Math.Max(0.001, expected.Height * 0.000001))
                    throw new InvalidDataException("Prepared native page geometry differs from the captured output.");
            }
            token.ThrowIfCancellationRequested();
            var confirmed = await authorization.RecheckAsync(access, token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
            if (confirmed.Availability != DocumentEditingAvailability.Available)
            { availability = confirmed.Availability; return null; }
            // Sole-consumer publication is atomic with this cancellation check; no graph or dirty checkpoint changes.
            var descriptor = new EditingPreparedOutput(candidate.Id, snapshot.Revision, snapshot.Format, candidate.Bytes, included.Length);
            preparedOutput = new(candidate, descriptor); accepted = true; return descriptor;
        }
        finally
        {
            if (registered && !accepted && candidate is not null) await ReleasePreparedOutputAsync(candidate).ConfigureAwait(false);
        }
    }

    /// <summary>Invalidates descriptors first and then tries bounded cleanup; failures retain ownership for close/provider retry.</summary>
    private async Task InvalidatePreparedOutputAsync()
    {
        preparedOutput = null;
        foreach (var output in preparedArtifacts.ToArray()) await ReleasePreparedOutputAsync(output).ConfigureAwait(false);
    }

    /// <summary>Releases only a session-owned output; failure cannot hide an accepted graph mutation or lose cleanup identity.</summary>
    private async Task ReleasePreparedOutputAsync(IEditingArtifactLease output)
    {
        try { await output.DisposeAsync().ConfigureAwait(false); preparedArtifacts.Remove(output); }
        catch (Exception error)
        { try { logger.LogWarning("Editing prepared output cleanup deferred after {ExceptionType}", error.GetType().Name); } catch { } }
    }
}
