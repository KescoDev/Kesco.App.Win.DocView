# Exact handoff to A / coordinator: B-LEGACY-UI-POLISH-09

Product examined: **0dd9fa36b71df3cb628194d97d25322b6ac6f60c**, tree **bf2c4deefff715a2a50445cfe7981ead823c7da8**. Tool extension **3726565f61a1e372ec1de5bedcd458ce96e936cf** has identical `src` tree **6d8d6ad50377aa765bf3ca74a7204996f107adcf**. These are proposals, not applied fixes or production acceptance. No moving A ref was imported.

## H01 — Native electronic-form print chooser styling

Physical A file `src/DocView.Presentation.Wpf/ElectronicForms/NativeElectronicFormPrintDesktop.cs`, blob **05b6ed674f3d905f33a79ae5c288ca47679668b1**, nested `FormPrintWindow` constructor. Actual chooser was created by the real desktop `CreateAsync` using read-only synthetic facts, an unsupported renderer and no printer submission. Its Segoe UI 12 / white surface and default button sizing differ from the source-backed dialog family. Normal and minimum captures are in `DocView-Polish09-after-shell-fe13688331cd4bdc9408a2bf8c6c6b57`, `FormPrintWindow-10-native.png` and `-11-native.png`.

`native-form-print-style.patch` adds one explicit `LegacyParityVisuals.Dialog(this)` and replaces the three button factory calls with `FeatureVisuals.Button`. Retains handlers, language marks, IsDefault/IsCancel, CanOpen/IsBusy, bindings, child/preparation lifetime. Expected result: Microsoft Sans Serif 11, system dialog background, text actions at least 87×27 with caption growth. `git apply --check` passed; patch was not applied. After A applies it, rebuild and run `Invoke-PolishProof.ps1 -Mode shell -Language ru`, then EN/ET chooser checks and supported-renderer lifecycle tests separately. Prepare/Open/printing were not invoked here.

## H02 — Escape closes an owned window while a ComboBox is open

Reproduce on product above: build the probe and run `Invoke-PolishProof.ps1 -Mode save -Language ru`, `-Mode editor -Language ru`, `-Mode shell -Language ru` while the exact owned window can acquire foreground. Nine failures are retained in the final RU receipts: Save requisites, rendition save, marker/frame/text/note annotation, annotation groups, editor main, A form-print chooser. `keyboard-failures.json` reports `Combo Escape dismissed its dialog or failed to close popup`, `Closed=true`. Final scenario runs continue after recording this failure, so their supervisor `Success=true` does **not** mean keyboard acceptance.

Confirmed handlers in `DocumentSaveWindow` constructor (line83), `DocumentRenditionSaveWindow` constructor (line141), `EditorAnnotationWindow` (line83), `EditorAnnotationGroupsWindow` (line58), and `FormPrintWindow` intercept PreviewKeyDown Escape and immediately Close. For editor-main, inspect the existing window/controller path as well: the observation is confirmed, but do not assume the same handler without tracing it. The 105-file source contract check confirms these handlers were not changed by B's styling.

Minimal behavior change for A: allow the focused owned ComboBox's open popup to consume Escape before window cancellation; keep the existing window Close path when no child popup is open. Save has its type chooser, rendition has its storage chooser, annotation dialogs have their own color/font/group choosers. Apply the same rule to owned DatePicker/calendar/context-menu and owned child dialogs where applicable, without forwarding input to another window or altering default-No/CanExecute. Add a concrete regression: F4 opens, first Escape closes only popup, focus returns to chooser; second Escape closes the window and completes owned cleanup. Also verify multiline Enter and Tab/ShiftTab. EN/ET input attempts were foreground-blocked and are metadata-only, not additional native passes.

## H03 — Web selector closing reentrancy

File `src/DocView.Presentation.Wpf/WebSelection/WebSelectionWindow.cs`, product blob **465c32eab0e1f392bd469a281214c16b3eedd50f**, `OnClosing` finally, line100. Physical file is B visual ownership, but its behavior/lifetime belongs to A. B changed only Dialog styling and cancellation-button appearance.

Run `Invoke-PolishProof.ps1 -Mode web -Language ru` with tool3726565. This uses the actual window, an unstarted real browser, owned loopback endpoint and synthetic.invalid origin, then normal cancellation. With synchronously completed disposals, `allowClose=true; Close()` runs inside the first Closing event. WPF throws InvalidOperationException: window visibility/Show/Close/EnsureHandle cannot be called during closing. Canonical failure directory `DocView-Polish09-after-web-ad34f2fda2744ac284e970c36d17c998`; dispatcher stack includes Window.VerifyNotClosing, Window.InternalClose, OnClosing.MoveNext. Supervisor exit **-532462766**, ActualExit=true, ForcedCleanup=false; invocation mutex returned. This is a product failure, not missing SQL/EWS permissions.

`web-selection-close-proposal.patch` replaces the final direct call with `await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });`, matching the already queued closing pattern in rendition save. `git apply --check` passed; proposal is unexecuted and unapplied. A must validate both synchronous and delayed browser/startup/endpoint completion, disposal errors, user cancellation and completion task result. This controlled failure does not assert that every initialized browser necessarily fails.

## H04 — Fixed-scope demo root needs an owned read-only construction seam

`DocumentSaveStandWindow` creates `DocumentSaveStandDesktop` internally and Loaded executes InitializeCommand. The desktop selects fixed SaveGui/simulator fixture roots, so merely showing it initializes shared fixture data rather than the invocation's unique target. It also composes fax actions. It was source-reviewed, not opened. Blocker is **BLOCKED_SCOPE_LIFECYCLE_SEAM**, not a SQL permission claim.

A can add an optional read-only desktop factory / unique fixture scope and a non-fax mode without auto-init effects; preserve normal production/demo defaults. B can then inspect the real root without mutating VM private fields, shared fixtures, or fax state. Native save/forms were instead viewed individually through their real constructors and isolated public VM commands.

## H05 — Remaining validation and existing caption/accessibility gaps

Native125/150/200% are blocked by actual HWND DPI96; exact mismatch receipts and future commands are in `dpi-matrix.csv`. No shared display settings were changed. Native EN/ET foreground input was unavailable; real HWND screenshots and WPF/UIA traversal remain valid visual/metadata evidence. Screen-reader acceptance and focus return from arbitrary child dialogs were not proven.

The action-caption additions are limited to48 EN/ET dictionary entries; existing unmarked body captions and VM/provider status strings often remain Russian. Existing literal actions such as draft Don't save and recovery Finish remaining retain source text where the catalog has no corresponding key. This is not a full localization claim. `keyboard-accessibility.csv` explicitly records empty UIA names and missing label associations; these are observations, not a screen-reader PASS. Any follow-up should add explicit source-backed names/labels in the owning view, never translate document/SQL content or introduce a global visual traversal.

Real EWS/domain endpoints, scanner/printer drivers, rendered electronic forms and SQL-native side effects remain USER_DEFERRED. Fax is excluded entirely. There is no shared stand lease or queue.
