using DocView.Domain;

namespace DocView.Application;

/// <summary>Справочник чтения SelectPrintingFormDialog для построения условий поиска, а не запуска печати.</summary>
/// <remarks>Providers preserve the original authorized form view and type relationship. Calls are bounded,
/// cancellable, and do not initialize catalog settings. Names are exact criterion values, not presentation aliases.</remarks>
public interface IPrintedFormLookupReader
{
    /// <summary>Выдаёт страницы типов документов с печатной формой; текстовый фильтр трактуется буквально.</summary>
    Task<LookupPage> ReadPrintableTypesAsync(string text, PageRequest page, CancellationToken token);
    /// <summary>Выдаёт страницы уникальных точных названий форм, при необходимости для одного типа; без типа используется весь разрешённый справочник.</summary>
    Task<LookupPage> ReadPrintedFormsAsync(int? typeId, string text, PageRequest page, CancellationToken token);
}
