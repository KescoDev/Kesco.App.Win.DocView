# A-DEV-01 subset desktop validation

Run only in the available interactive DocView stand session, sequentially with
other GUI/SQL stand work. Build Release first. No schema check/import is invoked.
Each scenario uses the existing independent `Invoke-DocViewUiScenario.ps1`
supervisor (600-second overall, 65-second step limits) and existing PID/HWND-scoped
UIA driver. Unknown open forms/menus, forced termination and missing result fail.
Never reuse an evidence directory or interact with another agent's process.

```powershell
tools/validation/subset-desktop/Test-DocViewSubsetDesktop.ps1 -Case Save
tools/validation/subset-desktop/Test-DocViewSubsetDesktop.ps1 -Case Copy -Unc
tools/validation/subset-desktop/Invoke-SubsetDesktopMatrix.ps1 -ArtifactDirectory "$env:TEMP\docview-subset-matrix-FRESH-GUID"
```

Cases: Save, Discard, Copy, UnknownFirst, UnknownSecond, CloseChooser, CloseSave,
CloseConfirm, CloseSubmit, InterleavedFirst. The complete matrix retains all prior
14 cases and adds InterleavedFirst local/UNC (16 total). The new regression tries
Q while P is unknown, after reopen, partial recovery, cancelled completion and
completed P with retained remainder; no Q window/publication is admitted. After
explicit disposition, actual Q succeeds once; a cancelled subsequent review
retains Q recovery. Exact canonical identities/counts remain private evidence.
Unknown cases inject only response loss via the existing
stand callback; actual encoding, publication, journal, recovery and ownership stay
real. UnknownSecond includes cancelled/fresh explicit completion approval after
readonly same-scope reopen. CloseSubmit requires an actually active owned worker.

Evidence stays in private TEMP: state, first failure, supervisor/native exit,
checkpoint PNGs, private logs and result. The scenario requires unchanged source
SHA256 (not logged), actual clean root/worker exit, no repeated catalog dispatch,
and real selected/original page metadata. The source is the existing three-page
synthetic PDF. UNC uses only the existing marked simulator share. No new fixture
or production/native provider is selected. Portable tests additionally exercise
stable revision, annotations/exclusions, failed transfer/disposal and retry.

The finite worker/environment deadlines are not relaxed for cold-start failures;
preserve such failures and report them separately from verified passes.
