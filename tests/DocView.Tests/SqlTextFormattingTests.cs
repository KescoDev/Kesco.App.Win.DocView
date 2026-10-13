using System.Data;
using DocView.DataAccess;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DocView.Tests;

public sealed class SqlTextFormattingTests
{
    [Theory]
    [InlineData("""
        select
            Id,
            Name

        from dbo.Users

        where Id = @Id
          and Name = N'a  b';
        """)]
    [InlineData("""
        IF @@ROWCOUNT <> 1
        RETURN;
        SELECT *
        FROM dbo.Items WITH (NOLOCK)
        WHERE Id != @Id
        AND Id >= 1;
        """)]
    [InlineData("""
        DECLARE @Id int;
        SELECT @Id = Id
        FROM dbo.Items WITH (UPDLOCK, HOLDLOCK);
        IF @Id IS NULL
        BEGIN
            RAISERROR ('missing', 16, 1);
            RETURN;
        END;
        """)]
    [InlineData("""
        SELECT N'строка <>  -- /* x */' AS [MixedCase],
        [Код]
        FROM dbo.[Таблица]
        WHERE [Код] = @Код;
        """)]
    [InlineData("""
        SELECT N'first
        second' AS Literal
        FROM dbo.Items;
        -- leave this comment
        SELECT 2;
        """)]
    [InlineData("""
        SELECT x.Id
        FROM dbo.Items x
        WHERE NOT EXISTS(

            SELECT 1
            FROM dbo.Other y
            WHERE y.Id = x.Id

        );
        """)]
    [InlineData("""
        SELECT *
        FROM dbo.Items
        WHERE Id IN @Ids
        ORDER BY Id;
        """)]
    public void KeepsExactTokensAndValidGrammar(string original)
    {
        string formatted = SqlTextFormatting.Format(original);
        Assert.Equal(Signature(original), Signature(formatted));
        var parser = new TSql160Parser(true);
        parser.Parse(new StringReader(original), out var before);
        parser.Parse(new StringReader(formatted), out var after);
        Assert.Equal(before.Count, after.Count);
        Assert.Equal(formatted, SqlTextFormatting.Format(formatted));
    }

    [Fact]
    public void SelectColumnsAndClausesBecomeMultilineWithoutChangingSpelling()
    {
        string compact = string.Join(" ", "select", "Id,Name", "from", "dbo.Users", "where", "Id=@Id");
        var formatted = SqlTextFormatting.Format(compact);
        Assert.Contains('\n', formatted);
        Assert.Contains("select", formatted);
        Assert.Contains("dbo.Users", formatted);
        Assert.Contains("@Id", formatted);
    }

    [Fact]
    public void ActualBoundCommandFormatsExpandedListsWithoutChangingParameters()
    {
        using var command = new Microsoft.Data.SqlClient.SqlCommand();
        command.CommandType = CommandType.Text;
        command.CommandText = string.Join(" ", "SELECT", "Id,Name", "FROM", "dbo.Items", "WHERE", "Id IN (@Ids1,@Ids2)");
        var first = command.Parameters.Add("@Ids1", SqlDbType.Int); first.Value = 7;
        var second = command.Parameters.Add("@Ids2", SqlDbType.Int); second.Value = 9;
        string original = command.CommandText;
        SqlTextFormatting.PrepareCommand(command);
        Assert.Contains('\n', command.CommandText);
        Assert.Equal(Signature(original), Signature(command.CommandText));
        Assert.Equal(2, command.Parameters.Count);
        Assert.Same(first, command.Parameters[0]); Assert.Same(second, command.Parameters[1]);
        Assert.Equal(7, first.Value); Assert.Equal(9, second.Value);
        Assert.Equal(SqlDbType.Int, first.SqlDbType); Assert.Equal(SqlDbType.Int, second.SqlDbType);
    }

    [Fact]
    public void StoredProcedureRpcNameRemainsExact()
    {
        const string name = "dbo.sp_СохранитьИзображение";
        Assert.Same(name, SqlTextFormatting.Format(name, CommandType.StoredProcedure));
        Assert.Same(name, SqlTextFormatting.Format(name, CommandType.TableDirect));
    }

    [Fact]
    public void ConcatenatedFragmentsKeepTheirWhitespaceBoundaries()
    {
        const string prefix = """
             SELECT Id
            FROM dbo.Items
            WHERE 
            """;
        string formatted = SqlTextFormatting.Format(prefix);
        Assert.StartsWith(" ", formatted); Assert.EndsWith(" ", formatted);
        Assert.Equal(Signature(prefix + "Id=@Id"), Signature(formatted + "Id=@Id"));
    }

    [Fact]
    public async Task ConcurrentAndEvictedCommandsRemainEquivalent()
    {
        await Task.WhenAll(Enumerable.Range(0, 300).Select(i => Task.Run(() =>
        {
            string sql = $$"""
                SELECT {{i}} AS Id
                FROM dbo.Items
                WHERE Id = @Id
                """;
            Assert.Equal(Signature(sql), Signature(SqlTextFormatting.Format(sql)));
        })));
    }

    [Fact]
    public void ScriptBatchSeparatorsAndLineCommentsRemainOnTheirOwnLines()
    {
        string sql = """
            SELECT 1;
            GO
            -- second batch
            SELECT 2;
            GO
            
            """;
        var parser = new TSql160Parser(true);
        var before = (TSqlScript)parser.Parse(new StringReader(sql), out var errors);
        Assert.Empty(errors);
        var after = (TSqlScript)parser.Parse(new StringReader(SqlTextFormatting.Format(sql)), out errors);
        Assert.Empty(errors); Assert.Equal(before.Batches.Count, after.Batches.Count);
    }

    private static string[] Signature(string sql) => new TSql160Parser(true)
        .GetTokenStream(new StringReader(sql), out _)
        .Where(t => t.TokenType is not TSqlTokenType.WhiteSpace and not TSqlTokenType.EndOfFile)
        .Select(t => $"{t.TokenType}:{t.Text}").ToArray();
}
