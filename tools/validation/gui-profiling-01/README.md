# Three-run DocView GUI/async text profiling

Run on an interactive Windows desktop under the ordinary authorized domain operator with an existing complete DocView package and `package-manifest.json`. The self-contained automation ZIP created by Build-ProfileBundle.ps1 requires no SDK or separately installed .NET runtime. Running directly from these source files requires the .NET 10 SDK to build the external UIA runner. The entry script builds only this runner when needed, verifies package hashes, executes three sequential identical GUI routes, retains failures and produces a text report and CSV. No production source rebuild or library replacement.

Copy this entire directory, not just its PS1, to the test machine. Prepare a **private** route JSON containing authorized existing domain document IDs, their actual page counts and optional unique `CaptionContains` strings. The local example is exclusively for the current synthetic stand; do not reuse its IDs in the domain. Use multiple existing supported formats and sizes. Keep full identities/paths/logs outside Git. No password or connection string belongs in this JSON.

```powershell
.\Invoke-DocViewGuiProfile.ps1 `
  -PackageDirectory 'C:\DocViewPackage' `
  -RouteConfiguration 'C:\PrivateProfile\domain-route.json' `
  -EvidenceDirectory 'C:\PrivateProfile\Evidence' `
  -ExistingIncomingFile '\\test-server\authorized-share\existing-document.tif' `
  -RunDeadlineSeconds 900
