using DocView.Domain;

namespace DocView.Application;

/// <summary>Неизменная исходная цель печати UDC, сохранённая до отправки. При обратном вызове её нельзя заменить текущим выбранным документом; сама по себе она не даёт прав Print и сохранения.</summary>
public sealed record UdcPrintCapture(Guid IntentId, int DocumentId, int ImageId, int PrintedFormId,
    DateTime CapturedUtc, string CallbackExecutable, Guid? FormRenditionRegistration = null)
{
    /// <summary>Проверяет точные архивные источник и форму по исходным данным реального исполнителя Print.</summary>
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

    /// <summary>Объединяет устойчивые исходные данные с фактически возвращённым идентификатором очереди печати, не выдумывая задание.</summary>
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
