# DocView.UiAutomation

Development-only .NET 10 Windows console tool using framework UI Automation,
WPF PNG encoding and user32/gdi32. No NuGet package, WinForms, XAML, driver,
browser automation or Python installation is required. Production projects do
not reference this tool. `Program.Main` consumes one JSON request from the
PowerShell launcher; `--probe` creates an isolated synthetic WPF test window.

`WindowDriver` validates process/window ownership, performs UIA operations and
owns/disposes capture resources. `ProbeWindow.Verify` starts and owns a child
probe, checks observable results and closes it in `finally`. The launcher owns
the request/log files and imposes a default 20-second process deadline. The
maximum configurable deadline is 60 seconds; timeout kills only the owned tool
process tree. Calls are synchronous inside that disposable tool process and
must never be embedded in a production UI thread.

Only executables below this checkout and its sibling `docView_old` are accepted.
Run in the same unlocked interactive desktop and at a compatible integrity level
as the target. Foreground acquisition/input can be denied by Windows or UIPI;
the tool reports the failure instead of bypassing OS restrictions. Do not run
parallel input scenarios or target unrelated user applications.

Prefer unique AutomationId (or Name) with InvokePattern/ValuePattern or
SelectionItemPattern (`select` for tree nodes/grid rows). Inspection
uses the UIA ownership tree; actions additionally stop at the nearest Window
boundary. An owned top-level WPF window may appear below its owner in UIA, but
identical control IDs in that child must never make the owner's selector ambiguous
or redirect an action. The probe self-test covers duplicate `Input` IDs and checks
that neither window's text changes when the other is targeted. Inspection
is bounded to 500 controls and depth six. Text values are omitted, but names,
titles and screenshots can still contain sensitive data: use synthetic fixtures
and keep artifacts outside Git. Password controls reject `set-text`.

Mouse coordinates are physical pixels relative to the outer window's upper-left
corner. The tool is DPI-aware and rejects coordinates outside the window or
covered by another process. Coordinate actions report `CoordinateFallback=true`;
record that weaker selector in the scenario log. Key chords support Ctrl/Shift/Alt,
letters/digits, Enter/Tab/Esc/Space/Backspace/Delete, arrows, Home/End, F4 and F10.
The saved-query tree scenario uses Shift+F10 on the selected, owned tree node
to exercise its actual context menu; foreground ownership is still required.
`drag -Key CTRL` holds Ctrl for the gesture and releases it in finally, including
failed mouse operations; other drag modifiers are rejected. For the modern app,
default window resolution prefers the stable DocView.MainWindow UIA identity:
Process.MainWindowHandle can temporarily identify a WPF tooltip. Explicit dialog
HWNDs still take precedence and every resolved window is checked against its PID.

Screenshots use PrintWindow for one HWND, not the desktop. The target must be
restored; captures are limited to 32 million pixels, saved as a new PNG, and
never overwrite an existing file. GPU/protected/custom windows may produce blank
content despite a successful API result; visually inspect important checkpoints.
No full-desktop fallback is automatic.

Build, run and smoke-test commands are in [tools/README.md](../README.md).

`select` and `invoke` use semantic UIA patterns on the verified HWND;
they do not inject global input and do not require foreground-stealing permission.
`close` posts standard WM_CLOSE to that validated HWND because WindowPattern.Close
could acknowledge an owner request without raising Closing while an owned dialog
remained open. Application close guards and asynchronous cleanup remain effective;
the scenario must assert actual shutdown with a deadline. Keyboard,
mouse actions retain the foreground guard. `set-text` uses scoped UIA ValuePattern,
rejects password controls and needs no global input or focus. Activation is observed for
up to one second because Windows queues it across processes. A failed native
input self-test is reported separately from successful semantic scenarios.

`toggle` uses TogglePattern on the validated window (for thumbnail/action-panel
buttons), without global input or foreground acquisition. A scenario reads the
current state first, toggles only when needed, and waits for the requested state;
it must not assume two toggles are equivalent to an explicit state assignment.