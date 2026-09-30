using DocView.SchemaGuard;

namespace DocView.Tests;

public sealed class SchemaGuardTests
{
    [Fact]
    public void FastFingerprintRejectsChangedMissingAddedAndUnsupportedCatalogs()
    {
        var expected = new CatalogFingerprint(1, [new("test", 0, 2, "digest")]);
        Assert.Empty(MetadataFingerprint.Compare(expected, expected));
        Assert.NotEmpty(MetadataFingerprint.Compare(expected, new(1, [new("test", 0, 2, "other digest")])));
        Assert.NotEmpty(MetadataFingerprint.Compare(expected, new(1, [])));
        Assert.NotEmpty(MetadataFingerprint.Compare(expected, new(1, [new("test", 0, 2, "digest"), new("test", 1, 0, "extra")])));
        Assert.NotEmpty(MetadataFingerprint.Compare(expected, new(2, expected.Sections)));
    }

    [Theory]
    [InlineData("CREATE TABLE dbo.t(a int NOT NULL);", "CREATE TABLE dbo.t(a bigint NOT NULL);")]
    [InlineData("CREATE TABLE dbo.t(a int NOT NULL);", "CREATE TABLE dbo.t(a int NULL);")]
    [InlineData("CREATE TABLE dbo.t(a int);", "CREATE TABLE dbo.t(a int,b int);")]
    [InlineData("CREATE TABLE dbo.t(a int IDENTITY(1,1));", "CREATE TABLE dbo.t(a int IDENTITY(1,2));")]
    [InlineData("ALTER TABLE dbo.t ADD CONSTRAINT df DEFAULT(1) FOR a;", "ALTER TABLE dbo.t ADD CONSTRAINT df DEFAULT(2) FOR a;")]
    [InlineData("ALTER TABLE dbo.t WITH CHECK ADD CONSTRAINT ck CHECK(a>0);", "ALTER TABLE dbo.t WITH NOCHECK ADD CONSTRAINT ck CHECK(a>0);")]
    [InlineData("CREATE INDEX ix ON dbo.t(a ASC);", "CREATE INDEX ix ON dbo.t(a DESC);")]
    [InlineData("CREATE VIEW dbo.v AS SELECT 1 AS a;", "CREATE VIEW dbo.v AS SELECT 2 AS a;")]
    [InlineData("CREATE PROCEDURE dbo.p AS SELECT 'a';", "CREATE PROCEDURE dbo.p AS SELECT 'A';")]
    [InlineData("CREATE TRIGGER dbo.tr ON dbo.t AFTER UPDATE AS SELECT 1;", "CREATE TRIGGER dbo.tr ON dbo.t AFTER UPDATE AS SELECT 2;")]
    [InlineData("CREATE TABLE dbo.t(a int,b AS ((a+1)*2));", "CREATE TABLE dbo.t(a int,b AS (a+1*2));")]
    public void ActualDefinitionChangesFailComparison(string expected, string actual)
        => Assert.NotEmpty(SchemaComparison.Compare(SchemaScript.Read(expected), SchemaScript.Read(actual)));

    [Fact]
    public void HarmlessWhitespaceQuotesAndSqlServerExpressionParenthesesAreEquivalent()
    {
        const string before = "CREATE TABLE dbo.t(a int,b AS ((a+1)*2));\nGO\nALTER TABLE dbo.t ADD CONSTRAINT df DEFAULT(0) FOR a;";
        const string after = "-- header\nCREATE TABLE [dbo].[t]([a] [int], [b] AS ((([a]+(1)))*(2)));\nGO\nALTER TABLE [dbo].[t] ADD CONSTRAINT [df] DEFAULT((0)) FOR [a];";
        Assert.Empty(SchemaComparison.Compare(SchemaScript.Read(before), SchemaScript.Read(after)));
    }

    [Fact]
    public void AdditionDeletionAndDuplicatesCannotBeHiddenByOrdering()
    {
        var one = SchemaScript.Read("CREATE TABLE dbo.t(a int);\nGO\nCREATE VIEW dbo.v AS SELECT 'GO' AS a;");
        Assert.Equal(2, one.Count);
        Assert.Empty(SchemaComparison.Compare(one, one.Reverse().ToArray()));
        Assert.NotEmpty(SchemaComparison.Compare(one, one.Take(1).ToArray()));
        Assert.NotEmpty(SchemaComparison.Compare(one, one.Concat(one.Take(1)).ToArray()));
    }

    [Fact]
    public void PersistedModuleSetOptionsArePartOfItsDefinitionAndCommentsAreNot()
    {
        var on = SchemaScript.Read("SET ANSI_NULLS ON\nGO\nCREATE VIEW dbo.v AS SELECT 1 AS a;");
        var off = SchemaScript.Read("SET ANSI_NULLS OFF\nGO\nCREATE VIEW dbo.v AS SELECT 1 AS a;");
        Assert.NotEmpty(SchemaComparison.Compare(on, off));
        Assert.Empty(SchemaComparison.Compare(on, SchemaScript.Read("/* GO */ CREATE VIEW dbo.v AS SELECT 1 AS a; -- GO")));
    }
}
