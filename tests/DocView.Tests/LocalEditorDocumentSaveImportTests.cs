using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig;

namespace DocView.Tests;

/// <summary>Actual owned worker/held-import checks; no archive authority, SQL dispatch or native server mutation.</summary>
[Collection("Decoder processes")]
public sealed class LocalEditorDocumentSaveImportTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task DirtySelectedLocalCapturePreparesExactTiffOrPdfWithoutArchiveIdentityOrDirtyReset(bool pdf)
    {
        await using var fixture = await Fixture.CreateAsync(pdf);
        var dirty = await fixture.RotateSecondAsync();
        var capture = await fixture.CaptureAsync(dirty);
        await using var import = new LocalEditorDocumentSaveImport(fixture.Provider, capture);
        Assert.Equal(1, import.Pages); Assert.True(import.IsCurrent);
        await import.InitializeAsync(fixture.Token);
        import.RequireCurrent();
        Assert.Same(import.Registration.Selection, import.Source.Selection);
        Assert.Null(import.Source.CapturedEditingBaseline());
        var request = fixture.Request(import);
        Assert.IsType<LocalDocumentSaveSource>(request.Source); request.Validate();
        var preparation = new DocumentSavePreparation(fixture.Provider, fixture.Provider, NullLogger<DocumentSavePreparation>.Instance);
        try
        {
            var prepared = await preparation.PrepareAsync(request, fixture.Token);
            Assert.Equal(1, prepared.Pages); Assert.Equal(import.Format, prepared.Format);
            string output = fixture.ArtifactPath(prepared);
            Assert.True(File.Exists(output));
            if (pdf)
            {
                using var actual = PdfDocument.Open(output);
                var page = actual.GetPage(1);
                Assert.Equal(1, actual.NumberOfPages); Assert.Equal(800, page.Width, 4); Assert.Equal(600, page.Height, 4);
                Assert.Contains("page 2 of 3", page.Text); Assert.DoesNotContain("page 1 of 3", page.Text);
                Assert.NotEmpty(page.Paths); Assert.Empty(page.GetImages());
                using var decoder = new PageDecoder();
                var expectedPixels = decoder.Render(new(fixture.Original, 1, 192, 192, 1));
                var actualPixels = decoder.Render(new(output, 0, 192, 192));
                Assert.Equal(expectedPixels.Width, actualPixels.Width); Assert.Equal(expectedPixels.Height, actualPixels.Height);
                Assert.Equal(expectedPixels.Pixels.Length, actualPixels.Pixels.Length);
                for (int i = 0; i < actualPixels.Pixels.Length; i++)
                    Assert.InRange(Math.Abs(expectedPixels.Pixels[i] - actualPixels.Pixels[i]), 0, 3);
            }
            else
            {
                using var before = Tiff.Open(fixture.Original, "r")!; Assert.True(before.SetDirectory(1));
                int[] original = new int[64 * 96]; Assert.True(before.ReadRGBAImageOriented(64, 96, original, Orientation.TOPLEFT));
                using var actual = Tiff.Open(output, "r")!;
                Assert.Equal(1, actual.NumberOfDirectories()); Assert.Equal(96, actual.GetField(TiffTag.IMAGEWIDTH)[0].ToInt());
                Assert.Equal(64, actual.GetField(TiffTag.IMAGELENGTH)[0].ToInt());
                int[] pixels = new int[96 * 64]; Assert.True(actual.ReadRGBAImageOriented(96, 64, pixels, Orientation.TOPLEFT));
                for (int y = 0; y < 64; y++) for (int x = 0; x < 96; x++)
                    Assert.Equal(original[(95 - x) * 64 + y], pixels[y * 96 + x]);
            }
            var after = (await fixture.Owner.ExecuteAsync(new ReadEditingState(), fixture.Token)).State!.Graph;
            Assert.Equal(dirty.Revision, after.Revision); Assert.True(after.IsDirty); Assert.True(import.IsCurrent);
            Assert.Equal(fixture.OriginalHash, Hash(fixture.Original));
            import.Registration.Dispose(); import.Registration.Dispose();
            // Unregistering an already consumed choice does not close the held source or another owner.
            Assert.True(import.IsCurrent); Assert.True(File.Exists(fixture.CapturePath(capture)));
        }
        finally { await preparation.ReleaseAsync(request.OperationId, fixture.Token); }
        await import.DisposeAsync(); await import.DisposeAsync();
        Assert.False(import.IsCurrent); Assert.Equal(fixture.OriginalHash, Hash(fixture.Original));
        Assert.True((await fixture.Owner.ExecuteAsync(new ReadEditingState(), fixture.Token)).State!.Graph.IsDirty);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ChangedCallerRevisionRefusesCurrentGuardAndDisposalPreservesLaterDirtyDraft(bool pdf)
    {
        await using var fixture = await Fixture.CreateAsync(pdf);
        var capture = await fixture.CaptureAsync(await fixture.RotateSecondAsync());
        await using var import = new LocalEditorDocumentSaveImport(fixture.Provider, capture);
        await import.InitializeAsync(fixture.Token); Assert.True(import.IsCurrent);
        var later = await fixture.RotateSecondAsync();
        Assert.False(import.IsCurrent);
        var refused = Assert.Throws<DocumentSaveOperationException>(() => import.RequireCurrent());
        Assert.Equal(DocumentSaveIssue.Conflict, refused.Issue);
        await import.DisposeAsync();
        var current = (await fixture.Owner.ExecuteAsync(new ReadEditingState(), fixture.Token)).State!.Graph;
        Assert.Equal(later.Revision, current.Revision); Assert.True(current.IsDirty);
        Assert.Equal(fixture.OriginalHash, Hash(fixture.Original));
    }

    [Fact]
    public async Task AcceptedHeldCaptureRemainsImportableAfterPrivateEditorOwnerCloses()
    {
        await using var fixture = await Fixture.CreateAsync(false);
        var capture = await fixture.CaptureAsync(await fixture.RotateSecondAsync());
        await using var import = new LocalEditorDocumentSaveImport(fixture.Provider, capture);
        await import.InitializeAsync(fixture.Token);
        string captured = fixture.CapturePath(capture); string hash = Hash(captured);
        // A confirmed correction is now an owned finished source. Its former private editor can
        // close; freshness is deliberately separate from immutable artifact/registration validity.
        await fixture.Owner.DisposeAsync();
        Assert.False(import.IsCurrent); Assert.True(File.Exists(captured));
        var preparation = new DocumentSavePreparation(fixture.Provider, fixture.Provider, NullLogger<DocumentSavePreparation>.Instance);
        var request = fixture.Request(import);
        try
        {
            var output = await preparation.PrepareAsync(request, fixture.Token);
            Assert.Equal(1, output.Pages); Assert.Equal(hash, output.Sha256);
            Assert.Equal(hash, Hash(fixture.ArtifactPath(output))); Assert.True(File.Exists(captured));
        }
        finally { await preparation.ReleaseAsync(request.OperationId, fixture.Token); }
        await import.DisposeAsync(); Assert.False(File.Exists(captured));
        Assert.Equal(fixture.OriginalHash, Hash(fixture.Original));
    }

    [Fact]
    public async Task PreCancelledInitializationCanRetryAndRegistrationDisposalDoesNotReleaseHeldCapture()
    {
        await using var fixture = await Fixture.CreateAsync(false);
        var capture = await fixture.CaptureAsync(await fixture.RotateSecondAsync());
        string capturedPath = fixture.CapturePath(capture);
        await using var import = new LocalEditorDocumentSaveImport(fixture.Provider, capture);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import.InitializeAsync(cancelled.Token));
        var first = import.InitializeAsync(fixture.Token); var repeated = import.InitializeAsync(fixture.Token);
        Assert.Same(first, repeated); await first;
        var registration = import.Registration;
        registration.Dispose(); registration.Dispose();
        Assert.True(File.Exists(capturedPath)); Assert.True(capture.IsCurrent);
        await Assert.ThrowsAsync<DocumentContentException>(() => fixture.Provider.OpenImportAsync(registration.Selection, fixture.Token));
        await import.DisposeAsync(); await import.DisposeAsync();
        Assert.False(File.Exists(capturedPath)); Assert.False(capture.IsCurrent);
        Assert.Throws<ObjectDisposedException>(() => import.Source);
        Assert.Equal(fixture.OriginalHash, Hash(fixture.Original));
    }

    [Fact]
    public async Task LockedCaptureCleanupRetainsOwnerUntilExplicitRetryAfterLockRelease()
    {
        await using var fixture = await Fixture.CreateAsync(false);
        var capture = await fixture.CaptureAsync(await fixture.RotateSecondAsync());
        string path = fixture.CapturePath(capture);
        await using var import = new LocalEditorDocumentSaveImport(fixture.Provider, capture);
        await import.InitializeAsync(fixture.Token);
        using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsAsync<IOException>(() => import.DisposeAsync().AsTask());
            Assert.True(File.Exists(path)); Assert.False(import.IsCurrent);
        }
        await import.DisposeAsync(); await import.DisposeAsync();
        Assert.False(File.Exists(path)); Assert.Equal(fixture.OriginalHash, Hash(fixture.Original));
        Assert.True((await fixture.Owner.ExecuteAsync(new ReadEditingState(), fixture.Token)).State!.Graph.IsDirty);
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "docview-local-save-capture-" + Guid.NewGuid().ToString("N"));
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromMinutes(2));
        internal ProcessEditingArtifactProvider Provider { get; private set; } = null!;
        internal LocalDocumentEditingOwner Owner { get; private set; } = null!;
        internal string Original { get; private set; } = null!;
        internal string OriginalHash { get; private set; } = null!;
        internal CancellationToken Token => deadline.Token;

        internal static async Task<Fixture> CreateAsync(bool pdf)
        {
            var fixture = new Fixture(); Directory.CreateDirectory(fixture.root);
            try
            {
                fixture.Original = Path.Combine(fixture.root, pdf ? "исходный PDF Ω.pdf" : "исходный TIFF Ω.tif");
                if (pdf) FixtureCorpus.WritePdf(fixture.Original); else FixtureCorpus.WriteTiff(fixture.Original, 64, 96, 3);
                fixture.OriginalHash = Hash(fixture.Original);
                fixture.Provider = new(Path.Combine(fixture.root, "work"), Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                    new NoLocations(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
                using var selection = fixture.Provider.RegisterImport(fixture.Original);
                var source = await fixture.Provider.OpenImportAsync(selection.Selection, fixture.Token);
                try
                {
                    fixture.Owner = await LocalDocumentEditingOwner.OpenAsync(Guid.NewGuid(), source,
                        _ => Task.FromResult(DocumentEditingAvailability.Available), fixture.Provider, fixture.Provider, fixture.Provider,
                        new Authors(), NullLogger<DocumentEditingSession>.Instance, fixture.Token);
                }
                catch { await source.DisposeAsync(); throw; }
                return fixture;
            }
            catch { await fixture.DisposeAsync(); throw; }
        }

        internal async Task<DocumentEditingSnapshot> RotateSecondAsync()
        {
            var state = (await Owner.ExecuteAsync(new ReadEditingState(), Token)).State!.Graph;
            var changed = await Owner.ExecuteAsync(new RotateEditingPages([state.Pages[1].Id], 1), Token);
            Assert.Equal(EditingRequestOutcome.Applied, changed.Outcome); Assert.True(changed.State!.Graph.IsDirty);
            return changed.State.Graph;
        }

        internal async Task<EditingOutputCopyCapture> CaptureAsync(DocumentEditingSnapshot dirty)
        {
            var result = await Owner.ExecuteAsync(new CaptureEditingOutputCopy(dirty.Revision, [dirty.Pages[1].Id]), Token);
            Assert.Equal(EditingRequestOutcome.Unchanged, result.Outcome);
            return Assert.IsType<EditingOutputCopyCapture>(result.OutputCopy);
        }

        internal string CapturePath(EditingOutputCopyCapture capture) => ArtifactPath(new(capture.Artifact.Id,
            capture.Artifact.PreferredOutput, capture.Artifact.NativePages.Length, capture.Artifact.Bytes, capture.Artifact.Sha256));
        internal string ArtifactPath(DocumentSaveArtifact artifact) => Assert.Single(Directory.GetFiles(Path.Combine(root, "work"),
            artifact.Token.ToString("N") + (artifact.Format == EditingOutputFormat.Pdf ? ".pdf" : ".tif"), SearchOption.AllDirectories));

        internal DocumentSaveRequest Request(LocalEditorDocumentSaveImport import) => new(Guid.NewGuid(), 1, null, null, import.Source,
            new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
                new(new(1, "Local captured document", "", new(2026, 10, 25), false, ""), true, true, [1])),
            new(import.Format, [], []), [], null, []);

        public async ValueTask DisposeAsync()
        {
            if (Owner is not null) await Owner.DisposeAsync();
            if (Provider is not null) await Provider.DisposeAsync();
            deadline.Dispose();
            string full = Path.GetFullPath(root);
            if (Path.GetDirectoryName(full) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) ||
                !Path.GetFileName(full).StartsWith("docview-local-save-capture-", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected fixture cleanup root.");
            if (Directory.Exists(full)) Directory.Delete(full, recursive: true);
        }
    }

    private sealed class Authors : IEditingAnnotationAuthorReader
    {
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token)
            => Task.FromResult<EditingAnnotationAuthor?>(new(1, "Synthetic local save"));
    }
    private sealed class NoLocations : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
            => throw new Xunit.Sdk.XunitException("Local dirty save must not resolve an archive source");
    }
}
