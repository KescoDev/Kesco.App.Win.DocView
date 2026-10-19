using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class EwsMailboxClient
{
    private bool subscribing;
    private bool subscriptionOutcomeUnknown;
    private TaskCompletionSource? subscribingCompletion;

    /// <summary>Создаёт одну фактическую потоковую подписку EWS; замена требует ожидания освобождения предыдущего владельца.</summary>
    public async ValueTask<IMailConversationSubscription> SubscribeAsync(int actorId, Action<MailConversationEvent> invalidate, CancellationToken token)
    {
        Actor(actorId); ArgumentNullException.ThrowIfNull(invalidate);
        lock (subscriptionSync)
        {
            if (Volatile.Read(ref closed) != 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            if (subscriptionOutcomeUnknown) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            if (subscribing || subscription is not null) throw new DeliveryRefusalException(DeliveryIssue.Busy);
            subscribing = true;
            subscribingCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        Subscription? created = null;
        bool creationDispatched = false;
        try
        {
            // Подготавливаем проверку подлинности Windows чтением; сам запрос создания подписки одноразовый.
            _ = await CallAsync("GetFolder", new XElement(M + "GetFolder",
                new XElement(M + "FolderShape", new XElement(T + "BaseShape", "IdOnly")),
                new XElement(M + "FolderIds", new XElement(T + "FolderId", new XAttribute("Id", options.SentFolderId)))), token).ConfigureAwait(false);
            creationDispatched = true;
            var response = await CallAsync("Subscribe", new XElement(M + "Subscribe",
                new XElement(M + "StreamingSubscriptionRequest",
                    new XElement(T + "FolderIds", options.FolderIds.Select(x => new XElement(T + "FolderId", new XAttribute("Id", x)))),
                    new XElement(T + "EventTypes", new[] { "CreatedEvent", "ModifiedEvent", "DeletedEvent", "MovedEvent", "CopiedEvent" }
                        .Select(x => new XElement(T + "EventType", x))))), token).ConfigureAwait(false);
            string? id = (string?)response.Descendants(M + "SubscriptionId").SingleOrDefault();
            if (!EwsMailboxOptions.Id(id)) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            created = new Subscription(this, id!, invalidate);
            creationDispatched = false;
            lock (subscriptionSync)
            {
                if (Volatile.Read(ref closed) != 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                subscription = created; created.Start();
            }
            return created;
        }
        catch
        {
            lock (subscriptionSync)
            {
                // Потерянный ответ создания не даёт идентификатора отписки. Сохраняем допуск закрытым вместо создания другого владельца на сервере.
                subscriptionOutcomeUnknown |= creationDispatched;
                if (created is not null) subscription ??= created;
            }
            if (created is not null) await created.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        finally { lock (subscriptionSync) { subscribing = false; subscribingCompletion!.TrySetResult(); } }
    }

    private sealed class Subscription(EwsMailboxClient owner, string id, Action<MailConversationEvent> invalidate) : IMailConversationSubscription
    {
        private readonly CancellationTokenSource stop = new();
        private readonly object sync = new();
        private Task? run, dispose;
        public DeliveryIssue Failure { get; private set; }
        public void Start() => run = RunAsync();

        private async Task RunAsync()
        {
            Guid requestId = Guid.Empty;
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    requestId = Guid.NewGuid();
                    try { EwsDiagnosticEvents.Started(owner.logger, requestId, "GetStreamingEvents"); } catch { }
                    var started = Stopwatch.GetTimestamp();
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, owner.lifetime.Token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(75));
                    var body = new XElement(M + "GetStreamingEvents", new XElement(M + "SubscriptionIds", new XElement(T + "SubscriptionId", id)),
                        new XElement(M + "ConnectionTimeout", 1));
                    using var request = owner.Request("GetStreamingEvents", (writer, token) => body.WriteToAsync(writer, token));
                    using var response = await owner.client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                    try
                    {
                        EwsDiagnosticEvents.HttpEnded(owner.logger, requestId, "GetStreamingEvents", response.StatusCode,
                        (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                    }
                    catch { }
                    if (!response.IsSuccessStatusCode) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                    await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
                    using var cancelled = new CancellationReadStream(stream, deadline.Token);
                    using var reader = XmlReader.Create(cancelled, new XmlReaderSettings
                    {
                        Async = true,
                        DtdProcessing = DtdProcessing.Prohibit,
                        XmlResolver = null,
                        ConformanceLevel = ConformanceLevel.Fragment,
                        MaxCharactersInDocument = 8 * 1024 * 1024
                    });
                    _ = await reader.ReadAsync().ConfigureAwait(false);
                    while (!reader.EOF)
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Envelope" || reader.NamespaceURI != Soap.NamespaceName)
                        { _ = await reader.ReadAsync().ConfigureAwait(false); continue; }
                        var envelope = (XElement)await XNode.ReadFromAsync(reader, deadline.Token).ConfigureAwait(false);
                        var document = new XDocument(envelope); Validate(document, "GetStreamingEvents");
                        foreach (var notification in document.Descendants(T + "Notification"))
                        {
                            if ((string?)notification.Element(T + "SubscriptionId") != id) throw new DeliveryRefusalException(DeliveryIssue.Denied);
                            foreach (var item in notification.Elements().Where(x => x.Name.LocalName.EndsWith("Event", StringComparison.Ordinal) && x.Name != T + "StatusEvent"))
                            {
                                // Уведомления только делают чтения недействительными. Метаданные и права элемента повторно проверяются при каждом последующем чтении.
                                string eventId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(item.ToString(SaveOptions.DisableFormatting))));
                                invalidate(new(eventId, "*"));
                            }
                        }
                    }
                    // Не даём некорректному серверу, немедленно закрывающему пустые потоки, создать неограниченный напряжённый цикл переподключений.
                    if (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(1))
                        await Task.Delay(TimeSpan.FromSeconds(1), stop.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested || owner.lifetime.IsCancellationRequested) { }
            catch (Exception error)
            {
                try { EwsDiagnosticEvents.Failed(owner.logger, requestId, "GetStreamingEvents", error.GetType().Name, error); } catch { }
                Failure = DeliveryIssue.Unavailable; try { invalidate(new("subscription-unavailable", "*")); } catch { }
            }
        }

        public ValueTask DisposeAsync()
        {
            lock (sync)
            {
                if (dispose?.IsFaulted == true) dispose = null;
                return new(dispose ??= DisposeCoreAsync());
            }
        }
        private async Task DisposeCoreAsync()
        {
            await stop.CancelAsync().ConfigureAwait(false);
            if (run is not null) await run.ConfigureAwait(false);
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                _ = await owner.CallAsync("Unsubscribe", new XElement(M + "Unsubscribe", new XElement(M + "SubscriptionId", id)), deadline.Token).ConfigureAwait(false);
            }
            catch { Failure = DeliveryIssue.CleanupFailed; throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); }
            lock (owner.subscriptionSync) { if (ReferenceEquals(owner.subscription, this)) owner.subscription = null; }
            stop.Dispose();
        }
    }

    // XmlReader has no per-ReadAsync cancellation overload. Bind its underlying reads to the finite request token.
    private sealed class CancellationReadStream(Stream inner, CancellationToken lifetimeToken) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            ReadAsync(buffer.AsMemory(offset, count), token).AsTask();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken);
            return await inner.ReadAsync(buffer, linked.Token).ConfigureAwait(false);
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
