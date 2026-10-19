using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Точные локальные входные данные без передачи владения только для фиксации реквизитов; регистрацией и отправкой владеет внешнее получение.</summary>
public sealed record DocumentSaveCaptureSource(Guid OperationId, LocalDocumentSaveSource Source, EditingOutputFormat Format);

/// <summary>Явное объединение служб исходного типа, значений по умолчанию и Similar для одного окна сохранения нового документа.</summary>
/// <remarks>Native composition supplies its session template and original settings/Similar services.
/// Stand composition supplies independent fixture choices and type reader only, never native numeric identities
/// or native session effects. The view borrows services; their application lifetime is composition-owned.</remarks>
public sealed record DocumentSaveDialogServices(DocumentCreationTypeService Types,
    DocumentSavePreferencesService? Preferences = null, DocumentSaveTemplate? Template = null,
    DocumentCreationSimilarService? Similar = null, bool MessageRequired = false,
    DocumentSaveOptionChoices? StandChoices = null)
{
    /// <summary>Необязательный режим только фиксации; окно не отправляет запрос координатору и не создаёт искусственный результат сохранения.</summary>
    public DocumentSaveCaptureSource? CaptureSource { get; init; }
    /// <summary>Операция только фиксации зарегистрированного ниже факса; внешний владелец отправляет через FaxSaveWorkflow.</summary>
    public Guid? CaptureFaxOperationId { get; init; }
    /// <summary>Точный зарегистрированный неизменённый источник факса для проверки без подстановки из окна выбора и собственной файловой аренды.</summary>
    public AcquiredFaxDocumentSaveSource? AcquiredFaxSource { get; init; }
    /// <summary>Отклоняет смешанное объединение внешнего механизма и имитатора до любых операций настроек, файлов или поставщика.</summary>
    public void Validate(DocumentSaveBackend backend)
    {
        ArgumentNullException.ThrowIfNull(Types); Template?.Validate(); StandChoices?.Validate();
        AcquiredFaxSource?.Validate();
        if (CaptureFaxOperationId is { } faxOperation && (faxOperation == Guid.Empty || AcquiredFaxSource is null || CaptureSource is not null))
            throw new ArgumentException("Invalid requisites-only fax source.");
        if (CaptureSource is { } captured && (captured.OperationId == Guid.Empty || captured.Source?.Selection.Id is not { } id ||
            id == Guid.Empty || !Enum.IsDefined(captured.Format) || AcquiredFaxSource is not null || MessageRequired))
            throw new ArgumentException("Invalid requisites-only source.");
        if (backend == DocumentSaveBackend.SimulatorArchive && (Preferences is not null || Template is not null || Similar is not null) ||
            backend == DocumentSaveBackend.NativeArchive && StandChoices is not null ||
            MessageRequired && StandChoices is { CanChooseMessage: true } ||
            AcquiredFaxSource is not null && (!MessageRequired ||
                (backend == DocumentSaveBackend.SimulatorArchive) != (AcquiredFaxSource.Capture.Facts.Origin is SimulatorDocumentContext)))
            throw new ArgumentException("Mixed save dialog services.");
    }

    /// <summary>Исключает частные значения шаблона и выбора из случайной структурированной диагностики.</summary>
    public override string ToString() => nameof(DocumentSaveDialogServices);
}
