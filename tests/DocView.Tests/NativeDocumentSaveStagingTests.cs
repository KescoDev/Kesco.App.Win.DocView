using System.Collections.Immutable;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DocView.Tests;

/// <summary>Actual native filesystem worker protocol over owned synthetic roots; SQL observations are explicitly mocked.</summary>
[Collection("Decoder processes")]
public sealed class NativeDocumentSaveStagingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReloadedPrintedReplacementInventoryRetainsExactJournalIdentityBeforePhysicalInspection(bool pdf)
    {
        await using var scope = new Scope(); await scope.InitializeAsync(pdf, printedReplacement: true);
        var stage = await scope.StageAsync();
        string canonical = PrivateArchiveStageProtocol.ResolveNativeImage(scope.ArchiveRoot, 12345, scope.Descriptor);
        Directory.CreateDirectory(Path.GetDirectoryName(canonical)!);
        File.Move(PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor), canonical);
        await scope.AdvanceAsync(DocumentSavePhase.DispatchIntent);
        await scope.AdvanceAsync(DocumentSavePhase.ServerReturned, new(71, 12345));
        var reloaded = await scope.ReloadAsync();
        Assert.NotEqual(scope.Entry, reloaded); // The original generated record comparison rejects equivalent nonempty arrays.
        Assert.Equal(new[] { 430 }, reloaded.ReplacedPrintedImageIds);
        Assert.True(DocumentSaveJournalRules.HasSameRecord(scope.Entry, reloaded));
        var probe = await scope.Boundary().ProbeAsync(reloaded, scope.Token);
        Assert.NotNull(probe); Assert.True(DocumentSaveJournalRules.ConfirmsContent(reloaded, probe));
        Assert.Equal(2, scope.Repository.MetadataReads); Assert.Equal(0, scope.Repository.Dispatches);
        Assert.Equal(scope.Artifact.Sha256, Hash(canonical)); Assert.Equal(scope.SourceHash, Hash(scope.Original));
        // Physical inspection remains mandatory even though equivalent journal collection instances are accepted.
        using (var tamper = new FileStream(canonical, FileMode.Append, FileAccess.Write)) tamper.WriteByte(1);
        var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => scope.Boundary().ProbeAsync(reloaded, scope.Token));
        Assert.Equal(DocumentSaveIssue.InvalidReceipt, error.Issue); Assert.Equal(0, scope.Repository.Dispatches);
    }

    [Theory]
    [InlineData("PrintedIds")]
    [InlineData("Revision")]
    [InlineData("Artifact")]
    [InlineData("StageToken")]
    [InlineData("ExpectedImage")]
    [InlineData("Required")]
    public async Task ReloadedPrintedReplacementStillRejectsChangedIntentOrEvidenceBeforeInspect(string changedField)
    {
        await using var scope = new Scope(); await scope.InitializeAsync(false, printedReplacement: true);
        var stage = await scope.StageAsync();
        string canonical = PrivateArchiveStageProtocol.ResolveNativeImage(scope.ArchiveRoot, 12345, scope.Descriptor);
        Directory.CreateDirectory(Path.GetDirectoryName(canonical)!);
        File.Move(PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor), canonical);
        await scope.AdvanceAsync(DocumentSavePhase.DispatchIntent);
        await scope.AdvanceAsync(DocumentSavePhase.ServerReturned, new(71, 12345));
        var original = await scope.ReloadAsync();
        var changed = changedField switch
        {
            "PrintedIds" => original with { ReplacedPrintedImageIds = [431] },
            "Revision" => original with { Revision = original.Revision + 1 },
            "Artifact" => original with { Artifact = original.Artifact! with { Sha256 = new string('B', 64) } },
            "StageToken" => original with { StageToken = Guid.NewGuid() },
            "ExpectedImage" => original with { ExpectedImage = new(8, 0, false) },
            "Required" => original with { Required = original.Required | DocumentSaveRequiredSteps.Links },
            _ => throw new InvalidOperationException()
        };
        Assert.False(DocumentSaveJournalRules.HasSameRecord(original, changed));
        var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => scope.Boundary().ProbeAsync(changed, scope.Token));
        Assert.Equal(DocumentSaveIssue.Conflict, error.Issue); Assert.Equal(0, scope.Repository.Dispatches);
        Assert.Equal(scope.Artifact.Sha256, Hash(canonical));
    }
    [Theory]
    [InlineData("обычный документ.pdf")]
    [InlineData("source with spaces.pdf")]
    public async Task LocalPdfNewDocumentStageAndReadbackPreserveSourceWithUnicodePaths(string sourceName)
    {
        await using var scope = new Scope(); await scope.InitializeAsync(true, sourceFileName: sourceName);
        Assert.Equal(DocumentSaveMode.NewDocument, scope.Entry.Mode);
        var stage = await scope.StageAsync();
        await scope.Staging.VerifyAsync(scope.Entry.OperationId, stage, scope.Token);
        string staged = PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor);
        string canonical = PrivateArchiveStageProtocol.ResolveNativeImage(scope.ArchiveRoot, 12345, scope.Descriptor);
        Directory.CreateDirectory(Path.GetDirectoryName(canonical)!);
        File.Move(staged, canonical); // Controlled port models a server move, not actual SQL/master execution.
        await scope.AdvanceAsync(DocumentSavePhase.DispatchIntent);
        await scope.AdvanceAsync(DocumentSavePhase.ServerReturned, new(71, 12345));
        var observed = await scope.Boundary().ProbeAsync(scope.Entry, scope.Token);
        Assert.NotNull(observed); Assert.True(observed.ContentConfirmed);
        Assert.Equal(scope.Artifact.Pages, observed.Artifact.Pages);
        Assert.Equal(scope.Artifact.Sha256, Hash(canonical));
        Assert.Equal(scope.SourceHash, Hash(scope.Original));
        Assert.Equal(0, scope.Repository.Dispatches);
    }
    [Fact]
    public async Task LockedOwnedStageRetainsWindowsCauseAndReadOnlyVerificationCanResume()
    {
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(logs.Path);
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        await using var scope = new Scope(logging); await scope.InitializeAsync(false);
        var stage = await scope.StageAsync();
        string path = PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => scope.Staging.VerifyAsync(scope.Entry.OperationId, stage, scope.Token));
            Assert.Equal(DocumentSaveIssue.DependencyFailed, error.Issue);
        }
        await scope.Staging.VerifyAsync(scope.Entry.OperationId, stage, scope.Token);
        Assert.Equal(0, scope.Repository.Dispatches); Assert.Equal(scope.Artifact.Sha256, Hash(path));
        Assert.Equal(scope.SourceHash, Hash(scope.Original)); Assert.Equal(scope.ForeignHash, Hash(scope.Foreign));
        await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("Native save {OperationId} failed at", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(scope.Entry.OperationId, fields.GetProperty("OperationId").GetGuid());
        Assert.Equal("VerifyTemp", fields.GetProperty("Step").GetString());
        Assert.Equal(32, fields.GetProperty("WindowsErrorCode").GetInt32());
        Assert.DoesNotContain(path, line, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactObservedImageIsVerifiedAfterServerMoveAndRestartWithoutDispatch(bool pdf)
    {
        await using var scope = new Scope(); await scope.InitializeAsync(pdf);
        var stage = await scope.StageAsync();
        string staged = PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor);
        string canonical = PrivateArchiveStageProtocol.ResolveNativeImage(scope.ArchiveRoot, 12345, scope.Descriptor);
        Directory.CreateDirectory(Path.GetDirectoryName(canonical)!);
        // Models only the already observed server move, never presented as a real SQL/master smoke.
        File.Move(staged, canonical);
        await scope.AdvanceAsync(DocumentSavePhase.DispatchIntent);
        await scope.AdvanceAsync(DocumentSavePhase.ServerReturned, new(71, 12345));
        var restarted = scope.Boundary();
        var probe = await restarted.ProbeAsync(scope.Entry, scope.Token);
        Assert.NotNull(probe); Assert.True(probe.ContentConfirmed); Assert.Equal(new(71, 12345), probe.Identities);
        Assert.Equal(scope.Artifact, probe.Artifact); Assert.Equal(0, scope.Repository.Dispatches);
        Assert.Equal(2, scope.Repository.MetadataReads);
        Assert.Equal(scope.SourceHash, Hash(scope.Original));
        await scope.AdvanceAsync(DocumentSavePhase.ContentConfirmed);
        await scope.AdvanceAsync(DocumentSavePhase.Finalized, completed: scope.Entry.Required);
        await scope.AdvanceAsync(DocumentSavePhase.Completed);
        await scope.Staging.ReleaseAsync(scope.Entry.OperationId, scope.Token);
        Assert.True(File.Exists(canonical)); Assert.Equal(scope.Artifact.Sha256, Hash(canonical));
        Assert.Equal(scope.ForeignHash, Hash(scope.Foreign));
    }

    [Fact]
    public async Task ModifiedOwnedTempCannotBeDeletedOnAbortAndForeignFileRemains()
    {
        await using var scope = new Scope(); await scope.InitializeAsync(false);
        var stage = await scope.StageAsync();
        string staged = PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor);
        File.WriteAllText(staged, "changed synthetic bytes");
        await scope.AdvanceAsync(DocumentSavePhase.Aborted);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => scope.Staging.ReleaseAsync(scope.Entry.OperationId, scope.Token));
        Assert.True(File.Exists(staged)); Assert.Equal(scope.ForeignHash, Hash(scope.Foreign));
        Assert.Equal(scope.SourceHash, Hash(scope.Original));
    }

    [Fact]
    public async Task WrongActorAndUnknownPhaseCannotAcquireCleanupAuthority()
    {
        await using var scope = new Scope(); await scope.InitializeAsync(true);
        var stage = await scope.StageAsync(); await scope.AdvanceAsync(DocumentSavePhase.DispatchIntent);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => scope.Staging.ReleaseAsync(scope.Entry.OperationId, scope.Token));
        var wrongActor = new NativeDocumentSaveBoundary(scope.Repository, scope.Staging, 2);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => wrongActor.ProbeAsync(scope.Entry, scope.Token));
        Assert.True(File.Exists(PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor)));
        Assert.Equal(0, scope.Repository.Dispatches);
    }

    [Fact]
    public async Task NativeUnknownPreparationTransfersOnlyAfterOriginalDurableProofEvenWhenTempMoved()
    {
        await using var scope = new Scope(); await scope.InitializeAsync(true, prepare: true);
        var stage = await scope.StageAsync(); await scope.AdvanceAsync(DocumentSavePhase.DispatchIntent);
        string canonical = PrivateArchiveStageProtocol.ResolveNativeImage(scope.ArchiveRoot, 12345, scope.Descriptor);
        Directory.CreateDirectory(Path.GetDirectoryName(canonical)!);
        File.Move(PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor), canonical);
        await scope.TransferPreparationAsync();
        await scope.AdvanceAsync(DocumentSavePhase.ServerReturned, new(71, 12345));
        Assert.NotNull(await scope.Boundary().ProbeAsync(scope.Entry, scope.Token));
        Assert.Equal(scope.Artifact.Sha256, Hash(canonical)); Assert.Equal(scope.SourceHash, Hash(scope.Original));
        Assert.Equal(0, scope.Repository.Dispatches);
    }

    [Fact]
    public async Task NativeUnknownPreparationRetainsOwnershipWhenDurableProofFails()
    {
        await using var scope = new Scope(); await scope.InitializeAsync(false, prepare: true);
        var stage = await scope.StageAsync(); await scope.AdvanceAsync(DocumentSavePhase.DispatchIntent);
        var verifier = new RefuseDurable();
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => scope.TransferPreparationAsync(verifier));
        Assert.Equal(1, verifier.Calls);
        Assert.Equal(scope.Artifact, await scope.Preparation!.PrepareAsync(scope.Request!, scope.Token));
        Assert.True(File.Exists(PrivateArchiveStageProtocol.ResolveNative(scope.ArchiveRoot, stage.Token, scope.Descriptor)));
        await scope.TransferPreparationAsync(); Assert.Equal(0, scope.Repository.Dispatches);
    }

    [Fact]
    public void NativeProtocolRejectsSimulatorAndDeviceRootsAndUnexpectedInspectionIdentity()
    {
        Assert.Throws<ArgumentException>(() => PrivateArchiveStageProtocol.ValidateNativeRoot(PrivateArchiveStageProtocol.StandLocalRoot));
        Assert.Throws<ArgumentException>(() => PrivateArchiveStageProtocol.ValidateNativeRoot(@"\\?\C:\archive"));
        Assert.Throws<ArgumentException>(() => PrivateArchiveStageProtocol.ValidateNativeRoot(@"C:\"));
        var descriptor = new PrivateSaveArtifactDescriptor(Guid.NewGuid(), "PDF", 1, 30, new string('A', 64));
        Assert.Throws<ArgumentException>(() => PrivateArchiveStageProtocol.ValidateNative(new(PrivateSaveArtifactProtocol.DefaultRoot,
            @"C:\native-test-archive", 1, "Copy", Guid.NewGuid(), descriptor, ImageId: 3)));
    }

    private static string Hash(string file) { using var input = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(input)); }
    private sealed class Scope : IAsyncDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-NativeStage-" + Guid.NewGuid().ToString("N"));
        private readonly string privateRoot = Path.Combine(Path.GetTempPath(), "docview-save-artifacts-" + Guid.NewGuid().ToString("N"));
        private readonly string journalRoot = Path.Combine(Path.GetTempPath(), "docview-save-journal-" + Guid.NewGuid().ToString("N"));
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromMinutes(3));
        private readonly string worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
        private readonly ProcessEditingArtifactProvider provider;
        private readonly ProcessDocumentSaveArtifactStore durable;
        private readonly ProcessDocumentSaveJournal journal;
        private IEditingArtifactLease? lease;
        private IEditingImportRegistration? preparationImport;
        internal DocumentSavePreparation? Preparation;
        internal DocumentSaveRequest? Request;
        internal CancellationToken Token => deadline.Token;
        internal string ArchiveRoot => Path.Combine(root, "Archive");
        internal string Original { get; private set; } = "";
        internal string Foreign => Path.Combine(ArchiveRoot, "Temp", "foreign.tif");
        internal string SourceHash { get; private set; } = "";
        internal string ForeignHash { get; private set; } = "";
        internal Repository Repository { get; }
        internal NativeDocumentSaveStaging Staging { get; }
        internal DocumentSaveJournalEntry Entry { get; private set; } = null!;
        internal DocumentSaveArtifact Artifact { get; private set; } = null!;
        internal PrivateSaveArtifactDescriptor Descriptor => new(Artifact.Token, Artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF", Artifact.Pages, Artifact.Bytes, Artifact.Sha256);
        internal Scope(ILoggerFactory? logging = null)
        {
            provider = new(Path.Combine(root, "Editing"), worker, new NoLocations(), NullLogger<ProcessEditingArtifactProvider>.Instance);
            durable = new(provider, worker, NullLogger<ProcessDocumentSaveArtifactStore>.Instance, privateRoot);
            journal = new(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, journalRoot);
            Repository = new(new(1, 1, Environment.MachineName, ArchiveRoot, ArchiveRoot, true));
            Staging = new(Repository, durable, journal, worker, 1, logging?.CreateLogger<NativeDocumentSaveStaging>() ?? NullLogger<NativeDocumentSaveStaging>.Instance);
        }
        internal NativeDocumentSaveBoundary Boundary() => new(Repository,
            new(Repository, durable, journal, worker, 1, NullLogger<NativeDocumentSaveStaging>.Instance), 1);
        internal async Task InitializeAsync(bool pdf, bool prepare = false, string? sourceFileName = null, bool printedReplacement = false)
        {
            Directory.CreateDirectory(Path.Combine(ArchiveRoot, "Temp")); File.WriteAllText(Foreign, "foreign synthetic file"); ForeignHash = Hash(Foreign);
            Original = Path.Combine(root, sourceFileName ?? (pdf ? "original.pdf" : "original.tif"));
            if (pdf) FixtureCorpus.WritePdf(Original); else FixtureCorpus.WriteTiff(Original, 64, 96, 3);
            SourceHash = Hash(Original);
            Entry = new(Guid.NewGuid(), 0, 1, printedReplacement ? DocumentSaveMode.PrintedForm : DocumentSaveMode.NewDocument, 1, printedReplacement ? 71 : null, null, DocumentSavePhase.Accepted, null, null, null,
                DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.None)
            { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(printedReplacement ? 7 : null, 0, !printedReplacement),
                ReplacedPrintedImageIds = printedReplacement ? [430] : [], CleanupPending = true };
            await journal.WriteAsync(Entry, null, Token);
            if (prepare)
            {
                preparationImport = provider.RegisterImport(Original);
                Preparation = new(provider, provider, NullLogger<DocumentSavePreparation>.Instance);
                Request = new(Entry.OperationId, 1, new WorkDocumentContext(new(1)), null,
                    new LocalDocumentSaveSource(preparationImport.Selection),
                    new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
                        new(new(1, "fixture", "", new(2026, 10, 8), false, ""), true, true, [1])),
                    new(pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff, [], []), [], null, [DocumentPropertyIssue.SinglePerson]);
                Artifact = await Preparation.PrepareAsync(Request, Token);
            }
            else
            {
                using var import = provider.RegisterImport(Original); lease = await provider.OpenImportAsync(import.Selection, Token);
                Artifact = new(lease.Id, lease.PreferredOutput, lease.NativePages.Length, lease.Bytes, lease.Sha256);
            }
            await AdvanceAsync(DocumentSavePhase.Prepared, artifact: Artifact);
            var instant = new DateTime(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc);
            var image = new DocumentImageMetadata(12345, 71, instant, 1, instant, 1, 0, instant, 1, pdf ? "PDF" : "TIF", Artifact.Pages, Artifact.Bytes, printedReplacement ? 7 : null, "");
            var properties = new DocumentPropertySnapshot(71, 1, new(1, "fixture", "", new(2026, 10, 8), false, ""), instant, 1, 1, instant, instant, [], [], false, true, 0, DocumentPropertyFields.All);
            Repository.Metadata = new(Repository.Archive, image, image.ImageId, properties);
        }
        internal async Task<DocumentSaveJournalEntry> ReloadAsync() => await journal.ReadAsync(Entry.OperationId, Token) ?? throw new InvalidDataException("Missing test journal.");
        internal async Task<DocumentSaveStage> StageAsync()
        {
            var stage = await Staging.StageAsync(Entry.OperationId, 1, Artifact, Token);
            await AdvanceAsync(DocumentSavePhase.Staged, stageToken: stage.Token); return stage;
        }
        internal Task TransferPreparationAsync(IDurableDocumentSaveArtifactVerifier? verifier = null) =>
            Preparation!.TransferNativeForShutdownAsync(journal, verifier ?? durable, Token);
        internal async Task AdvanceAsync(DocumentSavePhase phase, DocumentSaveIdentities? identities = null,
            DocumentSaveArtifact? artifact = null, Guid? stageToken = null, DocumentSaveRequiredSteps? completed = null)
        {
            var next = Entry with
            {
                Revision = Entry.Revision + 1,
                Phase = phase,
                Artifact = artifact ?? Entry.Artifact,
                StageToken = stageToken ?? Entry.StageToken,
                Identities = identities ?? Entry.Identities,
                Completed = completed ?? Entry.Completed
            };
            await journal.WriteAsync(next, Entry.Revision, Token); Entry = next;
        }
        public async ValueTask DisposeAsync()
        {
            if (Preparation is not null) await Preparation.ReleaseAsync(Entry.OperationId, Token);
            preparationImport?.Dispose();
            if (lease is not null) await lease.DisposeAsync(); await provider.DisposeAsync(); deadline.Dispose();
            foreach (string path in new[] { root, privateRoot, journalRoot })
            {
                string full = Path.GetFullPath(path);
                if (Path.GetDirectoryName(full) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))) throw new InvalidOperationException("Invalid owned fixture root.");
                if (Directory.Exists(full)) Directory.Delete(full, true);
            }
        }
    }
    private sealed class RefuseDurable : IDurableDocumentSaveArtifactVerifier
    {
        internal int Calls;
        public Task VerifyAsync(Guid operationId, DocumentSaveArtifact artifact, CancellationToken token)
        { Calls++; throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired); }
    }
    private sealed class Repository(NativeDocumentSaveArchive archive) : INativeDocumentSaveRepository
    {
        internal NativeDocumentSaveArchive Archive { get; } = archive;
        internal NativeDocumentSaveMetadata? Metadata;
        internal int Dispatches, MetadataReads;
        public Task<IReadOnlyList<NativeDocumentSaveArchive>> DiscoverArchivesAsync(int actorId, CancellationToken token) => throw new NotSupportedException();
        public Task<NativeDocumentSaveArchive?> ReadArchiveAsync(int archiveId, int actorId, CancellationToken token) => Task.FromResult<NativeDocumentSaveArchive?>(actorId == Archive.ActorId && archiveId == Archive.ArchiveId ? Archive : null);
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, string ownedBasename, CancellationToken token) { Dispatches++; throw new NotSupportedException(); }
        public Task<NativeDocumentSaveMetadata?> ReadCommittedAsync(DocumentSaveJournalEntry entry, CancellationToken token) { MetadataReads++; return Task.FromResult(Metadata); }
    }
    private sealed class NoLocations : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext origin, int documentId, int imageId, CancellationToken token) => throw new NotSupportedException();
    }
}
