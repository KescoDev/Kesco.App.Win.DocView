using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.IO;

internal static class PhysicalGestureRegression
{
    internal static async Task<int> Run(string? tracePath=null,string? productAssembly=null)
    {
        var trace=new List<object>();var receipts=new List<GestureReceipt>();
        void Record(string kind,object value){lock(trace)trace.Add(new{Ticks=Stopwatch.GetTimestamp(),Kind=kind,Value=value});}
        string outcome="ERROR",failure="";
        var ready=new TaskCompletionSource<(Window Window,Grid Grid,Dispatcher Dispatcher)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            try{
                var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=new GridLength(180)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(5)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
                var left=new Border{Background=Brushes.LightGray};grid.Children.Add(left);
                GridSplitter splitter;
                if(productAssembly is null)splitter=new GridSplitter();
                else{
                    AssemblyLoadContext.Default.Resolving+=(_,name)=>{var path=Path.Combine(Path.GetDirectoryName(productAssembly)!,name.Name+".dll");return File.Exists(path)?AssemblyLoadContext.Default.LoadFromAssemblyPath(path):null;};
                    var assembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(productAssembly);
                    splitter=(GridSplitter)Activator.CreateInstance(assembly.GetType("DocView.Presentation.Wpf.CancelablePreviewGridSplitter",true)!,true)!;
                }
                splitter.Width=5;splitter.HorizontalAlignment=HorizontalAlignment.Stretch;splitter.VerticalAlignment=VerticalAlignment.Stretch;splitter.ShowsPreview=true;splitter.ResizeDirection=GridResizeDirection.Columns;splitter.ResizeBehavior=GridResizeBehavior.PreviousAndNext;
                Grid.SetColumn(splitter,1);grid.Children.Add(splitter);AutomationProperties.SetAutomationId(splitter,"Regression.Splitter");
                if(tracePath is not null){
                    splitter.AddHandler(UIElement.PreviewMouseMoveEvent,new MouseEventHandler((_,e)=>Record("WpfMove",new{Point=e.GetPosition(splitter),e.Timestamp,splitter.IsDragging})),true);
                    splitter.AddHandler(UIElement.PreviewMouseDownEvent,new MouseButtonEventHandler((_,e)=>Record("WpfDown",new{Point=e.GetPosition(splitter),e.Timestamp})),true);
                    splitter.AddHandler(UIElement.PreviewMouseUpEvent,new MouseButtonEventHandler((_,e)=>Record("WpfUp",new{Point=e.GetPosition(splitter),e.Timestamp})),true);
                    splitter.DragStarted+=(_,e)=>Record("DragStarted",new{e.HorizontalOffset,e.VerticalOffset});
                    splitter.DragDelta+=(_,e)=>Record("DragDelta",new{e.HorizontalChange,e.VerticalChange});
                    splitter.DragCompleted+=(_,e)=>Record("DragCompleted",new{e.HorizontalChange,e.VerticalChange,e.Canceled,Width=grid.ColumnDefinitions[0].ActualWidth});
                }
                var block=new TextBlock{Text="Does not capture",Background=Brushes.White,Focusable=true};Grid.SetColumn(block,2);grid.Children.Add(block);AutomationProperties.SetAutomationId(block,"Regression.NoCapture");
                var window=new Window{Title="Owned physical input regression",Content=grid,Left=100,Top=100,Width=750,Height=350};window.Show();window.UpdateLayout();
                if(tracePath is not null)HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).AddHook((IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)=>{if(msg is 0x200 or 0x201 or 0x202)Record("Native",new{Message=msg,X=(short)(lp.ToInt64()&65535),Y=(short)((lp.ToInt64()>>16)&65535)});return IntPtr.Zero;});
                ready.SetResult((window,grid,Dispatcher.CurrentDispatcher));Dispatcher.Run();
            }catch(Exception error){ready.TrySetException(error);}
        }){IsBackground=true};thread.SetApartmentState(ApartmentState.STA);thread.Start();
        (Window Window,Grid Grid,Dispatcher Dispatcher)? host=null;
        try{
            host=await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));var active=host.Value;var owner=Process.GetCurrentProcess();long start=owner.StartTime.ToUniversalTime().Ticks;
            var handle=active.Dispatcher.Invoke(()=>new WindowInteropHelper(active.Window).Handle);var root=AutomationElement.FromHandle(handle);
            var splitter=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Regression.Splitter"));
            double Width()=>active.Dispatcher.Invoke(()=>active.Grid.ColumnDefinitions[0].ActualWidth);
            async Task Drag(double delta,bool cancel){var b=splitter.Current.BoundingRectangle;var from=new Point(b.Left+b.Width/2,b.Top+b.Height/2);Record("Requested",new{From=from,Delta=delta,Cancel=cancel,Width=Width()});var receipt=await OwnedMouseGesture.Run(owner,start,handle,from,new Point(from.X+delta,from.Y),cancel,100,splitter);receipts.Add(receipt);await Task.Delay(75);Record("Observed",new{Width=Width()});}
            double original=Width();
            double distance=tracePath is null?60:100;
            for(int cycle=0;cycle<6;cycle++){
                await Drag(distance,false);if(Width()<original+distance-5)throw new Exception("Forward failed");
                await Drag(original-Width(),false);if(Math.Abs(Width()-original)>1)throw new Exception("Reverse failed");
                await Drag(distance,true);if(Math.Abs(Width()-original)>1)throw new Exception("Escape failed");
                await Drag(distance,false);if(Width()<original+distance-5)throw new Exception("Post-cancel failed");
                await Drag(original-Width(),false);if(Math.Abs(Width()-original)>1)throw new Exception("Post-cancel reverse failed");
            }
            var noCapture=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Regression.NoCapture"));var r=noCapture.Current.BoundingRectangle;var p=new Point(r.Left+30,r.Top+30);bool rejected=false;
            try{await OwnedMouseGesture.Run(owner,start,handle,p,new Point(p.X+20,p.Y),false,10,noCapture);}
            catch(GestureFailureException error)when(error.InnerException is SetupBlockedException){rejected=error.Receipt.Deltas==0;}
            if(!rejected)throw new Exception("Missing capture must reject before first drag delta");
            outcome="PASS";Console.WriteLine("PASS 30 actual WPF gestures: release/reverse/Escape/subsequent/reverse; no-capture negative rejected before movement. Own fixture, not product acceptance.");return 0;
        }catch(Exception error){failure=error.ToString();Console.Error.WriteLine(error);return 1;}
        finally{if(host is {} active)_=active.Dispatcher.BeginInvoke(()=>{active.Window.Close();active.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);});if(!thread.Join(2500))throw new TimeoutException("Physical fixture cleanup unconfirmed");if(tracePath is not null)File.WriteAllText(tracePath,JsonSerializer.Serialize(new{Outcome=outcome,Failure=failure,ProductAssembly=productAssembly,Frequency=Stopwatch.Frequency,Trace=trace,Receipts=receipts},new JsonSerializerOptions{WriteIndented=true}));}
    }
}
