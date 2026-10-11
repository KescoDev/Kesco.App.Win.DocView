using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Point=System.Windows.Point;

if(args.Length==1&&args[0]=="--self-test-cleanup")return OwnedCleanupVerifier.SelfTest();
if(args.Length==1&&args[0]=="--self-test-acceptance")return AcceptanceManifest.SelfTest();
if(args.Length==1&&args[0]=="--self-test-layout-preferences")return LayoutPreferenceSnapshot.SelfTest();
if(args.Length==1&&args[0]=="--self-test-window-elevation")return OwnedWindowElevation.SelfTest();
if(args.Length==1&&args[0]=="--self-test-thumbnail-state")return ThumbnailStateSnapshot.SelfTest();
if(args.Length==1&&args[0]=="--self-test-thumbnail-realization")return await ThumbnailStateRegression.Run();
if(args.Length==1&&args[0]=="--self-test-resize-failure-receipt")return ResizeFailureEvidence.SelfTest();
if(args.Length==1&&args[0]=="--self-test-physical-gestures")return await PhysicalGestureRegression.Run();
if(args.Length==3&&args[0]=="--trace-physical-gestures")return await PhysicalGestureRegression.Run(Path.GetFullPath(args[1]),args[2]=="--framework--"?null:Path.GetFullPath(args[2]));
if(args.Length==1&&args[0]=="--self-test-aligned-render")return RenderedReferenceComparison.SelfTest();
if(args.Length==7&&args[0]=="--independent-conversion"){try{await IndependentConversionProof.Verify(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),Path.GetFullPath(args[3]),args[4]=="all",int.Parse(args[5]),Path.GetFullPath(args[6]));return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}}
if(args.Length==1&&args[0]=="--self-test-owned-output-menus"){try{return await OwnedEditorMenuRegression.Run();}catch(Exception error){Console.Error.WriteLine(error);return 1;}}
if(args.Length==3&&args[0]=="--source-menu-guard")return await SourceMenuGuardProof.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]));
if(args.Length==4&&args[0]=="--displayed-pdf-proof"){try{return await ExternalSourceProof.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),Path.GetFullPath(args[3]));}catch(Exception error){Console.Error.WriteLine(error);return 1;}}
if(args.Length==3&&args[0]=="--probe-backend")return await BackendIdentityProbe.Run(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]));
if(args.Length==8&&args[0]=="--content-probe"){
    try{
    var frame=await ContentFrameProbe.Read(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]),int.Parse(args[3]),args[4],int.Parse(args[6]),int.Parse(args[7]));
    File.WriteAllText(Path.GetFullPath(args[5]),JsonSerializer.Serialize(new{frame.PageCount,frame.Width,frame.Height,frame.PixelsSha256,frame.NativeGeometry,frame.OwnedResources,Pixels=frame.RawPixels}));return 0;
    }catch(Exception error){try{File.WriteAllText(Path.GetFullPath(args[5]),JsonSerializer.Serialize(new{Outcome="ERROR",Type=error.GetType().Name,Reason=error.Message}));}catch{}return 1;}
}
if (args.Length != 5) return 2;
string package = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]), thousand = args[2] == "--none--" ? "" : Path.GetFullPath(args[2]);
int iteration = int.Parse(args[3]); Directory.CreateDirectory(output);
var steps = new List<Step>(); Process? main = null; OwnedJob? job = null; long startTicks = 0;
AutomationElement? root = null; var scenario = Stopwatch.StartNew();
bool passed = true; long? mainPeak = null; UiResponsivenessProbe? probe = null; OwnedResourceProbe? resources=null; var route = JsonSerializer.Deserialize<Route>(File.ReadAllText(args[4]), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("RouteMissing"); if(route.Documents.Length == 0) throw new InvalidDataException("EmptyRoute");
var ownedProcesses=new Dictionary<int,long>(); bool comparable=true;
if(route.Module is not ("Full" or "CoreGui" or "PhysicalResize" or "OutputMenus" or "OutputGuards" or "GestureSequence" or "CloseLifecycle"))throw new InvalidDataException("UnknownRouteModule");
if(route.Module=="CloseLifecycle"&&(route.Documents.Length!=1||route.Documents[0].Pages<2||route.CloseIterations is <1 or >30||route.MouseResize||route.TemporaryExport||thousand.Length>0))throw new InvalidDataException("CloseLifecycleRequiresOneMultipageDocumentAndBoundedIndependentRoute");
if(route.Module=="Full"&&!route.MouseResize)throw new InvalidDataException("FullRouteCannotOmitRequiredPhysicalResize; declare CoreGui module instead");
if(route.Module=="Full"&&!route.TemporaryExport)throw new InvalidDataException("FullRouteCannotOmitRequiredExport; use declared GestureSequence for diagnosis");
if(route.Module=="GestureSequence"&&(!route.MouseResize||route.TemporaryExport))throw new InvalidDataException("GestureSequenceRequiresPhysicalInputAndSeparateExportAcceptance");
if(route.Module=="CoreGui"&&route.MouseResize)throw new InvalidDataException("CoreGuiRequiresSeparatePhysicalInvocation");
if(route.Module=="PhysicalResize"&&(route.Documents.Length!=1||!route.MouseResize||route.PhysicalSurface is not ("Preview" or "Editor")))throw new InvalidDataException("PhysicalPilotRequiresOneDocumentAndDeclaredSurface");
if((route.Module is "OutputMenus" or "OutputGuards")&&(route.Documents.Length!=1||route.MouseResize||route.Documents[0].Pages<2))throw new InvalidDataException("OutputPilotRequiresOneMultipageDocumentAndSeparatePhysicalInvocation");
var expectedActions=AcceptanceManifest.Build(route,!string.IsNullOrWhiteSpace(thousand));Write("expected-actions.json",expectedActions);
try
{
    if(route.Module is "OutputMenus" or "OutputGuards")Write("native-menu-proof-admission.json",SourceMenuGuardProof.Admit(route.RevisionGuardEvidence,package));
    int ownSession = Process.GetCurrentProcess().SessionId;
    foreach (var existing in Process.GetProcessesByName("DocView"))
        using (existing) if (existing.SessionId == ownSession) throw new InvalidOperationException("ExistingResidentNotOwned");
    await Measure("startup", "stand", "Owned main and declared first document frame", async () =>
    {
        main = Launch("ID=" + route.Documents[0].Id, primary: true); startTicks = main.StartTime.ToUniversalTime().Ticks;
        job = new OwnedJob(main); probe = new UiResponsivenessProbe(main);resources=new OwnedResourceProbe(job,main.SessionId);
        Write("owned-process.json", new { main.Id, StartUtcTicks = startTicks, main.SessionId });
        await Wait(() => { root = AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(
            new PropertyCondition(AutomationElement.ProcessIdProperty, main.Id), new PropertyCondition(AutomationElement.AutomationIdProperty, "DocView.MainWindow"))); return root is not null; });
        if(root!.TryGetCurrentPattern(WindowPattern.Pattern,out var mainWindow))((WindowPattern)mainWindow).SetWindowVisualState(WindowVisualState.Normal);
        if (root!.TryGetCurrentPattern(TransformPattern.Pattern, out var transform) && ((TransformPattern)transform).Current.CanResize) ((TransformPattern)transform).Resize(1600, 960);
        if (root!.TryGetCurrentPattern(TransformPattern.Pattern, out var placement) && ((TransformPattern)placement).Current.CanMove) ((TransformPattern)placement).Move(20,20);
        Write("main-window-geometry.json",new{Actual=root.Current.BoundingRectangle,InputCoordinates="UIA physical screen coordinates; owned main placed at 20,20 before route"});
        await Ready(route.Documents[0], 1);
    });
    if (main is null || root is null) throw new InvalidOperationException("PrimaryUnavailable");
    var news=OwnedWindow("Settings.News.Window");
    await Measure("startup-news-close","stand","Close owned informational window without preferences change",async()=>{if(news is null)throw new NotApplicable("StartupNewsAbsent");await Click(news,"Settings.News.Close");await Wait(()=>OwnedWindow("Settings.News.Window") is null,"startup-news-closed");},"OPTIONAL_DECLARED");
    if(route.Module=="CloseLifecycle"){
        var document=route.Documents.Single();
        for(int cycle=1;cycle<=route.CloseIterations;cycle++){
            var view=DocumentView(document)??throw new InvalidOperationException("CloseLifecycleDocumentMissing");
            await Measure("close-during-page-load-"+cycle,document.Id.ToString(),"One last-page invoke followed by one UIA close; no retry",async()=>{await Click(view,"Preview.Last");await CloseDocument(view);});
            if(steps[^1].Outcome!="PASS")throw new InvalidOperationException("CloseLifecycleStoppedAtFirstFailure");
            await Measure("reopen-after-close-"+cycle,document.Id.ToString(),"New document opens first page after actual HWND destruction",async()=>{await Relay("ID="+document.Id);await Ready(document,1);});
            if(steps[^1].Outcome!="PASS")throw new InvalidOperationException("CloseLifecycleStoppedAtFirstReopenFailure");
        }
        await Measure("document-close",document.Id.ToString(),"Close final owned diagnostic document",async()=>{await CloseDocument(DocumentView(document)!);});
    }else if(route.Module=="PhysicalResize"){
        var document=route.Documents[0];var view=DocumentView(document)??throw new InvalidOperationException("PhysicalDocumentMissing");
        await Measure("physical-window-placement",document.Id.ToString(),"Normalize only owned document placement and ready identity",async()=>{
            var transform=(TransformPattern)view.GetCurrentPattern(TransformPattern.Pattern);transform.Resize(1120,820);if(transform.Current.CanMove)transform.Move(20,20);await Frame(view,1,document.Pages);
        });
        if(route.PhysicalSurface=="Preview")
            await Measure("preview-mouse-resize-release-cancel",document.Id.ToString(),"Focused physical release/cancel and bounded original state restoration",async()=>{await MouseLane(view,"Preview.Thumbnails",document.Id.ToString());await Frame(view,1,document.Pages);});
        else{
            AutomationElement? editor=null;
            await Measure("editor-open",document.Id.ToString(),"Owned editor ready",async()=>{await Click(view,"Preview.Edit");await Wait(()=>{editor=OwnedWindow("Editor.Window");return editor is not null&&Find(editor,"Editor.PageNumber")?.Current.IsEnabled==true;});});
            if(editor is not null){
                await Measure("editor-mouse-resize-release-cancel",document.Id.ToString(),"Focused editor splitter release/cancel and bounded original state restoration",async()=>{await MouseLane(editor,"Editor.Thumbnails",document.Id.ToString());});
                await Measure("editor-return",document.Id.ToString(),"Close unmodified owned editor",async()=>{((WindowPattern)editor.GetCurrentPattern(WindowPattern.Pattern)).Close();await Wait(()=>Find(root!,"Editor.Window") is null);await Frame(view,1,document.Pages);});
            }
        }
        await Measure("physical-final-frame-identity",document.Id.ToString(),"Same first page and image metadata after bounded physical cleanup",async()=>{await Frame(view,1,document.Pages);});
        await Measure("document-close",document.Id.ToString(),"Close owned physical pilot document",async()=>{await CloseDocument(view);});
    }else if(route.Module is "OutputMenus" or "OutputGuards"){
        var document=route.Documents.Single();var view=DocumentView(document)??throw new InvalidOperationException("OutputDocumentMissing");AutomationElement? editor=null;
        await Measure("editor-open",document.Id.ToString(),"Open owned editor for focused context-menu route",async()=>{await Click(view,"Preview.Edit");await Wait(()=>{editor=OwnedWindow("Editor.Window");return editor is not null&&Find(editor,"Editor.PageNumber")?.Current.IsEnabled==true;});});
        if(editor is not null){
            await Measure("editor-page-selection",document.Id.ToString(),"Apply actual one-page selection through focused range input",async()=>{await MenuRoute(editor,new List<object>()).SelectRange("1",1);});
            foreach(string surface in new[]{"Page","Thumbnail"}){
                if(route.Module=="OutputMenus")foreach(string group in new[]{"Download","Print"})foreach(bool selected in new[]{true,false})
                    await Measure("output-menu-"+surface+"-"+group+"-"+(selected?"Selected":"All"),document.Id.ToString(),"Open actual owned context menu, expand group, invoke and cancel chooser",async()=>{await OutputChooser(editor,surface,group,selected);});
                await Measure("output-guard-empty-"+surface,document.Id.ToString(),"No selected pages disables selected commands without invoking them",async()=>{await OutputGuard(editor,surface,false);});
                await Measure("output-guard-revision-"+surface,document.Id.ToString(),"Mutated graph invalidates the already-open captured command scope",async()=>{await OutputGuard(editor,surface,true);});
            }
            if(route.Module=="OutputMenus"&&route.TemporaryExport)foreach(bool selected in new[]{true,false})
                await Measure("output-content-"+(selected?"Selected":"All"),document.Id.ToString(),"Actual unique local PDF page count proves selected versus all semantics",async()=>{await TemporaryExport(editor,document,selected,selected?"Page":"Thumbnail");});
            await Measure("editor-return",document.Id.ToString(),"Close owned draft without archive save",async()=>{((WindowPattern)editor.GetCurrentPattern(WindowPattern.Pattern)).Close();await Wait(()=>{var discard=OwnedWindow("Editor.Draft.Discard")??Find(root!,"Editor.Draft.Discard");if(discard?.Current.IsEnabled==true)((InvokePattern)discard.GetCurrentPattern(InvokePattern.Pattern)).Invoke();return OwnedWindow("Editor.Window") is null;});await Frame(view,1,document.Pages);});
        }
        await Measure("document-close",document.Id.ToString(),"Close owned output pilot document",async()=>{await CloseDocument(view);});
    }else{
    if(route.FolderAutomationIds is { Length: >0 }) foreach(string folderId in route.FolderAutomationIds)
        await Measure("folder-navigation",folderId,"Select authorized folder and wait for actual command drain",async()=>{var folder=Find(root,"Archive.Folders");if(folder is null)throw new Unavailable("FolderTreeUnavailable");var item=Find(folder,folderId);if(item is null||!item.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var p))throw new Unavailable("FolderNotRealizedOrUnavailable");((SelectionItemPattern)p).Select();await Wait(()=>Find(root,"Archive.Cancel")?.Current.IsEnabled!=true&&Find(root,"Archive.Documents") is not null);});
    await Measure("main-drag-close-owned-document","stand","Close read-only child before testing unobstructed main panels",async()=>{var child=DocumentView(route.Documents[0]);if(child is null)throw new Unavailable("InitialDocumentMissingBeforeMainDrag");await CloseDocument(child);});
    await Measure("main-panel-width-resize-restore","stand","Actual navigation/document splitter keyboard route, geometry restored",async()=>{await ResizeMainPanel("Layout.DocumentSplitter","Archive.Folders",true,0x27,0x25);});
    await Measure("main-panel-height-resize-restore","stand","Actual tree/list splitter keyboard route, geometry restored",async()=>{await ResizeMainPanel("Layout.TreeSplitter","Archive.Folders",false,0x28,0x26);});
    if(route.MouseResize){
        await Measure("main-panel-mouse-width","stand","Owned physical drag width and bounded restore",async()=>{await MouseMain("Layout.DocumentSplitter","Archive.Folders",true);});
        await Measure("main-panel-mouse-height","stand","Owned physical drag height and bounded restore",async()=>{await MouseMain("Layout.TreeSplitter","Archive.Folders",false);});
        await Measure("main-frame-mouse-resize","stand","Owned physical frame sizing and bounded restore",async()=>{await MouseFrame(root!);});

    }
        await Measure("main-drag-reopen-owned-document","stand","Reopen identical read-only document after main gestures",async()=>{await Relay("ID="+route.Documents[0].Id);await Ready(route.Documents[0],1);});
    await Measure("search-open-cancel","stand","Search criteria load and actual close, no saved query write",async()=>
    {AutomationElement? search=null;try{await Click(root,"Archive.SearchFound");await Wait(()=>OwnedWindow("Found.Window") is not null,"general-search-owned-window");search=OwnedWindow("Found.Window")!;await Wait(()=>Find(search,"Found.Options")?.Current.IsEnabled==true,"general-search-options-enabled");}finally{search??=OwnedWindow("Found.Window");if(search is not null){await Click(search,"Found.Close");await Wait(()=>OwnedWindow("Found.Window") is null,"general-search-owned-close",10000);}}});
    await Measure("search-by-id-draft-cancel","stand","Load ID-search route then cancel without modifying saved queries",async()=>
    {await ExpandMenu("Menu.Document");await Click(root,"Menu.FindDocument");try{await Wait(()=>OwnedWindow("Found.Window") is not null,"id-search-window-open");await Wait(()=>OwnedWindow("Found.DocumentIds.Window") is not null||Find(OwnedWindow("Found.Window")!,"Found.Options")?.Current.IsEnabled==true,"id-search-initial-child-or-enabled-options");var child=OwnedWindow("Found.DocumentIds.Window");if(child is null){var summary=Required(OwnedWindow("Found.Window")!,"Found.Summary");var links=summary.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));if(links.Count!=1)throw new Unavailable("IdDraftSummaryNotUniquelyEditable");((InvokePattern)links[0].GetCurrentPattern(InvokePattern.Pattern)).Invoke();await Wait(()=>OwnedWindow("Found.DocumentIds.Window") is not null,"id-search-explicit-summary-editor");child=OwnedWindow("Found.DocumentIds.Window")!;}await Click(child,"Found.DocumentIds.Cancel");await Wait(()=>OwnedWindow("Found.DocumentIds.Window") is null,"id-search-child-closed");}finally{var child=OwnedWindow("Found.DocumentIds.Window");if(child is not null)await Click(child,"Found.DocumentIds.Cancel");var search=OwnedWindow("Found.Window");if(search is not null){await Click(search,"Found.Close");await Wait(()=>OwnedWindow("Found.Window") is null,"id-search-parent-closed");}}});
    foreach(var settings in new[]{("Menu.DocumentLoadSettings","Settings.Load.Window","Settings.Load.Cancel"),("Menu.LinkSettings","Settings.Links.Window","Settings.Links.Cancel"),("Menu.Language","Settings.Language.Window","Settings.Language.Cancel")})
        await Measure("settings-read-cancel",settings.Item1,"Open settings then cancel without Apply or persistence",async()=>
        {await ExpandMenu("Menu.Settings");var command=Find(root,settings.Item1);if(command?.Current.IsEnabled!=true)throw new Unavailable("SettingsCapabilityUnavailable");try{await Click(root,settings.Item1);await Wait(()=>OwnedWindow(settings.Item2) is not null,"settings-owned-open:"+settings.Item2);}finally{var window=OwnedWindow(settings.Item2);if(window is not null){await Click(window,settings.Item3);await Wait(()=>OwnedWindow(settings.Item2) is null,"settings-owned-close:"+settings.Item2,10000);}}});
    foreach (var document in route.Documents)
    {
        if(document.ExpectRefusal){await Measure("invalid-source-refusal",document.Id.ToString(),"Existing malformed source must refuse preview without a ready frame",async()=>{await Relay("ID="+document.Id);await Wait(()=>DocumentView(document) is not null);var invalid=DocumentView(document)!;await Wait(()=>{string status=Find(invalid,"Preview.Status")?.Current.Name??"";return status.Length>0&&!status.Contains("Загрузка",StringComparison.Ordinal)&&!Regex.IsMatch(status,@"Страница \d+ из \d+")&&Find(invalid,"Preview.PageNumber")?.Current.IsEnabled!=true;});await CloseDocument(invalid);},"EXPECTED_NEGATIVE");continue;}
        if (document.Id != route.Documents[0].Id) await Measure("open", document.Id.ToString(), "Correct caption, first page and page count", async () => { await Relay("ID=" + document.Id); await Ready(document,1); });
        if(document.Id != route.Documents[0].Id && steps.Count > 0 && steps[^1].Outcome != "PASS") { var failedView=Find(root!,"Document.Window"); if(failedView is not null) await Measure("failed-document-close",document.Id.ToString(),"Close failed preview without save",async()=>{((WindowPattern)failedView.GetCurrentPattern(WindowPattern.Pattern)).Close();await Wait(()=>Find(root!,"Document.Window") is null);},"RECOVERY"); continue; }
        AutomationElement? view = null;
        await Measure("window-size", document.Id.ToString(), "Fixed 1120x820 document window", async () =>
        {
            view = DocumentView(document); if (view is null) throw new InvalidOperationException("DocumentWindowMissing");
            if(view.TryGetCurrentPattern(TransformPattern.Pattern,out var p) && ((TransformPattern)p).Current.CanResize) ((TransformPattern)p).Resize(1120,820);
            await Ready(document,1);
        });
        if (view is null) continue;
        if(route.MouseResize)await Measure("preview-mouse-resize-release-cancel",document.Id.ToString(),"Actual held mouse preview splitter, final/cancel geometry and frame",async()=>{await MouseLane(view,"Preview.Thumbnails",document.Id.ToString());await Frame(view,1,document.Pages);});
        if(route.MouseResize)await Measure("document-frame-mouse-resize",document.Id.ToString(),"Owned document frame sizing and restored metadata",async()=>{await MouseFrame(view);await Frame(view,1,document.Pages);});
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
        { var edit=Find(view,"Preview.Edit");if(edit is null)throw new Unavailable("EditorCapabilityUnavailable");await Click(view,"Preview.Edit");await Wait(()=> {editor=OwnedWindow("Editor.Window");return editor is not null&&Find(editor,"Editor.PageNumber")?.Current.IsEnabled==true;},"owned-editor-ready"); });
        if(editor is not null)
        {
            if(route.MouseResize)await Measure("editor-mouse-resize-release-cancel",document.Id.ToString(),"Actual held mouse editor thumbnail splitter; state restored",async()=>{await MouseLane(editor,"Editor.Thumbnails",document.Id.ToString());});
            await Measure("editor-page-selection",document.Id.ToString(),"Select bounded page range in temporary editor",async()=>
            {await MenuRoute(editor,new List<object>()).SelectRange("1",1);});
            await Measure("editor-flip-undo-redo",document.Id.ToString(),"Draft undo/redo availability follows actual edits; final undo",async()=>
            { if(Find(editor,"Editor.FlipHorizontal") is null)throw new Unavailable("EditorMutationUnavailable");await Click(editor,"Editor.FlipHorizontal");await Click(editor,"Editor.Undo");await Click(editor,"Editor.Redo");await Click(editor,"Editor.Undo");await Wait(()=>Find(editor,"Editor.Redo")?.Current.IsEnabled==true); });
            await Measure("editor-color-change-undo",document.Id.ToString(),"Change draft color setting and undo; source untouched",async()=>
            {var combo=Required(editor,"Editor.Color");if(!combo.TryGetCurrentPattern(SelectionPattern.Pattern,out var selected)||!combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var expand))throw new Unavailable("ColorSelectionUnavailable");string original=((SelectionPattern)selected).Current.GetSelection().FirstOrDefault()?.Current.Name??"";((ExpandCollapsePattern)expand).Expand();var choices=combo.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));AutomationElement? choice=null;foreach(AutomationElement candidate in choices){if(candidate.Current.IsEnabled&&candidate.Current.Name!=original){choice=candidate;break;}}if(choice is null){((ExpandCollapsePattern)expand).Collapse();throw new Unavailable("ColorChoicesNotExposed");}((SelectionItemPattern)choice.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();await Click(editor,"Editor.Undo");await Wait(()=>((SelectionPattern)selected).Current.GetSelection().FirstOrDefault()?.Current.Name==original);});
            await Measure("editor-download-chooser-cancel",document.Id.ToString(),"Capture output facts, open download chooser and cancel without release/save",async()=>
            {await InvokeEditorOutput(editor,"Download");await Wait(()=>OwnedWindow("ArchiveOutput.Window") is not null);var chooser=OwnedWindow("ArchiveOutput.Window")!;await Wait(()=>Find(chooser,"ArchiveOutput.Items") is not null);await Click(chooser,"ArchiveOutput.Close");await Wait(()=>OwnedWindow("ArchiveOutput.Window") is null);});
            if(route.TemporaryExport)await Measure("temporary-convert-reopen-content",document.Id.ToString(),"Publish one selected page to unique owned local PDF, reopen and verify rendered content",async()=>{await TemporaryExport(editor,document);});
            await Measure("editor-print-chooser-cancel",document.Id.ToString(),"Prepare selected-page print chooser, never submit physical print",async()=>
            {await InvokeEditorOutput(editor,"Print",surface:"Thumbnail");await Wait(()=>{if(OwnedWindow("B16.Print") is not null)return true;if(Find(editor,"Editor.Status")?.Current.Name.Contains("Не удалось завершить действие",StringComparison.Ordinal)==true)throw new InvalidOperationException("EditorPrintPreparationReportedFailure; correlate command log for typed cause");return false;});await Click(OwnedWindow("B16.Print")!,"B16.Close");await Wait(()=>OwnedWindow("B16.Print") is null);});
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
    }
    await Measure("primary-close","stand","Actual own primary exit",async()=>
    { NativeWindows.CheckOwned(main,startTicks,new IntPtr(root.Current.NativeWindowHandle),false);((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).Close();await Wait(()=>main.HasExited,"actual-owned-main-window-exit"); });
}
catch(Exception error){passed=false;Write("failure-private.json",new{Type=error.GetType().Name,error.Message});}
finally
{
    var cleanupErrors=new List<string>();
    try
    {
        try { if(main is not null&&!main.HasExited&&main.StartTime.ToUniversalTime().Ticks==startTicks){main.Refresh();main.CloseMainWindow();if(!main.WaitForExit(5000))main.Kill();main.WaitForExit(5000);} }
        catch(Exception e){passed=false;cleanupErrors.Add("Primary:"+e.GetType().Name);}
        try { resources?.Dispose();if(resources is not null)Write("owned-resources.json",resources.Receipt()); }
        catch(Exception e){passed=false;cleanupErrors.Add("Resources:"+e.GetType().Name);}
        try { probe?.Dispose();if(probe is not null)Write("ui-response.json",probe.Samples); }
        catch(Exception e){passed=false;cleanupErrors.Add("ResponseProbe:"+e.GetType().Name);}
    }
    finally
    {
        try{if(job is not null){foreach(var item in job.Snapshot())ownedProcesses[item.Id]=item.StartUtcTicks;}}
        catch(Exception e){passed=false;cleanupErrors.Add("IdentitySnapshot:"+e.GetType().Name);}
        finally{job?.Dispose();}
    }
    Write("cleanup-errors.json",cleanupErrors);
    var cleanup=new List<OwnedCleanupResult>();foreach(var item in ownedProcesses){var result=OwnedCleanupVerifier.Verify(item.Key,item.Value);cleanup.Add(result);if(!result.Exited)passed=false;}Write("owned-cleanup.json",cleanup);scenario.Stop();var acceptance=AcceptanceManifest.Evaluate(expectedActions,steps,comparable);passed=passed&&acceptance.AllRequiredActionsPassed;Write("acceptance.json",acceptance);
    Write("steps.json",steps);
    Write("result.json",new{Iteration=iteration,Module=route.Module,GlobalFullRouteAcceptance=route.Module=="Full"&&acceptance.AllRequiredActionsPassed,Passed=passed,AllRequiredActionsPassed=acceptance.AllRequiredActionsPassed,Comparable=comparable,CompletedRoute=steps.Any(x=>x.Action=="primary-close"&&x.Outcome=="PASS"),ScenarioMilliseconds=scenario.Elapsed.TotalMilliseconds,OwnedPrimaryExited=main?.HasExited??true,MainPeakWorkingSetBytes=mainPeak,PixelsParity="UNINSTRUMENTED_UIA_CHECKS_METADATA_AND_GEOMETRY_ONLY",NestedStages="UNKNOWN_NO_CLOCK_SUBTRACTION",Cache="OFF",Backend="UNKNOWN_UNTIL_CORRELATED_RUNTIME_IDENTITY"});main?.Dispose();
}
return passed?0:1;

