# A61 — Ctrl+W document menu

14.10.2026. Status: **READY_FOR_REVIEW_SCOPED**. Branch `codex/docview-rewrite`.
Product and helper pin: **`fc22142ad757b2d527ef88203dc5d456ad9a6754`**. Base/assignment `8bb59209`.
This report does not claim complete legacy editor parity or live production acceptance.

## Route and implementation

Actual Ctrl+W: `MainWindow.ListMenuBindings60.TryExecuteDocumentListShortcut60` →
`MainWindow.OpenDocumentAsync` → independent `DocumentWindowViewModel` / `DocumentWindow`.
The equivalent open command reaches the same registry; immutable `(DocumentReadContext, DocumentId)`
deduplicates an existing viewer. Each viewer gets its own command adapters and admission readers.

`DocumentMenu61` supplies command identities, order/captions, gestures, the passive command guard
and the menu-item builder also used by the main menu. `DocumentFeatureRoutes61` is shared by main
and independent print/mail entry points. Other entries borrow existing save, scanner, work,
archive-review, electronic-form, properties, message and link factories/services; no new SQL,
delivery, browser or TIFF implementation is introduced.

Every invocation captures the viewer's context, document, detail revision, image, content variant,
page index and lifetime token. It disables conflicting actions and the content surface until
completion. Late asynchronous dialog construction checks those facts again and closes/drains an
unshown stale result. Owner is the originating viewer; completion activates that viewer.
Closing cancels/drains pending construction, the actual dialog, per-window menu reads and preview.

Work membership and typed-form metadata are admitted on window setup/explicit refresh, not root
menu opening. The person submenu uses the existing bounded reader under a per-viewer lifetime;
dismissed reads are retained until drained. Main-window person ownership remains separate.

## Legacy/action matrix

Legacy root: `docView_old/Kesco.App.Win.DocView/Forms/SubFormDialog.cs`:
menu construction approximately 1010–1287, document items 1160–1195, key handling 2885–2915,
`toolStripMenuItemDoc_DropDownOpening` approximately 3541 onward. Captions/gestures:
`Forms/SubFormDialog.resx` and `Forms/SubFormDialog.ru.resx`. Main reference:
`MainWindow.LegacyMenu.cs`, `MainWindow.ListMenuBindings60.cs` and existing typed/work adapters.

| Legacy action | Main route | Ctrl+W route / availability |
|---|---|---|
| Document / Notes / Link roots | Main menu modules | Three applicable SubForm roots; global search, archive navigation and Exit excluded |
| Scan current document image | `ScannerAdd` | Same factory, captured owner/context/id |
| Add image/rendition | Native save desktop | Same `ShowNewAsync`, captured existing document; fresh service preflight retained |
| Create child electronic form | Typed-form service/admission60 | Per-window snapshot; existing preparation/confirmation/browser wrapper, recheck after awaits |
| Save persisted DB document | Save entry / editor | Hidden in DB viewer, as legacy persisted-document menu |
| Save separate pages / delete part | Current editor commands | Disabled in the read-only viewer without its own active editor; no main editor substitution. See dependency E61-01 |
| Save fragment / fragment as stamp | Current editor selection commands | Hidden without this viewer's own editor/selection; E61-01 |
| Add electronic form | Existing workflow factory | Own preview/context/id; typed admission determines eligibility |
| Add to work / placements / end work | Existing WorkBatch factory and membership admission | Same batch service, own document; unknown membership disabled, known membership controls hidden/visible items |
| Properties / copy id / name / HTTP link | Existing properties and clipboard helpers | Own document; HTTP text + HTML from cached template; no menu-time configuration query |
| Go to person folder | Existing captured person reader | Own document/context; one read on explicit submenu operation, cancellation/drain on dismissal/close |
| Mail / archive output | Existing mail-selection/output factories | Captured single document and this viewer's image; actual release/rights checks remain in services |
| Delete from archive | Existing native archive-review factory | Captured document and context, normal review/preflight |
| Remove from Found | Found mutation service + typed Found browser | Only captured own-employee `FoundDocumentContext`, detached mutation queue; never main selection or saved-query reinterpretation |
| Link to archive document / show in catalog | Existing link editor/popup and pin service | Own scope and dialog owner; explicit pin result uses captured id |
| Print image / electronic form | Native print / native electronic-form print | Same shared factory route; separate capability checks per variant. Existing print settings operate on the image, not another window's current page |
| Message F7 | Existing message factory | Captured context/id and viewer owner; existing queue/send implementation retained |
| Notes toolbar / stamp / internal stamp | Display preference / own content-surface commands | Own surface and existing signature/stamp workflow |
| Draw/visibility/own annotation commands | Active editor command dictionary | No main editor borrowing; missing viewer adapter is E61-01/E61-02 |
| Fax description/spam | Paused fax scope | Excluded; not activated by this task |

Ctrl+P, F5, F7 and source Ctrl+F2 captions are retained; F6 uses the same properties shortcut as
the current main DocGrid. Editable text keeps its keystrokes; repeated/pending shortcuts are refused.

