<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

## Code documentation requirements

Complete and maintainable code documentation is a mandatory project requirement.

Documentation must focus primarily on:

- **why the code exists**;
- **what business or technical problem it solves**;
- **where and how it is used**;
- **which layer owns the responsibility**;
- **what calls it and what it calls**;
- **what side effects, external dependencies and invariants exist**.

Do not write comments that merely repeat the syntax of the code.

Bad documentation:

    // Increment counter
    counter++;

Useful documentation explains intent and context:

    // Counts the number of consecutive missed UI heartbeats.
    // The watchdog uses this value to decide when to request an external dump.
    // It must be reset only after the UI-thread callback actually executes.

### XML documentation

All non-trivial production code must have meaningful XML documentation.

At minimum document:

- public types;
- public members;
- internal types and members that form architectural or subsystem contracts;
- interfaces;
- service implementations;
- use cases;
- adapters;
- provider abstractions;
- commands;
- important models;
- complex private methods;
- extension methods;
- reusable helpers;
- synchronization/concurrency primitives whose role is not obvious.

Use `<summary>` to describe the purpose and responsibility, not merely restate
the member name.

Use `<param>`, `<returns>`, `<exception>`, `<remarks>` and other XML
elements when they add useful contractual information.

For important APIs, `<remarks>` should explain where the member is used and
how it participates in the larger workflow.

Example expectations for a service or use case:

- why the service exists;
- which application workflow calls it;
- whether it is called from WPF presentation, another application service,
  a background worker or an integration adapter;
- important prerequisites;
- side effects;
- transaction boundaries;
- error behavior;
- cancellation behavior;
- performance-sensitive behavior.

### "Where used" documentation

For important classes and methods, documentation must identify usage context.

This does not require maintaining a manually exhaustive list of every call site.
Instead describe the stable architectural usage, for example:

- "Used by DocumentOpenUseCase when a document is selected in the archive tree."
- "Called by the WPF document viewer when a page thumbnail becomes visible."
- "Production implementation of INotificationSource; replaced by
  SimulatedUdpNotificationSource on the development stand."
- "Used only during application shutdown to flush pending metadata changes."
- "Called from the SQL Server provider; PostgreSQL has a separate implementation."
- "Created by MainWindowCompositionRoot and shared for the application lifetime."

When usage is surprising, safety-critical or easy to misuse, reference the
specific owning workflow, class or entry point.

### Documentation by architectural layer

#### Domain

Document:

- business meaning;
- invariants;
- terminology;
- why a rule exists;
- which use cases rely on it.

Domain documentation must not describe infrastructure details as if they were
business requirements.

#### Application

For each use case/workflow document:

- user/business goal;
- entry point;
- main steps;
- participating domain concepts;
- called ports/interfaces;
- side effects;
- transaction boundaries;
- cancellation semantics;
- expected errors and recovery behavior;
- where the use case is initiated from Presentation or integration code.

#### Presentation / WPF

For every significant Window, dialog, reusable control and presentation model
document:

- its user-facing purpose;
- which workflow opens/creates it;
- important commands/actions;
- important state;
- asynchronous loading behavior;
- cancellation behavior;
- ownership/lifetime of child windows and resources.

Because UI is built without XAML, programmatic layout code must be structured
and documented so another developer can understand:

- what visual section is being created;
- why it exists;
- where it is attached to the visual tree;
- which commands/state it binds to.

Do not annotate every `Grid.RowDefinitions.Add(...)` or property assignment.
Document logical UI sections and non-obvious layout decisions.

#### Infrastructure and integrations

For each adapter document:

- external system being adapted;
- production purpose;
- where it is used;
- protocol/contract;
- timeout/retry behavior;
- thread/apartment requirements;
- resource ownership;
- failure modes;
- security/privacy considerations;
- whether a simulator/test implementation exists.

For substitutes such as PDF24 or simulated UDP notifications, clearly document
that they are development/test implementations and which production contract
they emulate.

#### Persistence providers

Document:

- provider responsibility;
- DBMS-specific behavior;
- SQL Server 2008 R2 compatibility assumptions;
- PostgreSQL differences where relevant;
- transaction/isolation requirements;
- stored procedure/function dependencies;
- mapping assumptions;
- why provider-specific SQL cannot be shared when that is the case.

