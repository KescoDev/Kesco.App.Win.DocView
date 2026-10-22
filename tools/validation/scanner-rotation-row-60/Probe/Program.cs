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

internal static partial class Program
{
    private static readonly BindingFlags Instance = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    private static readonly BindingFlags Static = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    private static readonly List<string> checks=[];
    private static readonly Assembly wpf=Assembly.Load("DocView.Presentation.Wpf");
    private static DocumentSessionRegistry? stampSessions;
    private static readonly TaskCompletionSource scannerResolution = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static string uncStatus="NotRun",uncReason="";
    private static object Field(object target,string name)=>target.GetType().GetField(name,Instance)!.GetValue(target)!;
    private static object? Invoke(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Instance)!.Invoke(target,args);
    private static Task Call(object target,string name,params object[] args)=>(Task)Invoke(target,name,args)!;
    private static void Check(bool condition,string name){if(!condition)throw new InvalidOperationException(name);checks.Add(name);}
    [STAThread]
    private static int Main(string[] args)
    {
        string evidence=Path.GetFullPath(args[0]);Directory.CreateDirectory(evidence);
        string theme=args.Length>1?args[1]:"Legacy";
        string reviewCase=args.Length>2?args[2]:"All";
        double ownedLayoutScale=args.Length>3?double.Parse(args[3],System.Globalization.CultureInfo.InvariantCulture):1;
        if(ownedLayoutScale is not (1 or 1.5)) throw new ArgumentException("Only owned layout scales 1 and 1.5 are supported.");
        toolbarProbe = reviewCase=="Toolbar";
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int code=1;string? failure=null;
        app.Startup+=async(_,_)=>
        {
            Window? main=null; IDisposable? wait=null;
            try
            {
                var waitType=wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor",true)!;
                wait=(IDisposable)Activator.CreateInstance(waitType,Instance,null,[app.Dispatcher],null)!;
                string settings=Path.Combine(evidence,"appsettings.json");File.WriteAllText(settings,JsonSerializer.Serialize(new { UserInterface=new { Variant=theme } }));
                wpf.GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme",true)!.GetMethod("Initialize",Static)!.Invoke(null,[settings]);
                proofRoot = evidence; CreateFolders(evidence); main=CreateMain();
                if(reviewCase=="Discovery") InstallHeldDiscovery(main);
                if(ownedLayoutScale!=1) ((FrameworkElement)main.Content).LayoutTransform=new ScaleTransform(ownedLayoutScale,ownedLayoutScale);
                main.Show();await Wait(()=>!(bool)Field(main,"initializingWorkspace"));
                Check(!((Task)Field(main,"scannerStartupTask")).IsCompleted && ((TreeView)Field(main,"navigationTree")).IsEnabled,"SlowScannerDiscoveryDoesNotHoldWorkspaceReadiness");
                scannerResolution.SetResult();
                if(reviewCase=="Discovery") await CheckHeldDiscovery(main);
                else
                {
                    await (Task)Field(main,"scannerStartupTask");
                    if(reviewCase=="Timeout") await CheckFolderTimeout(main);
                    else if(reviewCase=="Menu") await CheckMenuHosts60(main);
                    else if(reviewCase=="Routing") await CheckPremergeRoutes60(main);
                    else if(reviewCase=="Toolbar") await CheckStableToolbar(main,evidence);
                    else await RunMain(main,evidence);
                }
                code=0;
            }
            catch(Exception error){failure=error.ToString();Console.Error.WriteLine(failure);if(main is not null)Capture(main,Path.Combine(evidence,"failure.png"));}
            finally
            {
                if(main is { IsVisible: true }){Invoke(main,"RequestExit");await Wait(()=>!main.IsVisible);}
                wait?.Dispose();
                if(stampSessions is not null)await stampSessions.DisposeAsync();
                File.WriteAllText(Path.Combine(evidence,"gui60.json"),JsonSerializer.Serialize(new{Passed=code==0,Failure=failure,Checks=checks,ActualWpf=true,
                    SyntheticArchive=true,ProductionSql=false,ProductionUnc=false,LocalUncStatus=uncStatus,LocalUncReason=uncReason,Dpi=main is null?null:(double?)VisualTreeHelper.GetDpi(main).DpiScaleX,
                    Theme=theme,ReviewCase=reviewCase,OwnedLayoutScale=ownedLayoutScale,ScaleEvidence=ownedLayoutScale==1?"Physical monitor DPI":"Simulated 150% WPF layout; physical monitor DPI unchanged",TimeoutObservation=timeoutObservation,GuardObservation=guardObservation,Input=reviewCase=="Routing"?"Native injected keyboard to verified owned foreground; routed right-click/header; synthetic save/subset dispatch counters; no real output write":"Routed mouse/key events; explicit modifier helper calls; TreeView toggle/selection injection; no hardware input",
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
            DocumentImageMetadata Image(int offset,string format,int days)=>new(id*10+offset,id,new DateTime(2026,10,1).AddDays(days),1,new(2026,10,1),1,0,new(2026,10,1),1,format,toolbarProbe && id==1002?1000:3,1000,null,"");
            content.Set(new(id,id*10,true,[Image(0,"TIF",0),Image(1,"PDF",2),Image(2,"TIF",1),Image(3,"PDF",0)]));
        }
        toolbarContent=content;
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
                var featureCtor=wpf.GetType("DocView.Presentation.Wpf.FeatureEntryPoints",true)!.GetConstructors(Instance).OrderByDescending(c=>c.GetParameters().Length).First();
        var fp=featureCtor.GetParameters(); var fv=fp.Select(p=>p.HasDefaultValue?p.DefaultValue:null).ToArray();
        fv[Array.FindIndex(fp,p=>p.Name=="ResolveScannerFolders")]=(Func<CancellationToken,Task<IReadOnlyList<string>>>)(async token=>{await scannerResolution.Task.WaitAsync(token);return [Path.Combine(proofRoot,"scanner"),Path.Combine(proofRoot,"other"),Path.Combine(proofRoot,"missing")];});
        fv[Array.FindIndex(fp,p=>p.Name=="ExternalFolders")]=(Func<Window,LegacyWorkspaceContext,string?,CancellationToken,Task<Window>>)((_,_,_,_)=>throw new InvalidOperationException("Unexpected external window"));
        Set("featureEntries",featureCtor.Invoke(fv));
        return (Window)constructor.Invoke(values);
    }
    private static string proofRoot="";
    private static void CreateFolders(string root)
    {
        Directory.CreateDirectory(Path.Combine(root,"scanner","child","deep")); Directory.CreateDirectory(Path.Combine(root,"scanner","empty"));
        Directory.CreateDirectory(Path.Combine(root,"other"));
        for(int i=0;i<205;i++) File.WriteAllBytes(Path.Combine(root,"scanner",$"root-{i:000}.tif"),[1]);
        File.WriteAllBytes(Path.Combine(root,"scanner","child","child.pdf"),[1]);
        File.WriteAllBytes(Path.Combine(root,"scanner","child","deep","deep.tif"),[1]);
        File.WriteAllBytes(Path.Combine(root,"other","other.pdf"),[1]);
    }
    private static async Task RunMain(Window main,string evidence)
    {
        main.WindowState=WindowState.Normal; main.Width=1100;main.Height=820;main.Activate();await Task.Delay(100);main.UpdateLayout();
        var workspace=(ArchiveWorkspaceViewModel)Field(main,"workspace"); var tree=(TreeView)Field(main,"navigationTree");
        var grid=(DataGrid)Field(main,"documents");
        var roots=workspace.Folders.OfType<ExternalNavigationNode>().Where(node=>node.Kind==LegacyWorkspaceContext.Scaner).ToArray();
        Check(roots.Length==3,"AllConfiguredRootsInstalledBeforeExpansion");
        Check(roots[0].Children.Single(node=>node.Caption=="child").Children.Single().Caption=="deep","TwoDirectoryLevelsReadEagerly");
        Check(roots[0].DirectoryNode!.Files.Count==0&&!workspace.IsExternalFile,"TreeAdmissionDoesNotReadFilesOrSelectFirstSource");
        Check(!roots[2].Complete,"UnavailableSourceRemainsVisibleAsPartialResult");
        Check(roots.All(root=>!root.Caption.Contains(evidence)),"FriendlyScannerCaptionsHideSourcePaths");
        Check(!workspace.Folders.OfType<LocalFileNavigationNode>().Any(node=>node.FullPath==roots[0].ScannerPath),"NoDuplicateScannerRoot");

        // Actual visual cell focus at a partially visible wide column, rather than programmatic SelectRow.
        foreach(var column in grid.Columns) column.Width=180;
        main.UpdateLayout(); var scroll=Visuals(grid).OfType<ScrollViewer>().First(); scroll.ScrollToHorizontalOffset(250); await Task.Delay(100);main.UpdateLayout();
        var row=Visuals(grid).OfType<DataGridRow>().First(); var cells=Visuals(row).OfType<DataGridCell>().Where(cell=>cell.IsVisible&&cell.ActualWidth>0).ToArray();
        double horizontal=scroll.HorizontalOffset,vertical=scroll.VerticalOffset;
        RoutedClick(cells.First()); await Task.Delay(100); main.UpdateLayout();
        Check(Math.Abs(scroll.HorizontalOffset-horizontal)<.1&&Math.Abs(scroll.VerticalOffset-vertical)<.1,"WideGridCellClickKeepsBothOffsets");
        Check(grid.SelectedItems.Count==1&&grid.IsKeyboardFocusWithin&&Keyboard.FocusedElement is not DataGridCell,"MouseSelectsRowWithoutCellFocus");
        var selected=grid.SelectedItem; RoutedClick(cells.Last()); await Task.Delay(100);
        Check(ReferenceEquals(selected,grid.SelectedItem)&&Math.Abs(scroll.HorizontalOffset-horizontal)<.1,"DifferentColumnSameRowDoesNotScroll");
        InjectKey(grid,Key.Down); await Task.Delay(100);
        Check(!ReferenceEquals(selected,grid.SelectedItem)&&Math.Abs(scroll.HorizontalOffset-horizontal)<.1,"DownNavigatesRowsPreservingHorizontalTrack");
        InjectKey(grid,Key.Home); await Task.Delay(50); Check(ReferenceEquals(grid.Items[0],grid.SelectedItem),"HomeSelectsFirstRow");
        var lastLoaded=grid.Items[grid.Items.Count-1]; InjectKey(grid,Key.End); await Task.Delay(100); Check(ReferenceEquals(lastLoaded,grid.SelectedItem),"EndSelectsLastLoadedRow");
        InjectKey(grid,Key.PageUp); await Task.Delay(100); Check(!ReferenceEquals(grid.Items[grid.Items.Count-1],grid.SelectedItem),"PageUpNavigatesRows");
        // Verify the same helper's modifier logic on realized rows; modifier state is explicitly supplied to the helper.
        var helperType=wpf.GetType("DocView.Presentation.Wpf.DocumentRowSelection60",true)!;
        var property=(DependencyProperty)helperType.GetField("OwnerProperty",Static)!.GetValue(null)!;
        var helper=grid.GetValue(property);
        void Select(int index,ModifierKeys keys)=>helperType.GetMethod("Select",Instance)!.Invoke(helper,[grid.Items[index],keys,false]);
        Select(0,ModifierKeys.None);Select(2,ModifierKeys.Control);Check(grid.SelectedItems.Count==2,"ControlAddsIndependentRow");
        Select(4,ModifierKeys.Shift);Check(grid.SelectedItems.Count==3,"ShiftSelectsAnchoredRange");
        var realized=Visuals(grid).OfType<DataGridRow>().FirstOrDefault(candidate=>grid.SelectedItems.Contains(candidate.Item));
        if(realized is null){grid.ScrollIntoView(grid.SelectedItems[0]);await Task.Delay(100);realized=Visuals(grid).OfType<DataGridRow>().First(candidate=>grid.SelectedItems.Contains(candidate.Item));}
        RoutedClick(Visuals(realized).OfType<DataGridCell>().First(),MouseButton.Right);Check(grid.SelectedItems.Count==3,"RightClickSelectedRowRetainsMultipleRows");

        grid.SelectedItems.Clear();grid.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,workspace.Documents[0]);
        var preview=((ArchiveViewModel)Field(main,"model")).Preview!;await Wait(()=>preview.Frame is not null&&!preview.IsBusy);
        var surface=Field(main,"contentSurface");
        await preview.LoadThumbnailsAsync([0,1,2]); await Task.Delay(100);
        var second=preview.Thumbnails!.Visible.SingleOrDefault(value=>value.PageIndex==1)?.Frame;
        await preview.RotateAsync();await Task.Delay(100);
        var current=preview.Thumbnails!.Visible.Single(value=>value.PageIndex==0).Frame!;
        Check(preview.Frame!.Width==current.Width&&preview.Frame.Height==current.Height&&current.Width>current.Height,"FullPageAndCurrentThumbnailRotateTogether");
        if(second is not null&&preview.Thumbnails.Visible.SingleOrDefault(value=>value.PageIndex==1) is {} next)
            Check(ReferenceEquals(second,next.Frame),"OtherThumbnailRasterRetained");
        var thumbnailImage=Visuals((DependencyObject)surface).OfType<Image>().First(image=>AutomationProperties.GetAutomationId(image)=="Preview.ThumbnailImage.1");
        Check(thumbnailImage.Source is BitmapSource bitmap&&bitmap.PixelWidth==current.Width&&bitmap.PixelHeight==current.Height,"RealizedThumbnailBitmapObservesRotation");
        Capture(main,Path.Combine(evidence,"rotation-and-row.png"));
        await preview.RotateLeftAsync();

        // Actual main tree selection and expander routing with real directories and immediate file pages.
        var root=Container(tree,roots[0]); var toggle=Visuals(root).OfType<System.Windows.Controls.Primitives.ToggleButton>().First();
        var previewEvent=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseDownEvent};
        toggle.RaiseEvent(previewEvent); Check(!previewEvent.Handled,"ScannerExpanderInputIsNotInterceptedAsCommand");
        bool before=workspace.IsExternalFile;
        toggle.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,true);main.UpdateLayout();
        Check(workspace.IsExternalFile==before,"ExpansionDoesNotSelectFolderOrReplaceGrid");
        root.SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>workspace.IsExternalFile&&CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        var files=(DataGrid)Field(main,"externalFileList");
        Check(files.Items.Count==100&&files.Items.Cast<LocalFileNavigationNode>().All(file=>Path.GetDirectoryName(file.FullPath)==roots[0].ScannerPath),"ScannerRootShowsOnlyItsFirstFilePage");
        await Call(main,"ReadNextExternalFilesAsync");Check(files.Items.Count==200,"ScannerFilesRetainBoundedPaging");
        var folderOwner=Field(main,"externalFolder");var stableRow=files.Items[150];
        files.ScrollIntoView(stableRow);await Task.Delay(100);main.UpdateLayout();
        var fileScroll=Visuals(files).OfType<ScrollViewer>().First();double fileOffset=fileScroll.VerticalOffset;
        await Call(main,"RefreshExternalDirectoryAsync");await Task.Delay(100);
        Check(ReferenceEquals(folderOwner,Field(main,"externalFolder"))&&files.Items.Contains(stableRow)&&files.Items.Count>=200&&Math.Abs(fileScroll.VerticalOffset-fileOffset)<.1,"RootF5RetainsPagedRowsSortOwnerAndScroll");
        var child=roots[0].Children.Single(node=>node.Caption=="child");var childItem=Container(root,child);
        childItem.SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==child.FullPath&&!(bool)Field(main,"externalOpening"));
        Check(files.Items.Count==1&&((LocalFileNavigationNode)files.Items[0]).Caption=="child.pdf","SelectedChildShowsOnlyImmediateFiles");
        childItem.SetCurrentValue(TreeViewItem.IsExpandedProperty,true);main.UpdateLayout();
        var deep=child.Children.Single();var deepItem=Container(childItem,deep);deepItem.SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        root.SetCurrentValue(TreeViewItem.IsSelectedProperty,true);childItem.SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==child.FullPath&&!(bool)Field(main,"externalOpening"));
        Check(files.Items.Count==1&&((LocalFileNavigationNode)files.Items[0]).Caption=="child.pdf","RapidFolderSwitchPublishesOnlyLatestSelection");
        await Call(main,"RefreshExternalDirectoryAsync");Check(CurrentDirectory(main)==child.FullPath&&root.IsExpanded&&childItem.IsExpanded,"F5RetainsSelectedSubfolderAndExpansion");
        var added=Path.Combine(roots[0].ScannerPath!,"watch-added");System.IO.Directory.CreateDirectory(added);
        await Wait(()=>roots[0].Children.Any(node=>node.FullPath==added));
        Check(CurrentDirectory(main)==child.FullPath&&ReferenceEquals(child,roots[0].Children.Single(node=>node.FullPath==child.FullPath)),"WatcherAddsDirectoryWithoutReplacingSelectionIdentity");
        var empty=roots[0].Children.Single(node=>node.Caption=="empty");Container(root,empty).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==empty.FullPath&&!(bool)Field(main,"externalOpening"));Check(files.Items.Count==0,"EmptyFolderShowsEmptyList");
        Container(tree,roots[1]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==roots[1].ScannerPath&&!(bool)Field(main,"externalOpening"));Check(files.Items.Count==1&&((LocalFileNavigationNode)files.Items[0]).Caption=="other.pdf","SecondConfiguredRootHasIndependentFiles");
        root.SetCurrentValue(TreeViewItem.IsSelectedProperty,true);await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        Container(root,child).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);await Wait(()=>CurrentDirectory(main)==child.FullPath&&!(bool)Field(main,"externalOpening"));
        // Only this invocation's synthetic directory is removed.
        Check(Path.GetFullPath(child.FullPath).StartsWith(Path.GetFullPath(evidence)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"DeletedFixtureConfinedToOwnedEvidence");
        System.IO.Directory.Delete(child.FullPath,true);
        await Wait(()=>CurrentDirectory(main) is null&&files.Items.Count==0);
        Check(((TextBlock)Field(main,"externalFolderStatus")).Text.Contains("удалена"),"WatcherRemovesSelectedFolderAndClearsItsFiles");
        Container(tree,roots[2]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>!(bool)Field(main,"externalOpening")&&files.Items.Count==0);
        Check(((TextBlock)Field(main,"externalFolderStatus")).Text.Contains("недоступна"),"UnavailableSelectionClearsOldFilesAndExplainsFailure");
        Capture(main,Path.Combine(evidence,"scanner-partial.png"));
        System.IO.Directory.CreateDirectory(roots[2].ScannerPath!);File.WriteAllBytes(Path.Combine(roots[2].ScannerPath!,"recovered.tif"),[1]);
        await Call(main,"RefreshExternalDirectoryAsync");
        Check(CurrentDirectory(main)==roots[2].ScannerPath&&files.Items.Count==1&&((LocalFileNavigationNode)files.Items[0]).Caption=="recovered.tif","UnavailableRootF5RetriesItsOwnSelectedIdentity");
        Capture(main,Path.Combine(evidence,"scanner-recovered.png"));
    }
    private static string? CurrentDirectory(Window main)=>Field(main,"externalFolder") is LocalFolderSession folder?folder.Directory:null;
    private static TreeViewItem Container(ItemsControl parent,object item)
    {parent.UpdateLayout();return (TreeViewItem)(parent.ItemContainerGenerator.ContainerFromItem(item)??throw new InvalidOperationException("Tree container not realized: "+item));}
    private static void RoutedClick(UIElement target,MouseButton button=MouseButton.Left)
    {
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,button){RoutedEvent=Mouse.PreviewMouseDownEvent});
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,button){RoutedEvent=Mouse.MouseDownEvent});
        Mouse.Capture(null);
    }
    private static void InjectKey(UIElement target,Key key)=>target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(target),Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent});
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {yield return root;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var child in Visuals(VisualTreeHelper.GetChild(root,i)))yield return child;}
    private static async Task Wait(Func<bool> ready)
    {using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(25));while(!ready())await Task.Delay(20,limit.Token);}
    private static void Capture(Window window,string path)
    {
        window.UpdateLayout();var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
    }
    private sealed class Renderer:IImagePageRenderer,IThumbnailImagePageRenderer
    {
        public async Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
        {if(heldToolbarFrame is {} held) await held.Task.WaitAsync(token);token.ThrowIfCancellationRequested();int w=rotation%2==0?120:160,h=rotation%2==0?160:120;return new PageFrame(image.DeclaredPages,w,h,Enumerable.Repeat((byte)255,w*h*4).ToArray(),0);}
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
            => (await RenderAsync(image,page,width,height,rotation,token)) with{Purpose=PageRenderPurpose.Thumbnail};
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    private sealed class Lifetime:IAsyncDisposable{public ValueTask DisposeAsync()=>ValueTask.CompletedTask;}
    private sealed class Authors:IEditingAnnotationAuthorReader
    {public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token)=>Task.FromResult<EditingAnnotationAuthor?>(null);}
}
