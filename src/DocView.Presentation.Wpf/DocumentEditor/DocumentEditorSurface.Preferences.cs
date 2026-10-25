using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Owns the persisted TIFF note-bar visibility and captured annotation dialog commands.</summary>
internal sealed partial class DocumentEditorSurface
{
    private WorkspaceDisplayViewModel? annotationPreferences;
    private WrapPanel? noteBar;
    private CheckBox? noteVisibility;
    private bool showingNotes, applyingNotePreference;
    internal void AttachAnnotationPreferences(WorkspaceDisplayViewModel owner)
    {
        if (closing || annotationPreferences is not null) return;
        annotationPreferences = owner; showingNotes = owner.Current.Layout.ShowNoteBar;
        bool create = noteVisibility is null;
        var header = noteVisibility ?? new CheckBox { Content = "Панель заметок TIFF", Margin = new(5, 2, 5, 2) };
        AutomationProperties.SetAutomationId(header, "Editor.ShowNoteBar"); if (create) DesktopLanguagePresentation.Mark(header, ContentControl.ContentProperty);
        SetDock(header, Dock.Top); Children.Insert(Math.Min(2, Children.Count), header); noteVisibility = header;
        var bar = noteBar ?? new WrapPanel { Margin = new(3, 0, 3, 3) }; SetDock(bar, Dock.Top); Children.Insert(Math.Min(3, Children.Count), bar); noteBar = bar;
        AutomationProperties.SetAutomationId(bar, "Editor.NoteBar");
        if (create) foreach (var (kind, caption) in new[] { (EditingAnnotationKind.Marker, "Маркер"), (EditingAnnotationKind.Frame, "Рамка"),
            (EditingAnnotationKind.Text, "Текст"), (EditingAnnotationKind.Note, "Заметка") })
        {
            var command = Local(async token =>
            {
                if (page.Selection.CropIntent is not { } capture) return;
                page.FragmentMode = false; page.CancelGesture();
                using var model = EditorAnnotationDialogViewModel.Create(editor, kind, capture.SourceBounds);
                var window = new EditorAnnotationWindow(model); await ShowChildAsync(window, window.PickAsync, token);
                if (window.Result is { } intent) await editor.AddAnnotationCommand.ExecuteAsync(intent);
            }, () => editor.CanEdit && editor.ActiveAnnotations is not null && page.Selection.CropIntent is not null, finiteAction: false);
            var button = Add(bar, caption, "Editor.NoteBar." + kind, command); button.Content = caption;
            DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty); DesktopLanguagePresentation.Mark(button, ToolTipProperty);
            DesktopLanguagePresentation.Mark(button, AutomationProperties.NameProperty);
        }
        header.Checked += AnnotationVisibilityChanged; header.Unchecked += AnnotationVisibilityChanged;
        editor.PropertyChanged += AnnotationPreferenceStateChanged; Unloaded += AnnotationPreferencesUnloaded;
        RefreshAnnotationPreferences();
    }
    private void AnnotationVisibilityChanged(object sender, RoutedEventArgs args)
    {
        if (closing || applyingNotePreference || annotationPreferences is null) return;
        showingNotes = noteVisibility?.IsChecked == true;
        annotationPreferences.SetLayout(annotationPreferences.Current.Layout with { ShowNoteBar = showingNotes });
        RefreshAnnotationPreferences();
    }
    private void AnnotationPreferenceStateChanged(object? sender, PropertyChangedEventArgs args) => RefreshAnnotationPreferences();
    private void RefreshAnnotationPreferences()
    {
        if (noteVisibility is null || noteBar is null || closing) return;
        bool tiff = editor.State?.Graph.Format == EditingOutputFormat.Tiff;
        applyingNotePreference = true;
        try { noteVisibility.IsEnabled = tiff && !editor.IsClosed; noteVisibility.IsChecked = showingNotes;
            noteBar.Visibility = showingNotes && tiff ? Visibility.Visible : Visibility.Collapsed; }
        finally { applyingNotePreference = false; }
    }
    private void AnnotationPreferencesUnloaded(object sender, RoutedEventArgs args) => DetachAnnotationPreferences();
    internal void DetachAnnotationPreferences()
    {
        editor.PropertyChanged -= AnnotationPreferenceStateChanged; Unloaded -= AnnotationPreferencesUnloaded;
        if (noteVisibility is not null) { noteVisibility.Checked -= AnnotationVisibilityChanged; noteVisibility.Unchecked -= AnnotationVisibilityChanged; Children.Remove(noteVisibility); }
        if (noteBar is not null) Children.Remove(noteBar);
        annotationPreferences = null;
    }
    internal void ApplyAnnotationPreference(bool value) { showingNotes = value; RefreshAnnotationPreferences(); }
}
