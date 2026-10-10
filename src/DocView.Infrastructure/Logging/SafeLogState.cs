using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Bounds/redacts Microsoft structured state before Serilog formatting, destructuring or disk collection.</summary>
/// <remarks>Callers still need constant safe templates: arbitrary personal data embedded in a literal message
/// cannot be identified here. Standard classified redaction runs in the common factory first. Closed field/type
/// contracts deny unknown data; the name blacklist is only supplemental. No ToString()/reflection serialization
/// of documents, credentials or SQL objects, and raw exception text is excluded.</remarks>
internal sealed class SafeLogState : IReadOnlyList<KeyValuePair<string, object?>>
{
    private static readonly string[] SensitiveNames = ["password","passwd","secret","token","authorization","connectionstring","sql","email","body","content","pixels","xml","caption","filename","filepath","url","uri","searchtext","querytext",
        "credential","apikey","privatekey","capability","username","login","personname","employeename","fullname","firstname","lastname","address","phone","documenttitle","messagetext"];
    private static readonly Regex OperationName = new(@"\A[A-Za-z0-9_.-]{1,160}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private readonly KeyValuePair<string, object?>[] fields;
    private SafeLogState(Dictionary<string, object?> fields) => this.fields = fields.ToArray();
    /// <summary>Snapshots caller-owned scopes/state on the producing thread before async sinks can retain them.</summary>
    internal static SafeLogState Create<T>(T state, IExternalScopeProvider scopes, Exception? error, bool readable = false)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal); int characters = 0;
        scopes.ForEachScope((scope, _) => Add(scope, false), 0); Add(state, true);
        if (!fields.ContainsKey("{OriginalFormat}")) fields["{OriginalFormat}"] = "Unstructured diagnostic event.";
        fields["ThreadId"] = Environment.CurrentManagedThreadId;
        if (Activity.Current is { } activity) { fields["TraceId"] = activity.TraceId.ToString(); fields["SpanId"] = activity.SpanId.ToString(); }
        if (error is not null)
        {
            fields["ExceptionType"] = error.GetType().FullName;
            if (readable) fields["ExceptionMessage"] = Limit(DiagnosticText.Protect(error.Message), 2048);
            var pending = new Queue<Exception>(); pending.Enqueue(error); var types = new List<string>();
            var codes = new List<string>(); var windows = new List<int>(); var reasons = new List<string>();
            while (pending.Count > 0 && types.Count < 16)
            {
                var current = pending.Dequeue(); types.Add(current.GetType().FullName ?? "Exception");
                if (readable) reasons.Add(Limit(DiagnosticText.Protect(current.Message), 512));
                codes.Add("0x" + current.HResult.ToString("X8", CultureInfo.InvariantCulture));
                // Extract only actual numeric Win32 evidence. Arbitrary Message/Data/path values never enter logs.
                int? native = current is Win32Exception win32 ? win32.NativeErrorCode :
                    ((uint)current.HResult & 0xFFFF0000u) == 0x80070000u ? current.HResult & 0xFFFF : null;
                if (native is { } code && !windows.Contains(code)) windows.Add(code);
                if (current is AggregateException aggregate) foreach (var inner in aggregate.InnerExceptions.Take(16 - pending.Count)) pending.Enqueue(inner);
                else if (current.InnerException is { } inner) pending.Enqueue(inner);
            }
            fields["ExceptionChain"] = Limit(string.Join(" -> ", types), 2048); fields["ExceptionHResult"] = error.HResult;
            if (readable) fields["ExceptionMessages"] = Limit(string.Join(" -> ", reasons), 2048);
            fields["ExceptionHResults"] = string.Join(" -> ", codes);
            if (windows.Count != 0)
            {
                fields["WindowsErrorCode"] = windows[0];
                fields["WindowsErrorCodes"] = string.Join(",", windows.Select(code => code.ToString(CultureInfo.InvariantCulture)));
                if (windows.Contains(32)) fields["FileSharingIssue"] = "SharingViolation";
                else if (windows.Contains(33)) fields["FileSharingIssue"] = "LockViolation";
            }
            fields["StackFrames"] = Limit(string.Join(" -> ", new StackTrace(error, false).GetFrames().Take(16)
                .Select(frame => frame.GetMethod()).Where(method => method is not null).Select(method => $"{method!.DeclaringType?.FullName}.{method.Name}")), 2048);
        }
        return new(fields);
        void Add(object? value, bool message)
        {
            if (value is not IEnumerable<KeyValuePair<string, object?>> pairs) return;
            foreach (var pair in pairs.Take(64))
            {
                if (pair.Key.Length > 160) continue;
                if (pair.Key == "{OriginalFormat}")
                { if (message && pair.Value is string template) fields[pair.Key] = Limit(DiagnosticText.Protect(template), 1024); continue; }
                if (fields.Count >= 32 && !fields.ContainsKey(pair.Key)) continue;
                object? safe = Value(pair.Key, pair.Value, readable);
                if (safe is string text) { int room = Math.Max(0, 8192 - characters); safe = Limit(text, Math.Min(1024, room)); characters += ((string)safe).Length; }
                fields[pair.Key] = safe;
            }
        }
    }
    private static object? Value(string key, object? value, bool readable)
    {
        // Materialize only the protected projection before applying the ordinary closed file policy.
        if (value is ConsoleDiagnosticValue projection) value = projection.Protected;
        string name = key.TrimStart('@', '$').Replace("_", "").Replace("-", "");
        string[] secrets = ["password", "passwd", "pwd", "passphrase", "secret", "token", "cookie", "authorization", "connectionstring", "credential", "apikey", "saskey", "privatekey", "capability"];
        string[] payload = ["body", "content", "pixels", "xml", "parameter", "messagetext", "querytext"];
        if (secrets.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)) || payload.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase))) return "[REDACTED]";
        if (!readable && (SensitiveNames.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)) || !SafeDiagnosticFields.Allows(name, value))) return "[REDACTED]";
        // Microsoft.Telemetry defers classified-string formatting in a pooled internal wrapper.
        // Materialize only that exact framework type, before it is returned to its producer pool.
        // Arbitrary application objects still never acquire a ToString/serialization permission.
        if (readable && value is ISpanFormattable deferred && value.GetType().FullName == "Microsoft.Extensions.Logging.JustInTimeRedactor" &&
            value.GetType().Assembly == typeof(LoggerEnrichmentOptions).Assembly)
        {
            Span<char> buffer = stackalloc char[1024];
            return deferred.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture)
                ? DiagnosticText.Protect(buffer[..written].ToString()) : "[DIAGNOSTIC_TOO_LONG]";
        }
        if (name.Equals("Query", StringComparison.OrdinalIgnoreCase) && value is string query &&
           (query.Length > 160 || !OperationName.IsMatch(query))) return "[REDACTED]";
        return value switch
        {
            null => null,
            string text => DiagnosticText.Protect(text),
            bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
            Guid or DateTime or DateTimeOffset or TimeSpan or Enum => value,
            _ => $"[{value.GetType().FullName}]"
        };
    }
    private static string Limit(string text, int maximum) => text.Length <= maximum ? text : text[..maximum];
    public int Count => fields.Length;
    public KeyValuePair<string, object?> this[int index] => fields[index];
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, object?>>)fields).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public override string ToString() => fields.First(x => x.Key == "{OriginalFormat}").Value?.ToString() ?? "Diagnostic event.";
}
