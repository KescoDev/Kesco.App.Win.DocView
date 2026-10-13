# B59 — implementation handoff, 13 October 2026

Implementation is ready for coordinator review. **Production B59-06 remains UNVERIFIED:** the original `0x8013150A` crash has not been reproduced and its exception chain was not available. This report does not claim production acceptance of all seven items. No integration merge or publication was performed.

## Exact revisions

- Branch: `codex/agent-b-ui-forms-59-2026-10-13`.
- Task/base: `da411232467454c6442b000b3c693828f04dc943`, integration source `5ee360ab437feb4842ca4142fa72fcf9b26d2619`.
- Final product and WPF helper: **`3defaaf0641be5bfa39a0ee0b4e964d7275087fc`**, tree **`68a23eb87a6533fc9cc50cad76a7c84535e3523b`**.
- Final test-contract source: **`ccb75eccb4774826767db7d6055527b8c40fca74`**, tree **`313376c90f2b4d16cafbeaed07c092abb82c70d3`**. Only two inherited test files differ from the final product/helper pin.
- Final controlled Legacy-host probe: **`dca8eed563b00748949c3a49c99d083aa3220bf3`**, tree **`f7988306a44633fd70d78f4b8a22bd9b1b5348a2`**. Subsequent product changes concern file refresh extent, not browser code.
- A handoff inspected at **`89bee1fa361458502ca10bb87f744473226e5587`**. Only its exact B-owned thumbnail patch was applied, in **`228b846c`**; resulting blob `b1c01a7c`. No moving A product branch was imported.
- B navigation core handoff remains **`e08ac2e66a6f34284b4e690facabece47cd0172d`**, [patch and ownership notes](../../handoffs/agent-b-59/navigation-and-focus.md). A reports that it integrated that pin. Combined A+B SQL/rotation acceptance is not claimed here.

## Per-item result

| ID | Result | Implementation and evidence |
|---|---|---|
| B59-01 | PASS_SCOPED | Viewer commands depend on image context, not transient `Frame`; editor owns its command band. Actual MainWindow: height **23 px**, same position and width before/during/after slow page load, image switch and failed page. Zero/multiple selection and source clear collapse the right pane. [Measurements](evidence/wpf.json). |
| B59-02 | PASS_SCOPED | `Preview.Edit` uses the shared CommandIcons vector pencil and existing Button command/dirty lifecycle. Actual UI screenshot shows pencil without checkbox. Runtime evidence is at **96 DPI**; other physical DPI/theme combinations were not exercised. |
| B59-03 | PASS_SCOPED | All configured scanner roots are preserved as flat scanner entries. Directory-only eager traversal never calls file listing; selected folder uses bounded file reads. Separate read/watcher worker capacities prevent persistent UNC watchers exhausting reader slots. Exact file columns and existing ExternalListProfile binding are shared by main and incoming-file grids. Actual MainWindow: two roots, prebuilt deep directory, no eager files in unselected directories, 100→200→205 file rows, watcher adds row206 while retaining loaded extent, row identity and selected folder. Local actual filesystem and synthetic metadata tests passed; real production UNC ACL/outage conditions remain environment validation. |
| B59-04 | PASS_SCOPED | Existing paging APIs now append rows; projection and observable collections retain old row references. Shared scroll owner coalesces one next-page request, stops on end/error/no progress and limits viewport autofill to eight portions per stimulus. Explicit refresh/retry remains. Source/sort transitions use existing cancellation/generation owners. Actual WPF main/scanner and deterministic multi-page, stale completion, retry, identity/card tests passed. Secondary windows have build/model coverage, not a separate manual GUI run for every window. Inventory below. |
| B59-05 | PASS_SCOPED | Latest requested variant/page survives delayed guards and stale render completion. WPF directly admits variant selection; thumbnail reconciliation follows NavigationPageIndex. Actual routed Down/Down, Up/Up/reversal, Right/Right, Left/Left through electronic-form tile, rapid explicit mouse-style control selection, render error/recovery and clear during render passed. Inputs are WPF routed events/control selection, **not hardware keyboard automation**. A's precise thumbnail cancellation-reentrancy correction is installed. |
| B59-06 | PARTIAL / PRODUCTION_UNVERIFIED | Actual MSHTML `DWebBrowserEvents2` compares COM identity of event `pDisp` with the owned main browser instead of URL-based guessing. Controlled classic foreverFrame: child about:blank, streaming scripts, reconnect, live button input, host survival and released wait passed. Added durable subprocess exception chain/stack/HResult before touching stderr. A synthetic nested SecurityException produced `8013150A`; this establishes diagnostic capture, **not the original crash cause**. |
| B59-07 | PASS_SCOPED_LEGACY / CEF_RUNTIME_UNVERIFIED | Validated HTTP(S) user intents travel to the parent and its Windows shell-association launcher. Actual Legacy-host: same-window, `_blank`, user `window.open`, relative URL and Enter dispatched one launch per gesture through the test launcher. Fragment, streaming iframe and ordinary POST remained embedded; form stayed alive. CEF routing was implemented and Release-built; CEF native runtime and actual default-browser launch were not exercised. The task permits a controlled launcher instead of opening production links. |

