using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Opt-in, read-only tests against the existing localhost stand. No schemas or application rows are changed.</summary>
[Collection("SQL stand")]
public sealed class SqlStandTests
{
    private static SqlDatabaseExecutor Executor(int timeout = 25) => new(
        "Server=localhost;Database=Документы;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.Tests",
        NullLogger<SqlDatabaseExecutor>.Instance, timeout);

    [SqlStandFact]
    public async Task SeededWorkspacePagesMetadataAndPrivateEmployeeIsolationArePreserved()
    {
        var executor = Executor();
        var reader = new SqlArchiveReader(executor);
        var workspace = await reader.GetWorkspaceAsync(default);
        var employee = Assert.Single(workspace.Employees);
        Assert.Equal(3, workspace.Folders.Count);
        var root = new WorkFolderKey(employee.Id);
        var first = await reader.GetDocumentsAsync(root, new(), default);
        var last = await reader.GetDocumentsAsync(root, new(100), default);
        Assert.Equal(100, first.Items.Count); Assert.True(first.HasMore);
        Assert.Equal(25, last.Items.Count); Assert.False(last.HasMore);
        Assert.Empty(first.Items.Select(x => x.WorkItemId).Intersect(last.Items.Select(x => x.WorkItemId)));
        Assert.Equal("DV-TEST-125", first.Items[0].Number);
        Assert.Equal(first.Items[0].TypeName, first.Items[0].Title); // Empty title falls back to type.
        Assert.Null(first.Items[1].DocumentDate);
        var details = await reader.GetDocumentAsync(root, first.Items[0].DocumentId, default);
        Assert.NotNull(details); Assert.Equal(first.Items[0].Title, details.Title);
        Assert.Contains("DOCVIEW-TEST-v1:", details.Description);
        var contracts = workspace.Folders.Single(x => x.Name == "Тестовые договоры");
        Assert.Equal(10, (await reader.GetDocumentsAsync(contracts.Key, new(), default)).Items.Count);
        Assert.Null(await reader.GetDocumentAsync(contracts.Key, first.Items[0].DocumentId, default));
        var hiddenOwner = Assert.Single(await executor.QueryAsync<int>("Test.HiddenOwner",
            """
                SELECT КодСотрудника
                FROM Инвентаризация.dbo.Сотрудники
                WHERE Login = 'docview.test.reviewer'
                """, null, default));
        var hiddenDocument = Assert.Single(await executor.QueryAsync<int>("Test.HiddenDocument",
            """
                SELECT КодДокумента
                FROM dbo.Документы
                WHERE НомерДокумента = N'DV-TEST-139'
                AND Описание LIKE N'DOCVIEW-TEST-v1:%'
                """, null, default));
        Assert.Empty((await reader.GetDocumentsAsync(new(hiddenOwner), new(), default)).Items);
        Assert.Null(await reader.GetDocumentAsync(new(hiddenOwner), hiddenDocument, default));
        Assert.Null(await reader.GetDocumentAsync(root, hiddenDocument, default));
    }

    [SqlStandFact]
    public async Task MainImageUsesAuthorizedFolderAndLocalArchiveMetadata()
    {
        var executor = Executor(); var reader = new SqlArchiveReader(executor);
        var workspace = await reader.GetWorkspaceAsync(default); var root = new WorkFolderKey(workspace.Employees.Single().Id);
        var document = (await reader.GetDocumentsAsync(root, new(), default)).Items.First();
        var catalog = new SqlStandImageCatalog(executor, Environment.MachineName);
        var image = await catalog.FindMainImageAsync(root, document.DocumentId, 0, default);
        Assert.NotNull(image); Assert.Equal("PDF", image.Format); Assert.Equal(3, image.DeclaredPages); Assert.Equal(0, image.StoredQuarterTurns);
        Assert.Equal(document.MainImageId, image.ImageId); Assert.Single(image.ArchiveRoots);
        Assert.Null(await catalog.FindMainImageAsync(workspace.Folders.First().Key, document.DocumentId, 0, default));
        Assert.Null(await new SqlStandImageCatalog(executor, "nonexistent-stand").FindMainImageAsync(root, document.DocumentId, 0, default));
    }

    [SqlStandFact]
    public async Task ExecutorMapsNullableAndCyrillicMetadataWithoutDroppingUnicode()
    {
        var rows = await Executor().QueryAsync<WorkDocument>("Test.Mapping", """
            SELECT CAST (1 AS int) AS WorkItemId,
            CAST (1001 AS int) AS DocumentId,
            CAST (N'Договор' AS nvarchar (30)) AS TypeName,
            CAST (N'Тестовый' AS nvarchar (30)) AS Title,
            CAST (N'Т-001' AS nvarchar (30)) AS Number,
            CAST (NULL AS datetime) AS DocumentDate,
            CAST (N'Описание' AS nvarchar (100)) AS Description,
            CAST (NULL AS datetime) AS MessageAt,
            CAST (0 AS bit) AS IsRead,
            CAST (NULL AS int) AS MainImageId,
            CAST (N'БР' AS nvarchar (2)) AS AccountingMarks;
            """, null, default);
        var row = Assert.Single(rows);
        Assert.Equal("Тестовый", row.Title); Assert.Equal("БР", row.AccountingMarks);
        Assert.Null(row.DocumentDate); Assert.Null(row.MainImageId); Assert.False(row.IsRead);
    }

    [SqlStandFact]
    public async Task CancellationOfRunningCommandIsNotReportedAsDatabaseFailureAndNextCallSucceeds()
    {
        var executor = Executor();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.QueryAsync<int>("Test.Cancel", "WAITFOR DELAY '00:00:05'; SELECT 1;", null, cancellation.Token));
        Assert.Equal(42, Assert.Single(await executor.QueryAsync<int>("Test.ReusePool", "SELECT @value;", new { value = 42 }, default)));
    }

    [SqlStandFact]
    public async Task CommandTimeoutIsClassifiedAndDoesNotMasqueradeAsAnEmptyList()
    {
        var error = await Assert.ThrowsAsync<DatabaseFailureException>(() => Executor(1)
            .QueryAsync<int>("Test.Timeout", "WAITFOR DELAY '00:00:05'; SELECT 1;", null, default));
        Assert.Equal(DatabaseFailureKind.Timeout, error.Kind);
    }

    [SqlStandFact]
    public async Task MalformedQueryProducesSanitizedCentralFailure()
    {
        var error = await Assert.ThrowsAsync<DatabaseFailureException>(() => Executor()
            .QueryAsync<int>("Test.BadSql", """
                SELECT secret_private_test_column
                FROM sys.objects
                """, null, default));
        Assert.Equal(DatabaseFailureKind.Execution, error.Kind);
        Assert.DoesNotContain("secret_private_test_column", error.ToString());
    }
}

internal sealed class SqlStandFactAttribute : FactAttribute
{
    public SqlStandFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_TEST_SQL") != "1") Skip = "Set DOCVIEW_TEST_SQL=1 for localhost synthetic-stand checks; folder tests restore their fixture names.";
    }
}

/// <summary>Explicit opt-in for parameterized real-SQL regressions; every case also verifies the owned synthetic stand.</summary>
internal sealed class SqlStandTheoryAttribute : TheoryAttribute
{
    public SqlStandTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_TEST_SQL") != "1")
            Skip = "Set DOCVIEW_TEST_SQL=1 for localhost synthetic-stand checks with fixture rollback.";
    }
}
