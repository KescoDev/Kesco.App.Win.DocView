using System.Collections.Immutable;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Подготовка результата средствами формата под управлением очереди; подтверждение физического файла не сбрасывает контрольную точку правок черновика.</summary>
public sealed partial class DocumentEditingSession
{
    // Protects the bounded count through sole-consumer ownership; no view or provider mutates this list.
    private readonly List<IEditingArtifactLease> preparedArtifacts = [];
    private const int MaximumPreparedArtifacts = 8;
    private sealed record PreparedOutput(IEditingArtifactLease Lease, EditingPreparedOutput Descriptor);
    private PreparedOutput? preparedOutput;

    /// <summary>Подготавливает или повторно использует точную версию после проверки доступа, затем повторно проверяет исходное состояние перед принятием подтверждения.</summary>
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
        if (access is { } archived && (archived.Properties.Signatures.IsDefault ||
            archived.Properties.Signatures.Any(signature => signature.ImageId == archived.Image.ImageId)))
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
        var expectedPages = ImmutableArray.CreateBuilder<EditingPageGeometry>(included.Length);
        foreach (var page in included)
        {
            token.ThrowIfCancellationRequested(); expectedPages.Add(EditingOutputGeometryPolicy.For(page, snapshot.Format));
        }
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
                var expected = expectedPages[index];
                var actual = candidate.NativePages[index];
                if (!EditingOutputGeometry.MatchesPrepared(actual, expected, snapshot.Format))
                    throw new InvalidDataException("Prepared native page geometry differs from the captured output.");
            }
            token.ThrowIfCancellationRequested();
            var confirmed = await sourceAuthority.RecheckAsync(token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
            if (confirmed != DocumentEditingAvailability.Available)
            { availability = confirmed; return null; }
            // Публикация единственного обработчика атомарна с этой проверкой отмены; граф и контрольная точка изменений не меняются.
            var descriptor = new EditingPreparedOutput(candidate.Id, snapshot.Revision, snapshot.Format, candidate.Bytes, included.Length);
            preparedOutput = new(candidate, descriptor); accepted = true; return descriptor;
        }
        finally
        {
            if (registered && !accepted && candidate is not null) await ReleasePreparedOutputAsync(candidate).ConfigureAwait(false);
        }
    }

    /// <summary>Сначала аннулирует описания, затем пробует ограниченное освобождение; ошибки сохраняют владение для закрытия или повторной попытки поставщика.</summary>
    private async Task InvalidatePreparedOutputAsync()
    {
        preparedOutput = null;
        foreach (var output in preparedArtifacts.ToArray()) await ReleasePreparedOutputAsync(output).ConfigureAwait(false);
    }

    /// <summary>Освобождает только результат во владении сеанса; ошибка не скрывает принятое изменение графа и не теряет идентификатор для очистки.</summary>
    private async Task ReleasePreparedOutputAsync(IEditingArtifactLease output)
    {
        try { await output.DisposeAsync().ConfigureAwait(false); preparedArtifacts.Remove(output); }
        catch (Exception error)
        { try { logger.LogWarning("Editing prepared output cleanup deferred after {ExceptionType}", error.GetType().Name); } catch { } }
    }
}
