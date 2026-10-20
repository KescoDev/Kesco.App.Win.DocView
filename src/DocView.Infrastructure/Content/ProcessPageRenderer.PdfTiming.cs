using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

public sealed partial class ProcessPageRenderer
{
    private void LogPdfSourceTiming(int imageId, PageRequest request, Guid generation, PdfPageDiagnostics timing)
    {
        logger.LogDebug("PDF source pipeline image {ImageId}, page {PageIndex}, purpose {Purpose}, generation {SourceGeneration}, worker {WorkerId}, source view {SourceViewMs} ms, validation {SourceValidationMs} ms, worker render {WorkerRenderMs} ms, PDF reader callbacks {SourceReadCalls}, PDF callback copied bytes {SourceReadBytes}",
            imageId, request.PageIndex, request.Region is not null ? "ROI" : request.Purpose.ToString(), generation,
            process?.Id, timing.SourceViewMilliseconds, timing.SourceValidationMilliseconds, timing.WorkerRenderMilliseconds,
            timing.SourceReadCalls, timing.SourceReadBytes);
    }
}
