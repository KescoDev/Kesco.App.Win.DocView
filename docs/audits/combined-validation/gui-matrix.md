# MERGE-VAL-01 GUI validation

All checks use the combined Release application and its own Release child
workers. The existing UI launcher uses the freshly built Debug automation driver.
No GUI inputs overlap. Each scenario has an independently owned, finite parent;
pass requires native exit zero plus the existing explicit success result. The
negative overall/step timeout scenarios deliberately fail their inner scenario
and pass only when the expected deadline and owned cleanup are verified.

Canonical final invocation (private evidence directory, never repository output):

```powershell
& tools/validation/combined/Invoke-CombinedGui.ps1 -ArtifactDirectory $privateEvidence
```

The runner records exact script hashes, parameters, source SHA, timing/deadline,
process receipts and native exits in gui-results.json. For a single-case repeat,
use a NEW private evidence directory plus `-Only <Name>`; repeats supplement the
unfiltered run. The final matrix below is generated from actual completed cases.

## Inventory and applicability

42 top-level Test-DocView scripts were inventoried. FoundSearch is a compatibility
entry delegating to SourceSearch; SearchEditor delegates to SourceEditors. Those
underlying full workflows are executed, without duplicate wrapper runs.
PublishedRuntime is a dot-sourced package-runtime assertion rather than a separate
Release-build GUI scenario. Self-contained packaging is not changed or accepted
here. SchemaImportGuards invokes the schema importer and is excluded by the user's
schema/import prohibition; in-memory SchemaGuard parser unit cases remain in the
full xUnit suite and never query the database. No excluded implemented stand GUI
workflow is replaced by a fake. Matrix variants exercise real local UNC access,
fax simulator, recovery/close branches and both actual Chromium return transports.
The default manual-read case covers semantic read marking. A supplemental real
native Space-key case also passes; automatic reading is separately covered.

## Evidence and visual limits

Raw screenshots, states, failures and stdout/stderr remain in private TEMP.
Real rendering checkpoints were inspected for the shared source-style shell,
source criteria/catalog/type editors, native page-200 selection, PDF/TIFF notes,
independent editor, conflict draft and actual Chromium selection pages/results.
This is a combined regression review, not a matched legacy screenshot audit of
every window. It does not establish pixel/production visual parity. The older
failures and exact test-tool corrections remain in [findings](findings.md).
The removed development ClearHistory toolbar is not applicable to the current
source-style layout; Application clear-history tests remain active.

## Final outcomes

The complete unfiltered `gui-final-all-2` attempt executed all 53 cases: 52 passed,
one failed, native parent exit 1. EditorConflict correctly froze the dirty draft,
but its exact-text assertion accepted only the state-projection message and
rejected the equally valid command-completion message. The first failure and
successful fixture restoration remain preserved. A tool-only correction in
`97ad3bdc17c272b9ae0d2f994c3a3ed364e717e1` accepts exactly those two existing
messages while retaining every freeze/dirty/cancel/discard/reopen assertion.
The supervised EditorConflict repeat passed (20.72 seconds, native exit 0).
Thus all **53/53 required scenarios have successful final evidence**, using
the batch plus this explicit repeat; the original batch is not relabeled green.

Application/driver/test binaries remain the unchanged cc34d2d build, verified by
all six SHA-256 values after testing. Batch source receipts are cc34d2d; the
conflict repeat and supplemental native-key receipts are 97ad3bd. That latter
commit changes one PowerShell scenario only, not compiled code or test DLLs.

Each batch row's evidence is `gui-final-all-2/<Name>/` beneath the private root
recorded in handoff. EditorConflict final evidence is instead
`gui-final-conflict-2/EditorConflict/`. Each contains parent stdout/stderr,
completion/result, request parameters and receipts where published; screenshots
are under its artifacts directory. Script hashes/deadlines remain in gui-results.
Parameters below exclude only the generated private output directory/path.

