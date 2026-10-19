using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Ограниченный собственный адаптер выбора и подтверждения WPF для переносимого диалога сохранения нового документа.</summary>
/// <remarks>The view's commands call on their serialized Dispatcher context. Only this request's native
/// dialog chain or modeless warning window is cancelled. A selected path goes straight to an injected
/// metadata-only registration; no decoding, SQL, file copy or path logging takes place. Actual close is
/// observed before completion. The caller owns an accepted registration until submission or disposal.</remarks>
internal sealed class DocumentSaveInteraction(Dispatcher dispatcher, Func<Window> owner,
    Func<string, IEditingImportRegistration> register) : IDocumentSaveInteraction
{
    // Accessed on the owning Dispatcher only; protects one UI interaction chain from overlapping calls.
    private bool active;

    /// <inheritdoc />
    public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token)
    {
        dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (active) throw new InvalidOperationException("Save interaction is already active.");
        active = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        IEditingImportRegistration? selection = null;
        try
        {
            var parent = owner();
            if (!parent.IsVisible) throw new InvalidOperationException("Save dialog is no longer visible.");
            var path = CancellableEditorFilePicker.Select(parent, linked.Token, "Сохранить документ в архив");
            if (path is null) return Task.FromResult<DocumentSavePickedSource?>(null);
            linked.Token.ThrowIfCancellationRequested();
            selection = register(path);
            if (selection is null || selection.Selection.Id == Guid.Empty)
                throw new InvalidDataException("Source registration omitted its opaque identity.");
            linked.Token.ThrowIfCancellationRequested();
            var format = Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff;
            var result = new DocumentSavePickedSource(selection, format); selection = null;
            return Task.FromResult<DocumentSavePickedSource?>(result);
        }
        finally { try { selection?.Dispose(); } finally { active = false; } }
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token)
    {
        dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (warnings.IsDefault || warnings.Distinct().Count() != warnings.Length)
            throw new ArgumentException("Invalid captured warning list.");
        if (warnings.IsEmpty) return true;
        if (active) throw new InvalidOperationException("Save interaction is already active.");
        var window = new DocumentSaveWarningWindow(warnings);
        active = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            var parent = owner();
            if (!parent.IsVisible) throw new InvalidOperationException("Save dialog is no longer visible.");
            window.Owner = parent;
            await OwnedWindowRequest.ObserveAsync(window, window.ReviewAsync(), linked.Token);
            return window.Accepted;
        }
        finally { try { if (window.IsVisible) window.Close(); } finally { active = false; } }
    }
}
