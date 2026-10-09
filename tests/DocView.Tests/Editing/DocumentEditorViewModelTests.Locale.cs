using System.Globalization;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task Annotation_numeric_draft_retains_captured_locale_when_interface_language_changes() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]); await editor.InspectAnnotationsCommand.ExecuteAsync();
        var ambient = CultureInfo.CurrentCulture;
        using var dialog = EditorAnnotationDialogViewModel.Create(editor, EditingAnnotationKind.Note, new(20, 30, 200, 100));
        dialog.CaptureFormattingCulture(CultureInfo.GetCultureInfo("ru-RU")); dialog.Text = "Synthetic note";
        dialog.FontPointSizeInput = "16,5"; Assert.True(dialog.CanConfirm);
        dialog.CaptureFormattingCulture(CultureInfo.GetCultureInfo("en-GB"));
        Assert.True(dialog.TryAccept(out var intent)); Assert.Equal(16.5, intent!.Mark.Style!.Font!.PointSize);
        Assert.Same(ambient, CultureInfo.CurrentCulture); Assert.False(editor.IsDirty);
        await editor.AddAnnotationCommand.ExecuteAsync(intent);
        Assert.Equal(16.5, Assert.Single(editor.VisibleAnnotations).Style!.Font!.PointSize);
    });
}
