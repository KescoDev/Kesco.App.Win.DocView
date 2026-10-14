# Legacy menu inventory and implementation matrix

## Completion follow-up

The original inventory below is retained as the source baseline. The current implementation supersedes its initial OPEN statements as follows; full parity remains OPEN.

| Area | Current result |
|---|---|
| Typed child / answer / AddForm | New separate SQL reader, bounded selection admission, fresh launch preflight, typed URI policy and owned browser window. Exact A composition/shutdown patches supplied. Synthetic composition/service tests pass; production route and full existing-child review list remain open. |
| HTTP clipboard | Plain text + escaped CF_HTML implemented, UTF-8 byte offsets verified. Uses A's admitted HTTP template through the exact bridge. |
| Work membership / multi AddToWork | Consumer uses A's nullable observation and batch-placement callback. Unknown is disabled. Outside-Work EndWork has a dedicated consumer and exact A host patch, including Delete and membership/revision guards; A application pending. |
| External Open/Properties | Single/multi captured-path consumers and F2/Ctrl+F2/F6/Ctrl+W adapter supplied against A's host ports. Actual file host final acceptance belongs to A. |
| Links | Captured HTTP copy and existing-window submenu implemented; exact A window patch supplied. |
| Similar / Loop | Rights-aware candidate module implemented and Similar patch supplied. No Loop host exists at the checked A pin. |
| Stale actions | Selection revision now rejects old actions even after returning to the same row. |
| DocViewCopy | CLOSED for the supplied source: Framework cross-process reproduction returns null (Context is not serializable; paste handler commented out). Real text/HTML interop verified; ANSI-corrupted Cyrillic HTML fixed. See clipboard-completion.md. |

Exact pins, patches, tests and remaining owners: [consumer completion handoff](../../handoffs/agent-b-60/menu-consumer-completion.md). Final synthetic WPF probe passes 30 checks per theme; Native B build and Managed combined A+B UI build pass. No live SQL/server URL or native mouse/keyboard end-to-end acceptance is inferred.

Source root: `C:/docView_migration/docView_old`. New implementation: `DocumentListMenus60` in Presentation.Core and Presentation.Wpf. Status is partial; this inventory must not be interpreted as full parity acceptance. `|` below denotes a separator. Ordinary legacy MenuItem entries have no custom bitmap; migrated commands use existing CommandIcons where available. Captions are localized by the WPF renderer. Shortcuts are shown in a dedicated gesture column.

## Archive lists

Source: `Kesco.App.Win.DocView/Grids/Styles/FormattedStyles/DBDocsStyles/DBDocsStyle.cs`, constructor, `AddOwnMenu` (265), `BuildContextMenu` (285). Work/shared work/catalog/found/search inherit this family; read-mark presence depends on ReadField, not merely the existence of archive IDs. FoundStyle declares a removal handler but does not insert it into BuildContextMenu: existing migration Found.Remove is an extension, not asserted legacy parity.

Zero selection: no document commands. Single selection order:

`ScannerAdd, AddImage, ChildForm | SavePart, SaveSelected | AddForm | SendMessage, AnswerForm | [MarkRead] [WorkPlaces | EndWork OR AddToWork] | PersonFolder, OpenWindow | DeleteDocument | CopyId, CopyName, CopyLink | Refresh | Properties`.

Multiple selection order: `[MarkRead] | SendMessage | [WorkPlaces | EndWork OR AddToWork] | OpenWindow`.

| Legacy item / gesture | Visible and enabled source conditions | New route / remaining gap |
|---|---|---|
| Scan current document | single; command permission/readiness | Menu.ScannerAdd, captured-selection guard |
| Add image | single; existing operation readiness | Menu.NativeRendition, fresh service checks |
| Create child submenu | single; linked type/field metadata; existing link confirmation | OPEN: typed child port; Menu.ChildForm has different contract semantics |
| Save pages / Ctrl+F2 | single; loaded image and SavePart availability | Editor.Menu.SavePart borrowed with revision/page guard |
| Save selected | single; drawn rectangle and command availability | Editor.Menu.SaveFragment borrowed with existing guard |
| Add electronic form | single; no current electronic data, type supports form | Menu.AddForm; exact legacy metadata gating still needs admission facts |
| Send message / F7 | single or multi | Archive.SendMessage; existing shell gesture retained |
| Create answer | single; type has answer form | OPEN: answer type/navigation port |
| Mark messages read | ReadField; single MessageAt exists; multi has unread member | Existing MarkMessagesAsync; source-compatible disabled state in Work; other read-mark origins need admitted metadata |
| Work places | single actually in current employee work; multi Work origin | Archive.WorkPlaces / Archive.EditWork; membership outside Work OPEN |
| End work / Del | same membership selection branch | Archive.EndWork; existing shell key path retained |
| Add to work | single not in work, or multi outside Work | Single existing placement dialog; multi-ID capability OPEN |
| Person folder submenu | single; grouping contains person; current organization excluded unless sole entry | Existing paged people controller; lazy read retained. Visibility before metadata admission is not exact parity |
| Open new window / Ctrl+W | one or multiple archive IDs | Existing OpenDocumentAsync, immutable rows/origin, guard between awaits |
| Delete archive document | single; deleter permission or no document images | Menu.NativeDocumentDelete with service preflight; exact source preloaded enable facts OPEN |
| Copy code / Ctrl+C | single row menu; legacy clipboard also supports batch outside menu | Captured ID as plain text; legacy custom clipboard format OPEN |
| Copy name | single | DocumentCaptionFormatter.Standard; synthetic actual clipboard verified |
| Copy link | single; configured HTTP URL + HTML + DocViewCopy | OPEN: configured URL/clipboard compatibility port |
| Refresh / F5 | single | Menu.Refresh |
| Properties / F6 | single | Menu.Properties |

