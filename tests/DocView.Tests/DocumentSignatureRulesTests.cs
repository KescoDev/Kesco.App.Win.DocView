using DocView.Domain;
using static DocView.Tests.DocumentPropertyRulesTests;

namespace DocView.Tests;

/// <summary>Source form/image actions, authenticated vs substitute actor, geometry and financial removal boundaries.</summary>
public sealed class DocumentSignatureRulesTests
{
    internal static DocumentSignatureSnapshot Review(int? image = 10, short capability = 2) => new(new(new DocumentNodeContext(1), 1, image),
        Snapshot(), "content-v1", "financial-v1", 0, [], [new(1, "Operator"), new(2, "Substitute")], capability);
    [Theory]
    [InlineData(10, 0, DocumentSignatureKind.Primary, true)]
    [InlineData(10, -1, DocumentSignatureKind.Primary, false)]
    [InlineData(10, 2, DocumentSignatureKind.Final, false)]
    [InlineData(10, 2, DocumentSignatureKind.Annul, true)]
    [InlineData(10, 1, DocumentSignatureKind.Annul, false)]
    [InlineData(null, 1, DocumentSignatureKind.Final, true)]
    [InlineData(null, 2, DocumentSignatureKind.Final, false)]
    [InlineData(null, 2, DocumentSignatureKind.Annul, false)]
    [InlineData(null, 0, DocumentSignatureKind.Primary, true)]
    public void CapabilityDoesNotConfuseImageAndElectronicKinds(int? image, short capability, DocumentSignatureKind kind, bool allowed)
    {
        var snapshot = Review(image, capability);
        Assert.Equal(allowed, DocumentSignatureRules.CanAdd(snapshot, new(kind, 1, true, false)));
        Assert.False(DocumentSignatureRules.CanAdd(snapshot with { Properties = snapshot.Properties with { AllowedFields = DocumentPropertyFields.None } }, new(kind, 1, true, false)));
    }
    [Fact]
    public void ChosenEmployeeForCannotChangeAuthenticatedActorOrOfferSubstituteSignAndRemove()
    {
        var snapshot = Review();
        Assert.True(DocumentSignatureRules.CanAdd(snapshot, new(DocumentSignatureKind.Primary, 2, true, false)));
        Assert.False(DocumentSignatureRules.CanAdd(snapshot, new(DocumentSignatureKind.Primary, 2, true, true)));
        Assert.True(DocumentSignatureRules.CanAdd(snapshot, new(DocumentSignatureKind.Primary, 1, false, true)));
        Assert.False(DocumentSignatureRules.CanAdd(snapshot, new(DocumentSignatureKind.Primary, 99, false, false)));
    }
    [Theory]
    [InlineData(DocumentSignatureKind.Stamp, 9, true)]
    [InlineData(DocumentSignatureKind.Internal, null, true)]
    [InlineData(DocumentSignatureKind.Stamp, null, false)]
    [InlineData(DocumentSignatureKind.Internal, 9, false)]
    public void StampAndInternalGeometryRetainSignedCoordinatesAndDefinitionMeaning(DocumentSignatureKind kind, int? definition, bool allowed)
    {
        var geometry = new DocumentSignatureGeometry(definition, 1, -10, -20, 100, -45); var snapshot = Review();
        Assert.Equal(allowed, DocumentSignatureRules.CanAdd(snapshot, new(kind, 1, false, false, geometry)));
        Assert.False(DocumentSignatureRules.CanAdd(snapshot with { Scope = snapshot.Scope with { ImageId = null } }, new(kind, 1, false, false, geometry)));
        Assert.False(DocumentSignatureRules.CanAdd(snapshot, new(kind, 1, false, false, geometry with { Page = 0 })));
        Assert.False(DocumentSignatureRules.CanAdd(snapshot, new(kind, 1, false, false, geometry with { Zoom = 0 })));
        Assert.False(DocumentSignatureRules.CanAdd(snapshot, new(DocumentSignatureKind.Primary, 1, false, false, geometry)));
    }
    [Fact]
    public void FinalFinancialRemovalRequiresExplicitOptionAndNeverPermitsItForImageOrPrimary()
    {
        var snapshot = Review(null, 1) with { ConfirmationTransactionCount = 3, Rows = [new(5, 1, 1, Audit, DocumentSignatureKind.Final, "", "", "", true)] };
        Assert.False(DocumentSignatureRules.CanRemove(snapshot, 5, false)); Assert.True(DocumentSignatureRules.CanRemove(snapshot, 5, true));
        Assert.False(DocumentSignatureRules.CanRemove(snapshot with { Scope = snapshot.Scope with { ImageId = 10 } }, 5, true));
        Assert.False(DocumentSignatureRules.CanRemove(snapshot with { Rows = [snapshot.Rows[0] with { Kind = DocumentSignatureKind.Primary }] }, 5, true));
    }
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(999)]
    public void AuditAndUnknownIdsAreNeverSignatureMutations(int id)
    {
        var snapshot = Review() with { Rows = [new(-1, 1, 1, Audit, null, "Creator", "", "", true), new(0, 1, 1, Audit, null, "Editor", "", "", true)] };
        Assert.False(DocumentSignatureRules.CanRemove(snapshot, id, false));
    }
    [Fact]
    public void SignatureRevisionIgnoresLocalizedCaptionsButIncludesSubstitutionAndOpaqueChanges()
    {
        var snapshot = Review() with { Rows = [new(5, 1, 2, Audit, DocumentSignatureKind.Primary, "Signed", "A", "B", true)] };
        Assert.True(snapshot.HasSameRevision(snapshot with { Rows = [snapshot.Rows[0] with { Caption = "Localized", ActorCaption = "Translated" }], Employees = [new(1, "Translated"), new(2, "Other")] }));
        Assert.False(snapshot.HasSameRevision(snapshot with { Employees = [new(1, "Operator")] }));
        Assert.False(snapshot.HasSameRevision(snapshot with { ContentRevision = "content-v2" }));
        Assert.False(snapshot.HasSameRevision(snapshot with { FinancialRevision = "financial-v2" }));
        Assert.False(snapshot.HasSameRevision(snapshot with { Rows = [snapshot.Rows[0] with { CanRemove = false }] }));
    }
}
