namespace DocView.Application;

/// <summary>Точные общий неархивированный черновик, версия и исходный зарегистрированный факс, отдельные от байтов отредактированного результата.</summary>
/// <remarks>Created from an actual acquisition owner snapshot. The registry/session must match all fields
/// again during preparation; this capture grants no source lease, archive identity or dirty checkpoint.</remarks>
public sealed record EditedAcquiredFaxDocumentSaveSource(Guid DraftId, long GraphRevision,
    AcquiredFaxDocumentSaveSource Acquisition) : DocumentSaveSource
{
    /// <summary>Отклоняет повреждённую структуру идентичности до проверки текущих полномочий источника и подготовки результата.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Acquisition); Acquisition.Validate();
        if (DraftId == Guid.Empty || DraftId == Acquisition.SourceId || GraphRevision < 0)
            throw new ArgumentException("Invalid acquisition editing capture.");
    }
    /// <summary>Не раскрывает исходные значения получения и контрольные отпечатки в диагностике.</summary>
    public override string ToString() => nameof(EditedAcquiredFaxDocumentSaveSource);
}
