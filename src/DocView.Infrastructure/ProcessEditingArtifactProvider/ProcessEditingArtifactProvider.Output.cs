using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Owned native PDF/TIFF preparation; sources remain sealed and every partial output remains registered.</summary>
public sealed partial class ProcessEditingArtifactProvider
{
    /// <inheritdoc />
    public Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> sources, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (sources.IsDefaultOrEmpty || sources.Length > DocumentEditingSession.MaximumArtifacts || graph.Pages.IsDefaultOrEmpty ||
            graph.Pages.Length > DocumentEditingState.MaximumPages || graph.Revision < 0)
            throw new ArgumentException("Invalid native output source graph.");
        return RunPreparationAsync(ct => PrepareOutputCoreAsync(graph, sources, ct), token, nativeOutput: true);
    }

    /// <summary>Prepares exact included pages and independently verified legacy audit metadata in the existing owned worker.</summary>
    /// <remarks>Caller already owns actual audit/current authority. This metadata API grants no rights and performs no SQL.
    /// The ordinary admission, partial-target cleanup and sealed lease ownership apply; original sources remain read-only.</remarks>
    public Task<IEditingArtifactLease> PrepareMarkedNativeOutputAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> sources, NativeArchiveReleaseMark mark, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(graph); ArgumentNullException.ThrowIfNull(mark); mark.Validate();
        if (sources.IsDefaultOrEmpty || sources.Length > DocumentEditingSession.MaximumArtifacts || graph.Pages.IsDefaultOrEmpty ||
            graph.Pages.Length > DocumentEditingState.MaximumPages || graph.Revision < 0) throw new ArgumentException("Invalid marked output graph.");
        return RunPreparationAsync(ct => PrepareOutputCoreAsync(graph, sources, ct, mark), token, nativeOutput: true);
    }

    /// <summary>Runs on the owned preparation task; acquires ordered source readers before worker dispatch and output publication.</summary>
    /// <remarks>Shared preparation admission is one active/eight waiting; render never acquires preparationGate,
    /// so its reader/render gates cannot form a cycle. All multi-source reads use artifact-ID order. Linked source
    /// cancellation drains readers before source deletion. No IO runs under resourcesSync. The provider owns
    /// output cleanup until a sealed lease transfers, and still owns registered cleanup if that lease later fails.</remarks>
    private async Task<IEditingArtifactLease> PrepareOutputCoreAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> supplied, CancellationToken token, NativeArchiveReleaseMark? releaseMark = null,
        ImmutableDictionary<Guid, NativeExternalPageOverlays>? externalOverlays = null)
    {
        token.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(graph.Format)) throw new ArgumentException("Invalid native output format.");
        var included = graph.Pages.Where(page => page is { IsIncluded: true }).ToImmutableArray();
        if (included.IsEmpty) throw new DocumentContentException("Для подготовки файла нужна хотя бы одна страница.");
        if (graph.Pages.Any(page => page is null) || graph.Pages.Select(page => page.Id).Distinct().Count() != graph.Pages.Length)
            throw new ArgumentException("Invalid output page identities.");
        var expectedPages = ImmutableArray.CreateBuilder<EditingPageGeometry>(included.Length);
        foreach (var page in included)
        {
            token.ThrowIfCancellationRequested(); expectedPages.Add(EditingOutputGeometryPolicy.For(page, graph.Format));
        }
        var selected = included.Select(page => page.ArtifactId).ToHashSet();
        var sourceMap = new Dictionary<Guid, (ArtifactLease Lease, PrivateArtifactCleanupRequest Target)>();
        var sourceIds = new HashSet<Guid>();
        lock (resourcesSync)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            foreach (var value in supplied)
            {
                if (value is null || !sourceIds.Add(value.Id)) throw new ArgumentException("Invalid output source identities.");
                if (!selected.Contains(value.Id)) continue;
                if (value is not ArtifactLease candidate || !leases.TryGetValue(value.Id, out var owned) || !ReferenceEquals(candidate, owned) ||
                    !targets.TryGetValue(value.Id, out var target)) throw new ArgumentException("Output source is not this adapter's lease.");
                sourceMap.Add(value.Id, (owned, target));
            }
        }
        if (sourceMap.Count != selected.Count) throw new ArgumentException("Missing included output source.");
        var ordered = sourceMap.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray();
        bool rasterPdf = graph.Format == EditingOutputFormat.Pdf && ordered.All(value => value.Lease.SourceFormat is "BMP" or "PNG" or "JPG" or "PDF" or "TIF");
        bool rasterTiff = graph.Format == EditingOutputFormat.Tiff && ordered.All(value => value.Lease.SourceFormat is "BMP" or "JPG" or "PNG" or "TIF" or "PDF");
        if (!rasterPdf && !rasterTiff && ordered.Any(value => NativeSourceFormat.IsRaster(value.Lease.SourceFormat)))
            throw new DocumentContentException("Подготовка TIF/PDF из локального растрового файла ещё не подключена. Исходник и черновик сохранены.");
        if (!rasterPdf && !rasterTiff && ordered.Any(value => value.Lease.PreferredOutput != graph.Format))
            throw new DocumentContentException("Преобразование смешанных форматов ещё не подключено. Черновик сохранён.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ordered.Select(value => value.Lease.ReaderLifetime).Prepend(token).ToArray());
        int readers = 0; PrivateArtifactCleanupRequest? outputTarget = null; FileStream? guard = null; bool transferred = false, registered = false;
        try
        {
            foreach (var value in ordered) { await value.Lease.EnterReaderAsync(linked.Token).ConfigureAwait(false); readers++; }
            var indices = ordered.Select((value, index) => (value.Lease.Id, index)).ToDictionary(value => value.Id, value => value.index);
            var sourceFacts = ordered.Select(value => new NativeOutputSource(PrivateArtifactCleanupProtocol.Resolve(value.Target),
                value.Lease.Bytes, value.Lease.NativePages.Length, value.Lease.Sha256)).ToImmutableArray();
            var pages = ImmutableArray.CreateBuilder<NativeOutputPage>(included.Length);
            foreach (var page in included)
            {
                linked.Token.ThrowIfCancellationRequested(); page.Validate();
                var source = ordered[indices[page.ArtifactId]].Lease;
                if (page.SourcePageIndex >= source.NativePages.Length || page.Geometry != source.NativePages[page.SourcePageIndex])
                    throw new ArgumentException("Invalid native output page geometry.");
                var marks = graph.Annotations?.GetValueOrDefault(page.Id);
                if (marks is not null && (marks.Page != page.Id || marks.Marks.IsDefault || marks.Marks.Length > DocumentEditingState.MaximumAnnotationsPerPage))
                    throw new ArgumentException("Invalid native output annotations.");
                if (marks is not null) foreach (var mark in marks.Marks) { linked.Token.ThrowIfCancellationRequested(); mark.Validate(); }
                bool changedAppearance = marks is { IsModified: true } && marks.Marks.Any(mark => !mark.IsRemoved && (mark.SourceOrdinal is null || mark.CanEdit));
                var removed = page.AnnotationOutput == EditingAnnotationOutput.Remove || marks is null ? ImmutableArray<int>.Empty :
                    marks.Marks.Where(mark => mark.IsRemoved && mark.SourceOrdinal is not null).Select(mark => mark.SourceOrdinal!.Value).ToImmutableArray();
                var edits = page.AnnotationOutput == EditingAnnotationOutput.Remove || !changedAppearance ? ImmutableArray<NativeAnnotationEdit>.Empty :
                    marks!.Marks.Where(mark => !mark.IsRemoved && (mark.SourceOrdinal is null || mark.CanEdit)).Select(NativeEdit).ToImmutableArray();
                var crop = page.Crop;
                pages.Add(new(indices[page.ArtifactId], source.NativePage(page.SourcePageIndex),
                    new(crop.X, crop.Y, crop.Width, crop.Height, page.Transform.FlipX, page.Transform.FlipY), page.Transform.QuarterTurns,
                    page.AnnotationOutput switch
                    {
                        EditingAnnotationOutput.Keep => NativeAnnotationOutput.Keep,
                        EditingAnnotationOutput.Burn => NativeAnnotationOutput.Burn,
                        EditingAnnotationOutput.Remove => NativeAnnotationOutput.Remove,
                        _ => throw new ArgumentException("Invalid output layer policy.")
                    }, removed, changedAppearance && page.AnnotationOutput != EditingAnnotationOutput.Remove, NativeColor(page.Color), edits)
                    { ExternalOverlays = externalOverlays?.GetValueOrDefault(page.Id) });
            }
            long budget;
            string format = graph.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF";
            outputTarget = new(workspace, Guid.NewGuid(), format);
            lock (resourcesSync)
            {
                linked.Token.ThrowIfCancellationRequested();
                if (targets.Count >= MaximumRetainedArtifacts) throw new DocumentContentException("Достигнут предел рабочих файлов редактора.");
                budget = Math.Min(SourcePreparationProtocol.MaximumSourceBytes, MaximumRetainedBytes - retainedBytes);
                if (budget <= 0) throw new DocumentContentException("Достигнут предел объёма рабочих файлов редактора.");
                targets.Add(outputTarget.ArtifactId, outputTarget);
                registered = true;
            }
            string outputPath = PrivateArtifactCleanupProtocol.Resolve(outputTarget);
            int? firstSave = null;
            if (format == "TIF" && (pages.Any(page => page.Edits.Any(edit => edit.SourceOrdinal is null)) || pages.Any(page => page.Page.Pdf is not null)))
            {
                long seconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (seconds is <= 0 or > int.MaxValue) throw new DocumentContentException("Время создания аннотаций не представимо в формате TIFF.");
                firstSave = (int)seconds;
            }
            var receipt = await worker.PrepareOutputAsync(new(sourceFacts, pages.MoveToImmutable(), outputPath, budget, format,
                sourceCodePage, firstSave)
            { ReleaseMark = releaseMark }, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (receipt.Format != format || receipt.Bytes > budget || receipt.Pages.Length != included.Length || receipt.ReleaseMark != releaseMark?.Value)
                throw new InvalidDataException("Invalid prepared output receipt.");
            var nativePages = receipt.Pages.Select(page => new EditingPageGeometry(page.Width, page.Height, page.DpiX, page.DpiY,
                graph.Format == EditingOutputFormat.Pdf ? EditingCoordinateSpace.PdfPoints : EditingCoordinateSpace.Pixels)).ToImmutableArray();
            for (int index = 0; index < included.Length; index++)
            {
                nativePages[index].Validate(); var expected = expectedPages[index];
                if (!EditingOutputGeometry.MatchesPrepared(nativePages[index], expected, graph.Format)) throw new InvalidDataException("Prepared output geometry mismatch.");
            }
            guard = File.Open(outputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (guard.Length != receipt.Bytes) throw new InvalidDataException("Prepared output changed after inspection.");
            lock (resourcesSync)
            {
                linked.Token.ThrowIfCancellationRequested();
                if (Volatile.Read(ref closing) != 0) throw new OperationCanceledException(lifetimeToken);
                if (retainedBytes + receipt.Bytes > MaximumRetainedBytes) throw new DocumentContentException("Достигнут предел объёма рабочих файлов редактора.");
                var lease = new ArtifactLease(this, outputTarget.ArtifactId, guard, receipt, nativePages);
                leases.Add(lease.Id, lease); retainedBytes += receipt.Bytes; guard = null; transferred = true; return lease;
            }
        }
        finally
        {
            try
            {
                guard?.Dispose();
                if (outputTarget is not null && registered && !transferred)
                {
                    try { await CleanupTargetAsync(outputTarget).ConfigureAwait(false); }
                    catch (Exception error) { try { logger.LogWarning("Partial editing output retained after {ExceptionType}", error.GetType().Name); } catch { } }
                }
            }
            finally { for (int index = readers - 1; index >= 0; index--) ordered[index].Lease.ExitReader(); }
        }
    }

    /// <summary>Captures only complete authoring metadata; native writer rechecks actual source identity and exact representation.</summary>
    private static NativeAnnotationEdit NativeEdit(EditingAnnotation mark)
    {
        mark.Validate();
        if (!mark.IsAuthoringKind || mark.Bounds is not { } bounds || mark.Style is not { } style)
            throw new ArgumentException("Invalid output annotation authoring metadata.");
        var font = style.Font;
        var result = new NativeAnnotationEdit(mark.SourceOrdinal, mark.Kind.ToString(), new(bounds.X, bounds.Y, bounds.Width, bounds.Height),
            new(style.PrimaryColor, style.SecondaryColor, style.LineWidth,
                font is null ? null : new(font.Family, font.PointSize, font.Weight, font.Italic, font.Underline, font.Strikeout)),
            mark.Group, mark.IndexLabel, mark.Text);
        result.Validate(); return result;
    }
}
