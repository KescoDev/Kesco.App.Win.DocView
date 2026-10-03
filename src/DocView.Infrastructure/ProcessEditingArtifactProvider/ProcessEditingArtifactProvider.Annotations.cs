using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Application;
using DocView.Application.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Selected-page metadata reader sharing the same bounded native budget and immutable artifact lifetime as preview.</summary>
public sealed partial class ProcessEditingArtifactProvider
{
    /// <inheritdoc />
    public Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(page); page.Validate();
        ArtifactLease artifact; PrivateArtifactCleanupRequest target;
        lock (resourcesSync)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (source is not ArtifactLease candidate || !leases.TryGetValue(source.Id, out artifact!) || !ReferenceEquals(candidate, artifact) ||
                !targets.TryGetValue(source.Id, out target!) || page.ArtifactId != source.Id || !page.IsIncluded ||
                page.SourcePageIndex >= artifact.NativePages.Length || page.Geometry != artifact.NativePages[page.SourcePageIndex])
                throw new ArgumentException("Annotation source is not this adapter's owned native page.");
        }
        if (Interlocked.Increment(ref admittedRenders) > 9)
        {
            Interlocked.Decrement(ref admittedRenders);
            return Task.FromException<EditingAnnotationInspection>(new DocumentContentException("Очередь чтения черновиков заполнена. Повторите загрузку страницы."));
        }
        return InspectAnnotationsCoreAsync(artifact, target, page, token);
    }
    /// <summary>Owns one cancellable read registration, native admission slot, process and metadata projection until actual completion.</summary>
    /// <remarks>Called from the Application owner consumer; no UI dispatcher is captured. Closing the lease cancels
    /// queued/active work before file cleanup. Only complete metadata reaches Domain; raw blocks stay in the artifact.</remarks>
    private async Task<EditingAnnotationInspection> InspectAnnotationsCoreAsync(ArtifactLease artifact, PrivateArtifactCleanupRequest target,
        EditingPage page, CancellationToken token)
    {
        bool reading = false, inspecting = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, artifact.ReaderLifetime, limit.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "Editing.InspectAnnotations", ["PageIndex"] = page.SourcePageIndex });
        try
        {
            await artifact.EnterReaderAsync(linked.Token).ConfigureAwait(false); reading = true;
            await renderingGate.WaitAsync(linked.Token).ConfigureAwait(false); inspecting = true;
            var request = new AnnotationInspectionRequest(PrivateArtifactCleanupProtocol.Resolve(target), artifact.Bytes,
                artifact.PreferredOutput == EditingOutputFormat.Pdf ? "PDF" : "TIF", artifact.NativePages.Length,
                artifact.NativePage(page.SourcePageIndex), sourceCodePage);
            var native = await worker.InspectAnnotationsAsync(request, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            var marks = ImmutableArray.CreateBuilder<EditingAnnotation>(native.Marks.Length);
            foreach (var mark in native.Marks)
            {
                linked.Token.ThrowIfCancellationRequested(); var bounds = mark.Bounds;
                var font = mark.Style?.Font;
                var style = mark.Style is { } appearance ? new EditingAnnotationStyle(appearance.PrimaryColor, appearance.SecondaryColor,
                    appearance.LineWidth, font is null ? null : new(font.Family, font.PointSize, font.Weight, font.Italic, font.Underline, font.Strikeout)) : null;
                var value = new EditingAnnotation(Guid.NewGuid(), mark.Ordinal, Enum.Parse<EditingAnnotationKind>(mark.Kind),
                    bounds is null ? null : new(bounds.X, bounds.Y, bounds.Width, bounds.Height), mark.Group, mark.IndexLabel, style, mark.Text, mark.CanEdit);
                value.Validate(); marks.Add(value);
            }
            outcome = native.HasOpaqueContent ? "Opaque" : "Completed";
            EditingAnnotationEvents.Inspected(logger, marks.Count, native.HasOpaqueContent);
            return new(marks.ToImmutable(), native.HasOpaqueContent);
        }
        catch (AnnotationInspectionFailureException error)
        {
            outcome = error.Code;
            throw new DocumentContentException(error.Code switch
            {
                "UnsupportedContent" => "Аннотации страницы превышают поддерживаемый формат или бюджет. Исходные данные сохранены.",
                "IntegrityViolation" => "Рабочая копия не соответствует проверенным данным изображения.",
                _ => "Не удалось прочитать аннотации рабочей копии. Черновик сохранён."
            });
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !token.IsCancellationRequested &&
            !lifetimeToken.IsCancellationRequested && !artifact.ReaderLifetime.IsCancellationRequested)
        { outcome = "TimedOut"; throw new TimeoutException("Annotation inspection deadline exceeded."); }
        catch (OperationCanceledException) { outcome = "Cancelled"; throw; }
        finally
        {
            if (inspecting) renderingGate.Release(); if (reading) artifact.ExitReader(); Interlocked.Decrement(ref admittedRenders);
            EditingAnnotationEvents.Ended(logger, outcome, watch.ElapsedMilliseconds);
        }
    }
}
