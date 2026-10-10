# Management console 01 — additive contract, protocol v1

This contract is owned by B in `src/DocView.Application/ManagementConsole/ManagementContracts.cs`.
It requires no new package or project reference. Namespace remains `DocView.Application`.
The pinned commit containing this document is the handoff pin; no sibling merge is required.

A owns early `--console` dispatch in the existing executable, CLI validation, single-instance election,
resident startup/shutdown, UI heartbeat and existing SQL/open/page/save producer hooks.
B supplies console, authenticated diagnostic host, separate raw/protected projections and explicit DS editor.
The concrete Windows composition will be additive in B's Infrastructure/ManagementConsole root.

Dispatch `IManagementConsoleEntryPoint.RunAsync` before WPF/splash/SQL or ordinary forwarding.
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
No remote or cross-session discovery. Read-only requests: snapshot and bounded event polling.
There is no command capable of canceling/restarting/closing resident or executing SQL.
DS Save operates locally through an explicit current-user adapter, optimistic conflict checking,
not through the resident protocol. No hot reload, environment writes or automatic probes.

Actual delivered exe acceptance stays INTEGRATION_PENDING until A wires and tests these APIs.

## Concrete composition (B independent implementation)

```csharp
// Early auxiliary branch, before App/WPF/SQL/resident election:
var console = new ManagementConsoleEntryPoint(logDirectory,
    new ManagementConnectionEditor(new CurrentUserManagementConnectionWriter()));
return await console.RunAsync(shutdownToken);

// Elected resident, borrowing its existing common sink/factory:
await using var diagnosticHost = new ManagementDiagnosticHost(logSink,
    loggingFactory.CreateLogger("DocView.Management"));
await diagnosticHost.StartAsync(shutdownToken);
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
