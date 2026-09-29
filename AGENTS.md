# Kesco.App.Win.DocView

## Project

Kesco.App.Win.DocView is a legacy Windows desktop document-management application.

Technology and environment:

- C#
- WinForms
- .NET Framework 4.7.2
- Windows-only production environment
- Main solution: `Архив документов.sln`
- Main application project: `Kesco.App.Win.DocView/Kesco.App.Win.DocView.csproj`
- Shared projects are independent Git repositories included as `Kesco.Lib.Win.*` Git submodules.
- NuGet uses legacy `packages.config`.
- `_Assemblies` contains legacy binary dependencies required by the solution.

The application includes document and image processing, TIFF/PDF handling,
printing, scanning, messaging, mail/EWS integration, database access,
background processing, and Windows-specific integrations.

## Primary goal

Preserve existing production behavior while improving reliability,
diagnostics, maintainability, and correctness.

This is a mature legacy application. Prefer evidence-driven, incremental
changes over broad modernization.

## Compatibility rules

Preserve:

- .NET Framework 4.7.2
- WinForms
- existing project format
- existing public APIs unless a change is explicitly required
- Windows compatibility
- existing user-visible behavior unless the task explicitly requires changing it

Do not:

- migrate projects to SDK-style project files unless explicitly requested
- migrate the application to modern .NET unless explicitly requested
- replace working legacy APIs only for stylistic reasons
- perform repository-wide formatting-only rewrites
- modify generated `*.Designer.cs` files without a concrete need
- modify generated resource code without a concrete need
- remove legacy compatibility code merely because it appears obsolete
- change `.gitmodules` URLs unless explicitly requested
- run `git submodule update --remote` unless explicitly requested

Prefer the smallest correct change that addresses the underlying problem.

## Authoritative build

The authoritative build environment is Windows with Visual Studio / MSBuild.

Known-good Windows build:

    & "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" `
        '.\Архив документов.sln' `
        /restore `
        /p:RestorePackagesConfig=true `
        /p:Configuration=Debug `
        /m

A successful reference build currently completes with zero errors.

The exact Visual Studio installation path may differ on another machine.
Use `vswhere.exe` when necessary to locate MSBuild.

The hosted Codex cloud environment may not be able to perform an authoritative
build because this solution depends on Windows, .NET Framework, WinForms,
legacy resources, and Windows-specific components.

If a full Windows build cannot be performed:

- do not claim that the solution builds successfully
- perform all possible static validation
- clearly distinguish verified facts from assumptions
- provide an exact Windows validation checklist

## NuGet and binary dependencies

NuGet packages are restored from `packages.config`.

Do not commit restored `packages/`, `bin/`, `obj/`, `.vs/`, or other generated
build output.

The root `_Assemblies` directory is intentional and currently contains legacy
binary dependencies required by the projects.

Do not delete, replace, or move files from `_Assemblies` without first checking
all `Reference` / `HintPath` usages.

## Git submodules

Directories named `Kesco.Lib.Win.*` are independent Git repositories included
as submodules.

The parent `Kesco.App.Win.DocView` repository records an exact commit SHA for
each submodule.

For ordinary analysis and builds:

- use the exact submodule commits recorded by the parent repository
- do not advance submodules automatically

When a task requires changing a submodule:

1. identify the affected submodule explicitly
2. make the code change inside that submodule repository
3. keep the submodule change logically isolated
4. the submodule change must ultimately exist in that submodule's `main`
5. the parent repository must then update the gitlink SHA
6. report both changes separately

Never silently create a parent commit pointing to an unpublished submodule
commit.

Before considering a submodule change complete, verify that the referenced
commit exists in the submodule remote repository.

## Legacy UI and concurrency

This application contains historical patterns including:

- `Application.DoEvents()`
- multiple background threads
- `Control.Invoke`
- `Control.BeginInvoke`
- timers
- synchronous waits
- Windows message-loop interactions
- native / COM integrations
- long-running document and image operations

Changes in these areas are high risk.

When investigating UI hangs, freezes, reentrancy, or thread problems:

- inspect complete call paths
- distinguish deadlock, blocking, starvation, reentrancy, livelock, and long synchronous work
- inspect synchronous waits on the UI thread
- inspect lock ordering
- inspect `Wait`, `Join`, `Monitor`, `lock`, `Sleep`, events and wait handles
- inspect cross-thread UI access
- inspect modal dialogs and nested message loops
- inspect synchronous I/O on the UI thread
- inspect event handlers for long-running operations
- inspect exception paths that may leave UI state inconsistent

Do not assume `Application.DoEvents()` is the sole root cause simply because it
is present. Treat it as a strong reentrancy risk that must be analyzed in
context.

## ThreadReanimator

The application contains a watchdog mechanism named `ThreadReanimator`.

It periodically tests responsiveness of the UI thread and may post Windows
messages to the main window when the application appears unresponsive.

Treat `ThreadReanimator` primarily as:

- a diagnostic clue
- a mitigation
- evidence about message-loop behavior

Do not treat it as proof of the root cause of a hang.

When analyzing it, consider why external Windows message activity can sometimes
appear to restore responsiveness.

## Resource lifetime

Pay particular attention to lifetime and disposal of:

- `Image`
- `Bitmap`
- TIFF/PDF resources
- streams
- file handles
- GDI/GDI+ objects
- printer resources
- forms and controls
- timers
- event subscriptions
- COM objects
- native handles

Long-running desktop applications may fail gradually because of leaked
resources even when short tests succeed.

## Exception handling and logging

When reviewing error handling, look for:

- empty `catch` blocks
- catch-all handlers that suppress failures
- lost stack traces
- ignored background-thread exceptions
- incomplete `InnerException` logging
- failures that leave shared state partially modified
- exceptions converted into silent UI failures

Do not remove defensive exception handling without understanding why it exists.

Prefer improving diagnostics before changing uncertain legacy behavior.

## Investigation style

For substantial tasks:

1. inspect before editing
2. search the whole solution when behavior crosses project boundaries
3. establish evidence and call paths
4. identify root cause or clearly label hypotheses
5. make focused changes
6. self-review the resulting diff
7. validate as much as the environment allows
8. state exactly what was and was not validated

For legacy behavior with incomplete evidence, preserve uncertainty rather than
inventing certainty.

## Large autonomous tasks

For broad audits or autonomous work:

- divide findings into independent workstreams
- separate confirmed defects from possible risks
- prioritize correctness and regression risk over aesthetics
- avoid unrelated cleanup
- keep logical changes separable
- leave the repository in a state that another engineer can review
- provide a final summary of:
  - findings
  - changes made
  - files/projects affected
  - validation performed
  - remaining Windows-only validation
  - unresolved risks

If an apparently useful cleanup would significantly expand task scope, document
it rather than implementing it automatically.

## Security

Never add secrets to the repository.

Do not introduce:

- passwords
- production connection strings with credentials
- API tokens
- SSH private keys
- cloud credentials
- domain credentials

If existing suspicious credentials are discovered, report them and avoid
reproducing their values unnecessarily.