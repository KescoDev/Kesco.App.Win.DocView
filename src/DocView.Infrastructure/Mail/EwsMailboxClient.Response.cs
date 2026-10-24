using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class EwsMailboxClient
{
    // Microsoft EWS response-with-attachments sequence: SaveOnly response -> CreateAttachment -> UpdateItem UID -> SendItem.
    // Each mutation is single-use. A lost draft/attachment/update acknowledgement never permits a second attempt.
    private async Task<XElement> CreateResponseDraftAsync(IPreparedMail preparation, CancellationToken token)
    {
        var draft = preparation.Preparation.Draft;
        var context = draft.ResponseContext ?? throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var response = await CallAsync("CreateItem", new XElement(M + "CreateItem", new XAttribute("MessageDisposition", "SaveOnly"),
            new XElement(M + "Items", new XElement(T + (context.Forward ? "ForwardItem" : "ReplyToItem"),
                new XElement(T + "Subject", draft.Subject), new XElement(T + "ToRecipients", draft.Recipients.Select(Mailbox)),
                new XElement(T + "From", Mailbox(draft.Sender)),
                new XElement(T + "ReferenceItemId", new XAttribute("Id", context.Selection.ItemId), new XAttribute("ChangeKey", context.ChangeKey)),
                new XElement(T + "NewBodyContent", new XAttribute("BodyType", "HTML"), draft.HtmlBody)))), token).ConfigureAwait(false);
        var items = response.Descendants(M + "Items").Elements().ToArray();
        if (items.Length != 1 || items[0].Name != T + "Message") throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
        string id = Identifier(items[0].Element(T + "ItemId")), key = Identifier(items[0].Element(T + "ItemId"), "ChangeKey");
        if (!preparation.Attachments.IsEmpty || !draft.InlineResources.IsEmpty)
        {
            response = await CallAsync("CreateAttachment", async (writer, cancellation) =>
            {
                await writer.WriteStartElementAsync("m", "CreateAttachment", M.NamespaceName).ConfigureAwait(false);
                await new XElement(M + "ParentItemId", new XAttribute("Id", id), new XAttribute("ChangeKey", key)).WriteToAsync(writer, cancellation).ConfigureAwait(false);
                await WriteAttachmentsAsync(writer, preparation, "m", M.NamespaceName, cancellation).ConfigureAwait(false);
                await writer.WriteEndElementAsync().ConfigureAwait(false);
            }, token).ConfigureAwait(false);
            var attachments = response.Descendants(M + "Attachments").Elements(T + "FileAttachment").ToArray();
            if (attachments.Length != preparation.Attachments.Length + draft.InlineResources.Length) throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
            foreach (var attachment in attachments)
            {
                var attached = attachment.Element(T + "AttachmentId");
                if (Identifier(attached, "RootItemId") != id) throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
                key = Identifier(attached, "RootItemChangeKey");
            }
        }
        response = await CallAsync("UpdateItem", new XElement(M + "UpdateItem", new XAttribute("ConflictResolution", "NeverOverwrite"),
            new XAttribute("MessageDisposition", "SaveOnly"), new XElement(M + "ItemChanges", new XElement(T + "ItemChange",
                new XElement(T + "ItemId", new XAttribute("Id", id), new XAttribute("ChangeKey", key)),
                new XElement(T + "Updates", new XElement(T + "SetItemField", UidField(), new XElement(T + "Message",
                    new XElement(T + "ExtendedProperty", UidField(), new XElement(T + "Value", draft.IntentId.ToString())))),
                    new XElement(T + "SetItemField", Field("message:IsRead"), new XElement(T + "Message", new XElement(T + "IsRead", true))))))), token).ConfigureAwait(false);
        items = response.Descendants(M + "Items").Elements().ToArray();
        if (items.Length != 1 || items[0].Name != T + "Message" || Identifier(items[0].Element(T + "ItemId")) != id)
            throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
        return new(T + "ItemId", new XAttribute("Id", id), new XAttribute("ChangeKey", Identifier(items[0].Element(T + "ItemId"), "ChangeKey")));
    }
}