## Focus/reconciliation correction

The isolated probe exposed a WPF transition: old HWND deactivation could temporarily disable the
notification queue before the new viewer/dialog was active. Re-enabling requested a full reconciliation.
One F5 then observed three header reads (its own plus reconciliation of B/C).

With live standalone viewers, availability is now coalesced to one Dispatcher Background callback
using settled focus. An owned menu operation counts as an active document owner while its dialog
has focus. The same check then observes one F5 header read; eight B/C menu/focus transitions add
zero synthetic content reads over a 500 ms observation window after initial loading settled.
Coordinator timer, notification API, real external-event refresh and central SQL120 are unchanged.
This proves the in-application Ctrl+W transition; external-process deactivation/return was not tested.

## Validation

- Pinned Native Release WPF build: PASS, zero errors; 445 warnings from unchanged projects
  (CS1591/CS8600/CS8602/CS9124 and 10 NU1902/NU1903 warnings). No warning points to changed A61 source.
  Probe build: zero errors, 10 existing NU1902/NU1903 warnings.
- Focused portable regressions: **81 passed, 0 failed, 0 skipped**.
- Pinned isolated WPF probe: **35 assertions passed**, finite own-process supervisor; no live SQL,
  SMTP, production outbox, real print/scanner/delete or browser/image worker process.
- Actual main A + B/C viewers: factory targets stay B/C while main selection changes; same-document
  main/separate availability compared for seven shared entries, including unavailable factories.
- Image/form switch, loading/revocation/refresh, duplicate command, editable-text exclusion,
  F5 single dispatch, F6/F7 dispatch, clipboard, stale image/page result and owner-close tested.
- `git diff --check`: PASS. No Full/soak or distribution publication.

Commands:

```powershell
dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release -p:DocViewTiffBackend=Native --no-restore -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -p:DocViewTiffBackend=Native --no-restore --filter 'FullyQualifiedName~WorkspaceCompositionTests|FullyQualifiedName~DocumentViewerContentTests|FullyQualifiedName~ImageDisplay59Tests|FullyQualifiedName~DocumentMenuWorkAdmission60Tests|FullyQualifiedName~TypedElectronicFormMenu60Tests|FullyQualifiedName~LegacyListMenu60Tests|FullyQualifiedName~FoundSearchViewModelTests'
dotnet build tools/validation/ctrlw-menu-61/CtrlWMenuProbe.csproj -c Release -p:DocViewTiffBackend=Native --no-restore -v:q
& .\tools\validation\ctrlw-menu-61\Invoke-Probe.ps1 -SkipBuild
```

Evidence: [gui-result.json](gui-result.json), [same-document-menu.json](same-document-menu.json),
[test-summary.json](test-summary.json), [build-summary.json](build-summary.json).
Full build logs remain local: `%TEMP%\docview-ctrlw61-native-release.log` and `%TEMP%\docview-ctrlw61-probe-build.log`.
Full local TRX: `%TEMP%\docview-ctrlw61-tests\ctrlw-menu-61.trx`.
Pinned GUI artifact: `%TEMP%\docview-ctrlw61-03f69827e2c3459fa323b5e0305585f3`.

## Explicit remaining dependencies and limits

- **E61-01 — viewer/editor bridge**: production standalone `DocumentWindow` receives an editing-entry
  factory, which opens a separate editor; it does not receive the main surface's embedded editing
  runtime. Thus `surface.ActiveEditorSurface` is absent in a read-only Ctrl+W viewer. Page/fragment
  saves, draft page deletion and annotation creation cannot borrow the main window's editor or
  revision graph. They remain disabled/selection-hidden here. Implementing an equivalent direct
  viewer action needs an explicit per-viewer editor/copy-selection adapter and its native save guards.
  The existing Edit action still opens the editor for this viewer's preview.
- **E61-02 — own-annotation filter**: the existing editor command dictionary does not supply
  `Editor.Menu.Annotation.Own`; the same main-menu placeholder already lacks a handler. It remains
  disabled, not reported as implemented. Visibility actions require an actual own editor as above.
- Production rights/typed forms/work/Found removal, print/mail delivery, properties and F7 business
  workflows are wired to existing implementations but were not executed against the domain stand.
  The isolated F6/F7 assertions use synthetic command handlers; they test dispatch, not DB queuing.
  Main/separate equality for disabled factory entries does not prove those production capabilities.
- General auxiliary-window/backlog parity, fax work and external-process focus acceptance are not
  closed by this scoped report. Full legacy parity is **not** declared PASS.

Protected host source and the pre-existing root `DocumentEditingHostService.cs` were not opened,
edited, staged or hashed. `tools/validation/merge-only-09/` and both stash entries were preserved.
Only A61 code/helper/evidence is committed. **STAND_RELEASED**: owned probe exited, all its windows
closed; no shared guard held. Await coordinator review after the ordinary push.
