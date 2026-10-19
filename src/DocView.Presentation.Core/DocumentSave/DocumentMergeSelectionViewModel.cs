using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Принадлежащее владельцу явное подтверждение конфликтов объединения; только согласие возвращает true, отказ, отмена и закрытие окна — нет.</summary>
/// <remarks>Platform adapter honors caller cancellation/deadline and returns after actual prompt close.
/// It performs no SQL, property save, transfer or file mutation.</remarks>
public interface IDocumentMergeChoiceInteraction
{
    /// <summary>Подтверждает именно эти зафиксированные исходные конфликты или возвращает false без изменения ввода.</summary>
    Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token);
}

/// <summary>Принятый неизменяемый выбор пользователя; отдельное выполнение должно повторно проверить зафиксированные данные, полный состав и исходные серверные возможности.</summary>
public sealed record DocumentMergeSelection(DocumentMergeFacts First, DocumentMergeFacts Second, DocumentMergePlan Plan)
{
    /// <summary>Не допускает случайного попадания закрытых метаданных и описания в диагностику.</summary>
    public override string ToString() => nameof(DocumentMergeSelection);
}

/// <summary>Переносимый выбор удаляемого документа, описания и конфликтов по правилам прежней системы без базы данных и выполнения объединения.</summary>
/// <remarks>Source automatic signed/EForm preference and first removed radio default are preserved. The model
/// returns only an input intent; Accepted never means successful merge or complete transfer preview. Composition
/// must not call unavailable master or write properties from this selection. One owned two-minute confirmation
/// task; close cancels/joins it. DIV-126 keeps Cancel/No/timeout in the unchanged choice state.</remarks>
public sealed class DocumentMergeSelectionViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentMergeFacts first, second;
    private readonly IDocumentMergeChoiceInteraction interaction;
    private readonly ILogger logger;
    private readonly string? firstDescriptionInput;
    private int? removed;
    private string? description;
    private CancellationTokenSource? active;
    private Task? shutdown;
    private bool closing;

    /// <summary>Фиксирует исходные состояния и начальный исходный выбор без ввода-вывода и чтения неизвестных метаданных передачи.</summary>
    public DocumentMergeSelectionViewModel(DocumentMergeFacts first, DocumentMergeFacts second,
        IDocumentMergeChoiceInteraction interaction, ILogger<DocumentMergeSelectionViewModel> logger, string? firstDescriptionInput = null)
    {
        this.first = first ?? throw new ArgumentNullException(nameof(first)); this.second = second ?? throw new ArgumentNullException(nameof(second));
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction)); this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.firstDescriptionInput = firstDescriptionInput;
        Candidate = DocumentMergeRules.Review(first, second, firstDescriptionInput: firstDescriptionInput);
        Status = Describe(Candidate.Issue);
        ApproveCommand = new((_, ct) => ApproveAsync(ct), logger, _ => CanEdit && Candidate.Issue == DocumentArchiveMutationIssue.None);
        ApproveCommand.PropertyChanged += CommandChanged;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Текущий отдельный выбор; проблема или предупреждения не подразумевают текущего разрешения сервера.</summary>
    public DocumentMergePlan Candidate { get; private set; }
    /// <summary>Только принятое неизменяемое намерение пользователя, а не сохранённое подтверждение объединения или полный состав передачи.</summary>
    public DocumentMergeSelection? Selection { get; private set; }
    /// <summary>Исходный выбор можно менять только в покое до принятия выбора или закрытия владельца.</summary>
    public bool CanEdit => !closing && Selection is null && !ApproveCommand.IsRunning;
    /// <summary>Безопасное краткое состояние; исходные подписи и описание остаются закрытыми данными представления.</summary>
    public string Status { get; private set; } = "Выберите удаляемый документ и описание.";
    /// <summary>Владеет точным подтверждением конфликтов и публикует намерение ввода без выполнения изменения.</summary>
    public AsyncUiCommand ApproveCommand { get; }

    /// <summary>Меняет только переключатель удаляемого документа; автоматически определённый сохраняемый источник нельзя переопределить.</summary>
    public void ChooseRemoved(int documentId)
    {
        if (!CanEdit || !Candidate.RequiresRemovedChoice) return;
        if (documentId != first.Properties.DocumentId && documentId != second.Properties.DocumentId) throw new ArgumentOutOfRangeException(nameof(documentId));
        removed = documentId; Refresh();
    }
    /// <summary>Фиксирует явный вариант исходного описания без конкатенации, удаления пробелов и усечения.</summary>
    public void ChooseDescription(string value)
    { ArgumentNullException.ThrowIfNull(value); if (!CanEdit) return; description = value; Refresh(); }
    /// <summary>Восстанавливает связанный исторический выбор для показа восстановления без запросов и выдачи полномочий на изменение.</summary>
    public void RestoreHistoricalSelection(DocumentMergePlan plan)
    {
        if (!CanEdit) throw new InvalidOperationException("Merge choice already submitted.");
        var original = DocumentMergeRules.Review(first, second, plan.RemovedDocumentId, plan.Description);
        if (original.Issue != DocumentArchiveMutationIssue.None || original.SurvivingDocumentId != plan.SurvivingDocumentId ||
            original.RemovedDocumentId != plan.RemovedDocumentId || original.Description != plan.Description || !original.Warnings.SequenceEqual(plan.Warnings))
            throw new ArgumentException("Historical merge choice does not match captures.");
        Candidate = plan; Selection = new(first, second, plan); Status = "Сохранён исходный выбор. Доступна только проверка исхода."; Changed();
    }
    /// <summary>Запрашивает согласованную отмену; владелец всё равно наблюдает закрытие запроса и команды.</summary>
    public void CancelCurrent() => active?.Cancel();

    private void Refresh()
    { Candidate = DocumentMergeRules.Review(first, second, removed, description, firstDescriptionInput); Status = Describe(Candidate.Issue); Changed(); }

    private static string Describe(DocumentArchiveMutationIssue issue) => issue switch
    {
        DocumentArchiveMutationIssue.BothSigned => "Оба документа подписаны. Объединение недоступно.",
        DocumentArchiveMutationIssue.Denied => "Нет прав для объединения документов.",
        DocumentArchiveMutationIssue.DescriptionRequired => "Выберите описание документа.",
        DocumentArchiveMutationIssue.DescriptionTooLong => "Сократите описание документа.",
        _ => "Проверьте выбор удаляемого документа."
    };

    /// <summary>Однократно подтверждает неизменяемые предупреждения; отказ, отмена и истечение времени сохраняют выбор и не публикуют принятое намерение.</summary>
    private async Task ApproveAsync(CancellationToken token)
    {
        var captured = Candidate;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        try
        {
            if (!captured.Warnings.IsEmpty && !await interaction.ConfirmAsync(captured.Warnings, request.Token))
            { Status = "Выбор объединения отменён."; return; }
            request.Token.ThrowIfCancellationRequested();
            Selection = new(first, second, captured); Status = "Выбор принят. Объединение ещё не выполнено.";
        }
        catch (OperationCanceledException) { Status = "Выбор объединения отменён."; }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Merge choice confirmation failed with {ExceptionType}", error.GetType().Name); } catch { }
            Status = "Не удалось подтвердить выбор объединения.";
        }
        finally { active = null; Changed(); }
    }
    private void Changed()
    { ApproveCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();

    /// <summary>Публикует одно наблюдение отмены и завершения с поддержкой повторного входа; неизменяемые исходные документы остаются нетронутыми.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainObservedAsync(completion); return new(shutdown);
    }
    private async Task DrainObservedAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true; active?.Cancel(); await ApproveCommand.DisposeAsync();
            ApproveCommand.PropertyChanged -= CommandChanged; Changed(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
