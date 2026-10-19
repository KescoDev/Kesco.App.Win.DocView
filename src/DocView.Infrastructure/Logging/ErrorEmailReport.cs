using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Detached support diagnostic: safe structured context plus complete stack frames, with no exception/Data/document object ownership.</summary>
/// <remarks>The common provider captures a report only after production rate/duplicate admission. Exception messages
/// are omitted because provider errors may contain SQL/credentials. Complete method stacks of every inner exception
/// are preserved; reports above 256 KiB are rejected explicitly rather than silently mailing a truncated stack.</remarks>
public sealed record ErrorEmailReport(Guid ReportId, DateTimeOffset TimestampUtc, string Category, LogLevel Level, int EventId,
    string Template, IReadOnlyDictionary<string, string> Context, string FullStack)
{
    /// <summary>Detached safe exception blocks for the original Kesco.Log letter layout; no raw messages or source paths.</summary>
    public IReadOnlyList<ErrorEmailException> Exceptions { get; init; } = [];
    /// <summary>Called after queue admission; borrows the exception only while extracting complete bounded safe method stacks.</summary>
    internal static ErrorEmailReport Capture(string category, LogLevel level, EventId eventId, SafeLogState state, Exception? error)
    {
        var stack = new StringBuilder(); var pending = new Queue<Exception>(); if (error is not null) pending.Enqueue(error);
        if (error is null) stack.AppendLine("No exception object supplied; logging call stack:").Append(new StackTrace(3, false));
        var details = new List<ErrorEmailException>();
        int exceptions = 0; while (pending.Count > 0)
        {
            var current = pending.Dequeue(); string methods = new StackTrace(current, false).ToString();
            details.Add(new(current.GetType().FullName ?? current.GetType().Name, current.HResult, methods));
            stack.AppendLine(current.GetType().FullName).AppendLine($"HResult: 0x{current.HResult:X8}").AppendLine(methods);
            if (stack.Length > 128 * 1024 || ++exceptions > 256) throw new InvalidDataException("Support report exceeds its bound.");
            if (current is AggregateException aggregate)
            {
                if (aggregate.InnerExceptions.Count + pending.Count + exceptions > 256) throw new InvalidDataException("Support report exceeds its bound.");
                foreach (var inner in aggregate.InnerExceptions) pending.Enqueue(inner);
            }
            else if (current.InnerException is { } inner) pending.Enqueue(inner);
        }
        string complete = stack.ToString(); if (Encoding.UTF8.GetByteCount(complete) > 256 * 1024) throw new InvalidDataException("Support report exceeds its bound.");
        var context = state.Where(x => x.Key != "{OriginalFormat}").ToDictionary(x => x.Key, x => x.Value?.ToString() ?? "", StringComparer.Ordinal);
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, category, level, eventId.Id, state.ToString(), context, complete) { Exceptions = details.ToArray() };
    }
    /// <summary>HTML-encodes every value; contains no scripts, remote images, attachments or document/log-file contents.</summary>
    public string ToHtml() => LegacyErrorEmailFormatter.Format(this);
    /// <summary>Legacy Error [application]component:message subject, bounded and without raw exception/private data.</summary>
    public string Subject => LegacyErrorEmailFormatter.Subject(this);
    /// <summary>Omits diagnostic data from automatic record string formatting.</summary>
    public override string ToString() => $"ErrorEmailReport({ReportId}, {Level})";
}

/// <summary>One sanitized exception type/code/complete method stack, detached from the original exception graph.</summary>
public sealed record ErrorEmailException(string Type, int HResult, string Stack)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ErrorEmailException);
}
