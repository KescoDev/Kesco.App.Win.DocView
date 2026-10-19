namespace DocView.Application;

/// <summary>Сообщается после попыток остальных прежних сочетаний; успешные квитанции уже выданы и записаны.</summary>
/// <remarks>Failed tuples are never retried automatically. Their commit outcome may be unknown, requiring explicit reconciliation.</remarks>
public sealed class MessageReadBatchException(int failedTuples) : Exception("Some message marks were not confirmed.")
{
    /// <summary>Число неуспешных попыток сотрудника и документа; не содержит содержимого сообщений и исходных ошибок поставщика.</summary>
    public int FailedTuples { get; } = failedTuples;
}
