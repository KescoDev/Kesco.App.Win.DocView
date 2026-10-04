using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentStampCatalogTests
{
    [Fact]
    public async Task CatalogRetainsDisabledChoicesWithoutLoadingTheirPictures()
    {
        var fixture = new Fixture(); var result = await fixture.Service().ReadAsync(fixture.Signatures.Current, default);
        Assert.Equal(DocumentStampReviewOutcome.Available, result.Outcome);
        Assert.Equal(fixture.Reader.Definitions, result.Review!.Definitions); Assert.False(result.Review.Definitions[1].CanPlace);
        Assert.Equal(0, fixture.Reader.AppearanceReads); Assert.Equal(0, fixture.Signatures.Adds);
    }

    [Fact]
    public async Task AlreadyDeniedReviewNeverReadsDefinitionMetadata()
    {
        var fixture = new Fixture(); fixture.Signatures.Current = fixture.Signatures.Current with
        { Properties = fixture.Signatures.Current.Properties with { AllowedFields = DocumentPropertyFields.None } };
        var result = await fixture.Service().ReadAsync(fixture.Signatures.Current, default);
        Assert.Equal(DocumentStampReviewOutcome.Denied, result.Outcome); Assert.Equal(0, fixture.Reader.DefinitionReads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevocationOrChangedSourceAfterCatalogReadPublishesNoChoices(bool revoke)
    {
        var fixture = new Fixture(); var before = fixture.Signatures.Current;
        fixture.Reader.AfterDefinitions = () =>
        {
            if (revoke) fixture.Signatures.Missing = true;
            else fixture.Signatures.Current = before with { ContentRevision = "changed" };
        };
        var result = await fixture.Service().ReadAsync(before, default);
        Assert.Equal(revoke ? DocumentStampReviewOutcome.Denied : DocumentStampReviewOutcome.Conflict, result.Outcome);
        Assert.Null(result.Review);
    }

    [Fact]
    public async Task DuplicateDefinitionIdentityIsRejectedWithoutPartialCatalog()
    {
        var fixture = new Fixture(); fixture.Reader.Definitions = [fixture.Reader.Definitions[0], fixture.Reader.Definitions[0]];
        await Assert.ThrowsAsync<DocumentContentException>(() => fixture.Service().ReadAsync(fixture.Signatures.Current, default));
        Assert.Equal(0, fixture.Reader.AppearanceReads);
    }

    [Fact]
    public async Task OnlyAnAllowedSelectedAppearanceIsReadAndNoSignatureIsWritten()
    {
        var fixture = new Fixture(); var service = fixture.Service(); var review = (await service.ReadAsync(fixture.Signatures.Current, default)).Review!;
        Assert.Equal(DocumentStampReviewOutcome.Denied, (await service.ReadAppearanceAsync(review, 2, default)).Outcome);
        Assert.Equal(0, fixture.Reader.AppearanceReads);
        var result = await service.ReadAppearanceAsync(review, 1, default);
        Assert.Equal(DocumentStampReviewOutcome.Available, result.Outcome); Assert.Equal(new byte[] { 1, 2, 3 }, result.Appearance!.Encoded.ToArray());
        Assert.Equal(1, fixture.Reader.AppearanceReads); Assert.Equal(1, fixture.Reader.SelectedId);
        Assert.Equal(0, fixture.Signatures.Adds); Assert.Equal(0, fixture.Signatures.Removes);
    }

    [Fact]
    public async Task DefinitionChangedDuringAppearanceReadCannotPublishOldArtwork()
    {
        var fixture = new Fixture(); var service = fixture.Service(); var review = (await service.ReadAsync(fixture.Signatures.Current, default)).Review!;
        fixture.Reader.AfterAppearance = () => fixture.Reader.Definitions = [fixture.Reader.Definitions[0] with { Caption = "changed" }];
        var result = await service.ReadAppearanceAsync(review, 1, default);
        Assert.Equal(DocumentStampReviewOutcome.Conflict, result.Outcome); Assert.Null(result.Appearance);
    }

    [Fact]
    public async Task MissingOrIncorrectLengthArtworkIsNotDecodedOrExposed()
    {
        var fixture = new Fixture(); var service = fixture.Service(); var review = (await service.ReadAsync(fixture.Signatures.Current, default)).Review!;
        fixture.Reader.Bytes = [1];
        var error = await Assert.ThrowsAsync<DocumentContentException>(() => service.ReadAppearanceAsync(review, 1, default));
        Assert.DoesNotContain("private fixture caption", error.Message); Assert.Equal(1, fixture.Reader.AppearanceReads);
    }

    [Fact]
    public async Task CallerCancellationAndCatalogDeadlineDoNotTurnIntoEmptySuccess()
    {
        var fixture = new Fixture(); fixture.Reader.Wait = true;
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Service().ReadAsync(fixture.Signatures.Current, cancellation.Token));
        Assert.Equal(0, fixture.Reader.DefinitionReads);
        await Assert.ThrowsAsync<DocumentContentException>(() => fixture.Service(TimeSpan.FromMilliseconds(40)).ReadAsync(fixture.Signatures.Current, default));
        Assert.Equal(1, fixture.Reader.DefinitionReads);
    }

    private sealed class Fixture
    {
        internal readonly DocumentSignatureServiceTests.Store Signatures = new();
        internal readonly Reader Reader = new();
        internal DocumentStampCatalogService Service(TimeSpan? timeout = null) => new(DocumentSignatureServiceTests.Service(Signatures), Reader,
            NullLogger<DocumentStampCatalogService>.Instance, timeout);
    }
    private sealed class Reader : IDocumentStampCatalogReader
    {
        internal IReadOnlyList<DocumentStampDefinition> Definitions = [new(1, "private fixture caption", true, "", 3), new(2, "disabled", false, "approval required", 3)];
        internal Action? AfterDefinitions, AfterAppearance;
        internal int DefinitionReads, AppearanceReads, SelectedId;
        internal bool Wait;
        internal byte[] Bytes = [1, 2, 3];
        public async Task<IReadOnlyList<DocumentStampDefinition>> ReadDefinitionsAsync(DocumentSignatureScope scope, CancellationToken token)
        {
            DefinitionReads++; if (Wait) await Task.Delay(Timeout.InfiniteTimeSpan, token);
            token.ThrowIfCancellationRequested(); var result = Definitions; AfterDefinitions?.Invoke(); return result;
        }
        public Task<DocumentStampAppearanceSource?> ReadAppearanceAsync(DocumentSignatureScope scope, int stampId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); AppearanceReads++; SelectedId = stampId;
            var result = new DocumentStampAppearanceSource(Definitions.Single(value => value.Id == stampId), Bytes);
            AfterAppearance?.Invoke(); return Task.FromResult<DocumentStampAppearanceSource?>(result);
        }
    }
}
