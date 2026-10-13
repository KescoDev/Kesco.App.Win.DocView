# Native TIFF / private shared runtime publication

Clean source pin: `64f06e4327cf94d5e90cb077bfc7ddd4a1b59b00`, detached checkout. Concurrent edits and preserved user untracked files in the primary checkout are excluded.

Deliverable: `C:\docView_migration\publish\DocView-Native-shared-20261013-172638` and adjacent ZIP/SHA256 files. 249041683 bytes (approximately 237.5 MiB) in 559 inventory files. Previous system-runtime deliverable remains separately available.

DocView, ImagingWorker and LegacyBrowserHost use one packaged .NET 10.0.12 Core/Desktop Runtime in `Runtime`, with apphost AppRelative search (`Runtime` for main, `../Runtime` for helpers). All three executables are single-file framework-dependent apphosts; native imaging libraries and the common runtime remain physical. BrowserHost, DeploymentProbe and deployment directories are absent. AGENTS.md records the user-selected composition.

PASS: source cleanliness, package integrity manifest, excluded components, Native libtiff 4.7.2 identity, actual worker loading coreclr.dll from the package's Runtime folder, EOF exit 0, finite supervision (53 owned process observations), no forced cleanup, whole owned tree exited, pipes drained, Local mutex released. GUI and domain production smoke were not run.

Private runtime is now copied after component publications and validated for hostfxr.dll, coreclr.dll and PresentationFramework.dll. Initial failed variants are not deliverables; use only the package path above.

Evidence: [publication supervisor](harness-result.json), [runtime origin and integrity checks](package-verification.json).
