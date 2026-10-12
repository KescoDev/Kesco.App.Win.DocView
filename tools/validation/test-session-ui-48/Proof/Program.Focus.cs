using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static int Focus(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var input = new TextBox { Text = "Owned search focus", Margin = new Thickness(20) };
        var owner = new Window { Title = "DocView owned search owner proof", Content = input, Width = 620, Height = 500 };
        string? failure = null; long before = 0, closed = 0, after = 0, ownerHandle = 0;
        owner.Loaded += async (_, _) =>
        {
            FoundSearchViewModel? controller = null;
            try
            {
                owner.Activate(); input.Focus(); await Task.Delay(200);
                ownerHandle = new WindowInteropHelper(owner).Handle.ToInt64();
                var adapter = new LegacySearchXmlAdapter();
                controller = new(new FoundSearchService(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance),
                    new SearchXmlAnalyzer(adapter), criteriaEditor: new SearchCriteriaXmlEditor(adapter));
                var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.SourceSearchWindow")!;
                Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit = (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
                Func<Window, FoundSearchViewModel, Task<bool>> save = (_, _) => Task.FromResult(false);
                var search = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
                    [controller, "", edit, save, false, false], null)!;
                search.Owner = owner;
                search.Closed += (_, _) => closed = GetForegroundWindow().ToInt64();
                var completion = (Task)type.GetMethod("ShowAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(search, null)!;
                search.Activate();
                System.Windows.Automation.AutomationElement.FromHandle(new WindowInteropHelper(search).Handle).SetFocus();
                await Task.Delay(500);
                before = GetForegroundWindow().ToInt64();
                if (before != new WindowInteropHelper(search).Handle.ToInt64()) throw new InvalidOperationException("ActualSearchForegroundNotAcquired");
                search.Close(); await completion;
                await owner.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(150); after = GetForegroundWindow().ToInt64();
                if (after != ownerHandle) throw new InvalidOperationException("ActualOwnerForegroundNotRestored");
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                if (controller is not null) await controller.DisposeAsync();
                File.WriteAllText(Path.Combine(root, "focus.json"), JsonSerializer.Serialize(new
                { Success = failure is null, Failure = failure, ForegroundBeforeClose = before, ForegroundOnClosed = closed,
                    ForegroundAfterDrain = after, OwnerHandle = ownerHandle, ActualSourceSearchWindow = true,
                    ActualNativeForeground = true, NativeAltTabVerified = false, OwnerShutdownVerified = false }));
                owner.Close(); app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run(owner); return failure is null ? 0 : 1;
    }
}