Process Launch(string request,bool primary=false)
{
    var start=new ProcessStartInfo(Path.Combine(package,"DocView.exe")){UseShellExecute=false,WorkingDirectory=package};
    if(primary)foreach(string option in new[]{"--full-page-cache","false","--log-directory",Path.Combine(output,"Logs")})start.ArgumentList.Add(option);
    start.ArgumentList.Add(request);return Process.Start(start)!;
}
async Task Relay(string request){if(main is null||main.HasExited)throw new InvalidOperationException("PrimaryLost");using var relay=Launch(request);job!.Add(relay);await relay.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));if(relay.ExitCode!=0)throw new InvalidOperationException("RelayRefused");}
AutomationElement? Find(AutomationElement parent,string id){
    var match=parent.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
    if(match is not null||parent!=root||main is null||main.HasExited)return match;
    // Modeless owned windows can be desktop siblings instead of UIA descendants of MainWindow.
    foreach(AutomationElement window in AutomationElement.RootElement.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ProcessIdProperty,main.Id))){
        if(window.Current.AutomationId==id)return window;
        match=window.FindFirst(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty,main.Id),new PropertyCondition(AutomationElement.AutomationIdProperty,id)));
        if(match is not null)return match;
    }return null;
}
AutomationElement? OwnedWindow(string id)=>Find(root!,id)??AutomationElement.RootElement.FindFirst(TreeScope.Children,new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty,main!.Id),new PropertyCondition(AutomationElement.AutomationIdProperty,id)));
AutomationElement Required(AutomationElement parent,string id)=>Find(parent,id)??throw new InvalidOperationException("MissingControl:"+id);
OwnedEditorMenu MenuRoute(AutomationElement editor,List<object> events)=>new(main!,startTicks,editor,value=>{events.Add(value);});
async Task OutputChooser(AutomationElement editor,string surface,string group,bool selected)
{
    string id=group=="Download"?"ArchiveOutput.Window":"B16.Print",close=group=="Download"?"ArchiveOutput.Close":"B16.Close";string primary="",cleanup="";
    try{await InvokeEditorOutput(editor,group,selected,surface);await Wait(()=>OwnedWindow(id) is not null,"output-chooser-ready:"+id,30000);}
    catch(Exception error){primary=error.ToString();throw;}
    finally{
        try{var chooser=OwnedWindow(id);if(chooser is not null){await Click(chooser,close);await Wait(()=>OwnedWindow(id) is null,"output-owned-chooser-close",10000);}}
        catch(Exception error){cleanup=error.ToString();comparable=false;passed=false;}
        Write("output-chooser-"+surface+"-"+group+"-"+(selected?"Selected":"All")+".json",new{Primary=primary,Cleanup=cleanup,PrintSubmitted=false});
        if(cleanup.Length>0)throw new RestoreFailedException(primary,cleanup);
    }
}
async Task OutputGuard(AutomationElement editor,string surface,bool revision)
{
    using var elevation=new OwnedWindowElevation(main!,startTicks,new IntPtr(editor.Current.NativeWindowHandle));
    var events=new List<object>();var menus=MenuRoute(editor,events);bool changed=false;string primary="",cleanup="";
    try{
        await menus.SelectRange(revision?"1":"",revision?1:0);await menus.Open(surface);
        if(!revision){if(menus.SelectedIds().Length!=0)throw new InvalidOperationException("ContextOpenChangedEmptySelection");await menus.AssertDisabled("Download","Selected");await menus.AssertDisabled("Print","Selected");var all=await menus.Leaf("Download","All");if(!all.Current.IsEnabled)throw new InvalidOperationException("EmptySelectionGuardNotIsolatedFromAllCommand");}
        else{
            var leaf=await menus.Leaf("Download","Selected");if(!leaf.Current.IsEnabled)throw new InvalidOperationException("CapturedRevisionCommandInitiallyDisabled");
            await Click(editor,"Editor.FlipHorizontal");changed=true;await Wait(()=>Find(editor,"Editor.Undo")?.Current.IsEnabled==true,"guard-mutation-ready");
            await menus.AssertScopeInvalidated();
            if(OwnedWindow("ArchiveOutput.Window") is not null||OwnedWindow("B16.Print") is not null)throw new InvalidOperationException("GuardMutationOpenedOutput");
            await menus.Close();await menus.Open(surface);
            foreach(string group in new[]{"Download","Print"})foreach(string scope in new[]{"Selected","All"})if(!(await menus.Leaf(group,scope)).Current.IsEnabled)throw new InvalidOperationException("FreshRevisionCommandNotEnabled");
        }
    }catch(Exception error){primary=error.ToString();throw;}
    finally{
        try{await menus.Close();if(changed){await Click(editor,"Editor.Undo");await Wait(()=>Find(editor,"Editor.Redo")?.Current.IsEnabled==true,"guard-mutation-undone");}await menus.SelectRange("1",1);}
        catch(Exception error){cleanup=error.ToString();comparable=false;passed=false;}
        Write("output-guard-"+surface+"-"+(revision?"revision":"selection")+".json",new{Primary=primary,Cleanup=cleanup,Events=events,MutationUndone=changed&&cleanup.Length==0,NoDisabledInvocation=true});
        if(cleanup.Length>0)throw new RestoreFailedException(primary,cleanup);
    }
}
async Task InvokeEditorOutput(AutomationElement editor,string group,bool selected=true,string surface="Page")
{
    var events=new List<object>();var menus=MenuRoute(editor,events);string primary="";string[] before=menus.SelectedIds();var page=Required(editor,"Editor.PageNumber");string pageBefore=((ValuePattern)page.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
    try{await menus.Invoke(surface,group,selected?"Selected":"All");if(!before.SequenceEqual(menus.SelectedIds())||((ValuePattern)page.GetCurrentPattern(ValuePattern.Pattern)).Current.Value!=pageBefore)throw new InvalidOperationException("OutputMenuChangedCapturedSelectionOrActivePage");}
    catch(OwnedMenuCleanupException error){comparable=false;passed=false;primary=error.Primary?.ToString()??"";throw new RestoreFailedException(primary,error.Cleanup.ToString());}
    catch(Exception error){primary=error.ToString();throw;}
    finally{Write("output-menu-"+surface+"-"+group+"-"+Guid.NewGuid().ToString("N")+".json",new{Surface=surface,Group=group,Scope=selected?"Selected":"All",SelectionBefore=before,PageBefore=pageBefore,Events=events,Primary=primary,Revision="Enabled leaf requires the product Current() capture guard; numeric revision not exposed by UIA; invalidation tested separately"});}
}
async Task TemporaryExport(AutomationElement editor,RouteDocument document,bool selected=true,string surface="Page")
{
    if(string.IsNullOrWhiteSpace(document.SourceFile)||!File.Exists(document.SourceFile))throw new Unavailable("ExistingBoundSourceFileRequiredForContentProof");
    string directory=Path.Combine(output,"temporary-output-"+document.Id+"-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
    AutomationElement? chooser=null;string primary="",cleanup="",stage="open";
    try{
        await InvokeEditorOutput(editor,"Download",selected,surface);await Wait(()=>OwnedWindow("ArchiveOutput.Window") is not null,"temporary-output-window");chooser=OwnedWindow("ArchiveOutput.Window")!;
        // Window creation precedes Loaded -> asynchronous model.Load; CanEdit is false
        // during that load. Admit initialized rows and enabled inputs before writing once.
        stage="load-admission";var admission=Stopwatch.StartNew();
        bool initiallyEnabled=Find(chooser,"ArchiveOutput.Directory")?.Current.IsEnabled==true;
        await Wait(()=>Find(chooser,"ArchiveOutput.Directory")?.Current.IsEnabled==true&&Find(chooser,"ArchiveOutput.Items")?.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.DataItem)) is not null,"temporary-output-loaded-inputs",30000);
        Write("temporary-output-admission-"+document.Id+".json",new{InitiallyEnabled=initiallyEnabled,WaitMilliseconds=admission.Elapsed.TotalMilliseconds,Condition="Loaded rows and enabled inputs before one-time SetValue/Toggle",InputRetried=false});
        foreach(var field in new[]{("ArchiveOutput.Directory",directory),("ArchiveOutput.Reason","GUI profiling owned temporary conversion"),("ArchiveOutput.Pages",selected?"1":"")}){stage=field.Item1;((ValuePattern)Required(chooser,field.Item1).GetCurrentPattern(ValuePattern.Pattern)).SetValue(field.Item2);}
        stage="checkboxes";
        SetCheck("ArchiveOutput.ConfirmedLocal",true);SetCheck("ArchiveOutput.ConfirmedNetwork",false);SetCheck("ArchiveOutput.KeepFormat",false);SetCheck("ArchiveOutput.Pdf",true);
        await Wait(()=>Find(chooser,"ArchiveOutput.Save")?.Current.IsEnabled==true,"temporary-output-inputs-admitted");
        stage="submit";await Click(chooser,"ArchiveOutput.Save");
        var publicationWait=Stopwatch.StartNew();
        await Wait(()=>{
            if(Directory.EnumerateFiles(directory,"*.pdf").Count()==1)return true;
            if(publicationWait.ElapsedMilliseconds>1000&&Find(chooser,"ArchiveOutput.Cancel")?.Current.IsEnabled==false){
                Write("temporary-output-refusal-"+document.Id+"-private.json",new{Status=Find(chooser,"ArchiveOutput.Status")?.Current.Name,SaveEnabled=Find(chooser,"ArchiveOutput.Save")?.Current.IsEnabled,Directory=directory});
                throw new InvalidOperationException("OutputCommandDrainedWithoutPdfPublication; correlate private status and command logs");
            }return false;
        },"temporary-pdf-published",60000);
        // A submitted output stays frozen: Save does not become enabled again after completion.
        await Wait(()=>Find(chooser,"ArchiveOutput.Cancel")?.Current.IsEnabled==false,"temporary-output-command-drained",30000);
        string file=Directory.EnumerateFiles(directory,"*.pdf").Single();
        await Click(chooser,"ArchiveOutput.Close");await Wait(()=>OwnedWindow("ArchiveOutput.Window") is null,"temporary-output-window-closed");chooser=null;
        var sourceFrame=await ContentFrameProbe.Read(package,document.SourceFile,document.Pages,document.Format);
        var convertedFrame=await ContentFrameProbe.Read(package,file,selected?1:document.Pages,"PDF");
        bool geometry=sourceFrame.Width==convertedFrame.Width&&sourceFrame.Height==convertedFrame.Height;
        bool samples=sourceFrame.Samples.SequenceEqual(convertedFrame.Samples);
        string outputHash;using(var stream=File.OpenRead(file))outputHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        Write("temporary-content-"+document.Id+"-"+surface+"-"+(selected?"Selected":"All")+".json",new{Source=sourceFrame,Converted=convertedFrame,SelectedScope=selected,ExpectedOutputPages=selected?1:document.Pages,GeometryMatches=geometry,SampledPixelsMatch=samples,RenderedHashMatches=sourceFrame.PixelsSha256==convertedFrame.PixelsSha256,OutputSha256=outputHash,NoArchiveOverwrite=true,Validation="Separate actual worker renders; not pure codec time or proof of every page"});
        if(document.Format is "TIF" or "TIFF")await IndependentConversionProof.Verify(package,document.SourceFile,file,!selected,selected?1:document.Pages,directory);
        else if(!geometry||!samples||sourceFrame.PixelsSha256!=convertedFrame.PixelsSha256)throw new InvalidDataException("ConvertedPageGeometryOrientationOrRenderedPixelsDiffer; same-format PDF strict equality required");
        await Relay(file);await Wait(()=>Find(root!,"B17.Status")?.Current.Name.Contains("Предпросмотр подготовлен",StringComparison.Ordinal)==true,"reopen-owned-export-preview",30000);
    }catch(Exception e){primary=e.GetType().Name+":"+e.Message;Write("temporary-output-exception-"+document.Id+"-private.json",new{Stage=stage,Exception=e.ToString()});throw;}
    finally{
        try{if(chooser is not null&&OwnedWindow("ArchiveOutput.Window") is not null){await Click(chooser,"ArchiveOutput.Close");await Wait(()=>OwnedWindow("ArchiveOutput.Window") is null,"failed-output-owned-close",10000);}if(Find(root!,"B17.Incoming") is not null){await Click(root!,"B17.Cancel");await Click(root!,"B17.Close");await Wait(()=>Find(root!,"B17.Incoming") is null,"reopened-output-owned-close",10000);}}
        catch(Exception e){cleanup=e.GetType().Name+":"+e.Message;comparable=false;passed=false;}
        Write("temporary-output-cleanup-"+document.Id+".json",new{Primary=primary,Restore=cleanup,RetainedOwnedOutputForDiagnostics=true});
        if(cleanup.Length>0)throw new RestoreFailedException(primary,cleanup);
    }
    void SetCheck(string id,bool enabled){var toggle=(TogglePattern)Required(chooser!,id).GetCurrentPattern(TogglePattern.Pattern);if(toggle.Current.ToggleState!=(enabled?ToggleState.On:ToggleState.Off))toggle.Toggle();if(toggle.Current.ToggleState!=(enabled?ToggleState.On:ToggleState.Off))throw new Unavailable("OutputCheckboxStateMismatch:"+id);}
}
async Task Click(AutomationElement parent,string id){await Wait(()=>{if(main is null||main.HasExited||main.StartTime.ToUniversalTime().Ticks!=startTicks||main.SessionId!=Process.GetCurrentProcess().SessionId)throw new InvalidOperationException("InvokeOwnerIdentityLost");var element=Find(parent,id);if(element?.Current.IsEnabled!=true)return false;if(element.Current.ProcessId!=main.Id)throw new InvalidOperationException("InvokeElementOwnerMismatch");try{((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();return true;}catch(ElementNotEnabledException){return false;}},"invoke-enabled:"+id);}
async Task ExpandMenu(string id){var menu=Required(root!,id);if(!menu.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var p))throw new Unavailable("MenuExpansionUnavailable");((ExpandCollapsePattern)p).Expand();await Task.Delay(40);}
List<AutomationElement> VisibleThumbnailRows(AutomationElement lane){var result=new List<AutomationElement>();var visible=lane.Current.BoundingRectangle;foreach(AutomationElement item in lane.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem))){var bounds=item.Current.BoundingRectangle;if(item.Current.AutomationId.StartsWith("Preview.Thumbnail.",StringComparison.Ordinal)&&bounds.Width>0&&bounds.Bottom>visible.Top&&bounds.Top<visible.Bottom)result.Add(item);}return result;}
async Task VisibleThumbnailsReady(AutomationElement lane){await Wait(()=>{var rows=VisibleThumbnailRows(lane);return rows.Count>0&&rows.All(row=>{string ordinal=row.Current.AutomationId["Preview.Thumbnail.".Length..];return Find(row,"Preview.ThumbnailImage."+ordinal)?.Current.Name=="Миниатюра страницы "+ordinal+" загружена";});});}
async Task MouseMain(string splitterId,string panelId,bool horizontal)
{
    var splitter=Required(root!,splitterId);var panel=Required(root!,panelId);var original=panel.Current.BoundingRectangle;
    double Size()=>horizontal?panel.Current.BoundingRectangle.Width:panel.Current.BoundingRectangle.Height;
    double before=Size();int handle=root!.Current.NativeWindowHandle;var r=splitter.Current.BoundingRectangle;
    var from=new Point(r.Left+r.Width/2,r.Top+r.Height/2);var to=new Point(from.X+(horizontal?80:0),from.Y+(horizontal?0:40));
    GestureReceipt? receipt=null;string primary="",restore="";
    try{
        receipt=await OwnedMouseGesture.Run(main!,startTicks,new IntPtr(handle),from,to,false,focusTarget:splitter);
        await Wait(()=>Math.Abs(Size()-before)>3,"main-physical-geometry:"+splitterId,5000);
    }catch(Exception e){if(e is GestureFailureException gesture)receipt=gesture.Receipt;primary=e.GetType().Name+":"+e.Message;throw;}
    finally{
        try{
            // SendInput completion does not mean WPF has consumed the release/layout yet.
            // Re-read settled geometry between bounded corrections instead of using a queued drag's old size.
            await Task.Delay(100);
            for(int correction=0;correction<3&&Math.Abs(Size()-before)>=3;correction++){
                var current=splitter.Current.BoundingRectangle;var backFrom=new Point(current.Left+current.Width/2,current.Top+current.Height/2);
                var backTo=new Point(backFrom.X+(horizontal?before-Size():0),backFrom.Y+(horizontal?0:before-Size()));
                await OwnedMouseGesture.Run(main!,startTicks,new IntPtr(handle),backFrom,backTo,false,100,splitter);
                await Task.Delay(100);
            }
            await Wait(()=>Math.Abs(Size()-before)<3,"main-physical-restored:"+splitterId,5000);
        }catch(Exception e){restore=e.GetType().Name+":"+e.Message;comparable=false;passed=false;}
        Write("mouse-main-"+splitterId+".json",new{Gesture=receipt,Before=before,After=Size(),Primary=primary,Restore=restore,ResizeRequestAttribution="UNKNOWN_MISSING_PRODUCT_GENERATION"});
        if(restore.Length>0)throw new RestoreFailedException(primary,restore);
    }
}
async Task MouseFrame(AutomationElement window)
{
    var bounds=window.Current.BoundingRectangle;int handle=window.Current.NativeWindowHandle;
    if(!window.TryGetCurrentPattern(TransformPattern.Pattern,out var p)||!((TransformPattern)p).Current.CanResize)throw new Unavailable("FrameNotResizable");
    var transform=(TransformPattern)p;GestureReceipt? receipt=null;string restore="";
    try{
        receipt=await OwnedMouseGesture.Run(main!,startTicks,new IntPtr(handle),new Point(bounds.Right-2,bounds.Bottom-2),new Point(bounds.Right-72,bounds.Bottom-42),false);
        await Wait(()=>Math.Abs(window.Current.BoundingRectangle.Width-bounds.Width)>10,"frame-physical-size-changed",5000);
    }
    finally{
        try{transform.Resize(bounds.Width,bounds.Height);await Wait(()=>Math.Abs(window.Current.BoundingRectangle.Width-bounds.Width)<3&&Math.Abs(window.Current.BoundingRectangle.Height-bounds.Height)<3,"frame-size-restored",5000);}
        catch(Exception e){restore=e.GetType().Name+":"+e.Message;comparable=false;passed=false;}
        Write("mouse-frame-"+steps.Count+".json",new{Gesture=receipt,Original=bounds,Final=window.Current.BoundingRectangle,Restore=restore});
        if(restore.Length>0)throw new RestoreFailedException("frame",restore);
    }
}
async Task MouseLane(AutomationElement window,string laneId,string document)
{
    var lane=Required(window,laneId);var stateBefore=ThumbnailStateSnapshot.Read(lane);if(!stateBefore.Known)throw new Unavailable("ThumbnailStateSnapshotUnavailable:"+stateBefore.Reason);var original=lane.Current.BoundingRectangle;var candidates=window.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ClassNameProperty,"GridSplitter"));
    AutomationElement? splitter=null;foreach(AutomationElement item in candidates){var r=item.Current.BoundingRectangle;if(r.Width>0&&r.Width<12&&Math.Abs(r.Left-original.Right)<15){splitter=item;break;}}
    if(splitter is null)throw new Unavailable("PhysicalThumbnailSplitterMissing");
    int handle=window.Current.NativeWindowHandle;var start=splitter.Current.BoundingRectangle;var from=new Point(start.Left+start.Width/2,start.Top+start.Height/2);var to=new Point(from.X+100,from.Y);
    GestureReceipt? receipt=null;string primary="",cleanup="";double? releaseReadyMs=null;ThumbnailStateSnapshot? stateAfterCommit=null,stateAfterGeometryRestore=null;var stateAssertions=new List<string>();
    try{
        receipt=await OwnedMouseGesture.Run(main!,startTicks,new IntPtr(handle),from,to,false,focusTarget:splitter);
        await Wait(()=>lane.Current.BoundingRectangle.Width>original.Width+30,"physical-lane-final-width:"+laneId,5000);
        if(laneId=="Preview.Thumbnails")await VisibleThumbnailsReady(lane);
        releaseReadyMs=Stopwatch.GetElapsedTime(receipt.ReleaseTicks).TotalMilliseconds;
        stateAfterCommit=ThumbnailStateSnapshot.Read(lane);
    }catch(Exception e){if(e is GestureFailureException gesture)receipt=gesture.Receipt;primary=e.GetType().Name+":"+e.Message;throw;}
    finally{
        stateAfterCommit??=ThumbnailStateSnapshot.Read(lane);
        if(!stateBefore.Matches(stateAfterCommit))stateAssertions.Add("ThumbnailSelectionOrAnchorChangedAfterCommit");
        try{
            await ReverseLane("reverse-after-release");
            await Wait(()=>Math.Abs(lane.Current.BoundingRectangle.Width-original.Width)<3,"physical-lane-restored:"+laneId,5000);
            stateAfterGeometryRestore=ThumbnailStateSnapshot.Read(lane);
            if(!stateBefore.Matches(stateAfterGeometryRestore)){
                stateAssertions.Add("ThumbnailSelectionOrAnchorChangedBeforeCleanupCompensation");
                stateBefore.Restore(lane);
            }
            await Wait(()=>stateBefore.Matches(ThumbnailStateSnapshot.Read(lane)),"physical-lane-selection-scroll-restored:"+laneId,5000);
        }catch(Exception e){cleanup=e.GetType().Name+":"+e.Message;comparable=false;passed=false;}
        Write("mouse-"+laneId+"-"+document+".json",new{Gesture=receipt,ReleaseToReadyMilliseconds=releaseReadyMs,OriginalWidth=original.Width,FinalWidth=lane.Current.BoundingRectangle.Width,Primary=primary,StateAssertions=stateAssertions,Restore=cleanup,Failures=ResizeFailureEvidence.Capture(primary,stateAssertions,cleanup),ExpensiveResizeRequests="UNKNOWN_UNTIL_PRODUCT_CORRELATED_LIFECYCLE_TELEMETRY",StateBefore=stateBefore,StateAfterCommit=stateAfterCommit,StateAfterGeometryRestoreBeforeCompensation=stateAfterGeometryRestore,StateAfterCleanup=ThumbnailStateSnapshot.Read(lane)});
        if(cleanup.Length>0)throw new RestoreFailedException(primary,cleanup);
    }
    if(primary.Length>0)throw new InvalidOperationException(primary);
    if(stateAssertions.Count>0)throw new InvalidOperationException(string.Join(";",stateAssertions));
    var cancelStart=splitter.Current.BoundingRectangle;var cancelFrom=new Point(cancelStart.Left+cancelStart.Width/2,cancelStart.Top+cancelStart.Height/2);
    GestureReceipt? canceled=null;string cancelIssue="",cancelRestore="";ThumbnailStateSnapshot? stateAfterCancel=null;var cancelStateAssertions=new List<string>();
    try{canceled=await OwnedMouseGesture.Run(main!,startTicks,new IntPtr(handle),cancelFrom,new Point(cancelFrom.X+60,cancelFrom.Y),true,focusTarget:splitter);
        await Wait(()=>Math.Abs(lane.Current.BoundingRectangle.Width-original.Width)<3,"physical-lane-escape-restored:"+laneId,5000);
    }catch(Exception e){if(e is GestureFailureException gesture)canceled=gesture.Receipt;cancelIssue=e.GetType().Name+":"+e.Message;throw;}
    finally{
        stateAfterCancel=ThumbnailStateSnapshot.Read(lane);
        if(!stateBefore.Matches(stateAfterCancel))cancelStateAssertions.Add("ThumbnailSelectionOrAnchorChangedAfterCancelBeforeCompensation");
        try{await ReverseLane("cleanup-after-cancel");
            await Wait(()=>Math.Abs(lane.Current.BoundingRectangle.Width-original.Width)<3,"cancel-finally-geometry-restored:"+laneId,5000);
            if(!stateBefore.Matches(ThumbnailStateSnapshot.Read(lane)))stateBefore.Restore(lane);
            await Wait(()=>stateBefore.Matches(ThumbnailStateSnapshot.Read(lane)),"cancel-finally-selection-scroll-restored:"+laneId,5000);
        }catch(Exception e){cancelRestore=e.GetType().Name+":"+e.Message;comparable=false;passed=false;}
        Write("mouse-cancel-"+laneId+"-"+document+".json",new{Gesture=canceled,Primary=cancelIssue,Restore=cancelRestore,Failures=ResizeFailureEvidence.Capture(cancelIssue,cancelStateAssertions,cancelRestore),StateBefore=stateBefore,StateAfterCancelBeforeCleanup=stateAfterCancel,StateAfterCleanup=ThumbnailStateSnapshot.Read(lane),OriginalWidth=original.Width,FinalWidth=lane.Current.BoundingRectangle.Width});
        if(cancelRestore.Length>0)throw new RestoreFailedException(cancelIssue,cancelRestore);
    }
    if(cancelStateAssertions.Count>0)throw new InvalidOperationException(string.Join(";",cancelStateAssertions));
    // A cancelled Thumb must accept the next real drag; geometry-only cleanup
    // is not proof that the gesture lifecycle has been released.
    GestureReceipt? subsequent=null;string subsequentIssue="",subsequentCleanup="";ThumbnailStateSnapshot? subsequentState=null;
    try{
        var r=splitter.Current.BoundingRectangle;var begin=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
        subsequent=await OwnedMouseGesture.Run(main!,startTicks,new IntPtr(handle),begin,new Point(begin.X+60,begin.Y),false,100,splitter);
        await Wait(()=>lane.Current.BoundingRectangle.Width>original.Width+15,"post-cancel-normal-drag-committed:"+laneId,5000);
        if(laneId=="Preview.Thumbnails")await VisibleThumbnailsReady(lane);
        subsequentState=ThumbnailStateSnapshot.Read(lane);
        if(!stateBefore.Matches(subsequentState))throw new InvalidOperationException("PostCancelNormalDragChangedSelectionOrAnchor");
    }catch(Exception error){if(error is GestureFailureException gesture)subsequent=gesture.Receipt;subsequentIssue=error.ToString();throw;}
    finally{
        subsequentState??=ThumbnailStateSnapshot.Read(lane);
        try{
            await ReverseLane("reverse-after-subsequent");
            await Wait(()=>Math.Abs(lane.Current.BoundingRectangle.Width-original.Width)<3,"post-cancel-final-width-restored:"+laneId,5000);
            if(!stateBefore.Matches(ThumbnailStateSnapshot.Read(lane)))stateBefore.Restore(lane);
            await Wait(()=>stateBefore.Matches(ThumbnailStateSnapshot.Read(lane)),"post-cancel-final-anchor-restored:"+laneId,5000);
        }catch(Exception error){subsequentCleanup=error.ToString();comparable=false;passed=false;}
        Write("mouse-post-cancel-"+laneId+"-"+document+".json",new{Gesture=subsequent,Primary=subsequentIssue,Restore=subsequentCleanup,StateBefore=stateBefore,StateAfterCommitBeforeCompensation=subsequentState,StateAfterCleanup=ThumbnailStateSnapshot.Read(lane),FinalWidth=lane.Current.BoundingRectangle.Width});
        if(subsequentCleanup.Length>0)throw new RestoreFailedException(subsequentIssue,subsequentCleanup);
    }
    async Task ReverseLane(string phase){
        var before=ThumbnailStateSnapshot.Read(lane);double width=lane.Current.BoundingRectangle.Width;
        GestureReceipt? gesture=null;string error="";long began=Stopwatch.GetTimestamp();
        try{
            if(Math.Abs(width-original.Width)>=3){
                var r=splitter.Current.BoundingRectangle;var point=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
                gesture=await OwnedMouseGesture.Run(main!,startTicks,new IntPtr(handle),point,new Point(point.X+original.Width-width,point.Y),false,100,splitter);
                await Wait(()=>Math.Abs(lane.Current.BoundingRectangle.Width-original.Width)<3,"single-reverse-restored:"+laneId,5000);
            }
            if(!before.Matches(ThumbnailStateSnapshot.Read(lane)))throw new InvalidOperationException("ReverseGestureChangedSelectionOrAnchorBeforeCompensation");
        }catch(Exception failure){if(failure is GestureFailureException g)gesture=g.Receipt;error=failure.ToString();throw;}
        finally{Write("mouse-"+phase+"-"+laneId+"-"+document+".json",new{Phase=phase,Gesture=gesture,Primary=error,StateBefore=before,StateAfterBeforeCompensation=ThumbnailStateSnapshot.Read(lane),WidthBefore=width,WidthAfter=lane.Current.BoundingRectangle.Width,RequiredWidth=original.Width,Milliseconds=Stopwatch.GetElapsedTime(began).TotalMilliseconds,Attempts=gesture is null?0:1,CompensationApplied=false});}
    }
}
async Task ResizeMainPanel(string splitterId,string panelId,bool horizontal,int forward,int backward)
{
    var splitter=Find(root!,splitterId);var panel=Find(root!,panelId);
    if(splitter is null||panel is null||splitter.Current.BoundingRectangle.IsEmpty)throw new Unavailable("WorkspaceSplitterUnavailable");
    double Size()=>horizontal?panel.Current.BoundingRectangle.Width:panel.Current.BoundingRectangle.Height;
    double original=Size();int handle=root!.Current.NativeWindowHandle;var originalFocus=AutomationElement.FocusedElement;var preferenceBefore=LayoutPreferenceSnapshot.Read();
    double outerWidthPixels=root.Current.BoundingRectangle.Width,dpiScale=NativeWindows.GetDpiForWindow(new IntPtr(handle))/96d;
    var before=new{Geometry=panel.Current.BoundingRectangle,Focus=originalFocus.Current.AutomationId,Foreground=NativeWindows.Foreground().ToInt64()};
    string primaryIssue="",restoreIssue="";int displacement=0;
    try
    {
        NativeWindows.ActivateOwned(main!,startTicks,new IntPtr(handle));splitter.SetFocus();
        CheckFocus();
        // Take one verified increment at a time. Reverse at a clamp instead of assuming 60px must fit.
        int direction=forward;
        for(int attempt=0;attempt<6;attempt++){double old=Size();CheckFocus();NativeWindows.Key(new IntPtr(handle),direction);await Task.Delay(80);if(Math.Abs(Size()-old)<.5&&attempt==0)direction=backward;else displacement+=direction==forward?1:-1;}
        await Wait(()=>Math.Abs(Size()-original)>2,"splitter-geometry-changed:"+splitterId,3000);
    }
    catch(Exception e){primaryIssue=e.GetType().Name+":"+e.Message;throw;}
    finally
    {
        try
        {
            NativeWindows.ActivateOwned(main!,startTicks,new IntPtr(handle));splitter.SetFocus();
            int direction=displacement>0?backward:forward;
            for(int i=0;i<Math.Abs(displacement);i++){CheckFocus();NativeWindows.Key(new IntPtr(handle),direction);await Task.Delay(80);}
            await Wait(()=>Math.Abs(Size()-original)<3,"splitter-original-geometry-restored:"+splitterId,5000);
            if(!preferenceBefore.Known)throw new Unavailable("OriginalSplitterPreferenceUnknown:"+preferenceBefore.Reason);
            await Wait(()=>preferenceBefore.Matches(LayoutPreferenceSnapshot.Read(),outerWidthPixels,dpiScale),"splitter-persisted-preference-restored:"+splitterId,5000);
            if(originalFocus.Current.ProcessId==main!.Id&&originalFocus.Current.IsEnabled)originalFocus.SetFocus();
        }
        catch(Exception e){restoreIssue=e.GetType().Name+":"+e.Message;comparable=false;passed=false;}
        Write("resize-restore-"+splitterId+".json",new{Before=before,OriginalSize=original,FinalSize=Size(),Displacement=displacement,PrimaryIssue=primaryIssue,RestoreIssue=restoreIssue,Restored=restoreIssue.Length==0,PreferenceBefore=preferenceBefore,PreferenceAfter=LayoutPreferenceSnapshot.Read(),OuterWidthPixels=outerWidthPixels,DpiScale=dpiScale,PreferenceQuantizationBoundPhysicalPixels=1,Preferences="Relevant splitter preferences read only; restoration through owned input; no file overwrite"});
        if(restoreIssue.Length>0)throw new RestoreFailedException(primaryIssue,restoreIssue);
    }
    void CheckFocus(){NativeWindows.CheckOwned(main!,startTicks,new IntPtr(handle),true);var f=AutomationElement.FocusedElement;if(f.Current.ProcessId!=main!.Id||f.Current.AutomationId!=splitterId)throw new Unavailable("OwnedSplitterFocusLost");}
}
async Task Wait(Func<bool> predicate,string predicateId="unspecified",int deadlineMs=30000)
{
    var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<deadlineMs){if(predicate())return;await Task.Delay(40);}throw new TimeoutException("PredicateDeadline:"+predicateId);
}
AutomationElement? DocumentView(RouteDocument document){var condition=new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty,main!.Id),new PropertyCondition(AutomationElement.AutomationIdProperty,"Document.Window"));foreach(var scope in new[]{root!,AutomationElement.RootElement}){var windows=scope.FindAll(scope==root?TreeScope.Descendants:TreeScope.Children,condition);foreach(AutomationElement window in windows){if(string.IsNullOrEmpty(document.CaptionContains)||Find(window,"Document.Caption")?.Current.Name.Contains(document.CaptionContains,StringComparison.Ordinal)==true)return window;}}return null;}
async Task Ready(RouteDocument document,int page){await Wait(()=>DocumentView(document) is not null);await Frame(DocumentView(document)!,page,document.Pages);}
async Task CloseDocument(AutomationElement view){
    int handle=view.Current.NativeWindowHandle;if(handle==0)throw new InvalidOperationException("DocumentNativeHandleMissing");NativeWindows.GetWindowThreadProcessId(new IntPtr(handle),out uint owner);if(owner!=main!.Id)throw new InvalidOperationException("WindowOwnerMismatch");
    long begin=Stopwatch.GetTimestamp();bool returned=false;string? failure=null;
    Write("close-request-"+steps.Count+".json",new{RequestId=Guid.NewGuid(),Handle=handle,Owner=owner,OwnerStartUtcTicks=startTicks,SessionId=main!.SessionId,MonotonicTicks=begin,Frequency=Stopwatch.Frequency,Input=InputEvidence.CloseState(new IntPtr(handle)),view.Current.IsEnabled,Interaction=((WindowPattern)view.GetCurrentPattern(WindowPattern.Pattern)).Current.WindowInteractionState.ToString(),InvocationCount=1});
    try{((WindowPattern)view.GetCurrentPattern(WindowPattern.Pattern)).Close();returned=true;await Wait(()=>!NativeWindows.IsWindow(new IntPtr(handle)),"document-hwnd-destroyed");}
    catch(Exception error){failure=error.GetType().Name+":"+error.Message;throw;}
    finally{bool exists=NativeWindows.IsWindow(new IntPtr(handle));object? state=null;if(exists)try{state=new{view.Current.IsEnabled,view.Current.NativeWindowHandle,Status=Find(view,"Preview.Status")?.Current.Name,Interaction=((WindowPattern)view.GetCurrentPattern(WindowPattern.Pattern)).Current.WindowInteractionState.ToString()};}catch(Exception error){state=new{Unavailable=error.GetType().Name};}Write("close-delivery-"+steps.Count+".json",new{Handle=handle,Owner=owner,OwnerStartUtcTicks=startTicks,InvokeReturned=returned,InvocationCount=1,ExistsAfter=exists,State=state,Failure=failure,StartTicks=begin,EndTicks=Stopwatch.GetTimestamp(),Frequency=Stopwatch.Frequency});}
}
async Task Frame(AutomationElement view,int page,int pages){await Wait(()=> {string value=Find(view,"Preview.Status")?.Current.Name??"";var match=Regex.Match(value,@"Страница (\d+) из (\d+)");return match.Success&&int.Parse(match.Groups[1].Value)==page&&int.Parse(match.Groups[2].Value)==pages&&Find(view,"Preview.PageNumber")?.Current.IsEnabled==true&&Find(view,"Preview.Page") is {}image&&!image.Current.BoundingRectangle.IsEmpty;});}
async Task Measure(string action,string document,string expected,Func<Task> work,string requirement="REQUIRED")
{
    long tick=Stopwatch.GetTimestamp();string outcome="PASS",issue="";bool setupBlocked=false;try{await work();}catch(SetupBlockedException e){outcome="SETUP_BLOCKED";issue=e.Message;passed=false;setupBlocked=true;}catch(GestureFailureException e)when(e.InnerException is SetupBlockedException){outcome="SETUP_BLOCKED";issue=e.Message;passed=false;setupBlocked=true;}catch(NotApplicable e){outcome=requirement=="OPTIONAL_DECLARED"?"NOT_APPLICABLE":"ERROR";issue=e.Message;if(outcome=="ERROR")passed=false;}catch(Unavailable e){outcome="UNAVAILABLE";issue=e.Message;passed=false;}catch(Exception e){outcome=e is TimeoutException?"TIMEOUT":"ERROR";issue=e.GetType().Name+":"+e.Message;passed=false;}
    if(!comparable)passed=false;
    if(outcome != "PASS")CaptureFailure(action,issue);
    if(outcome != "PASS" && root is not null) { try { var elements=root.FindAll(TreeScope.Descendants,Condition.TrueCondition); var state=new List<object>(); foreach(AutomationElement element in elements) { var current=element.Current; if(current.AutomationId is "Document.Caption" or "Preview.Status" or "Startup.Error.Message") state.Add(new { current.AutomationId,current.Name,current.IsEnabled }); } Write("failure-state-"+steps.Count+"-private.json",state); } catch {} }
    steps.Add(new(action,document,expected,outcome,issue,tick,Stopwatch.GetTimestamp()-tick,Stopwatch.Frequency,Stopwatch.GetElapsedTime(tick).TotalMilliseconds,requirement));
    if(main is not null&&!main.HasExited){main.Refresh();mainPeak=main.PeakWorkingSet64;}
    if(job is not null){foreach(var item in job.Snapshot())ownedProcesses[item.Id]=item.StartUtcTicks;}
    Write("steps.json",steps);
    if(setupBlocked)throw new SetupBlockedException(issue);
    if(!comparable)throw new InvalidOperationException("RunIncomparableAfterRestoreFailure");
}
void CaptureFailure(string action,string issue)
{
    try{
        var windows=AutomationElement.RootElement.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ProcessIdProperty,main!.Id));var rows=new List<object>();
        foreach(AutomationElement window in windows){rows.Add(new{Kind="Window",Id=window.Current.AutomationId,Enabled=window.Current.IsEnabled,Handle=window.Current.NativeWindowHandle});foreach(AutomationElement element in window.FindAll(TreeScope.Descendants,Condition.TrueCondition)){var current=element.Current;if(current.AutomationId.StartsWith("Found.",StringComparison.Ordinal)||current.AutomationId.StartsWith("Layout.",StringComparison.Ordinal))rows.Add(new{Kind="Element",Id=current.AutomationId,Enabled=current.IsEnabled,Focused=current.HasKeyboardFocus});}}
        var focus=AutomationElement.FocusedElement;Write("diagnostic-"+steps.Count+"-private.json",new{Action=action,Issue=issue,FocusPid=focus.Current.ProcessId,FocusId=focus.Current.AutomationId,Foreground=NativeWindows.Foreground().ToInt64(),Windows=rows,Utc=DateTime.UtcNow});
    }catch(Exception e){Write("diagnostic-"+steps.Count+"-private.json",new{Action=action,Issue=issue,DiagnosticFailure=e.GetType().Name});}
}
void Write(string name,object value)=>File.WriteAllText(Path.Combine(output,name),JsonSerializer.Serialize(value));
record Step(string Action,string Document,string Expected,string Outcome,string Issue,long StartTicks,long DurationTicks,long Frequency,double Milliseconds,string Requirement="REQUIRED");
sealed class Unavailable(string message):Exception(message);
sealed class NotApplicable(string message):Exception(message);
sealed class SetupBlockedException(string message):Exception(message);
sealed class RestoreFailedException(string primary,string cleanup):Exception("Primary="+primary+";Restore="+cleanup);

