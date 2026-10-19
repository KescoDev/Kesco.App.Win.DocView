namespace DocView.Presentation.Core;

public sealed partial class DocumentSaveStandViewModel
{
    /// <summary>Проверяет остающийся объект, описание и известные метаданные; недоступный основной объект остаётся ошибкой.</summary>
    public AsyncUiCommand ReviewMergeCommand { get; private set; } = null!;
    /// <summary>Проверяет и подтверждает точный документ отдельно от удаления изображения и восстановления сохранения.</summary>
    public AsyncUiCommand ReviewDocumentDeleteCommand { get; private set; } = null!;
    /// <summary>Проверяет удаление электронных данных; не трактуется как удаление печатного изображения.</summary>
    public AsyncUiCommand ReviewElectronicFormDeleteCommand { get; private set; } = null!;
    private void InitializeArchiveReviewCommands()
    {
        ReviewMergeCommand = ReviewCommand(DocumentArchiveReviewKind.Merge);
        ReviewDocumentDeleteCommand = ReviewCommand(DocumentArchiveReviewKind.DocumentDelete);
        ReviewElectronicFormDeleteCommand = ReviewCommand(DocumentArchiveReviewKind.ElectronicFormDelete);
    }
    private AsyncUiCommand ReviewCommand(DocumentArchiveReviewKind kind) => Command(async token =>
    {
        var outcome = await interaction.ReviewArchiveMutationAsync(kind, token);
        Status = outcome switch
        {
            DocumentArchiveReviewOutcome.Cancelled => "Проверка отменена. Документы не изменены.",
            DocumentArchiveReviewOutcome.Conflict => "Выбранные данные или права изменились. Обновите выбор.",
            DocumentArchiveReviewOutcome.Denied => "Нет прав для выбранного действия.",
            DocumentArchiveReviewOutcome.CapabilityUnavailable => "Слияние/удаление недоступно в текущем подключении.",
            _ => throw new InvalidDataException("Invalid archive review observation.")
        };
    }, () => initialized && interaction.IsAvailable && interaction.CanReviewArchiveMutations && interaction.SelectedTarget is not null);
}
