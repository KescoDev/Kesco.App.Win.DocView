# B60 — termination dump 12:11:41

14.10.2026. **Production incident OPEN; product root cause not yet proven.** Input is the user's local signalr-native-20261014-121121-f4b26bee directory. Raw dump/scripts/logs are not committed.

## Verified observations

- One full termination dump, PID7720, 345671424 bytes, SHA256 `C6CB80A297508B5EC3F33FCB73015DC23CD5C1AA77733B58E85567D66586F124`. Host SHA256 matches published dffb99ac (`25EBD7C75D603710CADE71B2F05ADED03CD46C00D459163F046C00CE1A6FF3E2`). Capture ended via UserEnter. Event query found no matching Windows events.
- ProcDump sequence: 12:11:30 CLR exception; 12:11:40 JavaScript native exceptions; 12:11:41 EEFileLoadException/msc exceptions, CLR exception, **C0000005 ACCESS_VIOLATION**, then exit0x8013150A. Recorded first-chance exceptions need not themselves be fatal.
- `dotnet-dump runtimes` identifies two distinct engines: **Silverlight5.1.50918.0 coreclr.dll** from installed Microsoft Silverlight, and **.NET10.0.12 coreclr.dll** from the package Runtime. Native modules include agcore, npctrl, Silverlight mscorlib_ni. This is direct dump evidence, not an inferred version based on exit code.
- Locally inspected script bytes contain a ready handler calling `srv4js('GETCLIENTNAME',...)`. The helper's IE path constructs a hidden1px Silverlight object from `/STYLES/Silver4JS.xap?v=1.0.0.5`, then calls its SL2JS Execute API and assigns the callback value to v4_clientName. This explains an additional plugin activation path after page load, separate from the JavaScript SignalR transport. Only this technical summary is retained; surrounding page memory is private.
- Silverlight and .NET10 being present does **not** prove a runtime collision or that Silverlight caused the AV. The original caller/failed assembly still require exception-context evidence. .NET10 FirstChanceException handlers cannot be assumed to observe exceptions in a different CLR.

## Dump limitation confirmed by two debuggers

Native CDB `.exr -1` reports a synthetic breakpoint80000003, not the observed AV. Only one OS thread remains (0x5b8). `runtimes 1; clrthreads; clrstack -all` selects .NET10: surviving stack is ConsoleStream.Read/Kernel32.ReadFile on the IPC reader. Other managed thread entries have no surviving OS context. Thus this termination snapshot does not preserve the disappearing faulting/UI thread. Silverlight DAC initialization in modern dotnet-dump failed; no fabricated managed exception stack is claimed.

Native analysis: artifacts/signalr-60/dump-native-analysis.txt. Runtime discovery: dump-managed-analysis.txt. Explicit .NET10 selection: dump-net10-stacks.txt. All remain local.

## Earlier capture instead of a speculative product change

Added opt-in `-FirstChanceAccessViolation` and Capture-FirstFault.cmd. Uses existing offline, exact-path, bounded watcher and Enter controls. ProcDump arguments become `-ma -g -e 1 -f C0000005 -t -n 1`: record the first access violation before its thread disappears, retain termination as fallback. Default capture mode unchanged. One dump per host, at most4 hosts,180s default. A first-chance AV may be handled; final classification must still correlate with the surrounding process log.

Validated on a finite synthetic fixture calling native RtlFillMemory with an invalid destination: ProcDump captured C0000005 before process exit; CDB exception context/stack available in artifacts/signalr-60/firstfault-probe-analysis.txt. This tests capture mechanics, not production cause. No browser/SignalR/Silverlight disabling, OS registry changes, backend changes or app package changes made.

Microsoft primary references: [ProcDump triggers](https://learn.microsoft.com/en-us/sysinternals/downloads/procdump), [WinDbg tools](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/). Downloaded debugger tools are used only on the analysis workstation; the user's capture stays offline. Historical [Silverlight CoreCLR hosting documentation](https://learn.microsoft.com/en-us/archive/msdn-magazine/2008/august/clr-inside-out-program-silverlight-with-the-coreclr) describes coexistence with desktop CLR, not proof of compatibility or incompatibility with .NET10.

Next evidence: access-violation snapshot from the same page and host. Determine exception address/native stack, failing assembly/plugin call, then select the smallest compatibility fix with regression. B60-01 menu scope is unaffected and remains unfinished.
