using System.Text.Json;
using System.Text.RegularExpressions;

namespace DocView.Browser.LegacyHost;

/// <summary>Ограниченное устойчивое подтверждение исключения, независимое от повреждённого канала родителя. Ошибку не подавляет.</summary>
internal static class LegacyHostFatal59
{
    private static readonly string Invocation = Guid.NewGuid().ToString("N");
    // The private host is shipped one level below DocView; share the parent's date/retention root.
    private static readonly string Root = Path.Combine(Environment.GetEnvironmentVariable("DOCVIEW_LOG_DIRECTORY")
        ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "logs")),
        DateTime.UtcNow.ToString("yyyy-MM-dd"), "legacy-host-" + Invocation);
    private static readonly Regex UrlQuery = new(@"(https?://[^\s?]+)\?[^\s]+", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
    private static readonly Regex UserInfo = new(@"(https?://)[^/\s]+@", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
    private static readonly Regex Secrets = new(@"(?i)(password|pwd|access_token|token|authorization|capability|secret)\s*[:=]\s*[^\s;,]+|Bearer\s+[^\s;,]+", RegexOptions.None, TimeSpan.FromMilliseconds(100));
    private static int sequence;
    internal static void Record(string stage, Exception error, string? observationStack = null)
    {
        try
        {
            var chain = new List<object>(); var pending = new Queue<Exception>(); var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
            pending.Enqueue(error);
            while (pending.Count > 0 && chain.Count < 8)
            {
                var next = pending.Dequeue(); if (!seen.Add(next)) continue;
                chain.Add(new { Type = next.GetType().FullName, HResult = next.HResult.ToString("X8"), Message = Safe(next.Message, 2048), Stack = Safe(next.StackTrace ?? "", 4096) });
                if (next.InnerException is { } inner) pending.Enqueue(inner);
                if (next is AggregateException aggregate) foreach (var nested in aggregate.InnerExceptions.Take(8)) pending.Enqueue(nested);
            }
            string json = JsonSerializer.Serialize(new { Stage = stage, Invocation, FatalDirectory = Root, ProcessId = Environment.ProcessId,
                Timestamp = DateTimeOffset.UtcNow, ThreadId = Environment.CurrentManagedThreadId,
                ObservationStack = observationStack is null ? null : Safe(observationStack, 8192), Chain = chain });
            Directory.CreateDirectory(Root);
            using (var file = new FileStream(Path.Combine(Root, Interlocked.Increment(ref sequence) + ".json"), FileMode.CreateNew,
                FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough))
            { byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json); file.Write(bytes); file.Flush(true); }
            // Устойчивая запись завершена до обращения к stderr; неработающий канал не сотрёт свидетельства неустранимой ошибки.
            try { Console.Error.WriteLine(json); Console.Error.Flush(); } catch (IOException) { }
        }
        catch (Exception loggingError) when (loggingError is IOException or UnauthorizedAccessException or System.Security.SecurityException or RegexMatchTimeoutException)
        { /* Сбор свидетельств не может подменить исходное исключение завершения. */ }
    }
    private static string Safe(string text, int limit)
    {
        text = UrlQuery.Replace(UserInfo.Replace(text, "$1[redacted]@"), "$1?[redacted]");
        text = Secrets.Replace(text, "[secret]"); return text[..Math.Min(limit, text.Length)];
    }
}
