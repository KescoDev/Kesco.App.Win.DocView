using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Ограниченные сведения об отказе рабочего процесса для решения о повторе миниатюры, без исходных путей и сообщений неуправляемого кода.</summary>
public sealed class ThumbnailRenderException(string code, PageFailureDiagnostic? diagnostic, string message) : Exception(message)
{
    /// <summary>Проверенный результат протокола, отделённый от пользовательского текста.</summary>
    public string Code { get; } = code;
    /// <summary>Проверенные скалярные сведения об отказе источника или страницы; не содержат исходных данных.</summary>
    public PageFailureDiagnostic? Diagnostic { get; } = diagnostic;
}

/// <summary>Явная отрисовка только основы; при её отсутствии нельзя незаметно вызывать полную отрисовку со слоями.</summary>
public interface IThumbnailImagePageRenderer
{
    /// <summary>Читает разрешённую основу с теми же проверками геометрии и целостности, без отдельных наложений.</summary>
    Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token);
}
/// <summary>Дополнительный интерфейс редактора; владелец общего сеанса передаёт сюда RenderEditingPage.Purpose.</summary>
public interface IEditingThumbnailArtifactRenderer
{
    /// <summary>Отрисовывает только физические изменения основы страницы; отдельные исходные и черновые аннотации исключены.</summary>
    Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int maxWidth, int maxHeight, CancellationToken token);
}
