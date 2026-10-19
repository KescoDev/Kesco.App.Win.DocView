namespace DocView.Imaging.Contracts;

/// <summary>Независимое повторное открытие точного окончательного содержимого операции средствами формата; не даёт идентичности документа и предметных прав.</summary>
/// <remarks>Request uses PrivateArchiveCommitRequest with Action Read. Parent verifies exact version/operation,
/// all scalar stage facts, private digest and actual zero exit. No raster/document bytes cross this reply.</remarks>
public sealed record PrivateArchiveProbeReply(Guid OperationId, StoredDocumentInspection? Inspection = null,
    string? Error = null, int Version = 1)
{
    /// <summary>Исключает закрытое подтверждение целостности из случайного форматирования.</summary>
    public override string ToString() => nameof(PrivateArchiveProbeReply);
}
