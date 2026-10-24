using System.Collections.Immutable;
using System.Net.Mail;

namespace DocView.Domain;

/// <summary>Captured address and optional legacy contact association; never diagnostic data.</summary>
public sealed record MailRecipient(string Address, string Name, int? PersonId = null, int? SubordinatePersonId = null)
{
    /// <summary>Prevents contact data appearing in incidental diagnostics.</summary>
    public override string ToString() => nameof(MailRecipient);
}

/// <summary>One immutable legacy compose intent, including exact selected image order and HTML business content.</summary>
/// <remarks>A new edit needs a new intent ID. Reply/forward identifiers are opaque EWS IDs, not URLs. SMTP,
/// Graph or administrative primary-address mutation cannot be inferred from this capture.</remarks>
public sealed record MailDraft(Guid IntentId, int ActorId, MailRecipient Sender,
    ImmutableArray<MailRecipient> Recipients, string Subject, string HtmlBody, OutputSelection Attachments,
    string? ReplyItemId = null, bool Forward = false, MailResponseContext? ResponseContext = null, bool ConfirmedWithoutAttachments = false)
{
    /// <summary>Exact inline images referenced by this body's CID links; included in the same immutable send intent.</summary>
    public ImmutableArray<MailInlineResource> InlineResources { get; init; } = [];
    /// <summary>Prevents body, addresses and selection metadata appearing in incidental diagnostics.</summary>
    public override string ToString() => nameof(MailDraft);
    /// <summary>Validates bounded legacy compose input without removing invalid recipients or attachments.</summary>
    public bool IsValid() => IntentId != Guid.Empty && ActorId > 0 && ValidAddress(Sender) &&
        !Recipients.IsDefaultOrEmpty && Recipients.Length <= 100 && Recipients.All(ValidAddress) &&
        Recipients.Select(x => x.Address).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Recipients.Length &&
        Subject is not null && !string.IsNullOrWhiteSpace(Subject) && Subject.Length <= 998 &&
        HtmlBody is not null && HtmlBody.Length <= 2 * 1024 * 1024 && MailInlineResource.Validate(HtmlBody, InlineResources) &&
        Attachments is not null && Attachments.Transport == OutputTransport.Email && !Attachments.Items.IsDefault &&
        (!Attachments.Items.IsEmpty || ConfirmedWithoutAttachments) &&
        (!Forward || !string.IsNullOrWhiteSpace(ReplyItemId)) && (ReplyItemId is null || ReplyItemId.Length is > 0 and <= 2048) &&
        (ResponseContext is null || ResponseContext.IsValid() && ResponseContext.Selection.ItemId == ReplyItemId && ResponseContext.Forward == Forward);

    internal static bool ValidAddress(MailRecipient? recipient) => recipient is not null &&
        recipient.Address is { Length: > 0 and <= 320 } && recipient.Name is { Length: <= 512 } &&
        recipient.PersonId is null or > 0 && recipient.SubordinatePersonId is null or > 0 &&
        !recipient.Address.Any(char.IsControl) && MailAddress.TryCreate(recipient.Address, out var parsed) &&
        parsed.Address.Equals(recipient.Address, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Lazy conversation summary belonging to one authorized operator and archive image.</summary>
public sealed record MailConversation(string ConversationId, string ItemId, string Subject, DateTimeOffset SentAt)
{
    /// <summary>Excludes private subject and mailbox identifiers from diagnostics.</summary>
    public override string ToString() => nameof(MailConversation);
}

/// <summary>Bounded server page; continuation is opaque private EWS data, never an unvalidated URL.</summary>
public sealed record MailConversationPage(ImmutableArray<MailConversation> Items, string? Continuation);

/// <summary>Safe subscription invalidation. Duplicate notifications only refresh reads, never repeat a send/audit.</summary>
public sealed record MailConversationEvent(string EventId, string ConversationId);

/// <summary>Lazy attachment metadata only; reading history does not download attachment bodies.</summary>
public sealed record MailMessageAttachment(string Id, string Name, long Length)
{
    /// <summary>Excludes private attachment names and identifiers from diagnostics.</summary>
    public override string ToString() => nameof(MailMessageAttachment);
}

/// <summary>One authorized lazy message body and attachment metadata, never an executable browser page.</summary>
public sealed record MailMessage(string ConversationId, string ItemId, string Subject, string HtmlBody,
    ImmutableArray<MailMessageAttachment> Attachments, string? ChangeKey = null, MailRecipient? Sender = null,
    ImmutableArray<MailRecipient> ReplyTo = default)
{
    /// <summary>Excludes private message content from diagnostics.</summary>
    public override string ToString() => nameof(MailMessage);
}

/// <summary>Authorized response-item snapshot; forward visibly includes these original attachments, never a hidden arbitrary ItemId.</summary>
public sealed record MailResponseContext(int ImageId, MailConversation Selection, string ChangeKey, bool Forward,
    ImmutableArray<MailMessageAttachment> OriginalAttachments, MailRecipient? Sender, ImmutableArray<MailRecipient> ReplyTo)
{
    /// <summary>Checks bounded metadata; native send still rechecks SQL membership, exact ChangeKey and actual folder.</summary>
    public bool IsValid() => ImageId > 0 && Selection is not null && Selection.ItemId is { Length: > 0 and <= 2048 } &&
        Selection.ConversationId is { Length: > 0 and <= 2048 } && ChangeKey is { Length: > 0 and <= 2048 } &&
        !OriginalAttachments.IsDefault && OriginalAttachments.Length <= 100 &&
        OriginalAttachments.All(x => x is not null && x.Id is { Length: > 0 and <= 2048 } && x.Name is { Length: <= 512 } && x.Length is >= 0 and <= 104857600) &&
        OriginalAttachments.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() == OriginalAttachments.Length &&
        !ReplyTo.IsDefault && ReplyTo.Length <= 100 && ReplyTo.All(MailDraft.ValidAddress) && (Sender is null || MailDraft.ValidAddress(Sender));
    /// <inheritdoc />
    public override string ToString() => nameof(MailResponseContext);
}
