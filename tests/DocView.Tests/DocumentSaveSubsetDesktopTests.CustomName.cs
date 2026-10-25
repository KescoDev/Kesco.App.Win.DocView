using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentSaveSubsetDesktopTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemainderReviewPreservesExistingCustomNameThroughActualCreationNormalization(bool changedRequisites)
    {
        // Real source queue/preparation/durable-first receipt/remainder capture. The admission port runs
        // the production creation normalization used by Native SQL admission; no database write is made.
        await using var fixture = await PreparedSubset.OpenAsync();
        if (changedRequisites)
            fixture.Data.Properties.Current = fixture.Data.Properties.Current! with
            { Values = fixture.Data.Properties.Current!.Values with { Name = "Explicitly reviewed existing custom name" } };
        var expected = fixture.Data.Properties.Current!;
        Assert.NotEmpty(expected.Values.Name);
        var ports = new RemainderSubmitPorts(fixture, "Complete", () => Task.CompletedTask);
        await using var coordinator = new DocumentSaveCoordinator(ports, ports, ports, ports, ports, ports, ports,
            NullLogger<DocumentSaveCoordinator>.Instance);
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Data.Properties), fixture.Data.Content,
            NullLogger<DocumentEditingAccessService>.Instance);
        var admission = new NativeCreationNormalizationAdmission();
        var replacement = new DocumentSaveRemainderReplacement(fixture.Origin, fixture.Remainders, access,
            admission, coordinator, fixture.Registry, fixture.Data.Content);
        var review = await replacement.ReviewAsync(fixture.Operation, default);
        Assert.True(review.Request.Intent.Properties.UseCustomName);
        Assert.Equal(expected.Values, review.Request.Intent.Properties.Values);
        Assert.Equal(expected.Values.Name, review.Request.Intent.Properties.Values.Name);
        Assert.Equal(changedRequisites, review.ChangedRequisites);
        Assert.NotNull(admission.Validation); Assert.True(admission.Validation.IsValid);
        Assert.Equal(expected.Values, admission.Validation.Candidate.Values);
        Assert.Empty(admission.Validation.Confirmations);
        Assert.Equal(0, ports.Dispatches); Assert.False(replacement.HasSubmitted(fixture.Operation));
    }

    private sealed class NativeCreationNormalizationAdmission : IDocumentSaveAdmission
    {
        internal DocumentCreationValidation? Validation;
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Validation = DocumentCreationRules.Review(request.Intent.Properties,
                new(request.Intent.Properties.Values.TypeId, true, true, false), DateOnly.FromDateTime(DateTime.Now));
            // Same strict refusal as SqlNativeDocumentSaveRepository: a normalized candidate cannot
            // silently change the original source's captured requisites during full remainder update.
            bool accepted = Validation.IsValid && Validation.Candidate.Values == request.Intent.Properties.Values;
            return Task.FromResult(new DocumentSaveAdmission(accepted ? DocumentSaveIssue.None : DocumentSaveIssue.ReviewRequired,
                accepted, false, accepted ? Validation.Confirmations : [], DocumentSaveBackend.NativeArchive)
            { LegacyNonAtomicReplacementAvailable = accepted, ReplacementMain = new(request.Intent.ImageId) });
        }
    }
}
