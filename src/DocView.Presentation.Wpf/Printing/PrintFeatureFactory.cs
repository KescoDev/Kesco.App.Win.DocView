using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>B-owned Print/PrintDoc menu seam; no driver, filesystem or business I/O occurs in this factory.</summary>
public static class PrintFeatureFactory
{
    /// <summary>Creates captured settings/preview view and one exclusive finite delivery owner; no hidden fallback adapter.</summary>
    public static PrintWindow Create(Window owner, PrintRequest request, IDeliveryAttemptStore journal,
        IPrintPreparation preparation, IPrintAdapter adapter,
        Func<DeliveryReceipt, CancellationToken, Task<DocumentSaveResult>>? returnToDocument = null,
        Func<ValueTask>? releaseAdapter = null)
    {
        var delivery = new DeliveryCoordinator(journal);
        return new(new PrintViewModel(new(delivery, preparation, adapter), request, returnToDocument, adapter as IPrinterCatalog), ReleaseAsync) { Owner = owner };
        async ValueTask ReleaseAsync()
        { await delivery.DisposeAsync(); if (releaseAdapter is not null) await releaseAdapter(); }
    }
}
