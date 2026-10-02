using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Detached support diagnostic: safe structured context plus complete stack frames, with no exception/Data/document object ownership.</summary>
/// <remarks>The common provider captures a report only after production rate/duplicate admission. Exception messages
/// are omitted because provider errors may contain SQL/credentials. Complete method stacks of every inner exception
/// are preserved; reports above 256 KiB are rejected explicitly rather than silently mailing a truncated stack.</remarks>
public sealed record ErrorEmailReport(Guid ReportId,DateTimeOffset TimestampUtc,string Category,LogLevel Level,int EventId,
    string Template,IReadOnlyDictionary<string,string> Context,string FullStack)
{
    /// <summary>Called after queue admission; borrows the exception only while extracting complete bounded safe method stacks.</summary>
    internal static ErrorEmailReport Capture(string category,LogLevel level,EventId eventId,SafeLogState state,Exception? error)
    {
        var stack=new StringBuilder();var pending=new Queue<Exception>();if(error is not null)pending.Enqueue(error);
        if(error is null)stack.AppendLine("No exception object supplied; logging call stack:").Append(new StackTrace(3,false));
        int exceptions=0;while(pending.Count>0)
        {
            var current=pending.Dequeue();stack.AppendLine(current.GetType().FullName).AppendLine($"HResult: 0x{current.HResult:X8}")
                .AppendLine(new StackTrace(current,false).ToString());
            if(stack.Length>128*1024||++exceptions>256)throw new InvalidDataException("Support report exceeds its bound.");
            if(current is AggregateException aggregate)
            {
                if(aggregate.InnerExceptions.Count+pending.Count+exceptions>256)throw new InvalidDataException("Support report exceeds its bound.");
                foreach(var inner in aggregate.InnerExceptions)pending.Enqueue(inner);
            }
            else if(current.InnerException is {} inner)pending.Enqueue(inner);
        }
        string complete=stack.ToString();if(Encoding.UTF8.GetByteCount(complete)>256*1024)throw new InvalidDataException("Support report exceeds its bound.");
        var context=state.Where(x=>x.Key!="{OriginalFormat}").ToDictionary(x=>x.Key,x=>x.Value?.ToString()??"",StringComparer.Ordinal);
        return new(Guid.NewGuid(),DateTimeOffset.UtcNow,category,level,eventId.Id,state.ToString(),context,complete);
    }
    /// <summary>HTML-encodes every value; contains no scripts, remote images, attachments or document/log-file contents.</summary>
    public string ToHtml()
    {
        static string E(string value)=>WebUtility.HtmlEncode(value);
        var html=new StringBuilder("<!doctype html><html><body><h2>DocView error report</h2><table border=\"1\" cellpadding=\"5\">");
        void Row(string name,string value)=>html.Append("<tr><th>").Append(E(name)).Append("</th><td>").Append(E(value)).Append("</td></tr>");
        Row("Report",ReportId.ToString());Row("UTC",TimestampUtc.ToString("O"));Row("Category",Category);Row("Level",Level.ToString());
        Row("Event",EventId.ToString(System.Globalization.CultureInfo.InvariantCulture));Row("Operation",Template);
        foreach(var pair in Context)Row(pair.Key,pair.Value);
        html.Append("</table><h3>Complete call stack / exception chain</h3><pre>").Append(E(FullStack)).Append("</pre></body></html>");
        return html.ToString();
    }
    /// <summary>Omits diagnostic data from automatic record string formatting.</summary>
    public override string ToString()=>$"ErrorEmailReport({ReportId}, {Level})";
}
