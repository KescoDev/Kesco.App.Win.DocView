<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

## Project mission

Kesco.App.Win.DocView is a legacy Windows desktop document-management application
that is being used as the behavioral and business-logic reference for a new
implementation.

The primary objective is NOT merely to find and patch the current hang.

The primary objective is to deliver a production-capable modern application that:

- preserves the business logic and user-visible behavior of the legacy system;
- is architecturally clean and layered;
- uses modern .NET and Windows desktop technologies;
- remains responsive while processing large images, PDFs, TIFFs, files,
  printing, scanning, mail and database operations;
- is testable even when some production integrations are unavailable;
- can evolve without carrying forward unnecessary legacy implementation debt.

The legacy implementation is the source of truth for behavior until an explicit
replacement specification is approved.

## Legacy baseline

Current legacy application:

- C#
- WinForms
- .NET Framework 4.7.2
- Windows-only
- Main solution: `Архив документов.sln`
- Main application project:
  `Kesco.App.Win.DocView/Kesco.App.Win.DocView.csproj`
- Shared projects are independent Git repositories included as
  `Kesco.Lib.Win.*` Git submodules.
- NuGet uses legacy `packages.config`.
- `_Assemblies` contains legacy binary dependencies.

The legacy solution must remain buildable and usable as a behavioral reference
until the replacement has sufficient functional parity.

Do not silently change legacy behavior merely to simplify the new architecture.

## Target technology stack

The target implementation must use:

- C#
- .NET 10
- WPF
- Windows desktop
- SQL Server 2022 on the development/test stand
- SQL Server 2008 R2 compatibility for the SQL Server production provider
- architecture that also allows PostgreSQL as an alternative DBMS

The new implementation must not depend on WinForms.

### WPF without XAML

Do not use XAML for application UI layout.

Build the WPF visual tree programmatically in C#.

This includes:

- windows;
- dialogs;
- controls;
- layouts;
- styles required by application UI;
- bindings and command wiring where practical.

Do not introduce XAML views, XAML user controls or XAML resource dictionaries
as the normal UI construction mechanism.

If there is a compelling technical reason to use XAML for a specific isolated
case, stop and ask the user before doing so.

## Core modernization principle

Preserve behavior, not technical debt.

### Clean and optimized reimplementation

The user explicitly identifies the legacy implementation as **highly unoptimized
and potentially redundant**. Treat its source as evidence of existing business
rules and observable behavior, not as a template for new code, class structure,
algorithm choice or implementation size.

Implement the established business logic afresh with clean, minimal, maintainable
code and deliberate performance/resource management. Do not mechanically port
legacy methods, wrappers, repeated queries, duplicated calculations, intermediate
objects, full-buffer copies or redundant layers merely because they already exist.
Identify the purpose of each mechanism; consolidate, simplify or remove it when
its business purpose can be preserved without it. Avoid replacing old complexity
with speculative abstractions or unnecessary new infrastructure.

Prefer algorithms and data-access patterns that avoid unnecessary work, repeated
I/O, allocations and copying. Preserve lazy viewport loading, bounded concurrency
and memory, asynchronous execution and explicit ownership. Measure hot paths and
compare equivalent results before claiming a performance improvement.

Potential redundancy is a reason to investigate, not permission to discard
unexplained business rules, authorization checks, audit effects, error semantics
or document content. Record which behavior is retained and which obsolete
implementation mechanism is intentionally replaced. Verify the clean replacement
through business tests, parity scenarios and relevant performance measurements.
MVVM, assembly boundaries and the prohibition on unauthorized schema changes remain
mandatory; optimization must not silently change business behavior or image fidelity.

Legacy constructs such as:

- `Application.DoEvents()`;
- synchronous UI waits;
- blocking `Invoke`;
- ad-hoc background threads;
- static global state;
- direct database access from UI;
- UI-driven business logic;
- unmanaged resource ownership without explicit contracts;
- tightly coupled printing/scanning/mail/database code

must not be reproduced merely because the old application used them.

Before replacing a legacy mechanism, understand and preserve the business
behavior it implements.

