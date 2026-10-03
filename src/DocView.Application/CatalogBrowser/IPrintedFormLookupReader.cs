using DocView.Domain;

namespace DocView.Application;

/// <summary>Read-only SelectPrintingFormDialog directory used to build search conditions, never to initiate printing.</summary>
/// <remarks>Providers preserve the original authorized form view and type relationship. Calls are bounded,
/// cancellable, and do not initialize catalog settings. Names are exact criterion values, not presentation aliases.</remarks>
public interface IPrintedFormLookupReader
{
    /// <summary>Pages document types that have a printable form; the text filter is literal.</summary>
    Task<LookupPage> ReadPrintableTypesAsync(string text, PageRequest page, CancellationToken token);
    /// <summary>Pages distinct exact form names, optionally for one type; no type means the complete authorized directory.</summary>
    Task<LookupPage> ReadPrintedFormsAsync(int? typeId, string text, PageRequest page, CancellationToken token);
}
