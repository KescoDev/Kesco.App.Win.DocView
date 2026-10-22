using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Bounded private PDF/TIFF output producer; caller retains source read/output cleanup ownership through actual exit.</summary>
internal sealed partial class EditingWorkerTransport
{
    /// <summary>Sends included-page batches and returns native metadata only after Ready/EOF and actual zero process exit.</summary>
    /// <remarks>One owned five-minute, 512 MiB native job. Parent cancellation terminates only that process;
    /// enclosing provider owns all registered partial files and rechecks authority before publishing preparation.
    /// This private physical receipt is neither an archive write nor a B13 server receipt.</remarks>
    internal Task<PreparedEditingSource> PrepareOutputAsync(NativeOutputPlan plan, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Sources.IsDefaultOrEmpty || plan.Pages.IsDefaultOrEmpty)
            throw new ArgumentException("Native output requires initialized sources and included pages.", nameof(plan));
        int removed = 0, annotationCount = 0, overlayPages = 0, overlayStamps = 0; long characters = 0, overlayBytes = 0;
        foreach (var page in plan.Pages)
        {
            token.ThrowIfCancellationRequested();
            if (page is null || !Enum.IsDefined(page.Color) || !page.RemovedOrdinals.IsDefaultOrEmpty && page.RemovedOrdinals.Length > AnnotationInspectionProtocol.MaximumMarks)
                throw new ArgumentException("Invalid native output layer metadata.", nameof(plan));
            removed += page.RemovedOrdinals.IsDefault ? 0 : page.RemovedOrdinals.Length;
            if (removed > NativeOutputProtocol.MaximumRemovedOrdinals)
                throw new ArgumentException("Native output layer metadata exceeds its aggregate budget.", nameof(plan));
            if (!page.Edits.IsDefaultOrEmpty)
            {
                if (page.Edits.Length > AnnotationInspectionProtocol.MaximumMarks ||
                    (annotationCount += page.Edits.Length) > NativeOutputProtocol.MaximumAnnotationEdits)
                    throw new ArgumentException("Unbounded native annotation output.", nameof(plan));
                foreach (var edit in page.Edits)
                {
                    token.ThrowIfCancellationRequested(); ArgumentNullException.ThrowIfNull(edit); edit.Validate();
                    if ((characters += edit.Characters) > AnnotationInspectionProtocol.MaximumCharacters)
                        throw new ArgumentException("Unbounded native annotation output content.", nameof(plan));
                }
            }
            if (page.ExternalOverlays is { HasContent: true } overlays)
            {
                overlays.Validate(); overlayPages++;
                if (!overlays.Stamps.IsDefaultOrEmpty) foreach (var stamp in overlays.Stamps)
                {
                    overlayBytes = checked(overlayBytes + stamp.Encoded.Length); overlayStamps++;
                    if (overlayBytes > NativeOutputProtocol.MaximumOverlayEncodedBytes || overlayStamps > NativeOutputProtocol.MaximumOverlayStamps)
                        throw new NotSupportedException("External output appearances exceed their encoded budget.");
                }
            }
        }
        var begin = new NativeOutputBegin(plan.OutputPath, plan.Sources.Length, plan.Pages.Length, plan.MaximumBytes, plan.Format,
            annotationCount, plan.SourceCodePage, plan.FirstSaveUnixSeconds)
        { ReleaseMark = plan.ReleaseMark, OverlayPageCount = overlayPages, OverlayStampCount = overlayStamps, OverlayEncodedBytes = overlayBytes };
        NativeOutputProtocol.Validate(begin);
        return RunAsync("--prepare-output-stdio", async (input, ct) =>
        {
            await WriteRequestAsync(input, new NativeOutputInput("Begin", Begin: begin), NativeOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
            for (int index = 0; index < plan.Sources.Length; index++)
            {
                ct.ThrowIfCancellationRequested();
                await WriteRequestAsync(input, new NativeOutputInput("Source", index, Source: plan.Sources[index]), NativeOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
            }
            int position = 0;
            while (position < plan.Pages.Length)
            {
                ct.ThrowIfCancellationRequested(); int count = Math.Min(NativeOutputProtocol.MaximumBatchPages, plan.Pages.Length - position);
                byte[] json;
                while (true)
                {
                    var batch = plan.Pages.AsSpan(position, count).ToArray();
                    for (int index = 0; index < batch.Length; index++)
                        batch[index] = batch[index] with
                        { RemovedOrdinals = batch[index].RemovedOrdinals.IsDefault ? [] : batch[index].RemovedOrdinals, Edits = [], ExternalOverlays = null };
                    json = JsonSerializer.SerializeToUtf8Bytes(new NativeOutputInput("Pages", position, Pages: batch));
                    if (json.Length <= NativeOutputProtocol.MaximumFrameBytes) break;
                    if (count == 1) throw new InvalidDataException("Native output page exceeds its frame budget.");
                    count = Math.Max(1, count / 2);
                }
                await WriteRequestBytesAsync(input, json, NativeOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false); position += count;
            }
            for (int index = 0; index < plan.Pages.Length; index++)
                if (!plan.Pages[index].Edits.IsDefaultOrEmpty)
                    foreach (var edit in plan.Pages[index].Edits)
                    {
                        ct.ThrowIfCancellationRequested();
                        await WriteRequestAsync(input, new NativeOutputInput("Annotation", index, Annotation: edit),
                            NativeOutputProtocol.MaximumAnnotationFrameBytes, ct).ConfigureAwait(false);
                    }
            for (int index = 0; index < plan.Pages.Length; index++)
                if (plan.Pages[index].ExternalOverlays is { HasContent: true } overlays)
                {
                    ct.ThrowIfCancellationRequested();
                    await WriteRequestAsync(input, new NativeOutputInput("Overlay", index,
                        Overlay: new(overlays.Page, overlays.IsAnnulled, overlays.Stamps.IsDefault ? 0 : overlays.Stamps.Length)),
                        NativeOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
                    if (!overlays.Stamps.IsDefaultOrEmpty) foreach (var stamp in overlays.Stamps)
                    {
                        ct.ThrowIfCancellationRequested();
                        await WriteRequestAsync(input, new NativeOutputInput("Stamp", index,
                            Stamp: new(stamp.Placement, stamp.InternalMark, stamp.Encoded.Length)),
                            NativeOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
                        await input.WriteAsync(stamp.Encoded, ct).ConfigureAwait(false);
                    }
                }
            await WriteRequestAsync(input, new NativeOutputInput("Finish", plan.Pages.Length), NativeOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
        }, ReadPreparationAsync, TimeSpan.FromMinutes(5), token);
    }
}
