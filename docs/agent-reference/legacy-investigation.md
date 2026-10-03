<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

## Legacy investigation

The current legacy code contains historical patterns including:

- `Application.DoEvents()`;
- multiple background threads;
- `Control.Invoke`;
- `Control.BeginInvoke`;
- timers;
- synchronous waits;
- Windows message-loop interactions;
- native / COM integrations;
- long-running document and image operations.

When investigating existing behavior:

- inspect complete call paths;
- distinguish deadlock, blocking, starvation, reentrancy, livelock and long
  synchronous work;
- understand the business purpose before replacing the mechanism;
- use runtime evidence where static analysis is insufficient.

The purpose of the investigation is primarily to preserve behavior and inform
the new architecture, not to keep the old implementation indefinitely.

## ThreadReanimator diagnostic state

The legacy application contains `ThreadReanimator`.

The current audited source may intentionally have `ThreadReanimator.Start(...)`
disabled so that a natural hang can be captured without watchdog intervention.

Do not interpret the disabled call as source/deployment mismatch without
additional evidence.

Historically the watchdog may post Windows messages and therefore can disturb
the state being investigated.

For clean hang diagnostics:

- capture dumps before manual or watchdog recovery activity;
- record the exact intervention;
- capture again after recovery.

Do not re-enable watchdog recovery as an automatic fix without user approval.
