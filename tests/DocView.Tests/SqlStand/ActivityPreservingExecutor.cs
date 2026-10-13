using System.Data;
using DocView.DataAccess;

namespace DocView.Tests;

/// <summary>Prevents message-read fixture activity timestamps from escaping a real executor transaction.</summary>
/// <remarks>Work and message writes still use the production executor's independent connections/commits.
/// Only read-enabled commands lock the current synthetic principal's activity row; copies/moves retain
/// their original concurrency. No post-commit compensation, retry or external rollback transaction exists.</remarks>
internal sealed class ActivityPreservingExecutor(ITransactionalDatabaseExecutor inner) : ITransactionalDatabaseExecutor
{
    public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        => inner.QueryAsync<T>(name, sql, parameters, token, type);

    public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
    {
        if (type != CommandType.Text || name is not ("WorkBatch.Apply" or "MessageRead.Mark" or "MessageRead.Replay"))
            return inner.WriteAsync<T>(name, sql, parameters, token, type);
        string condition = name == "WorkBatch.Apply" ? "@EndWork=1 AND @ReadMessages=1" : "1=1";
        string prefix = $$"""
            DECLARE @DvFixtureActor int,
            @DvFixtureActivity datetime,
            @DvFixtureProtect bit = 0;
            IF {{condition}}
            BEGIN
                SELECT @DvFixtureActor = КодСотрудника
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()
                AND Login = 'docview.test.operator'
                AND Примечания = N'DOCVIEW-TEST-v1';
                IF @DvFixtureActor IS NULL
                BEGIN
                    RAISERROR ('Activity fixture principal refused', 16, 1);
                    RETURN;
                END;
                SELECT @DvFixtureActivity = Когда
                FROM dbo.ПоследняяАктивностьСотрудника WITH (UPDLOCK, HOLDLOCK)
                WHERE КодСотрудника = @DvFixtureActor;
                SET @DvFixtureProtect = 1;
            END;

            """;
        const string suffix = """
            
            IF @DvFixtureProtect = 1
            BEGIN
                IF @DvFixtureActivity IS NULL
                AND EXISTS (
                    SELECT 1
                    FROM dbo.ПоследняяАктивностьСотрудника
                    WHERE КодСотрудника = @DvFixtureActor)
                BEGIN
                    RAISERROR ('Activity fixture refuses unexpected insert', 16, 1);
                    RETURN;
                END;
                IF @DvFixtureActivity IS NOT NULL
                BEGIN
                    UPDATE dbo.ПоследняяАктивностьСотрудника SET Когда = @DvFixtureActivity
                    WHERE КодСотрудника = @DvFixtureActor;
                    IF @@ROWCOUNT <> 1
                    BEGIN
                        RAISERROR ('Activity fixture ownership lost', 16, 1);
                        RETURN;
                    END;
                END;
            END;
            """;
        return inner.WriteAsync<T>(name, prefix + sql + suffix, parameters, token, type);
    }
}
