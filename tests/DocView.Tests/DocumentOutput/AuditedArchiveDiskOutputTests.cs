using System.Collections.Immutable;
using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DocumentOutput;

/// <summary>Actual native marked output with synthetic existing-port observations; no SQL/native archive authority is fabricated.</summary>
[Collection("Decoder processes")]
public sealed class AuditedArchiveDiskOutputTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActualMarkedOutputUsesOneOriginalAuditAndFinalFreshRightsWithoutModifyingSource(bool pdf)
    {
        await using var scope = new Scope(); await scope.InitializeAsync(pdf);
        var result = await scope.Workflow.ExecuteAsync(scope.Request, scope.Token);
        var receipt = Assert.Single(result.PublishedFiles); Assert.Equal(1, scope.Ports.Audits); Assert.True(scope.Ports.RightsReads >= 3);
        Assert.Equal(scope.Request.Plan.RawReason, scope.Ports.LastAudit!.Reason.RawValue);
        Assert.Equal(scope.Target, scope.Ports.LastAudit.DestinationDirectory);
        Assert.Equal(11, scope.Ports.LastAudit.DocumentId); Assert.Equal(22, scope.Ports.LastAudit.ImageId);
        Assert.Equal(77, Assert.Single(scope.Source.AuditObservations).Value.AdmissionId);
        string path = Path.Combine(scope.Target, receipt.LogicalFileName);
        const string mark = "00714D50-004D#D-0016-0003";
        if (pdf) { using var document = UglyToad.PdfPig.PdfDocument.Open(path); Assert.Equal(mark, document.Information.Keywords); Assert.Equal(2, document.NumberOfPages); }
        else { using var file = Tiff.Open(path, "r"); Assert.Equal(2, file.NumberOfDirectories()); Assert.Equal(mark, file.GetField(TiffTag.IMAGEDESCRIPTION)[0].ToString()); }
        Assert.Equal(DiskOutputCleanupStatus.Released, Assert.Single(result.Items).Cleanup);
        Assert.Equal(scope.Hash, Hash(scope.Original)); Assert.Equal(0, scope.Publisher.Counters.ReservedStagingBytes);
        var repeat = await scope.Source.AcquireAsync(new(scope.Request, scope.Request.Plan.Items[0]), scope.Token);
        Assert.Null(repeat.Lease); Assert.Equal(1, scope.Ports.Audits); Assert.Single(Directory.GetFiles(scope.Target));
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("denied")]
    [InlineData("post-audit")]
    [InlineData("final-rights")]
    [InlineData("unknown-audit")]
    public async Task StaleDeniedOrUnknownCannotPublishOrReplayAudit(string failure)
    {
        await using var scope = new Scope(); await scope.InitializeAsync(false);
        if (failure == "stale") scope.Ports.Current = scope.Ports.Current with { ModifiedBy = 99 };
        if (failure == "denied") scope.Ports.Mask = 1; // Email alone never grants Download.
        if (failure == "post-audit") scope.Ports.AfterAudit = () => scope.Ports.Current = scope.Ports.Current with { StorageModifiedBy = 99 };
        if (failure == "final-rights") scope.DuringStaging = () => scope.Ports.Mask = 0;
        if (failure == "unknown-audit") scope.Ports.UnknownAudit = true;
        var result = await scope.Workflow.ExecuteAsync(scope.Request, scope.Token); Assert.Empty(result.PublishedFiles);
        Assert.Empty(Directory.GetFiles(scope.Target)); Assert.Equal(scope.Hash, Hash(scope.Original));
        Assert.Equal(failure is "stale" or "denied" ? 0 : 1, scope.Ports.Audits);
        var repeat = await scope.Source.AcquireAsync(new(scope.Request, scope.Request.Plan.Items[0]), scope.Token);
        Assert.Null(repeat.Lease); Assert.Equal(failure is "stale" or "denied" ? 0 : 1, scope.Ports.Audits);
        if (failure == "unknown-audit") Assert.Equal(DocumentReleaseAuditStatus.Unknown, Assert.Single(scope.Source.AuditObservations).Value.Status);
        if (failure == "post-audit") Assert.Equal(DocumentReleaseAuditStatus.Admitted, Assert.Single(scope.Source.AuditObservations).Value.Status);
    }

    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    [Fact]
    public async Task RetainedMarkedOutputCleanupRecoversOriginalBorrowWithoutRepeatingAuditOrPublication()
    {
        await using var scope = new Scope(); await scope.InitializeAsync(false); FileStream? locked = null;
        scope.DuringCommit = () => locked = File.Open(Directory.GetFiles(scope.Work, "*.tif", SearchOption.AllDirectories)
            .Single(path => Path.GetFileNameWithoutExtension(path) != scope.OriginalId.ToString("N")), FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            var result = await scope.Workflow.ExecuteAsync(scope.Request, scope.Token);
            Assert.Single(result.PublishedFiles); Assert.Equal(DiskOutputCleanupStatus.Failed, Assert.Single(result.Items).Cleanup);
            Assert.Equal(1, scope.Ports.Audits);
            locked!.Dispose(); locked = null;
            var recovered = await scope.Workflow.RecoverCleanupAsync(); Assert.Equal(DiskOutputOwnerState.Ready, recovered.State); Assert.Equal(DiskOutputIssue.None, recovered.Issue);
            Assert.Single(Directory.GetFiles(scope.Target)); Assert.Equal(1, scope.Ports.Audits);
            Assert.Equal(scope.Hash, Hash(scope.Original)); Assert.True(await scope.Provider.IsCacheSourceCurrentAsync(scope.OriginalLease, scope.Token));
        }
        finally { locked?.Dispose(); await scope.Workflow.RecoverCleanupAsync(); }
    }
    private sealed class Scope : IAsyncDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-ArchiveOutput-" + Guid.NewGuid().ToString("N"));
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromMinutes(3));
        internal string Target => Path.Combine(root, "target");
        internal string Work => Path.Combine(root, "work");
        internal Guid OriginalId => original!.Id;
        internal IEditingArtifactLease OriginalLease => original!;
        internal string Original { get; private set; } = "";
        internal string Hash { get; private set; } = "";
        internal CancellationToken Token => deadline.Token;
        internal readonly Ports Ports = new();
        internal ProcessEditingArtifactProvider Provider { get; }
        internal LocalDiskOutputPublisher Publisher { get; }
        internal AuditedArchiveDiskOutputSource Source { get; private set; } = null!;
        internal DiskOutputWorkflow Workflow { get; private set; } = null!;
        internal DiskOutputRequest Request { get; private set; } = null!;
        internal Action? DuringStaging, DuringCommit;
        private IEditingArtifactLease? original;
        private LocalDiskOutputRegistration? registration;
        internal Scope()
        {
            Directory.CreateDirectory(Target);
            Provider = new(Path.Combine(root, "work"), Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            Publisher = new(faultHook: (step, _, _) => { if (step == LocalDiskOutputStep.StagingCreated) DuringStaging?.Invoke(); if (step == LocalDiskOutputStep.Committed) DuringCommit?.Invoke(); return ValueTask.CompletedTask; });
        }
        internal async Task InitializeAsync(bool pdf)
        {
            Original = Path.Combine(root, pdf ? "original.pdf" : "original.tif");
            if (pdf) FixtureCorpus.WritePdf(Original); else FixtureCorpus.WriteTiff(Original, 64, 96, 3);
            Hash = AuditedArchiveDiskOutputTests.Hash(Original);
            using var choice = Provider.RegisterImport(Original); original = await Provider.OpenImportAsync(choice.Selection, Token);
            DateTime instant = new(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc);
            Ports.Current = new(22, 11, instant, 3, instant, 3, 0, instant, 3, pdf ? "PDF" : "TIF", 3, original.Bytes, null, "");
            Guid itemId = Guid.NewGuid(); var facts = new OutputItemFacts(itemId, new ArchiveOutputSource(11, 22), Guid.NewGuid(), 0, true, new(true, false, false), new(true, false, false));
            ImmutableArray<EditingPage> pages = [new(Guid.NewGuid(), original.Id, 2, original.NativePages[2], new(0), original.NativePages[2].Bounds),
                new(Guid.NewGuid(), original.Id, 0, original.NativePages[0], new(0), original.NativePages[0].Bounds)];
            var item = new OutputSelectionItem(facts, true, new("fixture", "release", false, "release", true, 0, ""), OutputContentKind.Paged,
                new(0, pages, pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff, false, false, false, false), [new(original.Id, 3)], OutputPageChoice.All, []);
            var plan = OutputPlanBuilder.Build(new(OutputTransport.Download, "fixture reason", [item]), [facts]).Plan!;
            registration = await Publisher.RegisterDestinationAsync(Target, true, Token); Request = new(Guid.NewGuid(), plan, registration.Destination);
            var admission = new DocumentReleaseAdmission(Ports, Ports, Ports, NullLogger<DocumentReleaseAdmission>.Instance);
            var fresh = new ArchiveDiskReleaseFacts(Provider, Ports, admission, new DocumentNodeContext(3),
                new Dictionary<Guid, (DocumentImageMetadata, IEditingArtifactLease)> { [itemId] = (Ports.Current, original) });
            Source = new(Provider, Request, fresh, admission, new Dictionary<Guid, IEditingArtifactLease> { [itemId] = original }, 3, "fixture-machine", Target);
            Workflow = new(Source, Publisher, fresh);
        }
        public async ValueTask DisposeAsync()
        {
            if (Workflow is not null) await Workflow.DisposeAsync(); if (Source is not null) await Source.DisposeAsync();
            if (original is not null) await original.DisposeAsync(); if (registration is not null) await registration.DisposeAsync();
            await Provider.DisposeAsync(); await Publisher.DisposeAsync(); deadline.Dispose();
            string path = Path.GetFullPath(root);
            if (!string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(path).StartsWith("DocView-ArchiveOutput-", StringComparison.Ordinal)) throw new InvalidOperationException("Invalid test root.");
            Directory.Delete(path, true);
        }
    }
    private sealed class Ports : IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector, IArchiveDownloadAuditWriter, IDocumentContentReader
    {
        internal DocumentImageMetadata Current = null!;
        internal int Mask = 2, Audits, RightsReads;
        internal bool UnknownAudit;
        internal Action? AfterAudit;
        internal DocumentReleaseAuditRequest? LastAudit;
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Assert.Equal(11, documentId); RightsReads++; return Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(Mask))); }
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string rawReason, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Completed(DocumentReleaseProjectedReason.FromProjection(rawReason, rawReason.Trim()))); }
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Audits++; LastAudit = request; AfterAudit?.Invoke(); return Task.FromResult(UnknownAudit ? DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.TimedOut) : DocumentReleaseAuditResult.Admitted(77)); }
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentContentSnapshot?>(new(documentId, Current.ImageId, false, [Current])); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext origin, int documentId, int imageId, int page, CancellationToken token) => throw new NotSupportedException();
    }
    private sealed class NoArchiveReads : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext origin, int documentId, int imageId, CancellationToken token) => throw new NotSupportedException();
    }
}
