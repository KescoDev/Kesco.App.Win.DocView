# Agent A: filesystem path dialogs, user follow-up 11.10.2026

Separate follow-up after revision45 immutable pair, parent c5b115e7966a72a8b1ccb5560d9b69043cf51502.
User requested inspection of all file-path inputs and legacy-style open/save choice while B validates.
No integration merge or republishing of B's pinned packages.

## Inventory and changes

Inspected WPF TextBox/Field/FeatureUi.Input bindings and file/folder-dialog call sites
throughout src, excluding the protected DocumentEditingHostService.cs. Browser hosts
have no editable filesystem path fields. Legacy CreateDownloadControl.cs ChoosePath
(labelPath.LinkClicked, existing-folder CommonOpenFileDialog) retains manual input
alongside folder selection. DIV-169 records the decision.

| Surface | Path purpose | Result |
| --- | --- | --- |
| ArchiveImageOutputWindow / ArchiveOutput.Directory | Existing export directory, local or approved UNC | Added compact resource-icon folder button, ArchiveOutput.BrowseDirectory |
| LocalImageOutputWindow / DiskOutput.Destination | Existing local export directory | Added identical folder button, DiskOutput.BrowseDestination |
| Management console JSON export | Report destination filename | Added SaveFileDialog, JSON filter/default extension, existing-directory and overwrite confirmation |
| DocumentEditorSurface.Dialogs | Import/append source | Already uses owned cancellable OpenFileDialog |
| DocumentSaveInteraction | Source for archive save | Already uses owned cancellable OpenFileDialog |
| LocalImageOutputDesktop | Add source image | Already uses owned cancellable OpenFileDialog |
| DemoFaxDesktop / DocumentSaveStandDesktop | Explicit stand source | Already uses owned cancellable OpenFileDialog; fax production pause unchanged |
| MainWindow.Features | Disk document folder | Already uses owned OpenFolderDialog |
| MailHistoryWindow | Save attachment | Already uses owned SaveFileDialog |

Result names in output grids are base filenames within the separately chosen directory,
not full paths; they retain editing and existing collision validation. Database folders,
original-storage lookups, search XML and connection strings are not filesystem paths.
Read-only source filenames need no picker. Other commands obtain sources through the
existing editor/output ports rather than exposing additional editable path fields.

Both folder buttons inherit CanEdit, preserve the existing TextBox automation IDs and
TwoWay bindings, and update the same setters as manual input. Cancelling changes nothing.
No file is created by a folder picker; output registration, local/network confirmation,
rights, audit, source capture and collision logic are unchanged. Archive confirmation
still resets in its existing setter when the directory changes. Console choice creates
its STA and hidden dialog owner only on explicit export; cleanup finishes before its
task receipt. No WPF Application, SQL connection or business runtime is constructed.

## Verification

- Managed WPF Release build: PASS.
- Focused real WPF/native-dialog proof: 7/7 checks PASS (compact accessible icon,
  inherited disabled state, native folder cancellation preserving path/binding,
  SetCurrentValue binding contract, existing open-dialog cancellation, native save
  cancellation, console STA save cancellation).
- Existing local/archive output-model and console-screen regressions: 18 passed, 0 failed/skipped.
- All successful invocations: normal exit, WholeTreeProven, PipesDrained, no forced
  cleanup; unique Local mutex explicitly returned. No shared stand admission.
- An initial proof build referenced internal MainWindow directly; corrected to
  assembly reflection, then build and runtime proof passed.

Proof uses actual native dialogs and timed cancellation, not physical keyboard/mouse
selection. Accepted-path propagation is checked through the exact WPF binding update
contract; it does not claim an end-to-end archive/disk publication or SQL check. Codec
behavior is unchanged, so no additional TIFF/PDF corpus benchmark was run.

Reproduction: build tools/tiff-backends/GuiProof with Invoke-TiffTask.ps1 -Case BuildGui;
set DOCVIEW_PATH_DIALOG_PROOF=1 and use -Case Gui with a fresh owned artifact directory.
The mode returns path-dialog-proof.json without executing the TIFF corpus scenario.
Evidence paths and guard receipts are recorded in path-dialog-evidence.json.

Revision45 Managed/Native published directories and pinned source 5639573d remain intact.
This UI follow-up requires a separate coordinator integration; B's current validation
must keep using the immutable pair.
