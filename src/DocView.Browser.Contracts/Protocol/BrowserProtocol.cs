using System.Buffers.Binary;
using System.Text.Json;

namespace DocView.Browser.Contracts;

/// <summary>Private parent/host protocol; never use these messages as logs or an external HTTP API.</summary>
/// <remarks>One owned stdio writer per direction. Each frame is bounded before allocation and callers own streams.
/// Cancellation terminates a partial frame's transport; it must not be reused for a subsequent command.</remarks>
public static class BrowserProtocol
{
    // Private IPC JSON is never HTML or executable script. UTF-8 avoids inflating Cyrillic search input
    // sixfold; the same strict byte/depth limits still apply. Browser JavaScript uses a separate safe serializer.
    private static readonly JsonSerializerOptions WriteOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    /// <summary>Wire version independent of the public desktop/web callback version.</summary>
    public const int Version = 2;
    /// <summary>Maximum serialized bootstrap/command/event, excluding its four-byte little-endian prefix.</summary>
    public const int MaxBytes = 16 * 1024;
    /// <summary>Reads one frame, returning null only for clean EOF before its header.</summary>
    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken cancellationToken) where T : class
    {
        byte[] header = new byte[4];
        int first = await stream.ReadAsync(header.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
        if (first == 0) return null;
        await stream.ReadExactlyAsync(header.AsMemory(1), cancellationToken).ConfigureAwait(false);
        int count = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (count is < 1 or > MaxBytes) throw new InvalidDataException("Invalid browser frame size.");
        byte[] payload = new byte[count];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 8 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid browser envelope.");
        RejectDuplicateMembers(document.RootElement);
        return document.RootElement.Deserialize<T>(new JsonSerializerOptions
        {
            MaxDepth = 8,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        })
            ?? throw new InvalidDataException("Invalid browser frame.");
    }
    /// <summary>Private envelopes remain unambiguous even for nested bootstrap/proposal objects; JSON depth/bytes are already bounded.</summary>
    private static void RejectDuplicateMembers(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            { if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate browser member."); RejectDuplicateMembers(property.Value); }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateMembers(item);
    }
    /// <summary>Serializes one bounded frame. A canceled write invalidates the caller-owned transport.</summary>
    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken cancellationToken)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value, WriteOptions);
        if (payload.Length is < 1 or > MaxBytes) throw new InvalidDataException("Browser frame exceeds its bound.");
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Only permitted parent commands; no arbitrary script, filesystem, database or executable command exists.</summary>
public enum BrowserCommandKind
{
    /// <summary>Attaches one browser to a validated desktop-owned native parent.</summary>
    Open,
    /// <summary>Loads an allowed main-frame address with optional captured selection bootstrap.</summary>
    Navigate,
    /// <summary>Applies the owner's current physical-pixel viewport extent.</summary>
    Resize,
    /// <summary>Transfers keyboard focus into the native form control.</summary>
    Focus,
    /// <summary>Delivers a safe Application selection acknowledgement without a recursive host acknowledgement.</summary>
    SelectionReply,
    /// <summary>Closes this owned view and drains its native resources.</summary>
    Close,
    /// <summary>Projects the desktop's shared wait state into its owned native child, without changing navigation.</summary>
    DesktopCursor
}
/// <summary>Finite native browser state; messages intentionally omit URLs, captions and page contents.</summary>
public enum BrowserState
{
    /// <summary>Native initialization or a non-navigation command completed.</summary>
    Ready,
    /// <summary>Allowed main frame loaded; this does not prove form-save behavior.</summary>
    Loaded,
    /// <summary>A browser operation was denied by configured origin/action policy.</summary>
    Blocked,
    /// <summary>The owned browser or navigation failed with a safe code.</summary>
    Failed,
    /// <summary>This browser view closed.</summary>
    Closed,
    /// <summary>Safe startup progress; never acknowledges an Open command or grants navigation/selection authority.</summary>
    Starting
}

/// <summary>Capability bootstrap delivered only to the exact authorized main-frame origin.</summary>
public sealed record BrowserBootstrap(Guid SessionId, string CallbackUri, string Capability, string Origin, BrowserLookupIntent? Intent = null,
    bool CookieResponseOnly = false)
{
    /// <summary>Prevents accidental diagnostic disclosure by generated record formatting.</summary>
    public override string ToString() => $"BrowserBootstrap({SessionId})";
    /// <summary>Validates the public listener route and capability shape without interpreting a database context.</summary>
    public void Validate()
    {
        if (CookieResponseOnly)
        {
            if (SessionId == Guid.Empty || Capability is null || Capability.Length != 64 || !Capability.All(Uri.IsHexDigit)
                || !BrowserOrigins.IsOrigin(Origin) || CallbackUri != "" || Intent is null)
                throw new InvalidDataException("Invalid cookie selector session.");
            Intent.Validate(); return;
        }
        if (SessionId == Guid.Empty || Capability is null || Capability.Length != 64 || !Capability.All(Uri.IsHexDigit) ||
           !Uri.TryCreate(CallbackUri, UriKind.Absolute, out var callback) || callback.Scheme != "http" ||
           callback.Host != "127.0.0.1" || callback.Port is < 1024 or > 65535 || callback.UserInfo.Length != 0 ||
           callback.Query.Length != 0 || callback.Fragment.Length != 0 ||
           callback.AbsolutePath != $"/docview/v1/sessions/{SessionId:D}" || !BrowserOrigins.IsOrigin(Origin))
            throw new InvalidDataException("Invalid browser bootstrap.");
        Intent?.Validate();
    }
}

