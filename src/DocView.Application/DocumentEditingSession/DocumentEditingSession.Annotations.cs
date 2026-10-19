using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Операции текущего автора и отложенных аннотаций выполняются у общего владельца последовательно с изменениями страниц и истории.</summary>
public sealed partial class DocumentEditingSession
{
    /// <summary>Загружает страницу без изменения признака правок и истории; отзыв доступа после проверки сохраняет существующий черновик.</summary>
    /// <remarks>Native IO uses the accepted request's deadline/lifetime. A metadata load advances only local
    /// invalidation revision and returns Unchanged; it is neither a user edit nor a persistence receipt.</remarks>
    private async Task<bool> InspectAnnotationsAsync(ReadEditingAnnotations request, CancellationToken token)
    {
        var page = AnnotationPage(request.Page);
        if (graph.HasLoadedAnnotations(page.Id)) return false;
        if (!artifacts.TryGetValue(page.ArtifactId, out var source)) throw new InvalidDataException("Missing annotation source lease.");
        var inspected = await annotations.ReadAnnotationsAsync(source, page, token).ConfigureAwait(false);
        await ConfirmAnnotationAccessAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested(); graph.LoadAnnotations(page.Id, inspected);
        return false;
    }

    /// <summary>Определяет реального исполнителя после подтверждения диалога, затем применяет одно полное действие создания или изменения стиля.</summary>
    /// <remarks>No await separates final current-author/baseline validation from the Domain mutation. Source
    /// nonempty short-name attribution is retained; labels never participate in a permission predicate.</remarks>
    private async Task<bool> EditAnnotationAsync(EditingRequest request, CancellationToken token)
    {
        Guid pageId = request switch { AddEditingAnnotation add => add.Page, EditEditingAnnotation edit => edit.Page, _ => throw new ArgumentException("Invalid annotation request.") };
        var page = AnnotationPage(pageId);
        if (!graph.HasLoadedAnnotations(pageId)) throw new DocumentContentException("Сначала загрузите аннотации выбранной страницы.");
        var mark = request is AddEditingAnnotation creation ? creation.Mark : ((EditEditingAnnotation)request).Mark;
        ArgumentNullException.ThrowIfNull(mark); mark.Validate();
        EditingAnnotation? previous = request is EditEditingAnnotation ? AnnotationMark(pageId, mark.Id) : null;
        var actor = await authors.ReadCurrentAnnotationAuthorAsync(token).ConfigureAwait(false);
        if (actor is null || actor.EmployeeId <= 0 || actor.Group?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || actor.Group?.Contains('\0') == true)
            throw new DocumentContentException("Не удалось определить текущего автора аннотации.");
        await ConfirmAnnotationAccessAsync(token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
        var attributed = mark with
        {
            Group = string.IsNullOrEmpty(actor.Group)
            ? request is AddEditingAnnotation ? "[Без имени]" : previous?.Group : actor.Group
        };
        return request is AddEditingAnnotation ? graph.AddAnnotation(page.Id, attributed) : graph.EditAnnotation(page.Id, attributed);
    }

    /// <summary>Перемещает или меняет размер зафиксированной текущей отметки, сохраняя отображаемого автора и полный стиль.</summary>
    private bool MoveAnnotation(MoveEditingAnnotation request)
    {
        var previous = AnnotationMark(request.Page, request.Mark);
        return graph.EditAnnotation(request.Page, previous with { Bounds = request.Bounds });
    }
    /// <summary>Находит включённую страницу в исходных координатах; исключённые и непроверенные страницы не означают новый пустой набор.</summary>
    private EditingPage AnnotationPage(Guid id) => Capture().Graph.Pages.FirstOrDefault(page => page.Id == id && page.IsIncluded) ??
        throw new ArgumentException("Annotation page is unavailable.", nameof(id));
    /// <summary>Находит постоянную зафиксированную отметку; строка группы и исходный порядковый номер не предоставляют права записи.</summary>
    private EditingAnnotation AnnotationMark(Guid page, Guid id)
    {
        _ = AnnotationPage(page);
        return Capture().Graph.Annotations?.GetValueOrDefault(page)?.Marks.FirstOrDefault(mark => mark.Id == id) ??
            throw new ArgumentException("Annotation is unavailable.", nameof(id));
    }
    /// <summary>Закрывает промежуток после проверки или чтения исполнителя до изменения предметной модели; запись не повторяет.</summary>
    private async Task ConfirmAnnotationAccessAsync(CancellationToken token)
    {
        var check = await sourceAuthority.RecheckAsync(token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
        if (check == DocumentEditingAvailability.Available) return;
        availability = check;
        throw new DocumentContentException("Доступ или исходное изображение изменились во время обработки аннотаций. Черновик сохранён.");
    }
    /// <summary>Отклоняет слишком большие или неинициализированные наборы зафиксированных отметок до поиска и изменения.</summary>
    private static ImmutableArray<Guid> AnnotationSelection(ImmutableArray<Guid> selected) => !selected.IsDefault && selected.Length <= DocumentEditingState.MaximumAnnotationsPerPage
        ? selected : throw new ArgumentException("Invalid annotation selection.");
}
