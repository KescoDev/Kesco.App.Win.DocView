using System.Windows;
using System.Windows.Threading;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Адаптер приложения для ограниченного явного решения о правках общего владельца редактора.</summary>
/// <remarks>The host calls on its captured UI context and supplies the review deadline. The adapter owns
/// one modeless prompt until actual closure, including cancellation. It performs no persistence or discard;
/// the host conditionally applies the returned choice to the reviewed graph revision.</remarks>
internal sealed class EditingDraftInteraction(Dispatcher dispatcher, Func<EditingDraftReview, Window?> owner) : IEditingDraftInteraction
{
    /// <inheritdoc />
    public async Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token)
    {
        dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        var window = new EditingDraftWindow(review);
        if (owner(review) is { IsVisible: true } parent) window.Owner = parent;
        try
        {
            await OwnedWindowRequest.ObserveAsync(window, window.ReviewAsync(), token);
            return window.Choice;
        }
        finally { if (window.IsVisible) window.Close(); }
    }
}
