using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Owned routing for source AddEForm/AddDocData and explicit child-form handoffs; server persistence belongs to B13.</summary>
internal sealed partial class MainWindow
{
    private readonly Func<ElectronicFormEntryRequest, Window, ElectronicFormWorkflowWindow>? formWorkflowFactory;
    private int? previousFormTypeId;
    private ElectronicFormDirection previousFormDirection;
    private async Task OpenFormWorkflowAsync(ElectronicFormEntryKind kind)
    {
        if (closing || formWorkflowFactory is null || workWindow is not null || catalogDialog is not null ||
            (kind != ElectronicFormEntryKind.New && !shell.CanOpenDocumentProperties)) return;
        DocumentLinkScope? source = kind == ElectronicFormEntryKind.New ? null : workspace.ReadContext is { } context && workspace.Details is { } details ? new(context, details.DocumentId) : null;
        if (kind != ElectronicFormEntryKind.New && source is null) return;
        var request = new ElectronicFormEntryRequest(kind, source, model.Preview,
            workspace.Catalog.Preferences?.CurrentOrganizationId, previousFormTypeId, previousFormDirection);
        var window = formWorkflowFactory(request, this); workWindow = window; UpdateState();
        try { await window.ShowOwnedAsync(); }
        finally
        {
            await window.CloseOwnedAsync();
            if (kind == ElectronicFormEntryKind.New) { previousFormTypeId = window.SelectedTypeId; previousFormDirection = window.Direction; }
            if (ReferenceEquals(workWindow, window)) workWindow = null;
            if (!closing) { if (source is not null) PublishDocumentMutation(source.DocumentId); UpdateState(); }
        }
    }
}

/// <summary>Source form entry points; no entry implies a new persisted document or placeholder ID.</summary>
internal enum ElectronicFormEntryKind { Existing, New, Child }
/// <summary>Captured chooser/editor context and session preferences; names and controls are not authorization.</summary>
internal sealed record ElectronicFormEntryRequest(ElectronicFormEntryKind Kind, DocumentLinkScope? Scope, PreviewViewModel? Preview,
    int? CurrentPersonId, int? PreviousTypeId, ElectronicFormDirection PreviousDirection, bool IsMainWindow = true);
