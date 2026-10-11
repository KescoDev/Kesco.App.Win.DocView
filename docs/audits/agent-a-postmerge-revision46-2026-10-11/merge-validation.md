# Revision46 merge validation — baseline checkpoint

Original merge: 5e90cdf5b997e478e3d6f13e7a3cddfb6b966baa,
tree a4678b453efa42920841f8ab7a92b3fd0643db98.
Checkout activation: 5ba30684562df0c72b80aea1fa23fbc2091a7efc,
tree fd3c540666f5bdad742e773c04d13393dd705e11. The intervening commit
changes only AGENTS/task/review/start-here documents; product matches the merge.
Tracked working tree was clean before validation. Both unrelated untracked user
experiments remained untouched. No submodule pins were reported by git submodule status.

## Baseline checks before console feature

- Managed and Native WPF Release builds: PASS, original product source.
- Affected management/local/archive-output/SingleInstance/window/splitter/TIFF-PDF
  regressions: 26 PASS, one corpus-dependent test initially skipped because
  DOCVIEW_A45_ROUTE was not supplied; this is a required separate corpus gate,
  not a SQL test deliberately hidden.
- Existing path-dialog regression on original merge: 7/7 PASS.
- Existing main/editor resize/Escape proof: PASS after fixing a diagnostic sampler's
  sharing conflict; no product splitter behavior changed. This is routed WPF input,
  not physical input acceptance. Existing Core/Full evidence is not relabelled.
- Public --console actual executable, one GUI + separate observer, repeated launch,
  observer Esc/Ctrl+C/window close while GUI survives, five presentation presets,
  pause/resume and finite startup-failure/disconnect drain: 11/11 PASS after fixing
  redirected-handle input in the proof. Initial OwnConsoleInputFailed and its
  supervisor cleanup receipt remain as evidence. The fix opens attached CONIN$;
  it does not change the product console or activate foreign windows.
- Baseline document122 actual SQL-backed close/reopen during last-page load:
  8 cycles PASS. This does not reproduce or close B45-CLOSE-122.
- Extended native folder/report-dialog acceptance: 10 checks PASS including actual
  UIA accepted paths, unchanged cancellation/binding, and an owned local JSON write.
  Initial failed UIA selectors are retained; the proof now identifies the filename
  edit inside FileNameControlHost instead of assuming identical native child IDs.

Later lifecycle runs use additive typed close telemetry (a separate diagnostic
change), not a claimed pristine binary. Exact hashes and evidence roots are retained
in checkpoint-evidence.json. SourceInitialized / SC_CLOSE / WM_CLOSE / ClosingEntered /
DrainStarted / SurfaceDrained / ControllerDrained / FinalCloseQueued / Closed /
RegistryRemoved share lifecycle ID, exact HWND/PID/start/session and monotonic time.
No paths, document titles, payloads or connection strings enter these events.

## Runtime limitations retained

A CoreGui pilot with119/PDF125/mega37315/122 completed with failures. Printing was
explicitly refused as PrinterSelection/Unconfigured. A repeated no-submit pilot
with a per-invocation Microsoft Print to PDF selection passed print chooser/cancel;
it neither sets global printer preferences nor submits a job. Mega document37315
did not open in this current SQL/fixture context, so the route remains FAIL rather
than being turned green by increasing its timeout or inventing a replacement ID.

An actual119 selected-page archive-to-disk attempt was refused at CaptureSource:
"Нет права сохранения из архива." It made no PDF publication. No grants, SQL schema,
access pattern or permission guards were changed to bypass this current-user gate.
Library/worker tests and synthetic authorization evidence are separate from this
native archive business acceptance.

The user's existing mega-8.tif (458490818 bytes,8×192MP) was also exercised using a
read-only owned hardlink alias, synthetic metadata and actual workers. Managed and
Native main/editor thumbnail grids, scrolling, full-page frames, selection, rotate/
Undo and owned drain passed; source SHA256 remained unchanged. This adds no stress
corpus and makes no claim that missing SQL document37315 was repaired. Before this
run: available RAM about3.1GB, disk about54.3GB; runs were serial and source-sized
BGRA was not created. The hardlink shares original bytes without copying458MB.

Status: scoped builds/UI/lifecycle checks available, native119 export and current
mega SQL fixture acceptance gated; B45-CLOSE-122 under the user timebox. No Full3×
backend acceptance, performance comparison, domain/device acceptance or republish.
Frozen revision45 packages5639573d remain intact. Console feature has not started
at this checkpoint. Original failures remain immutable.

## Baseline follow-up before the console feature

The explicit existing-corpus TIFF→PDF worker gate was subsequently run rather than
left skipped. Selected page0 of119 and existing mega-8.tif passed independent
sample/geometry readback with the actual Managed worker: preparation670.6ms and
11587.4ms, readback405.4ms and3331.9ms respectively. Sources were unchanged and
owned working files remaining=0. This is an explicit import/worker contract test,
not permission to download from the archive as the current SQL principal. Native
results and exact evidence pins are listed in the final index. This does not close
the Full matrix, current37315 SQL fixture or production119 export-rights gate.

The accepted native-dialog proof was rerun with its publication receipt explicitly
identifying the owned synthetic JSON write:10 checks PASS, normal whole-tree drain.