## Target architecture

The new application must have explicit architectural boundaries.

### MVVM throughout development

Maintain **Model–View–ViewModel (MVVM)** in every migrated feature and subsequent
change. The latest user requirement supersedes the historical MVC requirement.

- **Model**: Domain entities/rules and Application use cases/ports, independent
  of any presentation framework.
- **ViewModel**: framework-neutral observable state, detached edit drafts,
  validation, command availability and commands, asynchronous orchestration,
  cancellation, progress/errors and navigation intent. Test without launching a
  UI runtime. Existing portable Controllers may keep their public names where
  they already serve this role, or remain services owned by a ViewModel.
- **View**: programmatic WPF windows/controls that bind state and commands.
  Event handlers may translate framework events, preserve focus/scroll/selection,
  and manage framework resources; business decisions and use cases belong to
  the ViewModel/Application. Window creation and ownership are UI adapters for
  neutral navigation requests, not a reason to put business policy in code-behind.

Commands must own and observe their asynchronous tasks, expose running/error
state, invalidate CanExecute through explicit state changes, and prevent accidental
duplicate writes. Do not use WPF CommandManager, Dispatcher, Window, BitmapSource,
RoutedEventArgs or controls in shared ViewModels. Pure Model code does not need
commands or property notifications. Keep database execution in its dedicated
assembly and platform integrations behind ports. Use the
[MVVM audit](../audits/mvvm-intermediate.md) for the current responsibilities,
required corrections and verification limits; audit these boundaries at every stage.

### Replaceable UI framework

The user requires the new implementation to allow a future replacement of WPF
with Avalonia UI or a comparable cross-platform UI framework. WPF remains the
current target; this requirement does not authorize a framework migration now.

- Keep business rules and use cases in Domain/Application, independent of any
  UI framework, dispatcher, control, window, binding or platform-specific event type.
- Keep presentation state, ViewModels and supporting services in the framework-neutral
  Presentation.Core assembly, targeting plain .NET. They must not reference WPF,
  Avalonia, WinForms or a Windows-only UI assembly. Test them without a UI runtime.
- Confine visual trees, styles, framework bindings, input/event translation,
  window/dialog lifetime, UI-thread dispatch and framework-specific image objects
  to the concrete UI assembly or its adapters. Expose required UI capabilities
  through small neutral contracts/delegates; do not leak Dispatcher, Window,
  DependencyObject, BitmapSource or equivalent framework types into shared contracts.
- Put navigation decisions, validation, permissions, workflows, asynchronous queues,
  cancellation and state transitions in shared services/controllers. Views render
  state and forward user intent; replacing a View must not require copying its
  business logic. UI-specific selection/scroll/layout mechanics remain in the View.
- Keep Windows-only integrations (printing, scanning, native IPC and OS services)
  behind separate adapters. Replacing the UI alone does not prove those integrations
  portable; document which additional adapters another platform would need.
- At each substantial change, review dependencies and API signatures for UI leakage.
  The intended migration boundary is replacement of Views, composition and UI adapters,
  with Domain/Application and framework-neutral presentation logic reused.

Do not add Avalonia dependencies, duplicate Views or speculative portability layers
now. Maintain the MVVM and assembly boundaries and introduce abstractions
where actual framework/platform dependencies need isolation.

At minimum separate the following responsibilities conceptually and normally
into separate projects/assemblies:

### Domain

Contains business concepts and rules that do not depend on WPF, SQL Server,
PostgreSQL, printers, scanners, filesystem APIs or network transports.

The Domain layer must not reference infrastructure or presentation projects.

### Application

Contains use cases, workflows and orchestration.

It may depend on Domain abstractions but must not contain WPF code or concrete
database/provider implementations.

Long-running operations must expose asynchronous APIs and cancellation where
meaningful.

### Presentation

WPF application and presentation-specific state.

Responsibilities include:

- windows and dialogs;
- commands;
- view state;
- user interaction;
- UI-specific formatting;
- navigation.

Presentation must call Application services rather than implementing business,
database or integration logic directly.

### Infrastructure

Concrete technical implementations such as:

