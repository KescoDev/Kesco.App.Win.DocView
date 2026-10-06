# A-DEV-01 — candidate forms for a later visual batch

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
