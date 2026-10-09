using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    private static int SplashRun(string directory)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var watch = Stopwatch.StartNew(); var events = new List<object>(); var checks = new List<string>();
        bool success = false; string failure = ""; uint dpi=0; StartupSplashPresenter? shutdown = null;
        _ = app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));var token=timeout.Token;
                var resource=System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/DocView.Presentation.Wpf;component/Assets/Startup/LegacyCabinet.gif"))!;
                using(resource.Stream)
                    Assert(Convert.ToHexString(SHA256.HashData(resource.Stream))=="5ADAE8BE80466D576E1D05967542110B458508F488C182328BCD4A3948E2A657","exact_embedded_legacy_gif");
                foreach(bool slow in new[] {false,true})
                {
                    var sequence=new List<string>();
                    await using var splash=new StartupSplashPresenter(app.Dispatcher,"ru",stage=>{sequence.Add(stage);events.Add(new {Scenario=slow?"slow":"fast",Stage=stage,Milliseconds=watch.Elapsed.TotalMilliseconds});});
                    await splash.PresentAsync(token); var window=splash.Window!;
                    dpi=GetDpiForWindow(new WindowInteropHelper(window).Handle);
                    Assert(splash.HasFirstPaint && window.IsVisible,"actual_first_paint_"+slow);
                    Assert(!window.Topmost && !window.ShowInTaskbar && !window.ShowActivated,"splash_never_blocks_foreign_or_error_windows");
                    var root=AutomationElement.FromHandle(new WindowInteropHelper(window).Handle);
                    Assert(root.Current.AutomationId=="Startup.Splash.Window","actual_owned_splash_hwnd");
                    var area=SystemParameters.WorkArea;
                    Assert(window.Left>=area.Left && window.Top>=area.Top && window.Left+window.ActualWidth<=area.Right+1 && window.Top+window.ActualHeight<=area.Bottom+1,"within_available_work_area");
                    foreach(var (language,caption) in new[] {("ru","Архив документов"),("en","Archive of documents"),("et","Dokumentide arhiiv")})
                    {
                        await splash.UpdateLanguageAsync(language);
                        var text=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Startup.Splash.Caption"));
                        Assert(text.Current.Name==caption,"splash_caption_"+language);
                    }
                    await splash.UpdateLanguageAsync("ru");
                    if(slow)
                    {
                        // Controlled test startup work: production presenter has no delay/minimum interval.
                        events.Add(new {Scenario="slow",Stage="SyntheticStartupBegin",Milliseconds=watch.Elapsed.TotalMilliseconds});
                        var background=Task.Run(async()=>await Task.Delay(100,token),token);
                        bool heartbeat=false;await app.Dispatcher.InvokeAsync(()=>heartbeat=true);await background;
                        Assert(heartbeat && window.IsVisible,"dispatcher_alive_during_controlled_init");
                        Capture(window,Path.Combine(directory,"legacy-splash-native"+dpi+".png"),dpi);
                    }
                    var main=new Window {Title="Synthetic ready main",Width=480,Height=240,Content=new TextBlock {Text="Owned interactive empty state"}};
                    app.MainWindow=main;var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    main.ContentRendered+=(_,_)=>ready.TrySetResult();main.Show();await ready.Task.WaitAsync(token);
                    sequence.Add("MainReady");events.Add(new {Scenario=slow?"slow":"fast",Stage="MainReady",Milliseconds=watch.Elapsed.TotalMilliseconds});
                    var close=Stopwatch.StartNew();await splash.CompleteAsync(StartupSplashCompletion.MainReady);
                    Assert(splash.Window is null && splash.ClosedCount==1 && main.IsVisible,"close_on_actual_main_content_rendered");
                    Assert(sequence.IndexOf("SplashFirstPaint")<sequence.IndexOf("MainReady") && sequence.IndexOf("MainReady")<sequence.IndexOf("SplashClosed"),"first_paint_ready_close_order");
                    Assert(close.Elapsed.TotalSeconds<1,"no_minimum_display_interval");
                    await Task.WhenAll(splash.CompleteAsync(StartupSplashCompletion.FatalError),splash.CompleteAsync(StartupSplashCompletion.Cancelled),splash.DisposeAsync().AsTask());
                    Assert(splash.ClosedCount==1 && splash.Completion==StartupSplashCompletion.MainReady,"terminal_signals_idempotent");main.Close();
                }
                foreach(var completion in new[] {StartupSplashCompletion.FatalError,StartupSplashCompletion.Cancelled,StartupSplashCompletion.Shutdown})
                {
                    await using var splash=new StartupSplashPresenter(app.Dispatcher);await splash.PresentAsync(token);
                    await Task.Run(()=>splash.CompleteAsync(completion),token);Assert(splash.ClosedCount==1 && splash.Window is null,"terminal_close_"+completion);
                }
                using(var cancelled=new CancellationTokenSource())
                {
                    cancelled.Cancel();await using var splash=new StartupSplashPresenter(app.Dispatcher);
                    try {await splash.PresentAsync(cancelled.Token);throw new InvalidOperationException("CancellationIgnored");}catch(OperationCanceledException){}
                    Assert(splash.ClosedCount==0 && splash.Window is null && splash.Completion==StartupSplashCompletion.Cancelled,"cancel_before_show_no_window");
                }
                shutdown=new StartupSplashPresenter(app.Dispatcher);await shutdown.PresentAsync(token);
                success=true;
            }
            catch(Exception error){failure=error is InvalidOperationException ? error.Message : error.GetType().Name;}
            finally{app.Shutdown();}
        });
        app.Run();
        if(shutdown is not null)
        {
            // Application.Shutdown may close Windows before Dispatcher.ShutdownStarted.
            // Both notifications must clean up; the host supplies the semantic Shutdown signal explicitly.
            events.Add(new {Scenario="application-shutdown",Stage=shutdown.Completion?.ToString(),Milliseconds=watch.Elapsed.TotalMilliseconds});
            if(shutdown.Window is not null || shutdown.ClosedCount!=1 || shutdown.Completion is not (StartupSplashCompletion.Shutdown or StartupSplashCompletion.Cancelled)){success=false;failure="DispatcherShutdownCleanup";}
            else checks.Add("actual_dispatcher_shutdown_closes_live_splash");
        }
        File.WriteAllText(Path.Combine(directory,"result.json"),JsonSerializer.Serialize(new {Success=success,FailureType=failure,Checks=checks,Events=events,
            NativeDpi=dpi,FullProductWiring=false,PublishedPackage=false,RealSqlStartup=false,FirstPaint=success,DatabaseConnections=false,DatabaseWrites=false}));
        return success?0:1;
        void Assert(bool condition,string code){if(!condition)throw new InvalidOperationException(code);checks.Add(code);}
    }
    private static void Capture(Window window,string path,uint dpi)
    {
        var content=(FrameworkElement)window.Content;
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth*dpi/96),(int)Math.Ceiling(window.ActualHeight*dpi/96),dpi,dpi,PixelFormats.Pbgra32);
        bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
    }
}
