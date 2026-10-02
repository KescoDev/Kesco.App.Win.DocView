using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>UI-neutral SelectPrintingFormDialog state: a filtered type directory and exact-name form choices.</summary>
/// <remarks>WPF owns and awaits commands. Two latest-operation slots bound reads to one per directory and suppress
/// superseded completions. Input/filter edits reset the type restriction; explicitly choosing a type ignores
/// the text filter for its form list, matching the source. Changing the form page clears its selection.
/// Shutdown cancels and drains both slots. Reads never alter the query XML or persisted Found set.</remarks>
public sealed class PrintedFormPickerController(CatalogBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation typeLoad = new(), formLoad = new();
    private string text = "";
    private bool inTypes = true, inForms = true;
    /// <summary>Current bounded type page; its entries are observations, not permission grants.</summary>
    public IReadOnlyList<LookupEntry> Types { get; private set; } = [];
    /// <summary>Current bounded exact-name form page.</summary>
    public IReadOnlyList<LookupEntry> Forms { get; private set; } = [];
    /// <summary>Selected current-page forms; replaced atomically by the View's explicit selection.</summary>
    public IReadOnlyList<LookupEntry> Selected { get; private set; } = [];
    /// <summary>Explicitly chosen type; null means all available form names.</summary>
    public int? TypeId { get; private set; }
    /// <summary>Current type-directory page offset.</summary>
    public int TypeOffset { get; private set; }
    /// <summary>Current form-directory page offset.</summary>
    public int FormOffset { get; private set; }
    /// <summary>Look-ahead result for type pagination.</summary>
    public bool HasMoreTypes { get; private set; }
    /// <summary>Look-ahead result for form pagination.</summary>
    public bool HasMoreForms { get; private set; }
    /// <summary>Type replacement is loading; stale rows cannot be chosen.</summary>
    public bool TypesBusy { get; private set; }
    /// <summary>Form replacement is loading; confirmation must wait.</summary>
    public bool FormsBusy { get; private set; }
    /// <summary>Safe error or directory status; never contains SQL or connection configuration.</summary>
    public string Status { get; private set; } = "Выберите печатные формы.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Applies literal input and two source filter scopes; both resulting reads belong to the returned task.</summary>
    public Task FilterAsync(string value, bool types, bool forms)
    {
        text = value; inTypes = types; inForms = forms; TypeId = null;
        return Task.WhenAll(ReadTypesAsync(0), ReadFormsAsync(0));
    }
    /// <summary>Reads forms for an explicitly selected visible type; obsolete/unavailable type observations are rejected.</summary>
    public Task SelectTypeAsync(LookupEntry type)
    {
        if (TypesBusy || !Types.Contains(type)) return Task.CompletedTask;
        TypeId = type.Id; return ReadFormsAsync(0);
    }
    /// <summary>Moves one bounded directory page. Form paging clears only the chooser selection, never a parent draft.</summary>
    public Task PageAsync(bool types, int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        int offset = types ? TypeOffset : FormOffset;
        if ((types ? TypesBusy : FormsBusy) || direction < 0 && offset == 0 || direction > 0 && !(types ? HasMoreTypes : HasMoreForms)) return Task.CompletedTask;
        int next = Math.Max(0, offset + direction * 100);
        return types ? ReadTypesAsync(next) : ReadFormsAsync(next);
    }
    /// <summary>Accepts only identities still present in the current completed page.</summary>
    public void Select(IEnumerable<LookupEntry> entries)
    {
        if (FormsBusy) return;
        var selected = entries.Distinct().ToArray();
        if (selected.Any(e => !Forms.Contains(e))) throw new ArgumentException("Selection is not in the current form page.");
        Selected = Array.AsReadOnly(selected); Changed();
    }
    /// <summary>Returns copied exact names only after a valid explicit selection; the parent editor decides how to apply them.</summary>
    public IReadOnlyList<string> Accept()
    {
        if (FormsBusy || Selected.Count == 0) throw new InvalidOperationException("Выберите печатную форму.");
        return Array.AsReadOnly(Selected.Select(x => x.Caption).ToArray());
    }
    private Task ReadTypesAsync(int offset)
    {
        string filter = inTypes ? text : ""; Types = []; HasMoreTypes = false;
        return typeLoad.RunAsync(ct => browser.PrintableTypesAsync(filter, new(offset), ct), result =>
        { Types = result.Items; TypeOffset = offset; HasMoreTypes = result.HasMore; Changed(); },
        _ => { Status = "Список типов недоступен."; Changed(); }, busy => { TypesBusy = busy; Changed(); });
    }
    private Task ReadFormsAsync(int offset)
    {
        int? type = TypeId; string filter = type is null && inForms ? text : "";
        Forms = []; Selected = []; HasMoreForms = false; Status = "Загрузка печатных форм…";
        return formLoad.RunAsync(ct => browser.PrintedFormsAsync(type, filter, new(offset), ct), result =>
        { Forms = result.Items; FormOffset = offset; HasMoreForms = result.HasMore; Status = "Выберите печатные формы."; Changed(); },
        _ => { Status = "Список печатных форм недоступен."; Changed(); }, busy => { FormsBusy = busy; Changed(); });
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Invalidate both directories before waiting: a slow type read must not leave forms publishing after close.
        var types = typeLoad.DisposeAsync().AsTask();
        var forms = formLoad.DisposeAsync().AsTask();
        await Task.WhenAll(types, forms);
    }
}
