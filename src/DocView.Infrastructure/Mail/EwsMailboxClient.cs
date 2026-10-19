using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Ограниченный адаптер SOAP EWS 2010 SP1/2013 одного разрешённого оператора без Graph/SMTP и администрирования учётной записи.</summary>
/// <remarks>HttpClient is borrowed. The correlation callback belongs to B13/B14's original audit owner and
/// must resolve persisted intent-to-LogEmail rows without preparing/auditing again. Dispose drains subscriptions
/// and in-flight requests before composition disposes HttpClient. Provider strings never become diagnostics.</remarks>
public sealed partial class EwsMailboxClient : IMailTransport, IEwsConversationReader, IAsyncDisposable
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace M = "http://schemas.microsoft.com/exchange/services/2006/messages";
    private static readonly XNamespace T = "http://schemas.microsoft.com/exchange/services/2006/types";
    private readonly HttpClient client;
    private readonly EwsMailboxOptions options;
    private readonly ILogger<EwsMailboxClient> logger;
    private readonly Func<Guid, int, string, string, CancellationToken, ValueTask> correlate;
    private readonly Func<int, int, MailConversation, CancellationToken, ValueTask<bool>>? authorizeResponse;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim requests = new(2, 2);
    private readonly object subscriptionSync = new();
    private Subscription? subscription;
    private int closed;
    private Task? disposeTask;

    /// <summary>Связывает существующих владельцев транспорта и аудита; создание не выполняет сетевых операций и SQL.</summary>
    public EwsMailboxClient(HttpClient client, EwsMailboxOptions options,
        Func<Guid, int, string, string, CancellationToken, ValueTask> correlate,
        Func<int, int, MailConversation, CancellationToken, ValueTask<bool>>? authorizeResponse = null,
        ILogger<EwsMailboxClient>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client); ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(correlate); options.Validate();
        this.client = client; this.options = options; this.correlate = correlate;
        this.authorizeResponse = authorizeResponse;
        this.logger = logger ?? NullLogger<EwsMailboxClient>.Instance;
    }

    private void Actor(int actor)
    {
        if (actor != options.ActorId || Volatile.Read(ref closed) != 0)
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
    }

    private async Task<XDocument> CallAsync(string operation, XElement body, CancellationToken token) =>
        await CallAsync(operation, (writer, cancellation) => body.WriteToAsync(writer, cancellation), token).ConfigureAwait(false);

    private async Task<XDocument> CallAsync(string operation, Func<XmlWriter, CancellationToken, Task> body, CancellationToken token)
    {
        Guid requestId = Guid.NewGuid(); var watch = System.Diagnostics.Stopwatch.StartNew();
        try { EwsDiagnosticEvents.Started(logger, requestId, operation); } catch { }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        await requests.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            using var request = Request(operation, body);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            try { EwsDiagnosticEvents.HttpEnded(logger, requestId, operation, response.StatusCode, watch.ElapsedMilliseconds); } catch { }
            if (response.StatusCode != HttpStatusCode.OK) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            await using var input = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var bytes = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await input.ReadAsync(buffer, deadline.Token).ConfigureAwait(false)) != 0)
            {
                if (bytes.Length + count > 8 * 1024 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
                await bytes.WriteAsync(buffer.AsMemory(0, count), deadline.Token).ConfigureAwait(false);
            }
            bytes.Position = 0;
            using var reader = XmlReader.Create(bytes, new XmlReaderSettings
            { Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024 });
            var document = await XDocument.LoadAsync(reader, LoadOptions.None, deadline.Token).ConfigureAwait(false);
            try
            {
                foreach (var code in document.Descendants(M + "ResponseCode").Take(128))
                    EwsDiagnosticEvents.ProtocolEnded(logger, requestId, operation, EwsDiagnosticEvents.Classify(code.Value));
            }
            catch { }
            Validate(document, operation);
            return document;
        }
        catch (OperationCanceledException)
        { try { EwsDiagnosticEvents.Refused(logger, requestId, operation, token.IsCancellationRequested ? DeliveryIssue.Cancelled : DeliveryIssue.TimedOut); } catch { } throw; }
        catch (DeliveryRefusalException refusal)
        { try { EwsDiagnosticEvents.Refused(logger, requestId, operation, refusal.Issue); } catch { } throw; }
        catch (Exception error)
        { try { EwsDiagnosticEvents.Failed(logger, requestId, operation, error.GetType().Name, error); } catch { } throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
        finally { requests.Release(); }
    }

    private HttpRequestMessage Request(string operation, Func<XmlWriter, CancellationToken, Task> body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint);
        request.Headers.ExpectContinue = true;
        request.Headers.Add("SOAPAction", '"' + M.NamespaceName + "/" + operation + '"');
        request.Content = new SoapContent(options.ServerVersion, body,
            operation is "GetFolder" or "GetItem" or "FindItem" or "GetAttachment" or "GetStreamingEvents");
        return request;
    }

    private static void Validate(XDocument document, string operation)
    {
        var responses = document.Root?.Element(Soap + "Body")?.Element(M + (operation + "Response"))?
            .Element(M + "ResponseMessages")?.Elements().ToArray();
        if (document.Root?.Name != Soap + "Envelope" || responses is not { Length: > 0 and <= 128 } ||
            responses.Any(x => x.Name != M + (operation + "ResponseMessage") ||
                !((string?)x.Attribute("ResponseClass") == "Success" && (string?)x.Element(M + "ResponseCode") == "NoError" ||
                  operation == "Unsubscribe" && (string?)x.Attribute("ResponseClass") == "Error" &&
                  (string?)x.Element(M + "ResponseCode") == "ErrorSubscriptionNotFound")))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
    }

    private static XElement Field(string name) => new(T + "FieldURI", new XAttribute("FieldURI", name));
    private static XElement UidField() => new(T + "ExtendedFieldURI", new XAttribute("PropertyTag", "0x0001"), new XAttribute("PropertyType", "String"));
    private static XElement Equal(XElement field, string value) => new(T + "IsEqualTo", field,
        new XElement(T + "FieldURIOrConstant", new XElement(T + "Constant", new XAttribute("Value", value))));
    private static string Identifier(XElement? element, string attribute = "Id") =>
        EwsMailboxOptions.Id((string?)element?.Attribute(attribute)) ? (string)element!.Attribute(attribute)! :
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);

    /// <summary>Закрывает допуск, отменяет подписку и запросы и дожидается их; заимствованный HttpClient остаётся у сборки зависимостей.</summary>
    public ValueTask DisposeAsync()
    {
        lock (subscriptionSync)
        {
            if (disposeTask?.IsFaulted == true) disposeTask = null;
            return new(disposeTask ??= DisposeCoreAsync());
        }
    }
    private async Task DisposeCoreAsync()
    {
        Interlocked.Exchange(ref closed, 1);
        Task? admission; lock (subscriptionSync) admission = subscribingCompletion?.Task;
        if (admission is not null) await admission.ConfigureAwait(false);
        Subscription? owned; lock (subscriptionSync) owned = subscription;
        bool unsubscribed = false;
        try
        {
            if (owned is not null) await owned.DisposeAsync().ConfigureAwait(false);
            if (subscriptionOutcomeUnknown) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            unsubscribed = true;
        }
        finally
        {
            // A failed Unsubscribe keeps its stopped subscription and cleanup channel for an explicit close retry.
            // Admission is already closed; existing finite requests are still awaited before returning the failure.
            if (unsubscribed) await lifetime.CancelAsync().ConfigureAwait(false);
            await requests.WaitAsync().ConfigureAwait(false);
            await requests.WaitAsync().ConfigureAwait(false);
            requests.Release(2);
            if (unsubscribed) lifetime.Dispose();
        }
    }

    // Serializes attachment bytes directly from the borrowed handles, not a second complete mail buffer.
    // Repeated transport serialization is refused: an authentication/retry handler cannot reread/send content silently.
    private sealed class SoapContent : HttpContent
    {
        private readonly string version;
        private readonly Func<XmlWriter, CancellationToken, Task> body;
        private int used;
        private readonly bool replayableRead;
        public SoapContent(string version, Func<XmlWriter, CancellationToken, Task> body, bool replayableRead)
        {
            this.version = version; this.body = body; this.replayableRead = replayableRead;
            Headers.ContentType = new MediaTypeHeaderValue("text/xml") { CharSet = "utf-8" };
        }
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => WriteAsync(stream, default);
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken token) => WriteAsync(stream, token);
        private async Task WriteAsync(Stream stream, CancellationToken token)
        {
            if (Interlocked.Exchange(ref used, 1) != 0 && !replayableRead) throw new InvalidOperationException("EWS request replay refused.");
            using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Async = true, Encoding = new UTF8Encoding(false), CloseOutput = false });
            await writer.WriteStartElementAsync("s", "Envelope", Soap.NamespaceName).ConfigureAwait(false);
            await writer.WriteAttributeStringAsync("xmlns", "t", null, T.NamespaceName).ConfigureAwait(false);
            await writer.WriteAttributeStringAsync("xmlns", "m", null, M.NamespaceName).ConfigureAwait(false);
            await writer.WriteStartElementAsync("s", "Header", Soap.NamespaceName).ConfigureAwait(false);
            await new XElement(T + "RequestServerVersion", new XAttribute("Version", version)).WriteToAsync(writer, default).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteStartElementAsync("s", "Body", Soap.NamespaceName).ConfigureAwait(false);
            await body(writer, token).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
        }
    }
}
