# Connected standalone image workflow

Run `Test-DocViewImageWorkflow.ps1` in the unlocked Windows stand session after a
Release build. Cases: `Full`, `LostSave`, `LostDelete`; `-Unc` changes actual archive
IO to the marked SMB share. All evidence goes to a new private TEMP directory.
The shared finite supervisor and window-scoped driver are borrowed unchanged.
Never run concurrently with another GUI/SQL/stand fixture owner.

The scenario creates its own strict stand namespace, seeds a synthetic PDF,
selects the original document by its actual visible catalog ID, and loads images
only for the selected metadata row. Full covers live SaveAll/new document and
same-image replacement, explicit cancel and dirty disposition, current reopen,
main-image refusal, and allowed non-main metadata deletion. Fault cases exercise
the existing publication seams and exact readonly recovery/explicit save completion.
No native database writes, browser, physical deletion or default cache change.

Every expected form/result has a finite wait and a state heartbeat. Unknown dialogs,
missing controls, disabled admission, unchanged state, application exit, nonzero
native exits or source/history hash changes fail. Failure artifacts are retained;
only owned processes are cleaned. PASS requires actual normal root/decoder exits
and exact explicit publication/deletion counts. Screenshots/receipts/checksums and
private catalog data must not be committed. Inspect checkpoint PNGs separately:
automation PASS alone is not visual acceptance or production parity.
