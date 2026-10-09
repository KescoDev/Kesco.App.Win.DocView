using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;

namespace DocView.Tests;

/// <summary>Real eform identities and source admission over controlled ports, never a physical-printer claim.</summary>
public sealed class ElectronicFormPrintTests
{
    private static ElectronicFormPrintFacts Facts() => new(new DocumentNodeContext(1),
        DocumentPropertyRulesTests.Snapshot() with { HasElectronicData = true }, DocumentPropertyRulesTests.Audit, 1, [new(17, "Form", "/reports/test", 1, 9)]);
    private static PrintRequest Request(ElectronicFormPrintPreparation source) => new(Guid.NewGuid(), 1, "controlled-printer", 1,
        PrintOrientation.Portrait, PrintScale.Original, new(0, 0, 0, 0), false, [], source.Selection);
    [Theory]
    [InlineData(0, "https://forms.test/template")]
    [InlineData(1, "https://forms.test/template")]
    [InlineData(2, "https://forms.test/template")]
    [InlineData(3, "https://forms.test/template")]
    [InlineData(4, "/reports/test")]
    public void UnsupportedHtmlOrTypeCannotActivateTheIePoc(int type, string url)
    {
        var facts = Facts(); var selected = facts.Templates[0] with { PrintType = (byte)type, Url = url }; facts = facts with { Templates = [selected] };
        Assert.Equal(DeliveryIssue.Unavailable, Assert.Throws<DeliveryRefusalException>(() =>
            ElectronicFormPrintPolicy.Report(facts, selected, "https://reports.test/exec.asmx", ["https://reports.test"], Guid.NewGuid(), DateTime.Now)).Issue);
    }
    [Fact]
    public async Task ActualReportPaperCannotSilentlyBecomeDriverDefaultPaper()
    {
        var ports = new Ports { ObserveWrongPaper = true }; await using var source = await ports.OpenAsync();
        Assert.Equal(new PrintMargins(0, 0, 0, 0), source.SourceMargins);
        Assert.Equal(DeliveryIssue.Unavailable, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(Request(source), default))).Issue);
        Assert.Equal(0, ports.Renders);
    }

    [Fact]
    public void OriginalHtmlPlaceholderAndPrintMarkersRemainBoundToActualDocument()
    {
        var facts = Facts(); var template = facts.Templates[0] with { PrintType = 3, Url = "https://forms.test/page?custom=" }; facts = facts with { Templates = [template] };
        var command = ElectronicFormPrintPolicy.Html(facts, template, ["https://forms.test"]);
        Assert.Equal("?custom=1", command.BaseUrl.Query); Assert.Contains("docviewprint=1", command.FullUrl.Query); Assert.Contains("docviewtypeid=17", command.FullUrl.Query);
        Assert.Equal(PrintOrientation.Landscape, command.Orientation); Assert.DoesNotContain("id=1&custom", command.BaseUrl.Query);
        template = template with { Url = "https://forms.test/page?id=999" }; facts = facts with { Templates = [template] };
        Assert.Equal(DeliveryIssue.Invalid, Assert.Throws<DeliveryRefusalException>(() => ElectronicFormPrintPolicy.Html(facts, template, ["https://forms.test"])).Issue);
    }
    [Fact]
    public void ReportCommandContainsActualIdsOriginalDtAndCapturedOrigin()
    {
        var facts = Facts(); var command = ElectronicFormPrintPolicy.Report(facts, facts.Templates[0], "https://reports.test/exec.asmx",
            ["https://reports.test"], Guid.NewGuid(), DateTime.Now);
        Assert.Equal(1, command.DocumentId); Assert.Equal(17, command.FormId); Assert.Equal("/reports/test", command.ReportPath);
        Assert.NotEqual(command.VersionFingerprint, ElectronicFormPrintPolicy.Fingerprint(facts with { Origin = new DocumentNodeContext(2) }, facts.Templates[0]));
        Assert.Equal(DeliveryIssue.Unavailable, Assert.Throws<DeliveryRefusalException>(() => ElectronicFormPrintPolicy.Report(facts,
            facts.Templates[0], "https://foreign.test/exec.asmx", ["https://reports.test"], Guid.NewGuid(), DateTime.Now)).Issue);
    }
    [Theory]
    [InlineData("revoked")]
    [InlineData("stale")]
    [InlineData("wrong")]
    [InlineData("cancel")]
    public async Task RefusalBeforeOrAfterRendererDoesNotReachAnyPrinter(string fault)
    {
        var ports = new Ports(); using var cancellation = new CancellationTokenSource();
        if (fault == "revoked") ports.Current = null;
        if (fault == "stale") ports.Current = ports.Current! with { DataModifiedBy = 2 };
        if (fault == "wrong") ports.BadFingerprint = true;
        if (fault == "cancel") cancellation.Cancel();
        await Assert.ThrowsAnyAsync<Exception>(() => ports.OpenAsync(cancellation.Token)); Assert.Equal(0, ports.PrinterReads);
        Assert.Equal(fault == "wrong" ? 1 : 0, ports.Lease.Releases);
    }
    [Fact]
    public async Task PrintOnlyActualRenditionHasNoSyntheticImageOrBusinessAuditAndKeepsBorrowUntilRelease()
    {
        var ports = new Ports(); await using var source = await ports.OpenAsync(); var request = Request(source);
        var local = Assert.IsType<LocalOutputSource>(source.Selection.Items[0].CapturedFacts.Source);
        Assert.Equal(ports.Registration, local.RegistrationId); Assert.Null(request.Form);
        Assert.False(source.Selection.Items[0].CapturedFacts.Rights.Email); Assert.False(source.Selection.Items[0].CapturedFacts.Rights.Download);
        var print = Assert.IsAssignableFrom<IPreparedRasterPrint>(await source.PrepareAsync(request, default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.DisposeAsync()); Assert.Equal(0, ports.Lease.Releases);
        var page = await print.RenderAsync(0, 96, 96, default); Assert.Equal(25.4, page.WidthMillimetres, 5);
        await print.ReleaseAsync(default); await print.ReleaseAsync(default);
        Assert.Equal(DeliveryIssue.Invalid, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(request, default))).Issue);
    }
    [Fact]
    public async Task RevokedDuringRenderCannotReturnPixelsOrRepeatAttempt()
    {
        var ports = new Ports(); await using var source = await ports.OpenAsync(); var print = Assert.IsAssignableFrom<IPreparedRasterPrint>(await source.PrepareAsync(Request(source), default));
        ports.DuringRender = () => ports.Current = null;
        Assert.Equal(DeliveryIssue.Denied, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await print.RenderAsync(0, 96, 96, default))).Issue);
        await print.ReleaseAsync(default);
    }
    private sealed class Lease : IEditingArtifactLease
    {
        public Guid Id { get; } = Guid.NewGuid(); public ImmutableArray<EditingPageGeometry> NativePages => [new(300, 600, 300, 300, EditingCoordinateSpace.Pixels)];
        public EditingOutputFormat PreferredOutput => EditingOutputFormat.Tiff; public long Bytes => 100; public string Sha256 => new('A', 64);
        internal int Releases; public ValueTask DisposeAsync() { Releases++; return ValueTask.CompletedTask; }
    }
    private sealed class Artifact(Ports ports) : IElectronicFormPrintArtifact
    {
        public string VersionFingerprint => ports.BadFingerprint ? new('B', 64) : ElectronicFormPrintPolicy.Fingerprint(Facts(), Facts().Templates[0]);
        public Guid RegistrationId => ports.Registration; public IEditingArtifactLease Lease => ports.Lease;
        public ElectronicFormRenderReceipt? RenderReceipt => ports.ObserveWrongPaper ? new(Guid.NewGuid(), 1, 17, 1, VersionFingerprint,
            Lease.Bytes, Lease.Sha256, [new(300, 600, 25.4, 50.8, 0, 0, 0, 0, 100, 200)]) : null;
        public ValueTask DisposeAsync() => Lease.DisposeAsync();
    }
    private sealed class Ports : IElectronicFormPrintFactsReader, IElectronicFormPrintRenderer, IEditingArtifactRenderer, IPrinterCatalog
    {
        internal ElectronicFormPrintFacts? Current = Facts(); internal readonly Lease Lease = new(); internal Guid Registration = Guid.NewGuid();
        internal bool BadFingerprint, ObserveWrongPaper; internal int PrinterReads, Renders; internal Action? DuringRender;
        internal Task<ElectronicFormPrintPreparation> OpenAsync(CancellationToken token = default) => ElectronicFormPrintPreparation.OpenAsync(Facts(), Facts().Templates[0], this, this, this, this, true, token);
        public Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext origin, int documentId, int actorId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(Current); }
        public Task<IElectronicFormPrintArtifact> RenderAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<IElectronicFormPrintArtifact>(new Artifact(this)); }
        public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view, int width, int height, CancellationToken token)
        { Renders++; DuringRender?.Invoke(); return Task.FromResult(new PageFrame(1, 16, 16, new byte[16 * 16 * 4], 0)); }
        public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token) { PrinterReads++; return ValueTask.FromResult<ImmutableArray<string>>(["controlled-printer"]); }
        public ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token)
        { PrinterReads++; return ValueTask.FromResult(new PrintSurface(794, 1122, 0, 0, 794, 1122, 96, 96)); }
    }
}
