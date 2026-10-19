using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Явный ответ на зафиксированное предупреждение о свойствах; закрытие подтверждения всегда означает отмену.</summary>
public enum DocumentPropertyChoice
{
    /// <summary>Отменить эту попытку сохранения и сохранить введённые данные.</summary>
    Cancel,
    /// <summary>Принять предупреждение только для этой проверки.</summary>
    Accept,
    /// <summary>Вернуться к редактированию без записи.</summary>
    Edit,
    /// <summary>Явно выбрать отсутствие номера и выполнить новую проверку.</summary>
    NoNumber
}

/// <summary>Адаптер интерфейса для именованных подтверждений; получает неизменяемые данные, а не элементы управления или сведения поставщика.</summary>
public interface IDocumentPropertyInteraction
{
    /// <summary>Возвращает одно решение; отмена должна закрыть принадлежащий ему запрос и остановить попытку.</summary>
    Task<DocumentPropertyChoice> ConfirmAsync(DocumentPropertyReview review, DocumentPropertyIssue issue, CancellationToken token);
}

/// <summary>Наблюдаемый жизненный цикл редактора свойств; конфликт и неизвестный исход требуют явной сверки.</summary>
public enum DocumentPropertyEditorState
{
    /// <summary>Исходные данные с подтверждённым доступом ещё не загружены.</summary>
    Empty,
    /// <summary>Выполняется одно отменяемое чтение.</summary>
    Loading,
    /// <summary>Просмотр неизменяемых загруженных исходных данных.</summary>
    Viewing,
    /// <summary>Редактирование независимого черновика.</summary>
    Editing,
    /// <summary>Проверка и подтверждение одного зафиксированного черновика с блокировкой ввода.</summary>
    Confirming,
    /// <summary>Выполняется одна условная транзакция; другим командам запись запрещена.</summary>
    Saving,
    /// <summary>Параллельное изменение состояния; исходный черновик сохранён.</summary>
    Conflict,
    /// <summary>Сохранение могло завершиться записью; повтор запрещён до успешной явной перезагрузки.</summary>
    Uncertain,
    /// <summary>Зафиксированные полномочия отозваны; загруженные исходные данные более недоступны для использования.</summary>
    Unavailable,
    /// <summary>Запрошено явное объединение с существующим документом; выполнить его может только отдельный процесс объединения.</summary>
    MergeRequested,
    /// <summary>Владелец прекратил приём команд и дождался завершения их асинхронной работы.</summary>
    Closed
}

