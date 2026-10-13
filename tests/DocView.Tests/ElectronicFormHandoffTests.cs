using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>B11 server-editor boundaries: actual existing data, explicit contracts and safe URI handoffs without invented saves.</summary>
public sealed class ElectronicFormHandoffTests
{
    private static readonly HashSet<string> Origins = ["https://forms.example.test"];
    [Fact]
    public async Task ExistingDataIsSelectedEvenWithReadonlyOriginAndNoBrowserConfiguration()
    {
        var properties = new DocumentPropertyServiceTests.Store(); properties.Current = properties.Current! with { HasElectronicData = true, AllowedFields = DocumentPropertyFields.None };
        var forms = new Forms { Metadata = new(1, 10, true, false, "") };
        var plan = await Editor(properties, forms).PrepareAsync(DocumentPropertyServiceTests.Scope, 1, true, true, Guid.Empty, null, Origins, default);
        Assert.Equal(ElectronicFormEditorAction.SelectExisting, plan.Action); Assert.Null(plan.Address); Assert.Equal(0, properties.Saves);
    }
    [Fact]
    public async Task MissingDataInReadonlyOriginCannotLaunchAnEditor()
    {
        var properties = new DocumentPropertyServiceTests.Store(); properties.Current = properties.Current! with { AllowedFields = DocumentPropertyFields.None };
        var plan = await Editor(properties, new()).PrepareAsync(DocumentPropertyServiceTests.Scope, 1, true, true, Guid.Empty, null, Origins, default);
        Assert.Equal(ElectronicFormEditorAction.Denied, plan.Action); Assert.Null(plan.Address);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MismatchedTypeOrDataReadCannotLaunchAnEditor(bool type)
    {
        var forms = new Forms { Metadata = new(1, type ? 99 : 10, !type, true, "https://forms.example.test/edit") };
        var plan = await Editor(new(), forms).PrepareAsync(DocumentPropertyServiceTests.Scope, 1, true, true, Guid.Empty, null, Origins, default);
        Assert.Equal(ElectronicFormEditorAction.Conflict, plan.Action); Assert.Null(plan.Address);
    }
    [Fact]
    public async Task AuthorizedMissingFormIsOnlyAHandoffAndObserveRequiresActualDbExistence()
    {
        var properties = new DocumentPropertyServiceTests.Store(); var forms = new Forms(); var service = Editor(properties, forms);
        var plan = await service.PrepareAsync(DocumentPropertyServiceTests.Scope, 1, true, true, Guid.Empty, null, Origins, default);
        Assert.Equal(ElectronicFormEditorAction.LaunchEditor, plan.Action); Assert.Contains("id=1", plan.Address!.Query);
        Assert.False((await service.ObserveSavedAsync(DocumentPropertyServiceTests.Scope, 1, default))!.HasElectronicData);
        forms.Metadata = forms.Metadata! with { HasElectronicData = true };
        Assert.True((await service.ObserveSavedAsync(DocumentPropertyServiceTests.Scope, 1, default))!.HasElectronicData); Assert.Equal(0, properties.Saves);
    }
    [Fact]
    public async Task NewFormHasNoFakeDocumentIdentityAndRechecksSelectedType()
    {
        var reader = new CreationReader(); var properties = new DocumentPropertyServiceTests.Store(); var service = Creation(reader, properties);
        var plan = await service.PrepareNewAsync(10, 11, ElectronicFormDirection.Outgoing, false, Origins, default);
        Assert.Equal(ElectronicFormCreationAction.LaunchEditor, plan.Action);
        Assert.Equal("?note=A%2BB&docview=2&currentperson=11&docDir=out", plan.Address!.Query); Assert.Equal(2, reader.TypeReads); Assert.Equal(0, properties.Saves);
    }
    [Fact]
    public async Task CurrentPersonRequiresExplicitDirection()
    {
        var reader = new CreationReader();
        await Assert.ThrowsAsync<DocumentContentException>(() => Creation(reader, new()).PrepareNewAsync(10, 11, ElectronicFormDirection.None, true, Origins, default));
        Assert.Equal(1, reader.TypeReads);
    }
    [Fact]
    public async Task RevokedTypeBeforeLaunchReturnsDenied()
    {
        var reader = new CreationReader { RevokeTypeAfterFirstRead = true };
        var plan = await Creation(reader, new()).PrepareNewAsync(10, null, ElectronicFormDirection.None, true, Origins, default);
        Assert.Equal(ElectronicFormCreationAction.Denied, plan.Action); Assert.Null(plan.Address);
    }
    [Theory]
    [InlineData(0, false, ElectronicFormCreationAction.NoContract)]
    [InlineData(2, false, ElectronicFormCreationAction.ChooseContract)]
    [InlineData(1, true, ElectronicFormCreationAction.ChooseContract)]
    [InlineData(1, false, ElectronicFormCreationAction.LaunchEditor)]
    public async Task SoleContractAutoSelectsButMultipleOrFurtherPagesRequireExplicitChoice(int count, bool more, ElectronicFormCreationAction expected)
    {
        var reader = new CreationReader { ContractCount = count, More = more };
        var plan = await Creation(reader, new()).PrepareChildAsync(DocumentPropertyServiceTests.Scope, 1, null, Origins, default);
        Assert.Equal(expected, plan.Action);
        if (expected == ElectronicFormCreationAction.LaunchEditor) { Assert.Equal(42, plan.ContractId); Assert.Equal("?note=A%2BB&docid=1&contractid=42", plan.Address!.Query); }
        else Assert.Null(plan.Address);
    }
    [Fact]
    public async Task RevokedExactContractReturnsConflictWithoutEditor()
    {
        var reader = new CreationReader { RevokeContractAfterFirstRead = true };
        var plan = await Creation(reader, new()).PrepareChildAsync(DocumentPropertyServiceTests.Scope, 1, 42, Origins, default);
        Assert.Equal(ElectronicFormCreationAction.Conflict, plan.Action); Assert.Null(plan.Address);
    }
    [Theory]
    [InlineData("file:///C:/form.html")]
    [InlineData("https://user:secret@forms.example.test/edit")]
    [InlineData("https://forms.example.test/edit#fragment")]
    public void NewAndChildPolicyRejectUnsafeConfigurationBeforeBrowserStartup(string template)
    {
        var policy = new ElectronicFormCreationPolicy();
        Assert.Throws<DocumentContentException>(() => policy.Resolve(new NewElectronicFormNavigation(new(10, "Type", template, false, 1), null, ElectronicFormDirection.None, true, Origins)));
        Assert.Throws<DocumentContentException>(() => policy.Resolve(new ChildElectronicFormNavigation(1, 42, template, Origins)));
    }
    [Fact]
    public void ConfiguredNewAndChildHostUsesTheExistingOptionalStandOriginRestriction()
    {
        const string template="https://forms.example.test.evil.test/edit";
        var policy=new ElectronicFormCreationPolicy();
        var newForm=new NewElectronicFormNavigation(new(10,"Type",template,false,1),null,ElectronicFormDirection.None,true,Origins);
        var childForm=new ChildElectronicFormNavigation(1,42,template,Origins);
        if (DocView.Browser.Contracts.BrowserOrigins.EnforceNavigationOrigins)
        {
            Assert.Throws<DocumentContentException>(()=>policy.Resolve(newForm));
            Assert.Throws<DocumentContentException>(()=>policy.Resolve(childForm));
        }
        else
        {
            Assert.Equal(new Uri(template).Host,policy.Resolve(newForm).Host);
            Assert.Equal(new Uri(template).Host,policy.Resolve(childForm).Host);
        }
    }
    [Fact]
    public void EncodedReservedParametersCannotSmuggleAnotherDocumentOrContract()
    {
        var address = new ElectronicFormCreationPolicy().Resolve(new ChildElectronicFormNavigation(1, 42,
            "https://forms.example.test/edit?%64ocid=99&CONTRACTID=66&id=7&note=A%2BB", Origins));
        Assert.Equal("?note=A%2BB&docid=1&contractid=42", address.Query);
    }
    [Fact]
    public void LiteralPercentIsCanonicalizedOnceLikeExistingFormNavigation()
    {
        var address = new ElectronicFormCreationPolicy().Resolve(new ChildElectronicFormNavigation(1, 42,
            "https://forms.example.test/edit?note=%ZZ", Origins));
        Assert.Equal("?note=%25ZZ&docid=1&contractid=42", address.Query);
    }
    private static ElectronicFormEditorService Editor(DocumentPropertyServiceTests.Store properties, Forms forms) => new(
        DocumentPropertyServiceTests.Service(properties), forms, new ElectronicFormNavigationPolicy(), NullLogger<ElectronicFormEditorService>.Instance);
    private static ElectronicFormCreationService Creation(CreationReader reader, DocumentPropertyServiceTests.Store properties) => new(reader,
        DocumentPropertyServiceTests.Service(properties), new ElectronicFormCreationPolicy(), NullLogger<ElectronicFormCreationService>.Instance);
    private sealed class Forms : IElectronicFormReader
    {
        internal ElectronicFormMetadata? Metadata = new(1, 10, false, true, "https://forms.example.test/edit");
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token) => Task.FromResult(Metadata);
    }
    private sealed class CreationReader : IElectronicFormCreationReader
    {
        internal int TypeReads, ContractReads, ContractCount = 1;
        internal bool More, RevokeTypeAfterFirstRead, RevokeContractAfterFirstRead;
        public Task<ElectronicFormTypePage?> ReadTypesAsync(int? currentPersonId, PageRequest page, CancellationToken token) => Task.FromResult<ElectronicFormTypePage?>(new([], false));
        public Task<ElectronicFormType?> ReadTypeAsync(int typeId, int? currentPersonId, CancellationToken token)
        { TypeReads++; return Task.FromResult<ElectronicFormType?>(RevokeTypeAfterFirstRead && TypeReads > 1 ? null : new(10, "Type", "https://forms.example.test/edit?id=999&note=A%2BB", false, 1)); }
        public Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token) =>
            Task.FromResult<ElectronicFormContractPage?>(new(Enumerable.Range(42, ContractCount).Select(x => new ElectronicFormContract(x, "Contract")).ToArray(), More, "https://forms.example.test/child?docid=99&contractid=88&note=A%2BB"));
        public Task<ElectronicFormContract?> ReadContractAsync(DocumentReadContext context, int documentId, int contractId, CancellationToken token)
        { ContractReads++; return Task.FromResult<ElectronicFormContract?>(RevokeContractAfterFirstRead && ContractReads > 1 ? null : new(contractId, "Contract")); }
    }
}
