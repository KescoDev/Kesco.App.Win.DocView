using System.Windows;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>B-owned SystemFolder/Scaner seam; receives actual registered source and captured save-target authority.</summary>
public static class AcquisitionFeatureFactory
{
    /// <summary>Creates the explicit device chooser; review must await the incoming/B13 window and all source
    /// borrows. The scanner batch remains owned until review finishes; optional adapter cleanup follows model drain.</summary>
    public static ScannerWindow CreateScanner(Window owner, IScannerDeviceAdapter scanner,
        Func<IScannerCaptureBatch, CancellationToken, Task> review, Func<ValueTask>? release = null) =>
        new(new ScannerViewModel(scanner, review), release) { Owner = owner };

    /// <summary>Transfers source/watcher and one delivery owner to this finite view; original files are never deleted here.</summary>
    public static IncomingFilesWindow Create(Window owner, IIncomingFileSource source, int actorId,
        AcquisitionMode mode, AcquisitionTarget? target, IAcquisitionSaveConsumer save,
        IDeliveryAttemptStore journal, IIncomingPreviewRenderer? renderer = null, IExternalListProfileStore? profiles = null,
        LegacyWorkspaceContext context = LegacyWorkspaceContext.SystemFolder)
    {
        var delivery = new DeliveryCoordinator(journal);
        return new(new AcquisitionViewModel(source, new(source, save, delivery), actorId, mode, target, renderer), delivery.DisposeAsync, profiles, context) { Owner = owner };
    }
}
