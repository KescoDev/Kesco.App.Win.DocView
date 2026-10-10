using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.DesktopIntegration;

public sealed class FormUdcIdentityTests
{
    [Fact]
    public async Task ImagelessFormRetainsActualDocumentFormAndExactRenditionAcrossRestart()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-form-udc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var registration = Guid.NewGuid(); var request = Request(registration);
            var capture = new UdcPrintCapture(request.IntentId, 42, 0, 17, DateTime.UtcNow, Path.Combine(Path.GetTempPath(), "DocView.exe"), registration);
            Assert.True(capture.Matches(request));
            Assert.False((capture with { FormRenditionRegistration = Guid.NewGuid() }).Matches(request));
            Assert.False((capture with { PrintedFormId = 0 }).Matches(request));
            Assert.False((capture with { ImageId = 99 }).Matches(request));
            var store = new FileUdcJobStore(root); var prepared = await store.PrepareAsync(request, capture, default);
            await store.MarkDispatchedAsync(prepared, default); await store.ObserveJobAsync(request.IntentId, request.ActorId, 123, default);
            var retained = (await new FileUdcJobStore(root).ReadAsync(request.IntentId, default))!;
            Assert.Equal(capture, retained.Target); Assert.Equal(42, retained.Pending.DocumentId);
            Assert.Equal(0, retained.Pending.ImageId); Assert.Equal(17, retained.Pending.PrintedFormId);
        }
        finally
        {
            if (Directory.Exists(root)) { foreach (var file in Directory.EnumerateFiles(root)) File.Delete(file); Directory.Delete(root); }
        }
    }

    [Fact]
    public void ArchiveImageRemainsExactAndCannotAcquireFormRegistration()
    {
        var original = Printing.PrintWorkflowTests.Request(); var item = original.Selection.Items.Single();
        var request = original with { Selection = original.Selection with { Items = [item with { CapturedFacts = item.CapturedFacts with { Source = new ArchiveOutputSource(42, 99) } }] } };
        var capture = new UdcPrintCapture(request.IntentId, 42, 99, 0, DateTime.UtcNow, Path.Combine(Path.GetTempPath(), "DocView.exe"));
        Assert.True(capture.Matches(request)); Assert.False((capture with { ImageId = 98 }).Matches(request));
        Assert.False((capture with { FormRenditionRegistration = Guid.NewGuid() }).Matches(request));
    }

    private static PrintRequest Request(Guid registration)
    {
        var original = Printing.PrintWorkflowTests.Request(); var item = original.Selection.Items.Single();
        return original with { Form = null, Selection = original.Selection with { Items = [item with { CapturedFacts = item.CapturedFacts with { Source = new LocalOutputSource(registration, OutputLocalProvenance.FreeFile) } }] } };
    }
}
