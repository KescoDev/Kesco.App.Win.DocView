using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class Incident48DatabaseAddressTests
{
    [Theory]
    [InlineData(WebFormAddressKind.ElectronicForm, 11)]
    [InlineData(WebFormAddressKind.PersonSelector, 21)]
    [InlineData(WebFormAddressKind.EmployeeSelector, 22)]
    public async Task OriginalKeysAndDocumentsTableAreUsedOnDemandAndSuccessfulAddressIsCached(WebFormAddressKind kind, int key)
    {
        var database = new Database(" https://forms.example.test/form?language=ru ");
        var reader = new SqlWebFormAddressReader(database);
        var address = await reader.ReadAsync(kind, default);
        Assert.Equal("https://forms.example.test/form?language=ru", address!.AbsoluteUri);
        Assert.Equal(address, await reader.ReadAsync(kind, default));
        Assert.Equal(1, database.Calls);
        Assert.Equal(key, database.Key);
        Assert.Equal("""
            SELECT URL
            FROM dbo.URLs
            WHERE КодURL = @Id;
            """, database.Sql);
    }

    [Fact]
    public async Task MissingAddressDoesNotInventOrCacheAProductionUri()
    {
        var database = new Database(null);
        var reader = new SqlWebFormAddressReader(database);
        Assert.Null(await reader.ReadAsync(WebFormAddressKind.PersonSelector, default));
        database.Value = "https://forms.example.test/person";
        Assert.NotNull(await reader.ReadAsync(WebFormAddressKind.PersonSelector, default));
        Assert.Equal(2, database.Calls);
    }

    [Theory]
    [InlineData("file:///C:/form.html")]
    [InlineData("/relative")]
    [InlineData("https://name:secret@forms.example.test/form")]
    public async Task UnsafeDatabaseUriIsRefused(string value) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => new SqlWebFormAddressReader(new Database(value)).ReadAsync(WebFormAddressKind.PersonSelector, default));

    [Theory]
    [InlineData("")]
    [InlineData("https://forms.example.test/type")]
    public async Task TypeUriTakesPriorityAndDatabaseFallbackIsReadOnlyWhenMissing(string template)
    {
        var database = new Database("https://forms.example.test/fallback");
        var service = new ElectronicFormNavigationService(new Form(template), new ElectronicFormNavigationPolicy(),
            NullLogger.Instance, new SqlWebFormAddressReader(database));
        var address = await service.ResolveAsync(DocumentPropertyServiceTests.Scope, 42, Guid.Empty, true, true,
            new Uri("https://environment.example.test/wrong"), new HashSet<string> { "https://forms.example.test" }, default);
        Assert.Equal(template.Length == 0 ? "/fallback" : "/type", address.AbsolutePath);
        Assert.Equal(template.Length == 0 ? 1 : 0, database.Calls);
        Assert.Contains("id=42", address.Query);
    }

    [Fact]
    public async Task ExistingDocumentEditorUsesDatabaseFallbackWithoutEnvironmentAddress()
    {
        var store = new DocumentPropertyServiceTests.Store();
        var database = new Database("https://forms.example.test/editor");
        var service = new ElectronicFormEditorService(new DocumentPropertyService(store, NullLogger<DocumentPropertyService>.Instance),
            new Form("", 1, store.Current!.Values.TypeId), new ElectronicFormNavigationPolicy(),
            NullLogger<ElectronicFormEditorService>.Instance, new SqlWebFormAddressReader(database));
        var plan = await service.PrepareAsync(DocumentPropertyServiceTests.Scope, 1, true, true, Guid.Empty,
            null, new HashSet<string> { "https://forms.example.test" }, default);
        Assert.Equal(ElectronicFormEditorAction.LaunchEditor, plan.Action);
        Assert.Equal("/editor", plan.Address!.AbsolutePath);
        Assert.Equal(11, database.Key);
    }

    private sealed class Form(string template, int id = 42, int type = 7) : IElectronicFormReader
    {
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocView.Domain.DocumentReadContext context, int documentId, CancellationToken token) =>
            Task.FromResult<ElectronicFormMetadata?>(new(id, type, id == 42, true, template));
    }

    private sealed class Database(string? value) : IDatabaseExecutor
    {
        internal string? Value = value;
        internal int Calls, Key;
        internal string? Sql;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        {
            cancellationToken.ThrowIfCancellationRequested(); Calls++; Sql = sql;
            Key = (int)((Dictionary<string, object?>)parameters!)["Id"]!;
            IReadOnlyList<T> rows = Value is null ? [] : [(T)(object)Value];
            return Task.FromResult(rows);
        }
    }
}
