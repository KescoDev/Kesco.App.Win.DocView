using System.Data;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Original shared membership view/independent dispatch and partial-prefix behavior, without granting the fake server new rights.</summary>
public sealed partial class SharedMembershipBoundaryTests
{
    private static readonly SharedFolderKey Folder = new(2, 10);

    [Fact]
    public async Task Original_input_order_uses_independent_view_commands_and_no_audit_fields()
    {
        var boundary = new Boundary(); boundary.Memberships.Add(2);
        var result = await new SqlSharedFolderStore(boundary, boundary).ChangeMembershipsAsync(Folder,
            [new(1, Folder.Membership, true), new(2, Folder.Membership, false)], default);
        Assert.Equal(1, result!.Added); Assert.Equal(1, result.Removed);
        Assert.Equal(new[] { 1, 2 }, boundary.Dispatches);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Lost_second_response_preserves_first_effect_and_never_retries(bool cancellation)
    {
        var boundary = new Boundary { FailAt = 2, Cancel = cancellation }; boundary.Memberships.Add(2);
        var error = await Assert.ThrowsAsync<SharedFolderException>(() =>
            new SqlSharedFolderStore(boundary, boundary).ChangeMembershipsAsync(Folder,
                [new(1, Folder.Membership, true), new(2, Folder.Membership, false)], default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(1, error.ConfirmedCount);
        Assert.Contains(1, boundary.Memberships); Assert.Contains(2, boundary.Memberships);
        Assert.Equal(new[] { 1, 2 }, boundary.Dispatches);
    }

    [Fact]
    public async Task Original_view_refusal_cannot_be_bypassed_or_reported_as_complete()
    {
        var boundary = new Boundary { Refuse = true };
        var error = await Assert.ThrowsAsync<SharedFolderException>(() =>
            new SqlSharedFolderStore(boundary, boundary).ChangeMembershipsAsync(Folder, [new(1, Folder.Membership, true)], default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(0, error.ConfirmedCount);
        Assert.Empty(boundary.Memberships); Assert.Single(boundary.Dispatches);
    }

    [Fact]
    public async Task Revocation_before_dispatch_has_no_writes()
    {
        var boundary = new Boundary { Denied = true };
        Assert.Null(await new SqlSharedFolderStore(boundary, boundary).ChangeMembershipsAsync(Folder,
            [new(1, Folder.Membership, true)], default));
        Assert.Empty(boundary.Dispatches);
    }

    private sealed class Boundary : ITransactionalDatabaseExecutor, INonTransactionalDatabaseExecutor
    {
        internal HashSet<int> Memberships { get; } = [];
        internal List<int> Dispatches { get; } = [];
        internal int FailAt { get; init; }
        internal bool Cancel { get; init; }
        internal bool Refuse { get; init; }
        internal bool Denied { get; init; }
        internal Action<CancellationToken>? AfterDispatchRead { get; init; }
        internal Action? AfterWrite { get; init; }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters,
            CancellationToken token, CommandType type = CommandType.Text)
        {
            Assert.Equal("Shared.MembershipObservation", name);
            token.ThrowIfCancellationRequested();
            if (Dispatches.Count > 0) AfterDispatchRead?.Invoke(token);
            SqlTokenAssert.DoesNotContain("HOLDLOCK", sql); SqlTokenAssert.DoesNotContain("UPDLOCK", sql);
            var values = Assert.IsType<Dictionary<string, object?>>(parameters);
            int id = Assert.IsType<int>(values["DocumentId"]);
            return Task.FromResult<IReadOnlyList<T>>(Denied ? [] :
                [JsonSerializer.Deserialize<T>(Memberships.Contains(id) ? "{\"Present\":true,\"CanRemove\":true}" : "{\"Present\":false,\"CanRemove\":true}")!]);
        }
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters,
            CancellationToken token, CommandType type = CommandType.Text) => throw new InvalidOperationException("No shared outer transaction.");
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters,
            CancellationToken token, CommandType type = CommandType.Text)
        {
            Assert.Equal("Shared.Membership", name);
            SqlTokenAssert.DoesNotContain("INSERT dbo.ДокументыВРаботе", sql);
            SqlTokenAssert.DoesNotContain("DELETE dbo.ДокументыВРаботе", sql);
            SqlTokenAssert.DoesNotContain("BEGIN TRAN", sql);
            SqlTokenAssert.DoesNotContain("Изменил", sql); SqlTokenAssert.DoesNotContain("ВремяСообщения", sql);
            int id;
            if (parameters is Dictionary<string, object?> values)
            {
                SqlTokenAssert.Contains("INSERT INTO vwДокументыВРаботе", sql);
                Assert.Equal(new[] { "КодСотрудника", "КодДокумента", "КодПапкиДокументов" }, values.Keys);
                id = Assert.IsType<int>(values["КодДокумента"]);
            }
            else
            {
                SqlTokenAssert.Contains("""
                    DELETE
                    FROM vwДокументыВРаботе
                    """, sql);
                id = (int)parameters!.GetType().GetProperty("DocID")!.GetValue(parameters)!;
            }
            Dispatches.Add(id);
            if (FailAt == Dispatches.Count)
            {
                if (Cancel) throw new OperationCanceledException();
                throw new IOException("Synthetic lost response.");
            }
            if (!Refuse)
            {
                if (parameters is Dictionary<string, object?>) Memberships.Add(id); else Memberships.Remove(id);
            }
            AfterWrite?.Invoke();
            return Task.FromResult<IReadOnlyList<T>>([(T)(object)1]);
        }
    }
}
