using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class EwsMailboxClient
{
    /// <summary>Загружает только текущее файловое вложение текущего выбранного сообщения, передавая декодированные байты потоком с конечным пределом.</summary>
    /// <remarks>SQL conversation membership is independently enforced by MailConversationSource. The caller
    /// owns a private empty staging destination and must discard it on any failure; no file is automatically opened.
    /// Original source streams and output publication policy remain outside the EWS adapter.</remarks>
    public async ValueTask<long> CopyAttachmentAsync(int actorId, MailConversation selection, string attachmentId,
        Stream destination, CancellationToken token)
    {
        Actor(actorId);
        if (!EwsMailboxOptions.Id(attachmentId) || destination is null || !destination.CanWrite ||
            destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var message = await ReadMessageAsync(actorId, selection, token).ConfigureAwait(false);
        if (!message.Attachments.Any(x => x.Id == attachmentId)) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        await requests.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            var body = new XElement(M + "GetAttachment", new XElement(M + "AttachmentIds",
                new XElement(T + "AttachmentId", new XAttribute("Id", attachmentId))));
            using var request = Request("GetAttachment", (writer, cancellation) => body.WriteToAsync(writer, cancellation));
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var cancelled = new CancellationReadStream(stream, deadline.Token);
            using var reader = XmlReader.Create(cancelled, new XmlReaderSettings
            {
                Async = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 180L * 1024 * 1024
            });
            var path = new List<XName>();
            XName[] messagePath = [Soap + "Envelope", Soap + "Body", M + "GetAttachmentResponse", M + "ResponseMessages"];
            XName[] filePath = [.. messagePath, M + "GetAttachmentResponseMessage", M + "Attachments", T + "FileAttachment"];
            bool noError = false, content = false, matchingId = false;
            int responseCount = 0, files = 0; long bytes = 0;
            await reader.ReadAsync().ConfigureAwait(false);
            while (!reader.EOF)
            {
                if (reader.NodeType is not (XmlNodeType.Element or XmlNodeType.EndElement))
                { await reader.ReadAsync().ConfigureAwait(false); continue; }
                XName name = XName.Get(reader.LocalName, reader.NamespaceURI);
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    if (path.Count == 0 || path[^1] != name) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                    path.RemoveAt(path.Count - 1);
                }
                else if (reader.NodeType == XmlNodeType.Element)
                {
                    if (path.Count != reader.Depth || path.Count == 0 && name != Soap + "Envelope")
                        throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                    if (path.SequenceEqual(messagePath) && name == M + "GetAttachmentResponseMessage")
                    {
                        if (++responseCount != 1 || reader.GetAttribute("ResponseClass") != "Success")
                            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                    }
                    if (path.SequenceEqual(filePath.Take(filePath.Length - 1)))
                    {
                        if (name != T + "FileAttachment" || ++files != 1) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                    }
                    if (path.SequenceEqual(filePath.Take(messagePath.Length + 1)) && name == M + "ResponseCode")
                    {
                        if (noError || await reader.ReadElementContentAsStringAsync().ConfigureAwait(false) != "NoError")
                            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                        noError = true; continue; // XmlReader уже указывает на следующий соседний узел.
                    }
                    if (path.SequenceEqual(filePath) && name == T + "AttachmentId")
                    {
                        if (matchingId || reader.GetAttribute("Id") != attachmentId) throw new DeliveryRefusalException(DeliveryIssue.Denied);
                        matchingId = true;
                    }
                    if (path.SequenceEqual(filePath) && name == T + "Content")
                    {
                        if (content || !noError || !matchingId || responseCount != 1 || files != 1)
                            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                        content = true; var buffer = new byte[65536]; int count;
                        while ((count = await reader.ReadElementContentAsBase64Async(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                        {
                            bytes += count;
                            if (bytes > 104857600) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
                            await destination.WriteAsync(buffer.AsMemory(0, count), deadline.Token).ConfigureAwait(false);
                        }
                        continue;
                    }
                    if (!reader.IsEmptyElement) path.Add(name);
                }
                await reader.ReadAsync().ConfigureAwait(false);
            }
            if (!content || responseCount != 1 || files != 1 || !matchingId || !noError || path.Count != 0)
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return bytes;
        }
        catch (OperationCanceledException) { throw; }
        catch (DeliveryRefusalException) { throw; }
        catch { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
        finally { requests.Release(); }
    }
}
