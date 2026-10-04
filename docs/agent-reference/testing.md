<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

See also the [test levels and compatibility strategy](testing-strategy.md).

## Mandatory test coverage for key logic

Key logic in the modernized projects must be covered by automated tests.

Tests are not optional documentation or cleanup work; they are part of the
implementation and part of the definition of done.

For each stage, complete its planned logic, then its legacy-shaped visual layout,
then new automated tests and finite supervised GUI scenarios. Debug and verify
the stage before the local commit and transition to the next stage. Existing
regression tests and builds may run during implementation. Stand verification
does not establish production parity; unavailable production integrations remain
named gates. This is the current stage cycle required by the root AGENTS.md.

### What must be covered

At minimum, automated tests must cover:

- Domain business rules and invariants;
- Application use cases and workflows;
- validation logic;
- state transitions;
- permission/authorization decisions implemented by the application;
- document lifecycle rules;
- image/document processing decisions that do not require visual inspection;
- persistence-provider mapping and transaction behavior;
- retry, timeout and cancellation behavior;
- concurrency-sensitive coordination logic;
- notification/message processing;
- simulator contracts;
- adapter behavior that can be tested without real production hardware;
- bug fixes for confirmed defects;
- legacy-parity behavior that is important to preserve.

Every confirmed defect fixed during modernization should receive a regression
test whenever it can be reproduced deterministically.

### Test levels

Use the appropriate level instead of forcing everything into unit tests:

- **Unit tests** for Domain and isolated Application logic;
- **Application/service tests** for orchestrated workflows using fakes/test
  doubles;
- **Integration tests** for SQL Server, PostgreSQL providers, filesystem,
  IPC/network adapters and other infrastructure;
- **Contract tests** to ensure multiple provider/adaptor implementations obey
  the same application-facing contract;
- **Simulator tests** for UDP notification sources, printer substitutes and
  other unavailable production integrations;
- **UI automation tests** for important end-to-end WPF workflows;
- **Performance/regression tests** for heavy TIFF/PDF/image operations when
  throughput, memory or latency is part of the contract.

Do not use UI automation as a substitute for testable Domain/Application logic.

### Testability is an architectural requirement

If important logic cannot be tested without launching WPF, connecting to a real
production database, or using unavailable hardware, treat that as an
architectural smell.

Move the behavior behind an appropriate abstraction unless doing so would change
a business contract or requires a user decision.

Domain and Application projects should normally be testable without:

- WPF;
- SQL Server;
- PostgreSQL;
- real network shares;
- printers;
- scanners;
- UDC;
- EWS;
- production UDP senders.

### Test naming and documentation

Tests must make the protected behavior understandable.

Test names should express:

- scenario/precondition;
- action;
- expected behavior.

For non-obvious tests, add a short comment or XML/test documentation explaining:

- why the behavior matters;
- which production/legacy workflow it protects;
- which defect or business rule it prevents from regressing.

When a test establishes parity with the legacy implementation, record the
legacy reference or scenario being preserved.

### Coverage expectations

Do not optimize for a meaningless global percentage.

Coverage must be risk-based.

Critical business logic and concurrency/state-management logic should have high
behavioral coverage, including:

- normal path;
- boundary conditions;
- invalid input;
- cancellation;
- timeout;
- dependency failure;
- retries;
- duplicate/out-of-order events where relevant;
- partial failure;
- concurrent/reentrant requests where relevant.

Generated code, trivial property accessors, simple DTO storage and framework
plumbing do not require tests solely to increase a percentage.

When practical, collect code-coverage reports as a diagnostic metric, but do not
treat the percentage itself as proof of correctness.

### Changes and tests

For every substantial implementation change, Codex must report:

- which tests were added or changed;
- which behavior they protect;
- which tests were executed;
- their result;
- which required scenarios could not be tested.

A substantial code change is not complete if key logic was added or changed
without corresponding tests, unless testing is currently impossible.

For the user-authorized implementation phase, this is a final acceptance rule,
not a prerequisite for proceeding to the next migration stage. Report deferred
tests explicitly; an implementation checkpoint may be committed before its tests.

If testing is impossible or there are materially different ways to test the
behavior, stop and ask the user according to the mandatory stop-and-ask rules.

During the subsequent testing phase, group tests by the migrated logic they
validate and link them to its implementation/scenario. Separate implementation
and later coverage commits are authorized by the user's migration order.