```

`ExistingIncomingFile` is optional for a domain route; it exercises incoming preview/cancel only, without pressing Import. Omitted incoming coverage is not measured. Do not pass trailing backslashes in quoted package/file arguments. The local stand baseline additionally uses `-CorpusInventory` from Get-ExistingCorpus.ps1 to bind the existing actual 1000-page TIFF; it never generates a corpus.

DocView itself reads registry-first `HKCU\SOFTWARE\Kesco` / environment `DS_user`, `DS_doc`, `DS_person`, `DS_buh` under this user. This runner neither changes connections nor redirects archives, credentials or share permissions. Therefore the GUI uses actual configured SQL and archive/SMB paths and includes their real delays. It does not synthesize network latency or infer it from ping. Verify with the administrator that selected documents really resolve to the intended share/server; a local archive cannot demonstrate SMB behavior. No direct SQL schema probes or writes are needed for a domain run.

The main must have no existing DocView resident in its session: the runner refuses to forward to an unowned process. Other sessions are untouched. Each primary belongs to an exclusive Windows job with kill-on-close; the finite outer runner supervisor terminates only its own exact PID/start time, allowing the job to terminate owned descendants. No shared guard. Do not run under a scheduled-task service desktop or locked/disconnected RDP and interpret UIA failure as application performance.

Output: unique `%LOCALAPPDATA%\DocView\ProfilingEvidence\DocView-GuiProfile-<id>` (override with `-EvidenceDirectory`; never store the only evidence copy in TEMP) with `series.json`, each run's steps/result/logs/UI-response samples, `steps.csv`, `averages.csv`, `observed-calls.csv`, `operation-means.csv`, `log-quality.json`, `coordinator-report.txt`. `%TEMP%\DocView-GuiProfile-series-path.txt` is a convenience pointer. Source logs can contain document data: restrict access and share only the allowlisted summaries after reviewing document identifiers. Trace missing/dropped-event coverage is UNKNOWN, not proof of every project method being instrumented.

`-Pilot` performs one explicitly non-baseline run; no three-run mean. Do not mix pilot measurements into the baseline. After changing the runner/route, create a new complete three-run series. Existing files and archive rows are never overwritten; editor edits are undone/discarded. Physical print, mail, scanner, fax and native archive save are excluded. Pixel parity and some broader GUI capabilities remain separate coverage gates; a fast UIA outcome is not full content correctness acceptance.

Profile focuses on SQL/file/SMB/application/UI routes; image and worker boundaries are reported separately. External response sampling adds observer overhead and is identical in all three runs. Package/input hashing occurs before timing. Operation means are observed per-run totals at a single boundary and cannot be added to parents/children. Real network acceptance must be executed in the real test domain.

The route includes optional `FolderAutomationIds` for existing realized authorized folders; main panel width/height resizing; search and settings read/cancel; document properties; page navigation, viewport resize, zoom/rotation; thumbnail scrolling and actual multi-column reflow while resizing the thumbnail lane; editor range selection, flip/undo/redo, color change/undo, output/print chooser preparation/cancel; close during loading and reopen. Each unavailable route retains an explicit outcome. Folder IDs are installation/operator specific, so omit or replace local IDs in the domain. Thumbnail splitter movement accounts for the document window's DPI. UIA checks loaded visible thumbnails and page metadata/geometry, not pixel parity.

Optional `-SourceIntegrityManifest` takes a private JSON array of `{ "Path": "authorized existing source", "Sha256": "expected hash" }`; hashes are checked before and after all three runs, outside action timing. This reads full files over SMB if supplied, so label the series OS-cache-not-reset rather than cold-cache. Source hashing itself is not a UI performance sample. No configured manifest means source integrity coverage is NOT_CONFIGURED.

`editor-library-share.csv` preserves each attempt; `editor-library-share-means.csv` contains arithmetic means of three complete measured shares. Without pure-library correlated intervals the percentages stay blank. Optional DOCVIEW-CODEC-INTERVALS-v1 is described in the coordinator handoff. Inclusive worker time cannot substitute for pure codec time. The remainder is wall time outside observed library activity, not exclusive WPF CPU.

Never report a refused chooser, failed action, absent capability or deadline as fast successful completion. Successful means require three successful outcomes; observed attempt means retain all three attempts including failures. Full route completion is recorded separately from passing every action. Per-call operation totals overlap and are not a total project CPU profile.

Confirm-OwnedCleanup.ps1 adds a read-only CIM postmortem for original unverified PID receipts. It distinguishes absence and a reused PID with a different start time, preserves the original outcome, and never terminates a process. Missing or unreadable metadata remains unverified. Original action errors and collector verification errors are separate from route completion.

## Revision44 output compatibility

Output routing requires Editor.PageMenu / Editor.ThumbnailMenu, expandable Editor.Download.Menu / Editor.Print.Menu and visible Selected/All leaves. It opens the real focused owned target's context menu, waits for captured command readiness and invokes a unique visible owned leaf. No hidden-toolbar or direct-model fallback. Popup native HWND, PID/start/session are checked; duplicate UIA representations are deduplicated by RuntimeId; genuine ambiguity is refused.

Use route.output.example.json as a private corrected multipage route with -Pilot -RunDeadlineSeconds 240 for the OutputMenus module. Replace stand IDs/path with an already authorized existing document. Both page/thumbnail entries and Download/Print Selected/All chooser cancellation are required, along with empty-selection and captured-revision guards. Optional temporary local PDF publication verifies one versus all actual pages. No print submission, registration/grants or authorization bypass. This module excludes unrelated full search/settings/heavy/physical actions and cannot yield global Full acceptance.

PhysicalResize preview/editor invocations check release, Escape assertion before compensation, restored selection/anchor/geometry and the next normal drag after cancel. Foreground admission failure is SETUP_BLOCKED and stops the invocation after retaining the failure. Newly built bundles have their own hashes; older results retain their pins.

Runner.exe --self-test-owned-output-menus tests real WPF popup/UIA routing with controlled fixture opening, Selected/All semantics, disabled guards and simultaneous opening/cleanup errors. Fixture hooks reject an external PID, so they cannot drive product commands. This is not proof of physical input or product acceptance; production keeps foreground/focus guards.

### Exact-source stale menu revision proof

`OutputMenus` and focused `OutputGuards` require `RevisionGuardEvidence` pointing to a successful `source-menu-guard.json` for exactly the package source/tree. A closed popup is recorded as closed, never as an observed disabled property. The separate actual-WPF proof verifies eight disabled commands while an old captured menu stays open, using two views of the real shared draft and the normal UIA provider of the peer toolbar button. Fixture metadata/authorization/pixels are simulated; product menu/owner/revision/command code is real. Reflection constructs internal views only; no hidden or direct ViewModel command executes.

Build that host from a clean pinned checkout with `Build-NativeMenuGuardProof.ps1 -PinnedSource <checkout> -ExpectedCommit <sha> -ArtifactDirectory <artifacts>`. Pass its Directory to `Build-ProfileBundle.ps1 -NativeMenuGuardDirectory <directory>` to include the self-contained host. On the target machine run `Runner\published\Runner.exe --source-menu-guard <bundle>\NativeMenuGuard\NativeMenuGuardProof.exe <unique-evidence-directory>` first; then set the route's RevisionGuardEvidence to the resulting JSON and run the usual OutputMenus pilot. Neither executable requires an SDK on the target. Do not run source proof concurrently with physical input profiling.

Why not inspect an old hidden MenuItem provider: WPF defers CanExecute updates for closed groups and temporarily sets CanExecute=true (MenuItem.UpdateCanExecute); those properties do not validate a stale visible scope. See the official v10.0.0 source: https://github.com/dotnet/wpf/blob/v10.0.0/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/MenuItem.cs . The probe attaches after actual visual realization, captures before peer mutation, checks disabled old scope without reopening, then checks the recaptured fresh scope.

### Revision45 physical admission and conversion reference

Every physical press now carries its absolute virtual-desktop position. The initial exact control hit is still required. Before any drag delta, observe exact owned capture and target keyboard focus; missing admission is SETUP_BLOCKED, not a product timing. A bounded observation wait never resends the press. Capture/focus loss after admission is a separate failure. Release is observed drained before another gesture. This follows the [Thumb capture/focus contract](https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.primitives.thumb.dragstarted) and [MOUSEINPUT absolute virtual-desktop coordinates](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-mouseinput).

Reverse width restoration has separate receipts with before/after selection and anchor, recorded before compensation, one attempt, its own failure and duration. Intentional hold, capture-admission and release-drain measurements are separate receipt fields; absent timings remain null. `--self-test-physical-gestures` exercises 30 actual owned WPF release/reverse/Escape/subsequent gestures and a no-capture negative before movement.

`GestureSequence` explicitly runs the existing long GUI document/gesture order without submitting exports while a known export defect is being corrected. Require MouseResize=true and TemporaryExport=false. Its results never give Full acceptance. Full now also explicitly refuses TemporaryExport=false. Only the complete original Full route including exports can satisfy the final three-run gate.

The bundle includes independent `ConversionOracle\ConversionOracle.exe` and its `REFERENCE-CONTRACT.md`. It compares encoded PDF images and physical boxes against source TIFF using PdfPig/WIC, independently of product PDFium/libtiff. Run the oracle's `--self-test <unique-directory>` for preset negative controls. This is separate stored-data evidence; it does not silently replace displayed/rendered fidelity. Unsupported reference capabilities fail closed.

## Revision45 reference and source proof

TIFF exports require bundled independent stored-data comparison and an aligned common-renderer comparison against an independently authored reference. Fixed criteria and limitations: ConversionOracle/REFERENCE-CONTRACT.md. Historical raw preview hashes remain diagnostics. Stored-page and displayed/first-rendered-page scopes differ.

Build-DisplayedPdfProof.ps1 -PinnedSource <clean-checkout> -ExpectedCommit <sha> -ArtifactDirectory <directory> builds the optional actual-WPF analytical PDF/text host. Include with Build-ProfileBundle.ps1 -DisplayedPdfProofDirectory <host-directory>. Invoke Runner/published/Runner.exe --displayed-pdf-proof <host.exe> <unique-evidence-directory> <published-ImagingWorker.exe>. Synthetic metadata/authorization, actual product WPF source/worker, no SDK at execution. Separate from real-domain GUI acceptance.
