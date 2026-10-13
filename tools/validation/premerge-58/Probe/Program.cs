using System.IO;
using System.Reflection;
using Expression = System.Linq.Expressions.Expression;
using PageRequest = DocView.Domain.PageRequest;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private static readonly BindingFlags Instance = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    private static readonly BindingFlags Static = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    private static readonly List<string> checks=[];
    private static readonly Assembly wpf=Assembly.Load("DocView.Presentation.Wpf");
    private static DocumentSessionRegistry? stampSessions;
    private static readonly StampStore stampStore = new();
    private static Window? rootOwner;
    private static WorkHistoryViewModel? signatureHistory;
    private static SimulatedDocumentContent? contentStore;
    private static Window? childOwner;
    private static CatalogBrowser? catalogBrowser;
    private static DocumentDetails? overlayDetails;
    private static readonly ArchiveCopyEvents copyEvents=new();
    private static string uncStatus="NotRun",uncReason="";
    private static object Field(object target,string name)=>target.GetType().GetField(name,Instance)!.GetValue(target)!;
    private static object? Invoke(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Instance)!.Invoke(target,args);
    private static Task Call(object target,string name,params object[] args)=>(Task)Invoke(target,name,args)!;
    private static void Check(bool condition,string name){if(!condition)throw new InvalidOperationException(name);checks.Add(name);}
    [STAThread]
    private static int Main(string[] args)
    {
        string evidence=Path.GetFullPath(args[0]);Directory.CreateDirectory(evidence);
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int code=1;string? failure=null;
        app.Startup+=async(_,_)=>
        {
            Window? main=null; IDisposable? wait=null;
            try
            {
                var waitType=wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor",true)!;
                wait=(IDisposable)Activator.CreateInstance(waitType,Instance,null,[app.Dispatcher],null)!;
                main=CreateMain();main.Show();await Wait(()=>!(bool)Field(main,"initializingWorkspace"));
                await RunMain(main,evidence);await RunCursor(waitType,evidence);await RunUnc(evidence);
                code=0;
            }
            catch(Exception error){failure=error.ToString();Console.Error.WriteLine(failure);if(main is not null)Capture(main,Path.Combine(evidence,"failure.png"));}
            finally
            {
                if(main is { IsVisible: true })
                {
                    var discard=ClickOwnedDialog("Editor.Draft.Discard");
                    Invoke(main,"RequestExit");
                    try { await Wait(()=>!main.IsVisible); } catch(Exception error) { failure??=error.ToString(); }
                    _=discard.ContinueWith(task=>{_=task.Exception;},TaskContinuationOptions.OnlyOnFaulted);
                }
                wait?.Dispose();
                if(stampSessions is not null)await stampSessions.DisposeAsync();
                if(signatureHistory is not null)await signatureHistory.DisposeAsync();
                File.WriteAllText(Path.Combine(evidence,"gui57.json"),JsonSerializer.Serialize(new{Passed=code==0,Failure=failure,Checks=checks,ActualWpf=true,
                    SyntheticArchive=true,ProductionSql=false,ProductionUnc=false,LocalUncStatus=uncStatus,LocalUncReason=uncReason,Dpi=main is null?null:(double?)VisualTreeHelper.GetDpi(main).DpiScaleX,
                    Pid=Environment.ProcessId,DatabaseActivity.ActiveCount,GlobalWait=Mouse.OverrideCursor?.ToString()},new JsonSerializerOptions{WriteIndented=true}));
                app.Shutdown(code);
            }
        };
        app.Run();return code;
    }
    private static Window CreateMain()
    {
        var archive=new SimulatedArchiveReader();var content=new SimulatedDocumentContent((_,_,_)=>Task.FromResult(true));
        contentStore=content;
        for(int id=1001;id<=1125;id++)
        {
            DocumentImageMetadata Image(int offset,string format,int days)=>new(id*10+offset,id,new DateTime(2026,10,1).AddDays(days),1,new(2026,10,1),1,0,new(2026,10,1),1,format,3,1000,null,"");
            content.Set(new(id,id*10,true,[Image(0,"TIF",0),Image(1,"PDF",2),Image(2,"TIF",1),Image(3,"PDF",0)]));
        }
        var preview=new PreviewViewModel(new DocumentContentCatalog(content,content,new Renderer(),NullLogger<DocumentContentCatalog>.Instance,overlays:new Overlay()));
        var work=new ArchiveViewModel(new(archive,NullLogger<ArchiveBrowser>.Instance),preview);
        var catalog=new SimulatedCatalogStore([],[],new Dictionary<LookupKind,IReadOnlyList<LookupEntry>>(),new CatalogPreferences(1));
        var browser=new CatalogBrowser(catalog,catalog,catalog,catalog,NullLogger<CatalogBrowser>.Instance);
        catalogBrowser=browser;
        var constructor=wpf.GetType("DocView.Presentation.Wpf.MainWindow",true)!.GetConstructors(Instance).Single();
        var parameters=constructor.GetParameters();var values=parameters.Select(p=>p.HasDefaultValue?p.DefaultValue:null).ToArray();
        void Set(string name,object value)=>values[Array.FindIndex(parameters,p=>p.Name==name)]=value;
        Set("model",work);Set("demo",true);Set("logs",new Lifetime());Set("logger",NullLogger.Instance);Set("catalog",new CatalogViewModel(browser));
        Set("copyEvents",copyEvents);
        var runtime=Activator.CreateInstance(wpf.GetType("DocView.Presentation.Wpf.DocumentEditingRuntime",true)!,Instance,null,
            [null,null,null,content,content,new Authors(),NullLoggerFactory.Instance,new DocumentFullPageCacheOptions(false),1251],null)!;
        stampSessions = new(content,content,()=>new Renderer(),NullLogger<DocumentContentCatalog>.Instance);
        Invoke(runtime,"ConfigureStampActions",stampSessions,null!,new Action<int>(_=>{}));
        Set("editingResources",runtime);
        var signatureService=new DocumentSignatureService(stampStore,NullLogger<DocumentSignatureService>.Instance);
        var workService=new WorkBatchService(archive,NullLogger<WorkBatchService>.Instance);
        var readService=new MessageReadService(archive,NullLogger<MessageReadService>.Instance);
        signatureHistory=new(new(workService,messages:readService));
        var followups=new SignaturePostCommitService(signatureService,readService,workService,NullLogger<SignaturePostCommitService>.Instance);
        Set("signaturePanelFactory",(Func<PreviewViewModel,Window,DocumentSignaturePanelViewModel>)((p,owner)=>new(p,()=>1,
            (scope,employee)=>new(signatureService,followups,new Preparation(),new Interaction(),signatureHistory,scope,employee,NullLogger<DocumentSignaturesViewModel>.Instance),
            NullLogger<DocumentSignaturePanelViewModel>.Instance,id=>Invoke(rootOwner!,"PublishDocumentMutation",id),
            refreshOverlay:scope=>Invoke(rootOwner!,"PublishSignatureOverlay",scope))));
        var factoryType=parameters.Single(p=>p.Name=="documentWindowFactory").ParameterType;
        var invoke=factoryType.GetMethod("Invoke")!;var arguments=invoke.GetParameters().Select(p=>Expression.Parameter(p.ParameterType,p.Name)).ToArray();
        Set("documentWindowFactory",Expression.Lambda(factoryType,Expression.Convert(Expression.Call(typeof(Program).GetMethod(nameof(CreateChild),Static)!,arguments),invoke.ReturnType),arguments).Compile());
        Set("lookupFactory",(Func<LookupKind,string,LookupValueFormat,bool,LookupViewModel>)((kind,text,format,multiple)=>new(browser,kind,text,format,multiple)));
        return rootOwner=(Window)constructor.Invoke(values);
    }
    private static async Task RunMain(Window main,string evidence)
    {
        var workspace=(ArchiveWorkspaceViewModel)Field(main,"workspace");var grid=(DataGrid)Field(main,"documents");
        Check(main.Icon is not null,"LegacyApplicationIconApplied");
        var right=(FrameworkElement)Field(main,"legacyRight");Check(right.Visibility==Visibility.Collapsed,"ZeroSelectionRightEmpty");
        grid.SelectedItem=workspace.Documents[0];await Wait(()=>workspace.SelectedCount==1&&((ArchiveViewModel)Field(main,"model")).Preview?.Frame is not null);
        Check(right.Visibility==Visibility.Visible,"SingleSelectionRightVisible");
        await RunOverlay(main);
        var preview=((ArchiveViewModel)Field(main,"model")).Preview!;
        await preview.RotateCommand.ExecuteAsync();Check(preview.QuarterTurns==1,"ClockwiseViewOnlyRotation");
        await preview.RotateLeftCommand.ExecuteAsync();Check(preview.QuarterTurns==0,"InverseRotationRestoresOrientation");
        var surface=Field(main,"contentSurface");var variants=(ListView)Field(surface,"variants");
        var displayed=variants.Items.Cast<DocumentVariantChoice>().ToArray();
        Check(displayed.Last().Variant.Image is null,"ElectronicTileAfterAllImages");
        Check(displayed.First().Variant.Image?.SavedAt==new DateTime(2026,10,3),"TilesUseDescendingSavedAtMainNotFirst");
        var templateType=wpf.GetType("DocView.Presentation.Wpf.VariantPresentation57",true)!;
        var mainImage=displayed.Single(choice=>choice.Variant.IsMain&&choice.Variant.Image is not null);
        Check((int)templateType.GetMethod("Icon",Static)!.Invoke(null,[mainImage])! == 1,"MainTiffGlyph");
        Check((int)templateType.GetMethod("Icon",Static)!.Invoke(null,[displayed[0]])! == 17,"OrdinaryPdfGlyph");
        int Icon(DocumentVariantChoice choice)=>(int)templateType.GetMethod("Icon",Static)!.Invoke(null,[choice])!;
        var pdfMain=new DocumentVariantChoice(displayed[0].Variant with{IsMain=true});
        Check(Icon(pdfMain)==18,"MainPdfGlyph");
        Check(Icon(displayed.Single(choice=>!choice.Variant.IsMain&&choice.Variant.Image?.Format=="TIF"))==0,"OrdinaryTiffGlyph");
        Check(Icon(displayed.Last())==8,"ElectronicGlyph");
        var missing=new DocumentVariantChoice(mainImage.Variant with{Image=mainImage.Variant.Image! with{SavedAt=default}});
        Check((string)templateType.GetMethod("Caption",Static)!.Invoke(null,[missing])! == "—","MissingSavedAtUsesNeutralCaption");
        Capture(main,Path.Combine(evidence,"single-selection.png"));
        var selectedKey=((DocumentVariantChoice)variants.SelectedItem).Variant.Key;
        main.WindowState=WindowState.Normal;main.Width=720;main.Height=530;await Task.Delay(100);main.UpdateLayout();
        Check(((DocumentVariantChoice)variants.SelectedItem).Variant.Key==selectedKey,"NarrowResizePreservesVariantIdentity");
        Capture(main,Path.Combine(evidence,"narrow-selection.png"));main.WindowState=WindowState.Maximized;
        grid.SelectedItems.Add(workspace.Documents[1]);await Wait(()=>workspace.SelectedCount==2);
        Check(right.Visibility==Visibility.Collapsed,"MultipleSelectionRightEmpty");
        grid.SelectedItems.Clear();await Wait(()=>workspace.SelectedCount==0);Check(right.Visibility==Visibility.Collapsed,"ClearedSelectionRightEmpty");
        string root=Path.Combine(evidence,"scanner");Directory.CreateDirectory(root);
        for(int i=0;i<205;i++)File.WriteAllBytes(Path.Combine(root,$"page-{i:000}.tif"),[1]);
        string child=Path.Combine(root,"child"),deep=Path.Combine(child,"deep");Directory.CreateDirectory(deep);
        File.WriteAllBytes(Path.Combine(deep,"deep.pdf"),[1]);
        workspace.ConfigureExternalNavigation([new(LegacyWorkspaceContext.Scaner,"Сканер","External.Scaner")]);
        await Wait(()=>!workspace.IsPreparingNavigation&&!workspace.IsBusy);
        await Call(main,"OpenScannerAsync",root);
        var scanner=workspace.Folders.OfType<ExternalNavigationNode>().Single(node=>node.Kind==LegacyWorkspaceContext.Scaner);
        Console.WriteLine($"Scanner caption={scanner.Caption}, complete={scanner.Complete}, node={scanner.DirectoryNode?.FullPath}, status={Field(main,"scannerEnumerationStatus")}, preparing={workspace.IsPreparingNavigation}");
        if(!scanner.Complete)
        {
            var access=new DocView.Infrastructure.ExternalDirectoryAccess(Environment.ProcessPath!);
            await new ExternalDirectoryTreeReader(access.OpenAsync,(path,error)=>Console.Error.WriteLine(path+": "+error)).ReadAsync(root,IncomingFolderKind.Scanner,CancellationToken.None);
        }
        Check(scanner.Caption=="Сканер"&&scanner.Complete,"ScannerActualRootComplete");
        Check(workspace.Folders.OfType<LocalFileNavigationNode>().All(node=>node.FullPath!=root),"NoDuplicateScannerUncRoot");
        Check(scanner.Children.Single().Children.Single().Files.Count==1,"NestedMetadataEagerWithoutExpansion");
        var fileGrid=(DataGrid)Field(main,"externalFileList");Check(fileGrid.Items.Count==205,"All205ScannerFilesWithoutScroll");
        Check(fileGrid.Columns.Count==grid.Columns.Count&&ReferenceEquals(fileGrid.RowStyle,grid.RowStyle),"CommonMainListStyleAndSemanticColumns");
        Check(((TextBlock)Field(main,"externalFolderStatus")).Text=="Сканер","ScannerRootPathNotExposedAsCaption");
        var childNode=scanner.Children.Single();await Call(main,"RefreshExternalDirectoryAsync");Check(ReferenceEquals(childNode,scanner.Children.Single()),"RefreshPreservesDirectoryIdentity");
        string added=Path.Combine(deep,"new.pdf");File.WriteAllBytes(added,[1]);
        await Wait(()=>scanner.Children.Single().Children.Single().Files.Count==2);
        Check(ReferenceEquals(childNode,scanner.Children.Single()),"UnselectedDeepWatcherPreservesTreeIdentity");
        File.Delete(added);await Wait(()=>scanner.Children.Single().Children.Single().Files.Count==1);
        Check(scanner.Complete,"DeletedDeepFileRefreshLeavesCompleteTree");
        Capture(main,Path.Combine(evidence,"scanner-complete.png"));
        for(int i=0;i<3;i++)
        {
            main.Close();Check(main.WindowState==WindowState.Minimized&&!(bool)Field(main,"closing"),"MainXMinimizesCycle"+i);
            Invoke(Field(main,"trayIcon"),"Restore");Check(main.IsVisible&&main.WindowState!=WindowState.Minimized,"TrayRestoresSameMainCycle"+i);
        }
        string editable=Path.Combine(evidence,"editable.tif");
        var encoder=new TiffBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32,24,96,96,PixelFormats.Bgra32,null,Enumerable.Repeat((byte)255,32*24*4).ToArray(),32*4)));
        using(var file=File.Create(editable))encoder.Save(file);
        await Call(main,"OpenExternalFileAsync",editable,CancellationToken.None);
        var editor=(DocumentEditorViewModel)Field(main,"externalEditor");await Wait(()=>editor.CanEdit&&editor.Frame is not null);
        await editor.RotateClockwiseCommand.ExecuteAsync();Check(editor.IsDirty,"OwnedLocalEditorDirtyBeforeExit");
        await RunDirtyOverlayGuard(main,editor);
        var cancel=ClickOwnedDialog("Editor.Draft.Cancel");Invoke(main,"RequestExit");await cancel;await Wait(()=>!(bool)Field(main,"closing"));
        Check(main.IsVisible&&editor.IsDirty,"ExplicitExitCancelRetainsWorkingDirtyEditor");
        main.Close();Check(main.WindowState==WindowState.Minimized,"XAfterCancelledExitStillMinimizes");Invoke(Field(main,"trayIcon"),"Restore");
        var discard=ClickOwnedDialog("Editor.Draft.Discard");Invoke(main,"RequestExit");await discard;await Wait(()=>!main.IsVisible);
        Check(DatabaseActivity.ActiveCount==0,"ExplicitExitDiscardsOwnedDraftAndDrains");
    }
    private static async Task ClickOwnedDialog(string id)
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while(true)
        {
            var button=System.Windows.Application.Current.Windows.Cast<Window>().SelectMany(Visuals).OfType<Button>().FirstOrDefault(value=>AutomationProperties.GetAutomationId(value)==id);
            if(button is not null){if(button.Command is { } command)command.Execute(button.CommandParameter);else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return;}
            await Task.Delay(20,limit.Token);
        }
    }
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in Visuals(VisualTreeHelper.GetChild(root,i)))yield return child;
    }
    private static async Task RunCursor(Type waitType,string evidence)
    {
        var first=new Border{Width=120,Height=80,Background=Brushes.White};var second=new Border{Width=120,Height=80,Background=Brushes.White};
        var wrap=new StackPanel{Orientation=Orientation.Horizontal};wrap.Children.Add(first);wrap.Children.Add(second);
        var window=new Window{Content=wrap,Width=300,Height=160,Title="A57 panel ownership probe"};window.Show();
        object Register(FrameworkElement target)=>waitType.GetMethod("RegisterPanel",Static)!.Invoke(null,[target,"Fixture"] )!;
        var a=Register(first);var b=Register(second);
        bool duplicate=false;try { Register(first); } catch(TargetInvocationException error) when(error.InnerException is InvalidOperationException) { duplicate=true; }
        Check(duplicate,"DuplicatePanelRegistrationRejected");
        var nested=new Grid();first.Child=nested;
        Check((Guid?)waitType.GetMethod("FindPanel",Static)!.Invoke(null,[nested])==(Guid)a.GetType().GetProperty("Identity",Instance)!.GetValue(a)!,"NativeProjectionFindsActualParentPanel");
        Guid Identity(object panel)=>(Guid)panel.GetType().GetProperty("Identity",Instance)!.GetValue(panel)!;
        IDisposable x,y,z;using(DatabaseActivity.RoutePanel(Identity(a)))x=await DatabaseActivity.EnterAsync();
        Check(first.Cursor==Cursors.Wait&&second.Cursor is null&&Mouse.OverrideCursor is null,"WaitOnlyOverOwningPanel");
        using(DatabaseActivity.RoutePanel(Identity(a)))y=await DatabaseActivity.EnterAsync();
        using(DatabaseActivity.RoutePanel(Identity(b)))z=await DatabaseActivity.EnterAsync();
        Invoke(a,"SetLoading",true);Invoke(a,"SetLoading",false);
        Check(first.Cursor==Cursors.Wait,"UiBusyFalseCannotReleaseActualSqlLease");
        x.Dispose();await Task.Delay(50);Check(first.Cursor==Cursors.Wait&&second.Cursor==Cursors.Wait,"NestedAndParallelPanelsRetainWait");
        y.Dispose();await Task.Delay(50);Check(first.Cursor is null&&second.Cursor==Cursors.Wait,"OldCompletionCannotClearAnotherPanel");
        z.Dispose();await Task.Delay(50);Check(first.Cursor is null&&second.Cursor is null,"ActualSqlCleanupReleasesBothPanels");
        using(var background=await DatabaseActivity.EnterAsync())Check(first.Cursor is null&&second.Cursor is null,"UnroutedBackgroundSqlLeavesPanelsIdle");
        await Task.Delay(50);Check(DatabaseActivity.ActiveCount==0,"SqlCountsReturnToZero");
        Capture(window,Path.Combine(evidence,"panel-idle.png"));((IDisposable)a).Dispose();((IDisposable)b).Dispose();window.Close();
    }
    private static async Task RunUnc(string evidence)
    {
        string local=Path.Combine(evidence,"scanner");string volume=Path.GetPathRoot(local)!;
        string unc="\\\\localhost\\"+volume[0]+"$\\"+local[volume.Length..];
        string executable=Path.GetFullPath("src/DocView.Presentation.Wpf/bin/tiff/Managed/Release/net10.0-windows/DocView.exe");
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            if(!File.Exists(executable)){uncStatus="Blocked";uncReason="Built product apphost missing";return;}
            var access=new DocView.Infrastructure.ExternalDirectoryAccess(executable);
            var snapshot=await new ExternalDirectoryTreeReader(access.OpenAsync,(_,error)=>uncReason=error is DeliveryRefusalException refusal ? refusal.Issue.ToString() : error.GetType().Name).ReadAsync(unc,IncomingFolderKind.Scanner,deadline.Token);
            if(!snapshot.Complete){uncStatus="Blocked";return;}
            Check(snapshot.Directories.Sum(row=>row.Files.Length)==206,"ActualLocalUncThroughOwnedProductWorker");
            uncStatus="ReadPassedWatchPending";
            await using var source=await access.OpenScannerWatchAsync(unc,deadline.Token);
            await using var changes=source.ChangesAsync(deadline.Token).GetAsyncEnumerator();
            var notification=changes.MoveNextAsync().AsTask();
            await Task.Delay(500,deadline.Token);
            string added=Path.Combine(local,"child","deep","unc-added.tif");File.WriteAllBytes(added,[1]);
            try
            {
                Check(await notification.WaitAsync(deadline.Token),"ActualLocalUncRecursiveWatcherDeliversEvent");
                Check(changes.Current.RelativeName?.Contains("deep",StringComparison.OrdinalIgnoreCase)==true,"UncWatcherPreservesChangedSubtreeIdentity");
                uncStatus="Passed";
            }
            finally {File.Delete(added);}
        }
        catch(Exception error) when(error is OperationCanceledException or DeliveryRefusalException or IOException or UnauthorizedAccessException)
        {uncStatus="Blocked";uncReason=error.GetType().Name;}
    }
    private static async Task Wait(Func<bool> ready)
    { using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(25));while(!ready())await Task.Delay(20,limit.Token); }
    private static void Capture(Window window,string path)
    {
        window.UpdateLayout();if(window.ActualWidth<=0||window.ActualHeight<=0)return;
        var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
    }
    private static async Task RunOverlay(Window main)
    {
        overlayDetails=((ArchiveWorkspaceViewModel)Field(main,"workspace")).Details;
        var surface=Field(main,"contentSurface"); var preview=((ArchiveViewModel)Field(main,"model")).Preview!;
        var pane=Field(surface,"signatures"); var panel=(DocumentSignaturePanelViewModel)Field(pane,"viewModel");
        panel.SetVisible(true); await Wait(()=>panel.Active?.Snapshot is not null);
        await preview.GoToPageAsync("2"); preview.CaptureScroll(new(.2,.3));
        await preview.LoadThumbnailsAsync([0,1,2]);
        var thumbnails=preview.Thumbnails!; var frames=thumbnails.Visible.Select(x=>x.Frame).ToArray(); long decodes=thumbnails.DecodeCount,loads=thumbnails.ImageLoadCount;
        int page=preview.PageIndex,resolution=preview.Resolution; var mode=preview.DisplayMode;
        long before=preview.OverlayRevision;
        var signatures=panel.Active!; await signatures.RemoveCommand.ExecuteAsync(71);
        await Wait(()=>preview.OverlayRevision>before);
        Check(stampStore.Removes==1&&signatures.LastReceipt?.Outcome==DocumentSignatureOutcome.Committed,"ConfirmedRemoveFactoryQueueActualMainDisplay");
        Check(preview.Frame!.Pixels[0]==0,"CommittedStampRemovedFromComposedFullPage");
        Check(preview.PageIndex==page&&preview.Resolution==resolution&&preview.DisplayMode==mode,"OverlayPreservesPageResolutionDisplayMode");
        Check(ReferenceEquals(thumbnails,preview.Thumbnails)&&decodes==thumbnails.DecodeCount&&loads==thumbnails.ImageLoadCount&&frames.Zip(thumbnails.Visible).All(p=>ReferenceEquals(p.First,p.Second.Frame)),"PureOverlayKeepsBaseThumbnailIdentityAndDecodeCounts");
        await Wait(()=>panel.Active?.Snapshot is {Rows.Length:0});
        Check(stampStore.Removes==1,"SignatureRowsReloadWithoutRepeatingRemove");
        var scope=new DocumentSignatureScope(preview.ContentContext!,preview.ContentDocumentId,preview.SelectedImage!.ImageId);
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Renderer.BeforeRender=async token=>{entered.TrySetResult();await release.Task.WaitAsync(token);};
        var loading=preview.GoToPageAsync("3");await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));before=preview.OverlayRevision;
        Invoke(main,"PublishSignatureOverlay",scope);await Task.Delay(120);
        Check(preview.OverlayRevision==before,"BusyFullPageRetainsDeferredOverlayReceipt");
        Renderer.BeforeRender=null;release.TrySetResult();await loading;await Wait(()=>preview.OverlayRevision>before);
        Check(preview.PageIndex==2&&stampStore.Removes==1,"BusyFullPageCompletionReplaysOverlayWithoutRepeatMutation");
        Overlay.FailNext=true;before=preview.OverlayRevision;Invoke(main,"PublishSignatureOverlay",scope);
        await Wait(()=>preview.Frame is null&&!preview.IsBusy);
        Check(preview.OverlayRevision==before&&stampStore.Removes==1,"PostCommitRenderErrorDoesNotRepeatRemoveOrClaimPublication");
        Invoke(main,"PublishSignatureOverlay",scope);await Wait(()=>preview.Frame is not null&&preview.OverlayRevision>before);
        Check(stampStore.Removes==1,"ExplicitRetryRefreshesCommittedPixelsOnly");
        var notifications=(NotificationCoordinator)Field(main,"notifications");
        await RunStandalonePanels(main);
        await RunWorkflowInitialization(main);
        await RunNativeWorkflows(main);
        entered=new(TaskCreationOptions.RunContinuationsAsynchronously);release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        Overlay.BeforeCompose=async _=>{entered.TrySetResult();await release.Task;};
        before=preview.OverlayRevision;Invoke(main,"PublishSignatureOverlay",scope);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));preview.Clear();Overlay.BeforeCompose=null;release.TrySetResult();
        await Wait(()=>!(bool)Field(main,"applyingOverlays"));
        Check(preview.Frame is null&&preview.OverlayRevision==before,"LateQueuedOverlayCannotPublishAfterSourceClear");
        await preview.SelectContextAsync(scope.Origin,overlayDetails!);await Wait(()=>!preview.IsBusy);
        using var fullHint=copyEvents.Subscribe(scope.Origin,scope.DocumentId+100000,scope.ImageId!.Value);
        using var fullHintLimit=new CancellationTokenSource(TimeSpan.FromSeconds(5));var fullObserved=fullHint.WaitAsync(fullHintLimit.Token);
        before=preview.OverlayRevision;notifications.SetAvailability(true,true);
        Invoke(main,"PublishSignatureOverlay",scope);Invoke(main,"PublishDocumentMutation",scope.DocumentId);
        notifications.SetAvailability(true,false);await Wait(()=>preview.OverlayRevision>before&&!preview.IsBusy);
        await fullObserved;
        Check(true,"MixedFullInvalidationStillRunsFullReconciliationRoute");
        // Force the queue's explicit full-reconcile coalescing while the main view is unavailable.
        main.WindowState=WindowState.Minimized; await Task.Delay(60); before=preview.OverlayRevision;
        Invoke(main,"PublishSignatureOverlay",scope); notifications.RequestReconciliation(); await Task.Delay(100);
        Check(preview.OverlayRevision==before,"InactiveOverlayDeferred");
        Invoke(Field(main,"trayIcon"),"Restore"); main.Activate(); await Wait(()=>preview.OverlayRevision>before);
        Check(stampStore.Removes==1,"FullQueueCoalescingRetainsCommittedOverlayReceipt");
        before=preview.OverlayRevision; Invoke(main,"PublishSignatureOverlay",scope with{ImageId=scope.ImageId+999}); await Task.Delay(150);
        Check(preview.OverlayRevision==before,"OtherImageOverlayDoesNotRefreshCurrentImage");
        var childContext=new DocumentNodeContext(scope.DocumentId);
        await Call(main,"OpenDocumentAsync",childContext,scope.DocumentId,CancellationToken.None);
        var child=childOwner!;var childPreview=((DocumentWindowViewModel)Field(child,"controller")).Preview;
        await Wait(()=>childPreview.Frame is not null);child.Activate();before=childPreview.OverlayRevision;
        Invoke(main,"PublishSignatureOverlay",scope);await Wait(()=>childPreview.OverlayRevision>before);
        Check(childPreview.ContentContext==childContext&&childPreview.Frame!.Pixels[0]==0,"SeparateWindowOverlayUsesOwnCurrentOrigin");
        await Call(child,"CloseOwnedAsync");main.Activate();
        await RunPickerOverlay(main,scope);
    }
    private static async Task RunPickerOverlay(Window main,DocumentSignatureScope mutation)
    {
        var details=((ArchiveWorkspaceViewModel)Field(main,"workspace")).Details!;
        var results=new SearchResultsBrowser(new PickerReader(details),NullLogger<SearchResultsBrowser>.Instance);
        var query=new FoundCriteriaSearch([],FoundSearchMode.Replace,true);
        var controller=new SearchDocumentPickerViewModel(results,1,query);
        var preview=new PreviewViewModel(new DocumentContentCatalog(contentStore!,contentStore!,new Renderer(),NullLogger<DocumentContentCatalog>.Instance,overlays:new Overlay()));
        var surface=new SearchDocumentPickerSurface(catalogBrowser!,results,preview);
        var ctor=wpf.GetType("DocView.Presentation.Wpf.SearchDocumentPickerWindow",true)!.GetConstructors(Instance).Single();
        var values=ctor.GetParameters().Select(p=>p.HasDefaultValue?p.DefaultValue:null).ToArray();values[0]=controller;values[1]=surface;values[2]="Fixture";
        var picker=(Window)ctor.Invoke(values);picker.Owner=main;
        var registration=(IAsyncDisposable)Invoke(main,"RegisterDocumentPicker",picker,surface)!;
        Invoke(picker,"AttachNotifications",registration);picker.Show();await Wait(()=>controller.Loaded);
        ((DataGrid)Field(picker,"documents")).SelectedItem=controller.Documents.Single();
        await Wait(()=>!surface.IsLoading&&preview.Frame is not null);picker.Activate();
        await Wait(()=>preview.Thumbnails is {IsBusy:false,Visible.Count:>0} ready&&ready.Visible.All(x=>x.Frame is not null));await Task.Delay(100);
        var thumbnails=preview.Thumbnails!;long decodes=thumbnails.DecodeCount;var frames=thumbnails.Visible.ToDictionary(x=>x.PageIndex,x=>x.Frame);
        long before=preview.OverlayRevision;Invoke(main,"PublishSignatureOverlay",mutation);await Wait(()=>preview.OverlayRevision>before);
        Check(preview.ContentContext==controller.Context&&preview.Frame!.Pixels[0]==0,"OpenSearchPickerOverlayUsesOwnQueryOrigin");
        Check(ReferenceEquals(thumbnails,preview.Thumbnails)&&decodes==thumbnails.DecodeCount&&thumbnails.Visible.All(x=>frames.TryGetValue(x.PageIndex,out var beforeFrame)&&ReferenceEquals(beforeFrame,x.Frame)),"PickerOverlayKeepsBaseThumbnailFrames");
        await Call(picker,"CloseOwnedAsync");main.Activate();
    }
    private sealed class PickerReader(DocumentDetails details):ISearchResultsReader
    {
        public Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context,PageRequest page,CancellationToken token)=>Task.FromResult(new FoundDocumentPage([new(details.DocumentId,details.Title,details.TypeName,details.Number,details.DocumentDate)],false));
        public Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context,int id,CancellationToken token)=>Task.FromResult<DocumentDetails?>(id==details.DocumentId?details:null);
        public Task<SavedQueryPage> ReadQueriesAsync(int employee,PageRequest page,CancellationToken token)=>Task.FromResult(new SavedQueryPage([],false));
        public Task<SavedQuerySnapshot?> ReadQueryAsync(int employee,int id,CancellationToken token)=>Task.FromResult<SavedQuerySnapshot?>(null);
    }
    // Fixture bridge binds a real private local draft to the synthetic archive preview solely to exercise
    // its existing leave API. It grants no signing/save authority and never reads the protected host.
    private static async Task RunDirtyOverlayGuard(Window main,DocumentEditorViewModel localEditor)
    {
        var preview=((ArchiveViewModel)Field(main,"model")).Preview!;
        await preview.SelectContextAsync(new DocumentNodeContext(overlayDetails!.DocumentId),overlayDetails);
        var surface=Field(main,"contentSurface");var pane=(DocumentEditorPaneViewModel)surface.GetType().GetProperty("InlineEditor",Instance)!.GetValue(surface)!;
        var actual=(IEditorViewLifetime)Field(localEditor,"view");
        var bridge=new DraftBridge(actual,new(preview.ContentContext!,preview.SelectedImage!));
        var editor=new DocumentEditorViewModel(bridge,NullLogger<DocumentEditorViewModel>.Instance);
        await Wait(()=>editor.IsDirty&&!editor.IsBusy);
        pane.GetType().GetProperty("Editor")!.SetValue(pane,editor);Invoke(pane,"Changed");
        try
        {
            var scope=new DocumentSignatureScope(preview.ContentContext!,preview.ContentDocumentId,preview.SelectedImage!.ImageId);
            long before=preview.OverlayRevision;var frame=preview.Frame;
            var cancel=ClickOwnedDialog("Editor.Draft.Cancel");Invoke(main,"PublishSignatureOverlay",scope);await cancel;
            await Wait(()=>!pane.IsBusy&&!(bool)Field(editor,"resolving"));
            Check(editor.IsDirty&&ReferenceEquals(pane.Editor,editor)&&preview.OverlayRevision==before&&ReferenceEquals(frame,preview.Frame),"DirtyInlineCancelKeepsDraftAndFullFrameForCommittedReceipt");
            Invoke(main,"PublishSignatureOverlay",scope);await Task.Delay(120);
            Check(!System.Windows.Application.Current.Windows.Cast<Window>().Any(w=>Visuals(w).OfType<Button>().Any(b=>AutomationProperties.GetAutomationId(b)=="Editor.Draft.Cancel")),"SameDeclinedDraftDoesNotRepromptOrRepeatMutation");
            Check(stampStore.Removes==1,"DirtyOverlayDeferralNeverRepeatsConfirmedRemove");
        }
        finally
        {
            if (pane.IsBusy)
            {
                foreach(var prompt in System.Windows.Application.Current.Windows.Cast<Window>().Where(w=>AutomationProperties.GetAutomationId(w)=="Editor.Draft.Window").ToArray())prompt.Close();
                await Wait(()=>!pane.IsBusy);
            }
            await Call(surface,"DrainEmbeddedEditorAsync",editor);
            pane.GetType().GetProperty("Editor")!.SetValue(pane,null);Invoke(pane,"Changed");bridge.Released=true;await editor.DisposeAsync();preview.Clear();
        }
    }
    private sealed class DraftBridge:IEditorViewLifetime
    {
        private readonly IEditorViewLifetime actual;
        public DraftBridge(IEditorViewLifetime actual,DocumentEditingOwnerKey key)
        {this.actual=actual;ArchiveKey=key;Subscription=((LocalDocumentEditingOwner)actual.DraftOwner).Subscribe();}
        public IDocumentEditingDraftOwner DraftOwner=>actual.DraftOwner;
        public DocumentEditingSubscription Subscription{get;}
        public DocumentEditingOwnerKey? ArchiveKey{get;}
        public AcquiredFaxDocumentSaveSource? Acquisition=>null;
        internal bool Released;
        public bool IsReleased=>Released;
        public Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason,CancellationToken token)=>actual.PrepareLeaveAsync(reason,token);
        public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token)=>throw new NotSupportedException("No signing rights in draft fixture bridge");
        public ValueTask DisposeAsync()=>Subscription.DisposeAsync();
    }
    private static Window CreateChild(DocumentReadContext context,int id,Action<DatabaseNotification> publish)
    {
        var catalog=new DocumentContentCatalog(contentStore!,contentStore!,new Renderer(),NullLogger<DocumentContentCatalog>.Instance,overlays:new Overlay());
        var controller=new DocumentWindowViewModel(context,id,new(catalog),(_,_,_)=>Task.FromResult(((ArchiveWorkspaceViewModel)Field(rootOwner!,"workspace")).Details));
        var ctor=wpf.GetType("DocView.Presentation.Wpf.DocumentWindow",true)!.GetConstructors(Instance).Single();
        var values=ctor.GetParameters().Select(p=>p.HasDefaultValue?p.DefaultValue:null).ToArray();
        values[0]=controller;values[3]=NullLogger.Instance;
        return childOwner=(Window)ctor.Invoke(values);
    }
    private static async Task RunStandalonePanels(Window main)
    {
        var waitType=wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor",true)!;
        ContentControl? web=null;var display=new FakeDisplay();
        var ctor=wpf.GetType("DocView.Presentation.Wpf.ElectronicFormWorkflowWindow",true)!.GetConstructors(Instance).Single();
        Func<int,CancellationToken,Task> noAction=(_,_)=>Task.CompletedTask;
        var standalone=(Window)ctor.Invoke([new HashSet<string>(),NullLogger.Instance,false,null,null,noAction,noAction,
            (Func<ContentControl,IElectronicFormDisplay>)(panel=>{web=panel;return display;})]);
        standalone.Owner=main;standalone.Show();
        var surface=Field(main,"contentSurface");var mainPanel=Field(surface,"viewerWait");
        Guid Identity(object panel)=>(Guid)panel.GetType().GetProperty("Identity",Instance)!.GetValue(panel)!;
        IDisposable mainSql;using(DatabaseActivity.RoutePanel(Identity(mainPanel)))mainSql=await DatabaseActivity.EnterAsync();
        IDisposable formSql;using(DatabaseActivity.RoutePanel(Identity(Field(standalone,"browserWait"))))formSql=await DatabaseActivity.EnterAsync();
        var pageLease=await (Task<IDisposable>)waitType.GetMethod("EnterPanelLoadingAsync",Static)!.Invoke(null,[web!])!;
        Check(web!.Cursor==Cursors.Wait&&((FrameworkElement)Field(standalone,"choices")).Cursor is null,"StandaloneFormRegisteredBeforeDisplayAndListIndependent");
        pageLease.Dispose();await Call(standalone,"ShowEditorAsync",new Uri("https://fixture.invalid/form"),CancellationToken.None);
        Check(web.Cursor==Cursors.Wait,"StandaloneLoadedDoesNotClearActiveSqlCleanup");
        formSql.Dispose();await Task.Delay(50);
        Check(web.Cursor is null&&((FrameworkElement)Field(surface,"scroll")).Cursor==Cursors.Wait,"StandaloneCleanupCannotClearMainPanelWait");
        mainSql.Dispose();await Task.Delay(50);await Call(standalone,"CloseOwnedAsync");main.Activate();
        Check((Guid?)waitType.GetMethod("FindPanel",Static)!.Invoke(null,[web]) is null,"StandaloneRegistrationReleasedAfterOwnedDrain");
    }
    private sealed class FakeDisplay:IElectronicFormDisplay
    {
        public event Action<ElectronicFormDisplayState>? StateChanged;
        internal Action? Showing;
        public Task ShowAsync(Uri uri,CancellationToken token){token.ThrowIfCancellationRequested();Showing?.Invoke();StateChanged?.Invoke(ElectronicFormDisplayState.Loaded);return Task.CompletedTask;}
        public Task ClearAsync(CancellationToken token)=>Task.CompletedTask;
    }
    private static async Task RunWorkflowInitialization(Window main)
    {
        foreach(bool child in new[]{false,true})
        {
            var reader=new WorkflowReader();
            var service=new ElectronicFormCreationService(reader,new DocumentPropertyService(new WorkflowProperties(),NullLogger<DocumentPropertyService>.Instance),new WorkflowPolicy(),NullLogger<ElectronicFormCreationService>.Instance);
            ElectronicFormCreationViewModel? model=null;ContentControl? web=null;var display=new FakeDisplay();
            var ctor=wpf.GetType("DocView.Presentation.Wpf.ElectronicFormWorkflowWindow",true)!.GetConstructors(Instance).Single();
            Func<int,CancellationToken,Task> noAction=(_,_)=>Task.CompletedTask;
            var window=(Window)ctor.Invoke([new HashSet<string>(),NullLogger.Instance,child,null,
                (Func<IElectronicFormCreationInteraction,ElectronicFormCreationViewModel>)(interaction=>model=new(service,interaction,null,!child,child?new DocumentLinkScope(new DocumentNodeContext(1001),1001):null,new HashSet<string>(),NullLogger<ElectronicFormCreationViewModel>.Instance)),
                noAction,noAction,(Func<ContentControl,IElectronicFormDisplay>)(panel=>{web=panel;return display;})]);
            window.Owner=main;
            Guid Identity(object panel)=>(Guid)panel.GetType().GetProperty("Identity",Instance)!.GetValue(panel)!;
            Guid list=Identity(Field(window,"listWait")),browser=Identity(Field(window,"browserWait"));
            window.Show();await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Check(reader.FirstOwner==list&&((FrameworkElement)Field(window,"choices")).Cursor==Cursors.Wait&&web!.Cursor is null,(child?"Child":"Main")+"ActualWorkflowInitialSqlWaitsOnlyChooserPanel");
            reader.Release.TrySetResult();await (Task)Field(window,"initial");await Task.Delay(30);
            Check(model!.LastRouteResult.State==ElectronicFormRouteState.ChoiceRequired&&((FrameworkElement)Field(window,"choices")).Cursor is null,(child?"Child":"Main")+"ActualWorkflowInitialReaderCleanupReleasesChooser");
            display.Showing=()=>Check(DatabaseActivity.CurrentPanelOwner==browser,(child?"Child":"Main")+"ActualWorkflowShowUsesRegisteredBrowserRole");
            if(child){model.SelectedContractId=21;await model.OpenChildCommand.ExecuteAsync();}
            else {model.SelectedTypeId=10;await model.OpenNewCommand.ExecuteAsync();}
            Check(model.State==ElectronicFormCreationState.EditorOpened,(child?"Child":"Main")+"ActualWorkflowPreparesAndOpensOwnedDisplay");
            if(child)Check(reader.ContractOwners.All(id=>id==list),"ChildContractDiscoveryAndReauthorizationStayOnChooser");
            else Check(reader.TypeOwners.All(id=>id==browser),"MainTypePreparationUsesBrowserPanel");
            await Call(window,"CloseOwnedAsync");main.Activate();
        }
    }
    private sealed class WorkflowReader:IElectronicFormCreationReader
    {
        internal readonly TaskCompletionSource Entered=new(TaskCreationOptions.RunContinuationsAsynchronously),Release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Guid? FirstOwner;
        internal readonly List<Guid?> ContractOwners=[],TypeOwners=[];
        private bool held;
        private async Task Observe(bool contracts,CancellationToken token)
        {
            if(contracts)ContractOwners.Add(DatabaseActivity.CurrentPanelOwner);else TypeOwners.Add(DatabaseActivity.CurrentPanelOwner);
            using var sql=await DatabaseActivity.EnterAsync();
            if(!held){held=true;FirstOwner=DatabaseActivity.CurrentPanelOwner;Entered.TrySetResult();await Release.Task.WaitAsync(token);}
        }
        public async Task<ElectronicFormTypePage?> ReadTypesAsync(int? person,PageRequest page,CancellationToken token)
        {using var sql=await DatabaseActivity.EnterAsync();FirstOwner=DatabaseActivity.CurrentPanelOwner;held=true;Entered.TrySetResult();await Release.Task.WaitAsync(token);return new([new(10,"Fixture","https://fixture.invalid/form",false,1)],false);}
        public async Task<ElectronicFormType?> ReadTypeAsync(int id,int? person,CancellationToken token){await Observe(false,token);return new(10,"Fixture","https://fixture.invalid/form",false,1);}
        public async Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context,int id,PageRequest page,CancellationToken token){await Observe(true,token);return new([new(21,"Contract A"),new(22,"Contract B")],false,"https://fixture.invalid/form");}
        public async Task<ElectronicFormContract?> ReadContractAsync(DocumentReadContext context,int id,int contract,CancellationToken token){await Observe(true,token);return new(contract,"Contract A");}
    }
    private sealed class WorkflowPolicy(Uri? address=null):IElectronicFormCreationPolicy
    {public Uri Resolve(NewElectronicFormNavigation navigation)=>address??new("https://fixture.invalid/form");public Uri Resolve(ChildElectronicFormNavigation navigation)=>address??new("https://fixture.invalid/form");}
    private static async Task RunNativeWorkflows(Window main)
    {
        foreach(bool child in new[]{false,true})
        {
            await using var server=new NativePageServer();var origins=new HashSet<string>{DocView.Browser.Contracts.BrowserOrigins.Origin(server.Address)};
            var routing=BrowserCompatibilityConfiguration.Parse(origins.Single()+"=Legacy",origins);
            var reader=new WorkflowReader();reader.Release.TrySetResult();ElectronicFormCreationViewModel? model=null;ContentControl? web=null;
            var service=new ElectronicFormCreationService(reader,new DocumentPropertyService(new WorkflowProperties(),NullLogger<DocumentPropertyService>.Instance),new WorkflowPolicy(server.Address),NullLogger<ElectronicFormCreationService>.Instance);
            var displayCtor=wpf.GetType("DocView.Presentation.Wpf.ElectronicFormDisplay",true)!.GetConstructors(Instance).Single();
            var windowCtor=wpf.GetType("DocView.Presentation.Wpf.ElectronicFormWorkflowWindow",true)!.GetConstructors(Instance).Single();
            Func<int,CancellationToken,Task> noAction=(_,_)=>Task.CompletedTask;
            var window=(Window)windowCtor.Invoke([origins,NullLogger.Instance,child,null,
                (Func<IElectronicFormCreationInteraction,ElectronicFormCreationViewModel>)(interaction=>model=new(service,interaction,null,!child,child?new DocumentLinkScope(new DocumentNodeContext(1001),1001):null,origins,NullLogger<ElectronicFormCreationViewModel>.Instance)),
                noAction,noAction,(Func<ContentControl,IElectronicFormDisplay>)(panel=>{web=panel;return (IElectronicFormDisplay)displayCtor.Invoke([panel,Path.Combine(AppContext.BaseDirectory,"BrowserHost","DocView.Browser.Host.exe"),origins,NullLogger.Instance,routing]);})]);
            window.Owner=main;window.Show();await (Task)Field(window,"initial");
            try
            {
                Task open;if(child){model!.SelectedContractId=21;open=model.OpenChildCommand.ExecuteAsync();}else{model!.SelectedTypeId=10;open=model.OpenNewCommand.ExecuteAsync();}
                await server.Requested.Task.WaitAsync(TimeSpan.FromSeconds(20));
                Check(web!.Cursor==Cursors.Wait&&((FrameworkElement)Field(main,"documents")).Cursor is null&&Mouse.OverrideCursor is null,(child?"Child":"Main")+"NativeWorkflowWaitsOnlyBrowserBeforeLoaded");
                server.Release.TrySetResult();await open.WaitAsync(TimeSpan.FromSeconds(40));await Wait(()=>web.Cursor is null);
                Check(model.State==ElectronicFormCreationState.EditorOpened&&web.Content is DocView.Browser.Wpf.NativeBrowserView,(child?"Child":"Main")+"ActualStandaloneNativeWorkflowLoadedAndRetainsContent");
                var waitType=wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor",true)!;
                Guid browserId=(Guid)Field(window,"browserWait").GetType().GetProperty("Identity",Instance)!.GetValue(Field(window,"browserWait"))!;
                Check((Guid?)waitType.GetMethod("FindPanel",Static)!.Invoke(null,[web.Content])==browserId,(child?"Child":"Main")+"NativeVisualParentResolvesActualWorkflowPanel");
                IDisposable sql;using(DatabaseActivity.RoutePanel(browserId))sql=await DatabaseActivity.EnterAsync();
                Invoke(Field(window,"browserWait"),"SetLoading",false);
                Check(web.Cursor==Cursors.Wait,(child?"Child":"Main")+"NativeLoadedCannotClearLiveSqlCleanupWait");
                sql.Dispose();await Wait(()=>web.Cursor is null);
            }
            finally{server.Release.TrySetResult();await Call(window,"CloseOwnedAsync");main.Activate();}
            Check(web!.Content is null,(child?"Child":"Main")+"NativeWorkflowClosesAndDetachesOwnedBrowser");
        }
    }
    private sealed class NativePageServer:IAsyncDisposable
    {
        private readonly System.Net.Sockets.TcpListener listener=new(System.Net.IPAddress.Loopback,0);
        private readonly CancellationTokenSource lifetime=new();private readonly Task serving;
        internal readonly TaskCompletionSource Requested=new(TaskCreationOptions.RunContinuationsAsynchronously),Release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Uri Address{get;}
        internal NativePageServer(){listener.Start();Address=new("http://127.0.0.1:"+((System.Net.IPEndPoint)listener.LocalEndpoint).Port+"/fixture");serving=ServeAsync();}
        private async Task ServeAsync()
        {
            try
            {
                while(!lifetime.IsCancellationRequested)
                {
                    using var client=await listener.AcceptTcpClientAsync(lifetime.Token);using var stream=client.GetStream();
                    using var input=new StreamReader(stream,System.Text.Encoding.ASCII,leaveOpen:true);
                    for(int line=0;line<64;line++){var header=await input.ReadLineAsync(lifetime.Token);if(string.IsNullOrEmpty(header))break;}
                    Requested.TrySetResult();await Release.Task.WaitAsync(lifetime.Token);
                    var body=System.Text.Encoding.UTF8.GetBytes("<!doctype html><html><head><meta charset='utf-8'><title>Owned workflow fixture</title></head><body><button>Fixture</button></body></html>");
                    var headers=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: "+body.Length+"\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(headers,lifetime.Token);await stream.WriteAsync(body,lifetime.Token);await stream.FlushAsync(lifetime.Token);
                }
            }
            catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
            catch(System.Net.Sockets.SocketException) when(lifetime.IsCancellationRequested){}
        }
        public async ValueTask DisposeAsync(){lifetime.Cancel();listener.Stop();await serving;lifetime.Dispose();}
    }
    private sealed class WorkflowProperties:IDocumentPropertyStore
    {
        public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context,int id,CancellationToken token)
        {var at=new DateTime(2026,10,1);return Task.FromResult<DocumentPropertySnapshot?>(new(id,1,new(10,"Fixture","",DateOnly.FromDateTime(at),false,""),at,1,1,at,at,[],[],false,true,0,DocumentPropertyFields.All));}
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context,int id,DocumentPropertyDraft draft,CancellationToken token)=>throw new NotSupportedException();
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context,DocumentPropertyReview review,CancellationToken token)=>throw new NotSupportedException("Read-only fixture");
    }
    private sealed class Overlay:IDocumentPageOverlayComposer
    {
        internal static Func<CancellationToken,Task>? BeforeCompose;
        internal static bool FailNext;
        public async Task<PageFrame> ComposeAsync(DocumentReadContext context,DocumentImageMetadata image,int page,int view,int stored,PageFrame frame,CancellationToken token)
        { token.ThrowIfCancellationRequested();if(BeforeCompose is { } before)await before(token);token.ThrowIfCancellationRequested();if(FailNext){FailNext=false;throw new IOException("Controlled post-commit composed-page error");}var pixels=(byte[])frame.Pixels.Clone();pixels[0]=(byte)(stampStore.HasStamp?255:0);return frame with{Pixels=pixels}; }
    }
    private sealed class StampStore:IDocumentSignatureStore
    {
        internal bool HasStamp=true;internal int Removes;
        private DocumentSignatureSnapshot Review(DocumentSignatureScope scope)
        {
            var at=new DateTime(2026,10,1,0,0,0,DateTimeKind.Utc);
            var stamp=new DocumentPropertySignature(71,scope.ImageId,1,1,at,100,1,2,0,0,100,0);
            var properties=new DocumentPropertySnapshot(scope.DocumentId,1,new(10,"Fixture","",DateOnly.FromDateTime(at),false,""),at,1,1,at,at,[],HasStamp?[stamp]:[],false,true,0,DocumentPropertyFields.All);
            return new(scope,properties,"fixture-content","fixture-finance",0,HasStamp?[new(71,1,1,at,DocumentSignatureKind.Stamp,"Stamp","","",true)]:[],[new(1,"Fixture")],2);
        }
        public Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope,CancellationToken token)=>Task.FromResult<DocumentSignatureSnapshot?>(Review(scope));
        public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected,int id,bool financial,CancellationToken token)
        { token.ThrowIfCancellationRequested();Removes++;var signature=expected.Properties.Signatures.Single(x=>x.Id==id);HasStamp=false;return Task.FromResult(new DocumentSignatureReceipt(DocumentSignatureOutcome.Committed,signature,Scope:expected.Scope,Snapshot:Review(expected.Scope))); }
        public Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected,DocumentSignatureIntent intent,CancellationToken token)=>throw new NotSupportedException();
        public Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope,DocumentSignatureKind kind,CancellationToken token)=>Task.FromResult<string?>(null);
    }
    private sealed class Preparation:ISignatureDocumentPreparation
    { public Task<bool> PrepareAsync(DocumentSignatureScope scope,CancellationToken token)=>Task.FromResult(true); }
    private sealed class Interaction:IDocumentSignatureInteraction
    {
        public Task<DocumentSignatureIntent?> ChooseAsync(DocumentSignatureSnapshot snapshot,DocumentSignatureKind kind,CancellationToken token)=>Task.FromResult<DocumentSignatureIntent?>(null);
        public Task<DocumentSignatureRemovalChoice> ConfirmRemoveAsync(DocumentSignatureSnapshot snapshot,DocumentSignatureRow row,CancellationToken token)=>Task.FromResult(new DocumentSignatureRemovalChoice(true,false));
        public Task OpenMessageAsync(int documentId,string text,CancellationToken token)=>Task.CompletedTask;
    }
    private sealed class Renderer:IImagePageRenderer,IThumbnailImagePageRenderer
    {
        internal static Func<CancellationToken,Task>? BeforeRender;
        internal static bool FailNext;
        public async Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
        {token.ThrowIfCancellationRequested();if(BeforeRender is { } before)await before(token);if(FailNext){FailNext=false;throw new IOException("Controlled post-commit rendition error");}return BaseFrame(image,rotation);}
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
        {token.ThrowIfCancellationRequested();return Task.FromResult(BaseFrame(image,rotation) with{Purpose=PageRenderPurpose.Thumbnail});}
        private static PageFrame BaseFrame(DocumentImage image,int rotation)
        {int w=rotation%2==0?120:160,h=rotation%2==0?160:120;return new(image.DeclaredPages,w,h,Enumerable.Repeat((byte)255,w*h*4).ToArray(),0);}
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    private sealed class Lifetime:IAsyncDisposable{public ValueTask DisposeAsync()=>ValueTask.CompletedTask;}
    private sealed class Authors:IEditingAnnotationAuthorReader
    {public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token)=>Task.FromResult<EditingAnnotationAuthor?>(null);}
}
