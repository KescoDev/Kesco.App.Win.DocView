using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>B-owned FaxIn/FaxOut seam with actual actor/folder ports, B13 review callback and B15 compose callback.</summary>
public static class FaxFeatureFactory
{
    /// <summary>Creates one owned fax view; unavailable save/mail/server capabilities stay explicitly disabled.</summary>
    public static FaxWindow Create(Window owner, FaxPageRequest request, IDeliveryAttemptStore journal,
        IFaxWorkspaceStore store, IFaxFileLocator files, IFaxSendPreparation? preparation = null, IFaxSender? sender = null,
        Func<FaxSummary, CancellationToken, Task<DocumentSaveResult>>? save = null,
        Func<FaxSummary, CancellationToken, Task>? composeMail = null, IIncomingPreviewRenderer? renderer = null, IExternalListProfileStore? profiles = null)
    {
        var delivery = new DeliveryCoordinator(journal);
        var send = preparation is not null && sender is not null ? new FaxSendWorkflow(delivery, preparation, sender) : null;
        return new(new FaxViewModel(new(store, files, delivery), request, send, save, composeMail, renderer), delivery.DisposeAsync, profiles) { Owner = owner };
    }
}
