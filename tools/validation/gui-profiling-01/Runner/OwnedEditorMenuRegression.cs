using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class OwnedEditorMenuRegression
{
    internal static async Task<int> Run()
    {
        Window? window=null;ListBox? list=null;var ready=new TaskCompletionSource<IntPtr>(TaskCreationOptions.RunContinuationsAsynchronously);
        int selection=1,revision=0,lastCount=0;string last="";var commands=new List<TestCommand>();var targets=new Dictionary<string,FrameworkElement>();
        var thread=new Thread(()=>{
            try{
                var page=new TestPage{Focusable=true,Background=System.Windows.Media.Brushes.White,Width=220,Height=180};AutomationProperties.SetAutomationId(page,"Editor.Page");
                var thumbnails=new ListBox{Width=150,Height=180,SelectionMode=SelectionMode.Extended};list=thumbnails;
                foreach(int ordinal in Enumerable.Range(1,3)){var row=new ListBoxItem{Content="page-"+ordinal};AutomationProperties.SetAutomationId(row,"Editor.Thumbnail.fixture-"+ordinal);thumbnails.Items.Add(row);}
                thumbnails.SelectedIndex=0;AutomationProperties.SetAutomationId(thumbnails,"Editor.Thumbnails");
                var panel=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(page);panel.Children.Add(thumbnails);
                window=new Window{Width=440,Height=270,Content=panel,Title="Owned menu regression"};AutomationProperties.SetAutomationId(window,"MenuRegression.Window");
                foreach(var pair in new[]{(Target:(FrameworkElement)page,Id:"Editor.PageMenu"),(Target:(FrameworkElement)thumbnails,Id:"Editor.ThumbnailMenu")}){
                    targets[pair.Id=="Editor.PageMenu"?"Editor.Page":"Editor.Thumbnails"]=pair.Target;
                    int capturedRevision=-1,capturedSelection=-1;var context=new ContextMenu();pair.Target.ContextMenu=context;AutomationProperties.SetAutomationId(context,pair.Id);
                    context.Opened+=(_,_)=>{capturedRevision=revision;capturedSelection=selection;commands.ForEach(x=>x.Refresh());};
                    foreach(string group in new[]{"Download","Print"}){
                        var header=new MenuItem{Header=group};AutomationProperties.SetAutomationId(header,"Editor."+group+".Menu");context.Items.Add(header);
                        foreach(string scope in new[]{"Selected","All"}){
                            string id="Editor."+group+scope;
                            var command=new TestCommand(()=>capturedRevision==revision&&capturedSelection==selection&&(scope=="All"||selection>0),()=>{last=id;lastCount=scope=="All"?3:selection;});commands.Add(command);
                            var item=new MenuItem{Header=scope,Command=command};AutomationProperties.SetAutomationId(item,id);header.Items.Add(item);
                        }
                    }
                }
                window.Show();ready.SetResult(new WindowInteropHelper(window).Handle);Dispatcher.Run();
            }catch(Exception error){ready.TrySetException(error);}
        }){IsBackground=true};thread.SetApartmentState(ApartmentState.STA);thread.Start();
        try{
            var hwnd=await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));using var process=Process.GetCurrentProcess();
            var element=AutomationElement.FromHandle(hwnd);var records=new List<object>();
            var route=new OwnedEditorMenu(process,process.StartTime.ToUniversalTime().Ticks,element,records.Add,
                async target=>{string id=target.Current.AutomationId;await window!.Dispatcher.InvokeAsync(()=>{var view=targets[id];view.ContextMenu!.PlacementTarget=view;view.ContextMenu.IsOpen=true;});},
                async ()=>{await window!.Dispatcher.InvokeAsync(()=>{foreach(var view in targets.Values)view.ContextMenu!.IsOpen=false;});});
            foreach(string surface in new[]{"Page","Thumbnail"})foreach(string group in new[]{"Download","Print"})foreach(string scope in new[]{"Selected","All"}){
                await route.Invoke(surface,group,scope);
                await window!.Dispatcher.InvokeAsync(()=>{if(last!="Editor."+group+scope||lastCount!=(scope=="All"?3:1))throw new Exception("WrongScopedMenuCommand");});
            }
            foreach(string surface in new[]{"Page","Thumbnail"}){
                await window!.Dispatcher.InvokeAsync(()=>{selection=0;list!.SelectedItems.Clear();commands.ForEach(x=>x.Refresh());});
                if(route.SelectedIds().Length!=0)throw new Exception("FixtureVisualSelectionNotEmpty");
                await route.Open(surface);await route.AssertDisabled("Download","Selected");await route.AssertDisabled("Print","Selected");await route.Close();
                await window.Dispatcher.InvokeAsync(()=>{selection=1;list!.SelectedIndex=0;commands.ForEach(x=>x.Refresh());});
                foreach(string group in new[]{"Download","Print"}){
                    await route.Open(surface);var admitted=new List<AutomationElement>();
                    foreach(string scope in new[]{"Selected","All"})admitted.Add(await route.Leaf(group,scope));
                    await window.Dispatcher.InvokeAsync(()=>{revision++;commands.ForEach(x=>x.Refresh());});
                    foreach(string scope in new[]{"Selected","All"})await route.AssertDisabled(group,scope);
                    await route.Close();await route.Open(surface);
                    foreach(string scope in new[]{"Selected","All"})if(!(await route.Leaf(group,scope)).Current.IsEnabled)throw new Exception("FreshCapturedRevisionNotEnabled");
                    await route.Close();
                }
            }
            var failing=new OwnedEditorMenu(process,process.StartTime.ToUniversalTime().Ticks,element,records.Add,
                async target=>{string id=target.Current.AutomationId;await window!.Dispatcher.InvokeAsync(()=>{var view=targets[id];view.ContextMenu!.PlacementTarget=view;view.ContextMenu.IsOpen=true;});throw new ApplicationException("InjectedOpenFailureAfterPopup");},
                async ()=>{await window!.Dispatcher.InvokeAsync(()=>{foreach(var view in targets.Values)view.ContextMenu!.IsOpen=false;});throw new InvalidOperationException("InjectedPopupCleanupFailure");});
            bool failuresPreserved=false;try{await failing.Invoke("Page","Download","Selected");}catch(OwnedMenuCleanupException error){failuresPreserved=error.ToString().Contains("InjectedOpenFailureAfterPopup")&&error.ToString().Contains("InjectedPopupCleanupFailure");}
            if(!failuresPreserved)throw new Exception("PopupCleanupOverwrotePrimaryFailure");
            Console.WriteLine("PASS controlled own WPF context opening with real UIA popup/group/invoke, Selected/All, empty-selection/revision guards and primary+cleanup evidence; not physical input or product acceptance");return 0;
        }finally{
            if(window is not null){await window.Dispatcher.InvokeAsync(()=>{window.Close();Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);});}
            if(!thread.Join(2000))throw new InvalidOperationException("MenuRegressionOwnedWindowCleanupUnconfirmed");
        }
    }
    sealed class TestPage:Grid{protected override AutomationPeer OnCreateAutomationPeer()=>new FrameworkElementAutomationPeer(this);}
    sealed class TestCommand(Func<bool> can,Action execute):ICommand
    {
        public bool CanExecute(object? p)=>can();public void Execute(object? p)=>execute();
        public event EventHandler? CanExecuteChanged;internal void Refresh()=>CanExecuteChanged?.Invoke(this,EventArgs.Empty);
    }
}
