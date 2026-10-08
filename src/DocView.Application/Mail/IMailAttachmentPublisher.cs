namespace DocView.Application;

/// <summary>Publishes a requested attachment from private staging only after the authorized copy finishes.</summary>
/// <remarks>The destination comes from an explicit save dialog. No overwrite, launch, remote path, or partial
/// file publication is implied. Implementations own and remove their private staging on cancellation/refusal.</remarks>
public interface IMailAttachmentPublisher
{
    /// <summary>Copies through a bounded write-only stream, then atomically publishes to a new local file.</summary>
    ValueTask PublishAsync(string destination, Func<Stream, CancellationToken, ValueTask<long>> copy, CancellationToken token);
}
