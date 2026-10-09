using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One lazy external location; SQL folder IDs and filesystem paths remain distinct.</summary>
public sealed record ExternalContextLocation(LegacyWorkspaceContext Kind, string? Path = null, int Offset = 0, string? Continuation = null);
/// <summary>Visible source row, never a fabricated archive document.</summary>
public sealed record ExternalContextEntry(string Caption, string? DirectoryName = null, AuthorizedFaxFolder? Fax = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ExternalContextEntry);
}
/// <summary>Bounded folder page; actual file/preview/mutation capabilities belong to the existing child feature.</summary>
public sealed record ExternalContextPage(ImmutableArray<ExternalContextEntry> Items, string? ResolvedPath, bool HasMore, string? Continuation = null);

/// <summary>Owned lazy navigation/back/refresh with captured row identity and no background Save or mail effects.</summary>
public sealed class ExternalContextProjection : OwnedFeatureViewModel
{
    private readonly Func<ExternalContextLocation, CancellationToken, Task<ExternalContextPage>> read;
    private readonly Func<ExternalContextLocation, ExternalContextEntry?, CancellationToken, Task> open;
    private readonly Stack<ExternalContextLocation> history = [];
    private ExternalContextEntry? selected;
    /// <summary>Creates one independent location owner; construction does not enumerate SQL or files.</summary>
    public ExternalContextProjection(ExternalContextLocation location,
        Func<ExternalContextLocation, CancellationToken, Task<ExternalContextPage>> read,
        Func<ExternalContextLocation, ExternalContextEntry?, CancellationToken, Task> open)
    {
        Validate(location.Kind); Location = location; this.read = read; this.open = open;
    }
    /// <summary>Current confirmed location, not a delayed tree selection.</summary>
    public ExternalContextLocation Location { get; private set; }
    /// <summary>Last complete authorized bounded page; failed refresh clears stale rows before reporting failure.</summary>
    public ExternalContextPage? Page { get; private set; }
    /// <summary>Independent current source row; stale instances are never admitted.</summary>
    public ExternalContextEntry? Selected
    {
        get => selected;
        set { if (IsBusy || value is not null && Page?.Items.Any(row => ReferenceEquals(row, value)) != true) return; selected = value; Changed(); }
    }
    /// <summary>Previous confirmed source location is available.</summary>
    public bool CanBack => !IsBusy && history.Count > 0;
    /// <summary>Current source page permits another lazy page.</summary>
    public bool CanNext => !IsBusy && Page?.HasMore == true;
    /// <summary>Source-specific child opening is available only for a current fax row or confirmed directory.</summary>
    public bool CanOpen => !IsBusy && Page is not null && (IsFax(Location.Kind) ? Selected?.Fax is not null : Page.ResolvedPath is not null);
    /// <summary>A selected immediate filesystem child can be navigated without opening/importing files.</summary>
    public bool CanNavigate => !IsBusy && Page?.ResolvedPath is not null && Selected?.DirectoryName is not null;
    /// <summary>Reloads only the current source, retaining no revoked selection.</summary>
    public Task RefreshAsync() => RunAsync(token => LoadAsync(Location, token));
    /// <summary>Moves to one bounded next page; a failure never changes the confirmed location.</summary>
    public Task NextAsync()
    {
        if (!CanNext) return Task.CompletedTask;
        var next = Location with { Offset = checked(Location.Offset + 100), Continuation = Page!.Continuation };
        return RunAsync(token => LoadAsync(next, token));
    }
    /// <summary>Restores a confirmed location through a fresh provider read, including revocation checks.</summary>
    public Task BackAsync()
    {
        if (!CanBack) return Task.CompletedTask;
        var previous = history.Peek();
        return RunAsync(async token => { await LoadAsync(previous, token); history.Pop(); Changed(); });
    }
    /// <summary>Captures one current child row and root, rejecting arbitrary paths and excessive navigation depth.</summary>
    public Task NavigateAsync()
    {
        if (!CanNavigate) return Task.CompletedTask;
        if (history.Count >= 128) { Status = "Превышена глубина папок."; Changed(); return Task.CompletedTask; }
        var current = Location;
        string path = ExternalFolderCatalog.WithinRoot(Page!.ResolvedPath!, Selected!.DirectoryName!);
        return RunAsync(async token => { await LoadAsync(new(current.Kind, path), token); history.Push(current); Changed(); });
    }
    /// <summary>Starts only the existing owned child feature, from an immutable current source capture.</summary>
    public Task OpenAsync()
    {
        if (!CanOpen) return Task.CompletedTask;
        var current = Location with { Path = Page!.ResolvedPath ?? Location.Path }; var entry = Selected;
        return RunAsync(token => open(current, entry, token));
    }
    private async Task LoadAsync(ExternalContextLocation next, CancellationToken token)
    {
        Page = null; selected = null; Changed();
        var page = await read(next, token);
        token.ThrowIfCancellationRequested();
        if (page.Items.IsDefault || page.Items.Length > 100 || page.Items.Any(row => string.IsNullOrWhiteSpace(row.Caption)) ||
            IsFax(next.Kind) && page.Items.Any(row => row.Fax is null || row.Fax.Direction != (next.Kind == LegacyWorkspaceContext.FaxIn ? FaxDirection.Incoming : FaxDirection.Outgoing)) ||
            !IsFax(next.Kind) && (page.ResolvedPath is null || page.Items.Any(row => row.DirectoryName is null)))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        Location = next with { Path = page.ResolvedPath ?? next.Path }; Page = page;
        Status = "Папки: " + page.Items.Length + "."; Changed();
    }
    private static bool IsFax(LegacyWorkspaceContext kind) => kind is LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut;
    private static void Validate(LegacyWorkspaceContext kind)
    { if (kind is not (LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut or LegacyWorkspaceContext.Scaner or LegacyWorkspaceContext.SystemFolder)) throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
}
