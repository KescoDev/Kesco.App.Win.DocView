using DocView.Domain;

namespace DocView.Application;

/// <summary>The admitted source has fewer pages than a restored display position; retry one valid page in the same session.</summary>
public sealed class ArchivePageRangeCorrectionException : Exception
{
    /// <summary>Actual page count established from the immutable source, independent of database bookkeeping.</summary>
    public int ActualPages { get; }
    /// <summary>Creates a bounded display correction without granting write authority.</summary>
    public ArchivePageRangeCorrectionException(int actualPages) : base("Сохранённая страница отсутствует в фактическом изображении.")
    {
        if (actualPages is < 1 or > DocumentEditingState.MaximumPages) throw new ArgumentOutOfRangeException(nameof(actualPages));
        ActualPages = actualPages;
    }
}
