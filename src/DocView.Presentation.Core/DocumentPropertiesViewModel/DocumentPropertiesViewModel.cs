using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Explicit response to a captured property warning; closing a confirmation always means Cancel.</summary>
public enum DocumentPropertyChoice
{
    /// <summary>Cancel this save attempt and preserve input.</summary>
    Cancel,
    /// <summary>Accept this warning for this review only.</summary>
    Accept,
    /// <summary>Return to editing without writing.</summary>
    Edit,
    /// <summary>Explicitly choose no-number and perform a fresh review.</summary>
    NoNumber
}

/// <summary>UI adapter for named confirmations; it receives immutable input, never controls or provider details.</summary>
public interface IDocumentPropertyInteraction
{
    /// <summary>Returns one decision; cancellation must dismiss its owned prompt and stop this attempt.</summary>
    Task<DocumentPropertyChoice> ConfirmAsync(DocumentPropertyReview review, DocumentPropertyIssue issue, CancellationToken token);
}

/// <summary>Observable lifecycle of a property editor; conflict/uncertain states require explicit reconciliation.</summary>
public enum DocumentPropertyEditorState
{
    /// <summary>No authorized baseline has loaded.</summary>
    Empty,
    /// <summary>One cancellable read is active.</summary>
    Loading,
    /// <summary>Viewing an immutable loaded baseline.</summary>
    Viewing,
    /// <summary>Editing a detached draft.</summary>
    Editing,
    /// <summary>Reviewing/confirming one captured draft, with input frozen.</summary>
    Confirming,
    /// <summary>One conditional transaction is active; no other command may write.</summary>
    Saving,
    /// <summary>Concurrent state changed; the original draft remains available.</summary>
    Conflict,
    /// <summary>A save may have committed; never retry until a successful explicit reload.</summary>
    Uncertain,
    /// <summary>Captured authority was revoked; no loaded baseline remains usable.</summary>
    Unavailable,
    /// <summary>Explicit existing-document merge requested; only the separate B13 workflow may perform it.</summary>
    MergeRequested,
    /// <summary>Owner has stopped commands and drained their asynchronous lifetime.</summary>
    Closed
}

