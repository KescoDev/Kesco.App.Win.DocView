# B60 menu integration handoff

Owner of all three existing target files: agent A, per parallel-60 ownership. B has changed only its menu modules and MainWindow.DocumentMenu.cs. Apply these patches after importing the reviewed B menu modules; do not replace A's current files with B's base copies.

Base commit: `a7edd2061658dfda06d8e97cc48be99c59a68a1a`.

| Patch | Existing file under src/DocView.Presentation.Wpf | Base blob | Purpose |
|---|---|---|---|
| file-list-menu.patch | MainWindow/MainWindow.FileFolders.cs | 2650920674629d905280ecbf44bf9a1b82231e3c | Keep column choices, discard old dynamic separators/items, invoke PopulateExternalFileMenu60 |
| document-list-shortcuts.patch | MainWindow/MainWindow.cs | ed81fe8707ff9277761ca334d6e8d2efcee0a739 | Route document-list shortcuts before global Ctrl+W; preserve native text-control clipboard |
| linked-document-menu.patch | DocumentLinks/DocumentLinksWindow.cs | a93ad9faf6fb205607bbb047c3bea2cb8509b28b | Capture open target, reject stale selection for every action, source order and clipboard commands |

All patches pass `git apply --check` against the stated B base. A must reconcile with its row-selection changes and report its application commit. The linked-window patch deliberately retains its existing deletion/reordering preflights and lifetime handling.

## Integration checks

- Right-click an already selected member of a multi-selection: keep all selected rows. Right-click an unselected row: menu targets that row. Shift+F10/Menu key: current selection, no scroll jump.
- Archive single/multi Ctrl+W; Ctrl+C only in the document grid; Ctrl+F2 and F6 respect their command availability. Focus in a text box must retain normal copy.
- Reopen a scanner/disk menu repeatedly: no accumulating separators; Save only for the active captured file; no archive mutation commands.
- Open linked-row menu then change selection: its old Open/Delete/Move/Copy must not affect the new row. Confirm target before/after asynchronous mutation.
- No image reload or SQL page admission merely to construct a menu. Existing person submenu performs its own bounded read when expanded; measure separately.

## Missing lower-layer capabilities: explicit follow-up contracts

These are incomplete parity, not disabled placeholder implementations. Coordinator must assign ownership before changing unassigned existing providers/composition files.

1. **Typed child / answer electronic forms (B ElectronicForms, composition hook A):** provide admitted document type metadata, linked types with field IDs, answer type, current person, and existing-link confirmation. Current Menu.ChildForm is a contract/fragment workflow and must not be reused for legacy's typed child command. URL generation must preserve legacy parameters. No generic guessed URL.
2. **Copy HTTP link (configured URL provider/composition A; consumer B):** supply the configured document HTTP URL builder for an immutable document/image ID; preserve plain text plus HTML anchor. Existing legacy `DocViewCopy` clipboard serialization also needs a compatible contract if interoperation with the old client is required.
3. **Work membership and multi AddToWork (Workspace/Application A):** expose current employee's observed membership per selected document, and an exact multi-ID placement command. `workspace.IsWork` is only list origin, not per-document membership outside Work. Do not query membership from menu rendering or redirect a batch to one row.
4. **External files (Acquisition/host A):** callbacks for captured file identities: Properties and separate-window opening, including multiple selected files. They must work without treating a disk file as an archive document. OuterScanner identity must be distinguished explicitly from Scanner.
5. **Links host A:** configured HTTP link and a list of existing target windows with captured open callbacks. Current separate-window callback is retained; it does not establish parity with legacy's existing-window submenu. Supply source short caption if different from popup full caption.
6. **Similar/loop lists A:** per-candidate Rights dialog callback and rights-aware Show callback. Legacy exposes Rights even when Show is unavailable. Preserve existing read controller and selected identity.
7. **Column profile A:** header menu: all columns, checked visibility, key columns non-toggleable, separator and reset-to-default command; persistent profile and existing sort order retained.

B60-01 remains OPEN until these capabilities, host patches and combined row-selection checks are accepted. No fax work is included.
