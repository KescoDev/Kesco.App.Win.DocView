# A60-MENU-HOSTS — independent host checkpoint

14.10.2026. Branch `codex/agent-a-60-2026-10-14`. This is a checkpoint for B integration,
not acceptance of all legacy menus. Previous accepted scanner/rotation fixes remain intact.

## Pins and scope

- A product/helper: `3680b51a3e30f4a0cc0f45fe73ba2f6e615e9c28`, tree `c35ca021fb8f88afac4dbf48c831b0c93e569ae2`.
- Reviewed B menu source: `e564d79665e638cc9fc570f654ae20bdbd3d9c7c`.
- Separate validation snapshot: `39039d15dce9f198bca0b478480a4c00232a2ea0`, tree `fe7314004f79fc5ac51a5f54fca86e429047b11a`.
  Local detached checkout: `C:/Users/Nick/AppData/Local/Temp/docview-a60-menu-combined-465cb172`.
  Only B's seven menu product files and LegacyListMenu60Tests were imported there, not into A's branch.
- Exact B FileFolders/shortcut/linked-window handoffs applied in `321ceef1`; current A source retained.
- Contracts were published before each implementation in [menu-host-contracts.md](../../handoffs/agent-a-60/menu-host-contracts.md).

## Implemented

1. Original HTTP document URL from `URLs.КодURL=15`, admitted once during startup.
   Pure captured-ID link builder; menu construction performs no SQL. Missing configuration remains unavailable.
2. Selection-owned work membership admission using WorkBatchService; one bounded latest-selection queue,
   cancellation/stale-result rejection, same employee/IDs reuse. Captured multi-document placement uses the
   existing WorkBatchViewModel/Window, transaction, fresh write checks and history.
3. Separate local-file editor windows, deduplicated by path; real existing worker preparation, native output
   actions, editor limit, dirty review and shutdown drain. No fabricated archive identities.
4. Physical image properties (path, bytes, dates, pages, page geometry/DPI). Scanner description uses legacy
   filename timestamp syntax; refuses changed source and existing destination, serializes writes, rechecks
   captured selection after dirty guard. File I/O lives in Infrastructure, not WPF handlers.
5. Captured existing-main-window targets and HTTP provider passed into DocumentLinksWindow. Similar dialog
   receives separate Show/Rights callbacks through existing DocumentPropertyInteractions.
6. Actual column-header menus on main archive and scanner/disk grids: visibility, locked key columns,
   reset, existing persistence queue, preserved sort/selection and rejection of obsolete profile actions.

## Validation

- Combined WPF Release/Managed build at `39039d15`: PASS, zero errors; inherited CS9124 in ManagementFilters.
- 19 focused tests PASS, zero failed/skipped: HTTP URL cases, membership reuse/stale response, real private-file
  rename/conflict/no-overwrite, plus B legacy menu policy tests. Test snapshot `704cf6e66112ef159fddd9591c9c5b8258d82cce`;
  final snapshot adds only the WPF scanner post-guard selection check and write serialization.
- Actual WPF Legacy GUI: 13 checks PASS at A `71a074f99b8344b526ce97ab2c83d17df66d3c26` + B e564d796.
  Header ContextMenuOpening and MenuItem.Click routed events verify header separation, all columns, locked key,
  hide/reset, unchanged selected row/sort, store-less scanner profile and stale header rejection.
  Direct captured host calls additionally verify two real ImagingWorker editors, deduplicated reopen,
  rejected stale open, physical-file properties and application shutdown. These direct calls are **not** evidence
  of B's still-missing menu/keyboard wiring. Final scanner rename UI changes need the integrated route check.
- GUI supervisor: NormalExit=true, ForcedCleanup=false, all owned processes accounted for, pipes drained,
  ActiveCount=0, GlobalWait=null, invocation mutex returned. **STAND_RELEASED**.
- Earlier 9-check header-only run also passed; it is not a second full UI acceptance.

Commands: `dotnet build .../DocView.Presentation.Wpf.csproj -c Release -m:1 -p:UseSharedCompilation=false
-p:GenerateDocumentationFile=false -p:DocViewSkipPublishedWorkers=true`; focused `dotnet test` filter
`DocumentMenuWorkAdmission60Tests|DocumentHttpLink60Tests|LocalImageFileProperties60Tests|LegacyListMenu60Tests`.
GUI: `Invoke-Checks.ps1 -Mode Gui -Backend Managed -Theme Legacy -ReviewCase Menu -ArtifactDirectory <new-private-temp>`.
Machine-readable receipts/paths: [menu-hosts-evidence.json](menu-hosts-evidence.json).

## Remaining integration / acceptance

- **B consumer handoff required:** wire the published host ports into file/menu shortcuts, HTTP clipboard,
  work membership/placement, linked existing-window submenu and Similar Rights/Show. A will apply minimal
  patches to A-owned hosts against A3680b51a. Do not reimport old full host files.
- **B host proposals required:** remaining picker/loop/outer-scanner consumers and exact host patches. No existing
  WPF Loop host was found; a reusable callback type alone is not implementation. IncomingFolderKind currently
  has Scanner/SystemFolder only; do not silently label OuterScanner as Scanner.
- **Final combined acceptance pending B readiness:** actual F2/Ctrl+F2/F6/Ctrl+W, Ctrl/Shift/right-click routes,
  text clipboard preservation, stale menu after awaited actions, scanner description UI, secondary hosts,
  no scroll jump and scanner regression. Light/Dark and Native of this new menu-host tranche are not yet rerun.
- Live SQL, real domain/UNC, production write receipts and denied candidate visibility remain OPEN. Existing
  Similar reader supplies authorized visible candidates only; this does not prove legacy hidden-row Rights parity.
- B `cd90fe92` was inspected after publication: it adds archive metadata/Wang handling and a separate A display
  handoff. That source is **not** part of this menu snapshot and has not been applied under the menu assignment;
  coordinator should track it separately from final menu integration.

No integration/main changes, no publication, no protected host content access. Original untracked protected
root file and merge-only-09 directory remain untouched; preservation stash retained.
