using DocView.Domain;

namespace DocView.Application;

/// <summary>Разрешённые контрагенты для прежнего контекстного подменю SelectPersonFolder в DocGrid.</summary>
/// <remarks>The source document context is rechecked on every bounded page. This is not a global person
/// directory, does not alter document/person links, and returns no document contents.</remarks>
public interface IDocumentPeopleReader
{
    /// <summary>Читает уникальных контрагентов документа в порядке названия и идентификатора, используя зафиксированный контекст чтения.</summary>
    Task<LookupPage> ReadDocumentPeopleAsync(DocumentReadContext context,int documentId,PageRequest page,CancellationToken token);
}
