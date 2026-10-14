# A60 menu host contracts — implementation handoff

Base A: `981ffbcf`. B menu source reviewed at `e564d79665e638cc9fc570f654ae20bdbd3d9c7c`.
Owner: A for the ports below and existing host wiring; B for menu consumers.
Contracts were published before implementation. Implementation checkpoint: `3680b51a`. B consumer wiring and final acceptance remain pending.

## HTTP document links (first independent port)

Application namespace `DocView.Application`:

```csharp
public interface IDocumentHttpLinkReader
{
    Task<string?> ReadTemplateAsync(CancellationToken token);
}
public static class DocumentHttpLink60
{
    public static string? Build(string? template, int documentId, int? imageId = null);
}
```

Persistence: `SqlDocumentHttpLinkReader(IDatabaseExecutor documents)` reads the original
`URLs.URL WHERE КодURL = 15`. No schema checks, guessed hosts, browser navigation,
or additions to B-owned ElectronicForms contracts. The caller admits the template
once; Build is synchronous, pure and performs zero SQL. Missing/invalid HTTP(S)
template returns null. Positive document/image identities required. Preserve query
parameters and fragment; replace the docid value, append optional imageID.
Legacy references: URLsDALC.URLsCode.DocumentUrl; DocumentEnvironment.MakeHTTPProtocolUrl.
The menu consumer owns plain-text/HTML/legacy clipboard formats and captured-selection guards.

WPF MainWindow (A-owned new partial `MainWindow.MenuHosts60.cs`):
```csharp
internal void ConfigureDocumentHttpLinks60(IDocumentHttpLinkReader? reader);
internal string? CaptureDocumentHttpLink60(int documentId, int? imageId = null);
```
Configure is called by Program before Loaded. Startup owns and awaits the one read;
failure is logged and disables only HTTP copying. Capture is safe for B's menu
construction and never reads SQL. Shutdown uses the existing startup lifetime.

## Existing capabilities to reuse (no duplicate workflow)

- Work membership: `WorkBatchService.ReadAsync(int employeeId, IReadOnlyList<int> ids,
  CancellationToken token)` returns admitted `WorkBatchSnapshot`; menu rendering
  does not trigger reads. Unknown membership must remain unknown, not inferred from origin.
- Multi placement: existing `WorkBatchService.ApplyAsync(WorkBatchRequest request,
  CancellationToken token)` owns authorization, transaction and receipt. Host will reuse
  WorkBatchViewModel/WorkBatchWindow; no repeated single-row mutation loop.
- Local file preparation: `DocumentEditingRuntime.OpenLocalFileAsync(string path,
  Window owner, CancellationToken token)` owns the existing isolated worker path.
  Separate-window lifetime and properties wiring are implemented at the checkpoint.
- Header settings: retain WorkspaceDisplayViewModel/ExternalListProfileBinding storage,
  sorting and queue lifetimes. Header commands must not invoke document navigation.

## Header host port (A-owned)

```csharp
internal static class DocumentColumnHeaderMenu60
{
    internal static void Install(DataGrid grid, Func<DataGridColumn, bool> locked,
        Action changed, Action reset, Func<bool>? current = null);
}
```

Installs on column headers only, leaving B row menus untouched. Every open captures
the actual column set and rejects old menu actions after source/profile replacement.
Visibility changes call the existing persistence owner. Reset is supplied by that
owner and preserves sort. Main archive key: DocumentId; external key is FullPath
(not among the existing visible external column definitions). Last visible column
cannot be hidden. Existing header styles remain the base style.

## Applied handoffs and available host ports

## Work membership / placement host (A-owned)

```csharp
// MainWindow partial; configure from Program before Loaded.
internal void ConfigureMenuWork60(WorkBatchService service);
internal bool? CaptureWorkMembership60(int documentId);
internal Task OpenCapturedWorkPlacement60Async(IReadOnlyList<int> ids, Func<bool> current);
```

Membership is read by an owned selection-admission controller, never by Capture or
menu opening. Same employee/ID set (including page/thumbnail/focus changes) reuses
the observation. Null means pending/unavailable/not captured. Source changes cancel
and supersede old results; bounded latest-selection queue, drained on shutdown.
Batch placement copies IDs before await, uses current employee root as the existing
WorkBatchWindow entry, checks `current` before and after navigation guard. The window
then owns immutable intent and existing fresh write checks/receipt/history. B's
adapter supplies its full selection/origin revision guard.

