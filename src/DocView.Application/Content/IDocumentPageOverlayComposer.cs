using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Неизменные лёгкие наложения изображения; композиция не обращается к БД.</summary>
public interface IDocumentImageDisplayOverlays
{
    long EncodedBytes { get; }
    Task<PageFrame> ComposeAsync(int pageIndex, int viewQuarterTurns, int storedQuarterTurns, PageFrame frame, CancellationToken token);
}
/// <summary>Однократно читает всё закодированное оформление и геометрию при явной подготовке изображения.</summary>
public interface IDocumentImageDisplayOverlayLoader
{
    Task<IDocumentImageDisplayOverlays> LoadDisplayOverlaysAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token);
}

/// <summary>Разрешённые изменяемые наложения, применяемые после повторного использования или декодирования неизменной основы файла.</summary>
/// <remarks>Content catalog owns the awaited request/deadline. Inputs remain immutable, result belongs to caller.
/// Do not cache the returned frame using only TIFF/PDF source metadata; DB layers have independent revisions.</remarks>
public interface IDocumentPageOverlayComposer
{
    /// <summary>Повторно проверяет точное изображение, страницу и зафиксированный поворот основы до и после композиции; при ошибке неполная страница не возвращается незаметно.</summary>
    Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame baseFrame, CancellationToken token);
}

/// <summary>Использует общую проверку источника перед отрисовкой в пределах операции каталога и отвечает за завершающую проверку.</summary>
/// <remarks>Final exact-origin metadata/rotation validation must occur after all overlay work, before returning pixels.</remarks>
public interface IValidatedSourcePageOverlayComposer : IDocumentPageOverlayComposer
{
    /// <summary>Использует уже проверенные перед отрисовкой сведения источника; не сохраняет их для другого запроса.</summary>
    Task<PageFrame> ComposeValidatedSourceAsync(DocumentReadContext context, DocumentImagePage source, int pageIndex,
        int viewQuarterTurns, PageFrame baseFrame, CancellationToken token);
}
