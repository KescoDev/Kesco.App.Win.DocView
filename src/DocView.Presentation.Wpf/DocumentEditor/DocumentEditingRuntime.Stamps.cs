using System.Windows;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Desktop composition for source Stamp/DSP entry; every surface borrows the common registry/history/commit services.</summary>
internal sealed partial class DocumentEditingRuntime
{
    private DocumentSessionRegistry? stampSessions;
    private WorkHistoryViewModel? stampHistory;
    private Action<int>? publishStamp;
    /// <summary>Registers application-lifetime services before surfaces are constructed, without opening a worker or source.</summary>
    internal void ConfigureStampActions(DocumentSessionRegistry sessions, WorkHistoryViewModel history, Action<int> publish)
    { stampSessions = sessions; stampHistory = history; publishStamp = publish; }
    /// <summary>Creates one portable command owner and its platform interactions; surface disposal precedes borrowed service disposal.</summary>
    internal DocumentStampEntryViewModel CreateStampEntry(PreviewViewModel preview, Window owner, DocumentContentSurface surface) =>
        new(preview, stampSessions ?? throw new InvalidOperationException("Stamp desktop is not configured."), (target, content, token) =>
        {
            VerifyDesktop();
            if (reviewingShutdown || disposed) throw new InvalidOperationException("Stamp desktop is closing.");
            return new(target, content, signatures, Overlays, Placement, Stamps,
                new DocumentStampInteraction(owner, surface, Catalog, Placement, logging), stampHistory!,
                logging.CreateLogger<DocumentStampWorkflowViewModel>(), token);
        }, publishStamp!, logging.CreateLogger<DocumentStampEntryViewModel>());
}
