using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class EwsMailboxClient
{
    /// <summary>Читает не более 100 кратких записей одной явно настроенной папки; тела и содержимое вложений не запрашиваются.</summary>
    public async ValueTask<MailConversationPage> ReadAsync(int actorId, ImmutableArray<string> conversations,
        string? continuation, CancellationToken token)
    {
        Actor(actorId);
        if (conversations.IsDefault || conversations.Length > 100 || conversations.Any(x => !EwsMailboxOptions.Id(x)))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (conversations.IsEmpty) return new([], null);
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(conversations))));
        if (continuation?.Length > 1024) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        MailCursor cursor;
        try { cursor = continuation is null ? new(0, 0, fingerprint) : JsonSerializer.Deserialize<MailCursor>(continuation) ?? throw new InvalidDataException(); }
        catch { throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
        if (continuation?.Length > 1024 || cursor.Folder < 0 || cursor.Folder >= options.FolderIds.Length ||
            cursor.Offset is < 0 or > 1000000 || cursor.Scope != fingerprint) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var matches = conversations.Distinct(StringComparer.Ordinal).Select(x => Equal(Field("item:ConversationId"), x)).ToArray();
        var response = await CallAsync("FindItem", new XElement(M + "FindItem", new XAttribute("Traversal", "Shallow"),
            new XElement(M + "ItemShape", new XElement(T + "BaseShape", "IdOnly"), new XElement(T + "AdditionalProperties",
                Field("item:ConversationId"), Field("item:ParentFolderId"), Field("item:Subject"), Field("item:DateTimeSent"))),
            new XElement(M + "IndexedPageItemView", new XAttribute("MaxEntriesReturned", 100),
                new XAttribute("Offset", cursor.Offset), new XAttribute("BasePoint", "Beginning")),
            new XElement(M + "Restriction", matches.Length == 1 ? matches[0] : new XElement(T + "Or", matches)),
            new XElement(M + "SortOrder", new XElement(T + "FieldOrder", new XAttribute("Order", "Descending"), Field("item:DateTimeSent"))),
            new XElement(M + "ParentFolderIds", new XElement(T + "FolderId", new XAttribute("Id", options.FolderIds[cursor.Folder])))), token).ConfigureAwait(false);
        var root = response.Descendants(M + "RootFolder").SingleOrDefault() ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var items = root.Element(T + "Items")?.Elements().ToArray() ?? [];
        if (items.Length > 100) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        var summaries = ImmutableArray.CreateBuilder<MailConversation>();
        foreach (var item in items)
        {
            string conversation = Identifier(item.Element(T + "ConversationId"));
            if (item.Name != T + "Message" || !conversations.Contains(conversation) ||
                Identifier(item.Element(T + "ParentFolderId")) != options.FolderIds[cursor.Folder])
                throw new DeliveryRefusalException(DeliveryIssue.Denied);
            string subject = (string?)item.Element(T + "Subject") ?? "";
            if (subject.Length > 998 || !DateTimeOffset.TryParse((string?)item.Element(T + "DateTimeSent"),
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var sent))
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            summaries.Add(new(conversation, Identifier(item.Element(T + "ItemId")), subject, sent));
        }
        MailCursor? next;
        if ((string?)root.Attribute("IncludesLastItemInRange") == "true")
            next = cursor.Folder + 1 < options.FolderIds.Length ? new(cursor.Folder + 1, 0, fingerprint) : null;
        else if (int.TryParse((string?)root.Attribute("IndexedPagingOffset"), NumberStyles.None, CultureInfo.InvariantCulture, out int offset) &&
                 offset > cursor.Offset && offset <= 1000000) next = cursor with { Offset = offset };
        else throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return new(summaries.ToImmutable(), next is null ? null : JsonSerializer.Serialize(next));
    }

    /// <summary>Перепроверяет фактические ItemId, ConversationId и настроенную папку до выдачи неисполняемого тела и метаданных вложений.</summary>
    public async ValueTask<MailMessage> ReadMessageAsync(int actorId, MailConversation selection, CancellationToken token)
    {
        Actor(actorId);
        if (selection is null || !EwsMailboxOptions.Id(selection.ItemId) || !EwsMailboxOptions.Id(selection.ConversationId))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var response = await CallAsync("GetItem", new XElement(M + "GetItem",
            new XElement(M + "ItemShape", new XElement(T + "BaseShape", "IdOnly"), new XElement(T + "BodyType", "HTML"),
                new XElement(T + "AdditionalProperties", Field("item:ConversationId"), Field("item:ParentFolderId"),
                    Field("item:Subject"), Field("item:Body"), Field("item:Attachments"), Field("message:From"), Field("message:ReplyTo"))),
            new XElement(M + "ItemIds", new XElement(T + "ItemId", new XAttribute("Id", selection.ItemId)))), token).ConfigureAwait(false);
        var messages = response.Descendants(M + "Items").Elements(T + "Message").ToArray();
        if (messages.Length != 1) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var message = messages[0];
        if (Identifier(message.Element(T + "ItemId")) != selection.ItemId ||
            Identifier(message.Element(T + "ConversationId")) != selection.ConversationId ||
            !options.FolderIds.Contains(Identifier(message.Element(T + "ParentFolderId"))))
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        string subject = (string?)message.Element(T + "Subject") ?? "", body = (string?)message.Element(T + "Body") ?? "";
        if (subject.Length > 998 || body.Length > 2 * 1024 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        var attachments = ImmutableArray.CreateBuilder<MailMessageAttachment>();
        foreach (var attachment in message.Element(T + "Attachments")?.Elements() ?? [])
        {
            if (attachments.Count >= 100) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            string name = (string?)attachment.Element(T + "Name") ?? "";
            if (name.Length > 512 || !long.TryParse((string?)attachment.Element(T + "Size"), NumberStyles.None,
                CultureInfo.InvariantCulture, out long size) || size is < 0 or > 104857600)
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            attachments.Add(new(Identifier(attachment.Element(T + "AttachmentId")), name, size));
        }
        var sender = ReadMailbox(message.Element(T + "From")?.Element(T + "Mailbox"));
        var replyAddresses = (message.Element(T + "ReplyTo")?.Elements(T + "Mailbox") ?? []).Select(ReadMailbox).Take(101).ToArray();
        if (replyAddresses.Length > 100) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        ImmutableArray<MailRecipient> replyTo = replyAddresses.Any(x => x is null) ? default : replyAddresses.Select(x => x!).ToImmutableArray();
        return new(selection.ConversationId, selection.ItemId, subject, body, attachments.ToImmutable(),
            Identifier(message.Element(T + "ItemId"), "ChangeKey"), sender, replyTo);
    }

    private static MailRecipient? ReadMailbox(XElement? mailbox)
    {
        string? address = (string?)mailbox?.Element(T + "EmailAddress");
        string name = (string?)mailbox?.Element(T + "Name") ?? "";
        if (address is not { Length: > 0 and <= 320 } || address.Any(char.IsControl) || name.Length > 512 ||
            !System.Net.Mail.MailAddress.TryCreate(address, out var parsed) || !parsed.Address.Equals(address, StringComparison.OrdinalIgnoreCase)) return null;
        return new(address, name);
    }

    private sealed record MailCursor(int Folder, int Offset, string Scope);
}
