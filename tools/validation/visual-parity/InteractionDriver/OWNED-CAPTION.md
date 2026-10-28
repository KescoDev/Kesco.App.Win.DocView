# Legitimate physical caption activation — additive API v1

Source/build-only authoring. Root executes only after medium source review.
`InteractionDriver` exposes `Command: activate-owned`; NativeEntryDriver exposes
`Command: ActivateOwned` and compiles the identical `OwnedCaptionActivation.cs`.
There are no arbitrary coordinates, selectors, keys or executable overrides.

Fixture request uses the existing pinned/ready-bound ownership protocol:

```json
{
  "Command": "activate-owned",
  "OwnershipFile": "C:\\Dev\\StandRecovery-2026-10-28\\<case>\\ownership.json",
  "OutputDirectory": "C:\\Dev\\StandRecovery-2026-10-28\\<case>\\activate-1"
}
```

Native requests retain the native owner SHA/bundle/SID/session/exact created PID,
Main HWND, known target root ID and native Owner-chain requirements. Only these
two explicit commands permit a foreign foreground **before** activation. Normal
Inspect/key/control/date/menu guards are unchanged and still require exact owned
foreground. OS Settings is not a fixture/native Main and can never be targeted.

The caller first validates exact owned PID/start/executable/ready or primary Main
identity, expected UIA root and stable native bounds. The shared helper separately
requires visible/enabled/non-minimized native HWND→PID, WinSta0/Default current and
input desktops, and actual cursor availability. Desktop/station access is query-only.
Known credential/UAC/logon/security foreground processes/classes and foreign
native dialogs are refused. No desktop switch, auth prompt handling or security
policy change occurs. Foreign foreground controls are never inspected/invoked.

Caption points are computed internally from fresh GetTitleBarInfo/WindowRect.
Five bounded horizontal candidates are tested at native caption mid-height. A
point must remain within both rectangles, have WindowFromPoint resolve to the
**exact owned root HWND/PID**, and return **HTCAPTION=2** from a ≤250ms
SendMessageTimeout WM_NCHITTEST query. Client/system-menu/resize/min/max/close
hits, owned children, covered points, unknown titlebars and hung queries are refused.

If every candidate is covered, one optional SetWindowPos raises only this HWND
using HWND_TOP and NOMOVE|NOSIZE|NOACTIVATE|NOOWNERZORDER. It never uses TOPMOST,
SetForegroundWindow, AttachThreadInput, a foreground grant, registry/focus-policy
changes or another window's handle. Exact original position/size must remain.
If no safe caption becomes visible, **no input** is injected.

Every physical move/click batch checks held Alt/Ctrl/Shift/Win and all five mouse
buttons, then revalidates exact ownership/desktop/security/bounds and actual
caption hit. The hit is rechecked after the state guard, with another held-state
guard immediately before SendInput. The actual cursor must stay at the verified
click point. Absolute mouse movement can quantize by one pixel; that bounded actual
point is independently tested again as exact owned HTCAPTION, without another move.

There is one mouse-move batch (one event), then **one** left-down/up click batch
(two events). Native requested/accepted counts and state-guard phases are retained.
Partial batches or held post-batch state fail without corrective releases/retry.
If already exact foreground, no input/raise is needed and zero events are reported.
After the click, exact target foreground must actually be observed within750ms;
otherwise the result remains failed/partial. There is no force-foreground fallback.
Concurrent human input can still race checks, so root coordinates a quiet desktop.

`before-activation.json` records the exact own root/bounds and previous foreground
handle, without reading foreign focus or capturing covered foreign contents.
`activation.json` records actual foreground outcome, internal caption point, raise
and accepted event counts. Normal guarded after.json/png captures require actual
owned foreground. Native activation does not replace fresh Inspect/primary Main
binding before later menu commands. Existing external28s/internal22s deadlines
and owned-driver-only cleanup apply. Caption success is a foreground fact, not
visual parity/native pipeline acceptance. No GUI action was performed by author.
