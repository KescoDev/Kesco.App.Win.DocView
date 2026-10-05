namespace DocView.Domain;

/// <summary>Captured native fax acquisition identity, separate from archived-document membership.</summary>
/// <remarks>Used only for acquisition facts and source authorization. Providers must recheck the actual
/// current employee and fax row/direction; this context grants no document read, image identity, file
/// ownership or save permission. Simulator acquisitions use their own catalog-bound context.</remarks>
public sealed record FaxAcquisitionContext(int ActorId, int FaxId, bool Incoming) : DocumentReadContext;
