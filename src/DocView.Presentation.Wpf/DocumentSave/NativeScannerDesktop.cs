using System.Collections.Immutable;
using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Владеет адаптером сканера и предоставляет завершённый упорядоченный набор проверке реального сохранения без удаления источника.</summary>
internal static class NativeScannerDesktop
{
    internal static Window Create(Window parent, int actor, NativeDocumentSaveDesktop save, bool captureEnabled, ILoggerFactory? logging = null,
        NativeDocumentSaveDesktop.NativeAcquisitionTarget? target = null)
    {
        if (actor <= 0) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var adapter = new IsolatedWiaScanner(new NativePrintProcess(Environment.ProcessPath!, logging?.CreateLogger<NativePrintProcess>()), captureEnabled);
        ScannerWindow? window = null;
        window = AcquisitionFeatureFactory.CreateScanner(parent, adapter, ReviewAsync, adapter.DisposeAsync);
        return window;

        async Task ReviewAsync(IScannerCaptureBatch batch, CancellationToken token)
        {
            if (!parent.Dispatcher.CheckAccess())
            { await parent.Dispatcher.InvokeAsync(() => ReviewAsync(batch, token)).Task.Unwrap(); return; }
            // Модель сканера сохраняет владение пакетом на протяжении всего await, включая ошибку закрытия.
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DocView", "NativeScanner", actor.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await Task.Run(() => { token.ThrowIfCancellationRequested(); Directory.CreateDirectory(directory); }, token);
            var source = new BorrowedBatchSource(batch);
            var incoming = AcquisitionFeatureFactory.Create(window!, source, actor,
                target is null ? AcquisitionMode.NewDocument : AcquisitionMode.AddToCurrent, target?.Identity,
                save.CreateAcquisitionConsumer(window!, actor, target), new FileDeliveryAttemptStore(directory));
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            incoming.Closed += (_, _) => closed.TrySetResult();
            var cancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = token.Register(() => cancellation.TrySetResult());
            try
            {
                incoming.Show(); await Task.WhenAny(closed.Task, cancellation.Task);
                if (token.IsCancellationRequested) incoming.Close();
                await closed.Task.WaitAsync(TimeSpan.FromMinutes(3));
                token.ThrowIfCancellationRequested();
            }
            finally { incoming.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3)); }
        }
    }

    private sealed class BorrowedBatchSource(IScannerCaptureBatch batch) : IIncomingFileSource
    {
        public async ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token)
        {
            if (continuation is not null || batch.Files.Count is < 1 or > 100) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            var page = await batch.Source.ListAsync(null, token);
            if (page.Continuation is not null || page.Items.Length != batch.Files.Count) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            var order = batch.Files.OrderBy(file => file.FirstPage).ToArray();
            if (order.Select(file => file.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != order.Length)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            var selected = ImmutableArray.CreateBuilder<IncomingFile>(order.Length);
            foreach (var file in order)
            {
                var actual = page.Items.SingleOrDefault(item => item.RelativeName == file.Name);
                if (actual is null || actual.Length != file.Bytes) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                selected.Add(actual);
            }
            return new(selected.MoveToImmutable(), null);
        }
        public ValueTask<IncomingFile?> FindAsync(string name, CancellationToken token) => batch.Source.FindAsync(name, token);
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token) => batch.Source.OpenReadyAsync(file, token);
        public IAsyncEnumerable<IncomingFileChange> ChangesAsync(CancellationToken token) => batch.Source.ChangesAsync(token);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
