using System.Windows;
using System.Windows.Threading;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Владеет ограниченным немодальным подтверждением модели восстановления с фактическим закрытием дочернего окна при отмене.</summary>
internal sealed class DocumentSaveCompletionInteraction(Dispatcher dispatcher, Func<Window> owner) : IDocumentSaveCompletionInteraction
{
    private bool active;
    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(DocumentSaveCompletionReview review, CancellationToken token)
    {
        dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (active) throw new InvalidOperationException("Completion confirmation already active.");
        var parent = owner();
        if (!parent.IsVisible) throw new InvalidOperationException("Recovery owner is closed.");
        var window = new DocumentSaveCompletionConfirmationWindow(review) { Owner = parent };
        active = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await OwnedWindowRequest.ObserveAsync(window, window.ReviewAsync(), request.Token);
            request.Token.ThrowIfCancellationRequested(); return window.Accepted;
        }
        finally { try { await window.CloseOwnedAsync(); } finally { active = false; } }
    }
}
