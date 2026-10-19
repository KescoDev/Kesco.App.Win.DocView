using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    /// <summary>Source ScanCurrentDocument captures the existing document before target authority awaits.</summary>
    internal Task OpenNativeScannerAddAsync()
    {
        if (closing || nativeSaveBusy || NativeCommandIsOpen || featureEntries?.ScannerAdd is not { } factory ||
            workspace.ReadContext is not { } origin || workspace.Details is not { } document)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        int id = document.DocumentId;
        return OpenCapturedFeatureAsync("ScannerAdd:" + id, token => factory(this, origin, id, token));
    }

    /// <summary>Explicit Help is independent of the automatic ShowNews preference and captures owned lifetime.</summary>
    internal Task OpenNativeHelpAsync()
    {
        if (closing || featureEntries?.NativeHelp is not { } factory)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        return OpenCapturedFeatureAsync("LegacyHelp", token => factory(this, token));
    }

    /// <summary>Resets all active non-fax list styles rather than only the detached columns dialog.</summary>
    internal async Task ResetNativeDocumentColumnsAsync()
    {
        if (closing || !displayReady || workspace.IsBusy || columnsWindow is not null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        if (!display.ResetDocumentProfiles([DocumentListStyle.Work, DocumentListStyle.SharedWork, DocumentListStyle.FullAccessWork,
            DocumentListStyle.Found, DocumentListStyle.SavedQuery, DocumentListStyle.Catalog, DocumentListStyle.Document,
            DocumentListStyle.DiskImages, DocumentListStyle.Mail]))
            throw new DocumentContentException("Сохранённые настройки недоступны. Сброс колонок не выполнен.");
        await workspace.SetSortAsync(display.Profile(workspace.ListStyle).Sort);
        if (closing) return;
        appliedProfile = null; ApplyDisplayProfile();
    }
}
