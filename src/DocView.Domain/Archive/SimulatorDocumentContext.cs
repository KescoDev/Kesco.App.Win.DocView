namespace DocView.Domain;

/// <summary>Явный источник отдельного каталога; пересечение целочисленных идентификаторов не означает полномочия реальной БД.</summary>
/// <remarks>B13 simulator providers recheck catalog/actor and actual private rights on every operation.
/// Native providers must reject this origin rather than project it into Work, catalog or search SQL.</remarks>
public sealed record SimulatorDocumentContext : DocumentReadContext
{
    /// <summary>Устойчивое закрытое пространство каталога; другой корень или каталог не заимствует его идентификаторы.</summary>
    public Guid CatalogId { get; }
    /// <summary>Явный искусственный исполнитель, независимо проверенный владельцем имитатора.</summary>
    public int ActorId { get; }
    /// <summary>Фиксирует структурно допустимый источник, который сам по себе не даёт права чтения и записи.</summary>
    public SimulatorDocumentContext(Guid catalogId, int actorId)
    {
        if (catalogId == Guid.Empty || actorId <= 0) throw new ArgumentException("Invalid simulator origin.");
        CatalogId = catalogId; ActorId = actorId;
    }
    /// <summary>Исключает закрытое пространство каталога из случайной диагностики.</summary>
    public override string ToString() => nameof(SimulatorDocumentContext);
}
