using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Локальная публикация вложения на постоянном томе без перезаписи; загруженный документ не выполняется.</summary>
public sealed class LocalMailAttachmentPublisher : IMailAttachmentPublisher
{
    private static readonly SemaphoreSlim writes = new(2, 2);
    /// <inheritdoc />
    public async ValueTask PublishAsync(string destination, Func<Stream, CancellationToken, ValueTask<long>> copy, CancellationToken token)
    {
        if (!await writes.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try { await Task.Run(() => PublishCoreAsync(destination, copy, token).AsTask(), token).ConfigureAwait(false); }
        finally { writes.Release(); }
    }

    private static async ValueTask PublishCoreAsync(string destination, Func<Stream, CancellationToken, ValueTask<long>> copy, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(copy);
        string? staging = null;
        bool created = false;
        try
        {
            if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(destination) || !Path.IsPathFullyQualified(destination) ||
                destination.StartsWith("\\\\", StringComparison.Ordinal) || destination.Length > 240 || destination.AsSpan(2).Contains(':'))
                throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            destination = Path.GetFullPath(destination);
            string directory = Path.GetDirectoryName(destination)!;
            if (new DriveInfo(Path.GetPathRoot(destination)!).DriveType != DriveType.Fixed)
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            for (var parent = new DirectoryInfo(directory); parent is not null; parent = parent.Parent)
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            if (File.Exists(destination)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
            token.ThrowIfCancellationRequested();
            staging = Path.Combine(directory, ".docview-mail-" + Guid.NewGuid().ToString("N") + ".part");
            await using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                created = true;
                using var bounded = new BoundedDestination(output);
                long count = await copy(bounded, token).ConfigureAwait(false);
                if (count != output.Length) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                await output.FlushAsync(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            File.Move(staging, destination, false);
            staging = null;
        }
        catch (OperationCanceledException) { throw; }
        catch (DeliveryRefusalException) { throw; }
        catch { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
        finally
        {
            // Допускается только промежуточное имя CreateNew этой попытки; опубликованное или прежнее назначение не удаляется.
            if (staging is not null && created)
            {
                try { File.Delete(staging); }
                catch { throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); }
            }
        }
    }

    private sealed class BoundedDestination(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => true;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken token) => inner.FlushAsync(token);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        private void Check(int count)
        { if (count < 0 || inner.Position + count > 104857600) throw new DeliveryRefusalException(DeliveryIssue.Capacity); }
        public override void Write(byte[] buffer, int offset, int count) { Check(count); inner.Write(buffer, offset, count); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
        { Check(count); return inner.WriteAsync(buffer, offset, count, token); }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        { Check(buffer.Length); return inner.WriteAsync(buffer, token); }
    }
}
