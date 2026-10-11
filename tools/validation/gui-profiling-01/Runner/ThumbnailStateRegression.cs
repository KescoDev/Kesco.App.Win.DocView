using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class ThumbnailStateRegression
{
    internal static async Task<int> Run()
    {
        var ready=new TaskCompletionSource<(Window Window,ListBox List,Dispatcher Dispatcher)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            try{
                var list=new ListBox{ItemsSource=Enumerable.Range(0,120).Select(i=>"page-"+i).ToArray(),SelectedIndex=0};
                var style=new Style(typeof(ListBoxItem));style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,new Binding(".")));style.Setters.Add(new Setter(FrameworkElement.HeightProperty,24d));list.ItemContainerStyle=style;
                VirtualizingPanel.SetIsVirtualizing(list,true);VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
                var window=new Window{Content=list,Width=350,Height=240,Left=-10000,Top=-10000,ShowActivated=false,ShowInTaskbar=false,Title="Owned thumbnail realization regression"};
                window.Show();window.UpdateLayout();ready.SetResult((window,list,Dispatcher.CurrentDispatcher));Dispatcher.Run();
            }catch(Exception error){ready.TrySetException(error);}
        }){IsBackground=true};thread.SetApartmentState(ApartmentState.STA);thread.Start();
        (Window Window,ListBox List,Dispatcher Dispatcher)? host=null;
        try{
            host=await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));var active=host.Value;
            var client=Task.Run(()=>{
                var root=AutomationElement.FromHandle(active.Dispatcher.Invoke(()=>new WindowInteropHelper(active.Window).Handle));
                var lane=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.List))??throw new Exception("Own list provider missing");
                var before=ThumbnailStateSnapshot.Read(lane);if(!before.Known||!before.SelectedIds.SequenceEqual(new[]{"page-0"}))throw new Exception("Original virtualized selection/anchor unknown:"+before.Reason);
                bool emptyTransition=false;
                active.Dispatcher.Invoke(()=>{active.List.SelectedIndex=99;active.List.ScrollIntoView(active.List.Items[99]);active.List.UpdateLayout();active.List.SelectionChanged+=(_,_)=>{if(active.List.SelectedIndex<0)emptyTransition=true;};});
                if(lane.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"page-0")) is not null)throw new Exception("Fixture did not virtualize original item");
                before.Restore(lane);
                var deadline=System.Diagnostics.Stopwatch.StartNew();while(!before.Matches(ThumbnailStateSnapshot.Read(lane))&&deadline.ElapsedMilliseconds<2000)Thread.Sleep(40);
                if(!before.Matches(ThumbnailStateSnapshot.Read(lane)))throw new Exception("Offscreen original selection/anchor not restored");
                if(emptyTransition)throw new Exception("Restore emptied selection before replacing it; violates required-selection policy");
            });
            await client.WaitAsync(TimeSpan.FromSeconds(12));
            Console.WriteLine("PASS actual own WPF virtualized offscreen selection and anchor restoration without an empty-selection transition; regression policy, not archive GUI acceptance");return 0;
        }catch(Exception error){Console.WriteLine("FAIL thumbnail realization regression:"+error.GetType().Name+":"+error.Message);return 1;}
        finally{
            if(host is {} active)try{_ = active.Dispatcher.BeginInvoke(()=>{active.Window.Close();active.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);});}catch{}
            if(!thread.Join(2000))throw new TimeoutException("OwnRegressionWindowThreadCleanupUnconfirmed");
        }
    }
}
