using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Deterministically delayed provider responses must not publish obsolete choices or outlive owned shutdown.</summary>
public sealed class SourceLookupLifetimeTests
{
    [Fact]
    public async Task ClosingSelectedTypeListCancelsDirectoryAndViewportNamesBeforeWaiting()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>());
        var probe = new Probe();
        var picker = new LookupController(new(store, probe, store, store, NullLogger<CatalogBrowser>.Instance),
            LookupKind.DocumentType, "0001C", LookupValueFormat.Types);
        var directory = picker.SearchAsync("");
        var names = picker.ResolveTypeNamesAsync(picker.Selected);
        await Task.WhenAll(probe.Generic.Entered.Task, probe.Names.Entered.Task).WaitAsync(TimeSpan.FromSeconds(3));
        var close = picker.DisposeAsync().AsTask();
        try
        {
            Assert.True(probe.Generic.Token.IsCancellationRequested);
            Assert.True(probe.Names.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        }
        finally
        {
            probe.Generic.Result.TrySetResult(new([new(1, "Late type")], false));
            probe.Names.Result.TrySetResult([new(1, "Late caption")]);
            await Task.WhenAll(directory, names, close).WaitAsync(TimeSpan.FromSeconds(3));
        }
        Assert.Empty(picker.Items); Assert.False(Assert.Single(picker.Selected).Observed);
        Assert.Equal("0001C", picker.BuildValue());
    }

    [Fact]
    public async Task ClosingPersonListInvalidatesBothSuggestionsAndVisibleNamePublication()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>());
        var probe = new Probe();
        var option = new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter())
            .Apply("<Options/>", null, "ЛицаКонтрагенты", new Dictionary<string, string> { ["value"] = "0001,bad" }).Options.Single();
        var editor = new SearchPersonEditorController(option, new(store, probe, store, store, NullLogger<CatalogBrowser>.Instance));
        var hints = editor.InputAsync("A"); var names = editor.ResolveNamesAsync(editor.Items);
        await Task.WhenAll(probe.Generic.Entered.Task, probe.Names.Entered.Task).WaitAsync(TimeSpan.FromSeconds(3));
        var close = editor.DisposeAsync().AsTask();
        try
        {
            Assert.True(probe.Generic.Token.IsCancellationRequested);
            Assert.True(probe.Names.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        }
        finally
        {
            probe.Generic.Result.TrySetResult(new([new(1, "Late hint")], false));
            probe.Names.Result.TrySetResult([new(1, "Late caption")]);
            await Task.WhenAll(hints, names, close).WaitAsync(TimeSpan.FromSeconds(3));
        }
        Assert.Empty(editor.Candidates); Assert.All(editor.Items, x => Assert.False(x.NameResolved));
        Assert.Equal("0001,bad", editor.Attributes()["value"]);
    }

    [Fact]
    public async Task ClosingPrintedChooserCancelsBothDirectoriesBeforeDrainingEither()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>());
        var probe = new Probe();
        var picker = new PrintedFormPickerController(new(store, probe, store, store, NullLogger<CatalogBrowser>.Instance));
        var read = picker.FilterAsync("", true, true);
        await probe.Types.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await probe.Forms.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var close = picker.DisposeAsync().AsTask();
        try
        {
            Assert.True(probe.Types.Token.IsCancellationRequested);
            Assert.True(probe.Forms.Token.IsCancellationRequested);
            Assert.False(close.IsCompleted);
        }
        finally
        {
            probe.Types.Result.TrySetResult(new([new(1, "Late type")], false));
            probe.Forms.Result.TrySetResult(new([new(2, "Late form")], false));
            await Task.WhenAll(read, close).WaitAsync(TimeSpan.FromSeconds(3));
        }
        Assert.Empty(picker.Types); Assert.Empty(picker.Forms);
        Assert.False(picker.TypesBusy); Assert.False(picker.FormsBusy);
    }

    [Fact]
    public async Task SupersedingEmployeeInputCannotApplyAnEarlierEnterEvenWhenProviderIgnoresCancellation()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>());
        var probe = new Probe(); var chosen = new List<IReadOnlyList<LookupEntry>>();
        await using var input = new SearchEmployeeInputController(new(store, probe, store, store, NullLogger<CatalogBrowser>.Instance), chosen.Add);
        var old = input.InputAsync("old", confirm: true);
        await probe.Employees.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var current = input.InputAsync("new");
        Assert.True(probe.Employees.Token.IsCancellationRequested);
        probe.Employees.Result.TrySetResult(new([new(1, "Old")], false));
        await Task.WhenAll(old, current).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Empty(chosen); Assert.Equal("New", Assert.Single(input.Candidates).Caption);
        Assert.Equal(2, probe.EmployeeReads); Assert.Equal("new", input.Text);
    }

    [Fact]
    public async Task ClosingStorageTreeInvalidatesLateRootReadAndWaitsForItsCompletion()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>());
        var probe = new Probe();
        var picker = new StoragePickerController(new(store, probe, store, store, NullLogger<CatalogBrowser>.Instance));
        var read = picker.InitializeAsync(null);
        await probe.Storages.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var close = picker.DisposeAsync().AsTask();
        try { Assert.True(probe.Storages.Token.IsCancellationRequested); Assert.False(close.IsCompleted); }
        finally
        {
            probe.Storages.Result.TrySetResult(new([new(1, null, "Late root", false)], false));
            await Task.WhenAll(read, close).WaitAsync(TimeSpan.FromSeconds(3));
        }
        Assert.Empty(picker.Root.Children); Assert.Null(picker.Selected); Assert.False(picker.IsBusy);
    }

    private sealed class Pending<T>
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<T> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationToken Token { get; private set; }
        internal Task<T> Read(CancellationToken token) { Token = token; Entered.TrySetResult(); return Result.Task; }
    }

    private sealed class Probe : ILookupReader, IPrintedFormLookupReader, IStorageLookupReader, ISearchEmployeeReader,
        ITypeLookupReader, ISearchPersonDirectory
    {
        internal Pending<LookupPage> Types { get; } = new();
        internal Pending<LookupPage> Forms { get; } = new();
        internal Pending<LookupPage> Employees { get; } = new();
        internal Pending<StorageDirectoryPage> Storages { get; } = new();
        internal Pending<LookupPage> Generic { get; } = new();
        internal Pending<IReadOnlyList<LookupEntry>> Names { get; } = new();
        internal int EmployeeReads { get; private set; }
        public Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token) => Generic.Read(token);
        public Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section, int? parent, string text, PageRequest page, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> HasTypeChildrenAsync(int typeId, CancellationToken token) => throw new NotSupportedException();
        public Task<int?> LocateTypeLookupAsync(int typeId, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Names.Read(token);
        public Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token) => Generic.Read(token);
        public Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Names.Read(token);
        public Task<bool> RememberSearchPersonAsync(int id, CancellationToken token) => throw new NotSupportedException();
        public Task<LookupPage> ReadPrintableTypesAsync(string text, PageRequest page, CancellationToken token) => Types.Read(token);
        public Task<LookupPage> ReadPrintedFormsAsync(int? type, string text, PageRequest page, CancellationToken token) => Forms.Read(token);
        public Task<StorageDirectoryPage> ReadStorageChildrenAsync(int? parent, PageRequest page, CancellationToken token) => Storages.Read(token);
        public Task<IReadOnlyList<StorageDirectoryRouteStep>> ReadStorageRouteAsync(int id, CancellationToken token) => throw new NotSupportedException();
        public Task<LookupPage> ReadSearchEmployeesAsync(EmployeeSearch search, PageRequest page, CancellationToken token) =>
            ++EmployeeReads == 1 ? Employees.Read(token) : Task.FromResult(new LookupPage([new(2, "New")], false));
        public Task<IReadOnlyList<LookupEntry>> ReadSearchEmployeeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => throw new NotSupportedException();
    }
}
