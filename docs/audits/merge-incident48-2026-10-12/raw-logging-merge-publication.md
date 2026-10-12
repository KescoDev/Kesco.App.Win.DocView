# Agent A: raw logging merge and replacement publication

User requested importing the previously omitted logging changes through Git merge, then republishing Native with one shared runtime. Merge `6feae1b14ee363f13a287960e5a76538958092e2` has parents `fde26e840c4ed9d715a12309616815c42f823c47` and the pinned `codex/rewrite` tip `274cbefe15fe8695c2d547024b9ccfa7df8bec1d`. No cherry-pick, rebase or force push. The merge includes logging product commit `7bec2b232781ef5ed1d73cafd2fdb0c7312673b0` and its historical publication report; that historical report describes a different package.

Local diagnostic files use raw bounded SQL projections by default, including connection details, command and parameters. Explicit `Logging.DisableAnonymization=false` retains protected local logging. Mail and exports retain independent protected projections. Default log root is `logs` beside the executable, with dated/run subdirectories. DIV171 and subsequent DIV172–177 were preserved.

Validation: 211 portable tests passed, zero failures/skips, including RawFilePolicyTests, LoggingPolicy2026Tests, StartupLoggingTests, ManagementDiagnosticsTests and the previous scoped incident merge checks. Native publication rebuilt the components successfully. Published Native worker passed all 12 headless checks; package manifest and ZIP checksum were verified. Owned process trees exited normally without forced cleanup; invocation mutexes released. GUI and real domain/DB mutations were not run.

New distribution: `C:\docView_migration\publish\DocView-Native-20261012-135002`, adjacent ZIP. Source `6feae1b14ee363f13a287960e5a76538958092e2`, tree `98e387c61a60770381a1bcd64d9aa2f35ddfb862`. Native TIFF backend, one shared private .NET 10.0.12 runtime; component apphosts single-file, native browser resources remain separate. DeploymentProbe absent. Cache default OFF. Existing publications were preserved.

ZIP SHA256: `BF0B4A688603A66BD6457F93BFD9D249CA6AA5686E4F68D132803644E4B56DA9`.
Package manifest SHA256: `092255E524822945EDEF07DED600490366DB3B1FAE4B009E6CAF9243E1709615`.

Private evidence directories are referenced by `%TEMP%\DocView-A-RawLogMerge-Tests.txt`, `%TEMP%\DocView-A-RawLogMerge-Worker.txt`, and `%TEMP%\DocView-A-RawLogMerge-Publication.json`; raw logs were not committed. Protected source metadata remains blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Both pre-existing untracked user paths were preserved. The final report commit does not change package product source. Prior incident/backlog gates remain unchanged.
