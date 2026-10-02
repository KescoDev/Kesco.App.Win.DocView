using DocView.Domain;

namespace DocView.Application;

/// <summary>Validates bounded search-form directory reads under the browser's existing deadline and safe diagnostics.</summary>
public sealed partial class CatalogBrowser
{
    /// <summary>Loads a type-directory page without reading documents or changing the persisted Found set.</summary>
    public Task<LookupPage> PrintableTypesAsync(string text, PageRequest page, CancellationToken token) =>
        Run("Catalog.PrintableTypes", async ct =>
        {
            ValidatePrintedFormText(text);
            var result = await PrintedForms.ReadPrintableTypesAsync(text, page, ct).ConfigureAwait(false);
            ValidateTypeNames(result.Items, page.Size); return result;
        }, token);

    /// <summary>Reads exact form names for a captured type/filter; caller owns and awaits the returned task.</summary>
    /// <remarks>Invalid provider output cannot become an editor value. Cancellation propagates; no retries or UI context.</remarks>
    public Task<LookupPage> PrintedFormsAsync(int? typeId, string text, PageRequest page, CancellationToken token) =>
        Run("Catalog.PrintedForms", async ct =>
        {
            if (typeId is <= 0) throw new ArgumentOutOfRangeException(nameof(typeId));
            ValidatePrintedFormText(text);
            var result = await PrintedForms.ReadPrintedFormsAsync(typeId, text, page, ct).ConfigureAwait(false);
            ValidateTypeNames(result.Items, page.Size);
            if (result.Items.Select(x => x.Caption).Distinct(StringComparer.Ordinal).Count() != result.Items.Count)
                throw new InvalidDataException("Duplicate printed form names.");
            return result;
        }, token);

    private IPrintedFormLookupReader PrintedForms => lookups as IPrintedFormLookupReader
        ?? throw new NotSupportedException("Printed form directory is unavailable.");
    private static void ValidatePrintedFormText(string text)
    { ArgumentNullException.ThrowIfNull(text); if (text.Length > 4000) throw new ArgumentException("Filter is too long.", nameof(text)); }
}
