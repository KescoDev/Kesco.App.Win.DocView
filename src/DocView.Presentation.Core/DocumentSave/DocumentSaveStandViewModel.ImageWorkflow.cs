using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class DocumentSaveStandViewModel
{
    /// <summary>Owned bounded selector; cancelled selection cannot overwrite the sole unresolved operation handle.</summary>
    public AsyncUiCommand ChooseTargetCommand { get; private set; } = null!;
    /// <summary>Opens current exact selected content after fresh checks and explicit previous-draft disposition.</summary>
    public AsyncUiCommand OpenTargetCommand { get; private set; } = null!;
    /// <summary>New document from all included pages of the live shared draft.</summary>
    public AsyncUiCommand SaveAllCommand { get; private set; } = null!;
    /// <summary>Supported standalone full replacement of that captured source image; native path remains unavailable.</summary>
    public AsyncUiCommand ReplaceImageCommand { get; private set; } = null!;
    /// <summary>Exact selection deletion through the existing one-shot service; all cross-operation uncertainty gates apply.</summary>
    public AsyncUiCommand DeleteImageCommand { get; private set; } = null!;
    /// <summary>Readonly recovery of the separately typed original deletion, without replay or another handle store.</summary>
    public AsyncUiCommand RecoverDeletionCommand { get; private set; } = null!;
    /// <summary>One retained deletion observation, separate from a save receipt and current target authority.</summary>
    public DocumentImageDeletionResult? LastDeletionResult { get; private set; }
    /// <summary>Safe private UI target caption; not operational diagnostic content or authorization.</summary>
    public string SelectedTargetCaption => interaction.SelectedTarget is { } target
        ? $"Документ {target.Facts.Properties.DocumentId} — изображение {target.ImageId}" : "Изображение не выбрано.";
    /// <summary>Unconfirmed submitted deletion, including rejection that does not prove historical absence.</summary>
    private bool HasUnresolvedDeletion => LastDeletionResult is { IsComplete: false };

    private void InitializeImageWorkflowCommands()
    {
        InitializeArchiveReviewCommands();
        ChooseTargetCommand = Command(async ct =>
        { if (await interaction.ChooseTargetAsync(ct)) Status = "Изображение выбрано."; }, () => initialized && interaction.IsAvailable);
        OpenTargetCommand = Command(async ct =>
        { if (await interaction.OpenTargetAsync(ct)) Status = "Выбранное изображение открыто."; }, () => initialized && interaction.IsAvailable && interaction.SelectedTarget is not null);
        SaveAllCommand = Command(ct => WriteAsync(t => interaction.SaveAllAsync(false, t), ct),
            () => initialized && interaction.IsAvailable && interaction.CanSaveAll);
        ReplaceImageCommand = Command(ct => WriteAsync(t => interaction.SaveAllAsync(true, t), ct),
            () => initialized && interaction.IsAvailable && interaction.CanReplaceImage);
        DeleteImageCommand = Command(async ct =>
        {
            if (!IsResolvedObservation(LastSaveResult) || HasUnresolvedDeletion || interaction.HasPendingRemainder)
            { Status = "Удаление недоступно. Проверьте предыдущее сохранение или удаление и завершите остаток."; return; }
            try
            {
                var observed = await interaction.DeleteTargetAsync(ct);
                if (observed is null) Status = "Окно удаления закрыто без новой подтверждённой операции.";
                else ObserveDeletion(observed);
            }
            finally { if (!ReferenceEquals(interaction.DeletionObservation, LastDeletionResult)) ObserveDeletion(interaction.DeletionObservation); }
        }, () => initialized && interaction.IsAvailable && interaction.SelectedTarget is not null);
        RecoverDeletionCommand = Command(async ct =>
        {
            var captured = LastDeletionResult!;
            try { ObserveDeletionRecovery(captured, await interaction.RecoverDeletionAsync(captured, ct)); }
            finally { ObserveDeletionRecovery(captured, interaction.DeletionObservation); }
        }, () => initialized && interaction.IsAvailable && LastDeletionResult is not null);
    }
    /// <summary>Recovery can observe only its originating deletion; even a previously complete proof cannot authorize retargeting.</summary>
    private void ObserveDeletionRecovery(DocumentImageDeletionResult captured, DocumentImageDeletionResult? observed)
    {
        if (observed is not null && (observed.OperationId != captured.OperationId || observed.Backend != captured.Backend))
            throw new InvalidDataException("Recovery escaped original deletion.");
        ObserveDeletion(observed);
    }
    private void ObserveDeletion(DocumentImageDeletionResult? result)
    {
        if (result is null) return;
        if (result.OperationId == Guid.Empty || result.Backend != DocumentSaveBackend.SimulatorArchive ||
            !Enum.IsDefined(result.Outcome) || !Enum.IsDefined(result.Issue) ||
            result.Outcome == DocumentImageDeletionOutcome.Completed && !result.IsComplete ||
            result.Outcome != DocumentImageDeletionOutcome.Completed && result.Receipt is not null)
            throw new InvalidDataException("Invalid standalone deletion observation.");
        if (result.Receipt is { } receipt)
        {
            receipt.Validate();
            if (receipt.OperationId != result.OperationId || receipt.Before.Origin is not SimulatorDocumentContext ||
                receipt.After.Origin != receipt.Before.Origin) throw new InvalidDataException("Deletion proof escaped standalone origin.");
        }
        if (LastDeletionResult is { } previous)
        {
            if (previous.OperationId != result.OperationId && !previous.IsComplete)
                throw new InvalidDataException("Unresolved deletion cannot be displaced.");
            if (previous.OperationId == result.OperationId && previous.IsComplete)
            {
                if (!result.IsComplete) return;
                var first = previous.Receipt!; var next = result.Receipt!;
                if (first.OperationId != next.OperationId || first.ImageId != next.ImageId || first.DeletedAt != next.DeletedAt ||
                    !first.Before.HasSameRevision(next.Before) || !first.After.HasSameRevision(next.After))
                    throw new InvalidDataException("Historical deletion proof changed.");
            }
        }
        LastDeletionResult = result;
        Status = result.IsComplete ? "Изображение удалено из документа; архивный файл сохранён." :
            "Исход удаления не подтверждён. Проверьте удаление; новые записи заблокированы.";
    }
    private AsyncUiCommand[] ImageWorkflowCommands =>
        [ChooseTargetCommand, OpenTargetCommand, SaveAllCommand, ReplaceImageCommand, DeleteImageCommand, RecoverDeletionCommand,
            ReviewMergeCommand, ReviewDocumentDeleteCommand, ReviewElectronicFormDeleteCommand];
    private void NotifyImageWorkflowCommands()
    { foreach (var command in ImageWorkflowCommands) if (command is not null) ObserveNotification(command.NotifyCanExecuteChanged); }
    private Task JoinImageWorkflowCommandsAsync() => Task.WhenAll(ImageWorkflowCommands.Select(command => command.ExecutionTask));
    private async Task DisposeImageWorkflowCommandsAsync()
    { foreach (var command in ImageWorkflowCommands) await command.DisposeAsync(); }
}
