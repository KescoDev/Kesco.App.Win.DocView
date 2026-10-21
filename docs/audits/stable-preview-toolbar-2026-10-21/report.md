# Stable main preview toolbar — 21.10.2026

Latest direct user request only: keep main image controls on the same level as the main DocView controls, retaining their position across selection/content changes and disabling them until an image is displayed. This does not complete the separate A64 unified Email/Disk form task.

Product and probe pin: `edc4d9671a21e218abdc555e995e5d0480572945`, parent `20801cabe9f78ee1b3f0d3d02f3cfb44c3b483b1`, branch `codex/docview-rewrite`.

The old layout installed the preview band as another Dock.Top child. Both MainWindow.RightPane57 and DocumentContentSurface.Render collapsed it during selection changes, removing a row and moving the workspace. MainWindow.Layout now places the main and preview controls in a single Grid row. Each group uses native WPF ToolBar overflow so commands remain reachable at minimum width without wrapping or horizontal scrollbars. Existing controls, commands, bindings, icons and tooltips are retained.

RightPane57 supplies a gate for single archive selection and current host operations. The surface combines it with actual frame readiness, matching projected frame identity, image context and embedded editor state. The hosted band remains in place while disabled during loading, no/multiple selection, electronic form and embedded editing. Shutdown disables and drains the actual hosted controls. Ctrl+W retains its original WrapPanel, late web preference and visibility behavior. Page selector/TSF reentry protection is unchanged.

## Validation

Before builds: approximately 7.1 GiB free RAM and 62 GiB free C: disk. Native explicitly selected for every build. Product build passed; the initial complete build emitted existing documentation/package warnings. Focused final probe builds passed with WarningLevel=0 and NuGetAudit=false.

Actual WPF with synthetic archive/render/editing adapters, Legacy/Light/Dark: **110 checks passed per theme**. At widths 720, 1032 and 1280 DIP, body top stayed 52 DIP and command row height stayed 29 DIP through image → none → multiple selection → electronic form → metadata before frame → another image. The 1000-page frame and `/ 0` fallback did not add a row. Maximized layout retained both groups at the same height.

At minimum width both overflow menus were available, zoom was accessible in preview overflow, and choosing 50% changed actual DisplayScale to 0.5. Clearing selection while overflow was open disabled the retained controls. A held synthetic renderer verified that metadata alone did not enable the band. An actual embedded editor surface over CopySourceProof entered and returned without moving the workspace. A separate WPF viewer window verified the original band, late web preference, enabled Next/page selector, navigation binding and clear behavior.

The adapted legacy-main-f7 helper passed its existing composition, icons, menu, list and F7 checks. JSON includes every check name. Each toolbar run ended with DatabaseActivity.ActiveCount=0 and GlobalWait=null; no owned GUI/worker process remained. **STAND_RELEASED**.

Screenshots validate WPF geometry and command behavior. White images and synthetic thumbnail errors belong to fake adapters; this run does not assess TIFF/PDF decoding or image quality. No production SQL/UNC/SMTP, real mail, production writes, Full/soak or distribution publication occurred. SQL0/cacheOFF/Native/SQL120 product contracts were not changed. A61 gaps and other live acceptance gates remain open.

Protected host source was not read, edited or hashed; index metadata remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. User untracked DocumentEditingHostService.cs, tools/validation/merge-only-09 and both stashes were preserved. No worktree, branch, reset, clean, force or rebase was used. Root owns final push after review.

## Reproduction

Run sequentially on an available GUI stand from the repository root:

```powershell
dotnet build tools/validation/scanner-rotation-row-60/Probe/A60.Probe.csproj -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true -p:WarningLevel=0 -p:NuGetAudit=false -v:q
dotnet tools/validation/scanner-rotation-row-60/Probe/bin/tiff/Native/Debug/net10.0-windows/A60.Probe.dll <evidence-directory> Legacy Toolbar
# Repeat with a new evidence directory and Light / Dark.
dotnet build tools/validation/legacy-main-f7/LegacyMainProbe.csproj -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true -p:WarningLevel=0 -p:NuGetAudit=false -v:q
dotnet tools/validation/legacy-main-f7/bin/tiff/Native/Debug/net10.0-windows/LegacyMainProbe.dll <composition-evidence-directory>
```

The probe links CopySourceProof as a synthetic editing fixture. Its acquisition adapter is installed only inside the test to exercise the actual embedded pane without a production editing provider.

## Independent review and handoff

Executor: **GPT-6.1 Sol medium**. Reviewer: **Astra medium**, as explicitly requested by the user. Final review: **ACCEPTED scoped**, with no open confirmed P1/P2, on product/probe `edc4d967` and evidence `e52d03ce`. The reviewer read the source and evidence without running another build/GUI or opening the protected host. An intermediate Ctrl+W readiness regression was found and corrected before acceptance.

Root also inspected the minimum-width screenshot and confirmed that the final UI source matches the reviewed product pin. The only subsequent probe change normalizes UTF-8/EOF formatting without changing executable content. Temporary synthetic inputs/build logs were retained outside the repository at `C:\docView_migration\artifacts\stable-preview-toolbar-local-20261021`; the committed evidence in this directory remains self-contained. Original user untracked files and both stashes are preserved. **STAND_RELEASED**; no distribution was republished. The wider A64 Email/Disk assignment remains separate.
