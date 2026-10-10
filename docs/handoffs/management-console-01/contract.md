# Management console 01 — additive contract, protocol v1

This contract is owned by B in `src/DocView.Application/ManagementConsole/ManagementContracts.cs`.
It requires no new package or project reference. Namespace remains `DocView.Application`.
The pinned commit containing this document is the handoff pin; no sibling merge is required.

A owns early `--console` dispatch in the existing executable, CLI validation, single-instance election,
resident startup/shutdown, UI heartbeat and existing SQL/open/page/save producer hooks.
B supplies console, authenticated diagnostic host, safe event pipeline and explicit DS editor.
The concrete Windows composition will be additive in B's Infrastructure/ManagementConsole root.

Dispatch `IManagementConsoleEntryPoint.RunAsync` before WPF/splash/SQL or ordinary forwarding.
Dispose `IManagementHost` independently during resident shutdown. Disconnecting a console must
never cancel resident operations. `--debug-console` remains the old optional output mode.

Producers borrow `IManagementDiagnostics`. Use unique CommandId for every SQL execution,
same ID for Active and terminal events. SafeCommandText is the actual source-controlled parameterized
template or exact procedure name; dynamic text is handled by B's secret protection before any sink.
ParameterTypes is names/types only. Never pass parameter values, connection strings, raw results or documents.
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
