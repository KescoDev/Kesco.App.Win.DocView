using DocView.Domain;

namespace DocView.Application;

/// <summary>Только столбцы файлов; не трактуются как SQL и путь файловой системы.</summary>
public enum IncomingFileSortField { Date, ChangedDate, Description, Name }
public sealed record IncomingFileSort(IncomingFileSortField Field, bool Ascending)
{
    public static IncomingFileSort Default { get; } = new(IncomingFileSortField.Date, false);
    public void Validate()
    {
        if (!Enum.IsDefined(Field)) throw new ArgumentException("Invalid file sort.");
    }
    public int Compare(IncomingFile left, IncomingFile right)
    {
        int value = Field switch
        {
            IncomingFileSortField.Name => StringComparer.OrdinalIgnoreCase.Compare(left.RelativeName, right.RelativeName),
            IncomingFileSortField.Description => StringComparer.OrdinalIgnoreCase.Compare(left.Description, right.Description),
            IncomingFileSortField.ChangedDate => left.LastWriteUtc.CompareTo(right.LastWriteUtc),
            _ => left.DisplayDate.CompareTo(right.DisplayDate)
        };
        if (!Ascending) value = -value;
        return value == 0 ? StringComparer.Ordinal.Compare(left.RelativeName, right.RelativeName) : value;
    }
}
/// <summary>Сортировка применяется ко всей папке до выбора ограниченной страницы.</summary>
public interface IIncomingFileSortedSource
{
    ValueTask<IncomingFilePage> ListSortedAsync(IncomingFileSort sort, string? continuation, CancellationToken token);
}
