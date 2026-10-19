using System.Data;
using System.Diagnostics;
using System.Globalization;
using Dapper;
using DocView.Application;
using Microsoft.Data.SqlClient;

namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor
{
    private CommandObservation? ObserveCommand(string operation, string text, CommandType type, object? parameters, bool deferred = false, string? rawConnection = null)
        => management is null ? null : new(management, databaseKey, operation, text, type, parameters, deferred,
            SqlConnectionIdentity.Capture(databaseKey, rawConnection));

    private sealed class ObservedDapperParameters(object? original, CommandObservation? observation, Action<IDbCommand> applyBudget)
        : SqlMapper.IDynamicParameters, SqlMapper.IParameterCallbacks
    {
        private readonly SqlMapper.IDynamicParameters parameters = original as SqlMapper.IDynamicParameters ?? new DynamicParameters(original);
        public void AddParameters(IDbCommand command, SqlMapper.Identity identity)
        {
            parameters.AddParameters(command, identity);
            SqlTextFormatting.PrepareCommand(command); // Включает развёрнутые параметры IN и списков Dapper; это текст, передаваемый по соединению.
            applyBudget(command); observation?.Bind((SqlCommand)command);
        }
        public void OnCompleted() { if (parameters is SqlMapper.IParameterCallbacks callbacks) callbacks.OnCompleted(); }
    }

    // Detached metadata only. A diagnostic subscriber cannot change provider lifetime or outcome.
    private sealed class CommandObservation
    {
        private readonly IManagementDiagnostics target;
        private readonly Guid id = Guid.NewGuid();
        private readonly Guid? operationId = ManagementOperationSpan.CurrentId;
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private readonly string database, operation;
        private string text;
        private readonly CommandType type;
        private readonly SqlConnectionObservation connection;
        private long startTick = Stopwatch.GetTimestamp();
        private object? parameters;
        private bool ended, active;
        internal CommandObservation(IManagementDiagnostics target, string database, string operation,
            string text, CommandType type, object? parameters, bool deferred, SqlConnectionObservation connection)
        {
            this.target = target; this.database = database; this.operation = operation;
            this.text = text; this.type = type;
            this.connection = connection;
            this.parameters = parameters is SqlCommand command ? command.Parameters.Cast<SqlParameter>().ToArray() : parameters;
            if (!deferred) { active = true; Publish(OperationOutcome.Active, null, null); }
        }
        internal void Bind(SqlCommand command)
        { text = command.CommandText; parameters = command.Parameters.Cast<SqlParameter>().ToArray(); watch.Restart(); startTick = Stopwatch.GetTimestamp(); active = true; Publish(OperationOutcome.Active, null, null); }
        internal void End(OperationOutcome outcome, long? rows = null, Exception? error = null)
        { if (ended || !active) return; ended = true; Publish(outcome, rows is >= 0 ? rows : null, error); }
        private void Publish(OperationOutcome outcome, long? rows, Exception? error)
        {
            try
            {
                var types = new Dictionary<string, string>(); var values = new Dictionary<string, string>();
                var directions = new Dictionary<string, string>();
                void Add(string name, object? value, string parameterType, string direction)
                { types[name] = parameterType; values[name] = Value(value); directions[name] = direction; }
                if (parameters is SqlParameter[] boundParameters)
                    foreach (SqlParameter parameter in boundParameters)
                        Add(parameter.ParameterName, parameter.Value, parameter.SqlDbType.ToString(), parameter.Direction.ToString());
                else if (parameters is DynamicParameters dynamicParameters)
                    foreach (string name in dynamicParameters.ParameterNames)
                    {
                        object? value = dynamicParameters.Get<object>(name);
                        Add(name, value, value?.GetType().Name ?? "Null", "Unavailable");
                    }
                else if (parameters is not null)
                    foreach (var property in parameters.GetType().GetProperties().Where(x => x.CanRead && x.GetIndexParameters().Length == 0))
                        Add(property.Name, property.GetValue(parameters), property.PropertyType.Name, "Input");
                target.PublishSql(new(id, operationId, database, operation, type.ToString(), null, false, types, outcome,
                    outcome == OperationOutcome.Active ? null : watch.Elapsed, rows,
                    error?.GetType().Name, text, values, error?.Message, directions, connection, startTick, Stopwatch.Frequency));
            }
            catch { /* Ошибка наблюдения не должна подавлять или повторять SQL. */ }
        }
        private static string Value(object? value) => value switch
        {
            null => "null", DBNull => "DBNull",
            byte[] bytes => bytes.Length <= 4096 ? Convert.ToHexString(bytes)
                : Convert.ToHexString(bytes.AsSpan(0, 4096)) + " [TRUNCATED bytes=" + bytes.Length + "]",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
            _ => value.ToString() ?? ""
        };
    }
}
