using DocView.Domain;

namespace DocView.Application;

/// <summary>Source style identities for local display preferences; these are not authorization contexts.</summary>
public enum DocumentListStyle
{
    /// <summary>Own or substituted Work list.</summary>
    Work,
    /// <summary>Shared Work list with its own source style.</summary>
    SharedWork,
    /// <summary>Full-access Work style, connected by its later integration stage.</summary>
    FullAccessWork,
    /// <summary>Persisted Found membership.</summary>
    Found,
    /// <summary>Direct saved-query results.</summary>
    SavedQuery,
    /// <summary>Grouped archive catalog.</summary>
    Catalog,
    /// <summary>Pinned or independently opened document links.</summary>
    Document,
    /// <summary>Incoming fax list, connected in B15.</summary>
    IncomingFax,
    /// <summary>Outgoing fax list, connected in B15.</summary>
    OutgoingFax,
    /// <summary>Local disk images, connected in B16.</summary>
    DiskImages,
    /// <summary>Mail workspace, connected in B18.</summary>
    Mail
}

/// <summary>Portable persisted column identity, width, position and visibility; no WPF objects.</summary>
public sealed record DocumentColumnPreference(DocumentSortField Field, int Position, double Width, bool Visible);

/// <summary>Source-style list profile, shared by folders of the same style.</summary>
public sealed record DocumentListProfile(DocumentListStyle Style, DocumentSort Sort, IReadOnlyList<DocumentColumnPreference> Columns);

/// <summary>Source InfoGrid placement and explicit manually resized tracks; main-window default stays maximized.</summary>
public sealed record WorkspaceLayoutPreference(int MessagePlacement = 0, bool MessagesVisible = true,
    double LeftFraction = .25, double TreeHeight = 183, double ListMessageHeight = 48,
    double SideMessageWidth = 160, double BottomMessageHeight = 120, WorkspaceWindowPlacement? Window = null,
    int SubWindowMessagePlacement = 0, bool ShowPagesPanel = true)
{
    /// <summary>Source passive message read precedes image loading; no write or read mark is implied.</summary>
    public bool LoadMessagesFirst { get; init; }
    /// <summary>Default electronic variant on the next document, never an automatic context reopen.</summary>
    public bool ShowWebPanel { get; init; }
    /// <summary>Local TIFF annotation command bar, independent of rendered annotation visibility.</summary>
    public bool ShowNoteBar { get; init; }
    /// <summary>Original General.PersonMessage default, consumed by the message-recipient workflow.</summary>
    public bool PersonMessage { get; init; } = true;
    /// <summary>Original General.CatchScan barcode/launch opt-in, never automatic physical scanner activation.</summary>
    public bool CatchBarcode { get; init; }
    /// <summary>Original General.MaxSearchResults callback refinement threshold; pagination remains independently bounded.</summary>
    public int MaximumSearchResults { get; init; } = 500;
}

/// <summary>Logical main-window restore bounds; geometry never authorizes reopening a document or context.</summary>
public sealed record WorkspaceWindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);

