namespace DocView.Application;

/// <summary>Reported after remaining legacy tuples were attempted; successful receipts have already been yielded and recorded.</summary>
/// <remarks>Failed tuples are never retried automatically. Their commit outcome may be unknown, requiring explicit reconciliation.</remarks>
public sealed class MessageReadBatchException(int failedTuples) : Exception("Some message marks were not confirmed.")
{
    /// <summary>Number of failed employee/document attempts; contains no message contents or raw provider errors.</summary>
    public int FailedTuples { get; } = failedTuples;
}