sealed record Route(RouteDocument[] Documents,string[]? FolderAutomationIds=null,bool MouseResize=true,bool TemporaryExport=true,string Module="Full",string PhysicalSurface="Preview",string? RevisionGuardEvidence=null,int CloseIterations=10);
sealed record RouteDocument(int Id,int Pages,string Format,string? CaptionContains,bool ExpectRefusal=false,string? SourceFile=null);
static class NativeWindows{[DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);public static IntPtr Foreground()=>GetForegroundWindow();public static void CheckOwned(Process owner,long start,IntPtr hwnd,bool foreground)=>OwnedInput.Check(owner,start,hwnd,foreground);public static void ActivateOwned(Process owner,long start,IntPtr hwnd){CheckOwned(owner,start,hwnd,false);SetForegroundWindow(hwnd);CheckOwned(owner,start,hwnd,true);}public static void RequestOwnedActivation(Process owner,long start,IntPtr hwnd){CheckOwned(owner,start,hwnd,false);SetForegroundWindow(hwnd);}[DllImport("user32.dll")]public static extern uint GetDpiForWindow(IntPtr hwnd);[DllImport("user32.dll")]public static extern bool IsWindow(IntPtr hwnd);[DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);[DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint message,UIntPtr wparam,IntPtr lparam,uint flags,uint timeout,out UIntPtr result);public static void Key(IntPtr hwnd,int key){if(SendMessageTimeout(hwnd,0x100,new UIntPtr((uint)key),new IntPtr(1),2,500,out _)==IntPtr.Zero)throw new TimeoutException("OwnedKeyDispatchTimeout");SendMessageTimeout(hwnd,0x101,new UIntPtr((uint)key),new IntPtr(unchecked((int)0xC0000001)),2,500,out _);}}
