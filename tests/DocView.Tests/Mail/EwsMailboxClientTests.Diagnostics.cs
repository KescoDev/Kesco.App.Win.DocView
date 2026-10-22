using System.Net;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging;

namespace DocView.Tests.Mail;

public sealed partial class EwsMailboxClientTests
{
    [Theory]
    [InlineData("http")]
    [InlineData("protocol")]
    [InlineData("unknown")]
    [InlineData("lost")]
    public async Task CommonJournalDistinguishesHttpProtocolAndLostDispatchWithoutLeakingProviderContent(string fault)
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions
        { Directory = directory.Path, DisableAnonymization = false });
        using var factory = new LoggerFactory([sink]); var draft = MailWorkflowTests.Draft(); var wire = new Wire(draft.IntentId);
        switch (fault)
        {
            case "http": wire.FailureStatus = HttpStatusCode.Unauthorized; break;
            case "protocol": wire.ResponseCode = "ErrorAccessDenied"; break;
            case "unknown": wire.ResponseCode = "private-credential-payload"; break;
            default: wire.LoseSend = true; break;
        }
        using var http = new HttpClient(wire);
        await using var ews = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask,
            logger: factory.CreateLogger<EwsMailboxClient>());
        var diagnosed = new DiagnosedMailTransport(ews, factory.CreateLogger<DiagnosedMailTransport>());
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var result = await new MailWorkflow(delivery, Producer(draft), diagnosed).SendAsync(draft, default);
        Assert.Equal(fault == "lost" ? DeliveryState.Unknown : DeliveryState.NotStarted, result.State);
        Assert.Equal(fault == "lost" ? 3 : 1, wire.Calls.Count);
        await sink.DisposeAsync(); string all = string.Join('\n', directory.Lines);
        Assert.Contains(fault switch { "http" => "Unauthorized", "protocol" => "AccessDenied", "unknown" => "Unknown", _ => "HttpRequestException" }, all);
        foreach (string privateValue in new[] { draft.HtmlBody, draft.Subject, draft.Sender.Address, "ews.example.invalid", "private-credential-payload", "private external provider text", "Synthetic lost acknowledgement" })
            Assert.DoesNotContain(privateValue, all);
        foreach (string line in directory.Lines.Where(line => line.Contains("EWS request", StringComparison.Ordinal)))
        {
            using var json = JsonDocument.Parse(line); var fields = json.RootElement.GetProperty("Properties");
            Assert.Equal(draft.IntentId, fields.GetProperty("OperationId").GetGuid());
            Assert.NotEqual(Guid.Empty, fields.GetProperty("RequestId").GetGuid());
        }
    }
}