/// <summary>Независимый от среды владелец MVVM для отдельных реквизитов, явных подтверждений и результатов атомарного сохранения.</summary>
/// <remarks>Created for one captured document/origin and called on its presentation context. All commands freeze
/// input before their first await and share state-based exclusion; duplicates join AsyncUiCommand's owned task.
/// No timers, WPF types, SQL or async-void workflow. View owns prompts and awaits disposal before closing.
/// Cancel-edit never writes; close during a write is recorded as reconciliation-required rather than rollback.
/// Stage logic/visual/test acceptance is tracked separately in the B11 assignment.</remarks>
public sealed partial class DocumentPropertiesViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentPropertyService service;
    private readonly IDocumentPropertyInteraction interaction;
    private readonly ILogger logger;
    private readonly WorkHistoryViewModel history;
    private readonly SimilarDocumentService similar;
    private readonly IDocumentSimilarityInteraction similarityInteraction;
    private readonly AsyncUiCommand[] commands;
    private Task? disposal;
    private bool stopping;
    /// <summary>Точные полномочия источника, зафиксированные при открытии окна; во время правки они не расширяются неявно.</summary>
    public DocumentReadContext Context { get; }
    /// <summary>Постоянный идентификатор документа для каждого чтения, проверки и записи.</summary>
    public int DocumentId { get; }
    /// <summary>Исходная полная версия для сравнения с последующей заменой; конфликт не подменяет её неявно.</summary>
    public DocumentPropertySnapshot? Original { get; private set; }
    /// <summary>Текущий независимый ввод; неизменяемые проверки фиксируют это значение, а не последующие значения элементов управления.</summary>
    public DocumentPropertyDraft? Draft { get; private set; }
    /// <summary>Последний рассчитанный список ошибок и подтверждений, сбрасываемый при любом изменении ввода.</summary>
    public DocumentPropertyReview? Review { get; private set; }
    /// <summary>Типизированный запрос видимого выбора дубликата; не означает выполненного объединения или сохранения свойств.</summary>
    public DocumentPropertyMergeHandoff? PendingMerge { get; private set; }
    /// <summary>Фактическое подтверждение последней записи, сохранённое до регистрации истории и последующих изменений состояния интерфейса.</summary>
    public DocumentPropertyWrite? LastReceipt { get; private set; }
    /// <summary>Ограниченный раздел имени, роли и карточек с датами с отложенной загрузкой; представление запрашивает страницы только при его видимости.</summary>
    public DocumentPropertyPersonsViewModel Persons { get; }
    /// <summary>Текущие серверные исходные данные при конфликте; отображаются отдельно от сохранённого ввода.</summary>
    public DocumentPropertySnapshot? ConflictingSnapshot { get; private set; }
    /// <summary>Явная стадия редактора, определяющая доступность команд и полей.</summary>
    public DocumentPropertyEditorState State { get; private set; } = DocumentPropertyEditorState.Empty;
    /// <summary>Выполняется одна операция владельца; все независимые кнопки команд подчиняются этому взаимному исключению.</summary>
    public bool IsBusy => selecting || State is DocumentPropertyEditorState.Loading or DocumentPropertyEditorState.Confirming or DocumentPropertyEditorState.Saving;
    /// <summary>Рабочая область владельца должна обновиться после попытки записи, в том числе с неизвестным исходом.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>Безопасное сообщение результата или ошибки; ввод документа никогда не копируется в рабочие журналы.</summary>
    public string Status { get; private set; } = "Загрузка реквизитов…";
    /// <summary>Команда чтения и явной сверки; автоматическая перезагрузка с потерей изменённого черновика запрещена.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Включает редактирование, сохраняя исходные значения только для чтения.</summary>
    public AsyncUiCommand EditCommand { get; }
    /// <summary>Отбрасывает только локальную правку; не изменяет базу данных.</summary>
    public AsyncUiCommand CancelEditCommand { get; }
    /// <summary>Фиксирует ввод, проверяет все предупреждения и выполняет не более одной условной записи.</summary>
    public AsyncUiCommand SaveCommand { get; }
    /// <summary>Доступность полей по текущим сведениям о типе и ограничениям подписей и данных.</summary>
    public DocumentPropertyFields EditableFields { get; private set; }
    /// <summary>Ввод классификации документа.</summary>
    public int TypeId { get => Draft?.Values.TypeId ?? 0; set => Change(DocumentPropertyFields.Type, x => x with { Values = x.Values with { TypeId = value } }); }
    /// <summary>Исходное или изменённое пользовательское имя; построение разметки не очищает имя только для чтения.</summary>
    public string Name { get => Draft?.Values.Name ?? ""; set => Change(DocumentPropertyFields.Name, x => x with { Values = x.Values with { Name = value } }); }
    /// <summary>Необязательный флажок пользовательского имени, отдельный от сохранённых метаданных.</summary>
    public bool UseCustomName { get => Draft?.UseCustomName ?? false; set => Change(DocumentPropertyFields.Name, x => x with { UseCustomName = value }); }
    /// <summary>Исходный номер, сохраняемый до штатной серверной нормализации.</summary>
    public string Number { get => Draft?.Values.Number ?? ""; set => Change(DocumentPropertyFields.Number, x => x with { Values = x.Values with { Number = value } }); }
    /// <summary>Явный выбор отсутствия номера; сохраняемый кандидат содержит пустой номер.</summary>
    public bool NoNumber { get => Draft?.NoNumber ?? false; set => Change(DocumentPropertyFields.Number, x => x with { NoNumber = value, Values = value ? x.Values with { Number = "" } : x.Values }); }
    /// <summary>Необязательная деловая дата, независимая от типов DatePicker среды.</summary>
    public DateOnly? Date { get => Draft?.Values.Date; set => Change(DocumentPropertyFields.Date, x => x with { Values = x.Values with { Date = value } }); }
    /// <summary>Защита от унаследованного доступа по связям.</summary>
    public bool Protected { get => Draft?.Values.Protected ?? false; set => Change(DocumentPropertyFields.Protection, x => x with { Values = x.Values with { Protected = value } }); }
    /// <summary>Описание остаётся доступным для правки, когда подписи блокируют другие реквизиты.</summary>
    public string Description { get => Draft?.Values.Description ?? ""; set => Change(DocumentPropertyFields.Description, x => x with { Values = x.Values with { Description = value } }); }
    /// <summary>Независимые явно выбранные лица, без производных и подписанных строк; методы установки не меняют сохранённые роли.</summary>
    public ImmutableArray<int> EditablePersonIds => Draft?.EditablePersonIds ?? [];
    /// <summary>Сохранённые роли и защищённые подписями лица, показанные отдельно от редактируемого выбора.</summary>
    public IReadOnlyList<DocumentPropertyPerson> RetainedPersons => Original?.Persons.Where(x => x.Position != 0 || x.SignatureProtected).ToArray() ?? [];
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Создаёт команды без ввода-вывода; представление владельца явно запускает LoadCommand.</summary>
    public DocumentPropertiesViewModel(DocumentPropertyService service, IDocumentPropertyInteraction interaction,
        DocumentReadContext context, int documentId, ILogger<DocumentPropertiesViewModel> logger,
        WorkHistoryViewModel history, SimilarDocumentService similar, IDocumentSimilarityInteraction similarityInteraction,
        DocumentPropertyPersonsService persons, IDocumentPropertySelectionInteraction? selection = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        this.service = service; this.interaction = interaction; this.logger = logger; Context = context; DocumentId = documentId;
        this.history = history; this.similar = similar; this.similarityInteraction = similarityInteraction;
        Persons = new(persons, context, documentId, logger);
        LoadCommand = new((_, token) => LoadAsync(token), logger, _ => !stopping && !IsBusy,
            () => { if (!stopping) { State = DocumentPropertyEditorState.Empty; Status = "Не удалось загрузить реквизиты."; Changed(); } });
        EditCommand = new((_, _) => { State = DocumentPropertyEditorState.Editing; Status = "Измените реквизиты и нажмите Сохранить."; Changed(); return Task.CompletedTask; },
            logger, _ => !stopping && !IsBusy && State == DocumentPropertyEditorState.Viewing && EditableFields != DocumentPropertyFields.None);
        CancelEditCommand = new((_, _) => { if (Original is { } original) Install(original); Status = "Изменения отменены."; Changed(); return Task.CompletedTask; },
            logger, _ => !stopping && !IsBusy && State == DocumentPropertyEditorState.Editing);
        SaveCommand = new((_, token) => SaveAsync(token), logger, _ => !stopping && !IsBusy && !DateInputError && State == DocumentPropertyEditorState.Editing && !history.IsBusy && !history.IsUncertain,
            () => { if (!stopping) { if (State == DocumentPropertyEditorState.Saving) State = DocumentPropertyEditorState.Uncertain; else if (State == DocumentPropertyEditorState.Confirming) State = DocumentPropertyEditorState.Editing; Status = State == DocumentPropertyEditorState.Uncertain ? "Проверьте состояние документа перед повторной записью." : "Не удалось завершить действие. Введённые значения сохранены."; Changed(); } });
        InitializeSelections(selection);
        commands = [LoadCommand, EditCommand, CancelEditCommand, SaveCommand, ChooseTypeCommand, ChoosePersonsCommand, ShowRightsCommand, OpenDocumentCommand, LoadLabelsCommand, CreatorCardCommand, EditorCardCommand];
        history.PropertyChanged += HistoryChanged;
    }

    /// <summary>Применяет независимый ограниченный результат выбора; производные и подписанные выбранные записи остаются неизменными.</summary>
    public void SelectPersons(ImmutableArray<int> ids) => Change(DocumentPropertyFields.Persons, x => x with { EditablePersonIds = ids });
    /// <summary>Позволяет представлению привязать доступность правки каждого поля без копирования деловых правил в события элементов управления.</summary>
    public bool CanEdit(DocumentPropertyFields field) => !stopping && !selecting && State == DocumentPropertyEditorState.Editing && (EditableFields & field) == field;

    private void Change(DocumentPropertyFields field, Func<DocumentPropertyDraft, DocumentPropertyDraft> change, bool selectionCommit = false)
    {
        bool ownedSelection = selectionCommit && selecting && !stopping && State == DocumentPropertyEditorState.Editing && (EditableFields & field) == field;
        if ((!CanEdit(field) && !ownedSelection) || Draft is null) return;
        Draft = change(Draft); Review = null;
        if (field == DocumentPropertyFields.Date) DateInputError = false;
        if (field == DocumentPropertyFields.Type) TypeCaption = $"#{TypeId}";
        if (field is DocumentPropertyFields.Persons or DocumentPropertyFields.Date) Persons.Invalidate();
        // Новый выбранный тип требует серверного чтения сведений при проверке; предварительно разрешаем черновик имени,
        // пока независимые ограничения подписи и происхождения защищают исходные поля только для чтения.
        if (field == DocumentPropertyFields.Type && Original is { } original)
            EditableFields = DocumentPropertyRules.EditableFields(original, new(TypeId, true, false, true));
        Changed();
    }

    /// <summary>Загружает исходные данные точного источника и текущие сведения о полях; ошибка не разрешает правку неподтверждённой версии.</summary>
    private async Task LoadAsync(CancellationToken token)
    {
        State = DocumentPropertyEditorState.Loading; Status = "Загрузка реквизитов…"; Changed();
        try
        {
            var original = await service.ReadAsync(Context, DocumentId, token);
            if (original is null) { Unavailable(); return; }
            var draft = CreateDraft(original); var review = await service.ReviewAsync(Context, original, draft, token);
            if (review is null) { Unavailable(); return; }
            Install(original); Review = review; EditableFields = review.Validation.EditableFields; Status = "Реквизиты документа.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { if (!stopping) { State = DocumentPropertyEditorState.Empty; Status = "Загрузка отменена."; } }
        catch (DocumentPropertyException error) { State = DocumentPropertyEditorState.Empty; Status = error.Message; }
        finally { Changed(); }
    }

    /// <summary>Управляет зафиксированной проверкой, последовательными запросами и ровно одной записью; NoNumber запускает проверку заново без записи.</summary>
    private async Task SaveAsync(CancellationToken token)
    {
        using var reservation = history.TryBeginDocumentAction();
        if (reservation is null) { Status = "История занята или требует проверки. Запись не начата."; Changed(); return; }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, reservation.Token); token = linked.Token;
        var original = Original!; var draft = Draft!; bool attemptedWrite = false;
        State = DocumentPropertyEditorState.Confirming; Changed();
        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var review = await service.ReviewAsync(Context, original, draft, token);
                if (review is null) { Unavailable(); return; }
                Review = review; EditableFields = review.Validation.EditableFields;
                if (!review.Validation.IsValid) { ReturnToEdit(string.Join(" ", review.Validation.Errors.Select(Message))); return; }
                await using (var similarView = new SimilarDocumentsViewModel(similar, review, logger, token))
                {
                    await similarView.LoadCommand.ExecuteAsync(); token.ThrowIfCancellationRequested();
                    if (!similarView.Loaded) { ReturnToEdit(similarView.Status); return; }
                    if (!similarView.Page!.Items.IsEmpty)
                    {
                        var decision = await similarityInteraction.ChooseAsync(similarView, token); token.ThrowIfCancellationRequested();
                        if (!similarView.Accepts(decision) || decision.Choice == SimilarDocumentChoice.Cancel)
                        { ReturnToEdit("Сохранение отменено. Введённые значения сохранены в диалоге."); return; }
                        if (decision.Choice == SimilarDocumentChoice.Merge)
                        {
                            PendingMerge = new(review, decision.TargetDocumentId!.Value); State = DocumentPropertyEditorState.MergeRequested;
                            Status = "Выбрано объединение документов. Реквизиты ещё не сохранены."; return;
                        }
                    }
                }
                var accepted = ImmutableArray.CreateBuilder<DocumentPropertyIssue>(); bool restart = false;
                foreach (var issue in review.Validation.Confirmations)
                {
                    token.ThrowIfCancellationRequested(); var choice = await interaction.ConfirmAsync(review, issue, token);
                    token.ThrowIfCancellationRequested();
                    if (choice == DocumentPropertyChoice.NoNumber && issue is DocumentPropertyIssue.MissingNumber or DocumentPropertyIssue.NumberWithoutDigits)
                    { Draft = draft = draft with { NoNumber = true }; Review = null; restart = true; break; }
                    if (choice != DocumentPropertyChoice.Accept || issue == DocumentPropertyIssue.MissingNumber)
                    { ReturnToEdit("Сохранение отменено. Введённые значения сохранены в диалоге."); return; }
                    accepted.Add(issue);
                }
                if (restart) continue;
                State = DocumentPropertyEditorState.Saving; attemptedWrite = true; LastReceipt = null; NeedsRefresh = true; Changed();
                var receipt = await service.SaveAsync(review, accepted.ToImmutable(), token);
                LastReceipt = receipt;
                if (receipt.Outcome == DocumentPropertyWriteOutcome.Saved) reservation.RecordProperties(Context, original, receipt);
                switch (receipt.Outcome)
                {
                    case DocumentPropertyWriteOutcome.Saved:
                    case DocumentPropertyWriteOutcome.Unchanged:
                        Install(receipt.Snapshot!); Review = null; Status = receipt.Outcome == DocumentPropertyWriteOutcome.Saved ? "Реквизиты сохранены." : "Изменений нет."; break;
                    case DocumentPropertyWriteOutcome.Conflict:
                        ConflictingSnapshot = receipt.Snapshot; State = DocumentPropertyEditorState.Conflict;
                        Status = "Документ изменён другим действием. Ваш ввод сохранён; перечитайте реквизиты перед новой записью."; break;
                    case DocumentPropertyWriteOutcome.Denied: Unavailable(); break;
                    case DocumentPropertyWriteOutcome.ReviewRequired:
                        Review = receipt.Review; ReturnToEdit("Условия изменились. Проверьте реквизиты и подтвердите сохранение повторно."); break;
                    default: throw new InvalidDataException("Unknown property write result.");
                }
                return;
            }
            ReturnToEdit("Проверьте выбор «Без номера» и повторите сохранение.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { if (attemptedWrite) reservation.MarkUncertain(); State = attemptedWrite ? DocumentPropertyEditorState.Uncertain : DocumentPropertyEditorState.Editing; Status = attemptedWrite ? "Состояние записи требует проверки." : "Сохранение отменено."; }
        catch (DocumentPropertyException error)
        {
            if (error.MayHaveCommitted) reservation.MarkUncertain();
            State = error.MayHaveCommitted ? DocumentPropertyEditorState.Uncertain : DocumentPropertyEditorState.Editing;
            Status = error.ConfirmedSteps.HasFlag(DocumentPropertyConfirmedSteps.Metadata) ?
                "Реквизиты записаны. Сохранение лиц не подтверждено. Обновите данные перед повторным действием." : error.Message;
        }
        catch
        {
            bool confirmed = LastReceipt?.Outcome is DocumentPropertyWriteOutcome.Saved or DocumentPropertyWriteOutcome.Unchanged;
            if (attemptedWrite && !confirmed) { reservation.MarkUncertain(); State = DocumentPropertyEditorState.Uncertain; }
            else State = confirmed ? DocumentPropertyEditorState.Viewing : DocumentPropertyEditorState.Editing;
            throw;
        }
        finally { Changed(); }
    }

    private static DocumentPropertyDraft CreateDraft(DocumentPropertySnapshot original)
    {
        var retained = original.Persons.Where(x => x.Position != 0 || x.SignatureProtected).Select(x => x.PersonId).ToHashSet();
        return new(original.Values, original.Values.Name.Length > 0, original.Values.Number.Length == 0,
            original.Persons.Where(x => x.Position == 0 && !retained.Contains(x.PersonId)).Select(x => x.PersonId).Distinct().Order().ToImmutableArray());
    }
    private void Install(DocumentPropertySnapshot snapshot)
    {
        Persons.Invalidate(); Original = snapshot; Draft = CreateDraft(snapshot); Review = null; ConflictingSnapshot = null; PendingMerge = null;
        DateInputError = false; TypeCaption = $"#{snapshot.Values.TypeId}"; CreatorCaption = $"#{snapshot.SavedBy}"; EditorCaption = $"#{snapshot.ModifiedBy}";
        EditableFields = DocumentPropertyRules.EditableFields(snapshot, new(snapshot.Values.TypeId, snapshot.HasCustomName, false, true));
        State = DocumentPropertyEditorState.Viewing;
    }
    private void Unavailable()
    {
        Persons.Invalidate(); Original = null; Draft = null; Review = null; ConflictingSnapshot = null; PendingMerge = null; EditableFields = DocumentPropertyFields.None;
        TypeCaption = CreatorCaption = EditorCaption = ""; DateInputError = false;
        State = DocumentPropertyEditorState.Unavailable; Status = "Документ или права этого источника недоступны. Запись не выполнена.";
    }
    private void ReturnToEdit(string message) { State = DocumentPropertyEditorState.Editing; Status = message; }
    private static string Message(DocumentPropertyIssue issue) => issue switch
    {
        DocumentPropertyIssue.InvalidType => "Выберите доступный тип документа.",
        DocumentPropertyIssue.FieldTooLong => "Превышена длина названия, номера или описания.",
        DocumentPropertyIssue.InvalidDate => "Недопустимая дата документа.",
        DocumentPropertyIssue.ReadOnlyChanged => "Поле только для чтения изменено.",
        DocumentPropertyIssue.MissingPersons => "Укажите хотя бы одно лицо.",
        DocumentPropertyIssue.InvalidPersons => "Проверьте доступность и состав выбранных лиц.",
        _ => "Проверьте реквизиты документа."
    };
    private void Changed()
    {
        if (stopping) return;
        PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged();
    }
    private void HistoryChanged(object? sender, PropertyChangedEventArgs args) { if (!stopping) SaveCommand.NotifyCanExecuteChanged(); }
    /// <summary>Останавливает запросы подтверждения и команды ввода-вывода, наблюдает каждое завершение и фиксирует записи с неизвестным исходом до освобождения ресурсов владельца.</summary>
    public ValueTask DisposeAsync()
    {
        if (disposal is not null) return new(disposal);
        stopping = true; history.PropertyChanged -= HistoryChanged; var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); disposal = completion.Task;
        _ = StopAsync(completion); return new(disposal);
    }
    private async Task StopAsync(TaskCompletionSource completion)
    {
        try
        {
            await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask()));
            await Persons.DisposeAsync();
            if (State == DocumentPropertyEditorState.Uncertain) logger.LogWarning("Property window closed with unconfirmed write; document {DocumentId}", DocumentId);
            State = DocumentPropertyEditorState.Closed; PropertyChanged = null; completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
