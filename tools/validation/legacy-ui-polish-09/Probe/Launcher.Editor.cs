using System.Reflection;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static async Task EditorCases()
    {
        // Existing synthetic ports, actual owner and VM. Reflection constructs the
        // internal fixture only; no VM/private state is written or patched.
        var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var type=typeof(DocView.Tests.DocumentSaveSubsetDesktopTests).Assembly.GetType("DocView.Tests.EditingFixture",true)!;
        var fixture=Activator.CreateInstance(type,flags,null,[null],null)!;
        T Port<T>(string name)=>(T)type.GetField(name,flags)!.GetValue(fixture)!;
        await using var registry=new DocumentEditingOwnerRegistry(Port<DocumentEditingSessionFactory>("Factory"),NullLogger<DocumentEditingOwnerRegistry>.Instance);
        await using var host=new DocumentEditingHostService(registry,new NeverDirty(),NullLogger<DocumentEditingHostService>.Instance);
        async Task<DocumentEditorViewModel> Editor()
        {
            var model=new DocumentEditorViewModel(await host.AcquireAsync(new(Port<DocumentReadContext>("Origin"),Port<DocumentImageMetadata>("Image")),default),NullLogger<DocumentEditorViewModel>.Instance);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while(!model.CanEdit)await Task.Delay(20,deadline.Token);
            model.SetSelection([model.Pages[0].Id]);
            await model.LoadActivePageAsync(500,500);
            await model.InspectAnnotationsCommand.ExecuteAsync();
            return model;
        }
        await using var editor=await Editor();
        foreach(var kind in new[]{EditingAnnotationKind.Marker,EditingAnnotationKind.Frame,EditingAnnotationKind.Text,EditingAnnotationKind.Note})
        {
            using var annotation=EditorAnnotationDialogViewModel.Create(editor,kind,new(10,10,80,60));
            await Case("annotation-"+kind,"EditorAnnotationWindow",annotation);
        }
        var capture=editor.CaptureOutputOptions(new(EditingColorMode.Grayscale,EditingAnnotationOutput.Keep,EditingStampOutput.Burn,EditingOutputFormat.Pdf),false);
        using var output=new EditorOutputOptionsDialogViewModel(editor,capture);
        await Case("editor-apply","EditorOutputOptionsWindow",output);
        await using var groups=new EditorAnnotationGroupsViewModel(editor,(IEditingAnnotationAuthorReader)fixture,NullLogger<EditorAnnotationGroupsViewModel>.Instance);
        await Case("annotation-groups","EditorAnnotationGroupsWindow",groups);
        await using var whole=await Editor();
        await Case("editor-main","DocumentEditorWindow",whole,NullLoggerFactory.Instance,null,null,null,null,null,null,null,null);
    }

    private sealed class NeverDirty : IEditingDraftInteraction
    {
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review,CancellationToken token)=>
            throw new InvalidOperationException("Visual proof must keep the graph clean.");
    }
}