/// <summary>Immutable local preference snapshot, separate from catalog's existing transactional DB settings.</summary>
public sealed record WorkspaceDisplayPreferences(WorkspaceLayoutPreference Layout, IReadOnlyList<DocumentListProfile> Profiles,
    DocumentLinkDisplayPreference? Links = null)
{
    /// <summary>One successful main viewport; contains no path or authorization context and never opens a document.</summary>
    public LastImageViewport? LastViewport { get; init; }
    /// <summary>Single main document-list profile. Historic profiles remain available for migration and service views.</summary>
    public DocumentListProfile? UnifiedProfile { get; init; }
    /// <summary>Preserves the original two-argument public constructor for existing callers.</summary>
    public WorkspaceDisplayPreferences(WorkspaceLayoutPreference Layout, IReadOnlyList<DocumentListProfile> Profiles)
        : this(Layout, Profiles, null) { }
    /// <summary>Preserves the original two-value positional deconstruction.</summary>
    public void Deconstruct(out WorkspaceLayoutPreference layout, out IReadOnlyList<DocumentListProfile> profiles)
    { layout = Layout; profiles = Profiles; }
    /// <summary>Clean source-shaped defaults for first launch and isolated demo scenarios.</summary>
    public static WorkspaceDisplayPreferences Default { get; } = new(new(), []);

    /// <summary>Returns source default columns without eagerly creating any visual containers.</summary>
    public static DocumentListProfile DefaultProfile(DocumentListStyle style) => new(style, DocumentSort.Default,
        Array.AsReadOnly(new[]
        {
            new DocumentColumnPreference(DocumentSortField.IsRead,0,65,true),new(DocumentSortField.Title,1,210,true),
            new(DocumentSortField.TypeName,2,110,true),new(DocumentSortField.Number,3,90,true),new(DocumentSortField.DocumentDate,4,95,true),
            new(DocumentSortField.MessageAt,5,135,true),new(DocumentSortField.AccountingMarks,6,70,true),
            new(DocumentSortField.Description,7,220,true),new(DocumentSortField.DocumentId,8,80,true)
        }));

    /// <summary>Rejects corrupt or unbounded local data before it reaches layout or provider ordering.</summary>
    public void Validate()
    {
        LastViewport?.Validate();
        Links?.Validate();
        if(Layout is null || !double.IsFinite(Layout.LeftFraction) || Layout.LeftFraction is < .1 or > .75 ||
            Layout.MessagePlacement is < 0 or > 2 || Layout.SubWindowMessagePlacement is < 0 or > 2 || Layout.MaximumSearchResults<1 || !Valid(Layout.TreeHeight,40,2000) ||
            !Valid(Layout.ListMessageHeight,24,2000) || !Valid(Layout.SideMessageWidth,80,3000) || !Valid(Layout.BottomMessageHeight,40,2000) ||
            Layout.Window is { } window && (!Valid(window.Left,-100000,100000) || !Valid(window.Top,-100000,100000) ||
                !Valid(window.Width,720,16000) || !Valid(window.Height,430,16000)) ||
            Profiles is null || Profiles.Count > Enum.GetValues<DocumentListStyle>().Length ||
            Profiles.Any(x=>x is null || !Enum.IsDefined(x.Style)) || Profiles.Select(x=>x.Style).Distinct().Count()!=Profiles.Count)
            throw new InvalidDataException("Invalid workspace display preferences.");
        foreach(var profile in UnifiedProfile is { } unified ? Profiles.Append(unified) : Profiles)
        {
            if(!Enum.IsDefined(profile.Style) || profile.Sort is null || profile.Columns is null || profile.Columns.Count!=9 ||
                profile.Columns.Any(x=>x is null || !Enum.IsDefined(x.Field) || x.Position is < 0 or > 8 || !Valid(x.Width,35,2000)) ||
                profile.Columns.Select(x=>x.Field).Distinct().Count()!=9 || profile.Columns.Select(x=>x.Position).Distinct().Count()!=9 ||
                !profile.Columns.Any(x=>x.Visible)) throw new InvalidDataException("Invalid document column profile.");
        }
    }
    private static bool Valid(double value,double min,double max)=>double.IsFinite(value)&&value>=min&&value<=max;
}

/// <summary>Local display persistence port used by one workspace; contains no DB, OS or presentation contracts.</summary>
/// <remarks>Callers own/await operations and serialize writes. Implementations apply finite I/O deadlines,
/// atomic replacement and bounded reading. Missing file returns Default; invalid data is an explicit failure.</remarks>
public interface IWorkspaceDisplayStore
{
    /// <summary>Reads the OS-user/source profile snapshot without altering catalog DB settings.</summary>
    Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token);
    /// <summary>Atomically stores a validated immutable snapshot; cancellation before replace preserves the old file.</summary>
    Task WriteAsync(WorkspaceDisplayPreferences preferences, CancellationToken token);
}
