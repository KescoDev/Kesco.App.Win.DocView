using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task RunEditorUiAsync()
    {
        var fixtureType = typeof(DocView.Tests.DocumentSaveSubsetDesktopTests).Assembly.GetType("DocView.Tests.EditingFixture", true)!;
        var fixture = Activator.CreateInstance(fixtureType, Internal, null, [null], null)!;
        T Field<T>(string name) => (T)fixtureType.GetField(name, Internal)!.GetValue(fixture)!;
        var origin = Field<DocumentReadContext>("Origin"); var image = Field<DocumentImageMetadata>("Image");
        await using var registry = new DocumentEditingOwnerRegistry(Field<DocumentEditingSessionFactory>("Factory"), NullLogger<DocumentEditingOwnerRegistry>.Instance);
        await using var host = new DocumentEditingHostService(registry, new DiscardFixture(), NullLogger<DocumentEditingHostService>.Instance);
        var editor = new DocumentEditorViewModel(await host.AcquireAsync(new(origin, image), default), NullLogger<DocumentEditorViewModel>.Instance);
        await ReadyAsync(editor, () => editor.CanEdit);
        int captures = 0; EditorArchiveCopyCapture? captured = null; DocumentSaveSelection? choice = null;
        Task Save(DocumentEditorViewModel model, EditorArchiveCopyCapture expected, DocumentSaveSelection selection, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(model, editor)) throw new InvalidOperationException("MenuRetargetedEditor");
            captures++; captured = expected; choice = selection; return Task.CompletedTask;
        }
        var type = Views.GetType("DocView.Presentation.Wpf.DocumentEditorWindow", true)!;
        var constructor = type.GetConstructors(Internal).Single();
        var values = new Dictionary<string, object?> { ["model"] = editor, ["logging"] = NullLoggerFactory.Instance, ["files"] = null,
            ["nativeSelectionSave"] = (Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task>)Save };
        var window = (Window)constructor.Invoke(constructor.GetParameters().Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray());
        try
        {
            window.Show(); await ReadyAsync(editor, () => editor.CurrentRenderedPage is not null);
            var surface = (DependencyObject)type.GetField("surface", Internal)!.GetValue(window)!;
            var page = (FrameworkElement)surface.GetType().GetField("page", Internal)!.GetValue(surface)!;
            var selection = (EditorPageSelectionViewModel)page.GetType().GetProperty("Selection", Internal)!.GetValue(page)!;
            var frame = editor.CurrentRenderedPage!;
            if (!selection.Begin(new(frame.Geometry.Width * .1, frame.Geometry.Height * .1)) ||
                !selection.End(new(frame.Geometry.Width * .4, frame.Geometry.Height * .4)))
                throw new InvalidOperationException("OwnedPageSelectionUnavailable");
            var intent = selection.CropIntent ?? throw new InvalidOperationException("OwnedPageSelectionMissing");
            var context = page.ContextMenu!; context.PlacementTarget = page; context.IsOpen = true;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Invoke("Editor.Menu.ZoomSelection");
            CheckCommand(!editor.IsDirty && editor.State!.Graph.Revision == intent.Revision, "RegisteredZoomSelectionChangesViewOnly");
            // Zoom publishes a new frame and intentionally invalidates the old drag.
            // A subsequent user selection must belong to that actual current frame.
            context.IsOpen = false;
            await ReadyAsync(editor, () => editor.CurrentRenderedPage is not null && !ReferenceEquals(editor.CurrentRenderedPage, frame));
            frame = editor.CurrentRenderedPage!;
            if (!selection.Begin(new(frame.Geometry.Width * .1, frame.Geometry.Height * .1)) ||
                !selection.End(new(frame.Geometry.Width * .4, frame.Geometry.Height * .4)))
                throw new InvalidOperationException("FreshSelectionAfterZoomUnavailable");
            intent = selection.CropIntent ?? throw new InvalidOperationException("FreshSelectionAfterZoomMissing");
            context.IsOpen = true;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Invoke("Editor.Menu.SaveFragment");
            CheckCommand(captures == 1 && captured!.Revision == intent.Revision && choice!.Fragment == intent.SourceBounds &&
                choice.EditingPages.SequenceEqual(new[] { intent.Page }) && !choice.RetainPageRemainder,
                "RegisteredFragmentMenuCapturesExactRevisionPageAndRectangle");
            context.IsOpen = false;
            await Part("Save.Part.Cancel");
            CheckCommand(captures == 1 && window.IsVisible && !editor.IsDirty,
                "RegisteredSavePartCancelClosesChooserWithoutCaptureOrMutation");
            await Part("Save.Part.Accept");
            CheckCommand(captures == 2 && choice!.RetainPageRemainder && choice.Fragment is null &&
                choice.EditingPages.Length == 1 && captured!.Revision == editor.State!.Graph.Revision && !editor.IsDirty,
                "RegisteredSavePartCapturesStablePagesAndNativeRemainderIntent");
            var combo = Tree(surface).OfType<ComboBox>().First();
            combo.IsDropDownOpen = true;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            frame = editor.CurrentRenderedPage!;
            selection.Clear();
            if (!selection.Begin(new(frame.Geometry.Width * .1, frame.Geometry.Height * .1)) ||
                !selection.End(new(frame.Geometry.Width * .4, frame.Geometry.Height * .4)))
                throw new InvalidOperationException("PopupSelectionFixtureUnavailable");
            var beforeEscape = selection.CropIntent;
            Escape(combo);
            CheckCommand(!combo.IsDropDownOpen && beforeEscape is not null && selection.CropIntent == beforeEscape && window.IsVisible && !editor.IsDirty,
                "EditorEscapeClosesOwnComboBeforeSelectionOrDraft");
            Escape(combo);
            CheckCommand(selection.CropIntent is null && window.IsVisible && !editor.IsDirty,
                "SecondEditorEscapeRetainsOriginalGestureCancelSemantics");

            async Task Invoke(string id)
            {
                var item = context.Items.OfType<MenuItem>().Single(menu => AutomationProperties.GetAutomationId(menu) == id);
                var command = (AsyncUiCommand)item.Command;
                if (!command.CanExecute(null)) throw new InvalidOperationException("EditorMenuDisabled:" + id);
                var peer = FrameworkElementAutomationPeer.CreatePeerForElement(item) ?? new MenuItemAutomationPeer(item);
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await command.ExecutionTask;
            }
            async Task Part(string buttonId)
            {
                context.IsOpen = true;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var invocation = Invoke("Editor.Menu.SavePart");
                await CommandReadyAsync(() => Application.Current.Windows.OfType<Window>().Any(value =>
                    value.IsVisible && AutomationProperties.GetAutomationId(value) == "Save.Part.Window"));
                var chooser = Application.Current.Windows.OfType<Window>().Single(value =>
                    value.IsVisible && AutomationProperties.GetAutomationId(value) == "Save.Part.Window");
                var button = Tree(chooser).OfType<Button>().Single(value => AutomationProperties.GetAutomationId(value) == buttonId);
                var peer = new ButtonAutomationPeer(button);
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
                await invocation;
                CheckCommand(!chooser.IsVisible, "RegisteredSavePartChooserDrained:" + buttonId);
                context.IsOpen = false;
            }
            void Escape(UIElement target) => target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
        finally { window.Close(); await CommandReadyAsync(() => !window.IsVisible); }

        static IEnumerable<DependencyObject> Tree(DependencyObject root)
        {
            yield return root;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
                if (child is DependencyObject dependency)
                    foreach (var descendant in Tree(dependency)) yield return descendant;
        }
    }
}
