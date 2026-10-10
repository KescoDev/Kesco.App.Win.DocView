# Management console 01 — additive contract, protocol v1

This contract is owned by B in `src/DocView.Application/ManagementConsole/ManagementContracts.cs`.
It requires no new package or project reference. Namespace remains `DocView.Application`.
The pinned commit containing this document is the handoff pin; no sibling merge is required.

A owns public `--console` GUI startup in the existing executable, CLI validation, single-instance election,
resident startup/shutdown, UI heartbeat and existing SQL/open/page/save producer hooks.
B supplies console, authenticated diagnostic host, separate raw/protected projections and explicit DS editor.
The concrete Windows composition will be additive in B's Infrastructure/ManagementConsole root.

User correction: public `--console` means ordinary full DocView startup plus a parallel console window.
All coordinator menu/features remain required in full: status, live/saved logs, five presets,
filters/detail/pause, Torch, connection drafts/test/save/conflicts, display settings, protected
reports, keyboard/resize and independent finite observer cleanup. This correction changes startup,
not the scope of those features. Offline observer state remains available when the GUI terminates
or the channel is temporarily unavailable; it must not replace GUI initialization on public launch.
It must not return from Main into the observer instead of starting WPF. Use
`ManagementConsoleLaunch.Parse(args)` before ordinary CLI decoding, then pass
`ApplicationArguments` unchanged into the existing startup path. Only the exact internal
`--management-console-observer` invocation dispatches `IManagementConsoleEntryPoint.RunAsync`
before WPF/splash/SQL or ordinary forwarding. Never pass public `--console` to the child.
For an elected resident start the diagnostic host early, then start the observer without waiting
for it to exit; continue ordinary splash/WPF/SQL initialization. For an already running resident,
preserve ordinary activation/forwarding and additionally start the observer against that resident.
Console launch failure must be reported through the existing logger without aborting GUI startup.
Dispose `IManagementHost` independently during resident shutdown. Disconnecting a console must
never cancel resident operations. `--debug-console` remains the old optional output mode.

Producers borrow `IManagementDiagnostics`. Use unique CommandId for every SQL execution,
same ID for Active and terminal events. SafeCommandText is the actual source-controlled parameterized
template or exact procedure name. CONSOLE-RAW-01 supersedes the original safe-only console contract.
Pass the actual command text through optional RawCommandText, actual parameter values through
ParameterValues (including explicit null/DBNull and output values when already available), and the
original provider error through RawError. ParameterTypes retains names/types metadata. Producers
must not perform extra reads to obtain values. Raw values go only to bounded live memory, the
authenticated pipe and the ordinary terminal; no reveal/test/unsafe flag is required.
Dynamic SQL without a reviewed safe template remains unavailable in the protected file projection.
The terminal reversibly escapes controls; technical truncation is identified explicitly.
Never serialize the raw observation into file/email/export. ManagementSafeExport.Protect uses the
ProtectedProjection retained by the common logger. File/email policy and secret protection remain intact.
ClientDuration measures the explicitly defined executor boundary; it is not server execution time.
Rows are nullable and only published when already known, without extra reads.

Open/page/save stages use OperationId and monotonic elapsed. ParentId records hierarchy,
parallel children are never added to derive parent duration. Workers/queues are nullable until instrumented.
Heartbeat must be invoked from the resident Dispatcher without any synchronous console wait.

