# B45-CLOSE-122 — bounded diagnostic handoff

Original failure is retained: product5639573d, measured runner6d093347, third
Full Managed run (278 PASS /2 TIMEOUT). The single close during last-page load
timed out after31865ms; subsequent activation reused the enabled page2 window,
then a later ordinary close passed in47ms. Neither that retry nor cleanup is
accepted as success for the original request. Original Full3/3 remains open.

## Observations, not a claimed product fix

Revision46 original merge builds and initial122 route are recorded separately in
merge-validation.md. Eight initial close/reopen cycles passed. After additive
tracing, eight more cycles passed with one UIA request per close. Native thread
receipts at every request had Known=true, Flags=0, Capture=0, MenuOwner=0.
Two additional cycles verified the final typed trace/file contract. Their actual
main-window log contained3 complete distinct lifecycle IDs, including the final
document: SourceInitialized, SC_CLOSE, WM_CLOSE, ClosingEntered, DrainStarted,
SurfaceDrained, ControllerDrained, FinalCloseQueued, Closed, RegistryRemoved.
The final asynchronous close produces the expected second WM_CLOSE/ClosingEntered.

Actual WPF framework negative controls reproduce the *symptom*: with a context
menu open or Mouse.Capture held, one WindowPattern.Close returns while Closing
is never entered, the window remains enabled, and no close occurs in1500ms.
An ordinary window closes in37.4ms. Fresh controls that release their own menu
or capture **before their first close** close in3.6/3.4ms. Surviving negative
controls were explicitly cleaned up after recording the failure, not retried to
manufacture PASS. This establishes a possible delivery mechanism, not its presence
in the original failure.

Original run-3 gesture receipts show Capture=0 after the122 preview/editor gestures.
The failure snapshot's foreground8258924 is the document HWND seen in the preview
gesture, while10879656 is the main window. This does not prove a wrong target or
foreign focus. Neither capture/menu state at the close request nor a product
Closing-entry trace exists in that original run. WM_NULL on main is insufficient
to prove child delivery or completion of surface/controller drain.

## Changes and next discriminating evidence

Checkpoint15bb5c2f added nonthrowing, observational lifecycle tracing and one-request
runner delivery receipts. The follow-up adds GetGUIThreadInfo flags/capture/menu/
move-size/focus on the exact owned HWND, positive/negative framework controls and
typed protected-file admission for payload-free lifecycle fields. It does not
change the dispose sequence, invoke Close twice, dismiss menus silently, lengthen
the timeout, release product capture, or hide the old failures.

Next authorized investigation should correlate the **first failing single request**
with native input state and exact product lifecycle ID/HWND/PID/start/session. No
SC_CLOSE/ClosingEntered points to delivery; entered Closing with unfinished drain
points to a concrete surface/controller phase. Only then change that layer and
run its negative controls. A full replay is currently additionally gated by the
unavailable37315 SQL fixture and current-user archive-export rights. The user's
existing mega TIFF works through actual workers under explicit synthetic metadata;
it is not a replacement for the original SQL route.

The diagnostic clock starts2026-10-11T20:22:43Z; the conservative60-minute wall
deadline is21:22:43Z. Final stop/status and evidence index are recorded in report.json.
No new diagnosis is to be started after that deadline. Unknown original cause must
remain DEFERRED_BY_USER_TIMEBOX and does not hold the console feature or agent B.
