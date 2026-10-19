using System.Collections.Immutable;
using System.Text.Json.Serialization;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Closed launch commands; receiving a command never grants archive access or authorizes an effect.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ActivateLaunch), "activate")]
[JsonDerivedType(typeof(TrayLaunch), "tray")]
[JsonDerivedType(typeof(ExitLaunch), "exit")]
[JsonDerivedType(typeof(OpenDocumentLaunch), "document")]
[JsonDerivedType(typeof(OpenFileLaunch), "file")]
[JsonDerivedType(typeof(OpenCatalogLaunch), "catalog")]
[JsonDerivedType(typeof(SearchLaunch), "search")]
[JsonDerivedType(typeof(ComposeMessageLaunch), "message")]
[JsonDerivedType(typeof(CheckSimilarLaunch), "similar")]
[JsonDerivedType(typeof(ConsoleLaunch), "console")]
[JsonDerivedType(typeof(PrintDocumentsLaunch), "print")]
[JsonDerivedType(typeof(LegacySendDocsLaunch), "legacy-senddocs")]
public abstract record LegacyLaunchCommand
{
    /// <summary>Does not expose private command arguments through accidental structured logging.</summary>
    public sealed override string ToString() => GetType().Name;

    /// <summary>Validates deserialized values as well as parser output, without IO or authority checks.</summary>
    public void Validate()
    {
        switch (this)
        {
            case ActivateLaunch or TrayLaunch or ExitLaunch or ConsoleLaunch: return;
            case OpenDocumentLaunch value:
                if (value.DocumentId is <= 0 || value.ImageId is <= 0 and not -2 ||
                    value.DocumentId is null && value.ImageId is not > 0 || value.Page <= 0) break;
                return;
            case OpenFileLaunch value:
                if (value.Path is { Length: > 0 and <= 2048 } && !value.Path.Contains('\0')) return;
                break;
            case OpenCatalogLaunch value:
                if (value.Path is null) break;
                try { _ = CatalogPath.Parse(value.Path); return; }
                catch (ArgumentException) { throw new LegacyLaunchException("LaunchCatalogPathInvalid"); }
            case SearchLaunch value:
                if (value.CriteriaXml is { Length: > 0 and <= LegacyLaunchRequest.MaximumCharacters })
                { value.Callback?.Validate(); return; }
                break;
            case ComposeMessageLaunch value:
                if (value.DocumentId <= 0 || value.Message is null || value.Message.Length > 10000 || value.Message.Contains('\0')) break;
                ValidateIds(value.EmployeeIds, allowEmpty: true); return;
            case CheckSimilarLaunch value:
                if (value.TypeId <= 0 || value.DocumentId < 0 || value.Number is null || value.Number.Length > 1000 || value.Callback is null) break;
                if (value.PersonSearchMode > 2) break;
                if (!value.PersonIds.IsDefault) ValidateIds(value.PersonIds,allowEmpty:true);
                value.Callback.Validate(); return;
            case PrintDocumentsLaunch value: ValidateIds(value.DocumentIds); return;
            case LegacySendDocsLaunch value:
                ValidateIds(value.DocumentIds); if (value.MaximumFileBytes < 0 || value.Email is null || value.Email.Length > 1000) break;
                return;
        }
        throw new LegacyLaunchException("LaunchCommandInvalid");
    }

