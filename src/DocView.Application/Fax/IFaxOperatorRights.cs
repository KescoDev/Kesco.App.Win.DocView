using DocView.Domain;

namespace DocView.Application;

/// <summary>Интеграционный владелец фактических прав реального оператора и несохранённого источника; имя файла и статус не создают права.</summary>
public interface IFaxOperatorRights
{
    /// <summary>Читает текущие отдельные возможности точных исполнителя, факса и направления; при недоступности сведений отказывает.</summary>
    ValueTask<FaxRights> ReadAsync(int actorId, int faxId, FaxDirection direction, CancellationToken token);
}