Migration-only NativeCopy/ImageDelete/ElectronicDelete remain in a separate single-selection group; NativeMerge only with two rows. No source parity is claimed for those extensions.

## Disk/scanner families

Sources under `Kesco.App.Win.DocView/Grids/Styles`: `FormattedStyles/DiskImagesStyle.cs:79`, `ScanerStyle.cs:62`, `OuterScanerStyle.cs:61`; base `Style.cs` constructor and action handlers.

| Family | Zero | Single, exact source order | Multiple | New implementation |
|---|---|---|---|---|
| Disk images | none | Save, SavePart, SaveSelected \| Open \| Properties \| Refresh | Open \| Refresh | Descriptor + file binding module; A host patch; Open/Properties ports OPEN |
| Scanner | Refresh | Save, SavePart, SaveSelected \| Open \| Refresh \| Properties | Open | Descriptor + file binding module; A host patch; Open/Properties ports OPEN |
| Outer scanner | none | Properties | none | Descriptor only; explicit origin/host capability OPEN |

Save F2, SavePart Ctrl+F2, Open Ctrl+W, Properties F6, Refresh F5. Disk save selection uses command availability; scanner SavePart requires PageCount > 1 and SaveSelected requires a rectangle. Existing editor commands are reused; exact scanner predicate is not independently certified. Save and selection export are guarded against a different active file. Directories are not document rows. File menu hooks have not been applied to A-owned source in B's branch.

## Secondary lists and headers

| Source | Legacy order/conditions | New state |
|---|---|---|
| `Kesco.Lib.Win.Document/Controls/MenuList.cs`, InitializeComponent / popup / Update_MenuLinkOpenDoc | Up, Down, Delete, CopyId, CopyName, CopyLink, Open submenu. DataRow target required; Up/Down require default sort and neighboring data row. Open submenu enumerates existing main windows | Existing mutations retained; new linked module supplies order and guarded clipboard; exact A patch captures opening target. HTTP link / window submenu / sort admission remain OPEN |
| `Kesco.App.Win.DocView/Dialogs/SimilarDocsDialog.cs`, right-click handler | Show, Rights when candidate has rights; otherwise Rights only | SimilarDocumentsWindow existing preview command; Rights port and captured context hook OPEN |
| `Kesco.Lib.Win.Document/Dialogs/LoopLinkDialog.cs`, list_MouseUp | Same Show/Rights conditional, no separators | Needs matching host capability; not replaced with archive menu |
| `Style.cs:281`, BuildHeaderContextMenu | Column checkboxes, key columns disabled, separator, reset defaults | A-owned profile/header integration OPEN |
| `FaxesInStyle`, `FaxesOutStyle`, `FaxesStyle.AddOwnMenu` | Historical fax actions | PAUSED by user, no fax handlers restored |
| `ChangesDialog` browser, `SendDocumentsFromArchiveDialog.ShowContextMenuCopyPaste` | Browser context menu disabled; rich-text copy/paste respectively | Not document-list row menus; preserve native text behavior |

FolderTree node menus are navigation-tree menus, outside this list-row module; they were not rewritten. Picker grids using archive styles require host-by-host wiring, not automatic success from the main-window probe.

## Verification boundary

Five focused policy tests cover family/selection order. Actual WPF synthetic-main probe covers Legacy/Light/Dark, captured clipboard, stale targets, 0/1/multi selection, separators and borrowed command guards. Linked module has order/clipboard/stale-target checks. It does not exercise all production command capabilities, native mouse selection hit testing, all secondary dialogs or real SQL command counts. The main-card identity check establishes no fixture reload, not a measured production SQL-zero result. Handoff and remaining ownership contracts: `../../handoffs/agent-b-60/README.md`.
