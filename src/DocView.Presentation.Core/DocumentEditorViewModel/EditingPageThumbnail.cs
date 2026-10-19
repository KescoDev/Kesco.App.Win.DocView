using System.ComponentModel;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>One realized editor thumbnail bound to stable draft identity, never a source file or save receipt.</summary>
/// <remarks>The owning editor creates at most128 rows for a viewport. Pixels are borrowed immutable data;
/// the View owns its WPF/Avalonia display copy. Offscreen/invalidation releases the reference. The current
/// predicate rejects physical page changes and authority loss before their notification reaches this presentation context.</remarks>
public sealed class EditingPageThumbnail : INotifyPropertyChanged
{
    private Func<bool> current;
    private PageFrame? frame;
    private string error = "";
    /// <summary>Stable draft page identity used for selection even after page reordering.</summary>
    public Guid Page { get; }
    /// <summary>One-based position in the captured editor graph, including excluded rows.</summary>
    public int PageNumber { get; private set; }
    /// <summary>Excluded pages keep a selectable metadata row for restore, but request no pixels.</summary>
    public bool IsIncluded { get; private set; }
    /// <summary>Borrowed immutable frame only while this viewport, revision and authority remain current.</summary>
    public PageFrame? Frame => current() ? frame : null;
    /// <summary>Safe per-page failure; never decoder messages, source paths or annotation contents.</summary>
    public string Error => current() ? error : "";
    /// <summary>Accessible text distinguishes excluded, invalidated, pending, successful and failed rows.</summary>
    public string AccessibleDescription => !current() ? "Миниатюра устарела." : !IsIncluded ? "Страница исключена." :
        Frame is not null ? $"Миниатюра страницы {PageNumber} загружена" : error.Length > 0 ? error : $"Миниатюра страницы {PageNumber} загружается";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    internal EditingPageThumbnail(Guid page, int pageNumber, bool included, Func<bool> current)
    { Page = page; PageNumber = pageNumber; IsIncluded = included; this.current = current; }
    internal void Rebind(int number, bool included, Func<bool> isCurrent)
    { PageNumber = number; IsIncluded = included; current = isCurrent; PropertyChanged?.Invoke(this, new(null)); }

    /// <summary>Called only on the editor's presentation context; null releases displayed pixels independently of cache eviction.</summary>
    internal void Apply(PageFrame? value, string failure = "")
    { if (ReferenceEquals(frame, value) && error == failure) return; frame = value; error = failure; PropertyChanged?.Invoke(this, new(null)); }
}
