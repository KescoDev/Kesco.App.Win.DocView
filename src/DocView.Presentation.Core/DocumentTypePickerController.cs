using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable MVVM state of SelectTypeDialog: named directory at left, direct children and catalog synonyms at right.</summary>
/// <remarks>The View owns and awaits actions. Two latest slots bound directory/related reads to one each;
/// each replacement cancels obsolete work and invalidates late results. No UI APIs, editor mutations or SQL.
/// A single captured-parent read publishes both related pages. Disposal drains both owned slots.</remarks>
public sealed class DocumentTypePickerController(CatalogBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation directory = new(), relations = new();
    private bool directoryBusy, relatedBusy, relatedReady;
    private int? parent;
    private string search = "";
    private long selectionRevision;
    private Task relatedTask = Task.CompletedTask;
    /// <summary>Bounded main named-type page; anonymous synonym groups are absent.</summary>
    public IReadOnlyList<LookupEntry> Items { get; private set; } = [];
    /// <summary>Current parent's immediate children; no recursive materialization.</summary>
    public LookupPage Children { get; private set; } = new([], false);
    /// <summary>Other named children of the parent's unnamed synonym group.</summary>
    public LookupPage Similar { get; private set; } = new([], false);
    /// <summary>Explicit row currently returned on OK; may be selected from a related section.</summary>
    public LookupEntry? Selection { get; private set; }
    /// <summary>Main-list parent whose related sections remain displayed after a related single-click.</summary>
    public int? ParentId => parent;
    /// <summary>Main-directory page offset, retained for visible paging affordances.</summary>
    public int Offset { get; private set; }
    /// <summary>Direct-children page offset.</summary>
    public int ChildrenOffset { get; private set; }
    /// <summary>Similar-types page offset.</summary>
    public int SimilarOffset { get; private set; }
    /// <summary>Main directory has an additional page.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Defaulted to existence of any direct children, including invisible unnamed groups; subsequent checkbox changes are explicit.</summary>
    public bool IncludeDescendants { get; set; }
    /// <summary>Explicit similar-type expansion choice; independent of descendant expansion.</summary>
    public bool IncludeSimilar { get; set; }
    /// <summary>Any chooser read is active; OK remains disabled until its captured parent observations complete.</summary>
    public bool IsBusy => directoryBusy || relatedBusy;
    /// <summary>Main directory replacement is loading; related loading alone permits a newer main selection.</summary>
    public bool IsDirectoryLoading => directoryBusy;
    /// <summary>Related observations are loading; old related rows cannot be selected.</summary>
    public bool IsRelatedLoading => relatedBusy;
    /// <summary>True only for a still-current explicit row and successfully loaded related sections.</summary>
    public bool CanApply => !IsBusy && relatedReady && Selection is not null;
    /// <summary>Safe loading/error information, shown as a tooltip or a temporary footer error by the View.</summary>
    public string Status { get; private set; } = "Выберите тип документа.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Loads the first literal filtered directory page and clears obsolete row/related observations.</summary>
    public Task SearchAsync(string text) { search = text; return ReadMainAsync(0); }
    /// <summary>Changes a bounded main page without automatically selecting its first row.</summary>
    public Task PageAsync(int direction) => direction is -1 or 1 ? ReadMainAsync(direction < 0 ? Math.Max(0, Offset - 100) : HasMore ? checked(Offset + 100) : Offset) : Task.CompletedTask;
    private Task ReadMainAsync(int offset)
    {
        InvalidateSelection();
        return directory.RunAsync(ct => browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, search, new(offset), ct),
            page => { Items = page.Items; Offset = offset; HasMore = page.HasMore; Status = "Выберите тип документа."; Changed(); }, Failed,
            busy => { directoryBusy = busy; Changed(); });
    }
    /// <summary>Chooses only a currently loaded row; a main row lazily loads its two related sections.</summary>
    /// <remarks>Related single-click returns that row with the current checkbox choices, preserving source interaction.</remarks>
    public Task SelectAsync(LookupEntry item, DocumentTypeLookupSection section)
    {
        var page = section switch { DocumentTypeLookupSection.All => Items, DocumentTypeLookupSection.Children => Children.Items, DocumentTypeLookupSection.Similar => Similar.Items, _ => throw new ArgumentOutOfRangeException(nameof(section)) };
        if (directoryBusy || !page.Contains(item)) throw new ArgumentException("Type is not in the current directory section.");
        if (section != DocumentTypeLookupSection.All)
        { if (relatedBusy || !relatedReady) throw new InvalidOperationException("Related type observations are not ready."); Selection = item; Changed(); return Task.CompletedTask; }
        selectionRevision++; parent = item.Id; Selection = item; ChildrenOffset = SimilarOffset = 0; Children = new([], false); Similar = new([], false); relatedReady = false; Changed();
        return ReadRelatedAsync(true);
    }
    /// <summary>Moves one related section page; the main parent stays fixed and a removed related selection returns to that explicit parent.</summary>
    public Task RelatedPageAsync(DocumentTypeLookupSection section, int direction)
    {
        if (parent is null || direction is not (-1 or 1) || section == DocumentTypeLookupSection.All) return Task.CompletedTask;
        if (section == DocumentTypeLookupSection.Children) ChildrenOffset = direction < 0 ? Math.Max(0, ChildrenOffset - 100) : Children.HasMore ? checked(ChildrenOffset + 100) : ChildrenOffset;
        else if (section == DocumentTypeLookupSection.Similar) SimilarOffset = direction < 0 ? Math.Max(0, SimilarOffset - 100) : Similar.HasMore ? checked(SimilarOffset + 100) : SimilarOffset;
        else throw new ArgumentOutOfRangeException(nameof(section));
        Selection = Items.FirstOrDefault(x => x.Id == parent); relatedReady = false; return ReadRelatedAsync(false);
    }
    private Task ReadRelatedAsync(bool resetDefault)
    {
        int captured = parent!.Value; int childOffset = ChildrenOffset, similarOffset = SimilarOffset;
        return relatedTask = relations.RunAsync(ct => browser.TypeRelatedAsync(captured, new(childOffset), new(similarOffset), ct), pages =>
        {
            Children = pages.Children; Similar = pages.Similar; relatedReady = true; if (resetDefault) IncludeDescendants = pages.HasChildren;
            Status = "Выберите тип и нажмите OK."; Changed();
        },
        error => { relatedReady = false; Children = new([], false); Similar = new([], false); Failed(error); }, busy => { relatedBusy = busy; Changed(); });
    }
    /// <summary>Related-item double-click locates it in the main directory without loading every type page.</summary>
    public async Task FocusTypeAsync(LookupEntry item, DocumentTypeLookupSection section)
    {
        var page = section switch { DocumentTypeLookupSection.Children => Children.Items, DocumentTypeLookupSection.Similar => Similar.Items, _ => throw new ArgumentException("A related section is required.") };
        if (IsBusy || !page.Contains(item)) throw new ArgumentException("Type is not in the current related page.");
        InvalidateSelection(); long revision = selectionRevision; search = ""; LookupEntry? located = null;
        await directory.RunAsync(async ct =>
        {
            var offset = await browser.LocateTypeLookupAsync(item.Id, ct); if (offset is null) throw new InvalidDataException("Selected type disappeared.");
            return (Page: await browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, "", new(offset.Value), ct), Offset: offset.Value);
        }, result =>
           {
               Items = result.Page.Items; Offset = result.Offset; HasMore = result.Page.HasMore; located = Items.FirstOrDefault(x => x.Id == item.Id);
               if (located is null) { Status = "Тип недоступен. Выберите другой тип."; Changed(); } else Changed();
           }, Failed, busy => { directoryBusy = busy; Changed(); });
        if (revision == selectionRevision && located is not null && Items.Contains(located)) await SelectAsync(located, DocumentTypeLookupSection.All);
    }
    /// <summary>Returns a detached choice only after complete current observations; the caller owns subsequent draft publication.</summary>
    public DocumentTypeLookupChoice BuildChoice() => CanApply ? new(Selection!, IncludeDescendants, IncludeSimilar) : throw new InvalidOperationException("Выбор типа ещё не готов.");
    /// <summary>Lets the View observe an in-progress explicit selection before accepting a rapid main-row double-click.</summary>
    /// <remarks>The owning View awaits this task, then rechecks the captured selection and CanApply;
    /// completion alone does not authorize an obsolete or failed choice.</remarks>
    public Task AwaitSelectionAsync() => relatedTask;
    private void InvalidateSelection() { selectionRevision++; relations.Cancel(); Selection = null; parent = null; relatedReady = false; Children = new([], false); Similar = new([], false); ChildrenOffset = SimilarOffset = 0; Changed(); }
    private void Failed(Exception error) { Status = "Справочник типов недоступен. Выбор не применён."; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Cancels and drains both directory observations before the owning chooser closes.</summary>
    public async ValueTask DisposeAsync() { InvalidateSelection(); await directory.DisposeAsync(); await relations.DisposeAsync(); }
}