- filesystem;
- process execution;
- OS services;
- configuration;
- logging sinks;
- persistence infrastructure;
- Windows-specific adapters.

### Persistence providers

Database access must be abstracted so that application/business code is not
coupled to one DBMS.

Provide separate provider-specific implementations when required.

The SQL Server provider must avoid SQL Server features unavailable in
SQL Server 2008 R2 unless an explicitly isolated compatibility strategy is
approved.

Development may use SQL Server 2022, but passing against SQL Server 2022 does
not prove SQL Server 2008 R2 compatibility.

A PostgreSQL provider must be possible without rewriting the Domain,
Application or WPF layers.

Do not select an ORM/data-access strategy with major architectural consequences
without user approval.

If ADO.NET, Dapper, EF Core or another option are all reasonable, present the
trade-offs and ask the user before choosing.

### Database execution assembly

The user has selected ADO.NET + Dapper. Do not reopen that choice unless a new
material constraint requires changing it.

The entry point for database connections, execution of SQL queries/commands
and stored procedures, and handling of database errors **must be implemented
in a separate project/assembly**. A helper class inside Presentation or a
business project does not satisfy this requirement.

This database execution assembly owns:

- creating, opening, closing and disposing connections;
- executing parameterized queries, commands and stored procedures through
  ADO.NET + Dapper;
- connection/command deadlines, cancellation and resource ownership;
- transaction execution/lifetime where a workflow requires it;
- centralized classification and handling of database errors;
- structured database diagnostics, without credentials, raw connection strings,
  document contents or sensitive parameter values.

Application-facing persistence providers keep provider-specific SQL, mapping
and business-operation contracts, and call the execution assembly. They must
not bypass it with direct connection opening, command execution or Dapper calls.
Domain, Application and WPF presentation must not open database connections,
execute SQL or interpret driver-specific exceptions. UI error presentation is
separate from database-error processing and uses database-neutral results/errors.
Error handlers must not mask the original failure, recursively call the same
database execution path, or report cancellation as a database fault.