Protocol: version 1, maximum frame 256 KiB, at most eight observers; bounded local queues.
Endpoint identity uses product + current Windows SID + SessionId, independent of deployment path.
Server authenticates pipe peer SID/session, console authenticates server session and owner.
No remote or cross-session discovery. Default requests remain read-only: snapshot and bounded event polling.
There is no command capable of canceling/restarting/closing resident or executing SQL.
User clarification: the service menu accompanies fully initialized WPF for manual real GUI
scenarios. Session environment inspection/editing and runtime logging-layer/level controls must
target the resident process, not only the observer's inherited environment. The present protocol
now includes additive optional `EnvironmentKey`/`EnvironmentEdit` fields and an optional
`ManagementEnvironmentResult` response. Menu 5 / E reads one explicit variable and C/D + Y
changes/deletes it in the diagnostic host's resident process. SID/session authentication is unchanged.
ExpectedValue is compared under a host lock; stale edits return ConflictReloadRequired.
Values stay in live IPC/terminal only, without logging/export/settings persistence. Key/value limits
are 128/8192 characters. No user/system environment writes, registry write or service/DB restart.
The default process adapter needs no new A producer hook, only the existing resident host wiring.
Display presets/component/level filters operate on the observer and never truncate full file logs.
Registry DS Save remains a separate action. Older hosts without the optional response are reported
as ResidentEnvironmentNotSupported; the console does not silently edit its own process instead.
DS Save operates locally through an explicit current-user adapter, optimistic conflict checking,
not through the resident protocol. No hot reload, environment writes or automatic probes.

Actual delivered exe acceptance stays INTEGRATION_PENDING until A wires and tests these APIs.

## Concrete composition (B independent implementation)

```csharp
// At Main entry, after existing native worker dispatch, before ordinary CLI parsing:
var consoleLaunch = ManagementConsoleLaunch.Parse(args);
if (consoleLaunch.ObserverOnly)
{
var console = new ManagementConsoleEntryPoint(logDirectory,
    new ManagementConnectionEditor(new CurrentUserManagementConnectionWriter()));
return await console.RunAsync(shutdownToken);
}
args = consoleLaunch.ApplicationArguments;
// Continue existing normal startup, resident election and document activation.

// Elected resident, borrowing its existing common sink/factory:
await using var diagnosticHost = new ManagementDiagnosticHost(logSink,
    loggingFactory.CreateLogger("DocView.Management"));
await diagnosticHost.StartAsync(shutdownToken);
if (consoleLaunch.OpenConsole)
{
    // Catch/report launch failure in the existing startup logger; GUI startup still continues.
    using var observerHandle = ManagementConsoleLaunch.StartObserver(Environment.ProcessPath!);
    // Dispose releases our OS handle only; no WaitForExit/Kill or resident cancellation.
}
// Pass IManagementDiagnostics to A-owned producer hooks, without console-dependent decisions.
```

Types: entrypoint in `DocView.Presentation.Wpf`, host/client in `DocView.Infrastructure`,
editor/writer in `DocView.DataAccess`. No csproj dependency changes required.
Production leaves isolatedTestNamespace null. Only controlled harnesses pass an explicit unique namespace.
The optional interactionObserver is fixture-only, bounded navigation metadata; normal composition leaves it null.
It is never called from secret/search input prompts.

The common provider now admits every Trace..Critical event to file, regardless of `Levels`.
Old level overrides remain parsed and available for human display/email policy; do not present them as file filters.
SQL error cooldown is notification-only. Existing outer-catch duplicate markers remain honored.
`IConnectionDraft.DisplayFields` and `Differences` expose original values in the ordinary terminal,
including credentials, before selected-key explicit Save; no automatic connection test. These draft
values must not be logged, exported or cached. Search text also remains in observer memory only.

Independent actual pipe and file tests passed. The primary exe dispatch/single-instance/business hooks
remain A's work and have not been tested in this B branch. No production acceptance claim.

## WPF error collection

Use the same logging factory/provider for the resident diagnostic host and existing
`DesktopExceptionObserver`. Existing EventIds 1003/1004/1005/1006 carry the original exception
through the logger's bounded raw diagnostic projection and protected file/email projection.
Handled UI/business errors must also use that same logger; do not add a second exception logger.
Keep existing shutdown/failure semantics and unsubscribe ownership. Fatal process termination
can interrupt live delivery, so protected file records remain the recovery source; live delivery
of a process-fatal event is best effort. Console closure never removes resident exception handlers.
Start the common logger/diagnostic host before lengthy initialization to capture startup errors.
