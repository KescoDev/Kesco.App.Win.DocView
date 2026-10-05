# B14.01 — source analysis (Agent B)

Read-only legacy root: `C:/docView_migration/docView_old`, HEAD
`cda8bc4eb27e7c72189ed40781b1d10cbebf1537`. Implementation base:
`697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`; task branch starting HEAD
`7917048a6790ee683b5a40c137bdea7617d303fb` adds only the six prompts.
Local working branch is `audit/agent-b-b14-output` (user's name); its starting
point is remote `audit/codex-agent-b-b14-output`. No pushes or Agent A imports.

Paths below are relative to the legacy root. References describe inspected source,
not runtime or production parity. Decode using strict UTF-8 first, CP1251 on failure:
`SelectImagesControl.cs`, `DocImageToSendDALC.cs` are CP1251; the send dialog,
models, download control and SendRightsHolder are UTF-8. Resource XML is UTF-8;
base/ru send/download resources were inspected as XML (excluding embedded images).
The ru download resources say «Причина:», «Выгрузить», and explicitly ask to select
files when there are no attachments. Extensions contains UI formatting, HTML drag
drop and geometry helpers, not a separate authorization or ordering rule.

## Entry points and identity

| Source / method / lines | Inputs and behavior |
| --- | --- |
| `Kesco.App.Win.DocView/Forms/MainFormDialog.cs`, `GetCurrentDocumentCollection` 7278–7315, `SendDocumentsOut` 7318–7342 | Archive uses SendRightsHolder's current dictionary and document cache; fax/scan recalculate unsaved rights; disk-image folder explicitly uses disk-file rights. Dialog gets an existing document collection, not arbitrary archive IDs. |
| Same, output command policy 1818–1820 | Toolbar uses **intersection** of archive Email, Download, Print rights individually. |
| `Forms/SubFormDialog.cs`, `SendDocumentOut` 3506–3528 | Captures current DocumentModel in DocumentsCollection, constructs Email/Disk dialog; SaveToFileEvent/SendByEmailEvent wired at 650–651. |
| `Kesco.Lib.Win.Document/Controls/DocControl.cs`, `SendByEmail`/`SaveToFile` 1919–1950 | Checks CanSendOut and the respective right; passes current archive model. Context menu 3217/3225 raises host events. Print has a separate route at 2559–2665. |
| `Kesco.App.Win.DocView/FolderTree/FolderNodes/WorkNodes/WorkFolderNode.cs`, `SendDocumentsOut` 332–365 | Reads folder documents, fetches rights, opens dialog. Saved-parameter alternative is gated off. |
| `Kesco.Lib.Win.Document/Components/DocumentsCollection.cs`, constructors/AddDocumentAsFile/AddDBDocument | Archive document IDs vs file model/name/path. File source provenance includes Free/Image/Scan/Fax folders. No valid archive image identity is manufactured for a file (item constructor uses 0). |
| `Components/DocumentModelToSend.cs`, constructors / ValidImages | Copies archive ImagesForView (Tune if needed) or one local item. ValidImages excludes Error. Rights belong to parent document, not to an image-ID token. |
| `Components/DocumentModelItemToSend.cs`, constructors 152/166 | Archive preserves real image ID, ImageIndex, IsMainImage, creation time; HaveToSend = prior selected image AND readable file. Local item uses parent file and HaveToSend = readable. CheckFileAccess 238 opens exclusive OpenOrCreate/read; this is legacy behavior, not a planning side effect to reproduce. |

`SelectImagesControl.UpdateDocumentsWithDocumentsCollection` 242–269 traverses
documents as received. `AddDoc` 544–587 tunes, restores selected image ID, rejects
duplicate documents, wrong transport right, and no valid image; accepted and
rejected collections are separate. `ProcessAcceptionAndRejection` 762 calls
`NotifyAboutNotAddedDocs` 507, creating RejectedDocumentsNotifyDialog at 515.
This is an **explicit partial admission**
workflow, not silent filtering. `TheDocIsNew` 652–672 compares archive DocID or exact
local FileName. Future local registry must assign one stable registration identity
per source; Domain never compares OS paths.

Linked documents: context-menu `SearchLinkedDocuments` 777–786 reads root rights,
opens `Dialogs/LinkedDocumentsSelectDialog.cs`; `SelectDocumentsEventArgs` 136–139 obtains
rights for the chosen linked IDs separately. Selection re-enters the same AddDoc
path. No automatic recursive expansion or inherited authorization is justified.

## Order and eligibility

* Document/image discovery order comes from the supplied collection/ImagesForView.
  Plan input must already carry the actual chosen image order.
* `Controls/AttachmentsCollectionControl.cs`: `InsertLabel` 257–291 defaults to
  culture-sensitive label-text sorting (name, extension, size); `MoveLabel`
  338–363 changes child order and disables autoSort. `GetSortedImagesToSend`
  171–183 enumerates those controls; it does **not** resort by DocID/ImageIndex.
  Download StartDownload and Email Send use that list.
* `HaveToSend` is independent of tree focus (SelectImagesControl.AfterCheck,
  SetHaveToSendProperty 882–895). Unchecked valid images stay in the draft;
  only explicit included items enter a plan. A checked invalid image is refused,
  never quietly removed during plan validation.
* `Kesco.Lib.Win.DocumentImageEditor/Models/ImageModel.cs`, `GetSortedPages`
  1396–1407 orders PagesChosen by PageNumberCurrent; original PageNumberInitial
  remains source identity. Removal/selection and edit movement are distinct.
  Modern `EditingPage.Id` + ArtifactId/SourcePageIndex already preserves this.
  All means all **included** pages in current graph order; selected IDs identify
  a subset of that order, not a second arbitrary page ordering.

## Pages, fragments, format, overlays

`DocumentModelItemToSend.PagesTypeEnum` has All/Span/List, and raw ChosenPagesAsString;
saved-parameter hydration is disabled/stubbed, so do not treat those strings as
active rendered graph state. ImageModel.BuildUnsafeCopy 515–548 filters single /
multiple selection and crops OnlyFragmentSelected; print copies use
OnlySelectedMultiple/KeepPageFragmentSelection. `Dialogs/SavePartDialog.cs` 40–48
copies a model for page selection. The send dialog editor settings 54–62 disable
crop/delete/extra-files/stamps/flip and multiple selection; this does not prove an
active direct fragment command in that dialog. Existing B12/B13 graphs can carry
cropped pages, but adding a direct Disk/Email fragment command remains a decision
candidate. Print UISetup 371–390 allows a fragment for one current page.

ImageModel.GetExtension 1344–1347: Unknown format uses original extension (without
dot); otherwise the chosen format enum text. BuildFileToSendName adds the dot and
extension later. ReadWriteDrawExtensions.GetImageModelBytes 1280–1297 returns
original bytes if unmodified/no mark, otherwise TIFF/PDF writers or original bytes
for other formats. Download TryToDownloadFile 392 copies unchanged/unknown/
unconverted local plain files, otherwise saves; archive always requests a mark.
Therefore represent OriginalFile explicitly for registered local sources, with
no invented pages, and PDF/TIFF page output using existing EditingOutputFormat.
No codec capability/fidelity proof is implied by either planning choice.

`ImageModel.ApplyChanges` 1477–1554 sets checked format at document level and
colour/annotations/stamps on PagesChosen. `ReadWriteDrawExtensions` 1205–1213,
1566–1576, 1868–1872, 2093–2096 separates Keep/Burn/Lose annotations and stamp
Burn/Lose; TIFF-to-PDF can turn Keep into Burn. Existing EditingPage options express
intent; native writer must refuse unsupported fidelity rather than silently
reinterpret it. B12 DIV-116 already defines explicit colour choices including gray
sources; this slice does not undo that accepted contract or create another graph.

Print differs: `Dialogs/PrintDialogs/DocPrintDialog.cs`, Print 166–243 uses current
annotation view groups/filter and print checkbox, plus fit/orientation/print area,
copies and printer. Its image graph still uses GetSortedPages. Print transport
right must be represented separately, but full print behavior is **unsupported**
until B16 supplies a neutral request/adapter contract (builder enforces this gate
even if a caller claims Print capability). No generic Burn choice substitutes for
filtered print annotations. EForm/document-main/all-image printing is separate B16.

## Names

`DocumentModelItemToSend.BuildFileToSendName` 194–205 uses automatic name if auto is
on OR custom name is null/empty; no trimming of nonempty custom names. Automatic:
`DocumentEnvironment.RepairDocumentLinkNameForFileSystem` 2199–2215 replaces OS
invalid filename chars with `_`, falls back to «Неизвестный документ» for empty
display name, then appends `_ImageIndex` only for nonmain index >= 1.
`SendFromArchiveDialogImageEditor.OptionalImageModelAction` 21 updates custom
name and auto flag from DocumentNameChosen. Raw display/custom names must survive.
Local FileInfo.Name can already contain an extension; legacy appends chosen
extension anyway (possible `scan.pdf.Pdf`), so do not strip it as a convenience.

Domain accepts an adapter-derived automatic logical basename, appends the proven
nonmain index, or uses the exact nonempty requested custom name. It rejects a
logical path (slash/backslash/colon/NUL, empty, `.`/`..`) without rewriting raw input.
This is a contract guard, **not** Windows filename validation (reserved device names,
trailing dots/spaces, case folding, length etc. remain adapter responsibilities).
Unsafe custom name requires review. No legacy raw-name maximum was found; bounded
string budgets below are technical reservations, not user truncation rules.

Download `TryToDownloadFile` 392 (collision loop 402–411) with overwriteFiles=false probes disk and
uses `_copy_N` until free. Email GenerateAttachment 870–889 just appends extension;
no same-name resolution is present there. Two logical names can collide in the
plan; neither path nor OS collision winner is invented here.

## Rights, freshness, errors and effects

`SendRightsHolder.cs` enum 8–15: Email=1, Download=2, Print=4. ResetFilesSendRights
86: disk images get All; unsaved sources call DocumentDALC with null. Reset/SoftUpdate
101/178–245 cache per-document rights. Min = bitwise intersection, Max = union;
empty archive set Min All, Max None is an identity for aggregation, **not output**.
`DocumentDALC.GetSendRightForAnyDocument` 1507–1526 SELECTs the existing rights
function for ID/null; GetSendRightsForDBDocuments 1535–1597 uses selected IDs and
aggregates. Source identity or file availability does not confer authorization.

Main toolbar intersection can disable a mixed batch. Work-folder/add-linked paths
admit permitted subset and show rejected docs. Validated plans receive the exact
post-review selection. If current chosen-transport rights are all denied: RightsDenied;
mixed allowed/denied: ReviewRequired, no plan, no automatic pruning. Other transport
rights neither deny nor authorize this transport. Re-select after explicit review.

Legacy caches do not demonstrate a uniform last-moment revoke check. Current B14
assignment explicitly requires recheck before release. Model uses a **client-owned**
ContentVersion and editing Revision, not a fabricated DB rowversion/ETag. Archive
provider must translate genuine current read/visibility/source facts; local registry
must invalidate content versions when source inspection changes. Facts-read failure
or absent facts is ReviewRequired, not an empty successful read. Revision/source
mismatch requires review. A plan preserves current observed rights but is never an
authorization receipt; actual release must recheck again.

| Effect | Exact legacy route; integration constraint |
| --- | --- |
| Parameters read/write | `DocImageToSendDALC.cs`, GetDocImagesToSend 52/78 / DocImageToSendInsertORUpdate 114: view `vwИзображенияДокументовНаОтправкуВПапках`; key image/folder/employee/send-type; pages type/text, format, colour, notes, stamps, filename. INSERT explicitly editor=0/edited=GETUTCDATE; UPDATE only parameter fields. Reads include editor/edited, not permission to add writes. Dialog UseParametersToSave=false 83; NeedToBeUpdatedWithParameters=false; parameter list population commented at 654. Do not revive this workflow implicitly. |
| Disk audit | CreateDownloadControl.MakeDownloadTask 488 calls LogDownloadedFile (446) at 503, **before** saving at 514; failure to log prevents output. Local files do not log. Returned LogId/SendType produces ImageToSendLogParameters.BuildMark 70. Error lists track unlogged vs undownloaded separately; some errors swallowed. This ordering is a server-visible gate for integrator, not permission to move it after publication. |
| Email audit | CreateEmailControl.Send 718–855: per archive image × recipient LogEmail before attaching/sending, abort on failed log; last log ID used for mark. EWS subscription writes conversation/item IDs in SetConversationIdAndEmailId 495; fax resend marking 849–850. No equivalent local archive audit. |
| Print audit | DocPrintDialog.Print 191 logs ImageID/machine/printer/reason before native print; retries once on exception 257–259. Printer and reason settings belong to B16. |

Download requires Trim(reason).Length >= 2 (CheckForEmptyReason 322), preserves
raw reason separately from later SearchOptionsHandler.PrepareTextParameter. No
equivalent reason minimum is inferred for Email/Print. Download empty attachments
blocks (CheckForEmptyAttachments 342); Email empty attachments can proceed after explicit confirmation
(603–621). A document-output plan never succeeds empty; body-only email belongs to
the future mail flow. Download downloadStarted/choosePathStarted (StartDownload 452) and Email
preSendStarted/sendStarted (538–547/718–735) prevent duplicate UI submission.
Planning is synchronous/pure/reentrant; duplicate release suppression belongs to
the future owner. Email attachment cancellation is local CTS, not durable release
receipt; closing blocked during send (send dialog 612–618). No output/SQL is run here.

## Gates, not assertions

No GUI, SQL, printer, external mail or codecs were exercised. Native fidelity,
current SQL rights provenance, immutable artifact leases, durable receipts,
OS names/collisions, direct Disk/Email fragment UI and print filter contract remain
integration gates. See [decision candidates](decision-candidates.md).
