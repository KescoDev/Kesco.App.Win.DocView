using DocView.SchemaGuard;

namespace DocView.Tests;

public sealed class SchemaGuardTests
{
    [Fact]
    public void LightweightGateDetectsColumnAndTableCompositionChanges()
    {
        TableColumnSet table = new("db", "dbo", "t", ["a", "b"]);
        Assert.Empty(TableColumns.Compare([table], [table with { Columns = ["a", "b"] }]));
        foreach (string[] columns in new[] { new[] { "a" }, new[] { "a", "b", "c" }, new[] { "a", "renamed" }, new[] { "b", "a" } })
            Assert.NotEmpty(TableColumns.Compare([table], [table with { Columns = columns }]));
        Assert.NotEmpty(TableColumns.Compare([table], []));
        Assert.NotEmpty(TableColumns.Compare([table], [table, table with { Table = "extra" }]));
        Assert.NotEmpty(TableColumns.Compare([table], [table with { Schema = "other" }]));
        Assert.Throws<InvalidDataException>(() => TableColumns.Compare([], []));
        Assert.Throws<ArgumentException>(() => TableColumns.Compare([table], [table, table]));
    }

    [Fact]
    public void OriginalColumnExtractionIncludesComputedColumnsButIgnoresTypesAndOtherDdl()
    {
        var before = SnapshotColumns.Read("db", """
            CREATE TABLE dbo.t (a int NOT NULL, b AS (a + 1), CONSTRAINT pk PRIMARY KEY (a));
            GO
            CREATE VIEW dbo.v AS
            SELECT 'GO' AS text;
            """);
        var after = SnapshotColumns.Read("db", """
            -- GO
            CREATE TABLE [dbo].[t] ([a] bigint NULL, [b] AS (a + 2));
            """);
        Assert.Equal(["a", "b"], Assert.Single(before).Columns);
        Assert.Empty(TableColumns.Compare(before, after));
        Assert.Throws<InvalidDataException>(() => SnapshotColumns.Read("db", """
            CREATE VIEW dbo.v
            AS
            SELECT 1 AS a;
            """));
    }

}
