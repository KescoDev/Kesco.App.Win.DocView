using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Large directories remain pageable; selected/default IDs never depend on the first 1024 rows.</summary>
public sealed class PagedSaveDirectoryTests
{
    private static SimulatedCatalogStore Store() => new([],
        Enumerable.Range(1, 1500).Select(id => new SimulatedCatalogType(id, null, $"Type {id:D4}")).ToArray(),
        new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>
        {
            [LookupKind.Person] = Enumerable.Range(1, 1500).Select(id => new LookupEntry(id, $"Person {id:D4}")).ToArray()
        }, new(1))
    {
        SearchPersonDirectory = Enumerable.Range(1, 1500).Select(id => new SimulatedPersonDirectoryEntry(id, $"Person {id:D4}", $"Person {id:D4}")).ToArray(),
        StorageDirectory = Enumerable.Range(1, 1500).Select(id => new SimulatedStorageDirectoryEntry(id, null, $"Storage {id:D4}", id)).ToArray()
    };

    private static PagedSaveDirectoryViewModel Model(SimulatedCatalogStore store, ILookupReader? directory = null) =>
        new(new CatalogBrowser(store, directory ?? store, store, store, NullLogger<CatalogBrowser>.Instance));

    [Fact]
    public async Task SelectedTypeAndPersonAfterRow1024ResolveWithoutDirectoryEnumeration()
    {
        using var store = Store(); var observed = new ObservedDirectory(store); var model = Model(store, observed);
        var rows = await model.ResolveSelectedAsync(1499, [1498, 9999], default);
        Assert.Equal("Type 1499", Assert.Single(rows.Types).Caption);
        Assert.Equal(new[] { 1498, 9999 }, rows.Persons.Select(row => row.Id));
        Assert.Equal("Person 1498", rows.Persons[0].Caption); Assert.Contains("9999", rows.Persons[1].Caption);
        Assert.Equal(0, observed.PageReads); Assert.Equal(new[] { 1499 }, observed.TypeIds);
        Assert.Equal(new[] { 1498, 9999 }, observed.PersonIds);
    }

    [Fact]
    public async Task UnsetTypeDoesNotFetchOrAutomaticallySelectFirstDirectoryRow()
    {
        using var store = Store(); var observed = new ObservedDirectory(store);
        var rows = await Model(store, observed).ResolveSelectedAsync(0, [], default);
        Assert.Empty(rows.Types); Assert.Empty(rows.Persons); Assert.Equal(0, observed.PageReads);
        Assert.Empty(observed.TypeIds); Assert.Empty(observed.PersonIds);
    }

    [Fact]
    public async Task TypeAndPersonCanBeChosenFromEleventhPageAndSearchBeyondFormerCap()
    {
        using var store = Store(); var model = Model(store);
        await using var types = model.CreateTypePicker(); await types.SearchAsync("");
        for (int page = 0; page < 10; page++) await types.PageAsync(1);
        Assert.Equal(1000, types.Offset); Assert.Equal(100, types.Items.Count);
        await types.SelectAsync(types.Items.Single(row => row.Id == 1050), DocumentTypeLookupSection.All);
        Assert.Equal(1050, types.BuildChoice().Entry.Id);
        await types.SearchAsync("1499"); await types.SelectAsync(Assert.Single(types.Items), DocumentTypeLookupSection.All);
        Assert.Equal(1499, types.BuildChoice().Entry.Id);
        await using var people = model.CreatePersonPicker([1498]); await people.SearchAsync("");
        for (int page = 0; page < 10; page++) await people.PageAsync(1);
        people.Add(people.Items.Single(row => row.Id == 1050));
        Assert.Equal("1498,1050", people.BuildValue());
        await people.SearchAsync("1499"); people.Add(Assert.Single(people.Items));
        Assert.Equal("1498,1050,1499", people.BuildValue());
        await people.SearchAsync("missing"); Assert.Empty(people.Items);
        Assert.Equal("1498,1050,1499", people.BuildValue());
    }

    [Fact]
    public async Task StorageRestoresSelectedRouteAfterRow1024WithoutWalkingAllSiblingPages()
    {
        using var store = Store(); await using var storage = Model(store).CreateStoragePicker();
        await storage.InitializeAsync(1499);
        Assert.Equal(1400, storage.Root.Offset); Assert.Equal(100, storage.Root.Children.Count);
        Assert.Equal(1499, storage.Accept().Id);
    }

    [Fact]
    public async Task CaptionReadsAreBoundedAndDoNotDropSelectedIdsOutsideVisiblePage()
    {
        using var store = Store(); var observed = new ObservedDirectory(store);
        var selected = Enumerable.Range(1100, 250).ToImmutableArray();
        var rows = await Model(store, observed).ResolveSelectedAsync(1499, selected, default);
        Assert.Equal(100, observed.PersonIds.Length); Assert.Equal(selected, rows.Persons.Select(row => row.Id));
        Assert.Equal(0, observed.PageReads);
    }

    [Fact]
    public async Task DisposedPickerCancelsPendingPageAndKeepsOriginalSelectedIdentity()
    {
        using var store = Store(); var observed = new ObservedDirectory(store) { Wait = true };
        var picker = Model(store, observed).CreatePersonPicker([1499]);
        var pending = picker.SearchAsync(""); await observed.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await picker.DisposeAsync(); await pending;
        Assert.True(observed.Cancelled); Assert.Equal("1499", picker.BuildValue()); Assert.Empty(picker.Items);
    }

    private sealed class ObservedDirectory(SimulatedCatalogStore store) : ILookupReader, ITypeLookupReader, ISearchPersonDirectory
    {
        internal int PageReads; internal int[] TypeIds = [], PersonIds = [];
        internal bool Wait, Cancelled;
        internal TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token)
        {
            PageReads++; Started.TrySetResult();
            if (Wait) try { await Task.Delay(Timeout.Infinite, token); } catch (OperationCanceledException) { Cancelled = true; throw; }
            return await store.ReadLookupAsync(kind, text, page, token);
        }
        public Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids, CancellationToken token)
        { TypeIds = ids.ToArray(); return store.ReadTypeNamesAsync(ids, token); }
        public Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token)
        { PersonIds = ids.ToArray(); return store.ReadSearchPersonNamesAsync(ids, token); }
        public Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section, int? parentId, string text, PageRequest page, CancellationToken token) => store.ReadTypeLookupAsync(section, parentId, text, page, token);
        public Task<bool> HasTypeChildrenAsync(int typeId, CancellationToken token) => store.HasTypeChildrenAsync(typeId, token);
        public Task<int?> LocateTypeLookupAsync(int typeId, CancellationToken token) => store.LocateTypeLookupAsync(typeId, token);
        public Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token) => store.ReadRecentPersonsAsync(search, page, token);
        public Task<bool> RememberSearchPersonAsync(int id, CancellationToken token) => throw new InvalidOperationException("Caption resolution must not update recents.");
    }
}
