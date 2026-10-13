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
    private static object Field(object target,string name)=>target.GetType().GetField(name,Instance)!.GetValue(target)!;
    private static object? Invoke(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Instance)!.Invoke(target,args);
    private static Task Call(object target,string name,params object[] args)=>(Task)Invoke(target,name,args)!;
    private static void Check(bool condition,string name){if(!condition)throw new InvalidOperationException(name);checks.Add(name);}
    private static readonly List<object> measurements = [];
    [STAThread]
    private static int Main(string[] args)
    {
        string evidence = Path.GetFullPath(args[0]); Directory.CreateDirectory(evidence);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int code = 1; string? failure = null;
        app.Startup += async (_, _) =>
        {
            Window? main = null; IDisposable? wait = null;
            try
            {
                var waitType = wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor",true)!;
                wait = (IDisposable)Activator.CreateInstance(waitType,Instance,null,[app.Dispatcher],null)!;
                main = CreateMain(); main.Show(); await Wait(()=>!(bool)Field(main,"initializingWorkspace"));
                await Run59(main,evidence); code = 0;
            }
            catch(Exception error) { failure = error.ToString(); Console.Error.WriteLine(failure); if(main is not null) Capture(main,Path.Combine(evidence,"failure.png")); }
            finally
            {
                Renderer.Release();
                if(main is { IsVisible:true }) { Invoke(main,"RequestExit"); await Wait(()=>!main.IsVisible); }
                wait?.Dispose(); if(stampSessions is not null) await stampSessions.DisposeAsync();
                File.WriteAllText(Path.Combine(evidence,"ui59.json"),JsonSerializer.Serialize(new { Passed=code==0,Failure=failure,Checks=checks,Measurements=measurements,
                    ActualWpf=true,Input="WPF routed KeyDown and explicit control selection; no hardware input",SyntheticArchive=true,ProductionSql=false,
                    Dpi=main is null?null:(double?)VisualTreeHelper.GetDpi(main).DpiScaleX,Pid=Environment.ProcessId,DatabaseActivity.ActiveCount },new JsonSerializerOptions{WriteIndented=true}));
                app.Shutdown(code);
            }
        };
        app.Run(); return code;
    }
    private static async Task Run59(Window main,string evidence)
    {
        var workspace = (ArchiveWorkspaceViewModel)Field(main,"workspace"); var grid = (DataGrid)Field(main,"documents");
        var right = (FrameworkElement)Field(main,"legacyRight"); var preview = ((ArchiveViewModel)Field(main,"model")).Preview!;
        Check(right.Visibility==Visibility.Collapsed,"ZeroSelectionHasNoReservedViewer");
        grid.SelectedItem=workspace.Documents[20]; await Wait(()=>workspace.SelectedCount==1 && preview.Frame is not null);
        var original = grid.SelectedItem; var card=workspace.Details;
        main.UpdateLayout(); var scroll=Descendants(grid).OfType<ScrollViewer>().First(); scroll.ScrollToEnd();
        await Wait(()=>workspace.Documents.Count==125); main.UpdateLayout();
        Check(ReferenceEquals(original,grid.SelectedItem)&&ReferenceEquals(card,workspace.Details),"ScrollAppendPreservesWpfSelectionAndCard");
        Check(grid.Items.Count==125&&!workspace.HasMore,"ScrollLoadsSecondBoundedPageAndStopsAtEnd");
        var surface=Field(main,"contentSurface"); var band=(FrameworkElement)Field(surface,"toolbar");
        var variants=(ListView)Field(surface,"variants"); var pages=(ListBox)Field(Field(surface,"thumbnails"),"pages");
        double Height(string phase)
        {
            main.UpdateLayout(); var position=band.TranslatePoint(new Point(),main);
            measurements.Add(new { Phase=phase,Height=band.ActualHeight,Width=band.ActualWidth,X=position.X,Y=position.Y,Visibility=band.Visibility.ToString() });
            return band.ActualHeight;
        }
        double height=Height("InitialImage"); Check(height>0&&band.Visibility==Visibility.Visible,"ImageCommandBandPresent");
        var edit=Descendants(band).OfType<Button>().Single(button=>AutomationProperties.GetAutomationId(button)=="Preview.Edit");
        Check(edit.Content is not CheckBox,"EditUsesButtonWithoutCheckbox");
        Capture(main,Path.Combine(evidence,"image-command-band.png"));
        Renderer.Hold();
        pages.ScrollIntoView(pages.Items[0]); pages.UpdateLayout(); ((ListBoxItem)pages.ItemContainerGenerator.ContainerFromIndex(0)).Focus();
        SendKey(pages,Key.Down); SendKey(pages,Key.Down);
        Check(preview.NavigationPageIndex==2 && pages.SelectedIndex==2,"RapidDownDownKeepsRequestedPage");
        Check(Height("DuringSlowPage")==height&&band.Visibility==Visibility.Visible,"CommandBandHeightDuringSlowPage");
        SendKey(pages,Key.Up); SendKey(pages,Key.Up); SendKey(pages,Key.Down);
        Check(preview.NavigationPageIndex==1&&pages.SelectedIndex==1,"RapidReverseKeepsLatestRequestedPage");
        Renderer.Release(); await Wait(()=>!preview.IsBusy && preview.PageIndex==1);
        Check(pages.SelectedIndex==1&&Height("AfterSlowPage")==height,"LatePageDoesNotRewindSelectionOrGeometry");
        var images=variants.Items.Cast<DocumentVariantChoice>().Where(item=>item.Variant.Image is not null).ToArray();
        Renderer.Hold(); variants.SelectedItem=images.First(item=>item.Variant.Key!=preview.SelectedVariant);
        await Wait(()=>preview.IsBusy); Check(Height("DuringImageSwitch")==height&&band.Visibility==Visibility.Visible,"ImageSwitchRetainsCommandBand");
        variants.SelectedItem=images.Last(); Renderer.Release(); await Wait(()=>!preview.IsBusy&&preview.SelectedVariant==images.Last().Variant.Key);
        Check(((DocumentVariantChoice)variants.SelectedItem).Variant.Key==preview.SelectedVariant,"RapidVariantMouseSelectionKeepsLatestIntent");
        Renderer.FailNext=true; await preview.GoToPageAsync("4");
        Check(preview.Frame is null&&Height("PageError")==height&&band.Visibility==Visibility.Visible,"PageErrorRetainsCommandBand");
        await preview.GoToPageAsync("5"); Check(preview.Frame is not null&&preview.PageIndex==4,"PageAfterErrorLoadsNormally");
        variants.SelectedIndex=0; await Wait(()=>!preview.IsBusy&&preview.Frame is not null); variants.UpdateLayout();
        ((ListViewItem)variants.ItemContainerGenerator.ContainerFromIndex(0)).Focus(); Renderer.Hold();
        SendKey(variants,Key.Right); SendKey(variants,Key.Right);
        Check(variants.SelectedIndex==2&&preview.RequestedVariant==((DocumentVariantChoice)variants.Items[2]).Variant.Key,"RapidRightRightKeepsVariantIntent");
        SendKey(variants,Key.Right); SendKey(variants,Key.Right);
        Check(variants.SelectedIndex==4&&((DocumentVariantChoice)variants.SelectedItem).Variant.Image is null,"KeyboardReachesElectronicFormTile");
        SendKey(variants,Key.Left); SendKey(variants,Key.Left);
        Renderer.Release(); await Wait(()=>!preview.IsBusy&&preview.SelectedVariant==((DocumentVariantChoice)variants.Items[2]).Variant.Key);
        Check(variants.SelectedIndex==2,"RapidLeftLeftAcrossFormKeepsFinalVariant");
        Renderer.Hold(); pages.SelectedIndex=6; grid.UnselectAll(); Renderer.Release(); await Wait(()=>workspace.SelectedCount==0&&!preview.IsBusy);
        Check(preview.Frame is null&&right.Visibility==Visibility.Collapsed,"SourceClearRejectsLatePageAndRemovesViewer");
        grid.SelectedItem=workspace.Documents[20]; await Wait(()=>workspace.SelectedCount==1&&preview.Frame is not null);
        grid.SelectedItems.Add(workspace.Documents[21]); await Wait(()=>workspace.SelectedCount==2);
        Check(right.Visibility==Visibility.Collapsed,"MultipleSelectionCollapsesRightPane");
        grid.UnselectAll(); await Wait(()=>workspace.SelectedCount==0); Check(right.Visibility==Visibility.Collapsed,"ClearedSelectionCollapsesRightPane");
        Capture(main,Path.Combine(evidence,"empty-selection.png"));
        string a=Path.Combine(evidence,"scanner-a"), b=Path.Combine(evidence,"scanner-b"), deep=Path.Combine(a,"child","deep");
        Directory.CreateDirectory(deep); Directory.CreateDirectory(b);
        for(int i=0;i<205;i++) File.WriteAllBytes(Path.Combine(a,$"{i:000}.tif"),[0]);
        File.WriteAllBytes(Path.Combine(deep,"nested.tif"),[0]); File.WriteAllBytes(Path.Combine(b,"second.tif"),[0]);
        await Call(main,"OpenScannersAsync",(object)new[]{a,b});
        var roots=workspace.Folders.OfType<ExternalNavigationNode>().Where(node=>node.Kind==LegacyWorkspaceContext.Scaner).ToArray();
        Check(roots.Length==2&&roots.All(node=>node.Complete),"ActualMainLoadsTwoIndependentScannerRoots");
        Check(roots[0].Children.Single().Children.Single().FullPath==deep,"ScannerDescendantsBuiltBeforeExpansion");
        Check(roots[0].Children.Single().Children.Single().Files.Count==0&&roots[1].DirectoryNode!.Files.Count==0,"UnselectedScannerDirectoriesHaveNoEagerFileRows");
        var files=(DataGrid)Field(main,"externalFileList");
        Check(files.Items.Count==100,"ScannerInitiallyReadsOneBoundedFilePage");
        Check(files.Columns.Select(column=>column.Header.ToString()).SequenceEqual(new[]{"Время создания местное","Время изменения","Описание"}),"ScannerUsesExactLegacyFileColumns");
        main.UpdateLayout(); var fileScroll=Descendants(files).OfType<ScrollViewer>().First();
        fileScroll.ScrollToEnd(); await Wait(()=>files.Items.Count==200); fileScroll.ScrollToEnd(); await Wait(()=>files.Items.Count==205);
        Check(files.Items.Cast<LocalFileNavigationNode>().Select(row=>row.FullPath).Distinct().Count()==205,"ScannerScrollAppendsAllThreePagesWithoutDuplicates");
        var retainedFile=files.Items[120];
        File.WriteAllBytes(Path.Combine(a,"watch-added.tif"),[0]); await Wait(()=>files.Items.Count==206);
        Check(files.Items.Cast<object>().Any(row=>ReferenceEquals(row,retainedFile))&&roots[0].DirectoryNode!.IsSelected,
            "ScannerWatcherRetainsLoadedExtentRowIdentityAndSelectedFolder");
        Capture(main,Path.Combine(evidence,"scanner-two-roots.png"));
    }
    private static void SendKey(UIElement target,Key key) => target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(target),0,key) { RoutedEvent=Keyboard.KeyDownEvent });
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    { for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++) { var child=VisualTreeHelper.GetChild(root,i); yield return child; foreach(var descendant in Descendants(child))yield return descendant; } }
    private sealed class Renderer:IImagePageRenderer,IThumbnailImagePageRenderer
    {
        private static TaskCompletionSource? pending;
        internal static bool FailNext;
        internal static void Hold()=>pending=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal static void Release(){var old=pending;pending=null;old?.TrySetResult();}
        private static PageFrame Frame(DocumentImage image,int page)=>new(image.DeclaredPages,120,160,Enumerable.Repeat((byte)(page+1),120*160*4).ToArray(),0);
        public async Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
        { if(pending is { } wait)await wait.Task; if(FailNext){FailNext=false;throw new IOException("Synthetic renderer failure");}return Frame(image,page); }
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)=>Task.FromResult(Frame(image,page) with {Purpose=PageRenderPurpose.Thumbnail});
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    private sealed class Lifetime:IAsyncDisposable{public ValueTask DisposeAsync()=>ValueTask.CompletedTask;}
    private sealed class Authors:IEditingAnnotationAuthorReader
    {public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token)=>Task.FromResult<EditingAnnotationAuthor?>(null);}
    private static Window CreateMain()
    {
        var archive=new SimulatedArchiveReader();var content=new SimulatedDocumentContent((_,_,_)=>Task.FromResult(true));
        for(int id=1001;id<=1125;id++)
        {
            DocumentImageMetadata Image(int offset,string format,int days)=>new(id*10+offset,id,new DateTime(2026,10,1).AddDays(days),1,new(2026,10,1),1,0,new(2026,10,1),1,format,8,1000,null,"");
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
    private static async Task Wait(Func<bool> ready)
    { using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(25));while(!ready())await Task.Delay(20,limit.Token); }
    private static void Capture(Window window,string path)
    {
        window.UpdateLayout();if(window.ActualWidth<=0||window.ActualHeight<=0)return;
        var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
    }

}
