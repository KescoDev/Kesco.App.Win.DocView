using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

// External host for exact source WPF menus and real shared-owner revision publication.
// Reflection constructs internal views/fixture ports only. All editing/output commands
// are driven by the external UIA runner; this host never executes a hidden command.
internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=1)return 2;
        string evidence=Path.GetFullPath(args[0]);Directory.CreateDirectory(evidence);
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var subject=new Window{Title="B exact-source menu subject",Width=1100,Height=780};
        AutomationProperties.SetAutomationId(subject,"Guard.Subject");
        app.DispatcherUnhandledException+=(_,e)=>{File.WriteAllText(Path.Combine(evidence,"dispatcher-error.txt"),e.Exception.ToString());e.Handled=true;subject.Close();};
        bool done=false;int exitCode=1;DocumentEditingHostService? host=null;DocumentEditingOwnerRegistry? registry=null;
        DocumentEditorViewModel? first=null,second=null;IAsyncDisposable? firstSurface=null,secondSurface=null;Window? peer=null;
        var calls=new List<object>();var transitions=new List<object>();bool armed=false;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(120)};
        timer.Tick+=(_,_)=>{File.WriteAllText(Path.Combine(evidence,"deadline.txt"),"Owned source proof deadline");subject.Close();};timer.Start();
        subject.Loaded+=async(_,_)=>{
            try{
                var fixtureType=typeof(DocView.Tests.DocumentEditorViewModelTests).Assembly.GetType("DocView.Tests.EditingFixture",true)!;
                object fixture=Activator.CreateInstance(fixtureType,BindingFlags.NonPublic|BindingFlags.Instance,null,[null],null)!;
                object Field(string name)=>fixtureType.GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(fixture)!;
                registry=new((DocumentEditingSessionFactory)Field("Factory"),NullLogger<DocumentEditingOwnerRegistry>.Instance);
                host=new(registry,new Discard(),NullLogger<DocumentEditingHostService>.Instance);
                var key=new DocumentEditingOwnerKey((DocumentReadContext)Field("Origin"),(DocumentImageMetadata)Field("Image"));
                first=new(await host.AcquireAsync(key,default),NullLogger<DocumentEditorViewModel>.Instance);
                second=new(await host.AcquireAsync(key,default),NullLogger<DocumentEditorViewModel>.Instance);
                var type=typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorSurface",true)!;
                var firstStatus=new TextBlock();AutomationProperties.SetAutomationId(firstStatus,"Guard.State");
                var secondStatus=new TextBlock();AutomationProperties.SetAutomationId(secondStatus,"Guard.State");
                Func<DocumentEditorViewModel,bool,CancellationToken,Task> output=(model,selected,token)=>{
                    token.ThrowIfCancellationRequested();calls.Add(new{Revision=model.State?.Graph.Revision,Selected=selected,Count=selected?model.SelectedPages.Count:model.Pages.Count(x=>x.IsIncluded)});RefreshStatus();return Task.CompletedTask;
                };
                FrameworkElement Surface(DocumentEditorViewModel model)=>(FrameworkElement)type.GetConstructors(BindingFlags.NonPublic|BindingFlags.Instance).Single().Invoke([model,NullLoggerFactory.Instance,null,null,null,output,output,output,output,null,null]);
                var view=Surface(first);firstSurface=(IAsyncDisposable)view;
                var other=Surface(second);secondSurface=(IAsyncDisposable)other;
                DockPanel Root(FrameworkElement surface,TextBlock status){var panel=new DockPanel();DockPanel.SetDock(status,Dock.Bottom);panel.Children.Add(status);panel.Children.Add(surface);return panel;}
                void RefreshStatus(){if(first is null||second is null)return;firstStatus.Text=$"{first.State?.Graph.Revision}|{first.CanEdit}|{calls.Count}";secondStatus.Text=$"{second.State?.Graph.Revision}|{second.CanEdit}|{calls.Count}";}
                first.PropertyChanged+=(_,_)=>RefreshStatus();second.PropertyChanged+=(_,_)=>RefreshStatus();
                var root=Root(view,firstStatus);
                var arm=new Button{Content="Arm next real submenu revision change"};AutomationProperties.SetAutomationId(arm,"Guard.ArmPeerMutation");
                DockPanel.SetDock(arm,Dock.Top);root.Children.Insert(0,arm);arm.Click+=(_,_)=>armed=true;
                subject.Content=root;
                await subject.Dispatcher.InvokeAsync(subject.UpdateLayout,DispatcherPriority.Loaded);
                int attached=0;
                foreach(var target in Descendants(view).OfType<FrameworkElement>().Where(x=>AutomationProperties.GetAutomationId(x) is "Editor.Page" or "Editor.Thumbnails")){
                    var menu=target.ContextMenu!;
                    foreach(var group in menu.Items.OfType<MenuItem>().Where(x=>AutomationProperties.GetAutomationId(x)=="Editor.Download.Menu")){
                        attached++;
                        group.SubmenuOpened+=(_,_)=>{
                            if(!armed)return;armed=false;
                            transitions.Add(new{Phase="BeforePeerMutation",Menu=AutomationProperties.GetAutomationId(menu),Revision=first.State?.Graph.Revision,MenuOpen=menu.IsOpen,Leaves=group.Items.OfType<MenuItem>().Select(x=>new{Id=AutomationProperties.GetAutomationId(x),x.IsEnabled}).ToArray()});
                            File.WriteAllText(Path.Combine(evidence,"native-menu-events.json"),JsonSerializer.Serialize(transitions));
                            // Invoke the actual peer's public UIA provider without a client-side
                            // focus transfer. No hidden command or direct VM Execute is used.
                            subject.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
                                var button=Descendants(other).OfType<Button>().Single(x=>AutomationProperties.GetAutomationId(x)=="Editor.FlipHorizontal");
                                var provider=(IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button)!.GetPattern(PatternInterface.Invoke)!;
                                provider.Invoke();
                            }));
                        };
                    }
                }
                if(attached!=2)throw new InvalidOperationException("ActualMenuHooksMissing:"+attached);
                peer=new Window{Title="B exact-source menu peer",Width=1000,Height=740,Left=40,Top=40,Content=Root(other,secondStatus)};AutomationProperties.SetAutomationId(peer,"Guard.Peer");peer.Show();subject.Activate();RefreshStatus();
                File.WriteAllText(Path.Combine(evidence,"host.json"),JsonSerializer.Serialize(new{ActualSourceWpf=true,SharedOwner=true,SimulatedMetadataAuthorizationAndPixels=true,Sql=false,ProductAssembly=type.Assembly.Location,ProductAssemblySha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(type.Assembly.Location)))}));
            }catch(Exception error){File.WriteAllText(Path.Combine(evidence,"host-error.txt"),error.ToString());subject.Close();}
        };
        subject.Closing+=async(_,e)=>{
            if(done)return;e.Cancel=true;timer.Stop();
            try{
                if(firstSurface is not null)await firstSurface.DisposeAsync();if(secondSurface is not null)await secondSurface.DisposeAsync();
                if(first is not null){await first.PrepareLeaveAsync(EditingLeaveReason.WindowClose,default);await first.DisposeAsync();}
                if(second is not null){await second.PrepareLeaveAsync(EditingLeaveReason.WindowClose,default);await second.DisposeAsync();}
                if(host is not null)await host.DisposeAsync();if(registry is not null)await registry.DisposeAsync();exitCode=0;
            }catch(Exception error){File.WriteAllText(Path.Combine(evidence,"cleanup-error.txt"),error.ToString());}
            finally{File.WriteAllText(Path.Combine(evidence,"output-calls.json"),JsonSerializer.Serialize(calls));File.WriteAllText(Path.Combine(evidence,"native-menu-events.json"),JsonSerializer.Serialize(transitions));done=true;peer?.Close();await subject.Dispatcher.InvokeAsync(()=>{subject.Close();app.Shutdown(exitCode);});}
        };
        app.Run(subject);return exitCode;
    }
    static IEnumerable<DependencyObject> Descendants(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var item in Descendants(VisualTreeHelper.GetChild(node,i)))yield return item;}
    sealed class Discard:IEditingDraftInteraction{public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review,CancellationToken token)=>Task.FromResult(EditingDraftChoice.Discard);}
}