Core controller: `DocumentMenuWorkAdmission60(WorkBatchService service)` implements
IAsyncDisposable, with `void Select(int? employeeId, IReadOnlyList<int> ids)`,
`bool? Membership(int documentId)`, `void Invalidate()`, and `event EventHandler? Changed`.
It does not open windows or modify work membership.

## External file host (A-owned)

```csharp
// MainWindow; immutable paths captured by B with its source/selection revision guard.
internal Task OpenCapturedFiles60Async(IReadOnlyList<string> paths, Func<bool> current);
internal Task ShowCapturedFileProperties60Async(string path, Func<bool> current);
// DocumentEditingRuntime.LocalWindows60.cs
internal Task OpenLocalWindow60Async(string path, Window owner, CancellationToken token);
```

Open uses the existing local-file worker preparation and DocumentEditorWindow, not
an archive identity or shell file association. Each path has one owned window;
multi-open checks the selection guard between awaits. These windows participate in
the existing editor limit and application shutdown/dirty review. Properties reuses
the admitted matching local editor (otherwise prepares/disposes a temporary one),
and displays real file size/page count/current-page geometry and DPI. Legacy source:
MainFormDialog.On_DocProperties / PropertiesImageDialog. Scanner description rename
is an additional part of that source dialog and must be accounted for separately;
OS shell Properties is not an equivalent replacement.

Scanner properties completion, A-owned Infrastructure/Acquisition service:
`LocalImageFileProperties60.ReadAsync(string path, CancellationToken token)` returns
`LocalImageFileFacts60(string Path, long Bytes, DateTime CreatedUtc, DateTime WrittenUtc)`;
`RenameScanAsync(LocalImageFileFacts60 captured, string description, CancellationToken token)`
returns the resulting path. File metadata and mutation stay outside WPF handlers.
Use existing ScanFileMetadata.Parse and original TextProcessor.FormScanFileName
format: empty description `_MMddHHmmss.ext`, otherwise `description_yyyyMMddHHmmss.ext`.
Reject invalid filename characters, changed source metadata and existing target;
never overwrite. Host rechecks folder/selection around dirty navigation guard and
refreshes/reopens only the still-current folder. No archive mutation or SQL.

## Linked/candidate host callbacks (A-owned)

```csharp
internal sealed record DocumentOpenTarget60(string Caption, Func<bool> IsAvailable, Func<Task> OpenAsync);
internal sealed record CandidateMenuActions60(Func<int, bool> CanShow,
    Func<int, Task> ShowAsync, Func<int, Task> RightsAsync);
// MainWindow:
internal IReadOnlyList<DocumentOpenTarget60> CaptureExistingDocumentTargets60(int documentId);
// DocumentLinksWindow optional constructor parameters, exposed to B's host patch:
Func<int, string?>? httpLink = null,
Func<int, IReadOnlyList<DocumentOpenTarget60>>? existingWindows = null
// SimilarDocumentsWindow optional constructor parameter / property:
CandidateMenuActions60? menuActions = null; // internal MenuActions60 property
```

Existing targets enumerate live MainWindow instances, matching legacy's main-window
submenu. Immutable document child windows cannot be retargeted and are not falsely
advertised as destinations. Open captures target window and document ID and uses its
existing catalog navigation/dirty guard. Consumer checks its own stale-menu revision.
Similar callback composition reuses DocumentPropertyInteractions.OpenDocumentAsync /
ShowRightsAsync; current visible authorized candidates admit Show, Rights is separate.
B adds the menu consumer and minimal host event patch. Loop has no existing WPF host
in this source; reuse CandidateMenuActions60 when that consumer/host is supplied,
do not count a descriptor alone as an implemented loop dialog.

All three pinned patches applied with `git apply --check` then `git apply` to A's
current files: FileFolders, MainWindow shortcut hook, DocumentLinksWindow.
No old whole files imported. They reference B menu modules, so final compilation
requires the separate pinned combined snapshot. Application commit: `321ceef1`. The host contracts above are now available for B consumption; request exact host patches against A3680b51a.
