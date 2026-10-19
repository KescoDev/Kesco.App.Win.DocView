namespace DocView.Imaging;

/// <summary>Выбранная архивная копия противоречит разрешённым метаданным размера, формата и страниц БД; нельзя выдавать это за отсутствие файла.</summary>
/// <remarks>Only the isolated worker sees this exception. It emits a stable safe code, without file paths or codec content.</remarks>
public sealed class FileMetadataMismatchException:Exception
{
    /// <summary>Создаёт ошибку целостности содержимого без чувствительной диагностики файловой системы.</summary>
    public FileMetadataMismatchException():base("Image file does not match its metadata."){}
    /// <summary>Сведения несовпадения чтения и отрисовки из защищённого дескриптора источника без его пути.</summary>
    public DocView.Imaging.Contracts.PageFailureDiagnostic? Diagnostic { get; init; }
}
