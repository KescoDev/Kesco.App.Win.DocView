using DocView.Domain;
using static DocView.Tests.DocumentPropertyRulesTests;

namespace DocView.Tests;

/// <summary>Source link roles and exact scope/group/order rules; visible captions and guessed IDs cannot bypass them.</summary>
public sealed class DocumentLinkRulesTests
{
    internal static readonly DocumentLinkScope Scope = new(new DocumentNodeContext(1), 1);
    private static DocumentLinkSnapshot Link(int id = 5, int? field = null) => new(Scope, new(id, 1, 2, field, 1, 1, 1, Audit), Snapshot(), Snapshot() with { DocumentId = 2 });
    [Theory]
    [InlineData(-1, CatalogLinkDirection.Results, true)]
    [InlineData(-1, CatalogLinkDirection.Bases, false)]
    [InlineData(0, CatalogLinkDirection.Results, true)]
    [InlineData(0, CatalogLinkDirection.Bases, true)]
    [InlineData(1, CatalogLinkDirection.Results, false)]
    [InlineData(1, CatalogLinkDirection.Bases, true)]
    public void KnownDatesDisableOnlyTheChronologicallyImpossibleRole(int difference, CatalogLinkDirection direction, bool allowed)
    {
        var root = Snapshot(); var target = root with { DocumentId = 2, PersistedDate = root.PersistedDate!.Value.AddDays(-difference) };
        Assert.Equal(allowed, DocumentLinkRules.CanChooseDirection(root, target, direction));
        Assert.True(DocumentLinkRules.CanChooseDirection(root with { PersistedDate = null }, target, direction));
        Assert.True(DocumentLinkRules.CanChooseDirection(root, target with { PersistedDate = null }, direction));
    }
    [Fact]
    public void DateRoleUsesActualPersistedTimesAndRejectsUnknownDirection()
    {
        var root = Snapshot(); var target = root with { PersistedDate = root.PersistedDate!.Value.AddHours(1) };
        Assert.False(DocumentLinkRules.CanChooseDirection(root, target, CatalogLinkDirection.Bases));
        Assert.False(DocumentLinkRules.CanChooseDirection(root, target, CatalogLinkDirection.Both));
    }
    [Fact]
    public void GeneralDeletionRequiresBothWritableOriginsAndNeverDeletesAFormField()
    {
        var general = Link(); Assert.True(DocumentLinkRules.CanDelete(general));
        Assert.False(DocumentLinkRules.CanDelete(general with { Target = general.Target with { AllowedFields = DocumentPropertyFields.None } }));
        Assert.False(DocumentLinkRules.CanDelete(Link(field: 8)));
    }
    [Fact]
    public void SwapKeepsExactRootDirectionGroupAndDistinctActualRelations()
    {
        var first = Link(); var second = Link(6); Assert.True(DocumentLinkRules.CanSwap(first, second));
        Assert.False(DocumentLinkRules.CanSwap(first, first));
        Assert.False(DocumentLinkRules.CanSwap(first, second with { Scope = new(new DocumentNodeContext(99), 99) }));
        Assert.False(DocumentLinkRules.CanSwap(first, second with { Relation = second.Relation with { ParentId = 2, ChildId = 1 } }));
        Assert.False(DocumentLinkRules.CanSwap(first, second with { Group = new(DocumentLinkNodeKind.Type, 10) }));
        Assert.False(DocumentLinkRules.CanSwap(first, second with { Target = second.Target with { AllowedFields = DocumentPropertyFields.None } }));
    }
    [Fact]
    public void FieldAndTypeGroupsMustMatchCurrentPersistedFacts()
    {
        var field = Link(field: 8) with { Group = new(DocumentLinkNodeKind.Field, 8) };
        Assert.True(DocumentLinkRules.MatchesGroup(field)); Assert.False(DocumentLinkRules.MatchesGroup(field with { Group = new(DocumentLinkNodeKind.Field, 9) }));
        var type = Link() with { Group = new(DocumentLinkNodeKind.Type, 10) };
        Assert.True(DocumentLinkRules.MatchesGroup(type)); Assert.False(DocumentLinkRules.MatchesGroup(type with { Target = type.Target with { Values = type.Target.Values with { TypeId = 20 } } }));
        Assert.False(DocumentLinkRules.MatchesGroup(type with { Group = new(DocumentLinkNodeKind.Document, 10) }));
    }
    [Fact]
    public void ProposalDirectionRetainsEndpointsAndRejectsMalformedField()
    {
        var target = new DocumentLinkScope(new DocumentNodeContext(2), 2); var basis = new DocumentLinkProposal(Scope, target, CatalogLinkDirection.Bases);
        DocumentLinkRules.Validate(basis); Assert.Equal(2, basis.ParentId); Assert.Equal(1, basis.ChildId);
        var result = basis with { Direction = CatalogLinkDirection.Results }; Assert.Equal(1, result.ParentId); Assert.Equal(2, result.ChildId);
        Assert.Throws<ArgumentException>(() => DocumentLinkRules.Validate(result with { FieldId = 0 }));
        Assert.Throws<ArgumentException>(() => DocumentLinkRules.Validate(result with { Direction = CatalogLinkDirection.Both }));
    }
}