    private static void ValidateIds(ImmutableArray<int> ids, bool allowEmpty = false)
    {
        if (ids.IsDefault || ids.Length > 10000 || !allowEmpty && ids.IsEmpty || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            throw new LegacyLaunchException("LaunchIdentitiesInvalid");
    }
}

/// <summary>Restore/activate the owning main window.</summary>
public sealed record ActivateLaunch : LegacyLaunchCommand;
/// <summary>Source tray request; consumers report the actual available presentation behavior.</summary>
public sealed record TrayLaunch : LegacyLaunchCommand;
/// <summary>User-equivalent close request; dirty Cancel must remain available.</summary>
public sealed record ExitLaunch : LegacyLaunchCommand;
/// <summary>Image identity may determine the real document; -2 means the source default rendition, page is one-based.</summary>
public sealed record OpenDocumentLaunch(int? DocumentId, int? ImageId, int Page = 1, bool NewWindow = true, bool Replicate = false) : LegacyLaunchCommand;
/// <summary>Captured local/UNC file or directory name; existence and acquisition authority belong to a consumer.</summary>
public sealed record OpenFileLaunch(string Path) : LegacyLaunchCommand;
/// <summary>Original catalog path, independently resolved/authorized by existing navigation.</summary>
public sealed record OpenCatalogLaunch(string Path) : LegacyLaunchCommand;
/// <summary>Original detached search criteria; callback routing is separate from search/SQL.</summary>
public sealed record SearchLaunch(string CriteriaXml, LaunchCallback? Callback = null) : LegacyLaunchCommand;
/// <summary>Prefills an owned internal message composer; never sends directly from command parsing.</summary>
public sealed record ComposeMessageLaunch(int DocumentId, string Message, ImmutableArray<int> EmployeeIds, bool OpenDocument = false, bool CheckAll = false) : LegacyLaunchCommand;
/// <summary>Original Similar read criteria and response owner, with no optional network callback invented.</summary>
public sealed record CheckSimilarLaunch(int TypeId, string Number, DateOnly? Date, int DocumentId, LaunchCallback Callback,
    ImmutableArray<int> PersonIds = default, byte PersonSearchMode = 0, bool ReturnElectronicForm = false) : LegacyLaunchCommand
{
    /// <summary>Old callers and transported missing fields retain the original empty person list.</summary>
    public ImmutableArray<int> PersonIds { get; init; } = PersonIds.IsDefault ? [] : PersonIds;
}
/// <summary>Source diagnostic console switch; this does not permit raw argument logging.</summary>
public sealed record ConsoleLaunch(bool Enabled) : LegacyLaunchCommand;
/// <summary>Captured identities for the original print preparation/confirmation workflow.</summary>
public sealed record PrintDocumentsLaunch(ImmutableArray<int> DocumentIds) : LegacyLaunchCommand;
/// <summary>The original active SendDoc method only parsed values and performed no send.</summary>
public sealed record LegacySendDocsLaunch(ImmutableArray<int> DocumentIds, int MaximumFileBytes, string Email) : LegacyLaunchCommand;

/// <summary>Captured legacy response parameters; never an implicit permission to contact a supplied address.</summary>
public sealed record LaunchCallback(long? WindowHandle, string Control, string Key, string Url)
{
    /// <summary>Bounds the original response identity; consumer authorization remains mandatory.</summary>
    public void Validate()
    {
        if (WindowHandle is <= 0 || WindowHandle is null && (string.IsNullOrEmpty(Key) || string.IsNullOrEmpty(Control) || string.IsNullOrEmpty(Url)) ||
            Control is null || Key is null || Url is null || Control.Length > 256 || Key.Length > 512 || Url.Length > 2048)
            throw new LegacyLaunchException("LaunchCallbackInvalid");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(LaunchCallback);
}

/// <summary>One bounded private packet. Request identity deduplicates delivery; it is not document authority.</summary>
public sealed record LegacyLaunchRequest(Guid RequestId, DateTimeOffset IssuedAtUtc, ImmutableArray<LegacyLaunchCommand> Commands)
{
    /// <summary>Bounded command/XML metadata capacity, independent of document content sizes.</summary>
    public const int MaximumCharacters = 32768;
    /// <summary>At most one bounded batch per transport packet.</summary>
    public const int MaximumCommands = 32;
    /// <summary>Validates transported immutable input; actual issue-time/duplicate/rights gates belong to dispatch.</summary>
    public void Validate()
    {
        if (RequestId == Guid.Empty || Commands.IsDefaultOrEmpty || Commands.Length > MaximumCommands || IssuedAtUtc.Offset != TimeSpan.Zero)
            throw new LegacyLaunchException("LaunchPacketInvalid");
        foreach (var command in Commands) { if (command is null) throw new LegacyLaunchException("LaunchCommandInvalid"); command.Validate(); }
    }
    /// <inheritdoc />
    public override string ToString() => nameof(LegacyLaunchRequest);
}

/// <summary>Fixed safe launch issue, containing no path/XML/message/SQL text.</summary>
public sealed class LegacyLaunchException(string issueCode) : Exception(issueCode)
{
    /// <summary>Closed diagnostic code supplied only by trusted implementation.</summary>
    public string IssueCode { get; } = issueCode;
}

/// <summary>Transport admission and actual execution are deliberately distinct receipts.</summary>
public enum LegacyLaunchOutcome
{
    /// <summary>Admitted but not yet executed.</summary>
    Queued,
    /// <summary>The connected consumer completed this request.</summary>
    Completed,
    /// <summary>The original command has no action or the user declined it.</summary>
    NoAction,
    /// <summary>Explicit capability/authority/validation refusal.</summary>
    Refused,
    /// <summary>The same request identity was already captured; no second execution.</summary>
    Duplicate,
    /// <summary>Its finite delivery/dispatch lifetime elapsed.</summary>
    Expired,
    /// <summary>Bounded queue or current UI cannot accept it.</summary>
    Busy,
    /// <summary>Owner shutdown refuses new work and drains existing tasks.</summary>
    ShuttingDown,
    /// <summary>Transport or consumer outcome is unknown; automatic replay is prohibited.</summary>
    Unknown
}
/// <summary>Safe result; request ID is correlation only and never archive authority.</summary>
public sealed record LegacyLaunchReceipt(Guid RequestId, LegacyLaunchOutcome Outcome, string IssueCode);
