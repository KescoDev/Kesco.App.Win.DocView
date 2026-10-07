# A-DEV-06 — host access and focus diagnosis, 07.10.2026

This report distinguishes observed host facts from an inferred mechanism. No ACL,
UAC, session, OS update, foreground-lock setting, shared tool or product source was changed.

## Process access and shared lease

At 07:07 UTC the current shell is interactive x64 Windows PowerShell5.1.26100.9444,
CLR4.0.30319.42000, session3, RDP-Tcp#0, non-elevated. Windows build26200 has
9.5GB free physical memory. The current and owned GUI application/worker use session3.

The same host also has Codex processes in session2. At 07:14 UTC, PowerShell
PID14328 is a child of session2 Codex PID16928; its PowerShell children are PID5060
and PID8184. Their command lines are unreadable and CIM GetOwner returns2
(access denied). These are not instances owned by this agent. They were not
terminated or interacted with. No raw command lines, user names or credentials
are published.

The named global stand lease alternates between accessible/absent and
UnauthorizedAccessException. A read-only OpenExisting(ReadPermissions) also
returned UnauthorizedAccessException while another validation was present.
The mutex owner/DACL could not be read; this report does not invent its creator
or security descriptor. Fresh preflight correctly refuses unreadable PowerShell
processes. A successful kernel acquire alone is not evidence of a free desktop.

Observed different Windows sessions and inaccessible peer process security
explain why an unchanged Codex installation does not imply identical runtime
access. The operational remedy is to run stand participants under the same
Windows identity, elevation level and interactive session and retain exclusive
coordination. Closing/restarting another participant remains its owner's action.
This is a launch recommendation, not authorization to modify shared ACLs or kill
foreign processes.

## Change since yesterday

OS LastBootUpTime is 2026-10-07T00:35:07.500Z (03:35 Moscow).
Win32_QuickFixEngineering records KB5129195, KB5124007 and KB5126052 installed
on 07.10.2026. The host reboot/update facts are verified locally; no causal link
between these updates and the failures has been established. No rollback is proposed.

## Focus and folder selection

The connected synthetic search scenario succeeds with actual normal application
exit0 and proven stand release; GUI is not globally unavailable.

A narrow neighbor workflow on private tool64e34b3 opens Membership/cancels it,
opens owner SharedAccess/Lookup and cancels/closes both successfully, then fails
reopening SharedAccess. An instrumented diagnosis on toolcc137a2 preserves this
failure and observations around selection/activation:

- Before the first owner selection: SharedFolder.Root selected; foreground is
  the owned main window.
- After selecting Folder.1.11 and before/after menu activation: Folder.1.11 remains
  selected; first SharedAccess/Lookup read/cancel succeeds.
- After closing the dialog: Folder.1.11 is still selected, but foreground is
  Windows Terminal PID9496, outside the owned application.
- After the next semantic Select request: foreground returns to the owned main
  window and selected tree item becomes the former SharedFolder.3.302.
- Before/after Menu.Settings focus: selection remains SharedFolder.3.302;
  Refresh is enabled, owner SharedAccess is disabled, no Membership/Lookup is open.

Thus the captured loss precedes menu opening and is localized to reactivation/
selection after an owned dialog closes, not to a blocked command queue. This does
not yet prove an internal WPF event or the root cause of every historical F06.
The shared semantic select helper uses SelectionItemPattern.Select without
explicitly focusing the target tree item. Window activation and keyboard focus
are distinct from selection. A controlled private-tool probe explicitly focuses
Folder.1.11 before selecting it (tool1937b3b); no predicate is relaxed.
Its completion/status is recorded in the search handoff and machine receipt.

Private failed instrumented run:
`%TEMP%/docview-a06-host-focus-ready-17a3052d351c488295bcde4ee6a88810`.
`host-selection-observations.json` and synthetic `owner-command-failure.png`
are retained privately. The screenshot was inspected and confirms the shared
folder selected. Original failures are preserved, not replaced by a control PASS.

F06 and real catalog-worker cold read remain open unless independently proved.
See [search handoff](agent-a-search-workflow-handoff.md) for product/test provenance,
actual exit distinctions and accepted scope. MainWindow.cs/Layout/Display/
DocumentMenu are A-owned, returned in ownership revision8; the previous label
"B-reserved" was incorrect. They were unchanged by the host-only probes described
here. Shared UIA helper/supervisor/lease guard remain unchanged.

## Controlled result

After the stand became free, tool1937b3bbfadb7848673f49dfd3b14d5a3622de0e ran
one probe with exact owned TreeViewItem.SetFocus before semantic Select. All3
checks passed: Membership close, SharedAccess/Lookup cancel, owner shutdown with
Lookup still open. Application PID18900 exited normally0, its identity is gone,
OwnExitProven=true and StandReleaseSuccess=true. Folder.1.11 remains selected
before and after activation on both visits, including the transition from
foreign foreground back to the owned main window.

This supports the focus/activation mechanism for the captured synthetic route
and corrects only the private automation script. It is not an established root
cause for every historical F06 or an OS-update regression. The original failed
instrumented run is retained alongside the successful control, with hashes in
the machine receipt. No third-party window was inspected or manipulated.

Private control evidence:
`%TEMP%/docview-a06-host-focus-control-free-a70747eb0a2e4933a307effaf7fa2a5a`.
