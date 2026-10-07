# B-UI-04-A-CLOSE-01 — завершение owned document picker

Owner: A, existing View lifecycle; B's revision5 authorizes visual expressions only.
Status: OPEN. Reproduced on baseline62d0aed and final651c11c; not introduced by
the two local menu-font initializers in this package.

Trigger: real SearchDocumentPickerWindow, public SearchDocumentPickerViewModel /
SearchDocumentPickerSurface and an empty authorized synthetic result reader;
no imaging factory/borrowed preview, no external handlers. Wait for Loaded/idle,
native Shift+F10 opens the existing Documents paging ContextMenu, capture its HWND,
native Escape dismisses it, then request closure of the actual dialog.

`SearchDocumentPickerWindow.OnClosing` cancels the first close and drains existing
owners. With already-completed disposal/initial/external tasks, the await completes
synchronously and `finally { allowClose = true; Close(); }` runs while WPF is still
closing the same window. Native host crashes with InvalidOperationException /
VerifyNotClosing; independent worker reports exit1. This is a public-port fast-drain
case, not evidence that the normal production preview route was executed.

Expected: actual window closes, owned tasks drain, caller completion resolves once,
no unhandled reentrant close, no mutation. Preserve ownership/cancellation/error
semantics and test the synchronous fast-drain path as well as pending drain.
B did not change closing handlers or suppress the product exception.

Finite reproduction (under the shared lease, only its own host tree is cleaned):

```powershell
.\tools\validation\ui-parity\Test-CompletedDialogs.ps1 `
  -ArtifactDirectory "$env:TEMP\docview-b-ui04-picker-repro-new" -DocumentPickerOnly
```

The directory must be new. Source/controller setup is in CompletedDialogProbe;
native phases/geometry and before/after captures are pinned at evidence2192fce.
Full original exception logs remain private in TEMP. Typed historical failures
are in `docs/ui-parity/evidence/b-ui-04-completed-dialogs-20261007/receipts/failures.json`.
Actual native exit code was not retained by these failed wrappers; do not invent it.
