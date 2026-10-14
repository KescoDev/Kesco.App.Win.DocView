using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private IDocumentHttpLinkReader? documentHttpLinkReader60;
    private string? documentHttpTemplate60;

    internal void ConfigureDocumentHttpLinks60(IDocumentHttpLinkReader? reader)
    {
        Dispatcher.VerifyAccess();
        if (workspaceStartup is not null) throw new InvalidOperationException("Configure document links before startup.");
        documentHttpLinkReader60 = reader;
    }

    internal string? CaptureDocumentHttpLink60(int documentId, int? imageId = null)
        => DocumentHttpLink60.Build(documentHttpTemplate60, documentId, imageId);

    internal IReadOnlyList<DocumentOpenTarget60> CaptureExistingDocumentTargets60(int documentId)
    {
        Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        return System.Windows.Application.Current.Windows.OfType<MainWindow>().Where(window => !window.closing)
            .Select(window => new DocumentOpenTarget60(window.Title, () => !window.closing && window.IsLoaded,
                async () =>
                {
                    if (window.closing || !window.IsLoaded) return;
                    await window.workspace.GoToCatalogAsync(documentId);
                    if (window.closing || window.workspace.Details?.DocumentId != documentId) return;
                    if (window.WindowState == System.Windows.WindowState.Minimized) window.WindowState = System.Windows.WindowState.Normal;
                    window.Activate();
                })).ToArray();
    }

    private async Task InitializeDocumentHttpLinks60Async()
    {
        if (documentHttpLinkReader60 is not { } reader) return;
        try
        {
            string? template = await reader.ReadTemplateAsync(startupLifetime.Token);
            startupLifetime.Token.ThrowIfCancellationRequested();
            if (!closing) documentHttpTemplate60 = template;
        }
        catch (OperationCanceledException) when (startupLifetime.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogError(error, "Document HTTP link configuration unavailable; copy HTTP link disabled");
        }
    }
}
