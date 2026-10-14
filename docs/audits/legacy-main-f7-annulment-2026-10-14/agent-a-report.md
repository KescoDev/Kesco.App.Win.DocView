# Legacy main menu, F7, annulment and document scrolling

Work on `codex/docview-rewrite`, from `5c998e9c`, by the user's explicit integration instruction. This report covers the accompanying source commit; no distribution was published.

## Changes

- Main command band follows legacy order and uses source resource icons, including separate-page/fragment save. Image navigation has its own band. `Toolbar.Properties` automation identity is preserved.
- Actual main menus now follow `docView_old/Kesco.App.Win.DocView/Forms/MainFormDialog.Designer.cs` and its Russian resources: Document, View, Notes, Settings, Go, Send, Link, Help; legacy hidden Folder remains hidden. Recovery/migration commands are not mixed into this composition. Document-dependent items rebuild on opening; editor actions resolve current page/revision guards. Existing person-folder submenu is shared with the context menu and drains its owned read on dismissal.
- F7 follows the legacy fixed-width layout: top send/send-and-remove/cancel, recipient search, common message, full-width recipients/personal messages, bottom mailing-list creation. Four original 24x20 resource icons are extracted without RESX deserialization. Personal text is editable directly. Employee/list pickers remain hidden until requested.
- Annulment state is included in the existing image display snapshot read, including images without other stamps. Full-page and detail WPF projections draw the repeated red diagonal legacy title. Refresh removes/adds it. Base bytes, thumbnails, output/save intent are unchanged; page navigation does not introduce another SQL request.
- Incremental grid does not schedule another page read while its own vertical scrollbar thumb is held. After release, only the final viewport decides whether more rows are needed. Column resizing is excluded.

## F7 database verification

Legacy `Kesco.Lib.Win.Data/DALC/Documents/MessageDALC.cs` queues `Сообщения` and `ПолучателиСообщенийНаОтправку`, then calls `sp_ОтправкаСообщения` in Documents. The current default `SqlMessageSendStore` + `SqlMessageDispatcher` already does the same: queue transaction first, dispatch after committed receipt. No direct client call to master is introduced. The Documents procedure itself can call `master..sp_ДоставкаСообщенийStart` server-side; that is legacy behavior, not a replacement of the queue. Explicit stand dispatch remains a separate opt-in path.

New regression exercises the actual F7 view model/service/SQL adapters with a recording executor: dispatch waits for commit; both SQL batches parse as SQL2008; dispatcher failure preserves the queue receipt and does not repeat the insert. No real messages sent.

## Validation

- Native Release WPF/probe build: PASS, 0 errors. Existing NuGet PKCS advisory warnings remain.
- 65 targeted tests: PASS, 0 failed, 0 skipped (ImageDisplay59, MessageQueueDispatchParity, stamp maintenance/commit/catalog/SQL contracts/crop capture).
- Actual WPF synthetic-data probe: 21 checks PASS, see [result.json](result.json). Covers menu roots/settings/send order, toolbar icons, F7 layout/binding, scrollbar routed drag admission and return upward, visible annulment and base-only thumbnail behavior.
- Screenshots: [main](main.png), [F7](send-f7.png), [annulment](annulled.png).
- `git diff --check`: PASS.

## Limits / remaining verification

- Menu composition is not a claim that every legacy feature has been implemented. Unavailable command ports remain disabled: document/fragment printing, linking to an already open document, own-only annotations, standalone print/scanner/message settings, and scanner commands without an installed provider. Document printing is deliberately not routed to image printing. Existing editor commands retain revision/selection admission.
- The reported physical thumb failure was not reproduced with native mouse injection: this RDP session did not capture the thumb. Routed WPF drag/scroll regressions pass, but real mouse confirmation is still required. An already-running read can finish during a drag; this patch prevents starting new reads while held.
- No live SQL write, real F7 delivery, production annulment transition, real scanner, or print output was executed. Synthetic annulment refresh tests pass; rotated/ROI visual parity beyond the shared transform is not independently certified.
- Protected host and pre-existing untracked work were untouched. No Full/soak or publication.

STAND_RELEASED: owned finite probe processes exited; no shared/global guard retained.

## Reproduction

```powershell
dotnet build tools/validation/legacy-main-f7/LegacyMainProbe.csproj -c Release -p:DocViewTiffBackend=Native
# Run the produced LegacyMainProbe.exe with one output-directory argument.
# --native additionally attempts physical mouse injection; not required for the routed regression.
```
