using System.IO;
using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using DocView.Presentation.Core;

internal static partial class Program
{
    /// <summary>QA-only delegate for the same pure document-code child used by SourceSearchEditorFactory.</summary>
    private sealed class SearchCriterionFixture(Assembly assembly, string output, FoundSearchViewModel controller)
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private int opened, closed, declined;
        private Window? child;
        private string? originalXml, completedXml;
        private IReadOnlyDictionary<string, string>? lastResult;
        private bool? cancelRetainedXml;
        private Task? parentObservation;
        private string? parentObservationFailure;

        internal async Task<IReadOnlyDictionary<string, string>?> EditAsync(Window owner, SearchCriterionEditSession session)
        {
            if (parentObservation is { } priorObservation) await priorObservation;
            if (session.Option.Name != "КодДокумента" || session.Option.Fixed)
            { declined++; return null; }
            if (child is not null) throw new InvalidOperationException("Only one owned criterion child is permitted.");
            string directory = Path.Combine(output, "search-child-" + (++opened).ToString("D3"));
            if (Directory.Exists(directory)) throw new IOException("Fresh child evidence directory required.");
            Directory.CreateDirectory(directory);
            originalXml = session.OriginalXml; completedXml = null; lastResult = null; cancelRetainedXml = null;
            string capturedXml = session.OriginalXml;
            IReadOnlyDictionary<string, string>? returnedPatch = null;
            // Exact production class/constructor from SourceSearchEditorFactory's document-code branch.
            // Other editor families are declined; no catalog, search, saved-query or document provider is supplied.
            var type = assembly.GetType("DocView.Presentation.Wpf.SearchDocumentIdsWindow", true)!;
            var window = (Window)Activator.CreateInstance(type, Instance, null, [session.Option.Attributes.GetValueOrDefault("value") ?? ""], null)!;
            child = window; window.Owner = owner;
            TextBlock? observedError = null;
            DependencyPropertyDescriptor? errorProperty = null;
            int validationChanges = 0;
            EventHandler validationChanged = (_, _) => Write("validation-" + (++validationChanges).ToString("D3"), false);
            window.ContentRendered += (_, _) =>
            {
                observedError = Descendants(window).OfType<TextBlock>().FirstOrDefault(element => AutomationProperties.GetAutomationId(element) == "Found.DocumentIds.Error");
                if (observedError is not null && errorProperty is null)
                {
                    errorProperty = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
                    errorProperty?.AddValueChanged(observedError, validationChanged);
                }
                Write("ready", false);
            };
            window.Closed += (_, _) => { closed++; Write("closed-event", true); };
            try
            {
                var result = await (Task<IReadOnlyDictionary<string, string>?>)type.GetMethod("EditAsync", Instance)!.Invoke(window, null)!;
                returnedPatch = result;
                lastResult = result; completedXml = controller.CriteriaDocument?.Xml;
                cancelRetainedXml = result is null ? completedXml == originalXml : null;
                Write("delegate-return", true);
                parentObservation = ObserveParentContinuationAsync();
                return result;
            }
            finally
            {
                if (observedError is not null) errorProperty?.RemoveValueChanged(observedError, validationChanged);
                if (window.IsVisible) await (Task)type.GetMethod("CloseOwnedAsync", Instance)!.Invoke(window, null)!;
                child = null;
            }

            async Task ObserveParentContinuationAsync()
            {
                try
                {
                    // This delegate must return its patch before the real parent can apply it.
                    await owner.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    while (controller.IsBusy && owner.IsVisible && elapsed.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(20);
                    await owner.Dispatcher.InvokeAsync(() =>
                    {
                        if (owner.IsVisible) Write(controller.IsBusy ? "parent-still-busy" : "parent-after-continuation", true);
                    }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                }
                catch (Exception error) { parentObservationFailure = error.GetType().Name; }
            }
            void Write(string phase, bool isClosed)
            {
                var error = Descendants(window).OfType<TextBlock>().FirstOrDefault(element => AutomationProperties.GetAutomationId(element) == "Found.DocumentIds.Error");
                File.WriteAllText(Path.Combine(directory, phase + ".json"), JsonSerializer.Serialize(new
                {
                    Phase = phase, ProductView = type.FullName, ActualProductView = true, Mock = false,
                    WindowHandle = isClosed ? 0 : new WindowInteropHelper(window).Handle.ToInt64(),
                    OwnerHandle = new WindowInteropHelper(owner).Handle.ToInt64(), IsOwner = ReferenceEquals(window.Owner, owner),
                    OriginalXml = capturedXml, ActualParentXml = controller.CriteriaDocument?.Xml, Result = returnedPatch,
                    XmlStage = phase == "delegate-return" ? "Before parent receives/applies the returned patch" : phase == "parent-after-continuation" ? "After parent continuation and a nonbusy observation" : "Current observation only",
                    ErrorText = error?.Text, ControllerBusy = controller.IsBusy, Controls = RuntimeControlFacts(window, includeUnidentifiedText: true),
                    FocusedAutomationId = Keyboard.FocusedElement is DependencyObject focus ? AutomationProperties.GetAutomationId(focus) : null,
                    Model = "Actual SearchIdListDraft; Add/OK validation only through actual product input handlers",
                    SqlCalls = 0, ActualWrites = 0, NormalApplicationComposition = false, BehaviorAcceptance = false
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
        }

        internal Task DrainAsync() => parentObservation ?? Task.CompletedTask;

        internal object Facts() => new
        {
            Enabled = true, AllowedCriterion = "КодДокумента", ProductView = "DocView.Presentation.Wpf.SearchDocumentIdsWindow",
            Opened = opened, Closed = closed, DeclinedOtherCriteria = declined, ChildVisible = child?.IsVisible == true,
            OriginalXml = originalXml, XmlAtDelegateReturn = completedXml, ActualParentXml = controller.CriteriaDocument?.Xml,
            LastResult = lastResult, CancelRetainedExactXml = cancelRetainedXml,
            ParentObservationCompleted = parentObservation?.IsCompleted, ParentObservationFailure = parentObservationFailure,
            EvidencePattern = "search-child-NNN/{ready,validation-NNN,closed-event,delegate-return,parent-after-continuation|parent-still-busy}.json",
            InputAndValidation = "Root uses actual input and Add/OK. Value0 triggers SearchIdListDraft validation; helper never writes an error label.",
            SqlCalls = 0, ActualWrites = 0, BehaviorAcceptance = false
        };
    }
}
