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
        Assert.Contains("SID=SUSER_SID()", database.Sql);
        Assert.Contains("INNER JOIN vwПапкиФаксов", database.Sql);
        Assert.DoesNotContain("sysadmin", database.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UPDATE", database.Sql, StringComparison.OrdinalIgnoreCase);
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
        Assert.Contains("SELECT TOP(2) Путь FROM vwПапкиФаксов", database.Sql);
        Assert.Contains("Direction=@Direction", database.Sql);
    }

    private sealed class ReadOnly : IDatabaseExecutor
    {
        internal bool Visible;
        internal string Sql = "";
        internal string Path = System.IO.Path.GetTempPath();
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken token,
            CommandType commandType = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Sql = sql;
            if (!Visible) return Task.FromResult<IReadOnlyList<T>>([]);
            object value = operationName == "Fax.Access" ? 101 : Path;
            return Task.FromResult<IReadOnlyList<T>>([(T)value]);
        }
    }
}
