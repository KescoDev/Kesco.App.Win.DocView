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
        var stampStore = new StampRecordingStore(); Window? editorWindow = null; string? stampFailure = null;
        async Task Stamp(DocumentEditorViewModel model, EditorArchiveCopyCapture expected, EditorCropIntent crop, CancellationToken token)
        {
            if (!ReferenceEquals(model, editor) || expected.Revision != crop.Revision || expected.Key.Image != image)
                throw new InvalidOperationException("StampCaptureRetargeted");
            byte[] bmp = new byte[58]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), 58);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), 54);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 1);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), 1);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 32);
            await using var stamp = new DocumentStampMaintenanceViewModel(stampStore, 1, bmp, [], _ => Task.FromResult(true), NullLogger.Instance);
            var stampType = Views.GetType("DocView.Presentation.Wpf.DocumentStampMaintenanceWindow", true)!;
            Window dialog; try { dialog = (Window)Activator.CreateInstance(stampType, Internal, null, [stamp, bmp], null)!; } catch(Exception e) { stampFailure = e.ToString(); throw; } dialog.Owner = editorWindow;
            await (Task)stampType.GetMethod("ShowOwnedAsync", Internal)!.Invoke(dialog, [token])!;
            await (Task)stampType.GetMethod("CloseOwnedAsync", Internal)!.Invoke(dialog, null)!;
        }
        Task Save(DocumentEditorViewModel model, EditorArchiveCopyCapture expected, DocumentSaveSelection selection, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(model, editor)) throw new InvalidOperationException("MenuRetargetedEditor");
            captures++; captured = expected; choice = selection; return Task.CompletedTask;
        }
        var type = Views.GetType("DocView.Presentation.Wpf.DocumentEditorWindow", true)!;
        var constructor = type.GetConstructors(Internal).Single();
        var values = new Dictionary<string, object?> { ["model"] = editor, ["logging"] = NullLoggerFactory.Instance, ["files"] = null,
            ["nativeSelectionSave"] = (Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task>)Save,
            ["nativeStampMaintenance"] = (Func<DocumentEditorViewModel, EditorArchiveCopyCapture, EditorCropIntent, CancellationToken, Task>)Stamp };
        var window = (Window)constructor.Invoke(constructor.GetParameters().Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray());
        editorWindow = window;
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
            await StampDialog(false);
            CheckCommand(stampStore.Calls.Count == 0 && window.IsVisible && !editor.IsDirty, "RegisteredStampCancelIssuesNoWrite");
            await StampDialog(true);
            CheckCommand(stampStore.Calls.SequenceEqual(new[] { "create", "rights", "rule", "ru", "en" }) && !editor.IsDirty,
                "RegisteredStampMenuOwnedDialogUsesOriginalWriteBoundaries");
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

            // The real embedded surface constructor has its own local commands/popup routing;
            // host it independently while borrowing the same published editor, without a fake menu.
            var embeddedType = Views.GetType("DocView.Presentation.Wpf.DocumentEditorSurface", true)!;
            var embeddedConstructor = embeddedType.GetConstructors(Internal).Single(); values["editor"] = editor;
            var embeddedSurface = (FrameworkElement)embeddedConstructor.Invoke(embeddedConstructor.GetParameters()
                .Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray());
            var embeddedWindow = new Window { Content = embeddedSurface, Owner = window, Width = 950, Height = 650 };
            try
            {
                editorWindow = embeddedWindow; embeddedWindow.Show();
                await embeddedWindow.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                surface = embeddedSurface; page = (FrameworkElement)embeddedType.GetField("page", Internal)!.GetValue(surface)!;
                selection = (EditorPageSelectionViewModel)page.GetType().GetProperty("Selection", Internal)!.GetValue(page)!;
                context = page.ContextMenu!; context.PlacementTarget = page;
                await StampDialog(false);
                CheckCommand(embeddedWindow.IsVisible && !editor.IsDirty, "ActualEmbeddedSurfaceRegisteredStampCancelPreservesSharedDraft");
                frame = editor.CurrentRenderedPage!;
                if (!selection.Begin(new(frame.Geometry.Width * .1, frame.Geometry.Height * .1)) || !selection.End(new(frame.Geometry.Width * .4, frame.Geometry.Height * .4)))
                    throw new InvalidOperationException("EmbeddedFragmentSelectionUnavailable");
                context.IsOpen = true; await embeddedWindow.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                int beforeCaptures = captures; await Invoke("Editor.Menu.SaveFragment");
                CheckCommand(captures == beforeCaptures + 1 && captured!.Revision == editor.State!.Graph.Revision, "ActualEmbeddedSurfaceRegisteredFragmentCapturesSamePublishedDraft");
                var embeddedCombo = Tree(surface).OfType<ComboBox>().First(); context.IsOpen = false; embeddedCombo.IsDropDownOpen = true;
                await embeddedWindow.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); Escape(embeddedCombo);
                CheckCommand(!embeddedCombo.IsDropDownOpen && embeddedWindow.IsVisible && !editor.IsDirty, "ActualEmbeddedSurfaceOwnPopupEscapePreservesSharedDraft");
            }
            finally { await ((IAsyncDisposable)embeddedSurface).DisposeAsync(); embeddedWindow.Close(); }
            CheckCommand(window.IsVisible && editor.CanEdit, "EmbeddedVisualDrainLeavesBorrowedChildEditorAlive");

            async Task Invoke(string id)
            {
                var item = context.Items.OfType<MenuItem>().Single(menu => AutomationProperties.GetAutomationId(menu) == id);
                var command = (AsyncUiCommand)item.Command;
                if (!command.CanExecute(null)) throw new InvalidOperationException("EditorMenuDisabled:" + id + ":edit=" + editor.CanEdit + ":crop=" + (selection.CropIntent is not null) + ":running=" + ((IEnumerable<AsyncUiCommand>)surface.GetType().GetField("localCommands", Internal)!.GetValue(surface)!).Count(value => value.IsRunning));
                var peer = FrameworkElementAutomationPeer.CreatePeerForElement(item) ?? new MenuItemAutomationPeer(item);
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await command.ExecutionTask;
                if (command.Error.Length != 0) throw new InvalidOperationException(stampFailure ?? command.Error);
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
            async Task StampDialog(bool save)
            {
                context.IsOpen = false;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var stampFrame = editor.CurrentRenderedPage!; selection.Clear();
                if (!selection.Begin(new(stampFrame.Geometry.Width * .1, stampFrame.Geometry.Height * .1)) || !selection.End(new(stampFrame.Geometry.Width * .4, stampFrame.Geometry.Height * .4))) throw new InvalidOperationException("StampFreshSelectionUnavailable");
                context.IsOpen = true;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var invocation = Invoke("Editor.Menu.SaveSelectedAsStamp");
                await CommandReadyAsync(() => Application.Current.Windows.OfType<Window>().Any(value => value.IsVisible && AutomationProperties.GetAutomationId(value) == "Stamp.Maintenance.Window") || stampFailure is not null || invocation.IsFaulted);
                if (stampFailure is not null) throw new InvalidOperationException(stampFailure);
                if (invocation.IsFaulted) await invocation;
                var dialog = Application.Current.Windows.OfType<Window>().Single(value => value.IsVisible && AutomationProperties.GetAutomationId(value) == "Stamp.Maintenance.Window");
                if (save)
                {
                    foreach (var field in Tree(dialog).OfType<TextBox>()) field.Text = AutomationProperties.GetAutomationId(field).EndsWith("NameEn") ? "EN" : "RU";
                }
                var button = Tree(dialog).OfType<Button>().Single(value => AutomationProperties.GetAutomationId(value) == "Stamp.Maintenance." + (save ? "Accept" : "Cancel"));
                ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
                await invocation;
                CheckCommand(!dialog.IsVisible, "OwnedStampDialogDrained:" + (save ? "Accept" : "Cancel"));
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
    private sealed class StampRecordingStore : IDocumentStampMaintenanceStore
    {
        internal List<string> Calls { get; } = [];
        public Task<IReadOnlyList<StampMaintenanceCatalogItem>> ReadCatalogAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<StampMaintenanceCatalogItem>>([]);
        public Task<int> CreateAsync(string ru, string en, byte[] bmp, CancellationToken token) { Calls.Add("create"); return Task.FromResult(12); }
        public Task ReplaceAsync(int id, string ru, string en, byte[] bmp, CancellationToken token) => throw new NotSupportedException();
        public Task SetCreatorRightsAsync(int id, int actor, CancellationToken token) { Calls.Add("rights"); return Task.CompletedTask; }
        public Task AddCreatorRuleAsync(int id, int actor, CancellationToken token) { Calls.Add("rule"); return Task.CompletedTask; }
        public Task SetNameAsync(int id, string name, bool english, CancellationToken token) { Calls.Add(english ? "en" : "ru"); return Task.CompletedTask; }
    }
}
