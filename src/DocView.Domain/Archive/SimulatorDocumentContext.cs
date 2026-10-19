namespace DocView.Domain;

/// <summary>Explicit standalone catalog origin; overlapping integer IDs never imply native database authority.</summary>
/// <remarks>B13 simulator providers recheck catalog/actor and actual private rights on every operation.
/// Native providers must reject this origin rather than project it into Work, catalog or search SQL.</remarks>
public sealed record SimulatorDocumentContext : DocumentReadContext
{
    /// <summary>Durable private catalog namespace; a different root/catalog cannot borrow its identities.</summary>
    public Guid CatalogId { get; }
    /// <summary>Explicit synthetic actor, independently validated by the simulator owner.</summary>
    public int ActorId { get; }
    /// <summary>Captures a structurally valid origin, which alone grants no read/write permission.</summary>
    public SimulatorDocumentContext(Guid catalogId, int actorId)
    {
        if (catalogId == Guid.Empty || actorId <= 0) throw new ArgumentException("Invalid simulator origin.");
        CatalogId = catalogId; ActorId = actorId;
    }
    /// <summary>Excludes private catalog namespace from accidental diagnostics.</summary>
    public override string ToString() => nameof(SimulatorDocumentContext);
}
