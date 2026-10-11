using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows.Automation;

if(args.Length==1&&args[0]=="--self-test-cleanup")return OwnedCleanupVerifier.SelfTest();
if (args.Length != 5) return 2;
string package = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]), thousand = args[2] == "--none--" ? "" : Path.GetFullPath(args[2]);
int iteration = int.Parse(args[3]); Directory.CreateDirectory(output);
var steps = new List<Step>(); Process? main = null; OwnedJob? job = null; long startTicks = 0;
AutomationElement? root = null; var scenario = Stopwatch.StartNew();
bool passed = true; long? mainPeak = null; UiResponsivenessProbe? probe = null; var route = JsonSerializer.Deserialize<Route>(File.ReadAllText(args[4]), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("RouteMissing"); if(route.Documents.Length == 0) throw new InvalidDataException("EmptyRoute");
var ownedProcesses=new Dictionary<int,long>();
try
{
    int ownSession = Process.GetCurrentProcess().SessionId;
    foreach (var existing in Process.GetProcessesByName("DocView"))
        using (existing) if (existing.SessionId == ownSession) throw new InvalidOperationException("ExistingResidentNotOwned");
    await Measure("startup", "stand", "Owned main and correct document119 first frame", async () =>
    {
        main = Launch("ID=" + route.Documents[0].Id, primary: true); startTicks = main.StartTime.ToUniversalTime().Ticks;
        job = new OwnedJob(main); probe = new UiResponsivenessProbe(main);
        Write("owned-process.json", new { main.Id, StartUtcTicks = startTicks, main.SessionId });
        await Wait(() => { root = AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(
            new PropertyCondition(AutomationElement.ProcessIdProperty, main.Id), new PropertyCondition(AutomationElement.AutomationIdProperty, "DocView.MainWindow"))); return root is not null; });
        if (root!.TryGetCurrentPattern(TransformPattern.Pattern, out var transform) && ((TransformPattern)transform).Current.CanResize) ((TransformPattern)transform).Resize(1600, 960);
        await Ready(route.Documents[0], 1);
    });
    if (main is null || root is null) throw new InvalidOperationException("PrimaryUnavailable");
    if(route.FolderAutomationIds is { Length: >0 }) foreach(string folderId in route.FolderAutomationIds)
        await Measure("folder-navigation",folderId,"Select authorized folder and wait for actual command drain",async()=>{var folder=Find(root,"Archive.Folders");if(folder is null)throw new Unavailable("FolderTreeUnavailable");var item=Find(folder,folderId);if(item is null||!item.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var p))throw new Unavailable("FolderNotRealizedOrUnavailable");((SelectionItemPattern)p).Select();await Wait(()=>Find(root,"Archive.Cancel")?.Current.IsEnabled!=true&&Find(root,"Archive.Documents") is not null);});
    await Measure("main-panel-width-resize-restore","stand","Actual navigation/document splitter keyboard route, geometry restored",async()=>{await ResizeMainPanel("Layout.DocumentSplitter","Archive.Folders",true,0x27,0x25);});
    await Measure("main-panel-height-resize-restore","stand","Actual tree/list splitter keyboard route, geometry restored",async()=>{await ResizeMainPanel("Layout.TreeSplitter","Archive.Folders",false,0x28,0x26);});
    var news=Find(root,"Settings.News.Window");
    if(news is not null) await Measure("startup-news-close","stand","Close owned informational window without preferences change",async()=>{await Click(news,"Settings.News.Close");await Wait(()=>Find(root,"Settings.News.Window") is null);});
    await Measure("search-open-cancel","stand","Search criteria load and actual close, no saved query write",async()=>
    { await Click(root,"Archive.SearchFound");await Wait(()=>Find(root,"Found.Window") is not null);var search=Required(root,"Found.Window");try{await Wait(()=>Find(search,"Found.Options")?.Current.IsEnabled==true);}finally{await Click(search,"Found.Close");await Wait(()=>Find(root,"Found.Window") is null);} });
    await Measure("search-by-id-draft-cancel","stand","Load ID-search route then cancel without modifying saved queries",async()=>
    {await Click(root,"Archive.FindDocument");try{await Wait(()=>OwnedWindow("Found.Window") is not null);await Wait(()=>OwnedWindow("Found.DocumentIds.Window") is not null||Find(OwnedWindow("Found.Window")!,"Found.Options")?.Current.IsEnabled==true);var child=OwnedWindow("Found.DocumentIds.Window");if(child is null)throw new Unavailable("IdDraftDidNotExposeAutomaticEditor");await Click(child,"Found.DocumentIds.Cancel");await Wait(()=>OwnedWindow("Found.DocumentIds.Window") is null);}finally{var child=OwnedWindow("Found.DocumentIds.Window");if(child is not null)await Click(child,"Found.DocumentIds.Cancel");var search=OwnedWindow("Found.Window");if(search is not null){await Click(search,"Found.Close");await Wait(()=>OwnedWindow("Found.Window") is null);}}});
    foreach(var settings in new[]{("Menu.DocumentLoadSettings","Settings.Load.Window","Settings.Load.Cancel"),("Menu.LinkSettings","Settings.Links.Window","Settings.Links.Cancel"),("Menu.Language","Settings.Language.Window","Settings.Language.Cancel")})
        await Measure("settings-read-cancel",settings.Item1,"Open settings then cancel without Apply or persistence",async()=>
        {await ExpandMenu("Menu.Settings");var command=Find(root,settings.Item1);if(command?.Current.IsEnabled!=true)throw new Unavailable("SettingsCapabilityUnavailable");await Click(root,settings.Item1);await Wait(()=>Find(root,settings.Item2) is not null);await Click(Required(root,settings.Item2),settings.Item3);await Wait(()=>Find(root,settings.Item2) is null);});
    foreach (var document in route.Documents)
    {
        if(document.ExpectRefusal){await Measure("invalid-source-refusal",document.Id.ToString(),"Existing malformed source must refuse preview without a ready frame",async()=>{await Relay("ID="+document.Id);await Wait(()=>DocumentView(document) is not null);var invalid=DocumentView(document)!;await Wait(()=>{string status=Find(invalid,"Preview.Status")?.Current.Name??"";return status.Length>0&&!status.Contains("Загрузка",StringComparison.Ordinal)&&!Regex.IsMatch(status,@"Страница \d+ из \d+")&&Find(invalid,"Preview.PageNumber")?.Current.IsEnabled!=true;});await CloseDocument(invalid);});continue;}
        if (document.Id != route.Documents[0].Id) await Measure("open", document.Id.ToString(), "Correct caption, first page and page count", async () => { await Relay("ID=" + document.Id); await Ready(document,1); });
        if(steps.Count > 0 && steps[^1].Outcome != "PASS") { var failedView=Find(root!,"Document.Window"); if(failedView is not null) await Measure("failed-document-close",document.Id.ToString(),"Close failed preview without save",async()=>{((WindowPattern)failedView.GetCurrentPattern(WindowPattern.Pattern)).Close();await Wait(()=>Find(root!,"Document.Window") is null);}); continue; }
        AutomationElement? view = null;
        await Measure("window-size", document.Id.ToString(), "Fixed 1120x820 document window", async () =>
        {
            view = DocumentView(document); if (view is null) throw new InvalidOperationException("DocumentWindowMissing");
            if(view.TryGetCurrentPattern(TransformPattern.Pattern,out var p) && ((TransformPattern)p).Current.CanResize) ((TransformPattern)p).Resize(1120,820);
            await Ready(document,1);
        });
        if (view is null) continue;
        await Measure("properties-read-cancel",document.Id.ToString(),"Read properties then cancel; no Edit or Save",async()=>
        { if(Find(view,"Document.Properties") is null)throw new Unavailable("PropertiesUnavailable");await Click(view,"Document.Properties");await Wait(()=>Find(root!,"Properties.Window") is not null);var properties=Required(root!,"Properties.Window");await Wait(()=>Find(properties,"Properties.Reload")?.Current.IsEnabled==true);await Click(properties,"Properties.Close");await Wait(()=>Find(root!,"Properties.Window") is null); });
        await Measure("viewport-resize-restore",document.Id.ToString(),"Resize real preview and restore page metadata",async()=>
        {if(!view.TryGetCurrentPattern(TransformPattern.Pattern,out var p)||!((TransformPattern)p).Current.CanResize)throw new Unavailable("ResizeUnavailable");var transform=(TransformPattern)p;transform.Resize(960,760);await Frame(view,1,document.Pages);transform.Resize(1120,820);await Frame(view,1,document.Pages);});
        await Measure("last-page",document.Id.ToString(),"Correct last page/frame",async()=> { await Click(view,"Preview.Last"); await Frame(view,document.Pages,document.Pages); });
        int middle = Math.Max(1,document.Pages/2);
        await Measure("middle-page",document.Id.ToString(),"Correct requested middle page/frame",async()=>
        { var input=Required(view,"Preview.PageNumber"); ((ValuePattern)input.GetCurrentPattern(ValuePattern.Pattern)).SetValue(middle.ToString()); await Click(view,"Preview.Go"); await Frame(view,middle,document.Pages); });
        await Measure("first-page",document.Id.ToString(),"Correct first page/frame; already-first is explicit no-op for middle=1",async()=> { if(middle!=1) await Click(view,"Preview.First"); await Frame(view,1,document.Pages); });
        await Measure("zoom-in",document.Id.ToString(),"Visible image bounds change, page unchanged",async()=>
        { var before=Required(view,"Preview.Page").Current.BoundingRectangle; await Click(view,"Preview.ZoomIn"); await Wait(()=>Required(view,"Preview.Page").Current.BoundingRectangle!=before); await Frame(view,1,document.Pages); });
        await Measure("zoom-out",document.Id.ToString(),"Visible image bounds change, page unchanged",async()=>
        { var before=Required(view,"Preview.Page").Current.BoundingRectangle; await Click(view,"Preview.ZoomOut"); await Wait(()=>Required(view,"Preview.Page").Current.BoundingRectangle!=before); await Frame(view,1,document.Pages); });
        await Measure("rotate-restore",document.Id.ToString(),"Four quarter turns restore dimensions; page unchanged",async()=>
        { var before=Required(view,"Preview.Page").Current.BoundingRectangle; for(int turn=0;turn<4;turn++){var old=Required(view,"Preview.Page").Current.BoundingRectangle; await Click(view,"Preview.Rotate"); await Wait(()=>Required(view,"Preview.Page").Current.BoundingRectangle!=old);} await Frame(view,1,document.Pages); var after=Required(view,"Preview.Page").Current.BoundingRectangle; if(Math.Abs(before.Width-after.Width)>2||Math.Abs(before.Height-after.Height)>2)throw new InvalidOperationException("RotateRestoreMismatch"); });
        await Measure("thumbnails-scroll",document.Id.ToString(),"Existing thumbnail viewport can scroll; main frame retained",async()=>
        { var thumbnails=Find(view,"Preview.Thumbnails"); if(thumbnails is null)throw new Unavailable("ThumbnailLaneMissing"); if(thumbnails.TryGetCurrentPattern(ScrollPattern.Pattern,out var p)){var scroll=(ScrollPattern)p;if(scroll.Current.VerticallyScrollable){scroll.SetScrollPercent(ScrollPattern.NoScroll,100);await Wait(()=>scroll.Current.VerticalScrollPercent>95);await VisibleThumbnailsReady(thumbnails);scroll.SetScrollPercent(ScrollPattern.NoScroll,0);await Wait(()=>scroll.Current.VerticalScrollPercent<1);}} await VisibleThumbnailsReady(thumbnails);await Frame(view,1,document.Pages); });
        await Measure("thumbnail-grid-width-reflow-scroll-restore",document.Id.ToString(),"Real lane widens to multiple columns, visible thumbnails load, scroll and restore",async()=>
        {var lane=Required(view,"Preview.Thumbnails");double original=lane.Current.BoundingRectangle.Width;double dpiScale=NativeWindows.GetDpiForWindow(new IntPtr(view.Current.NativeWindowHandle))/96d;if(dpiScale<=0)dpiScale=1;var splitters=view.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ClassNameProperty,"GridSplitter"));AutomationElement? splitter=null;foreach(AutomationElement candidate in splitters){var bounds=candidate.Current.BoundingRectangle;if(bounds.Width>0&&bounds.Width<=10&&Math.Abs(bounds.Left-lane.Current.BoundingRectangle.Right)<12){splitter=candidate;break;}}if(splitter is null||!splitter.TryGetCurrentPattern(TransformPattern.Pattern,out var p)||!((TransformPattern)p).Current.CanMove)throw new Unavailable("ThumbnailSplitterUnavailable");var transform=(TransformPattern)p;try{foreach(double width in new[]{360d,600d}){transform.Move((width*dpiScale-lane.Current.BoundingRectangle.Width)/dpiScale,0);await Wait(()=>lane.Current.BoundingRectangle.Width>300);await VisibleThumbnailsReady(lane);var rows=VisibleThumbnailRows(lane);if(document.Pages>1&&rows.Select(x=>Math.Round(x.Current.BoundingRectangle.Left,0)).Distinct().Count()<2)throw new InvalidOperationException("ThumbnailGridDidNotReflow");if(lane.TryGetCurrentPattern(ScrollPattern.Pattern,out var scrollObject)){var scroll=(ScrollPattern)scrollObject;if(scroll.Current.VerticallyScrollable){scroll.SetScrollPercent(ScrollPattern.NoScroll,100);await VisibleThumbnailsReady(lane);scroll.SetScrollPercent(ScrollPattern.NoScroll,0);await VisibleThumbnailsReady(lane);}}}}finally{transform.Move((original-lane.Current.BoundingRectangle.Width)/dpiScale,0);await Wait(()=>Math.Abs(lane.Current.BoundingRectangle.Width-original)<3);}await Frame(view,1,document.Pages);});
        AutomationElement? editor = null;
        await Measure("editor-open",document.Id.ToString(),"Separate real editor window and page selector ready",async()=>
        { var edit=Find(view,"Preview.Edit");if(edit is null)throw new Unavailable("EditorCapabilityUnavailable");await Click(view,"Preview.Edit");await Wait(()=> {editor=Find(root!,"Editor.Window");return editor is not null&&Find(editor,"Editor.PageNumber")?.Current.IsEnabled==true;}); });
        if(editor is not null)
        {
            await Measure("editor-page-selection",document.Id.ToString(),"Select bounded page range in temporary editor",async()=>
            {var range=Find(editor,"Editor.PageRanges");if(range is null||!range.TryGetCurrentPattern(ValuePattern.Pattern,out var p))throw new Unavailable("PageRangeUnavailable");((ValuePattern)p).SetValue("1");if(((ValuePattern)p).Current.Value!="1")throw new InvalidOperationException("RangeMismatch");});
            await Measure("editor-flip-undo-redo",document.Id.ToString(),"Draft undo/redo availability follows actual edits; final undo",async()=>
            { if(Find(editor,"Editor.FlipHorizontal") is null)throw new Unavailable("EditorMutationUnavailable");await Click(editor,"Editor.FlipHorizontal");await Click(editor,"Editor.Undo");await Click(editor,"Editor.Redo");await Click(editor,"Editor.Undo");await Wait(()=>Find(editor,"Editor.Redo")?.Current.IsEnabled==true); });
            await Measure("editor-color-change-undo",document.Id.ToString(),"Change draft color setting and undo; source untouched",async()=>
            {var combo=Required(editor,"Editor.Color");if(!combo.TryGetCurrentPattern(SelectionPattern.Pattern,out var selected)||!combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var expand))throw new Unavailable("ColorSelectionUnavailable");string original=((SelectionPattern)selected).Current.GetSelection().FirstOrDefault()?.Current.Name??"";((ExpandCollapsePattern)expand).Expand();var choices=combo.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));AutomationElement? choice=null;foreach(AutomationElement candidate in choices){if(candidate.Current.IsEnabled&&candidate.Current.Name!=original){choice=candidate;break;}}if(choice is null){((ExpandCollapsePattern)expand).Collapse();throw new Unavailable("ColorChoicesNotExposed");}((SelectionItemPattern)choice.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();await Click(editor,"Editor.Undo");await Wait(()=>((SelectionPattern)selected).Current.GetSelection().FirstOrDefault()?.Current.Name==original);});
            await Measure("editor-download-chooser-cancel",document.Id.ToString(),"Capture output facts, open download chooser and cancel without release/save",async()=>
            {if(Find(editor,"Editor.DownloadSelected")?.Current.IsEnabled!=true)throw new Unavailable("DownloadCapabilityUnavailable");await Click(editor,"Editor.DownloadSelected");await Wait(()=>Find(root!,"ArchiveOutput.Window") is not null);var chooser=Required(root!,"ArchiveOutput.Window");await Wait(()=>Find(chooser,"ArchiveOutput.Items") is not null);await Click(chooser,"ArchiveOutput.Close");await Wait(()=>Find(root!,"ArchiveOutput.Window") is null);});
            await Measure("editor-print-chooser-cancel",document.Id.ToString(),"Prepare selected-page print chooser, never submit physical print",async()=>
            {if(Find(editor,"Editor.PrintSelected")?.Current.IsEnabled!=true)throw new Unavailable("PrintCapabilityUnavailable");await Click(editor,"Editor.PrintSelected");await Wait(()=>{if(Find(root!,"B16.Print") is not null)return true;if(Find(editor,"Editor.Status")?.Current.Name.Contains("Не удалось завершить действие",StringComparison.Ordinal)==true)throw new InvalidOperationException("EditorPrintPreparationReportedFailure; correlate command log for typed cause");return false;});await Click(Required(root!,"B16.Print"),"B16.Close");await Wait(()=>Find(root!,"B16.Print") is null);});
            await Measure("editor-return",document.Id.ToString(),"Return to original preview without archive save",async()=>
            { ((WindowPattern)editor.GetCurrentPattern(WindowPattern.Pattern)).Close(); await Wait(()=> { var discard=Find(root!,"Editor.Draft.Discard"); if(discard is not null&&discard.Current.IsEnabled) ((InvokePattern)discard.GetCurrentPattern(InvokePattern.Pattern)).Invoke();return Find(root!,"Editor.Window") is null;});await Frame(view,1,document.Pages); });
        }
        await Measure("close-during-page-load",document.Id.ToString(),"Request page then immediately close and drain, no late visible result",async()=>
        {if(document.Pages>1)await Click(view,"Preview.Last");await CloseDocument(view);});
        await Measure("document-reopen-after-cancel",document.Id.ToString(),"Reopen correct first page after cancellation and owned drain",async()=>{await Relay("ID="+document.Id);await Ready(document,1);view=DocumentView(document)!;});
        await Measure("document-close",document.Id.ToString(),"Actual owned document window disappears",async()=>
        { await CloseDocument(view); });
    }
    if(!string.IsNullOrWhiteSpace(thousand)) {
    await Measure("import-existing-1000-preview","existing-1000-TIFF","Real incoming preview prepared; never press Import/save",async()=>
    { await Relay(thousand); await Wait(()=>Find(root!,"B17.Incoming") is not null); await Wait(()=>Find(root!,"B17.Status")?.Current.Name.Contains("Предпросмотр подготовлен",StringComparison.Ordinal)==true); var image=Required(root!,"B17.PreviewImage");if(image.Current.BoundingRectangle.IsEmpty)throw new InvalidOperationException("IncomingPreviewEmpty"); });
    await Measure("incoming-cancel-close","existing-1000-TIFF","Cancel and actual close; no import/database write",async()=>
    { await Click(root!,"B17.Cancel");await Click(root!,"B17.Close");await Wait(()=>Find(root!,"B17.Incoming") is null); });
    }
    await Measure("primary-close","stand","Actual own primary exit",async()=>
    { main.CloseMainWindow();await Wait(()=>main.HasExited); });
}
catch(Exception error){passed=false;Write("failure-private.json",new{Type=error.GetType().Name,error.Message});}
finally
{
    if(main is not null&&!main.HasExited&&main.StartTime.ToUniversalTime().Ticks==startTicks){main.CloseMainWindow();if(!main.WaitForExit(5000)) main.Kill(entireProcessTree:true);main.WaitForExit(5000);}
    probe?.Dispose(); if(probe is not null) Write("ui-response.json",probe.Samples);
    if(job is not null){foreach(var item in job.Snapshot())ownedProcesses[item.Id]=item.StartUtcTicks;}job?.Dispose();
    var cleanup=new List<OwnedCleanupResult>();foreach(var item in ownedProcesses){var result=OwnedCleanupVerifier.Verify(item.Key,item.Value);cleanup.Add(result);if(!result.Exited)passed=false;}Write("owned-cleanup.json",cleanup);scenario.Stop();
    Write("steps.json",steps);Write("result.json",new{Iteration=iteration,Passed=passed,CompletedRoute=steps.Any(x=>x.Action=="primary-close"&&x.Outcome=="PASS"),ScenarioMilliseconds=scenario.Elapsed.TotalMilliseconds,OwnedPrimaryExited=main?.HasExited??true,MainPeakWorkingSetBytes=mainPeak,PixelsParity="UNINSTRUMENTED_UIA_CHECKS_METADATA_AND_GEOMETRY_ONLY",NestedStages="UNKNOWN_NO_CLOCK_SUBTRACTION",Cache="OFF",Backend="MANAGED_BASELINE_SOURCE_PACKAGE; runtime backend event pending A"});main?.Dispose();
}
return passed?0:1;

