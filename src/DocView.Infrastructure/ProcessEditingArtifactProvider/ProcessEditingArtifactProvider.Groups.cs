using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Application;
using DocView.Application.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Каталог авторов всего артефакта с общими ограниченными допуском отрисовки, отменой и сроком защищённого файла.</summary>
public sealed partial class ProcessEditingArtifactProvider
{
    /// <inheritdoc />
    public Task<ImmutableHashSet<string>> ReadAnnotationGroupsAsync(IEditingArtifactLease source, ImmutableArray<EditingPage> pages,
        ImmutableHashSet<Guid> hydratedPages, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(hydratedPages);
        if (pages.IsDefaultOrEmpty || pages.Length > DocumentEditingState.MaximumPages) throw new ArgumentException("Invalid group pages.");
        ArtifactLease artifact; PrivateArtifactCleanupRequest target;
        lock (resourcesSync)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (source is not ArtifactLease candidate || !leases.TryGetValue(source.Id, out artifact!) || !ReferenceEquals(candidate, artifact) ||
                !targets.TryGetValue(source.Id, out target!)) throw new ArgumentException("Invalid group source lease.");
            foreach (var page in pages)
            {
                ArgumentNullException.ThrowIfNull(page); page.Validate();
                if (page.ArtifactId != source.Id || page.SourcePageIndex >= artifact.NativePages.Length ||
                    page.Geometry != artifact.NativePages[page.SourcePageIndex]) throw new ArgumentException("Invalid group source page.");
            }
        }
        int[] indices = pages.Select(page => page.SourcePageIndex).Distinct().Order().ToArray();
        var collected = pages.Where(page => !hydratedPages.Contains(page.Id)).Select(page => page.SourcePageIndex).ToHashSet();
        int[] validationOnly = indices.Where(index => !collected.Contains(index)).ToArray();
        if (Interlocked.Increment(ref admittedRenders) > 9)
        {
            Interlocked.Decrement(ref admittedRenders);
            return Task.FromException<ImmutableHashSet<string>>(new DocumentContentException("Очередь чтения черновиков заполнена. Повторите загрузку групп."));
        }
        return ReadGroupsCoreAsync(artifact, target, indices, validationOnly, token);
    }
    /// <summary>Удерживает регистрацию и допуск чтения библиотеки до завершения; закрытие источника отменяет работу до очистки закрытого файла.</summary>
    private async Task<ImmutableHashSet<string>> ReadGroupsCoreAsync(ArtifactLease artifact, PrivateArtifactCleanupRequest target, int[] indices,
        int[] validationOnly, CancellationToken token)
    {
        bool reading = false, inspecting = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, artifact.ReaderLifetime, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["RequestId"] = Guid.NewGuid(), ["Operation"] = "Editing.InspectGroups", ["PageCount"] = indices.Length });
        try
        {
            await artifact.EnterReaderAsync(linked.Token).ConfigureAwait(false); reading = true;
            await renderingGate.WaitAsync(linked.Token).ConfigureAwait(false); inspecting = true;
            var request = new AnnotationGroupRequest(PrivateArtifactCleanupProtocol.Resolve(target), artifact.Bytes,
                artifact.SourceFormat, artifact.NativePages.Length, indices, sourceCodePage, validationOnly);
            var result = await worker.InspectGroupsAsync(request, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested(); outcome = "Completed"; return result;
        }
        catch (AnnotationInspectionFailureException error)
        {
            outcome = error.Code;
            throw new DocumentContentException(error.Code == "UnsupportedContent"
                ? "Полный список групп заметок не удалось прочитать: данные или кодировка не поддерживаются."
                : "Не удалось прочитать полный список групп заметок. Черновик сохранён.");
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested &&
            !lifetimeToken.IsCancellationRequested && !artifact.ReaderLifetime.IsCancellationRequested)
        { outcome = "TimedOut"; throw new TimeoutException("Annotation group inspection deadline exceeded."); }
        catch (OperationCanceledException) { outcome = "Cancelled"; throw; }
        finally
        {
            if (inspecting) renderingGate.Release(); if (reading) artifact.ExitReader(); Interlocked.Decrement(ref admittedRenders);
            EditingAnnotationEvents.Ended(logger, outcome, watch.ElapsedMilliseconds);
        }
    }
}
