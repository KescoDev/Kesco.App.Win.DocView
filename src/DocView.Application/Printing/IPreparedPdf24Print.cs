namespace DocView.Application;

/// <summary>Готовый PDF, подготовленный по исходным правилам прав Print, компоновки и аудита.</summary>
/// <remarks>The producer owns the stream and holds until release; the consumer must not reopen a source path.
/// All selected pages, crop, annotations and physical layout are already rendered into these exact PDF bytes.</remarks>
public interface IPreparedPdf24Print : IPreparedPrint
{
    /// <summary>Заимствование готового PDF только для чтения с начальной позицией ноль.</summary>
    Stream Pdf { get; }
    /// <summary>Проверенная точная длина подготовленного результата, ограниченная потребителем.</summary>
    long PdfLength { get; }
}
