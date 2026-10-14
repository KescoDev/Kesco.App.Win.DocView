using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

internal static partial class Program
{
    private static readonly TaskCompletionSource directoryEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly TaskCompletionSource directoryRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static CancellationToken heldDirectoryToken;
    private static object? timeoutObservation;
    private static object? guardObservation;
    private static void Property(object owner,string name,object? value) => owner.GetType().GetProperty(name,Instance)!.SetValue(owner,value);
    private static ExternalNavigationNode[] ScannerRoots(Window main) => ((ArchiveWorkspaceViewModel)Field(main,"workspace")).Folders
        .OfType<ExternalNavigationNode>().Where(node=>node.Kind==LegacyWorkspaceContext.Scaner).ToArray();
    private static void InstallHeldDiscovery(Window main)
    {
        Property(main,"ScannerDirectoryReader60",(Func<string,CancellationToken,Task<ExternalDirectoryTreeSnapshot>>)(async(path,token)=>
        {
            if(path==Path.Combine(proofRoot,"scanner"))
            {
                heldDirectoryToken=token;directoryEntered.TrySetResult();
                await directoryRelease.Task.WaitAsync(token);
            }
            token.ThrowIfCancellationRequested();
            if(!Directory.Exists(path)) return new(path,[],[path]);
            var dirs=new[]{path}.Concat(Directory.GetDirectories(path,"*",SearchOption.AllDirectories));
            return new(path,dirs.Select(dir=>new ExternalDirectorySnapshot(dir,[],Directory.GetDirectories(dir).ToImmutableArray()){FilesLoaded=false}).ToImmutableArray(),[]);
        }));
    }
    private static async Task CheckHeldDiscovery(Window main)
    {
        await directoryEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var tree=(TreeView)Field(main,"navigationTree");var workspace=(ArchiveWorkspaceViewModel)Field(main,"workspace");var roots=ScannerRoots(main);
        Check(tree.IsEnabled&&!((Task)Field(main,"scannerStartupTask")).IsCompleted,"ActualDirectoryReadHeldWhileTreeEnabled");
        Container(tree,roots[1]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==roots[1].ScannerPath&&!(bool)Field(main,"externalOpening"));
        Check(!workspace.Folders.OfType<LocalFileNavigationNode>().Any(node=>node.FullPath==roots[1].ScannerPath),"PendingScannerRootDoesNotCreateDuplicatePathRoot");
        var work=workspace.Folders.OfType<FolderNode>().First();
        Container(tree,work).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>workspace.IsWork&&!workspace.IsBusy);
        bool cancelled=heldDirectoryToken.IsCancellationRequested;
        directoryRelease.TrySetResult();await (Task)Field(main,"scannerStartupTask");
        Check(!cancelled,"OrdinarySelectionDoesNotCancelDirectoryDiscovery");
        Check(roots[0].Children.Single(node=>node.Caption=="child").Children.Single().Caption=="deep","HeldDirectoryReadCompletesWithoutF5");
        Check(workspace.IsWork&&ReferenceEquals(tree.SelectedItem,work),"DiscoveryDoesNotReplaceNewSelectedList");
        Container(tree,roots[0]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await (Task)Field(main,"directorySelectionTask");
        await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        Check(roots[0].Complete&&roots[1].Complete,"AllIndependentRootsDiscoveredAfterNavigation");
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken oldToken=default;
        Property(main,"ScannerDirectoryReader60",(Func<string,CancellationToken,Task<ExternalDirectoryTreeSnapshot>>)(async(path,token)=>
        {
            if(path==roots[0].ScannerPath){oldToken=token;entered.TrySetResult();await release.Task;}
            return new(path,[new(path,[],[]) {FilesLoaded=false}],[]);
        }));
        var oldRead=Call(main,"OpenScannersAsync",new[]{roots[0].ScannerPath!},false);await entered.Task;
        var nextRead=Call(main,"OpenScannersAsync",new[]{roots[1].ScannerPath!},false);
        Check(oldToken.IsCancellationRequested&&!nextRead.IsCompleted,"SourceReplacementCancelsAndDrainsOldDiscovery");
        release.TrySetResult();await Task.WhenAll(oldRead,nextRead);
        Check(ScannerRoots(main).Length==1&&ScannerRoots(main)[0].ScannerPath==roots[1].ScannerPath,"LateOldSnapshotCannotRestoreReplacedSource");
        var closingReadEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken closeToken=default;
        Property(main,"ScannerDirectoryReader60",(Func<string,CancellationToken,Task<ExternalDirectoryTreeSnapshot>>)(async(_,token)=>
        {closeToken=token;closingReadEntered.TrySetResult();await Task.Delay(Timeout.InfiniteTimeSpan,token);throw new InvalidOperationException("Unreachable");}));
        var closeRead=Call(main,"OpenScannersAsync",new[]{roots[1].ScannerPath!},false);await closingReadEntered.Task;
        Invoke(main,"RequestExit");await Wait(()=>!main.IsVisible);await closeRead;
        Check(closeToken.IsCancellationRequested&&closeRead.IsCompleted,"ShutdownCancelsAndJoinsHeldDirectoryRead");
    }
    private static async Task CheckFolderTimeout(Window main)
    {
        var tree=(TreeView)Field(main,"navigationTree");var workspace=(ArchiveWorkspaceViewModel)Field(main,"workspace");var roots=ScannerRoots(main);
        Container(tree,roots[0]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await (Task)Field(main,"directorySelectionTask");
        await main.Dispatcher.InvokeAsync(()=>main.UpdateLayout(),System.Windows.Threading.DispatcherPriority.ContextIdle);
        await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        var grid=(DataGrid)Field(main,"externalFileList");Check(grid.Items.Count>0,"FolderAHasRowsBeforeTimeout");
        var timeoutEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Property(main,"DirectoryReadTimeout60",TimeSpan.FromMilliseconds(150));
        Property(main,"DirectorySessionReader60",(Func<string,IncomingFolderKind,CancellationToken,Task<LocalFolderSession>>)(async(_,_,token)=>
        {timeoutEntered.TrySetResult();await Task.Delay(Timeout.InfiniteTimeSpan,token);throw new InvalidOperationException("Unreachable");}));
        Container(tree,roots[1]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await timeoutEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await (Task)Field(main,"directorySelectionTask");
        await Wait(()=>!(bool)Field(main,"selectingDirectory")&&!(bool)Field(main,"externalOpening"));
        object State()=>new{Tree=(tree.SelectedItem as ExternalNavigationNode)?.Caption,Rows=grid.Items.Count,
            Directory=CurrentDirectory(main) is {} path?Path.GetFileName(path):null,Status=((TextBlock)Field(main,"externalFolderStatus")).Text,
            Selected=Path.GetFileName((string)Field(main,"selectedExternalDirectory")),Revision=Field(main,"directorySelectionRevision"),Task=((Task)Field(main,"directorySelectionTask")).Status.ToString()};
        await main.Dispatcher.InvokeAsync(()=>main.UpdateLayout(),System.Windows.Threading.DispatcherPriority.ContextIdle);
        timeoutObservation=State();
        if(!(ReferenceEquals(tree.SelectedItem,roots[1])&&CurrentDirectory(main) is null&&grid.Items.Count==0))
            throw new InvalidOperationException("CurrentTimeoutClearsForeignRowsAndActionTargets: "+System.Text.Json.JsonSerializer.Serialize(timeoutObservation));
        Check(ReferenceEquals(tree.SelectedItem,roots[1])&&CurrentDirectory(main) is null&&grid.Items.Count==0,"CurrentTimeoutClearsForeignRowsAndActionTargets");
        Check((string)Field(main,"selectedExternalDirectory")==roots[1].ScannerPath&&workspace.IsExternalFile,"TimeoutKeepsSelectedFolderIdentity");
        Check(((TextBlock)Field(main,"externalFolderStatus")).Text.Contains("время",StringComparison.OrdinalIgnoreCase),"TimeoutExplainsSelectedFolderFailure");
        Property(main,"DirectorySessionReader60",null);Property(main,"DirectoryReadTimeout60",TimeSpan.FromSeconds(40));
        await Call(main,"RefreshExternalDirectoryAsync");
        Check(CurrentDirectory(main)==roots[1].ScannerPath&&grid.Items.Count==1,"F5RecoversTimedOutFolderWithoutOldRows");
        Container(tree,roots[0]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await (Task)Field(main,"directorySelectionTask");
        await main.Dispatcher.InvokeAsync(()=>main.UpdateLayout(),System.Windows.Threading.DispatcherPriority.ContextIdle);
        await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        Check(grid.Items.Count>0,"LaterSuccessfulSelectionSurvivesPriorTimeout");
        var originalGuard=Field(workspace,"navigationGuard");var preserved=Field(main,"externalFolder");int guardCalls=0;
        try
        {
            workspace.GetType().GetField("navigationGuard",Instance)!.SetValue(workspace,(Func<CancellationToken,Task<bool>>)(_=>{guardCalls++;return Task.FromResult(false);}));
            Property(main,"DirectoryReadTimeout60",TimeSpan.FromMilliseconds(150));
            Property(main,"DirectorySessionReader60",(Func<string,IncomingFolderKind,CancellationToken,Task<LocalFolderSession>>)(async(_,_,token)=>
            {await Task.Delay(Timeout.InfiniteTimeSpan,token);throw new InvalidOperationException("Unreachable");}));
            Container(tree,roots[1]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
            await (Task)Field(main,"directorySelectionTask");
            await Wait(()=>!(bool)Field(main,"selectingDirectory")&&!(bool)Field(main,"externalOpening"));
            object GuardState()=>new{GuardCalls=guardCalls,SameFolder=ReferenceEquals(Field(main,"externalFolder"),preserved),
                TreeRestored=ReferenceEquals(tree.SelectedItem,roots[0]),Rows=grid.Items.Count,Selected=Path.GetFileName((string)Field(main,"selectedExternalDirectory"))};
            var before=GuardState();
            // The outer SelectedItemChanged async handler restores the tree after awaiting
            // the directory task; join its dispatcher continuation before inspecting visuals.
            await main.Dispatcher.InvokeAsync(()=>main.UpdateLayout(),System.Windows.Threading.DispatcherPriority.ContextIdle);
            guardObservation=new{BeforeVisualContinuation=before,AfterVisualContinuation=GuardState()};
            if(!(guardCalls>0&&ReferenceEquals(Field(main,"externalFolder"),preserved)&&ReferenceEquals(tree.SelectedItem,roots[0])&&grid.Items.Count>0))
                throw new InvalidOperationException("DraftGuardRefusalRestoresTreeAndPreservesPriorFolder: "+System.Text.Json.JsonSerializer.Serialize(guardObservation));
            Check(guardCalls>0&&ReferenceEquals(Field(main,"externalFolder"),preserved)&&ReferenceEquals(tree.SelectedItem,roots[0])&&grid.Items.Count>0,
                "DraftGuardRefusalRestoresTreeAndPreservesPriorFolder");
            Check((string)Field(main,"selectedExternalDirectory")==roots[0].ScannerPath,"RefusalRestoresActionIdentity");
        }
        finally
        {
            workspace.GetType().GetField("navigationGuard",Instance)!.SetValue(workspace,originalGuard);
            Property(main,"DirectorySessionReader60",null);Property(main,"DirectoryReadTimeout60",TimeSpan.FromSeconds(40));
        }
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Property(main,"DirectorySessionReader60",(Func<string,IncomingFolderKind,CancellationToken,Task<LocalFolderSession>>)(async(_,_,token)=>
        {entered.TrySetResult();await release.Task;throw new OperationCanceledException(token);}));
        Container(tree,roots[1]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);await entered.Task;
        Property(main,"DirectorySessionReader60",null);
        Container(tree,roots[0]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);release.TrySetResult();
        await (Task)Field(main,"directorySelectionTask");
        await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"selectingDirectory"));
        Check(grid.Items.Count>0&&!((TextBlock)Field(main,"externalFolderStatus")).Text.Contains("время",StringComparison.OrdinalIgnoreCase),
            "LateSupersededCancellationDoesNotClearSuccessfulRows");
    }
}
