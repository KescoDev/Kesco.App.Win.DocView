using System.Text.RegularExpressions;

namespace DocView.Infrastructure;

/// <summary>Reviewed compatibility contracts for ordinary ILogger fields/scopes; unknown values are denied.</summary>
/// <remarks>This is the final boundary after standard .NET classification/redaction, not a secret detector.
/// Each admitted field has an audited diagnostic purpose and a bounded primitive type. New fields require
/// review; arbitrary text, objects, financial values, personal/contact data and provider payloads stay out.
/// Typed classified values are erased before this stage even when named like an approved field.</remarks>
internal static class SafeDiagnosticFields
{
    private static readonly HashSet<string> Numbers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Accepted","Rejected","Count","DocumentCount","MessageCount","VisibleCount","FrameCount","RequestedCount","CompletedCount",
        "Prepared","Dispatched","DroppedCount","WriteFailureCount","FailureCount","Sent","Failed","Suppressed","SuppressedCount",
        "DocumentId","ImageId","ArchiveId","EmployeeId","FolderId","ParentFolderId","DestinationId","SignatureId","TypeId","LogId","JobId","FaxId",
        "PageIndex","Width","Height","Offset","Generation","ProcessId","ThreadId","Number","Severity","State",
        "ElapsedMs","CodecMs","LifetimeSeconds","CacheBytes","CacheEntries","RetentionDays","MissingContentCount","SignatureWithoutFormCount",
        "PeakWorkingSetBytes","PeakCommittedBytes","CpuMs","Bytes","Pages","RowCount",
        "StartTick","DurationTicks","Frequency",
        "Stride","HorizontalSamples","VerticalSamples","TopDark","BottomDark","LeftDark","RightDark","MinimumAlpha","MaximumAlpha",
        "TopObserved","BottomObserved","LeftObserved","RightObserved",
        "ActiveCount","PageCount","AdapterCount","FileBytes","Magic","FirstIfd","SelectedIfd","EntryCount","CapturedEntries","OmittedEntries",
        "TagId","TagType","TagCount","ValueOrOffset","ParserOffset","RemainingBytes","RecordKind","DescriptorBytes","DataBytes","ParsedRecords",
        "CodePage","EncodedFieldBytes","NativeAbi","Expected","Actual","MarkOrdinal","MarkKind","HResult",
        "WangHeader","WangIntegerWidth","NativeErrorCode",
        "LayerCount","LayerIndex","StampX","StampY","SavedPageRotation","StampRotation","EncodedBytes","NativeWidth","NativeHeight","DpiX","DpiY",
        "WindowHandle","ProcessStartUtcTicks","MonotonicTicks" // Owned lifecycle identity and monotonic timing; no payload.
    };
    private static readonly HashSet<string> Flags = new(StringComparer.OrdinalIgnoreCase)
    {"Enabled","Matches","Reconcile","Degraded","SizeRolling","DebugConsole","ConsoleAvailable","MetricsAvailable",
     "IsWrite","DispatchAttempted","Closing","AllowClose","Cancelled","BigTiff","Truncated","Owned",
     "SourceEvidencePresent","SourceGeometryPresent","StampViewPresent","InternalMark","Complete"}; // Closed lifecycle flags, never settings or parameter contents.
    private static readonly HashSet<string> Ids = new(StringComparer.OrdinalIgnoreCase)
    {"OperationId","DatabaseOperationId","ClientConnectionId","ReportId","SessionId","ItemId","RequestId","CommandId","ParentId","LifecycleId","ConnectionIdentity","OwnerId","ScopeId","WorkerOperationId","SourceGeneration"}; // Opaque GUIDs, never credentials.
    private static readonly HashSet<string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {"Operation","Provider","Query","Outcome","IssueCode","Version","ExceptionType","ExceptionTypeName","ErrorType","Action","Command","Kind","Availability","MinimumLevel","Mode","Status","Step","CacheOutcome","DatabaseKey","FailureKind","CommandType","Stage","DiagnosticFingerprint","Phase","ConnectionStatus"};
    private static readonly Regex Code = new(@"\A[A-Za-z0-9_.+`-]{1,160}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    /// <summary>Admits only reviewed field/type pairs; numeric/enum-looking strings do not acquire trust.</summary>
    internal static bool Allows(string name, object? value)
    {
        if (name.Equals("LibraryVersion", StringComparison.OrdinalIgnoreCase)) return value is string library && library.Length <= 2048;
        if (name.Equals("NumericValues", StringComparison.OrdinalIgnoreCase)) return value is string numbers && numbers.Length <= 96 && numbers.All(c => char.IsAsciiDigit(c) || c is ',' or '-');
        if (name is "AvailableCodecs" or "MissingStages") return value is string codes && codes.Length <= 1024 && codes.All(c => char.IsAsciiLetterOrDigit(c) || c is ',' or '.' or '_');
        if (name is "TiffBackend" or "Backend" or "ByteOrder" or "Reason" or "Feature" or "Rule" or "CodePageSource" or "EncodingField" or "Previous" or "ActualCursor" or "SourceObjectKind")
            return value is string identifier && Code.IsMatch(identifier);
        // Worker capability is a closed, payload-free reason; arbitrary strings under this key are denied.
        if (name.Equals("OutputRefusal", StringComparison.OrdinalIgnoreCase))
            return value is DocView.Imaging.Contracts.NativeOutputRefusal reason && Enum.IsDefined(reason);
        if (Numbers.Contains(name)) return value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double;
        if (Flags.Contains(name)) return value is bool;
        if (Ids.Contains(name)) return value is Guid or int or long;
        if (Codes.Contains(name)) return value is Enum || value is string text && Code.IsMatch(text);
        return false;
    }
}
