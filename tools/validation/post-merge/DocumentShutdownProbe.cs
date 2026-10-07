using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Native diagnostic of the real child View, including fully completed cleanup and owned-close observation.</summary>
internal static class DocumentShutdownProbe
{
    private static string directory = "";
    private static string phase = "startup";
    private static readonly List<object> observations = [];
    private static readonly Assembly Views = Assembly.Load("DocView.Presentation.Wpf");
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static int Main(string[] args)
    {
        directory = args[0];
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            Write("failure.json", new { Phase = phase, Type = e.Exception.GetType().Name,
                Method = e.Exception.TargetSite?.Name });
            app.Shutdown(1);
        };
        _ = app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                foreach (string mode in args.Skip(1)) await RunAsync(mode);
                Write("result.json", new { Success = true, Cases = observations });
                app.Shutdown(0);
            }
            catch (Exception error)
            {
                Write("failure.json", new { Phase = phase, Type = error.GetType().Name, Method = error.TargetSite?.Name });
                app.Shutdown(1);
            }
        });
        return app.Run();
    }

    private static async Task RunAsync(string mode)
    {
        phase = mode + ":create";
        var owner = new Window { Title = "DocView shutdown diagnostic", Width = 300, Height = 100 };
        owner.Show();
        var preview = new PreviewViewModel(new DocumentPreview(new Catalog(), new Renderer(), NullLogger<DocumentPreview>.Instance));
        var controller = new DocumentWindowViewModel(new WorkDocumentContext(new(1)), 1, preview,
            (_, _, _) => Task.FromResult<DocumentDetails?>(new(1, "Synthetic", "PDF", "1", null, "", 0, 1, default, default)));
        Type view = Views.GetType("DocView.Presentation.Wpf.DocumentWindow", true)!;
        var window = (Window)view.GetConstructors(Private).Single().Invoke(
            [controller, null, null, NullLogger.Instance, null, null, null, null, null, null, null]);
        window.Owner = owner;
        int closedCount = 0;
        bool ownerCompletionBeforeClosed = false;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => { closedCount++; closed.TrySetResult(); };
        window.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await ((Task)view.GetField("initial", Private)!.GetValue(window)!).WaitAsync(TimeSpan.FromSeconds(5));
        await preview.NextCommand.ExecuteAsync();
        if (preview.PageIndex != 1) throw new InvalidOperationException("Navigation failed");
        var hwnd = new WindowInteropHelper(window).Handle;
        TaskCompletionSource? pending = null;
        if (mode is "Synchronous" or "Failure")
        {
            // Exercise the allowed synchronous completion of every owned cleanup port deterministically.
            // The real adapters are drained, rather than replaced with mock Windows or fake Closed events.
            phase = mode + ":predrain";
            await ((IAsyncDisposable)view.GetField("surface", Private)!.GetValue(window)!).DisposeAsync();
            await controller.DisposeAsync();
        }
        if (mode == "Repeated")
        {
            pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            view.GetField("actionTask", Private)!.SetValue(window, pending.Task);
        }
        if (mode == "Failure") view.GetField("actionTask", Private)!.SetValue(window, Task.FromException(new IOException("Synthetic cleanup failure")));
        phase = mode + ":close";
        Task CloseOwned() => (Task)view.GetMethod("CloseOwnedAsync", Private)!.Invoke(window, null)!;
        Task completion;
        if (mode == "Owner") completion = CloseOwned();
        else { window.Close(); completion = CloseOwned(); }
        if (!closed.Task.IsCompleted && completion.IsCompleted) ownerCompletionBeforeClosed = true;
        if (pending is not null)
        {
            window.Close();
            var repeated = CloseOwned();
            if (closed.Task.IsCompleted || completion.IsCompleted || repeated.IsCompleted) throw new InvalidOperationException("Pending cleanup bypassed");
            pending.SetResult();
            await repeated.WaitAsync(TimeSpan.FromSeconds(5));
        }
        bool failed = false;
        try { await completion.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (AggregateException) when (mode == "Failure") { failed = true; }
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (closedCount != 1 || window.IsVisible || ownerCompletionBeforeClosed || failed != (mode == "Failure"))
            throw new InvalidOperationException("Actual close contract failed");
        owner.Close();
        observations.Add(new { Mode = mode, Hwnd = hwnd.ToInt64(), ClosedCount = closedCount, CleanupFailureObserved = failed,
            OwnerCompletionBeforeClosed = ownerCompletionBeforeClosed, ActualClosed = true });
    }
    private static void Write(string name, object value) => File.WriteAllText(Path.Combine(directory, name), JsonSerializer.Serialize(value));
    private sealed class Catalog : IDocumentImageCatalog
    {
        public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int documentId, int pageIndex, CancellationToken token)
            => Task.FromResult<DocumentImage?>(new(1, documentId, "PDF", 3, ["C:\\synthetic-unused"], 0));
    }
    private sealed class Renderer : IImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
            => Task.FromResult(new PageFrame(3, 1, 1, [0, 0, 0, 255], pageIndex));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
