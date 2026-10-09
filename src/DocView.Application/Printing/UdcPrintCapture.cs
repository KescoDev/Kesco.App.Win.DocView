using DocView.Domain;

namespace DocView.Application;

/// <summary>Immutable original UDC print target, persisted before dispatch by composition. It cannot be replaced
/// by the currently selected document when the callback arrives; this object alone grants no Print/save rights.</summary>
public sealed record UdcPrintCapture(Guid IntentId, int DocumentId, int ImageId, int PrintedFormId,
    DateTime CapturedUtc, string CallbackExecutable, Guid? FormRenditionRegistration = null)
{
    /// <summary>Checks one exact archive source and form against the native Print producer's capture.</summary>
    public bool Matches(PrintRequest request)
    {
        if (IntentId == Guid.Empty || IntentId != request.IntentId || DocumentId <= 0 || ImageId < 0
            || PrintedFormId < 0 || CapturedUtc.Kind != DateTimeKind.Utc || !Path.IsPathFullyQualified(CallbackExecutable)
            || CallbackExecutable.StartsWith("\\\\", StringComparison.Ordinal)
            || request.Selection.Items.IsDefault) return false;
        var selected = request.Selection.Items.Where(item => item.IsSelected).ToArray();
        if (ImageId == 0)
            return PrintedFormId > 0 && FormRenditionRegistration is { } registration && registration != Guid.Empty &&
                request.Form is null && selected.Length == 1 && selected[0].CapturedFacts.Source is LocalOutputSource local &&
                local.RegistrationId == registration && local.Provenance == OutputLocalProvenance.FreeFile;
        if (FormRenditionRegistration is not null || (request.Form?.FormId ?? 0) != PrintedFormId) return false;
        return selected.Length == 1 && selected[0].CapturedFacts.Source is ArchiveOutputSource source
            && source.DocumentId == DocumentId && source.ImageId == ImageId;
    }

    /// <summary>Combines the durable original capture with the actual returned spooler ID, never a synthetic job.</summary>
    public UdcPendingJob ObserveJob(int actorId, string printer, int jobId)
    {
        var pending = new UdcPendingJob(IntentId, actorId, printer, jobId, DocumentId, ImageId, PrintedFormId,
            UdcPendingJob.CreateFileName(IntentId, DocumentId, PrintedFormId), CapturedUtc);
        if (!pending.IsValid()) throw new ArgumentException("Invalid native UDC job.");
        return pending;
    }
    /// <inheritdoc />
    public override string ToString() => nameof(UdcPrintCapture);
}
