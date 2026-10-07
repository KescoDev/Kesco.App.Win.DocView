# BUI-F06 — bounded diagnosis, not an asserted fix

Source/tool checkpoint `f8024d7c4d2103b0f27f919dfbc5ec46816a23dd`, branch
`codex/agent-a-development`. Registered by
[coordinator review](agent-b-ui-01-checkpoint-review-2026-10-06.md).
Status: **OPEN / NOT_REPRODUCED_IN_TWO_SEQUENTIAL_RUNS**. No production/UI
predicate, binding, handler or reserved MainWindow file was changed.

After the A-DEV-01 matrix and full SQL/save suite finished, the unchanged
`tools/Test-DocViewSharedFolders.ps1` ran twice sequentially under its existing
300-second overall / 35-second step supervisor. Both passed **11 checks**, including
ReadOnly/FullAccess navigation, add/undo/redo/remove, owner-folder selection,
Menu.SharedAccess, immediate grants and actual owned main/child closure. The
successful helper exit is observed; its receipt does not separately record the
native application exit code. No native exit-zero claim is added for these
diagnostic runs. The new subset matrix independently records native exit 0.

Private evidence is under the A-DEV-01 TEMP root named in
[subset validation](../features/agent-a-b13-subset-desktop-validation.md):
`sharedaccess-diagnostic-1`, `sharedaccess-diagnostic-2`, and
`sharedaccess-diagnostic-summary.json`. State version 100 records actual main/child
exit in both; each has its own process/start-time identity and checkpoints.
Application/tool fingerprints remain those of final-source-binaries-2.json.
This is synthetic demo behavior, not SQL grants or production permission testing.

Prior B baseline/final Menu disabled Menu.SharedAccess failures remain valid
reported evidence. Their raw artifact directory was not available at the reported
relative TEMP location in this session; B's published validation/review was read.
Two successful independent runs do not identify a cause or close that finding.

## Verified static path and further capture

MainWindow.Layout.cs:167 binds Menu.SharedAccess to the existing Folder.Share
command. ArchiveShellViewModel.CanExecute("Folder.Share") requires no navigation
review and CanOpenOwnerSharedAccess: SharedIdle, Work context and actual owner
folder with a real FolderId. SharedIdle additionally checks capability, owned
work/catalog dialogs, folder editor, history, read-mark operation and workspace
busy state. MainWindow.cs tree selection calls workspace.SelectAsync; it skips
events while model selection reconciliation, workspace application or selection
restoration is in progress. UpdateState reports actual child-window state to the
portable shell. MainWindow.SharedFolders.cs owns membership closure and possible
workspace refresh before state update. The script selects Folder.1.11, awaits
Archive.Refresh readiness, then checks the visible menu enabled state. Refresh
readiness alone does not prove every owner-sharing prerequisite.

These are verified call paths, **not a proven race/deadlock explanation**. At a
future failure retain actual tree selection/context, selected folder owner
capability, visible enabled/disabled controls, in-flight navigation/reconciliation,
owned dialog state and command timing before retry. Compare with an adjacent
successful run on the same committed source. Do not bypass owner checks, guess
IDs, add sleeps or weaken shared tests.

The four reserved MainWindow files remain untouched. No transfer request or
executable correction is justified by these two successful observations.
If reproduction proves one is needed, request exact path/change/contract from
the coordinator before editing; no new main migration stage is authorized.
