# Agent A — candidate forms for a later visual batch

## A-DEV-02 — existing rendition / printed replacement

Implementation/tool/test source `940fe52f86d5b46705ae0e27c63beba326122d34`;
initial implementation `246ffdec6131369fec010aafe6b2c6dc173b2d7b`.
[Assignment](../features/agent-a-existing-rendition-desktop-assignment.md),
[validation](../features/agent-a-existing-rendition-desktop-validation.md),
[handoff](../audits/agent-a-existing-rendition-desktop-handoff.md).
Forms remain A-owned candidates pending separate coordinator review/transfer;
**B's 40-path whitelist is unchanged**. This inventory is not visual acceptance.

| Exact source path / form | States and scenarios | Reference / resources / limitations |
| --- | --- | --- |
| `src/DocView.Presentation.Wpf/DocumentSave/DocumentRenditionSaveWindow.cs` | `Save.Rendition.Window`: readonly captured document/persons/description/image/links, first printed versus repeated replacement, MakeMain before submission, saving/busy, declined warnings/review, complete/Unknown, readonly recovery, Cancel/X/Escape and owned close. UIA `Save.Rendition.Main`, `Accept`, `Cancel`, `Recover`, `Status`, `Persons`. Full/CancelForm/DirtyCancel/Unknown/CloseReview, local and UNC. | Expanded legacy `Kesco.Lib.Win.Document/Dialogs/AddDBDocDialog.cs`: two columns, bottom Main and OK/Cancel; system WPF controls/brushes, virtualized persons. Type 1 / Form 7 trusted fixture; PDF/TIF only. No assets, ResourceManager/XAML or shared styles. Main enabled only if existing main and review editable. |
| `src/DocView.Presentation.Wpf/DocumentSave/DocumentRenditionConfirmationWindow.cs` | `Save.Rendition.Confirmation.Window`: exact target/form, all matching image IDs/count, Main consequence; `Accept` explicit, `Cancel` default, X/Escape false; cancelled/root closure joins owned review. Full/CancelReplacement/DirtyCancel/CloseReview. | Legacy full-group printed-replacement semantics plus assignment-required explicit review. This short safety confirmation is not claimed to be a legacy dialog. It never authorizes draft discard; existing draft review is separate. |
| `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveStandWindow.cs` | New `Save.Stand.Rendition` / `Save.Stand.PrintedForm` commands and virtualized `Save.Stand.Images` current committed list; unknown/pending remainder holds writes, exact completion restores them. | Existing standalone root, not the reserved MainWindow. List is current readonly metadata, not full image pixels. Existing save/recovery/completion/editor windows are reused without transferring ownership. |

Composition/lifetime source:
`src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveStandDesktop.Renditions.cs`,
`DocumentSaveStandDesktop.Recovery.cs`, `DocumentSaveStandDesktop.cs`.
Portable state:
`src/DocView.Presentation.Core/DocumentSave/DocumentRenditionSaveViewModel.cs`,
`DocumentSaveStandViewModel.cs`. Views contain no SQL/file/encoding business logic.
Runtime owns import registration, exact operation and modeless child lifetime;
existing shared registry/reservation and save boundary retain authority.

Finite scripts: `tools/validation/rendition-desktop/` with unchanged shared
supervisors. Final `gui-matrix-final-1`: 14/14 local/UNC, actual normal exits,
source/canonical preservation. Actual final PNGs inspected: UNC repeated review,
all-matching confirmation and readonly recovery; local preserved dirty editor.
Legacy SHA/gitlinks remain those recorded below. Comparison remains
**SOURCE_REFERENCE_ONLY**; matched legacy executable unavailable. WPF sizing,
short inline status and explicit confirmation are named differences. No new
general target selector, unsupported editing capture or native capability.

## A-DEV-01 — subset/remainder/copy

Branch `codex/agent-a-development`; implementation/tool source
`f8024d7c4d2103b0f27f919dfbc5ec46816a23dd` (application fix `6a8ac4d`).
These forms belong to A. This inventory does **not** extend B's whitelist or
grant coordinator acceptance. Final runtime evidence is linked from
[A handoff](../audits/agent-a-main-development-handoff.md).

| Form / exact source path | Supported states and source reference | Visual differences / limits |
| --- | --- | --- |
| `src/DocView.Presentation.Wpf/DocumentSave/DocumentSavePageSelectionWindow.cs` | `Save.Part.Window`: range, multiple pages, invalid/empty/all-page disabled, accepted proper subset, Cancel/X/Escape/root closure. Legacy `Kesco.Lib.Win.Document/Dialogs/SavePartDialog.cs` and resx. | Two source-shaped selection rows followed by OK/Cancel; WPF sizing/font/frame, inline validation instead of old tooltip. Stable captured IDs and raw invalid text are retained. |
| `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveRemainderWindow.cs` | `Save.Remainder.Window`: Save, unchanged original, indented independent copy; cancelled decision, completed cleanup, second unknown, pinned readonly recovery and separate missing-group completion. Legacy `Dialogs/SaveChangesDialog.cs` and resx. | Source grouping with short status; explicit recovery/completion buttons appear only when needed. Closing retains ownership, not implicit discard. Native original replacement remains disabled. |
| `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveRemainderConfirmationWindow.cs` | `Save.Remainder.Confirmation.Window`: fresh exact original IDs/page count, Cancel default, explicit Save, changed-requisites warning, X/Escape/root closure. Legacy `Controls/DocControl.cs:2019`, SaveNew/SavePart continuation. | Intentional safety confirmation for existing DIV-130 owner-free stand replacement. This is not a claim that legacy had this exact dialog. |
| `src/DocView.Presentation.Wpf/DocumentSave/DocumentDetachedCopyWindow.cs` | `Save.Copy.Window`: independently leased readonly copy, lazy current page, virtualized page numbers, original closed while copy renders another page, cancelled render/failed disposal retry. Legacy SaveChangesDialog show-copy → DocControl document window. | Recognizable page list/viewer, 25%/75% columns. Readonly preview with page numbers, not complete legacy editing/toolbars/thumbnails. No unsupported local editing permission is invented. |

Legacy read-only HEAD `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Document
gitlink `cde65781b44a50b6abeef150baec2e23688e6cbd`, ImageEditor gitlink
`8e6c4548e66ddbacf6d53a8b7fdf020c3d6f46a2`. Source inspected using CP1251,
including inherited/runtime composition; matched legacy executable screenshots
are unavailable. Comparison status remains **SOURCE_REFERENCE_ONLY**.

All layouts are C# WPF, without XAML, legacy ResourceManager mechanisms, new
assets or shared style changes. Existing save review, editor, dirty-draft review
and completion windows are reused; they are not newly transferred forms.
ViewModels live in Presentation.Core; no SQL, encoding or file business logic is
placed in the view. Standard system brushes/controls are used.

The reachable root is the existing `--demo-save` / `--demo-save-unc` standalone
entry. Each scenario starts a private marked scope from the actual complete
synthetic source receipt, then opens its archived image. A positive image ID
alone never enables a native capability. Screenshot evidence stays private;
the handoff names checkpoints and records the exact committed source and binary
fingerprints. No whole-form visual acceptance or production parity is asserted.
