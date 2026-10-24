using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class EwsMailboxClient
{
    /// <summary>Creates one draft with all finished attachments, then sends that exact draft and saves a Sent Items copy.</summary>
    /// <remarks>The DeliveryCoordinator must have persisted its irreversible dispatch barrier before calling.
    /// UID is the original intent, not a new random ID per retry. A missing reply never permits a new send.
    /// EWS/HTTP failure after creating the draft conservatively leaves Unknown; no DeleteItem cleanup is guessed.</remarks>
    public async ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(preparation);
        var draft = preparation.Preparation.Draft;
        Actor(draft.ActorId);
        if (!draft.IsValid() || !options.SenderAddresses.Contains(draft.Sender.Address, StringComparer.OrdinalIgnoreCase))
            return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
        if (draft.ReplyItemId is not null && (!options.AllowResponses || authorizeResponse is null || draft.ResponseContext is null))
            return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
        bool confirmedEmpty = !preparation.Attachments.IsDefault && preparation.Attachments.IsEmpty && draft.ConfirmedWithoutAttachments &&
            preparation.Preparation.Plan.Items.IsEmpty && !draft.Attachments.Items.Any(x => x.IsSelected);
        if (preparation.Attachments.IsDefault || preparation.Attachments.IsEmpty && !confirmedEmpty || preparation.Attachments.Length + draft.InlineResources.Length > 100 ||
            preparation.Attachments.Any(x => x.Length is <= 0 or > 128 * 1024 * 1024L) ||
            preparation.Attachments.Sum(x => x.Length) + draft.InlineResources.Sum(x => (long)x.Bytes.Length) > 512 * 1024 * 1024L)
            return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Capacity);
        if (draft.ResponseContext is { } responseContext)
        {
            try
            {
                if (!responseContext.IsValid() || !await authorizeResponse!(draft.ActorId, responseContext.ImageId, responseContext.Selection, token).ConfigureAwait(false))
                    return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
                var current = await ReadMessageAsync(draft.ActorId, responseContext.Selection, token).ConfigureAwait(false);
                if (current.ChangeKey != responseContext.ChangeKey || !current.Attachments.SequenceEqual(responseContext.OriginalAttachments))
                    return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged);
                if (draft.Forward && (current.Attachments.Length + preparation.Attachments.Length + draft.InlineResources.Length > 100 ||
                    current.Attachments.Sum(x => x.Length) + preparation.Attachments.Sum(x => x.Length) + draft.InlineResources.Sum(x => (long)x.Bytes.Length) > 512L * 1024 * 1024))
                    return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Capacity);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable); }
        }
        // Establish Windows authentication with a read-only request before touching a draft. Auth challenges
        // may repeat this read; neither mutation's content can be serialized a second time.
        try
        {
            var folder = await CallAsync("GetFolder", new XElement(M + "GetFolder",
                new XElement(M + "FolderShape", new XElement(T + "BaseShape", "IdOnly")),
                new XElement(M + "FolderIds", new XElement(T + "FolderId", new XAttribute("Id", options.SentFolderId)))), token).ConfigureAwait(false);
            var folders = folder.Descendants(M + "Folders").Elements().ToArray();
            if (folders.Length != 1 || Identifier(folders[0].Element(T + "FolderId")) != options.SentFolderId)
                return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable); }
        try
        {
            XElement? id;
            if (draft.ResponseContext is not null) id = await CreateResponseDraftAsync(preparation, token).ConfigureAwait(false);
            else
            {
                var created = await CallAsync("CreateItem", (writer, cancellation) => WriteDraftAsync(writer, preparation, cancellation), token).ConfigureAwait(false);
                var messages = created.Descendants(M + "Items").Elements().ToArray();
                if (messages.Length != 1 || messages[0].Name != T + "Message") return Unknown(draft.IntentId);
                id = messages[0].Element(T + "ItemId");
            }
            var send = new XElement(M + "SendItem", new XAttribute("SaveItemToFolder", true),
                new XElement(M + "ItemIds", new XElement(T + "ItemId", new XAttribute("Id", Identifier(id)),
                    new XAttribute("ChangeKey", Identifier(id, "ChangeKey")))),
                new XElement(M + "SavedItemFolderId", new XElement(T + "FolderId", new XAttribute("Id", options.SentFolderId))));
            _ = await CallAsync("SendItem", send, token).ConfigureAwait(false);
            // SendItem does not return the sent copy's ID. Only exact UID evidence can finish business correlation.
            return await ReconcileAsync(draft.IntentId, draft.ActorId, token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return Unknown(draft.IntentId); }
    }

    /// <summary>Queries only the original sent UID and correlates existing business rows; no draft/create/send retry.</summary>
    public async ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token)
    {
        Actor(actorId);
        if (intentId == Guid.Empty) return new(intentId, DeliveryState.NotStarted, DeliveryIssue.Invalid);
        try
        {
            var response = await CallAsync("FindItem", new XElement(M + "FindItem", new XAttribute("Traversal", "Shallow"),
                new XElement(M + "ItemShape", new XElement(T + "BaseShape", "IdOnly"),
                    new XElement(T + "AdditionalProperties", Field("item:ConversationId"), Field("item:ParentFolderId"),
                        Field("item:IsDraft"), UidField())),
                new XElement(M + "IndexedPageItemView", new XAttribute("MaxEntriesReturned", 2), new XAttribute("Offset", 0), new XAttribute("BasePoint", "Beginning")),
                new XElement(M + "Restriction", Equal(UidField(), intentId.ToString())),
                new XElement(M + "ParentFolderIds", new XElement(T + "FolderId", new XAttribute("Id", options.SentFolderId)))), token).ConfigureAwait(false);
            var root = response.Descendants(M + "RootFolder").SingleOrDefault();
            var items = root?.Element(T + "Items")?.Elements().ToArray() ?? [];
            if ((string?)root?.Attribute("IncludesLastItemInRange") != "true" || items.Length != 1 || items[0].Name != T + "Message" ||
                Identifier(items[0].Element(T + "ParentFolderId")) != options.SentFolderId ||
                (string?)items[0].Element(T + "IsDraft") != "false" || !HasUid(items[0], intentId)) return Unknown(intentId);
            string conversation = Identifier(items[0].Element(T + "ConversationId"));
            string item = Identifier(items[0].Element(T + "ItemId"));
            await correlate(intentId, actorId, conversation, item, token).ConfigureAwait(false);
            return new(intentId, DeliveryState.Accepted, DeliveryIssue.None, item);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return Unknown(intentId); }
    }

    private static bool HasUid(XElement item, Guid intent) => item.Elements(T + "ExtendedProperty").Any(x =>
        ((string?)x.Element(T + "ExtendedFieldURI")?.Attribute("PropertyTag") is "0x0001" or "0x1" or "1") &&
        (string?)x.Element(T + "ExtendedFieldURI")?.Attribute("PropertyType") == "String" &&
        Guid.TryParse((string?)x.Element(T + "Value"), out var id) && id == intent);
    private static DeliveryReceipt Unknown(Guid id) => new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);

    private static async Task WriteDraftAsync(XmlWriter writer, IPreparedMail preparation, CancellationToken token)
    {
        var draft = preparation.Preparation.Draft;
        await writer.WriteStartElementAsync("m", "CreateItem", M.NamespaceName).ConfigureAwait(false);
        await writer.WriteAttributeStringAsync(null, "MessageDisposition", null, "SaveOnly").ConfigureAwait(false);
        await writer.WriteStartElementAsync("m", "Items", M.NamespaceName).ConfigureAwait(false);
        await writer.WriteStartElementAsync("t", "Message", T.NamespaceName).ConfigureAwait(false);
        await new XElement(T + "Subject", draft.Subject).WriteToAsync(writer, token).ConfigureAwait(false);
        await new XElement(T + "Body", new XAttribute("BodyType", "HTML"), draft.HtmlBody).WriteToAsync(writer, token).ConfigureAwait(false);
        if (!preparation.Attachments.IsEmpty || !draft.InlineResources.IsEmpty) await WriteAttachmentsAsync(writer, preparation, "t", T.NamespaceName, token).ConfigureAwait(false);
        await new XElement(T + "ExtendedProperty", UidField(), new XElement(T + "Value", draft.IntentId.ToString())).WriteToAsync(writer, token).ConfigureAwait(false);
        await new XElement(T + "From", Mailbox(draft.Sender)).WriteToAsync(writer, token).ConfigureAwait(false);
        await new XElement(T + "ToRecipients", draft.Recipients.Select(Mailbox)).WriteToAsync(writer, token).ConfigureAwait(false);
        await new XElement(T + "IsRead", true).WriteToAsync(writer, token).ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
    }

    private static async Task WriteAttachmentsAsync(XmlWriter writer, IPreparedMail preparation, string prefix, string ns, CancellationToken token)
    {
        await writer.WriteStartElementAsync(prefix, "Attachments", ns).ConfigureAwait(false);
        var buffer = new byte[48 * 1024];
        foreach (var attachment in preparation.Attachments)
        {
            token.ThrowIfCancellationRequested();
            var planned = preparation.Preparation.Plan.Items.Single(x => x.ReviewedFacts.ItemId == attachment.ItemId);
            string name = planned.LogicalFileName;
            if (name.Length is < 1 or > 255 || name.Any(char.IsControl) || name.IndexOfAny(['/', '\\']) >= 0)
                throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            await writer.WriteStartElementAsync("t", "FileAttachment", T.NamespaceName).ConfigureAwait(false);
            await new XElement(T + "Name", name).WriteToAsync(writer, token).ConfigureAwait(false);
            await new XElement(T + "ContentType", attachment.ContentType).WriteToAsync(writer, token).ConfigureAwait(false);
            await new XElement(T + "IsInline", false).WriteToAsync(writer, token).ConfigureAwait(false);
            await writer.WriteStartElementAsync("t", "Content", T.NamespaceName).ConfigureAwait(false);
            long remaining = attachment.Length;
            while (remaining > 0)
            {
                int count = await attachment.Content.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), token).ConfigureAwait(false);
                if (count == 0) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                await writer.WriteBase64Async(buffer, 0, count).ConfigureAwait(false); remaining -= count;
            }
            if (await attachment.Content.ReadAsync(buffer.AsMemory(0, 1), token).ConfigureAwait(false) != 0)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
        }
        foreach (var resource in preparation.Preparation.Draft.InlineResources)
        {
            token.ThrowIfCancellationRequested();
            await writer.WriteStartElementAsync("t", "FileAttachment", T.NamespaceName).ConfigureAwait(false);
            await new XElement(T + "Name", resource.ContentId).WriteToAsync(writer, token).ConfigureAwait(false);
            await new XElement(T + "ContentType", resource.ContentType).WriteToAsync(writer, token).ConfigureAwait(false);
            await new XElement(T + "ContentId", resource.ContentId).WriteToAsync(writer, token).ConfigureAwait(false);
            await new XElement(T + "IsInline", true).WriteToAsync(writer, token).ConfigureAwait(false);
            await writer.WriteStartElementAsync("t", "Content", T.NamespaceName).ConfigureAwait(false);
            var bytes = resource.Bytes.ToArray();
            await writer.WriteBase64Async(bytes, 0, bytes.Length).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
        }
        await writer.WriteEndElementAsync().ConfigureAwait(false);
    }

    private static XElement Mailbox(MailRecipient recipient) => new(T + "Mailbox", new XElement(T + "Name", recipient.Name),
        new XElement(T + "EmailAddress", recipient.Address), new XElement(T + "RoutingType", "SMTP"));
}
