namespace DocView.Imaging.Contracts;

/// <summary>Строит одно локальное векторное оформление для записи аннотаций PDF средствами формата в рабочем процессе.</summary>
/// <remarks>Input uses PDF points and is borrowed private document content. The returned single-page PDF
/// byte array transfers to the caller, who may import it as a native XObject and release it immediately.
/// No full source page, filesystem, UI or permission is involved. Calls run sequentially inside the owned
/// memory/deadline-limited worker; cancellation is cooperative between native operations. A failure returns
/// no partial appearance. The native writer separately owns coordinate mapping, metadata and AP attachment.</remarks>
public interface IPdfAnnotationAppearance
{
    /// <summary>Максимум закодированных байтов одного локального оформления, проверяемый до копирования результата неуправляемого кода в управляемую память.</summary>
    const int MaximumBytes = 16 * 1024 * 1024;

    /// <summary>Общий предел закодированных оформлений запроса просмотра или вывода, соблюдаемый импортирующим средством записи.</summary>
    const int MaximumRequestBytes = 64 * 1024 * 1024;

    /// <summary>Возвращает локальный PDF во владении вызывающей стороны размером Bounds.Width на Bounds.Height; размещение на странице намеренно исключено.</summary>
    byte[] Create(NativeAnnotationEdit edit, CancellationToken token);
}
