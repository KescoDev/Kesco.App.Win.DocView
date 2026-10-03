using System.Windows;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Owned property-window routing; portable shell/editor state owns capability, validation and history.</summary>
internal sealed partial class MainWindow
{
    private readonly Func<DocumentReadContext, int, Window, DocumentPropertiesWindow>? propertiesWindowFactory;
    /// <summary>Captures a single exact-origin card, waits actual editor closure, then refreshes attempted write outcomes.</summary>
    private async Task OpenPropertiesAsync()
    {
        if (closing || !shell.CanOpenDocumentProperties || propertiesWindowFactory is null ||
            workspace.Details is not { } details || workspace.ReadContext is not { } context) return;
        var window = propertiesWindowFactory(context, details.DocumentId, this); workWindow = window; UpdateState();
        try
        {
            var result = await window.ShowOwnedAsync();
            if (closing) return;
            // Refresh is performed only after releasing the owned-dialog state, through the ordinary workspace queue.
            workWindow = null; UpdateState();
            if (result.NeedsRefresh) await workspace.RefreshAsync();
            if (result.Merge is not null && activeStatus is { } status) status.Text = "Объединение пока недоступно. Реквизиты не сохранены.";
        }
        finally { await window.CloseOwnedAsync(); if (ReferenceEquals(workWindow, window)) workWindow = null; if (!closing) UpdateState(); }
    }
}