For important queries/commands, document the logical operation rather than
copying SQL into comments.

#### Imaging and document processing

Document:

- ownership of images, streams, native handles and buffers;
- whether a method consumes, borrows, clones or returns ownership;
- expected document/page sizes;
- streaming vs buffering behavior;
- thread-safety;
- whether CPU-heavy work is expected;
- where the operation is used in the document workflow;
- fidelity or format assumptions.

Any API returning `Stream`, image objects, unmanaged resources or other
`IDisposable` values must make ownership explicit.

### Async and concurrency documentation

Every non-trivial asynchronous workflow must document:

- why it is asynchronous;
- which thread/context may call it;
- whether it captures or requires the UI Dispatcher;
- cancellation semantics;
- timeout/deadline semantics;
- concurrency limits;
- ordering guarantees;
- whether calls may overlap;
- who owns the returned/running Task;
- how errors are observed.

For Channels, queues, background services, timers and workers document:

- producer(s);
- consumer(s);
- capacity/backpressure;
- lifetime;
- shutdown behavior;
- retry behavior;
- duplicate/reordering expectations.

Locks, semaphores and other synchronization primitives must have a short comment
describing **what invariant they protect**, not merely that they are locks.

### Resource ownership documentation

Ownership rules must be explicit for:

- streams;
- images/bitmaps;
- TIFF/PDF documents/pages;
- pooled buffers;
- GDI/GDI+ resources;
- COM objects;
- native handles;
- database connections/transactions/readers;
- timers;
- subscriptions;
- temporary files.

Document who creates, owns and disposes the resource.

If ownership is transferred, state that explicitly.

If the caller must dispose a returned value, document that contract.

### Legacy parity documentation

When implementing a modern replacement for legacy behavior, document the
relationship to the legacy implementation.

For each migrated subsystem or significant feature record:

- legacy source class/method or workflow used as reference;
- behavior preserved;
- implementation details intentionally not preserved;
- known intentional differences;
- unresolved parity questions;
- tests/scenarios used to establish parity.

Do not copy obsolete implementation comments blindly into the new code.

Translate useful historical knowledge into current architectural terminology.

### Architecture and feature documentation

Code comments alone are not sufficient.

Maintain repository documentation for important architecture and workflows.

Use a `docs/` directory or equivalent repository documentation for:

- architecture overview;
- project/layer dependency rules;
- major workflows;
- integration contracts;
- persistence-provider strategy;
- imaging pipeline;
- asynchronous/concurrency model;
- simulation/test adapters;
- important architectural decisions.

For significant architectural decisions, create a concise ADR or equivalent
decision record containing:

- context;
- considered options;
- decision;
- reasons;
- consequences;
- constraints.

Do not create an ADR for trivial implementation choices.

### README requirements

Each major new project/assembly should have concise documentation describing:

- its responsibility;
- what layer it belongs to;
- what may depend on it;
- what it may depend on;
- main entry points/interfaces;
- where it is used;
- important test projects.

Avoid generic README text that does not explain the project's actual role.

### Documentation maintenance

Documentation is part of the implementation.

When code changes:

- update affected XML documentation;
- update architectural/feature documentation when behavior or contracts change;
- update usage descriptions when ownership/workflow changes;
- update legacy-parity notes when behavior intentionally diverges;
- update examples and tests referenced by documentation.

A task is not complete if its documentation describes the previous behavior.

Codex must review documentation impact as part of every substantial change.

### Documentation quality rules

Prefer concise but information-dense documentation.

Do not:

- generate boilerplate comments for every trivial property;
- restate obvious code;
- write speculative explanations as facts;
- document implementation details that are likely to become stale when the
  real contract is more stable;
- claim a usage path without verifying it.

Do:

- explain intent;
- explain non-obvious trade-offs;
- document constraints;
- document ownership;
- document where functionality participates in the system;
- link important behavior to tests or legacy parity scenarios when practical.

When the purpose or usage of existing legacy code cannot be determined with
reasonable confidence, stop and ask the user rather than inventing a
documentation explanation.
