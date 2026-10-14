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
        var work=workspace.Folders.OfType<FolderNode>().First();
        Container(tree,work).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>workspace.IsWork&&!workspace.IsBusy);
        bool cancelled=heldDirectoryToken.IsCancellationRequested;
        directoryRelease.TrySetResult();await (Task)Field(main,"scannerStartupTask");
        Check(!cancelled,"OrdinarySelectionDoesNotCancelDirectoryDiscovery");
        Check(roots[0].Children.Single(node=>node.Caption=="child").Children.Single().Caption=="deep","HeldDirectoryReadCompletesWithoutF5");
        Check(workspace.IsWork&&ReferenceEquals(tree.SelectedItem,work),"DiscoveryDoesNotReplaceNewSelectedList");
        Container(tree,roots[0]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        Check(roots[0].Complete&&roots[1].Complete,"AllIndependentRootsDiscoveredAfterNavigation");
    }
    private static async Task CheckFolderTimeout(Window main)
    {
        var tree=(TreeView)Field(main,"navigationTree");var workspace=(ArchiveWorkspaceViewModel)Field(main,"workspace");var roots=ScannerRoots(main);
        Container(tree,roots[0]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        var grid=(DataGrid)Field(main,"externalFileList");Check(grid.Items.Count>0,"FolderAHasRowsBeforeTimeout");
        Property(main,"DirectoryReadTimeout60",TimeSpan.FromMilliseconds(150));
        Property(main,"DirectorySessionReader60",(Func<string,IncomingFolderKind,CancellationToken,Task<LocalFolderSession>>)(async(_,_,token)=>
        {await Task.Delay(Timeout.InfiniteTimeSpan,token);throw new InvalidOperationException("Unreachable");}));
        Container(tree,roots[1]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>!(bool)Field(main,"selectingDirectory")&&!(bool)Field(main,"externalOpening"));
        Check(ReferenceEquals(tree.SelectedItem,roots[1])&&CurrentDirectory(main) is null&&grid.Items.Count==0,"CurrentTimeoutClearsForeignRowsAndActionTargets");
        Check((string)Field(main,"selectedExternalDirectory")==roots[1].ScannerPath&&workspace.IsExternalFile,"TimeoutKeepsSelectedFolderIdentity");
        Check(((TextBlock)Field(main,"externalFolderStatus")).Text.Contains("время",StringComparison.OrdinalIgnoreCase),"TimeoutExplainsSelectedFolderFailure");
        Property(main,"DirectorySessionReader60",null);Property(main,"DirectoryReadTimeout60",TimeSpan.FromSeconds(40));
        await Call(main,"RefreshExternalDirectoryAsync");
        Check(CurrentDirectory(main)==roots[1].ScannerPath&&grid.Items.Count==1,"F5RecoversTimedOutFolderWithoutOldRows");
        Container(tree,roots[0]).SetCurrentValue(TreeViewItem.IsSelectedProperty,true);
        await Wait(()=>CurrentDirectory(main)==roots[0].ScannerPath&&!(bool)Field(main,"externalOpening"));
        Check(grid.Items.Count>0,"LaterSuccessfulSelectionSurvivesPriorTimeout");
    }
}
