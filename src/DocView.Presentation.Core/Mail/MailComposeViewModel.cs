using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owned local compose draft with legacy from/to/subject/body/attachment composition and explicit send/receipt.</summary>
public sealed class MailComposeViewModel : OwnedFeatureViewModel
{
    private readonly MailWorkflow workflow;
    private readonly int actorId;
    private ImmutableArray<MailRecipient> contacts;
    private MailDraft? captured;
    /// <summary>Explicit authorized original-message capture; a forward includes these original attachments.</summary>
    public MailResponseContext? ResponseContext { get; }
    /// <summary>Configured sender choices; preparation still rechecks actual mailbox authorization.</summary>
    public ImmutableArray<MailRecipient> Senders { get; }
    /// <summary>Selected sender; changing it cannot mutate an external primary address.</summary>
    public MailRecipient Sender { get; set; }
    /// <summary>Local bounded address input; captured contacts retain their original Person/subordinate association.</summary>
    public string To { get; set; }
    /// <summary>Local subject input; never diagnostic text.</summary>
    public string Subject { get; set; } = "";
    /// <summary>Local HTML body input; rich editor integration is separate from browser page execution.</summary>
    public string HtmlBody { get; set; } = "";
    /// <summary>Immutable inline image resources captured with the edited HTML; never downloaded by the editor.</summary>
    public ImmutableArray<MailInlineResource> InlineResources { get; set; } = [];
    /// <summary>Explicit current-form confirmation for a letter with no selected attachments.</summary>
    public bool ConfirmedWithoutAttachments { get; set; }
    /// <summary>Immutable B14 capture; selecting a different subset creates a replacement capture before send.</summary>
    public OutputSelection Attachments { get; set; }
    /// <summary>Creates a compose owner for one operator and an actual selected attachment capture.</summary>
    public MailComposeViewModel(MailWorkflow workflow, int actorId, ImmutableArray<MailRecipient> senders,
        ImmutableArray<MailRecipient> contacts, OutputSelection attachments, MailResponseContext? response = null)
    {
        if (actorId <= 0 || senders.IsDefaultOrEmpty || contacts.IsDefault) throw new ArgumentException("Compose context is required.");
        this.workflow = workflow; this.actorId = actorId; Senders = senders; this.contacts = contacts;
        Sender = senders[0]; To = string.Join("; ", contacts.Select(x => x.Address)); Attachments = attachments;
        if (response is not null)
        {
            if (!response.IsValid()) throw new ArgumentException("An authorized response context is required.");
            ResponseContext = response; Subject = (response.Forward ? "FW: " : "RE: ") + response.Selection.Subject;
            if (!response.Forward)
            {
                ImmutableArray<MailRecipient> recipients = response.ReplyTo.IsEmpty && response.Sender is not null ? [response.Sender] : response.ReplyTo;
                To = string.Join("; ", recipients.Select(x => x.Address));
            }
        }
    }
    /// <summary>Freezes a new capture only after explicit send; changing fields after an unknown result cannot silently resend it.</summary>
    public Task SendAsync()
    {
        if (IsBusy || captured is not null) return Task.CompletedTask;
        if (!ValidateInlineResources()) return Task.CompletedTask;
        if (To is null || To.Length > 40000) { Status = "Проверьте адресатов."; Changed(); return Task.CompletedTask; }
        var recipients = To.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(address => contacts.FirstOrDefault(x => x.Address.Equals(address, StringComparison.OrdinalIgnoreCase)) ?? new MailRecipient(address, ""))
            .ToImmutableArray();
        if (!Senders.Contains(Sender)) { Status = "Выберите разрешённого отправителя."; Changed(); return Task.CompletedTask; }
        var draft = new MailDraft(Guid.NewGuid(), actorId, Sender, recipients, Subject, HtmlBody, Attachments,
            ResponseContext?.Selection.ItemId, ResponseContext?.Forward ?? false, ResponseContext, ConfirmedWithoutAttachments)
        { InlineResources = MailInlineResource.Capture(HtmlBody, InlineResources) };
        if (!draft.IsValid()) { Status = "Проверьте адресатов, тему и вложения."; Changed(); return Task.CompletedTask; }
        captured = draft;
        return RunAsync(async token => Display(await workflow.SendAsync(draft, token), "Почтовый сервер принял письмо."));
    }
    /// <summary>Queries the same captured UID; never sends another letter.</summary>
    public Task ReconcileAsync() => captured is null ? Task.CompletedTask : RunAsync(async token =>
        Display(await workflow.ReconcileAsync(captured.IntentId, actorId, token), "Почтовый сервер принял письмо."));
    /// <summary>Starts a distinct draft only after a known no-send refusal; Unknown/Accepted cannot authorize resend.</summary>
    public void BeginNewDraft()
    {
        if (IsBusy || Receipt?.State != DeliveryState.NotStarted || Receipt.Issue == DeliveryIssue.CleanupFailed) return;
        captured = null; Receipt = null; Status = ""; Changed();
    }

    /// <summary>Replaces only selected flags; page/source identities and captured rights remain unchanged.</summary>
    public void SelectAttachments(IEnumerable<Guid> itemIds)
    {
        if (IsBusy || captured is not null) return;
        var ids = itemIds.Take(101).ToHashSet();
        if (ids.Count > 100 || ids.Any(id => !Attachments.Items.Any(x => x.CapturedFacts.ItemId == id))) return;
        Attachments = Attachments with { Items = [.. Attachments.Items.Select(x => x with { IsSelected = ids.Contains(x.CapturedFacts.ItemId) })] };
        Changed();
    }
    /// <summary>Adds one explicitly confirmed directory recipient, preserving its original person association.</summary>
    public void AddRecipient(MailRecipient recipient)
    {
        if (IsBusy || captured is not null || recipient is null) return;
        if (!contacts.Any(x => x.Address.Equals(recipient.Address, StringComparison.OrdinalIgnoreCase))) contacts = contacts.Add(recipient);
        var addresses = To.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (!addresses.Contains(recipient.Address, StringComparer.OrdinalIgnoreCase)) To = string.Join("; ", addresses.Append(recipient.Address));
        Changed();
    }
    /// <summary>Validates transport fields before sealing the shared image workspace; no attempt or audit is started.</summary>
    public bool ValidateInput()
    {
        if (!ValidateInlineResources()) return false;
        if (To is null || To.Length > 40000 || !Senders.Contains(Sender)) { Status = "Проверьте отправителя и адресатов."; Changed(); return false; }
        var recipients = To.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(address => contacts.FirstOrDefault(x => x.Address.Equals(address, StringComparison.OrdinalIgnoreCase)) ?? new MailRecipient(address, "")).ToImmutableArray();
        bool valid = new MailDraft(Guid.NewGuid(), actorId, Sender, recipients, Subject, HtmlBody, Attachments,
            ResponseContext?.Selection.ItemId, ResponseContext?.Forward ?? false, ResponseContext, ConfirmedWithoutAttachments)
        { InlineResources = MailInlineResource.Capture(HtmlBody, InlineResources) }.IsValid();
        if (!valid) { Status = "Проверьте адресатов, тему и вложения."; Changed(); }
        return valid;
    }
    private bool ValidateInlineResources()
    {
        if (HtmlBody is null || HtmlBody.Length > 2 * 1024 * 1024) return true;
        if (MailInlineResource.Validate(HtmlBody, MailInlineResource.Capture(HtmlBody, InlineResources))) return true;
        Status = "Встроенные изображения недоступны или превышают допустимый размер. Отправка не выполнена."; Changed(); return false;
    }
}
