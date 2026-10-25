using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Owned B12 editor window borrowing the runtime's common image draft.</summary>
/// <remarks>Initial desktop entry hosts the source-shaped editor independently of readonly navigation.
/// It owns its VM, surface and source observer; registry/artifact ownership remains with the common host.
/// A refused leave retains the window/resources. Actual closure follows accepted leave and observed drain,
/// never a fake save or a finally block that closes after dirty Cancel. Main-panel views use the same host through the inline pane.</remarks>
internal sealed class DocumentEditorWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentEditorSurface surface;
    private readonly SelectedImageFileObserver? files;
    private readonly ILogger logger;
    private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5) };
    private bool closing, allowClose;
    private Task<bool>? closeAttempt;
    internal DocumentEditorViewModel ViewModel { get; }
    internal void ConfigureNativeSave(Func<DocumentEditorViewModel, CancellationToken, Task> save) => surface.ConfigureNativeSave(save);

    internal DocumentEditorWindow(DocumentEditorViewModel model, ILoggerFactory logging, SelectedImageFileObserver? files,
        Func<string, IEditingImportRegistration>? registerImport = null,
        Func<DocumentEditorViewModel, EditorAnnotationGroupsViewModel>? createGroups = null, IPhysicalDisplayReader? physicalDisplay = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativeSaveAs = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativeDownload = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativeMail = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativePrint = null,
        Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocView.Domain.DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave = null,
        Func<DocumentEditorViewModel, EditorArchiveCopyCapture, EditorCropIntent, CancellationToken, Task>? nativeStampMaintenance = null)
    {
        ViewModel = model; this.files = files; logger = logging.CreateLogger<DocumentEditorWindow>();
        ImageResizeGesture.Attach(this, logger);
        if (files is not null && model.ArchiveKey is null)
            throw new ArgumentException("Archive file observer cannot track an unarchived acquisition.", nameof(files));
        Title = "Редактор изображения"; Width = 1200; Height = 800; MinWidth = 700; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; AutomationProperties.SetAutomationId(this, "Editor.Window");
        var root = new DockPanel(); DockPanel.SetDock(error, Dock.Bottom); root.Children.Add(error);
        surface = new(model, logging, registerImport, createGroups, physicalDisplay, nativeSaveAs, nativeDownload, nativeMail, nativePrint, nativeSelectionSave, nativeStampMaintenance); root.Children.Add(surface); Content = root;
        if (model.ArchiveKey is { } archive) files?.Select(archive.Origin, archive.Image);
    }
    /// <summary>Used by runtime shutdown after the host reviewed all owners; refusal completes with an explicit error.</summary>
    public async Task CloseOwnedAsync()
    {
        if (allowClose) return;
        if (!closing) Close();
        if (closeAttempt is { } task && !await task) throw new DocumentContentException("Закрытие редактора отменено. Черновик сохранён.");
    }
    /// <summary>Opening failure drains the successfully constructed surface before its VM/observer, then closes the HWND.</summary>
    internal async Task AbortOpeningAsync()
    {
        await surface.DisposeAsync(); if (files is not null) await files.DisposeAsync(); await ViewModel.DisposeAsync();
        allowClose = true; Close();
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true;
        if (closing) return; closing = true; IsEnabled = false;
        closeAttempt = CloseCoreAsync(); await closeAttempt;
    }
    /// <summary>Reviews before teardown; errors/Cancel preserve the draft, and cleanup faults never silently close the HWND.</summary>
    private async Task<bool> CloseCoreAsync()
    {
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            if (!await ViewModel.PrepareLeaveAsync(EditingLeaveReason.WindowClose, deadline.Token)) return false;
            await surface.DisposeAsync();
            if (files is not null) await files.DisposeAsync();
            await ViewModel.DisposeAsync();
            // A clean/released shared owner can drain synchronously; never reenter Close while WPF is still raising Closing.
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); return true;
        }
        catch (Exception failure)
        {
            logger.LogWarning("Editor window close failed with {ExceptionType}", failure.GetType().Name);
            error.Text = "Редактор не удалось закрыть. Проверьте состояние черновика и повторите действие."; return false;
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