/// <summary>Desktop-captured selector presentation hints; these never authorize IDs or change the Application session.</summary>
/// <remarks>Query is original user input, not SQL or executable JavaScript. Employee message-party/list purpose
/// preserves the source chooser intent. Real production pages must adopt this explicit bootstrap contract.</remarks>
public sealed record BrowserLookupIntent(string Kind, bool Multiple, string Query, bool MessageParties = false, bool SecondList = false)
{
    /// <summary>Rejects unsupported kinds, oversized input and contradictory selector hints.</summary>
    public void Validate()
    {
        if (Kind is not ("person" or "employee") || Query is null || Query.Length > 4000 ||
           Kind == "person" && (MessageParties || SecondList) || SecondList && !MessageParties)
            throw new InvalidDataException("Invalid browser lookup intent.");
    }
    /// <summary>Omits the user's search text from diagnostics.</summary>
    public override string ToString() => $"BrowserLookupIntent({Kind}, multiple={Multiple})";
}

/// <summary>Transport request captured by the WPF adapter, never supplied by a web page.</summary>
public sealed record BrowserCommand(int Version, Guid Id, BrowserCommandKind Kind, long ParentHandle = 0,
    int ParentProcessId = 0, int Width = 1, int Height = 1, string[]? Origins = null, string? Address = null,
    BrowserBootstrap? Bootstrap = null, EmbeddedSelectionReply? SelectionReply = null, bool? DesktopWaiting = null)
{
    /// <summary>Safe representation excludes navigation query and capability.</summary>
    public override string ToString() => $"BrowserCommand({Id}, {Kind})";
    /// <summary>Enforces basic native/wire bounds; the host independently checks parent HWND process ownership.</summary>
    public void Validate()
    {
        if (Version != BrowserProtocol.Version || Id == Guid.Empty || !Enum.IsDefined(Kind) ||
            Width is < 1 or > 16384 || Height is < 1 or > 16384) throw new InvalidDataException("Invalid browser command.");
        if (Kind == BrowserCommandKind.Open && (ParentHandle <= 0 || ParentProcessId <= 0 || Origins is null ||
            Origins.Length is < 1 or > 16 || Origins.Any(x => !BrowserOrigins.IsOrigin(x))))
            throw new InvalidDataException("Invalid browser owner/origins.");
        if (Kind == BrowserCommandKind.Navigate && (Address is null || Address.Length > 4096 ||
            !Uri.TryCreate(Address, UriKind.Absolute, out var uri) || !BrowserOrigins.IsHttp(uri)))
            throw new InvalidDataException("Invalid browser address.");
        Bootstrap?.Validate();
        if (Kind == BrowserCommandKind.SelectionReply) { if (SelectionReply is null) throw new InvalidDataException("Missing selection reply."); SelectionReply.Validate(); }
        if ((Kind == BrowserCommandKind.DesktopCursor) != (DesktopWaiting is not null)) throw new InvalidDataException("Invalid desktop cursor projection.");
    }
}

