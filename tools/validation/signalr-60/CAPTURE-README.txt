SignalR native termination capture (diagnostic add-on, not a new application build)

1. Copy Capture-LegacyHost.ps1 and Capture-SignalR.cmd beside DocView.exe
   in the dffb99ac diagnostic package.
2. Run Capture-SignalR.cmd. It downloads Microsoft Sysinternals ProcDump,
   checks its Microsoft signature, and accepts the Sysinternals EULA.
   Wait for "Capture ready". Internet access is required for the download.
3. Start DocView from that same package, open the affected form and reproduce
   its disappearance within 3 minutes. Keep the capture console open.
4. After "Finished", copy the entire logs/signalr-native-* folder plus the
   ordinary application logs. The .dmp files are required, not just .txt.

The watcher captures up to four host lifetimes, one full dump per host.
This includes normal termination: keep the application log for correlation.
It attaches only to LegacyBrowserHost at this exact package path, never kills
the app, and cancels its own monitors after 3 minutes. It does not install a
system debugger or change browser registry/compatibility settings.
It records nearby Windows Application error events as well.

Dumps contain process memory, potentially form data and session credentials.
Keep them in the local error-logs workspace for analysis; do not publish to Git.

Manual use with an already downloaded, Microsoft-signed ProcDump:
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Capture-LegacyHost.ps1 -PackageDirectory . -ProcDumpPath C:\Tools\procdump64.exe

Microsoft documentation and license:
https://learn.microsoft.com/en-us/sysinternals/downloads/procdump
