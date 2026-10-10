using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    [StructLayout(LayoutKind.Sequential)] private struct WindowRect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle,out WindowRect rect);

    private static async Task ShellCases()
    {
        var archive=new SimulatedArchiveReader();
        var browser=FixtureCatalog(); var catalog=Own(new CatalogViewModel(browser)); await catalog.InitializeSessionAsync();
        var model=Own(new ArchiveViewModel(new(archive,NullLogger<ArchiveBrowser>.Instance)));
        var mainType=typeof(MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.MainWindow",true)!;
        var constructor=mainType.GetConstructors(BindingFlags.Instance|BindingFlags.NonPublic).Single();
        var supplied=new Dictionary<string,object?>
        {
            ["model"]=model,["demo"]=true,["logs"]=new NoResources(),["logger"]=NullLogger.Instance,["catalog"]=catalog,
            ["lookupFactory"]=(Func<LookupKind,string,LookupValueFormat,bool,LookupViewModel>)((kind,value,format,multiple)=>new(browser,kind,value,format,multiple)),
            ["displayStore"]=new JsonWorkspaceDisplayStore(Path.Combine(directory,"synthetic-display.json"))
        };
        var window=(Window)constructor.Invoke(constructor.GetParameters().Select(parameter=>supplied.TryGetValue(parameter.Name!,out var value)?value:parameter.DefaultValue).ToArray());
        scenario="main-shell"; window.Show(); await SettleAsync(window);
        var geometry=new List<object>();
        WindowRect? restored = null, maximized = null;
        for(int iteration=0;iteration<3;iteration++)
        {
            foreach(var state in new[]{WindowState.Maximized,WindowState.Normal,WindowState.Minimized,WindowState.Normal})
            {
                window.WindowState=state; await SettleAsync(window);
                GetWindowRect(new System.Windows.Interop.WindowInteropHelper(window).Handle,out var rect);
                if (state != WindowState.Minimized)
                {
                    var prior = state == WindowState.Normal ? restored : maximized;
                    if (prior is { } expected && (rect.Left != expected.Left || rect.Top != expected.Top || rect.Right != expected.Right || rect.Bottom != expected.Bottom))
                        throw new InvalidDataException("Repeated restore/maximize changed actual HWND bounds.");
                    if (state == WindowState.Normal) restored = rect; else maximized = rect;
                }
                geometry.Add(new{iteration,State=state.ToString(),rect.Left,rect.Top,rect.Right,rect.Bottom});
                if(state!=WindowState.Minimized)Capture(window,state.ToString()+iteration);
            }
        }
        window.Width=window.MinWidth;window.Height=window.MinHeight;await SettleAsync(window);Capture(window,"minimum");
        File.WriteAllText(Path.Combine(directory,"shell-geometry.json"),JsonSerializer.Serialize(geometry));
        window.Close();using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while(window.IsVisible)await Task.Delay(20,deadline.Token);
        completedCases.Add(new{View="MainWindow",Scenario="three-maximize-restore-minimize-cycles-and-minimum",ActualClosed=true});

        // Actual A-owned form chooser is inspected without changing its source.
        var facts=SaveFacts();var origin=new WorkDocumentContext(new(1));
        var printFacts=new ElectronicFormPrintFacts(origin,facts.Properties with{HasElectronicData=true},facts.Properties.ModifiedAt,1,
            [new(1,"Synthetic print template","https://synthetic.invalid/report",2,9)]);
        var desktop=new NativeElectronicFormPrintDesktop(new PrintFactsReader(printFacts),Refuse<IElectronicFormPrintRenderer>(),
            Refuse<IEditingArtifactRenderer>(),Refuse<IPrinterCatalog>(),false,_=>false,
            (_,_,_,_,_)=>throw new InvalidOperationException("No preparation in visual review."),NullLoggerFactory.Instance);
        var owner=new Window{Width=300,Height=100};owner.Show();
        var chooser=await desktop.CreateAsync(owner,origin,11,1,default);scenario="a-owned-form-print-chooser";
        chooser.Show();await CaptureOwnedAsync(chooser);chooser.Close();
        while(chooser.IsVisible)await Task.Delay(20,deadline.Token);
        owner.Close();completedCases.Add(new{View="FormPrintWindow",ActualClosed=true,Owner="A",SourceReadOnly=true});
    }
    private sealed class NoResources : IAsyncDisposable { public ValueTask DisposeAsync()=>ValueTask.CompletedTask; }
    private sealed class PrintFactsReader(ElectronicFormPrintFacts facts) : IElectronicFormPrintFactsReader
    {
        public Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext origin,int document,int actor,CancellationToken token)=>Task.FromResult<ElectronicFormPrintFacts?>(facts);
    }
}