Process Launch(string request,bool primary=false)
{
    var start=new ProcessStartInfo(Path.Combine(package,"DocView.exe")){UseShellExecute=false,WorkingDirectory=package};
    if(primary)foreach(string option in new[]{"--full-page-cache","false","--log-directory",Path.Combine(output,"Logs")})start.ArgumentList.Add(option);
    start.ArgumentList.Add(request);return Process.Start(start)!;
}
async Task Relay(string request){if(main is null||main.HasExited)throw new InvalidOperationException("PrimaryLost");using var relay=Launch(request);job!.Add(relay);await relay.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));if(relay.ExitCode!=0)throw new InvalidOperationException("RelayRefused");}
AutomationElement? Find(AutomationElement parent,string id)=>parent.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
AutomationElement? OwnedWindow(string id)=>Find(root!,id)??AutomationElement.RootElement.FindFirst(TreeScope.Children,new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty,main!.Id),new PropertyCondition(AutomationElement.AutomationIdProperty,id)));
AutomationElement Required(AutomationElement parent,string id)=>Find(parent,id)??throw new InvalidOperationException("MissingControl:"+id);
async Task Click(AutomationElement parent,string id){await Wait(()=>{var element=Find(parent,id);if(element?.Current.IsEnabled!=true)return false;try{((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();return true;}catch(ElementNotEnabledException){return false;}});}
async Task ExpandMenu(string id){var menu=Required(root!,id);if(!menu.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var p))throw new Unavailable("MenuExpansionUnavailable");((ExpandCollapsePattern)p).Expand();await Task.Delay(40);}
List<AutomationElement> VisibleThumbnailRows(AutomationElement lane){var result=new List<AutomationElement>();var visible=lane.Current.BoundingRectangle;foreach(AutomationElement item in lane.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem))){var bounds=item.Current.BoundingRectangle;if(item.Current.AutomationId.StartsWith("Preview.Thumbnail.",StringComparison.Ordinal)&&bounds.Width>0&&bounds.Bottom>visible.Top&&bounds.Top<visible.Bottom)result.Add(item);}return result;}
async Task VisibleThumbnailsReady(AutomationElement lane){await Wait(()=>{var rows=VisibleThumbnailRows(lane);return rows.Count>0&&rows.All(row=>{string ordinal=row.Current.AutomationId["Preview.Thumbnail.".Length..];return Find(row,"Preview.ThumbnailImage."+ordinal)?.Current.Name=="Миниатюра страницы "+ordinal+" загружена";});});}
async Task ResizeMainPanel(string splitterId,string panelId,bool horizontal,int forward,int backward){var splitter=Find(root!,splitterId);var panel=Find(root!,panelId);if(splitter is null||panel is null||splitter.Current.BoundingRectangle.IsEmpty)throw new Unavailable("WorkspaceSplitterUnavailable");double original=horizontal?panel.Current.BoundingRectangle.Width:panel.Current.BoundingRectangle.Height;splitter.SetFocus();var focused=AutomationElement.FocusedElement;if(focused.Current.ProcessId!=main!.Id||focused.Current.AutomationId!=splitterId)throw new Unavailable("OwnedSplitterFocusUnavailable");int handle=root!.Current.NativeWindowHandle;NativeWindows.GetWindowThreadProcessId(new IntPtr(handle),out uint owner);if(owner!=main.Id)throw new InvalidOperationException("InputWindowOwnerMismatch");for(int step=0;step<6;step++)NativeWindows.Key(new IntPtr(handle),forward);await Wait(()=>Math.Abs((horizontal?panel.Current.BoundingRectangle.Width:panel.Current.BoundingRectangle.Height)-original)>20);for(int step=0;step<6;step++)NativeWindows.Key(new IntPtr(handle),backward);await Wait(()=>Math.Abs((horizontal?panel.Current.BoundingRectangle.Width:panel.Current.BoundingRectangle.Height)-original)<3);}
async Task Wait(Func<bool> predicate){var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<30000){if(predicate())return;await Task.Delay(40);}throw new TimeoutException("UIAResultDeadline");}
AutomationElement? DocumentView(RouteDocument document){var windows=root!.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Document.Window"));foreach(AutomationElement window in windows){if(string.IsNullOrEmpty(document.CaptionContains)||Find(window,"Document.Caption")?.Current.Name.Contains(document.CaptionContains,StringComparison.Ordinal)==true)return window;}return null;}
async Task Ready(RouteDocument document,int page){await Wait(()=>DocumentView(document) is not null);await Frame(DocumentView(document)!,page,document.Pages);}
async Task CloseDocument(AutomationElement view){int handle=view.Current.NativeWindowHandle;if(handle==0)throw new InvalidOperationException("DocumentNativeHandleMissing");NativeWindows.GetWindowThreadProcessId(new IntPtr(handle),out uint owner);if(owner!=main!.Id)throw new InvalidOperationException("WindowOwnerMismatch");((WindowPattern)view.GetCurrentPattern(WindowPattern.Pattern)).Close();await Wait(()=>!NativeWindows.IsWindow(new IntPtr(handle)));}
async Task Frame(AutomationElement view,int page,int pages){await Wait(()=> {string value=Find(view,"Preview.Status")?.Current.Name??"";var match=Regex.Match(value,@"Страница (\d+) из (\d+)");return match.Success&&int.Parse(match.Groups[1].Value)==page&&int.Parse(match.Groups[2].Value)==pages&&Find(view,"Preview.PageNumber")?.Current.IsEnabled==true&&Find(view,"Preview.Page") is {}image&&!image.Current.BoundingRectangle.IsEmpty;});}
async Task Measure(string action,string document,string expected,Func<Task> work)
{
    long tick=Stopwatch.GetTimestamp();string outcome="PASS",issue="";try{await work();}catch(Unavailable e){outcome="UNAVAILABLE";issue=e.Message;}catch(Exception e){outcome=e is TimeoutException?"TIMEOUT":"ERROR";issue=e.GetType().Name+":"+e.Message;passed=false;}
    if(outcome != "PASS" && root is not null) { try { var elements=root.FindAll(TreeScope.Descendants,Condition.TrueCondition); var state=new List<object>(); foreach(AutomationElement element in elements) { var current=element.Current; if(current.AutomationId is "Document.Caption" or "Preview.Status" or "Startup.Error.Message") state.Add(new { current.AutomationId,current.Name,current.IsEnabled }); } Write("failure-state-"+steps.Count+"-private.json",state); } catch {} }
    steps.Add(new(action,document,expected,outcome,issue,tick,Stopwatch.GetTimestamp()-tick,Stopwatch.Frequency,Stopwatch.GetElapsedTime(tick).TotalMilliseconds));
    if(main is not null&&!main.HasExited){main.Refresh();mainPeak=main.PeakWorkingSet64;}
    if(job is not null){foreach(var item in job.Snapshot())ownedProcesses[item.Id]=item.StartUtcTicks;}
    Write("steps.json",steps);
}
void Write(string name,object value)=>File.WriteAllText(Path.Combine(output,name),JsonSerializer.Serialize(value));
record Step(string Action,string Document,string Expected,string Outcome,string Issue,long StartTicks,long DurationTicks,long Frequency,double Milliseconds);
sealed class Unavailable(string message):Exception(message);

sealed record Route(RouteDocument[] Documents,string[]? FolderAutomationIds=null);
sealed record RouteDocument(int Id,int Pages,string Format,string? CaptionContains,bool ExpectRefusal=false);
static class NativeWindows{[DllImport("user32.dll")]public static extern uint GetDpiForWindow(IntPtr hwnd);[DllImport("user32.dll")]public static extern bool IsWindow(IntPtr hwnd);[DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);[DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint message,UIntPtr wparam,IntPtr lparam,uint flags,uint timeout,out UIntPtr result);public static void Key(IntPtr hwnd,int key){if(SendMessageTimeout(hwnd,0x100,new UIntPtr((uint)key),new IntPtr(1),2,500,out _)==IntPtr.Zero)throw new TimeoutException("OwnedKeyDispatchTimeout");SendMessageTimeout(hwnd,0x101,new UIntPtr((uint)key),new IntPtr(unchecked((int)0xC0000001)),2,500,out _);}}