The implementation may use [Clayzor.Lib.DALC](https://github.com/postnn/Clayzor.Lib.DALC)
as its starting point/reference, particularly its DbManager and centralized
error-handler boundary. Inspect the actual revision and record provenance,
license/NOTICE requirements and the adaptation decision before reusing code.
This permission does not automatically adopt every design choice of that library.
Adapt cancellation, connection/concurrency lifetime, error privacy and ownership
to this desktop application's contracts; do not import web/UI dependencies.
Keep SQL Server implementation details isolated so a PostgreSQL execution
implementation can be added without rewriting Domain, Application or WPF.

Automated tests must cover execution/error contracts, cancellation, timeouts,
disposal and transaction behavior as those capabilities are implemented.

### Imaging/document processing

Heavy image and document processing must be isolated from WPF and business
logic.

It must support efficient TIFF/PDF/image operations without blocking the UI.

Prefer streaming, bounded buffers, explicit ownership and reduced copying.

Avoid loading entire large documents into memory when a streaming/page-based
approach is practical.

### Integration adapters

External systems must be behind interfaces/adapters.

Examples:

- UDP notifications;
- printers;
- UDC integration;
- EWS/mail;
- scanners;
- DDE/native IPC;
- external processes;
- PDF virtual printers.

Production-specific technology must not leak into Application or Domain code.

### Testing and simulation adapters

Functionality that cannot be reproduced on the development stand must have a
testable simulator or substitute adapter.

Authorized examples include:

#### Database UDP notifications

Production may send UDP notifications from SQL Server using an extended stored
procedure backed by a native C library.

The development environment may replace the production source with a simulator
that emits equivalent UDP messages and timing patterns.

The simulator must preserve the message contract and allow:

- normal messages;
- bursts;
- duplicates;
- reordered messages where relevant;
- dropped messages;
- malformed messages;
- delayed messages.

#### UDC printer

The UDC virtual printer may be unavailable on the development stand.

Design printing through an abstraction.

Keep the production UDC adapter as a separate implementation if still required.

For development/testing, an additional PDF24-based implementation may be used
to emulate the output workflow.

The application must not hard-code PDF24 as if it were the production UDC
contract.

For any new external dependency that cannot be tested or realistically
simulated, stop and ask the user how it should be handled.

## Fully asynchronous runtime

### Event-driven processing through asynchronous queues is the default

Prioritize event-driven processing through bounded asynchronous queues for
background workflows and coordination. Producers enqueue actual events or work;
consumers asynchronously await available items and process them with consistent
state transitions. Do not drive these workflows with timer ticks or polling.

Keep timer use to the minimum justified by an actual time-based contract.
Do not use periodic timers or polling to coordinate work, discover completion,
refresh state after known events or repeatedly launch background operations.
Use primitives such as Channels with explicit ownership of producers and consumers.

For each queue define capacity/backpressure, ordering where required, duplicate
and stale-item handling, error observation, cancellation and shutdown/draining.
Use one owning consumer for state that requires serialized updates; introduce
bounded parallelism only where independent work can preserve the contract.
Queue processing must not block the UI thread or create unobserved tasks.

Timeouts/deadlines, deliberate debounce and externally required schedules remain
valid when documented; they must not become periodic substitutes for completion
signals. Document why any remaining timer is necessary, who owns/disposes it and
how callbacks cannot overlap, outlive shutdown or apply stale state.

The target runtime must be asynchronous end-to-end for operations that can
block or take significant time.

This is especially important because the application handles large files,
images, PDFs, TIFFs, printing, scanning, database operations and network I/O.

Rules:

- never block the WPF UI thread on long-running work;
- no `.Result`, `.Wait()`, `Task.Wait*`, `Thread.Sleep` or equivalent
  sync-over-async patterns on the UI thread;
- avoid synchronous `Dispatcher.Invoke` when asynchronous dispatch is
  sufficient;
- use `async`/`await` end-to-end;
- use `CancellationToken` for cancellable operations;
- propagate cancellation through layers;
- use explicit timeouts/deadlines for external dependencies;
- bound concurrency for CPU-heavy and I/O-heavy workloads;
- do not create unbounded fire-and-forget tasks;
- every background operation must have clear ownership and completion/error
  observation;
- use progress reporting where meaningful;
- preserve ordering only where the business contract requires it.

For CPU-heavy image work, offload computation from the UI thread and control
parallelism deliberately.

For producer/consumer workflows, prefer modern bounded primitives such as
Channels or other appropriate asynchronous queues when they fit the use case.

Do not mechanically wrap synchronous legacy APIs in `Task.Run` and call the
result asynchronous architecture.

First determine whether the underlying dependency has a genuine asynchronous,
streaming or isolated-worker design.

If multiple concurrency designs are viable and materially affect architecture,
ask the user before choosing.

## Performance requirements

Performance with large images and documents is a primary design concern.

When selecting algorithms or libraries:

- measure before assuming;
- minimize full-buffer copies;
- avoid unnecessary bitmap duplication;
- prefer page-wise/streaming processing;
- use pooled buffers where appropriate;
- make resource ownership explicit;
- dispose native/GDI/COM resources deterministically;
- keep UI virtualization in mind;
- avoid synchronous thumbnail generation on the UI thread;
- design caches with explicit size/eviction policies;
- use benchmarks for hot imaging paths.

Performance optimizations must not silently change image fidelity, document
content or business behavior.

## Open-source dependencies

Open-source libraries may be used.

Selection criteria include:

1. correctness;
2. performance, especially for large TIFF/PDF/image workloads;
3. maintenance activity;
4. Windows/.NET 10 compatibility;
5. predictable resource ownership;
6. license suitability;
7. security history.

Prefer permissive licenses such as MIT, BSD or Apache-2.0 when practical.

Do not introduce copyleft or otherwise restrictive licensing with significant
distribution obligations without explicit user approval.

If several libraries are credible choices, benchmark or compare them and ask
the user before committing the architecture to one.

## Database compatibility

Development/test DBMS:

- SQL Server 2022.

Production SQL Server compatibility target:

- SQL Server 2008 R2.

Possible future/alternative DBMS:

- PostgreSQL.

Do not use a SQL Server 2022-only feature in shared application behavior unless
there is a documented SQL Server 2008 R2-compatible alternative.

Keep provider-specific SQL and behavior inside provider-specific persistence
projects.

Application/Domain layers must use database-neutral contracts.

Do not assume identical SQL semantics between SQL Server and PostgreSQL.

Explicitly account for differences such as:

- identifiers and quoting;
- collations;
- case sensitivity;
- date/time semantics;
- identity/sequences;
- OUTPUT vs RETURNING;
- locking/isolation;
- temp objects;
- stored procedures/functions;
- transaction behavior.

If a business rule currently lives in a stored procedure or trigger, identify
that rule before deciding whether it remains in the DB or moves into
Application/Domain.

If there are multiple reasonable migration strategies, ask the user.

## UI design rules

WPF UI must be built programmatically in C#.

The UI layer must remain responsive.

Use:

- commands/actions;
- testable presentation state;
- dependency injection;
- clear ownership/lifetime of windows and dialogs;
- virtualization for large lists/grids where appropriate;
- asynchronous loading with cancellation;
- explicit busy/progress/error states.

Do not use modal dialogs as hidden synchronization mechanisms.

Do not use message pumping such as `DoEvents`.

Do not put SQL, filesystem, printing, scanning or image-processing business
logic directly in WPF event handlers.

## Visual compatibility and modernization of UI controls

During modernization, preserve the visual structure and interaction model of the
legacy application as closely as practical so existing users can recognize the
new application and retain their established workflows.

Preserve, unless there is a strong reason to change:

- overall window composition;
- major panels and their relative placement;
- document/tree/grid relationships;
- command grouping;
- navigation flow;
- dialog purpose and sequence;
- important keyboard/mouse interaction patterns;
- visual hierarchy of primary vs secondary actions.

Pixel-perfect cloning is not required when it would preserve obsolete
limitations, but intentional visual differences must be documented.

When the legacy UI uses obsolete, inefficient, poorly performing or unsuitable
controls/classes:

- replace them with modern WPF/.NET 10 alternatives;
- preserve the application's visual style and recognizable behavior;
- preserve business semantics and command placement where practical;
- improve responsiveness, virtualization, accessibility and large-data
  performance where the modern control permits it;
- do not reproduce a legacy control solely for visual fidelity when it causes
  architectural or performance problems.

For significant control replacements, document:

- the legacy control/class being replaced;
- the modern replacement;
- why the replacement is needed;
- differences in behavior or appearance;
- how visual/functional parity was validated.

Use baseline screenshots and automated screenshots on the Windows VM for
important windows and dialogs. Compare the baseline and modern versions during
development.

If there are multiple materially different UI redesign choices, or preserving
the old layout conflicts with a substantially better workflow, stop and ask the
user before choosing.

## Behavior preservation and parity

The new application must preserve the functional logic of the old application.

For each migrated feature:

1. locate the corresponding legacy behavior;
2. document inputs, outputs, side effects and error behavior;
3. identify dependencies and hidden state;
4. implement the new behavior through the modern architecture in migration-plan order;
5. after the planned logic migration is complete, write tests or reproducible
   validation scenarios for all migrated features;
6. in that testing phase, compare results against the legacy application;
7. record any intentional difference.

Do not remove a behavior merely because its purpose is unclear.

If a legacy behavior is ambiguous, follow the active delegation for every DIV:
record the evidence, uncertainty and recommended decision in
`docs/legacy-divergences.md`, then implement it within the authorized scope.

## Дополнение пользователя09.10.2026 — независимые legacy подключения

Обязателен [контракт подключений](../database-connection-requirements.md): отдельная полная строка каждой базы, точные DS_user/DS_doc/DS_person/DS_buh, без наследования/подмены catalog/fallback и без новых имён вместо legacy. Дополнительные ключи только после source inventory. Значения/credentials не публиковать. Новая конфигурация/поставка и business consumers должны соответствовать этому контракту; прежние stand defaults не являются исключением.
