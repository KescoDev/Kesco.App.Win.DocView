# Driver P2 — held input must not transform an allowed key into a global chord

Resolved in source on 2026-10-27. Before **every** native input batch the driver
checks the current high bits from `GetAsyncKeyState` for generic and left/right
Shift/Ctrl/Alt, both Win keys, all five mouse buttons and the virtual keys authored
by the batch. Any held state prevents the batch; the driver does not release keys.

After the first guard it revalidates the exact foreground HWND/PID, root-owned
focus, and the operation-specific exact focused control or physical hit point.
Immediately before `SendInput`, it checks input state again. For a physical click,
it also requires the actual cursor to remain at the authored control point.

Own chords (Shift+Tab and Ctrl+A) contain bounded down/up events. After each batch,
the driver records input state again, including the authored virtual keys. A held
state or partial accepted-event count remains failed/partial evidence; no retry,
cleanup key-up or other corrective input is sent.

`Events` retains `InputStateGuard` records for `BeforeTargetRevalidation`,
`ImmediatelyBeforeSendInput` and `AfterBatch`, including the observed held keys.
The public CLI/report schema remains API v1; these are additive event records.

Independent Native Release build passed with zero warnings/errors; the supervisor
still parses. Source and own binary pins are frozen in `build-pins.json`. No GUI
execution or settings changes were performed by this author. Runtime verification
and coordinator re-review remain open. The checks narrow the race with concurrent
human input; they cannot atomically reserve the desktop between observation and
injection.
