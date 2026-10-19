using System.Windows;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Func<Window, LocalImageOutputWindow>? localOutputFactory;
    private LocalImageOutputWindow? localOutputWindow;
    private readonly Func<Window, DocumentReadContext, int[], int?, int, ArchiveImageOutputWindow>? archiveOutputFactory;
    /// <summary>Фиксирует выбранные реальные идентификаторы документов текущей страницы и фактический контекст источника до собственного чтения.</summary>
    private Task OpenArchiveOutputAsync()
    {
        if (closing || archiveOutputFactory is null || workWindow is not null || catalogDialog is not null ||
            nativeSaveBusy || workspace.ReadContext is not { } context || context is SimulatorDocumentContext || shell.OwnEmployeeId is not > 0)
            return Task.CompletedTask;
        int[] ids = documents.SelectedItems.Cast<ArchiveDocumentRow>().Select(row => row.DocumentId).Distinct().ToArray();
        if (ids.Length is < 1 or > 16) return Task.CompletedTask;
        int? image = ids.Length == 1 ? model.Preview?.SelectedImage?.ImageId : null;
        var window = archiveOutputFactory(this, context, ids, image, shell.OwnEmployeeId.Value); workWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(workWindow, window)) workWindow = null; if (!closing) UpdateState(); };
        try { window.Show(); UpdateState(); }
        catch { if (ReferenceEquals(workWindow, window)) workWindow = null; throw; }
        return Task.CompletedTask;
    }
    private Task OpenLocalOutputAsync()
    {
        if (closing || localOutputFactory is null) return Task.CompletedTask;
        if (localOutputWindow is { } current) { current.Activate(); return Task.CompletedTask; }
        var window = localOutputFactory(this); localOutputWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(localOutputWindow, window)) localOutputWindow = null; };
        window.Show(); return Task.CompletedTask;
    }
}
