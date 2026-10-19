using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Bounded display labels; names are UI output only and never logged or treated as authorization facts.</summary>
public sealed record DocumentPropertyLabels(string TypeCaption, string CreatorCaption, string EditorCaption);

/// <summary>Framework-neutral owned selection/navigation port; values return only after actual chooser closure.</summary>
public interface IDocumentPropertySelectionInteraction
{
    /// <summary>Chooses one directory type; does not grant editing rights.</summary>
    Task<LookupEntry?> ChooseTypeAsync(int typeId, CancellationToken token);
    /// <summary>Returns detached editable people only; derived/signed roles remain owned by the property workflow.</summary>
    Task<ImmutableArray<int>?> ChoosePersonsAsync(ImmutableArray<int> currentIds, CancellationToken token);
    /// <summary>Opens a read-only origin-checked rights list and closes it on cancellation.</summary>
    Task ShowRightsAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Opens the document through the normal independently authorized B10 workflow.</summary>
    Task OpenDocumentAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Resolves at most one type and two audit employee names; no whole-directory read or implicit recent-use write.</summary>
    Task<DocumentPropertyLabels> ReadLabelsAsync(DocumentPropertySnapshot original, int typeId, CancellationToken token);
    /// <summary>Shows captured local audit facts until actual closure; false explicitly denotes an unavailable host capability.</summary>
    /// <remarks>Cancellation dismisses the owned card and waits closure. No employee/profile/directory query is authorized by this port.</remarks>
    Task<bool> ShowAuditAsync(DocumentPropertyAuditCard card, CancellationToken token) => Task.FromResult(false);
}

/// <summary>Property editor selection/display commands, retaining their lifetime and state in portable MVVM.</summary>
public sealed partial class DocumentPropertiesViewModel
{
    private bool selecting;
    /// <summary>Framework input parsing failed; an old valid date cannot silently be saved behind invalid text.</summary>
    public bool DateInputError { get; private set; }
    /// <summary>Visible type label with safe identity fallback until its bounded name lookup completes.</summary>
    public string TypeCaption { get; private set; } = "";
    /// <summary>Original creator display label, never an editable audit field.</summary>
    public string CreatorCaption { get; private set; } = "";
    /// <summary>Original editor display label, never an editable audit field.</summary>
    public string EditorCaption { get; private set; } = "";
    /// <summary>Type selector availability.</summary>
    public bool CanEditType => CanEdit(DocumentPropertyFields.Type);
    /// <summary>Custom-name checkbox availability.</summary>
    public bool CanChooseCustomName => CanEdit(DocumentPropertyFields.Name);
    /// <summary>Custom-name input availability, including its explicit checkbox.</summary>
    public bool CanEditName => CanChooseCustomName && UseCustomName;
    /// <summary>Number checkbox availability.</summary>
    public bool CanChooseNoNumber => CanEdit(DocumentPropertyFields.Number);
    /// <summary>Number text availability, excluding an explicit no-number choice.</summary>
    public bool CanEditNumber => CanChooseNoNumber && !NoNumber;
    /// <summary>Date control availability.</summary>
    public bool CanEditDate => CanEdit(DocumentPropertyFields.Date);
    /// <summary>Protection checkbox availability.</summary>
    public bool CanEditProtection => CanEdit(DocumentPropertyFields.Protection);
    /// <summary>Description input availability.</summary>
    public bool CanEditDescription => CanEdit(DocumentPropertyFields.Description);
    /// <summary>One explicit type chooser, with detached input while awaiting the owned window.</summary>
    public AsyncUiCommand ChooseTypeCommand { get; private set; } = null!;
    /// <summary>One explicit editable-person chooser; Cancel leaves the current draft intact.</summary>
    public AsyncUiCommand ChoosePersonsCommand { get; private set; } = null!;
    /// <summary>Read-only rights list; no grant/recipient writes.</summary>
    public AsyncUiCommand ShowRightsCommand { get; private set; } = null!;
    /// <summary>Opens the current document in its separate B10 window.</summary>
    public AsyncUiCommand OpenDocumentCommand { get; private set; } = null!;
    /// <summary>Loads visible type/audit captions without initiating a property save or reading all employees.</summary>
    public AsyncUiCommand LoadLabelsCommand { get; private set; } = null!;
    /// <summary>Opens the original creator's captured local audit facts, without reading a profile or writing metadata.</summary>
    public AsyncUiCommand CreatorCardCommand { get; private set; } = null!;
    /// <summary>Opens the original editor's captured local audit facts, sharing the property's owned selection lifetime.</summary>
    public AsyncUiCommand EditorCardCommand { get; private set; } = null!;

