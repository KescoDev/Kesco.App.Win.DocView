using DocView.Domain;

namespace DocView.Application;

/// <summary>Точное неизменённое получение факса и независимо зарегистрированный закодированный источник, без архивного исходного состояния.</summary>
/// <remarks>The retention identity/descriptor is authority only when the source reader/admission match it
/// against actual registered evidence. Capture facts grant no arbitrary path, archived image identity,
/// cleanup or native RPC. Stand preparation opens a fresh owned lease; this object holds metadata only.</remarks>
public sealed record AcquiredFaxDocumentSaveSource(Guid SourceId, DocumentFaxSaveCapture Capture,
    DocumentSaveArtifact Artifact) : DocumentSaveSource
{
    /// <summary>Проверяет неизменную структуру до проверки полномочий поставщика и подготовки источника.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Capture); ArgumentNullException.ThrowIfNull(Capture.Facts);
        ArgumentNullException.ThrowIfNull(Artifact); Capture.Facts.Validate(); Artifact.Validate();
        if (SourceId == Guid.Empty || Capture.CaptureId == Guid.Empty || Capture.Facts.AssociatedImageId is not null ||
            Capture.Facts.TransferEndedAt is null || Capture.Facts.TransferEndedAt == DateTime.MinValue)
            throw new ArgumentException("An exact unassociated acquisition and encoded source capture are required.");
    }

    /// <summary>Не допускает закрытые значения по умолчанию и отпечатки содержимого в случайную диагностику.</summary>
    public override string ToString() => nameof(AcquiredFaxDocumentSaveSource);
}

/// <summary>Открывает только фактически зарегистрированный точный источник получения, отдельно от сведений и допуска сохранения.</summary>
/// <remarks>Used by DocumentSavePreparation. Provider rechecks actual namespace/actor/source seal and
/// current association before copying/inspecting through its bounded worker. Success transfers a fresh
/// lease to the preparation owner, which must retain it before validation and dispose on proven cleanup.
/// Native acquisition path/protocol needs a separate concrete adapter; no guessed file or image IDs.</remarks>
public interface IDocumentSaveFaxSourceReader
{
    /// <summary>Открывает проверенный рабочий снимок зафиксированного источника; не удаляет оригинал и не записывает связи.</summary>
    Task<IEditingArtifactLease> OpenAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token);
}
