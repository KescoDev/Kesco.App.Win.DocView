using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Bounded private PDF output producer; caller retains source read/output cleanup ownership through actual exit.</summary>
internal sealed partial class EditingWorkerTransport
{
    /// <summary>Sends included-page batches and returns native metadata only after Ready/EOF and actual zero process exit.</summary>
    /// <remarks>One owned five-minute, 512 MiB native job. Parent cancellation terminates only that process;
    /// enclosing provider owns all registered partial files and rechecks authority before publishing preparation.
    /// This private physical receipt is neither an archive write nor a B13 server receipt.</remarks>
    internal Task<PreparedEditingSource> PrepareOutputAsync(PdfOutputPlan plan, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Sources.IsDefaultOrEmpty || plan.Pages.IsDefaultOrEmpty)
            throw new ArgumentException("Native output requires initialized sources and included pages.", nameof(plan));
        var begin = new PdfOutputBegin(plan.OutputPath, plan.Sources.Length, plan.Pages.Length, plan.MaximumBytes);
        PdfOutputProtocol.Validate(begin);
        int removed = 0;
        foreach (var page in plan.Pages)
        {
            token.ThrowIfCancellationRequested();
            if (page is null || !page.RemovedOrdinals.IsDefaultOrEmpty && page.RemovedOrdinals.Length > AnnotationInspectionProtocol.MaximumMarks)
                throw new ArgumentException("Invalid native output layer metadata.", nameof(plan));
            removed += page.RemovedOrdinals.IsDefault ? 0 : page.RemovedOrdinals.Length;
            if (removed > PdfOutputProtocol.MaximumRemovedOrdinals)
                throw new ArgumentException("Native output layer metadata exceeds its aggregate budget.", nameof(plan));
        }
        return RunAsync("--prepare-output-stdio", async (input, ct) =>
        {
            await WriteRequestAsync(input, new PdfOutputInput("Begin", Begin: begin), PdfOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
            for (int index = 0; index < plan.Sources.Length; index++)
            {
                ct.ThrowIfCancellationRequested();
                await WriteRequestAsync(input, new PdfOutputInput("Source", index, Source: plan.Sources[index]), PdfOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
            }
            int position = 0;
            while (position < plan.Pages.Length)
            {
                ct.ThrowIfCancellationRequested(); int count = Math.Min(PdfOutputProtocol.MaximumBatchPages, plan.Pages.Length - position);
                byte[] json;
                while (true)
                {
                    var batch = plan.Pages.AsSpan(position, count).ToArray();
                    for (int index = 0; index < batch.Length; index++)
                        if (batch[index].RemovedOrdinals.IsDefault)
                            batch[index] = batch[index] with { RemovedOrdinals = System.Collections.Immutable.ImmutableArray<int>.Empty };
                    json = JsonSerializer.SerializeToUtf8Bytes(new PdfOutputInput("Pages", position, Pages: batch));
                    if (json.Length <= PdfOutputProtocol.MaximumFrameBytes) break;
                    if (count == 1) throw new InvalidDataException("Native output page exceeds its frame budget.");
                    count = Math.Max(1, count / 2);
                }
                await WriteRequestBytesAsync(input, json, PdfOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false); position += count;
            }
            await WriteRequestAsync(input, new PdfOutputInput("Finish", plan.Pages.Length), PdfOutputProtocol.MaximumFrameBytes, ct).ConfigureAwait(false);
        }, ReadPreparationAsync, TimeSpan.FromMinutes(5), token);
    }
}
