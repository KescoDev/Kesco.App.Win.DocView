using System.Windows;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Подключение исходных команд Stamp/ДСП; каждая поверхность заимствует общие службы реестра, истории и фиксации.</summary>
internal sealed partial class DocumentEditingRuntime
{
    private DocumentSessionRegistry? stampSessions;
    private WorkHistoryViewModel? stampHistory;
    private Action<int>? publishStamp;
    /// <summary>Регистрирует службы приложения до создания поверхностей без открытия рабочего процесса и источника.</summary>
    internal void ConfigureStampActions(DocumentSessionRegistry sessions, WorkHistoryViewModel history, Action<int> publish)
    { stampSessions = sessions; stampHistory = history; publishStamp = publish; }
    /// <summary>Создаёт переносимого владельца команд и его платформенные взаимодействия; поверхность освобождается до заимствованных служб.</summary>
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
