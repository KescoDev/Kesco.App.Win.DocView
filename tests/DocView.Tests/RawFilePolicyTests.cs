using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed class RawFilePolicyTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task SqlFileHonorsDefaultAndExplicitModeWhileExportRemainsProtected(bool? mode, bool rawExpected)
    {
        using var directory = new LoggingTests.TemporaryLogs();
        var options = new DocViewLoggingOptions { Directory = directory.Path };
        if (mode is { } selected) options = options with { DisableAnonymization = selected };
        await using var provider = new JsonFileLoggerProvider(options);
        using var factory = DocViewLoggingComposition.CreateFactory(provider);
        string text = "exec dbo.RawFixture @p -- synthetic-raw-sql";
        var connection = SqlConnectionIdentity.Capture("DS_doc", "Server=RawFixture;Database=RawCatalog;User ID=U;Password=synthetic-raw-password");
        var diagnostics = new ManagementDiagnostics(provider, factory.CreateLogger("RawFixture"));
        diagnostics.PublishSql(new(Guid.NewGuid(), null, "DS_doc", "Fixture.Read", "Text", null, false,
            new Dictionary<string, string>(), OperationOutcome.Error, RawCommandText: text,
            ParameterValues: new Dictionary<string, string> { ["@p"] = "synthetic-raw-parameter" },
            RawError: "synthetic-raw-error", Connection: connection));
        var live = Assert.Single(provider.RawDiagnostics.Read(0).Events);
        string export = JsonSerializer.Serialize(ManagementSafeExport.Protect(live));
        await provider.DisposeAsync();
        string line = Assert.Single(directory.Lines, x => x.Contains("SqlCommandObservation"));
        foreach (string marker in new[] { "synthetic-raw-sql", "synthetic-raw-password", "synthetic-raw-parameter", "synthetic-raw-error" })
        {
            Assert.Equal(rawExpected, line.Contains(marker, StringComparison.Ordinal));
            Assert.DoesNotContain(marker, export);
        }
        using var json = JsonDocument.Parse(line);
        if (rawExpected)
        {
            var fields = json.RootElement.GetProperty("Properties");
            Assert.Equal("RawFixture", fields.GetProperty("ConnectionServer").GetString());
            Assert.Equal("RawCatalog", fields.GetProperty("ConnectionDatabase").GetString());
            Assert.Equal(connection.Raw, fields.GetProperty("ConnectionString").GetString());
            Assert.Equal(text, fields.GetProperty("SafeCommand").GetString());
        }
        var readback = live with { Readback = true, ProtectedProjection = null, Message = "SQL observation" };
        string historicalExport = JsonSerializer.Serialize(ManagementSafeExport.Protect(readback));
        foreach (string marker in new[] { "synthetic-raw-sql", "synthetic-raw-password", "synthetic-raw-parameter", "synthetic-raw-error" })
            Assert.DoesNotContain(marker, historicalExport);
    }

    [Fact]
    public void MissingPolicyUsesDedicatedLogsDirectory()
    {
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "logs"), new DocViewLoggingOptions().Directory);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "logs"), DocViewLoggingOptions.Load("missing-raw-policy.json", _ => null).Directory);
    }
}