## List surface inventory

| Surface | Next-portion path / ordering / retained state |
|---|---|
| Main Work | ArchiveViewModel.LoadMoreAsync → existing LoadDocumentsAsync(PageRequest.Sort). WorkItemId dedup; existing row/card/read-mark selection retained. |
| Main catalog and pinned document | CatalogViewModel.LoadMoreAsync → DocumentsAsync/LinkedAsync with captured path, preferences, sort. Queue cancellation rejects obsolete context; node access is still rechecked. |
| Main Found/saved/direct search | SearchResultsViewModel.LoadMoreAsync → existing sorted read. Saved-query XML is rechecked before append; changed query is not mixed with old results. Existing card remains usable during append. |
| Shared work (when supplied by composition) | SharedFoldersViewModel.LoadMoreAsync → same authorized sorted provider; revoked access clears the scope; ordinary append failure retains prior rows. No shared-folder visibility setting changed. |
| Separate FoundSearchWindow | Persisted Found read appends; never repeats the search mutation. Unsupported client-only column sorting is disabled. |
| SearchDocumentPickerWindow | Existing bounded query read, latest page slot, retained selected card and acceptance revalidation. Its linked-document tree also appends. People directory remains outside document-list scope. |
| SimilarDocumentsWindow | Append retains reviewed candidates and selected merge target. Mode replacement cancels pending append. Existing save/merge authority is unchanged. |
| Main disk/scanner files | LocalFolderSession global source sort/keyset cursor; stable external row reconciliation. Refresh rereads only the already loaded extent; sort restarts at one page. No eager subtree file read. |
| IncomingFilesWindow | Bounded file continuation with retained selection/preview/import intent. Sort uses IIncomingFileSortedSource; unsupported source disables sorting. File profile fields match main. |
| ElectronicFormWorkflowWindow child contracts | Existing ReadContractsAsync appends contracts and retains chosen contract. Form-type chooser is a directory and keeps its existing paging. |
| DocumentLinksWindow and picker link tree | Append within expanded groups, retain leaf identity, no collapsed-group reads; original 2,000-node bound remains, with catalog available for larger scopes. |

Directory/type/person/storage/organization/save-target pickers, messages/history, rights lists and paused fax recipient UI are not document result grids. Their existing pagination is not changed. ExternalFoldersWindow lists available folder sources; files in a selected source use the paths above. SQL provider query text, global ordering contracts and central deadlines were not changed for paging. Stable-source fixtures prove no omissions/duplicates; concurrent server mutations still require the existing authoritative refresh/notification lifecycle.

## Legacy file-column mapping

Sources inspected read-only under `C:\docView_migration\docView_old`: `DiskImagesStyle.cs`, `ScanerStyle.cs`, `OuterScanerStyle.cs`, `Style.cs`, file readers and Russian string resources.

| Context / caption | Legacy field / value | Current field | Format / initial width / sort |
|---|---|---|---|
| Disk: Дата | Date; file creation UTC | IncomingFile.DisplayDate | `dd.MM.yyyy HH:mm:ss`,100; Date |
| Disk: Имя | Name; filename | RelativeName / node Caption | text,100; Name |
| Scanner: Время создания местное | Date; parsed scan date or creation local | DisplayDate | same date format,100; Date |
| Scanner: Время изменения | ChangedDate; LastWriteTime | LastWriteUtc→local | same date format,100; ChangedDate |
| Scanner: Описание | Descr; parsed description or stem | Description | text,220; Description |

Full path and archive-only ID/signature/read columns are not fabricated for files. Existing stored profiles with obsolete field sets are repaired only for the affected external context. Archive profiles are untouched. Source-wide file ordering is tested over 205 entries and three keyset portions, including ascending/descending name and modified time; incompatible cursor/sort is refused.

