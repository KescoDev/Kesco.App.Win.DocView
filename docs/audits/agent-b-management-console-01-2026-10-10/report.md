# B-MANAGEMENT-CONSOLE-01 — component completion

The B-owned service menu and authenticated diagnostic host are implemented. Public `--console` is defined as normal full WPF startup plus a separate terminal. The private observer argument prevents recursive GUI launches. No Program/CLI/single-instance files owned by A were edited; assembled executable acceptance remains INTEGRATION_PENDING.

The menu provides status; live and bounded saved logs; five presets including successful SQL commands; search and structured filters; pause, details and related records; Torch operation statistics; connection drafts/test/save/conflict handling; display settings; protected reports; and resident process environment inspection/change with explicit confirmation and expected-value conflict checking. Observer exit does not stop the resident. Environment editing affects only that resident process; DS Save is separate and applies on restart.

Raw terminal values are preserved before file redaction, including original SQL/parameters/errors and credentials. File/export/email remain protected. File admission is Trace through Critical independently of display presets. Every actual SQL failure is logged; UI cooldown is separate. Bounded queues expose loss/degraded state and collector recovery gaps. No raw diagnostic files or credentials were added to Git.

Validation: 101 affected tests passed, zero failures/skips, including controlled email tests. Actual production TUI was exercised with a controlled authenticated resident, SQL details, DS draft navigation, cancel/confirm exit, session environment edit, offline state, a 45×14 terminal, and live resize to 60×18. The live-resize receipt confirms resident IPC after exit and no deadline termination. Ctrl+C in the small-terminal run produced successful inner cleanup but outer PowerShell exit code 1; this is recorded separately, not presented as exit code 0.

All database/registry/environment writes in these tests used fake adapters. No real SQL, registry settings, mailbox, printer or scanner was changed. The private observer fixture intentionally has zero WPF windows; it proves the B console component, not public full-GUI startup.

Integration contract and exact A responsibilities: `docs/handoffs/management-console-01/contract.md`. A must connect the host to the common logger before lengthy startup, keep normal WPF initialization for public `--console`, launch only the private observer in the auxiliary process, publish original SQL data and operation hooks, and preserve the existing WPF exception observer through the same logger factory. Full executable proof must follow this wiring. External domain/device acceptance remains USER_DEFERRED.

Product pins: public launch policy fd72fbe0; authenticated environment editor 7ee8cff6; resize-aware root menu 7d3c9de6. Final B UI additive fixes fa9b2a8c do not alter console behavior. Build succeeded with existing XML/platform analyzer warnings; no claim of a warning-free full build.
