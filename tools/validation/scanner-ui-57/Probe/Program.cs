using System.IO;
using System.Reflection;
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
                if(main is { IsVisible: true }){Invoke(main,"RequestExit");await Wait(()=>!main.IsVisible);}
                wait?.Dispose();
                if(stampSessions is not null)await stampSessions.DisposeAsync();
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
        for(int id=1001;id<=1125;id++)
        {
            DocumentImageMetadata Image(int offset,string format,int days)=>new(id*10+offset,id,new DateTime(2026,10,1).AddDays(days),1,new(2026,10,1),1,0,new(2026,10,1),1,format,3,1000,null,"");
            content.Set(new(id,id*10,true,[Image(0,"TIF",0),Image(1,"PDF",2),Image(2,"TIF",1),Image(3,"PDF",0)]));
        }
        var preview=new PreviewViewModel(new DocumentContentCatalog(content,content,new Renderer(),NullLogger<DocumentContentCatalog>.Instance));
        var work=new ArchiveViewModel(new(archive,NullLogger<ArchiveBrowser>.Instance),preview);
        var catalog=new SimulatedCatalogStore([],[],new Dictionary<LookupKind,IReadOnlyList<LookupEntry>>(),new CatalogPreferences(1));
        var browser=new CatalogBrowser(catalog,catalog,catalog,catalog,NullLogger<CatalogBrowser>.Instance);
        var constructor=wpf.GetType("DocView.Presentation.Wpf.MainWindow",true)!.GetConstructors(Instance).Single();
        var parameters=constructor.GetParameters();var values=parameters.Select(p=>p.HasDefaultValue?p.DefaultValue:null).ToArray();
        void Set(string name,object value)=>values[Array.FindIndex(parameters,p=>p.Name==name)]=value;
        Set("model",work);Set("demo",true);Set("logs",new Lifetime());Set("logger",NullLogger.Instance);Set("catalog",new CatalogViewModel(browser));
        var runtime=Activator.CreateInstance(wpf.GetType("DocView.Presentation.Wpf.DocumentEditingRuntime",true)!,Instance,null,
            [null,null,null,content,content,new Authors(),NullLoggerFactory.Instance,new DocumentFullPageCacheOptions(false),1251],null)!;
        stampSessions = new(content,content,()=>new Renderer(),NullLogger<DocumentContentCatalog>.Instance);
        Invoke(runtime,"ConfigureStampActions",stampSessions,null!,new Action<int>(_=>{}));
        Set("editingResources",runtime);
        Set("lookupFactory",(Func<LookupKind,string,LookupValueFormat,bool,LookupViewModel>)((kind,text,format,multiple)=>new(browser,kind,text,format,multiple)));
        return (Window)constructor.Invoke(values);
    }
    private static async Task RunMain(Window main,string evidence)
    {
        var workspace=(ArchiveWorkspaceViewModel)Field(main,"workspace");var grid=(DataGrid)Field(main,"documents");
        Check(main.Icon is not null,"LegacyApplicationIconApplied");
        var right=(FrameworkElement)Field(main,"legacyRight");Check(right.Visibility==Visibility.Collapsed,"ZeroSelectionRightEmpty");
        grid.SelectedItem=workspace.Documents[0];await Wait(()=>workspace.SelectedCount==1&&((ArchiveViewModel)Field(main,"model")).Preview?.Frame is not null);
        Check(right.Visibility==Visibility.Visible,"SingleSelectionRightVisible");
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
        Guid Identity(object panel)=>(Guid)panel.GetType().GetProperty("Identity",Instance)!.GetValue(panel)!;
        IDisposable x,y,z;using(DatabaseActivity.RoutePanel(Identity(a)))x=await DatabaseActivity.EnterAsync();
        Check(first.Cursor==Cursors.Wait&&second.Cursor is null&&Mouse.OverrideCursor is null,"WaitOnlyOverOwningPanel");
        using(DatabaseActivity.RoutePanel(Identity(a)))y=await DatabaseActivity.EnterAsync();
        using(DatabaseActivity.RoutePanel(Identity(b)))z=await DatabaseActivity.EnterAsync();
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
    private sealed class Renderer:IImagePageRenderer,IThumbnailImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
        {token.ThrowIfCancellationRequested();int w=rotation%2==0?120:160,h=rotation%2==0?160:120;return Task.FromResult(new PageFrame(image.DeclaredPages,w,h,Enumerable.Repeat((byte)255,w*h*4).ToArray(),0));}
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
            => (await RenderAsync(image,page,width,height,rotation,token)) with{Purpose=PageRenderPurpose.Thumbnail};
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    private sealed class Lifetime:IAsyncDisposable{public ValueTask DisposeAsync()=>ValueTask.CompletedTask;}
    private sealed class Authors:IEditingAnnotationAuthorReader
    {public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token)=>Task.FromResult<EditingAnnotationAuthor?>(null);}
}