## Validation and reproducibility

- Final focused set: **146 passed, 0 failed, 0 skipped** — [summary](evidence/focused-tests.txt). Filter: `ThumbnailSql56Tests|Ui59|ScannerTree57Tests|IncomingPresentationLifetimeTests|AcquisitionReviewRegressionTests|DocumentActionViewModelTests|FoundSearchViewModelTests|CatalogViewModelTests|SearchWorkflowRecoveryTests|CatalogLinkTreeTests|ElectronicFormNavigationTests|ElectronicFormHandoffTests`.
- Explicit origin restriction enabled in an isolated test process: **10 passed, 0 failed, 0 skipped** — [summary](evidence/strict-origin-tests.txt).
- The earlier expanded run had 142 passed/3 failed: old tests treated a different configured HTTP(S) host/port as unconditionally prohibited. The existing `DOCVIEW_BROWSER_ENFORCE_ORIGINS` contract is opt-in. Commit `ccb75ecc` updates those test expectations and checks both effective modes; product navigation policy was not changed. The original failed run remains at `C:\docView_migration\artifacts\b59-focused-precommit-tests.txt`. No failing cases were silently removed from the final filter.
- Actual WPF: [26 checks/geometry](evidence/wpf.json), [owned process release](evidence/wpf-release.json), [pencil/command band](evidence/image-command-band.png), [scanner roots/columns](evidence/scanner-two-roots.png), [empty selection](evidence/empty-selection.png). Uses actual MainWindow, ContentSurface, DataGrid, ListView, thumbnails and local directory/watch services; archive/image data are synthetic.
- Actual Legacy browser: [controlled native records](evidence/legacy-browser.json), [release](evidence/browser-release.json). Two streaming connections, 12 messages, two normal form actions, five intended external launches, zero embedded external-link navigation; one ordinary POST remains embedded. Separate durable fatal check survives a deliberately broken stderr writer: [proof](evidence/fatal-proof.txt).
- Focused WPF/Legacy Release builds passed. CEF build passed with zero warnings/errors (`C:\docView_migration\artifacts\b59-browser-routing-cef-build.txt`); CEF native launch is not claimed. Existing XML-doc warnings in broader WPF dependencies are not represented as zero warnings.

Commands from repository root:

```powershell
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --filter '<filter above>' --no-restore
powershell -NoProfile -File tools/validation/ui-forms-59/Invoke-UiProbe.ps1 -EvidenceRoot C:\docView_migration\artifacts\B59-Own-Unique-Wpf
powershell -NoProfile -File tools/validation/ui-forms-59/Invoke-BrowserProbe.ps1 -EvidenceRoot C:\docView_migration\artifacts\B59-Own-Unique-Browser
dotnet run --project tools/validation/ui-forms-59/FatalProbe/FatalProbe59.csproj -c Release -- C:\docView_migration\artifacts\B59-Own-Unique-Fatal
```

Use a fresh evidence directory per run. Wrappers record PID/starttime/session and have finite owned-process supervision/finally cleanup; no shared guard. Final WPF PID21476 and browser-probe PID9116 exited; no remaining process with either PID or parent PID was found. **STAND_RELEASED**, only own processes. Helpers do not import/save actual documents or contact production web endpoints.

## Remaining acceptance evidence

1. **B59-06 original crash:** collect the new `logs/<UTC-date>/legacy-host-<invocation>/*.json` fatal file and matching parent lifecycle log from the next real occurrence, plus Application/.NET Runtime/WER event or dump when available. Need inner exception type, full stack/HResult, host build SHA/PID and event order. The process exit code alone does not locate the SecurityException or prove a SignalR cause. Do not replace this gate with a successful streaming fixture.
2. CEF runtime/default-system-browser smoke, other physical DPI/themes and actual domain UNC/network fault behavior remain environment checks. No claim of all-window manual GUI acceptance or combined A+B SQL/rotation acceptance.
3. Coordinator should merge/review the exact independent packages. A-owned display snapshot/zero-SQL/per-page rotation code was not copied into this branch. Focus/Activated source review found existing WPF handlers only update view state; queued real signature/notification receipts may legitimately refresh. No unconditional focus refresh was introduced.

Protected host Git blob remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76` (metadata check). Untracked `experiments/` remains untouched. Cache defaults, base-only thumbnails, central SQL120, explicit exit/X-minimize behavior, paused faxes and approved publication composition remain as inherited. Stop after this handoff for coordinator review.
