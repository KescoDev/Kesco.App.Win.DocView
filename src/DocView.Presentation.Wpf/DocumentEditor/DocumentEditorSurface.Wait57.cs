namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    private DatabaseWaitCursor.PanelRegistration editorWait = null!, editorThumbnailsWait = null!;
    private IDisposable? editorWaitBinding, editorThumbnailsWaitBinding;
    private void InitializeWaitPanels()
    {
        editorWait = DatabaseWaitCursor.RegisterPanel(scroll, "Editor.Content");
        editorThumbnailsWait = DatabaseWaitCursor.RegisterPanel(thumbnails, "Editor.Thumbnails");
        editorWaitBinding = editorWait.Bind(editor, "Content");
        editorThumbnailsWaitBinding = editorThumbnailsWait.Bind(editor, "Thumbnails");
    }
    private void UpdateWaitPanels()
    { editorWait.SetLoading(editor.IsRendering || editor.IsBusy); editorThumbnailsWait.SetLoading(editor.IsLoadingThumbnails); }
    private void DisposeWaitPanels()
    { editorWaitBinding?.Dispose(); editorThumbnailsWaitBinding?.Dispose(); editorWait.Dispose(); editorThumbnailsWait.Dispose(); }
}
