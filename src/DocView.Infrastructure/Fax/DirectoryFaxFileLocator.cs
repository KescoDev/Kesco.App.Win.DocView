using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Обработчик запоздавшего файла разрешённой фабрики источников папок без угаданных путей SQL и сервера и повторного открытия интерфейсом.</summary>
/// <remarks>Composition resolves actual configured FaxPath/folder accessibility and current operator authority.
/// Factory transfers an exclusive source owner. Single-basename metadata lookup avoids a full folder scan;
/// twelve bounded probes account for incomplete/locked writes. Caller holds both source and read until dispose.</remarks>
public sealed class DirectoryFaxFileLocator(Func<int, int, CancellationToken, ValueTask<IIncomingFileSource>> sources) : IFaxFileLocator
{
    /// <inheritdoc />
    public async ValueTask<IIncomingFileRead?> OpenAsync(int actorId, FaxSummary fax, CancellationToken token)
    {
        if (actorId <= 0 || fax is null || !fax.Rights.Read || fax.FolderId <= 0 || fax.Id <= 0) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var source = await sources(actorId, fax.FolderId, deadline.Token).ConfigureAwait(false);
        IIncomingFileRead? read = null; bool transferred = false;
        try
        {
            for (int probe = 0; ; probe++)
            {
                var file = await source.FindAsync(fax.FileName, deadline.Token).ConfigureAwait(false);
                if (file is null)
                {
                    if (probe >= 11) return null;
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, 100 * (probe + 1))), deadline.Token).ConfigureAwait(false);
                    continue;
                }
                try { read = await source.OpenReadyAsync(file, deadline.Token).ConfigureAwait(false); break; }
                catch (DeliveryRefusalException refusal) when (refusal.Issue == DeliveryIssue.Busy && probe < 11)
                { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, 100 * (probe + 1))), deadline.Token).ConfigureAwait(false); }
            }
            transferred = true; return new SourceRead(source, read);
        }
        finally
        {
            if (!transferred)
            { try { if (read is not null) await read.DisposeAsync().ConfigureAwait(false); } finally { await source.DisposeAsync().ConfigureAwait(false); } }
        }
    }
    private sealed class SourceRead(IIncomingFileSource source, IIncomingFileRead read) : IIncomingFileRead
    {
        private bool readReleased, sourceReleased;
        public IncomingFile File => read.File;
        public Stream Content => read.Content;
        public async ValueTask DisposeAsync()
        {
            bool failed = false;
            try { if (!readReleased) { await read.DisposeAsync().ConfigureAwait(false); readReleased = true; } } catch { failed = true; }
            try { if (!sourceReleased) { await source.DisposeAsync().ConfigureAwait(false); sourceReleased = true; } } catch { failed = true; }
            if (failed) throw new IOException("Fax file ownership release is incomplete.");
        }
    }
}