/// <summary>Host acknowledgement or state event. Empty command ID denotes an unsolicited, safe state event.</summary>
public sealed record BrowserNotice(int Version, Guid CommandId, BrowserState State, string? Code = null, EmbeddedSelectionProposal? Selection = null,
    Guid NavigationId = default, BrowserDiagnostic? Diagnostic = null, BrowserExternalLink59? ExternalLink = null)
{
    /// <summary>Rejects unknown versions/states and unbounded diagnostic text before presentation.</summary>
    public void Validate()
    {
        if (Version != BrowserProtocol.Version || !Enum.IsDefined(State) || Code?.Length > 64 ||
            Code is not null && !Code.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-'))
            throw new InvalidDataException("Invalid browser notice.");
        Selection?.Validate();
        Diagnostic?.Validate();
        if (ExternalLink is not null)
        {
            _ = ExternalLink.Validate();
            if (CommandId != Guid.Empty || Selection is not null || Diagnostic is not null || State != BrowserState.Ready)
                throw new InvalidDataException("Invalid external link envelope.");
        }
    }
    /// <summary>Diagnostic text deliberately omits proposal capability and selected values.</summary>
    public override string ToString() => $"BrowserNotice({CommandId}, {State}, {Code})";
}

/// <summary>Bounded native bridge proposal. Actual frame origin is assigned by CEF, never read from page JSON.</summary>
public sealed record EmbeddedSelectionProposal(Guid MessageId, Guid SessionId, string Capability, string Origin,
    string Action, string Kind, int[] Ids)
{
    /// <summary>Checks transport shapes; Application still independently validates selectable IDs and permissions.</summary>
    public void Validate()
    {
        if (MessageId == Guid.Empty || SessionId == Guid.Empty || Capability is null || Capability.Length != 64 ||
            !Capability.All(Uri.IsHexDigit) || !BrowserOrigins.IsOrigin(Origin) || Action is not ("result" or "cancel") ||
            Kind is not ("person" or "employee") || Ids is null || Ids.Length > 100 ||
            Ids.Any(x => x <= 0) || Ids.Distinct().Count() != Ids.Length || Action == "cancel" && Ids.Length != 0)
            throw new InvalidDataException("Invalid native selection proposal.");
    }
    /// <summary>Prevents capability/selection disclosure through generated record formatting.</summary>
    public override string ToString() => $"EmbeddedSelectionProposal({MessageId}, {SessionId})";
    /// <summary>Strictly parses the small JSON string accepted from CefSharp.PostMessage; rejects unknown or duplicated fields.</summary>
    public static EmbeddedSelectionProposal Parse(string json, string actualOrigin)
    {
        if (json.Length > BrowserProtocol.MaxBytes || System.Text.Encoding.UTF8.GetByteCount(json) > BrowserProtocol.MaxBytes)
            throw new InvalidDataException("Native selection exceeds its bound.");
        using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
        var root = parsed.RootElement; if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid native selection.");
        var allowed = new HashSet<string>(["type", "version", "messageId", "sessionId", "capability", "action", "kind", "ids"], StringComparer.Ordinal);
        foreach (var field in root.EnumerateObject()) if (!allowed.Remove(field.Name)) throw new InvalidDataException("Invalid native selection field.");
        if (allowed.Count != 0 || root.GetProperty("type").GetString() != "docview-selection" || root.GetProperty("version").GetInt32() != 1)
            throw new InvalidDataException("Invalid native selection version.");
        var ids = root.GetProperty("ids"); if (ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() > 100)
            throw new InvalidDataException("Invalid native selection IDs.");
        var result = new EmbeddedSelectionProposal(root.GetProperty("messageId").GetGuid(), root.GetProperty("sessionId").GetGuid(),
            root.GetProperty("capability").GetString()!, actualOrigin, root.GetProperty("action").GetString()!,
            root.GetProperty("kind").GetString()!, ids.EnumerateArray().Select(x => x.GetInt32()).ToArray());
        result.Validate(); return result;
    }
}

/// <summary>Safe native bridge acknowledgement; state/code carry no document data or database diagnostics.</summary>
public sealed record EmbeddedSelectionReply(Guid MessageId, Guid SessionId, string State, string? Code = null)
{
    /// <summary>Only public protocol state and bounded safe error codes may reach the web page.</summary>
    public void Validate()
    {
        if (MessageId == Guid.Empty || SessionId == Guid.Empty || State is not ("pending" or "completed" or "cancelled" or "expired") ||
            Code?.Length > 64 || Code is not null && !Code.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-'))
            throw new InvalidDataException("Invalid native selection reply.");
    }
}

/// <summary>Pure origin policy shared by native host and its WPF client; it grants no document/database authority.</summary>
public static class BrowserOrigins
{
    /// <summary>Optional configured navigation restriction; disabled for the user-authorized domain stand.</summary>
    public static bool EnforceNavigationOrigins => string.Equals(
        Environment.GetEnvironmentVariable("DOCVIEW_BROWSER_ENFORCE_ORIGINS"), "true", StringComparison.OrdinalIgnoreCase);
    /// <summary>Allows normal HTTP(S) navigation without requiring an allow-list by default.</summary>
    public static bool AllowsNavigation(string address, IReadOnlySet<string> origins) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && IsHttp(uri) &&
        (!EnforceNavigationOrigins || origins.Contains(Origin(uri)));
    /// <summary>HTTP(S) only, with no embedded credentials or fragment.</summary>
    public static bool IsHttp(Uri uri) => uri.IsAbsoluteUri && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;
    /// <summary>Canonical scheme/host/port identity, excluding every path or query.</summary>
    public static string Origin(Uri uri) => uri.GetLeftPart(UriPartial.Authority);
    /// <summary>Configured origin must be exact and canonical, not a wildcard or arbitrary path.</summary>
    public static bool IsOrigin(string? value) => value is not null && value.Length <= 512 &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && IsHttp(uri) && uri.AbsolutePath == "/" &&
        uri.Query.Length == 0 && uri.Fragment.Length == 0 && Origin(uri) == value;
    /// <summary>Allows only HTTP(S) addresses in the captured origin set.</summary>
    public static bool Allows(string address, IReadOnlySet<string> origins) =>
        address.Length <= 4096 && Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        IsHttp(uri) && origins.Contains(Origin(uri));
}