/// <summary>Portable B11 MVVM owner for detached requisites, explicit confirmations and atomic-save outcomes.</summary>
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
    /// <summary>Exact source authority captured by the window opener; never silently broadens during an edit.</summary>
    public DocumentReadContext Context { get; }
    /// <summary>Stable document identity for every read/review/write.</summary>
    public int DocumentId { get; }
    /// <summary>Original full revision used by CAS; a conflict never silently replaces it.</summary>
    public DocumentPropertySnapshot? Original { get; private set; }
    /// <summary>Current detached input; immutable reviews capture this value rather than subsequent control values.</summary>
    public DocumentPropertyDraft? Draft { get; private set; }
    /// <summary>Latest evaluated errors/confirmation list, invalidated by any input change.</summary>
    public DocumentPropertyReview? Review { get; private set; }
    /// <summary>Typed B13 request from the visible duplicate chooser; it is not a committed merge or property save.</summary>
    public DocumentPropertyMergeHandoff? PendingMerge { get; private set; }
    /// <summary>Actual last write receipt retained before history registration or subsequent UI state updates.</summary>
    public DocumentPropertyWrite? LastReceipt { get; private set; }
    /// <summary>Lazy bounded name/role/dated-card section; its View requests pages only while visible.</summary>
    public DocumentPropertyPersonsViewModel Persons { get; }
    /// <summary>Current server baseline on conflict; displayed separately from preserved input.</summary>
    public DocumentPropertySnapshot? ConflictingSnapshot { get; private set; }
    /// <summary>Explicit editor phase driving command and field availability.</summary>
    public DocumentPropertyEditorState State { get; private set; } = DocumentPropertyEditorState.Empty;
    /// <summary>One owner operation is active; all independent command buttons share this exclusion.</summary>
    public bool IsBusy => selecting || State is DocumentPropertyEditorState.Loading or DocumentPropertyEditorState.Confirming or DocumentPropertyEditorState.Saving;
    /// <summary>The owning workspace must refresh after an attempted write, including an unknown outcome.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>Safe outcome/error message; document input is never copied to operational logs.</summary>
    public string Status { get; private set; } = "Загрузка реквизитов…";
    /// <summary>Read/explicit reconcile command; no automatic destructive reload of a changed draft.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Enters edit mode while preserving readonly original values.</summary>
    public AsyncUiCommand EditCommand { get; }
    /// <summary>Discards only the local edit; does not issue a database mutation.</summary>
    public AsyncUiCommand CancelEditCommand { get; }
    /// <summary>Captures input, reviews all warnings and executes at most one conditional write.</summary>
    public AsyncUiCommand SaveCommand { get; }
    /// <summary>Field capabilities from the current type facts plus signature/data restrictions.</summary>
    public DocumentPropertyFields EditableFields { get; private set; }
    /// <summary>Document classification input.</summary>
    public int TypeId { get => Draft?.Values.TypeId ?? 0; set => Change(DocumentPropertyFields.Type, x => x with { Values = x.Values with { TypeId = value } }); }
    /// <summary>Original/edited custom name; a readonly name is never cleared by layout construction.</summary>
    public string Name { get => Draft?.Values.Name ?? ""; set => Change(DocumentPropertyFields.Name, x => x with { Values = x.Values with { Name = value } }); }
    /// <summary>Optional custom-name checkbox, distinct from persisted metadata.</summary>
    public bool UseCustomName { get => Draft?.UseCustomName ?? false; set => Change(DocumentPropertyFields.Name, x => x with { UseCustomName = value }); }
    /// <summary>Raw number preserved until original server normalization.</summary>
    public string Number { get => Draft?.Values.Number ?? ""; set => Change(DocumentPropertyFields.Number, x => x with { Values = x.Values with { Number = value } }); }
    /// <summary>Explicit no-number choice; the actual save candidate stores an empty number.</summary>
    public bool NoNumber { get => Draft?.NoNumber ?? false; set => Change(DocumentPropertyFields.Number, x => x with { NoNumber = value, Values = value ? x.Values with { Number = "" } : x.Values }); }
    /// <summary>Nullable business date, independent of framework DatePicker types.</summary>
    public DateOnly? Date { get => Draft?.Values.Date; set => Change(DocumentPropertyFields.Date, x => x with { Values = x.Values with { Date = value } }); }
    /// <summary>Protection against inherited link access.</summary>
    public bool Protected { get => Draft?.Values.Protected ?? false; set => Change(DocumentPropertyFields.Protection, x => x with { Values = x.Values with { Protected = value } }); }
    /// <summary>Description remains editable when signatures lock other requisites.</summary>
    public string Description { get => Draft?.Values.Description ?? ""; set => Change(DocumentPropertyFields.Description, x => x with { Values = x.Values with { Description = value } }); }
    /// <summary>Detached explicit people, excluding derived/signed rows; setters never alter their preserved roles.</summary>
    public ImmutableArray<int> EditablePersonIds => Draft?.EditablePersonIds ?? [];
    /// <summary>Retained roles/signature-protected people shown separately from editable selections.</summary>
    public IReadOnlyList<DocumentPropertyPerson> RetainedPersons => Original?.Persons.Where(x => x.Position != 0 || x.SignatureProtected).ToArray() ?? [];
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Creates commands but performs no I/O; the owning View explicitly starts LoadCommand.</summary>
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

    /// <summary>Applies a detached bounded picker result; derived/signed selections remain immutable.</summary>
    public void SelectPersons(ImmutableArray<int> ids) => Change(DocumentPropertyFields.Persons, x => x with { EditablePersonIds = ids });
    /// <summary>Allows a View to bind each field's editability without copying business rules into control events.</summary>
    public bool CanEdit(DocumentPropertyFields field) => !stopping && !selecting && State == DocumentPropertyEditorState.Editing && (EditableFields & field) == field;

    private void Change(DocumentPropertyFields field, Func<DocumentPropertyDraft, DocumentPropertyDraft> change, bool selectionCommit = false)
    {
        bool ownedSelection = selectionCommit && selecting && !stopping && State == DocumentPropertyEditorState.Editing && (EditableFields & field) == field;
        if ((!CanEdit(field) && !ownedSelection) || Draft is null) return;
        Draft = change(Draft); Review = null;
        if (field == DocumentPropertyFields.Date) DateInputError = false;
        if (field == DocumentPropertyFields.Type) TypeCaption = $"#{TypeId}";
        if (field is DocumentPropertyFields.Persons or DocumentPropertyFields.Date) Persons.Invalidate();
        // A newly selected type requires a server fact read at review; allow its name draft provisionally,
        // while independent signature/origin restrictions still protect original readonly fields.
        if (field == DocumentPropertyFields.Type && Original is { } original)
            EditableFields = DocumentPropertyRules.EditableFields(original, new(TypeId, true, false, true));
        Changed();
    }

    /// <summary>Loads exact-origin baseline and current field facts; failure cannot enable editing an unconfirmed revision.</summary>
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

    /// <summary>Owns captured review, sequential prompts and exactly one write; NoNumber restarts review without writing.</summary>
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
    /// <summary>Stops prompt/I/O commands, observes every completion and records uncertain shutdown writes before owner resources disappear.</summary>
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
