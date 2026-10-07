using DocView.Application;
using DocView.Domain;
using DocView.Simulation;
using DocView.Tests.DocumentOutput;

namespace DocView.Tests.Printing;

public sealed class PrintWorkflowTests
{
    [Fact]
    public async Task UnknownPrintNeverAutomaticallyRepeatsAndPrintRightsRemainIndependent()
    {
        var request = Request(); var producer = new SimulatedPrintPreparation([.. request.Selection.Items.Select(x => x.CapturedFacts)]);
        var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var flow = new PrintWorkflow(owner, producer, new SimulatedPrintAdapter(endpoint));
        Assert.Equal(DeliveryState.Unknown, (await flow.SubmitAsync(request, default)).State);
        Assert.Equal(DeliveryState.Unknown, (await flow.SubmitAsync(request, default)).State);
        Assert.Equal(1, endpoint.Effects); Assert.Equal(0, producer.Held);
        Assert.Equal(DeliveryState.Accepted, (await flow.ReconcileAsync(request.IntentId, request.ActorId, default)).State);
        producer.CurrentFacts = x => x with { Rights = new(true, true, false) };
        Assert.Equal(DeliveryIssue.Denied, (await flow.SubmitAsync(request with { IntentId = Guid.NewGuid() }, default)).Issue);
        Assert.Equal(1, endpoint.Effects);
    }

    [Theory]
    [InlineData("copies")]
    [InlineData("printer")]
    [InlineData("margin")]
    [InlineData("page")]
    [InlineData("transport")]
    public async Task InvalidLayoutOrSelectionHasNoDriverEffect(string change)
    {
        var request = Request(); request = change switch
        {
            "copies" => request with { Copies = 0 }, "printer" => request with { Printer = " " },
            "margin" => request with { Margins = new(double.NaN, 0, 0, 0) },
            "transport" => request with { Selection = request.Selection with { Transport = OutputTransport.Download } },
            _ => request with { Selection = request.Selection with { Items = [request.Selection.Items[0] with { PageChoice = OutputPageChoice.Selected, SelectedPageIds = [Guid.NewGuid()] }] } }
        };
        var endpoint = new SimulatedDeliveryEndpoint(); await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var producer = new SimulatedPrintPreparation([.. request.Selection.Items.Select(x => x.CapturedFacts)]);
        Assert.Equal(DeliveryState.NotStarted, (await new PrintWorkflow(owner, producer, new SimulatedPrintAdapter(endpoint)).SubmitAsync(request, default)).State);
        Assert.Equal(0, endpoint.Effects);
    }

    [Fact]
    public async Task LazyPreviewIsBoundedAndUnavailableEformDoesNotPretendToRender()
    {
        var request = Request(); var producer = new SimulatedPrintPreparation([.. request.Selection.Items.Select(x => x.CapturedFacts)]);
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var endpoint = new SimulatedDeliveryEndpoint();
        var flow = new PrintWorkflow(owner, producer, new SimulatedPrintAdapter(endpoint));
        var frame = await flow.PreviewAsync(request, request.Selection.Items[0].Editing!.Pages[0].Id, default); FeaturePreviewRules.Validate(frame);
        Assert.Equal(0, producer.Held); Assert.Equal(0, endpoint.Effects);
        var unsupported = await flow.SubmitAsync(request with { Form = new(1, "ru", "v1") }, default);
        Assert.Equal(DeliveryIssue.Unavailable, unsupported.Issue); Assert.Equal(0, endpoint.Effects);
    }

    [Theory]
    [InlineData("#12.tif", 12, 0)]
    [InlineData("#12(2)#34(1).tif", 12, 34)]
    [InlineData("../#12.tif", 0, 0)]
    [InlineData("#12.pdf", 0, 0)]
    [InlineData("#2147483648.tif", 0, 0)]
    [InlineData("#12#0.tif", 0, 0)]
    public void UdcCallbackPreservesDocumentNotImageIdentityAndRejectsMalformedNames(string name, int doc, int type)
    { var result = UdcFileIdentity.Parse(name); if (doc == 0) Assert.Null(result); else Assert.Equal(new(doc, type), result); }

    [Fact]
    public async Task SyntheticPrintPdfOpensIndependentlyWithCapturedOrderCopiesAndAnnotationIntent()
    {
        var root = Path.Combine(Path.GetTempPath(), "docview-b16-pdf-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var request = Request(); var producer = new SimulatedPrintPreparation([.. request.Selection.Items.Select(x => x.CapturedFacts)]);
            var endpoint = new SimulatedDeliveryEndpoint(); var adapter = new SyntheticPrintPdfAdapter(endpoint, root);
            await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
            var result = await new PrintWorkflow(owner, producer, adapter).SubmitAsync(request, default);
            Assert.Equal(DeliveryState.Accepted, result.State); Assert.Equal(0, producer.Held);
            using var independent = UglyToad.PdfPig.PdfDocument.Open(adapter.ResolveOutput(request.IntentId));
            Assert.Equal(3, independent.NumberOfPages);
            foreach (var value in new[] { (Page: 1, Source: 3), (Page: 2, Source: 1), (Page: 3, Source: 2) })
            {
                var text = independent.GetPage(value.Page).Text; Assert.Contains("Page " + value.Source, text);
                Assert.Contains("copies 2", text); Assert.Contains("Annotations shown; groups 1", text);
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    internal static PrintRequest Request()
    {
        var item = OutputFixtures.Paged(); return new(Guid.NewGuid(), 7, "SIMULATOR", 2, PrintOrientation.Landscape, PrintScale.Original,
            new(1, 2, 3, 4), true, ["Synthetic group"], new(OutputTransport.Print, "synthetic reason", [item]));
    }
}
