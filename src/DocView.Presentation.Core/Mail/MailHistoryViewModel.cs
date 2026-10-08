using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Lazy Mails context for a captured operator/image; owns one finite subscription session.</summary>
public sealed class MailHistoryViewModel(MailConversationSession session, int imageId) : OwnedFeatureViewModel
{
    /// <summary>Current conversation page; constructing the view does not fetch history or message attachments.</summary>
    public MailConversationPage? Page { get; private set; }
    /// <summary>Captured summary selection, independent of later list refreshes.</summary>
    public MailConversation? Selected { get; set; }
    /// <summary>One lazily loaded message; attachment bodies remain unrequested.</summary>
    public MailMessage? Message { get; private set; }
    /// <summary>Explicit lazy load, including an opaque continuation; no full mailbox preload.</summary>
    public Task LoadAsync(string? continuation = null) => RunAsync(async token =>
    { var page = await session.ReadAsync(imageId, continuation, token); token.ThrowIfCancellationRequested(); Selected = null; Message = null; Page = page; Status = "Переписка: " + page.Items.Length + "."; });
    /// <summary>Loads only the selected captured message and checks that the selection came from the current authorized page.</summary>
    public Task OpenAsync()
    {
        var selected = Selected;
        if (selected is null || Page?.Items.Contains(selected) != true) return Task.CompletedTask;
        return RunAsync(async token => { var message = await session.ReadMessageAsync(imageId, selected, token); token.ThrowIfCancellationRequested(); Message = message; Status = "Письмо загружено."; });
    }
    /// <summary>Explicit subscription reconnect, draining its previous owner rather than adding another connection.</summary>
    public Task ReconnectAsync() => RunAsync(async token => { await session.ReconnectAsync(token); Status = "Обновление переписки подключено."; });
    /// <summary>Drains pending history I/O then closes the subscription/callback owner.</summary>
    public override async ValueTask DisposeAsync() { await base.DisposeAsync(); await session.DisposeAsync(); }
}
