using System.Data;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

public sealed class SqlNativeFaxAccessTests
{
    [Theory]
    [InlineData(true, FaxDirection.Incoming)]
    [InlineData(true, FaxDirection.Outgoing)]
    [InlineData(false, FaxDirection.Incoming)]
    public async Task ActualViewVisibilityPreservesLegacyEnvelopeAndNeverGrantsSendOrMail(bool visible, FaxDirection direction)
    {
        var database = new ReadOnly { Visible = visible };
        var access = new SqlNativeFaxAccess(database);
        var rights = await access.ReadAsync(7, 101, direction, default);
        Assert.Equal(visible, rights.Read); Assert.Equal(visible, rights.Save);
        Assert.Equal(visible && direction == FaxDirection.Incoming, rights.EditIncoming);
        Assert.False(rights.Send); Assert.False(rights.MailResend);
        SqlTokenAssert.Contains("SID=SUSER_SID()", database.Sql);
        SqlTokenAssert.Contains("INNER JOIN vwПапкиФаксов", database.Sql);
        SqlTokenAssert.DoesNotContain("sysadmin", database.Sql, StringComparison.OrdinalIgnoreCase);
        SqlTokenAssert.DoesNotContain("UPDATE", database.Sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactDirectionFolderUsesOriginalViewPathAndRefusesMissingVisibility(bool visible)
    {
        var database = new ReadOnly { Visible = visible };
        var access = new SqlNativeFaxAccess(database);
        var path = await access.ReadFolderPathAsync(7, 3, FaxDirection.Outgoing, default);
        Assert.Equal(visible ? database.Path : null, path);
        SqlTokenAssert.Contains("""
            SELECT TOP (2) Путь
            FROM vwПапкиФаксов
            """, database.Sql);
        SqlTokenAssert.Contains("Direction=@Direction", database.Sql);
    }

    [Theory]
    [InlineData(true, true, 1, true)]
    [InlineData(true, true, 2, false)]
    [InlineData(true, true, 4, false)]
    [InlineData(true, true, 7, true)]
    [InlineData(true, false, 7, false)]
    [InlineData(false, true, 7, false)]
    public async Task ConfiguredFaxMailUsesOnlyActualUnsavedEmailBitAndCannotBorrowDownloadOrPrint(bool visible, bool configured, int mask, bool allowed)
    {
        var database = new ReadOnly { Visible = visible, Mask = mask };
        var rights = await new SqlNativeFaxAccess(database, configured).ReadAsync(7, 101, FaxDirection.Outgoing, default);
        Assert.Equal(allowed, rights.MailResend); Assert.False(rights.Send);
        Assert.Equal(visible && configured ? 1 : 0, database.UnsavedReads);
    }

    private sealed class ReadOnly : IDatabaseExecutor
    {
        internal bool Visible;
        internal string Sql = "";
        internal string Path = System.IO.Path.GetTempPath();
        internal int Mask, UnsavedReads;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken token,
            CommandType commandType = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Sql = sql;
            if (operationName == "Release.Rights")
            {
                UnsavedReads++;
                Assert.Equal("""
                    SELECT dbo.fn_ПраваНаОтправкуДокументаИзАрхива (@КодДокумента) AS Value;
                    """, sql);
                Assert.Null(((Dapper.DynamicParameters)parameters!).Get<int?>("@КодДокумента"));
                var scalar = Activator.CreateInstance<T>(); typeof(T).GetProperty("Value")!.SetValue(scalar, Mask);
                return Task.FromResult<IReadOnlyList<T>>([scalar]);
            }
            if (!Visible) return Task.FromResult<IReadOnlyList<T>>([]);
            object value = operationName == "Fax.Access" ? 101 : Path;
            return Task.FromResult<IReadOnlyList<T>>([(T)value]);
        }
    }
}
