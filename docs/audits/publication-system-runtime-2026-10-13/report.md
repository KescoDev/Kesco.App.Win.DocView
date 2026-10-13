# Native TIFF / system-runtime publication

Source: `cae47f72bf6a60591fa49873a79d6d756b89a1ba`, clean detached checkout. Concurrent tracked edits and preserved user untracked files in the primary checkout are excluded.

Package: `C:\docView_migration\publish\DocView-Native-system-20261013-171243` and adjacent ZIP/SHA256 files. Approximately 66.2 MiB unpacked. Main DocView.exe is single-file; all included processes are framework-dependent. Requires .NET Desktop Runtime x64 10.0.12 or a compatible later patch at `C:\Program Files\dotnet` (apphost Global search).

Includes ImagingWorker and LegacyBrowserHost. BrowserHost, Runtime, DeploymentProbe and deployment directories are absent. Persistent publication profile is recorded at the beginning of AGENTS.md. Deployment developer scripts remain in the repository.

PASS: clean source, integrity manifest, composition, all three runtimeconfig files, Native worker identity libtiff 4.7.2, worker actually loading system coreclr.dll, worker EOF exit 0, finite publication supervision (67 owned process observations), no forced cleanup on final publication, whole tree exited, pipes drained, unique Local mutex released. GUI/domain production smoke was not run.

Publication corrections: disable unsupported single-file compression in framework-dependent mode; copy each component from its staging directory before shared MSBuild cleanup removes earlier publish output. Earlier failed attempts are not deliverables. Automatic approval review rejected their directory cleanup with `blocked by policy`, without further reason; failed directories ending 170311 and 170634 remain on disk. One persistent MSVC telemetry helper belonging to the failed invocation was terminated using owned PID/start-time identity; no foreign process was stopped.

Evidence: [supervisor](harness-result.json), [package checks and runtime origin](package-verification.json). Existing SQL formatter checks: 454 passing focused tests and successful WPF build. This publication rebuilt the Native product and executed worker identity/EOF checks.
