using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.Printing;

public sealed class DeviceContractTests
{
    [Fact]
    public void UdcDispatchCaptureRejectsSelectionOrFormSubstitutionAndRequiresActualJobId()
    {
        var request = PrintWorkflowTests.Request();
        var item = request.Selection.Items[0];
        request = request with
        {
            Selection = request.Selection with
            {
                Items = [item with
            { CapturedFacts = item.CapturedFacts with { Source = new ArchiveOutputSource(42, 99) } }]
            }
        };
        var capture = new UdcPrintCapture(request.IntentId, 42, 99, 0, DateTime.UtcNow, Path.Combine(Path.GetTempPath(), "DocView.exe"));
        Assert.True(capture.Matches(request));
        Assert.False((capture with { ImageId = 100 }).Matches(request));
        Assert.False((capture with { DocumentId = 43 }).Matches(request));
        Assert.False(capture.Matches(request with { Form = new(7, "ru", "v1") }));
        Assert.False(capture.Matches(request with { IntentId = Guid.NewGuid() }));
        Assert.Throws<ArgumentException>(() => capture.ObserveJob(7, "printer", 0));
        var pending = capture.ObserveJob(7, "printer", 12);
        Assert.Equal(12, pending.JobId); Assert.Equal(99, pending.ImageId); Assert.True(pending.IsValid());
    }

    [Fact]
    public void UdcOriginalIdentityNeverUsesCurrentDocumentOrForeignForm()
    {
        Guid intent = Guid.NewGuid();
        string name = UdcPendingJob.CreateFileName(intent, 42, 7);
        Assert.Equal(name, UdcPendingJob.CreateFileName(intent, 42, 7));
        Assert.NotEqual(name, UdcPendingJob.CreateFileName(Guid.NewGuid(), 42, 7));
        var capture = new UdcPendingJob(intent, 8, "test", 14, 42, 10, 7, name, DateTime.UtcNow);
        Assert.True(capture.IsValid());
        Assert.False((capture with { DocumentId = 43 }).IsValid());
        Assert.False((capture with { PrintedFormId = 8 }).IsValid());
        Assert.False((capture with { JobId = 0 }).IsValid());
        Assert.False((capture with { FileName = "../" + name }).IsValid());
    }

    [Fact]
    public void UdcProfileRequiresOriginalLocalCallbackAndKnownV6Contract()
    {
        string executable = Path.Combine(Path.GetTempPath(), "DocView.exe");
        var profile = new UdcProfileSnapshot(6, 200, 200, 3, @"&[TEMP]\Documents", "&[DocName(0)].&[ImageType]",
            true, executable, "\"&[OutFile(0)]\"", 1, 3);
        Assert.True(UdcCallbackInspector.MatchesLegacyProfile(profile, executable));
        foreach (var wrong in new[] { profile with { Format = 7 }, profile with { LocationMode = 0 },
            profile with { PostProcessingMode = 0 }, profile with { CallbackApplication = executable + "other.exe" },
            profile with { CallbackArguments = "other" }, profile with { ResolutionY = 300 },
            profile with { FolderPattern = @"\\foreign\share" }, profile with { Version = 7 }, profile with { Overwrite = false } })
            Assert.False(UdcCallbackInspector.MatchesLegacyProfile(wrong, executable));
    }

    [Fact]
    public async Task Pdf24CannotReadSourceBeforeExplicitDeploymentAndLayoutAdmission()
    {
        var request = PrintWorkflowTests.Request() with { Copies = 1 };
        var prepared = new Prepared(request);
        await using var disabled = new Pdf24PrintAdapter("unconfigured", "", 7, request.Printer);
        Assert.Equal(DeliveryIssue.Denied, (await disabled.SubmitAsync(prepared, default)).Issue);
        await using var unverified = new Pdf24PrintAdapter("unconfigured", "", 7, request.Printer, true);
        Assert.Equal(DeliveryIssue.Unavailable, (await unverified.SubmitAsync(prepared, default)).Issue);
        await using var multiple = new Pdf24PrintAdapter("unconfigured", "", 7, request.Printer, true, true);
        Assert.Equal(DeliveryIssue.Unavailable, (await multiple.SubmitAsync(new Prepared(request with { Copies = 2 }), default)).Issue);
        Assert.Equal(DeliveryState.Unknown, (await multiple.ReconcileAsync(request.IntentId, 7, default)).State);
        Assert.False(await multiple.CancelAsync("unknown", default));
    }

    private sealed class Prepared(PrintRequest request) : IPreparedPdf24Print
    {
        public PrintRequest Request => request;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public Stream Pdf => throw new InvalidOperationException("No source read before deployment admission.");
        public long PdfLength => throw new InvalidOperationException("No source read before deployment admission.");
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
}