    /// <summary>View reports only date-parser validity; business date/range/confirmation rules remain in Domain/Application.</summary>
    public void SetDateInputError(bool invalid)
    {
        if (!CanEditDate) return; DateInputError = invalid;
        if (invalid) Status = "Введите корректную дату документа."; Changed();
    }
    private void InitializeSelections(IDocumentPropertySelectionInteraction? selection)
    {
        async Task Select(Func<CancellationToken, Task> action, CancellationToken token)
        { selecting = true; Changed(); try { await action(token); } finally { selecting = false; Changed(); } }
        ChooseTypeCommand = new((_, token) => Select(async ct =>
        {
            var choice = await selection!.ChooseTypeAsync(TypeId, ct); ct.ThrowIfCancellationRequested();
            // Input is frozen while this chooser is active; apply through the ordinary guarded setters.
            if (choice is not null)
            { Change(DocumentPropertyFields.Type, x => x with { Values = x.Values with { TypeId = choice.Id } }, selectionCommit: true); TypeCaption = choice.Caption; }
        }, token), logger, _ => selection is not null && CanEditType);
        ChoosePersonsCommand = new((_, token) => Select(async ct =>
        {
            var choice = await selection!.ChoosePersonsAsync(EditablePersonIds, ct); ct.ThrowIfCancellationRequested();
            if (choice is { } ids) Change(DocumentPropertyFields.Persons, x => x with { EditablePersonIds = ids }, selectionCommit: true);
        }, token), logger, _ => selection is not null && CanEdit(DocumentPropertyFields.Persons));
        ShowRightsCommand = new((_, token) => Select(ct => selection!.ShowRightsAsync(Context, DocumentId, ct), token), logger,
            _ => selection is not null && !stopping && !IsBusy && Original is not null);
        OpenDocumentCommand = new((_, token) => selection!.OpenDocumentAsync(Context, DocumentId, token), logger,
            _ => selection is not null && !stopping && !IsBusy && Original is not null);
        LoadLabelsCommand = new((_, token) => Select(async ct =>
        {
            var original = Original!; int capturedType = TypeId;
            var labels = await selection!.ReadLabelsAsync(original, capturedType, ct); ct.ThrowIfCancellationRequested();
            if (ReferenceEquals(original, Original) && TypeId == capturedType)
            { TypeCaption = labels.TypeCaption; CreatorCaption = labels.CreatorCaption; EditorCaption = labels.EditorCaption; }
        }, token), logger, _ => selection is not null && !stopping && !IsBusy && Original is not null);
        AsyncUiCommand Card(bool creator) => new((_, token) => Select(async ct =>
        {
            var original = Original!;
            int employeeId = creator ? original.SavedBy : original.ModifiedBy;
            string caption = creator ? CreatorCaption : EditorCaption;
            var card = new DocumentPropertyAuditCard(DocumentId, employeeId,
                string.IsNullOrWhiteSpace(caption) ? $"#{employeeId}" : caption, creator,
                creator ? original.SavedAt : original.ModifiedAt);
            bool displayed = await selection!.ShowAuditAsync(card, ct); ct.ThrowIfCancellationRequested();
            if (!displayed && !stopping) Status = "Локальная карточка недоступна. Внешний профиль не подключён.";
        }, token), logger, _ => selection is not null && !stopping && !IsBusy && Original is { } original &&
            (creator ? original.SavedBy : original.ModifiedBy) > 0);
        CreatorCardCommand = Card(true); EditorCardCommand = Card(false);
    }
}