| Scenario | Script and input parameters | Final status | Native exit | Seconds / deadline | PNG checkpoints |
| --- | --- | --- | --- | --- | --- |
| ui-self-test | `Invoke-DocViewUi.ps1` (Action=self-test; TimeoutSeconds=60) | PASS | 0 | 2.64 / 90 | 0 |
| state-publication | `Test-DocViewUiScenarioState.ps1` | PASS | 0 | 0.67 / 60 | 0 |
| migration-plan | `Test-DocViewMigrationPlan.ps1` | PASS | 0 | 1.15 / 60 | 0 |
| timeout-overall | `Test-DocViewUiScenarioTimeout.ps1` (DeadlineKind=Overall) | PASS | 0 | 24.03 / 90 | 1 |
| timeout-step | `Test-DocViewUiScenarioTimeout.ps1` (DeadlineKind=Step) | PASS | 0 | 16.55 / 90 | 1 |
| shell | `Test-DocViewShell.ps1` (Configuration=Release) | PASS | 0 | 6.1 / 120 | 1 |
| archive-demo | `Test-DocViewArchive.ps1` (Configuration=Release) | PASS | 0 | 9 / 180 | 2 |
| archive-sql | `Test-DocViewArchive.ps1` (Configuration=Release; SqlStand=True) | PASS | 0 | 8.46 / 180 | 2 |
| archive-sql-notifications | `Test-DocViewArchive.ps1` (SqlNotifications=True; Configuration=Release) | PASS | 0 | 8.1 / 180 | 2 |
| Catalog | `Test-DocViewCatalog.ps1` | PASS | 0 | 41.08 / 600 | 9 |
| TypeLookup | `Test-DocViewTypeLookup.ps1` | PASS | 0 | 89.07 / 600 | 3 |
| SourceEditors | `Test-DocViewSourceEditors.ps1` | PASS | 0 | 45.21 / 600 | 17 |
| SourceSearch | `Test-DocViewSourceSearch.ps1` | PASS | 0 | 21.88 / 600 | 6 |
| SavedQueryTree | `Test-DocViewSavedQueryTree.ps1` | PASS | 0 | 34.86 / 600 | 4 |
| DocumentWork | `Test-DocViewDocumentWork.ps1` | PASS | 0 | 17.32 / 600 | 3 |
| FolderCreate | `Test-DocViewFolderCreate.ps1` | PASS | 0 | 14.38 / 600 | 2 |
| FolderDelete | `Test-DocViewFolderDelete.ps1` | PASS | 0 | 27.9 / 600 | 2 |
| FolderRename | `Test-DocViewFolderRename.ps1` | PASS | 0 | 17.25 / 600 | 2 |
| FolderMove | `Test-DocViewFolderMove.ps1` | PASS | 0 | 28.19 / 600 | 2 |
| FolderRules | `Test-DocViewFolderRules.ps1` | PASS | 0 | 15.77 / 600 | 3 |
| SharedFolders | `Test-DocViewSharedFolders.ps1` | PASS | 0 | 20.78 / 600 | 3 |
| Substitution | `Test-DocViewSubstitution.ps1` | PASS | 0 | 24.44 / 600 | 3 |
| Properties | `Test-DocViewProperties.ps1` | PASS | 0 | 55.36 / 600 | 18 |
| MailingLists | `Test-DocViewMailingLists.ps1` | PASS | 0 | 16.92 / 600 | 3 |
| MessageRead | `Test-DocViewMessageRead.ps1` | PASS | 0 | 24.96 / 600 | 5 |
| Messages | `Test-DocViewMessages.ps1` | PASS | 0 | 20.98 / 600 | 3 |
| MessageSend | `Test-DocViewMessageSend.ps1` | PASS | 0 | 20.93 / 600 | 3 |
| Notifications | `Test-DocViewNotifications.ps1` | PASS | 0 | 12.94 / 600 | 1 |
| WorkBatch | `Test-DocViewWorkBatch.ps1` | PASS | 0 | 26.74 / 600 | 4 |
| WorkHistory | `Test-DocViewWorkHistory.ps1` | PASS | 0 | 19.92 / 600 | 3 |
| Mvvm | `Test-DocViewMvvm.ps1` | PASS | 0 | 40.01 / 600 | 2 |
| UiIcons | `Test-DocViewUiIcons.ps1` | PASS | 0 | 6.07 / 600 | 1 |
| WorkspaceDisplay | `Test-DocViewWorkspaceDisplay.ps1` | PASS | 0 | 30.05 / 600 | 5 |
| Logging | `Test-DocViewLogging.ps1` | PASS | 0 | 5.52 / 600 | 1 |
| Content | `Test-DocViewContent.ps1` | PASS | 0 | 96.78 / 600 | 6 |
| NativeContent | `Test-DocViewNativeContent.ps1` | PASS | 0 | 25.39 / 600 | 4 |
| Editor | `Test-DocViewEditor.ps1` | PASS | 0 | 235.45 / 600 | 12 |
| EditorConflict | `Test-DocViewEditorConflict.ps1` | PASS on explicit repeat; first FAIL | 0 | 20.72 / 600 | 1 |
| Stamps | `Test-DocViewStamps.ps1` | PASS | 0 | 23.09 / 600 | 3 |
| Save | `Test-DocViewSave.ps1` | PASS | 0 | 16.19 / 600 | 5 |
| SaveRecovery | `Test-DocViewSaveRecovery.ps1` | PASS | 0 | 26 / 600 | 6 |
| message-read-automatic | `Test-DocViewMessageRead.ps1` (Automatic=True) | PASS | 0 | 23.04 / 600 | 3 |
| message-send-missing-recipient | `Test-DocViewMessageSend.ps1` (MissingRecipient=True) | PASS | 0 | 11.07 / 600 | 2 |
| preview | `Test-DocViewPreview.ps1` (Executable=C:\docView_migration\docView\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe) | PASS | 0 | 21.06 / 240 | 8 |
| preview-stress | `Test-DocViewPreview.ps1` (Stress=True; Executable=C:\docView_migration\docView\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe) | PASS | 0 | 30.18 / 300 | 11 |
| save-unc | `Test-DocViewSave.ps1` (Unc=True) | PASS | 0 | 18.23 / 600 | 5 |
| save-fax-simulator | `Test-DocViewSave.ps1` (Fax=True) | PASS | 0 | 8.2 / 600 | 2 |
| recovery-close-prompt | `Test-DocViewSaveRecovery.ps1` (CloseDuringPrompt=Recovery) | PASS | 0 | 21.4 / 600 | 6 |
| recovery-close-root | `Test-DocViewSaveRecovery.ps1` (CloseDuringPrompt=Root) | PASS | 0 | 18.5 / 600 | 5 |
| recovery-unc | `Test-DocViewSaveRecovery.ps1` (Unc=True) | PASS | 0 | 27.38 / 600 | 6 |
| stamps-regular-catalog | `Test-DocViewStamps.ps1` (RegularCatalog=True) | PASS | 0 | 36.8 / 600 | 6 |
| web-selection-http | `validation\combined\Test-CombinedWebSelection.ps1` (Transport=http) | PASS | 0 | 11.19 / 240 | 2 |
| web-selection-stdio | `validation\combined\Test-CombinedWebSelection.ps1` (Transport=embedded-stdio) | PASS | 0 | 10.53 / 240 | 2 |

## Supplemental native keyboard input

`Test-DocViewMessageRead.ps1 -NativeKeys $true` passed under an equivalent private
finite parent (`Invoke-CombinedNativeRead.ps1 -Only message-read-native-keys`):
native exit 0, 30.75 seconds. Actual Space reads an unread selected row, a second
Space never unreads it; mixed selection, all employee counters, shared LIFO
history and normal owned-queue shutdown are also checked. No unexpected dialog.
Evidence: `gui-native-space-final/message-read-native-keys/`.

After all final GUI runs, a read-only receipt found 140 documents, 140 work rows,
140 rights, three fixture employees and zero notification registrations.
All 85 recorded application PID/start-time receipts are no longer live.
These counts and fixture-specific cleanup assertions do not establish an entire
database byte comparison. No schema/column/import check was enabled.
